namespace Armaria.Server.Services.Abstractions;

public interface ILookupQueue
{
    // Asks for a lookup run soon: failed editions are retried, then pending ones looked
    // up. Calls while a run is already due are merged into it.
    void Wake();
}
