namespace Passenger.Tests;

/// <summary>What a Windows Forms app run off Windows keeps in a folder of its name among the person's app data: its drives ("Drive C") and
/// the file its author is to read; and the registry they share. A test's app has a home of the test's for them.</summary>
internal static class PersonsFormsApps
{
    private const string Log = "passenger-forms.log", Drives = "Drive ?";

    /// <summary>The person's own, before the run gives itself others.</summary>
    private static readonly string Data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);

    /// <summary>The registry the person's apps share.</summary>
    private static readonly string Registry = Path.Combine(Data, "Passenger.WindowsForms", "Registry");

    public static PersonsFolders Held { get; } = new(Kept, "What Windows Forms apps keep among the person's own app data", "by an app a test started in the person's home, or by one run by hand meanwhile",
        "Give the app a home of the test's (FormsAppRun.AtHome)");

    private static IEnumerable<string> Kept() => OperatingSystem.IsWindows() || !Directory.Exists(Data) ? []
        : Directory.EnumerateDirectories(Data).Where(folder => File.Exists(Path.Combine(folder, Log)) || HasDrive(folder)).Concat(Directory.Exists(Registry) ? [Registry] : []);

    /// <summary>Whether a folder has a drive in it; one that may not be read is no app's of a test's.</summary>
    private static bool HasDrive(string folder)
    {
        try
        {
            return Directory.EnumerateDirectories(folder, Drives).Any();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
