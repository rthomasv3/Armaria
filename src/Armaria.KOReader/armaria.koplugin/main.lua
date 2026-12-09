--[[--
Armaria status sync.

KOReader's own progress sync (kosync) sends only the place in a book. This sends the book
statuses set in KOReader to Armaria's PUT /kosync/syncs/status, in KOReader's words:
"complete" (Finished), "reading", "abandoned" (On hold), and "new" for Reset. The server
decides what each one means (today: Finished finishes the book, Reading puts a finished
book back in progress, Reset makes it unread, On hold changes nothing), so this plugin never
needs updating for that.

  - Every status change goes through BookList.setBookInfoCacheProperty(file, "status", ...):
    the reader's "Mark as finished" and end-of-book pop-up, the book status screen, and the
    file browser's status buttons (one book or a selection). Reset calls it with
    ("been_opened", false) once the book's settings are gone. Wrapping that one function
    catches them all, with the book open or not. KOReader has no status event to listen to.
  - Opening a book marks it "reading" without going through that function, so just opening
    books sends nothing.
  - The book is the partial MD5 kosync sends (util.partialMD5).
  - The server and login are Progress sync's (its custom server, username and the md5 of
    the device password), so installing this is the whole setup. Nothing is sent until
    Progress sync points at a custom server.
  - Statuses wait in settings/armaria_status.lua until they're sent: Wi-Fi is often off
    when a book is finished. They go out when the network comes up, a couple of seconds
    after a change while online, or from the menu. One per book, the latest.
  - The server stamps them on arrival, as it does kosync's pushes.
--]]--

local BookList = require("ui/widget/booklist")
local DataStorage = require("datastorage")
local InfoMessage = require("ui/widget/infomessage")
local JSON = require("json")
local LuaSettings = require("luasettings")
local NetworkMgr = require("ui/network/manager")
local UIManager = require("ui/uimanager")
local WidgetContainer = require("ui/widget/container/widgetcontainer")
local http = require("socket.http")
local logger = require("logger")
local ltn12 = require("ltn12")
local socket = require("socket")
local socketutil = require("socketutil")
local util = require("util")
local _ = require("gettext")
local N_ = _.ngettext
local T = require("ffi/util").template

local QUEUE_FILE = DataStorage:getSettingsDir() .. "/armaria_status.lua"
local KOSYNC_FILE = DataStorage:getSettingsDir() .. "/kosync.lua"
-- How long after a change to send, so a multi-book selection goes out together and the
-- tap's own screen update comes first.
local SEND_DELAY = 2

-- The UI the plugin was last started in (the file browser or a book), for Progress sync's
-- live settings.
local current_ui
local queue_settings
local sending = false

local function queueSettings()
    if not queue_settings then
        queue_settings = LuaSettings:open(QUEUE_FILE)
    end
    return queue_settings
end

-- Waiting statuses, oldest first: { document, status, name }.
local function pending()
    return queueSettings():readSetting("pending") or {}
end

local function savePending(list)
    queueSettings():saveSetting("pending", list)
    queueSettings():flush()
end

-- Progress sync's server and login; nil until it points at a custom server and is logged
-- in. The open book's Progress sync has the live settings (a login not yet written to
-- disk); in the file browser they come from its settings file.
local function target()
    local settings
    local kosync = current_ui and current_ui.kosync
    if kosync and kosync.settings then
        settings = kosync.settings
    else
        settings = LuaSettings:open(KOSYNC_FILE):readSetting("settings")
    end
    if not settings or not settings.custom_server or not settings.username or not settings.userkey then
        return nil
    end
    return {
        url = settings.custom_server:gsub("/+$", "") .. "/syncs/status",
        username = settings.username,
        userkey = settings.userkey,
    }
end

