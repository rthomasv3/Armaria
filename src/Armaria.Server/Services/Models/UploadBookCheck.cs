namespace Armaria.Server.Services.Models;

// Whether a book can be given another file.
public sealed class UploadBookCheck
{
    // False when there's no such book in the library, for this user.
    public bool Found { get; set; }
    // Why it can't, in a sentence for the person uploading; null when it can.
    public string Problem { get; set; }
}
