using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.Logging.Abstractions;

namespace Armaria.Server.Live;

// The open live-updates connections, and sending hints to the right ones. A hint is a
// small JSON text message; a connection that's gone or slow just misses it, and the app
// fetches everything again when it reconnects.
//   {"type":"scan","libraryId":3}                               admins
//   {"type":"books","added":[..],"updated":[..],"removed":[..]}  per user, batched
//   {"type":"libraries"}                                          everyone
//   {"type":"progress","bookIds":[..],"devices":{"7":[2]}}      that user only, batched
//   {"type":"account"}                                            that user only: who they are changed
// A user's connections are closed when their sessions end (deleted, password reset or
// changed elsewhere, or the device removed), so an open app finds out it's signed out.
// Book and progress changes are collected for BatchDelay and sent as one hint each, so a
// scan importing thousands of books is a steady trickle and a run of page turns is one
// progress hint. Before sending, each user's added and updated ids are narrowed to the
// books they can see (one query per user), so a hint never names a book they can't see.
// Progress hints only ever go to the user whose progress it is. "devices" lists, for each
// book whose changes in the batch were all place saves, the devices they came from (book
// id -> device ids): the device that saved gets the hint like every other, so its other
// pages update, and a reader open on it can tell the change is its own. A book with any
// other change (a status) isn't listed.
public sealed class LiveHub : ILiveHints, IDisposable
{
    public static readonly TimeSpan BatchDelay = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<long, LiveConnection> _connections = new ConcurrentDictionary<long, LiveConnection>();
    private readonly IBookRepository _books;
    private readonly ILogService _log;
    private readonly TimeProvider _time;
    private readonly object _batchLock = new object();
    private BookBatch _batch = new BookBatch();
    // User id -> book id -> who changed it.
    private Dictionary<long, Dictionary<long, ProgressChange>> _progress = new Dictionary<long, Dictionary<long, ProgressChange>>();
    private ITimer _timer;
    private long _nextId;

    public LiveHub(IBookRepository books, ILogService log, TimeProvider time)
    {
        _books = books;
        _log = log;
        _time = time;
    }

    public int Count => _connections.Count;

    // Tracks a connection until the returned id is passed to Remove.
    public long Add(WebSocket socket, long userId, long sessionId, long deviceId, bool admin)
    {
        long id = Interlocked.Increment(ref _nextId);
        _connections[id] = new LiveConnection(socket, userId, sessionId, deviceId, admin);
        return id;
    }

    public void Remove(long id)
    {
        _connections.TryRemove(id, out _);
    }

    public void ScanChanged(long libraryId)
    {
        // Only numbers go in, so messages are written by hand.
        Broadcast($"{{\"type\":\"scan\",\"libraryId\":{libraryId}}}", adminsOnly: true);
    }

    public void LibrariesChanged()
    {
        Broadcast("{\"type\":\"libraries\"}", adminsOnly: false);
    }

    public void AccountChanged(long userId, bool admin)
    {
        byte[] message = Encoding.UTF8.GetBytes("{\"type\":\"account\"}");
        foreach (LiveConnection connection in _connections.Values)
        {
            if (connection.UserId == userId)
            {
                connection.Admin = admin;
                _ = SendAsync(connection, message);
            }
        }
    }

    public void SessionsEnded(long userId, long? keepSessionId = null)
    {
        foreach (LiveConnection connection in _connections.Values)
        {
            if (connection.UserId == userId && connection.SessionId != keepSessionId)
            {
                // Aborting ends the connection's receive loop, which removes it; the app's
                // reconnect then finds the session gone.
                connection.Socket.Abort();
            }
        }
    }

    public void DeviceRemoved(long deviceId)
    {
        foreach (LiveConnection connection in _connections.Values)
        {
            if (connection.DeviceId == deviceId)
            {
                connection.Socket.Abort();
            }
        }
    }

    public void BooksAdded(params IEnumerable<long> bookIds)
    {
        Collect(bookIds, (batch, id) => batch.Add(id));
    }

    public void BooksUpdated(params IEnumerable<long> bookIds)
    {
        Collect(bookIds, (batch, id) => batch.Update(id));
    }

