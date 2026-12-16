--[[
KOReader user patch for Kobo: make Wi-Fi work when a network is saved only in KOReader,
with nothing saved in the Kobo's own software.

Install: copy this file to koreader/patches/ on the device and restart KOReader.
Undo: delete the file and restart KOReader.

On a Kobo, KOReader starts wpa_supplicant with the Kobo's own configuration. When that
configuration has no network, two things go wrong:

1. Turning Wi-Fi on. The radio is not ready to scan for about a second after it is powered up.
   With no network to look for, wpa_supplicant drops the failed scan and reports itself as
   inactive, which KOReader reads as "the scan is finished". The network list comes back empty,
   so KOReader shows "Connection failed" and an empty list. Anything that turns Wi-Fi on by
   itself (progress sync, for one) fails the same way.

   Fix: when a scan comes back empty, keep scanning for a few seconds before believing it.

2. "Restore Wi-Fi connection on resume". The background restore never uses the networks saved
   in KOReader. It starts wpa_supplicant and waits for it to connect by itself, which it cannot
   do without a network.

   Fix: once wpa_supplicant is up for a background restore, give it KOReader's saved networks.
   They are added to the running wpa_supplicant only: nothing is written to the Kobo's own
   configuration, and they are gone as soon as Wi-Fi is turned off.
]]

local Device = require("device")
if not Device:isKobo() then
    return
end

local UIManager = require("ui/uimanager")
local ffiutil = require("ffi/util")
local lfs = require("libs/libkoreader-lfs")
local logger = require("logger")
local time = require("ui/time")

-- How long to keep scanning after an empty result, and how long to wait between scans.
local EMPTY_SCAN_RETRY_FOR = time.s(6)
local EMPTY_SCAN_RETRY_EVERY_US = 300 * 1000
-- KOReader itself scans a second time right after an empty result.
-- Once we have given up, let a scan that follows this closely through without retrying again.
local EMPTY_SCAN_GAVE_UP_FOR = time.s(3)

-- How long to wait for wpa_supplicant to come up during a background restore (80 x 250 ms).
local RESTORE_POLL_EVERY_S = 0.25
local RESTORE_POLL_MAX = 80

-- Adds one network saved in KOReader to the running wpa_supplicant, the same way KOReader does
-- when it connects from its own network list.
local function addNetwork(wcli, network)
    local bin_to_hex = require("ffi/sha2").bin_to_hex

    local id = wcli:addNetwork()
    if id == nil or id == "FAIL" then
        return false
    end

    -- wpa_supplicant answers "FAIL" when it refuses a value
    local function refused(reply)
        return reply == nil or reply == "FAIL"
    end

    local reply = wcli:setNetwork(id, "ssid", bin_to_hex(network.ssid))
    if not refused(reply) then
        if #network.password == 0 then
            -- An open network
            reply = wcli:setNetwork(id, "key_mgmt", "NONE")
        else
            local psk = network.psk
            if not psk then
                local crypto = require("ffi/crypto")
                psk = bin_to_hex(crypto.pbkdf2_hmac_sha1(network.password, network.ssid, 4096, 32))
            end
            reply = wcli:setNetwork(id, "psk", psk)
        end
    end
    if refused(reply) then
        wcli:removeNetwork(id)
        return false
    end

    wcli:enableNetworkByID(id)
    return true
end

-- Gives the running wpa_supplicant every network saved in KOReader that it does not have yet.
-- Returns false while wpa_supplicant is not up yet.
local function addSavedNetworks(NetworkMgr)
    local ctrl_interface = NetworkMgr.wpa_supplicant and NetworkMgr.wpa_supplicant.ctrl_interface
    if not ctrl_interface or lfs.attributes(ctrl_interface, "mode") == nil then
        return false
    end

    local WpaClient = require("lj-wpaclient/wpaclient")
    local wcli = WpaClient.new(ctrl_interface)
    if not wcli then
        return false
    end

    local configured = wcli:listNetworks()
    if not configured then
        wcli:close()
        return false
    end
    local known = {}
    for _, network in ipairs(configured) do
        if network.ssid then
            known[network.ssid] = true
        end
    end

    local added = 0
    for _, network in pairs(NetworkMgr:getAllSavedNetworks().data) do
        if type(network) == "table" and network.ssid and network.password and not known[network.ssid] then
            if addNetwork(wcli, network) then
                added = added + 1
            else
                logger.warn("Wi-Fi patch: could not give a saved network to wpa_supplicant")
            end
        end
    end
    wcli:close()

    logger.info("Wi-Fi patch: gave", added, "saved network(s) to wpa_supplicant for the background restore")
    return true
