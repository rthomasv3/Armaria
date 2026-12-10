namespace Armaria.Server.DataAccess.Data;

// A user as the admin's Users tab lists them.
public sealed class UserSummaryData
{
    public long Id { get; set; }
    public string Username { get; set; }
    public UserRole Role { get; set; }
    // The admin's switch (admins may upload whatever it says).
    public bool CanUpload { get; set; }
    // Unix milliseconds UTC.
    public long CreatedAt { get; set; }
    // The newest last-used time of the user's devices; null when they've never signed in.
    public long? LastActiveAt { get; set; }
    // Their e-readers (devices with a device password).
    public int EReaders { get; set; }
}