    public void BooksRemoved(params IEnumerable<long> bookIds)
    {
        Collect(bookIds, (batch, id) => batch.Remove(id));
    }

    public void ProgressChanged(long userId, long bookId, long? deviceId = null)
    {
        lock (_batchLock)
        {
            if (!_progress.TryGetValue(userId, out Dictionary<long, ProgressChange> books))
            {
                books = new Dictionary<long, ProgressChange>();
                _progress[userId] = books;
            }
            if (!books.TryGetValue(bookId, out ProgressChange change))
            {
                change = new ProgressChange();
                books[bookId] = change;
            }
            if (deviceId == null)
            {
                change.Unnamed = true;
            }
            else
            {
                change.Devices.Add(deviceId.Value);
            }
            StartTimer();
        }
    }

    // Sends what's been collected now (the timer calls it after BatchDelay).
    public void Flush()
    {
        // Anything collected from here on starts the next batch's timer.
        lock (_batchLock)
        {
            _timer?.Dispose();
            _timer = null;
        }

        HashSet<long> users = new HashSet<long>();
        foreach (LiveConnection connection in _connections.Values)
        {
            users.Add(connection.UserId);
        }

        // Taken first, so the books query below can't make them wait for the next batch.
        Dictionary<long, byte[]> progress = Encode(TakeProgressHints());
        Dictionary<long, byte[]> books = new Dictionary<long, byte[]>();
        try
        {
            books = Encode(TakeBooksHints(users));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A database error loses this batch's hints; pages catch up on their next fetch.
            _log.Error("Couldn't work out who to send a books hint to.", e);
        }

        foreach (LiveConnection connection in _connections.Values)
        {
            if (books.TryGetValue(connection.UserId, out byte[] message))
            {
                _ = SendAsync(connection, message);
            }
            if (progress.TryGetValue(connection.UserId, out message))
            {
                _ = SendAsync(connection, message);
            }
        }
    }

    // Empties the progress batch and gives each user's "progress" hint, with that user's own
    // book ids only, and the devices behind the books that only had place saves.
    public Dictionary<long, string> TakeProgressHints()
    {
        Dictionary<long, Dictionary<long, ProgressChange>> batch;
        lock (_batchLock)
        {
            batch = _progress;
            _progress = new Dictionary<long, Dictionary<long, ProgressChange>>();
        }

        Dictionary<long, string> hints = new Dictionary<long, string>();
        foreach (KeyValuePair<long, Dictionary<long, ProgressChange>> user in batch)
        {
            List<long> bookIds = Sorted(new HashSet<long>(user.Value.Keys));
            List<string> devices = new List<string>();
            foreach (long bookId in bookIds)
            {
                ProgressChange change = user.Value[bookId];
                if (!change.Unnamed)
                {
                    devices.Add($"\"{bookId}\":[{string.Join(",", Sorted(change.Devices))}]");
                }
            }
            hints[user.Key] = $"{{\"type\":\"progress\",\"bookIds\":[{string.Join(",", bookIds)}],\"devices\":{{{string.Join(",", devices)}}}}}";
        }
        return hints;
    }

    // Empties the batch and gives each user's "books" hint: the added and updated ids they
    // can see, and every removed id. Users with nothing to hear about get none.
    public Dictionary<long, string> TakeBooksHints(IEnumerable<long> userIds)
    {
        BookBatch batch;
        lock (_batchLock)
        {
            batch = _batch;
            _batch = new BookBatch();
        }

        Dictionary<long, string> hints = new Dictionary<long, string>();
        if (!batch.IsEmpty)
        {
            List<long> changed = new List<long>(batch.Added);
            changed.AddRange(batch.Updated);
            List<long> removed = Sorted(batch.Removed);
            foreach (long userId in userIds)
            {
                HashSet<long> visible = changed.Count == 0 ? new HashSet<long>() : _books.GetVisibleIds(changed, userId);
                List<long> added = Sorted(batch.Added, visible);
                List<long> updated = Sorted(batch.Updated, visible);
                if (added.Count > 0 || updated.Count > 0 || removed.Count > 0)
                {
                    hints[userId] = $"{{\"type\":\"books\",\"added\":[{string.Join(",", added)}],"
                        + $"\"updated\":[{string.Join(",", updated)}],\"removed\":[{string.Join(",", removed)}]}}";
                }
            }
        }
        return hints;
    }

