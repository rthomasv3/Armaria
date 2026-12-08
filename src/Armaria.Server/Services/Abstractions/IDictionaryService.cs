using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// The reader's dictionary:
// definitions from WordNet 3.1 for a selected word or short phrase. Nothing per user or book.
public interface IDictionaryService
{
    DictionaryResult Lookup(string text);
}
