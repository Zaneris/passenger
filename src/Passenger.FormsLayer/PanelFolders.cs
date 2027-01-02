using Passenger.WindowsForms;

namespace Passenger.FormsLayer;

/// <summary>Where the system's panel for files opens. What a program asks for holds, but for a drive's bare root, as Windows' own sample
/// names it, and a folder on a drive that holds nothing: a person would see an empty folder deep in a hidden one, and never find
/// what was saved there. Then it is where the person was last in this program's panels, else their documents.</summary>
internal static class PanelFolders
{
    /// <summary>The file the last folder is kept in, in the program's own among the person's app data.</summary>
    private const string FileName = "panel-folder.txt";

    private static string? last;

    private static string Kept => Path.Combine(Here.Places.Drives, FileName);

    public static string? Start(string? asked)
    {
        if (asked is not null && Directory.Exists(asked) && !IsBare(asked))
        {
            return asked;
        }
        last ??= Read();
        return new[] { last, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Here.Places.Home }.FirstOrDefault(Directory.Exists);
    }

    /// <summary>The person chose something in a folder.</summary>
    public static void Used(string folder)
    {
        if (folder == last)
        {
            return;
        }
        last = folder;
        try
        {
            Directory.CreateDirectory(Here.Places.Drives);
            File.WriteAllText(Kept, folder);
        }
        catch (Exception unkept) when (unkept is IOException or UnauthorizedAccessException)
        {
            // It holds until the program ends then.
        }
    }

    private static bool IsBare(string folder)
    {
        const int Root = 3;
        string shown = Here.Shown(Path.TrimEndingDirectorySeparator(folder));
        if (!WindowsPath.HasDrive(shown))
        {
            return false;
        }
        try
        {
            return shown.Length <= Root || !Directory.EnumerateFileSystemEntries(folder).Any();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static string? Read()
    {
        try
        {
            return File.Exists(Kept) ? File.ReadAllText(Kept) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
