using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// The reader's dictionary, for any signed-in user: nothing in it is per user or book.
public static class DictionaryEndpoints
{
    public static void MapDictionaryEndpoints(this WebApplication app)
    {
        app.MapGet("/api/dictionary/v1", Define);
    }

    // GET /api/dictionary/v1?word=... - definitions of a word or a phrase of up to 3 words.
    public static IResult Define(IDictionaryService dictionary, string word = null)
    {
        DictionaryResult lookup = dictionary.Lookup(word);
        IResult result;
        switch (lookup.Status)
        {
            case DictionaryStatus.Success:
                result = Results.Ok(ToResponse(lookup));
                break;
            case DictionaryStatus.InvalidWord:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-word",
                    $"The word is a word or a phrase of up to {DictionaryService.MaxWords} words, at most {DictionaryService.MaxLength} characters.");
                break;
            default:
                result = ApiProblems.Create(StatusCodes.Status503ServiceUnavailable, "dictionary-unavailable",
                    "The dictionary database is missing from the server.");
                break;
        }
        return result;
    }

    private static DefinitionResponse ToResponse(DictionaryResult lookup)
    {
        DefinitionResponse response = new DefinitionResponse { Word = lookup.Word, Entries = new List<DefinitionEntryResponse>() };
        foreach (DictionaryEntry entry in lookup.Entries)
        {
            DefinitionEntryResponse entryResponse = new DefinitionEntryResponse { Headword = entry.Headword, Groups = new List<DefinitionGroupResponse>() };
            foreach (DictionaryGroup group in entry.Groups)
            {
                DefinitionGroupResponse groupResponse = new DefinitionGroupResponse { PartOfSpeech = group.PartOfSpeech, Senses = new List<DefinitionSenseResponse>() };
                foreach (DictionarySense sense in group.Senses)
                {
                    groupResponse.Senses.Add(new DefinitionSenseResponse { Definition = sense.Definition, Examples = sense.Examples });
                }
                entryResponse.Groups.Add(groupResponse);
            }
            response.Entries.Add(entryResponse);
        }
        return response;
    }
}
