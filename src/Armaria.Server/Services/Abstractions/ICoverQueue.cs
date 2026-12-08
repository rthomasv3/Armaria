using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Abstractions;

// Covers waiting for their three sizes. In memory: the cover rows themselves are the
// durable record (processed_at NULL), and the worker refills the queue from them at startup.
public interface ICoverQueue
{
    // A cover row just saved with its original. Queuing one twice does nothing.
    void Enqueue(CoverData cover);
}