    public void Dispose()
    {
        lock (_batchLock)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    private static List<long> Sorted(HashSet<long> ids, HashSet<long> only = null)
    {
        List<long> list = new List<long>();
        foreach (long id in ids)
        {
            if (only == null || only.Contains(id))
            {
                list.Add(id);
            }
        }
        list.Sort();
        return list;
    }

    private void Collect(IEnumerable<long> bookIds, Action<BookBatch, long> add)
    {
        lock (_batchLock)
        {
            foreach (long id in bookIds)
            {
                add(_batch, id);
            }
            if (!_batch.IsEmpty)
            {
                StartTimer();
            }
        }
    }

    // Called holding _batchLock: the first change of a batch starts its BatchDelay.
    private void StartTimer()
    {
        _timer ??= _time.CreateTimer(_ => Flush(), null, BatchDelay, Timeout.InfiniteTimeSpan);
    }

    private static Dictionary<long, byte[]> Encode(Dictionary<long, string> hints)
    {
        Dictionary<long, byte[]> messages = new Dictionary<long, byte[]>();
        foreach (KeyValuePair<long, string> hint in hints)
        {
            messages[hint.Key] = Encoding.UTF8.GetBytes(hint.Value);
        }
        return messages;
    }

    private void Broadcast(string message, bool adminsOnly)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(message);
        foreach (LiveConnection connection in _connections.Values)
        {
            if (!adminsOnly || connection.Admin)
            {
                _ = SendAsync(connection, bytes);
            }
        }
    }

    // Sends one at a time per connection (a WebSocket allows one send at a time). Never
    // throws: a failed send means the connection is closing, and its own loop removes it.
    private async Task SendAsync(LiveConnection connection, byte[] message)
    {
        try
        {
            await connection.Sending.WaitAsync();
            try
            {
                if (connection.Socket.State == WebSocketState.Open)
                {
                    using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await connection.Socket.SendAsync(message, WebSocketMessageType.Text, true, timeout.Token);
                }
            }
            finally
            {
                connection.Sending.Release();
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            _log.Debug($"A live-updates hint wasn't delivered: {e.Message}");
        }
    }

    // One batch of book changes, each id in one set: a book added and then changed is
    // still just added; one removed is only removed, whatever came before.
    // One book's progress changes in a batch: the devices its place saves came from, and
    // whether anything else changed it too.
    private sealed class ProgressChange
    {
        public HashSet<long> Devices { get; } = new HashSet<long>();
        public bool Unnamed { get; set; }
    }

    private sealed class BookBatch
    {
        public HashSet<long> Added { get; } = new HashSet<long>();
        public HashSet<long> Updated { get; } = new HashSet<long>();
        public HashSet<long> Removed { get; } = new HashSet<long>();

        public bool IsEmpty => Added.Count == 0 && Updated.Count == 0 && Removed.Count == 0;

        public void Add(long id)
        {
            Removed.Remove(id);
            Updated.Remove(id);
            Added.Add(id);
        }

        public void Update(long id)
        {
            if (!Added.Contains(id) && !Removed.Contains(id))
            {
                Updated.Add(id);
            }
        }

        public void Remove(long id)
        {
            Added.Remove(id);
            Updated.Remove(id);
            Removed.Add(id);
        }
    }

    private sealed class LiveConnection
    {
        public WebSocket Socket { get; }
        public long UserId { get; }
        public long SessionId { get; }
        public long DeviceId { get; }
        // Changes with the user's role (AccountChanged).
        public bool Admin { get; set; }
        public SemaphoreSlim Sending { get; } = new SemaphoreSlim(1, 1);

        public LiveConnection(WebSocket socket, long userId, long sessionId, long deviceId, bool admin)
        {
            Socket = socket;
            UserId = userId;
            SessionId = sessionId;
            DeviceId = deviceId;
            Admin = admin;
        }
    }
}
