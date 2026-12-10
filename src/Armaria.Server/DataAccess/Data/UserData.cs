namespace Armaria.Server.DataAccess.Data;

public sealed class UserData
{
    public long Id { get; set; }
    public string Username { get; set; }
    // Self-describing PHC string ($pbkdf2-sha256$i=...$salt$hash).
    public string PasswordHash { get; set; }
    public UserRole Role { get; set; }
    // The admin's switch: may add files to libraries from the app. Admins always may,
    // whatever this says (IPermissionService decides).
    public bool CanUpload { get; set; }
    // Unix milliseconds UTC.
    public long CreatedAt { get; set; }
}