end

local function patch(NetworkMgr, restore_in_progress)
    if NetworkMgr._koreader_saved_networks_patch then
        return
    end
    NetworkMgr._koreader_saved_networks_patch = true

    -- 1. Don't believe an empty scan straight away.
    local getNetworkList = NetworkMgr.getNetworkList
    local gave_up_at
    NetworkMgr.getNetworkList = function(self)
        local list, err = getNetworkList(self)
        if list == nil or #list > 0 then
            return list, err
        end

        local started_at = time.now()
        if gave_up_at and started_at - gave_up_at < EMPTY_SCAN_GAVE_UP_FOR then
            return list, err
        end

        local scans = 1
        repeat
            ffiutil.usleep(EMPTY_SCAN_RETRY_EVERY_US)
            scans = scans + 1
            list, err = getNetworkList(self)
            if list == nil or #list > 0 then
                logger.info("Wi-Fi patch: the first scan was empty, scan", scans, "was not")
                return list, err
            end
        until time.now() - started_at >= EMPTY_SCAN_RETRY_FOR

        logger.info("Wi-Fi patch: still no networks after", scans, "scans, giving up")
        gave_up_at = time.now()
        return list, err
    end

    -- 2. Let the background restore connect to the networks saved in KOReader.
    local restoreWifiAsync = NetworkMgr.restoreWifiAsync
    local turnOffWifi = NetworkMgr.turnOffWifi
    local poll

    local function stopPolling()
        if poll then
            UIManager:unschedule(poll)
            poll = nil
        end
    end

    -- Waits for wpa_supplicant to come up, then gives it the networks saved in KOReader.
    local function giveSavedNetworksWhenUp(self)
        stopPolling()
        local polls = 0
        poll = function()
            polls = polls + 1
            if addSavedNetworks(self) then
                poll = nil
            elseif polls >= RESTORE_POLL_MAX then
                logger.warn("Wi-Fi patch: wpa_supplicant never came up, no saved networks given to it")
                poll = nil
            else
                UIManager:scheduleIn(RESTORE_POLL_EVERY_S, poll)
            end
        end
        UIManager:scheduleIn(RESTORE_POLL_EVERY_S, poll)
    end

    NetworkMgr.restoreWifiAsync = function(self)
        -- The stock restore: powers up Wi-Fi, starts wpa_supplicant, waits for it to connect,
        -- then asks for an address. It does all that in the background and returns at once.
        restoreWifiAsync(self)
        giveSavedNetworksWhenUp(self)
    end

    -- Wi-Fi was turned off while a restore was still waiting for wpa_supplicant: stop waiting.
    NetworkMgr.turnOffWifi = function(self, complete_callback)
        stopPolling()
        return turnOffWifi(self, complete_callback)
    end

    -- A background restore was started before this patch was applied: help that one along too.
    if restore_in_progress then
        giveSavedNetworksWhenUp(NetworkMgr)
    end

    logger.info("Wi-Fi patch: applied")
end

-- The network manager sets itself up, and may start a background restore, the first time it is
-- loaded. Patch it as part of that setup, or right now if it is already loaded.
local NetworkMgr = package.loaded["ui/network/manager"]
if NetworkMgr then
    patch(NetworkMgr, NetworkMgr.pending_connectivity_check and not NetworkMgr.pending_connection)
else
    local initNetworkManager = Device.initNetworkManager
    Device.initNetworkManager = function(self, network_mgr)
        initNetworkManager(self, network_mgr)
        patch(network_mgr)
    end
end