-- The HTTP status, or nil when the server couldn't be reached.
local function put(to, item)
    local body = JSON.encode({ document = item.document, status = item.status })
    socketutil:set_timeout(socketutil.LARGE_BLOCK_TIMEOUT, socketutil.LARGE_TOTAL_TIMEOUT)
    local code, headers = socket.skip(1, http.request({
        url = to.url,
        method = "PUT",
        headers = {
            ["Accept"] = "application/vnd.koreader.v1+json",
            ["Content-Type"] = "application/json",
            ["Content-Length"] = tostring(#body),
            ["x-auth-user"] = to.username,
            ["x-auth-key"] = to.userkey,
        },
        source = ltn12.source.string(body),
        sink = ltn12.sink.table({}),
    }))
    socketutil:reset_timeout()
    if headers == nil then
        return nil
    end
    return code
end

-- Sends what's waiting, in order. Stops at the first that can't go now (no connection, the
-- server failing, or a login Progress sync needs to fix) and keeps it and the rest. Any
-- other refusal would never succeed, so it's dropped. Returns how many are still waiting.
local function sendPending()
    local list = pending()
    if sending or #list == 0 then
        return #list
    end
    local to = target()
    if not to or not NetworkMgr:isOnline() then
        return #list
    end
    sending = true
    local kept = {}
    for i, item in ipairs(list) do
        local ok, code = pcall(put, to, item)
        if not ok then
            logger.warn("Armaria: sending a status failed:", code)
            code = nil
        end
        if code == nil or code >= 500 or code == 401 or code == 429 then
            logger.info("Armaria: statuses kept for later; the server answered", code)
            for j = i, #list do
                table.insert(kept, list[j])
            end
            break
        elseif code ~= 200 then
            logger.warn("Armaria: the server refused a status:", code, item.status, item.name)
        else
            logger.dbg("Armaria: sent", item.status, item.name)
        end
    end
    savePending(kept)
    sending = false
    return #kept
end

local function scheduleSend()
    UIManager:unschedule(sendPending)
    UIManager:scheduleIn(SEND_DELAY, sendPending)
end

-- A status set on a book: replaces any still waiting for it.
local function enqueue(file, status)
    local document = util.partialMD5(file)
    if not document then
        logger.warn("Armaria: can't read", file)
        return
    end
    local list = pending()
    for i = #list, 1, -1 do
        if list[i].document == document then
            table.remove(list, i)
        end
    end
    table.insert(list, { document = document, status = status, name = file:match("([^/]+)$") })
    savePending(list)
    scheduleSend()
end

-- Once per KOReader start (the plugin's file is loaded once; an instance is made for each
-- file browser and book). If KOReader renames the function, the plugin does nothing.
if type(BookList.setBookInfoCacheProperty) ~= "function" then
    logger.warn("Armaria: BookList.setBookInfoCacheProperty is missing; book statuses won't be sent")
elseif not BookList.armaria_status_sync then
    local setBookInfoCacheProperty = BookList.setBookInfoCacheProperty
    BookList.setBookInfoCacheProperty = function(file, prop_name, prop_value)
        setBookInfoCacheProperty(file, prop_name, prop_value)
        local status
        if prop_name == "status" and type(prop_value) == "string" then
            status = prop_value
        elseif prop_name == "been_opened" and prop_value == false then
            status = "new"
        end
        if status and file then
            -- Never let a problem here get in the way of KOReader's own status change.
            local ok, err = pcall(enqueue, file, status)
            if not ok then
                logger.warn("Armaria: couldn't keep a status:", err)
            end
        end
    end
    BookList.armaria_status_sync = true
end

local Armaria = WidgetContainer:extend{
    name = "armaria",
    is_doc_only = false,
}

function Armaria:init()
    current_ui = self.ui
    if self.ui.menu then
        self.ui.menu:registerToMainMenu(self)
    end
    -- Anything left from before (sent once Wi-Fi is on).
    scheduleSend()
end

function Armaria:onNetworkConnected()
    scheduleSend()
end

function Armaria:addToMainMenu(menu_items)
    menu_items.armaria_status = {
        text = _("Armaria status sync"),
        sorting_hint = "tools",
        sub_item_table = {
            {
                text_func = function()
                    local count = #pending()
                    return count == 0 and _("Nothing waiting to be sent")
                        or T(N_("Send now (1 book waiting)", "Send now (%1 books waiting)", count), count)
                end,
                enabled_func = function()
                    return #pending() > 0
                end,
                keep_menu_open = true,
                callback = function(touchmenu_instance)
                    if not target() then
                        UIManager:show(InfoMessage:new{
                            text = _("Set up Progress sync with your Armaria server first: Progress sync → Custom sync server, then Login."),
                        })
                        return
                    end
                    NetworkMgr:runWhenOnline(function()
                        local left = sendPending()
                        UIManager:show(InfoMessage:new{
                            text = left == 0 and _("Sent.")
                                or T(N_("1 book couldn't be sent. It will be tried again.",
                                    "%1 books couldn't be sent. They will be tried again.", left), left),
                            timeout = 3,
                        })
                        if touchmenu_instance then
                            touchmenu_instance:updateItems()
                        end
                    end)
                end,
            },
            {
                text = _("About"),
                keep_menu_open = true,
                callback = function()
                    UIManager:show(InfoMessage:new{
                        text = _([[The status you set on a book (Finished, Reading, On hold or Reset) is sent to your Armaria server, using the server and login from Progress sync. Changes made while Wi-Fi is off are sent when it's back on.]]),
                    })
                end,
            },
        },
    }
end

return Armaria
