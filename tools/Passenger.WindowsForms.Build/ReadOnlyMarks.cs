namespace Passenger.WindowsForms.Build;

/// <summary>The read-only mark on a build's own copies of files that have it in the sources, as source control may leave every one: a file
/// with it is written over by nobody, and deleted by nobody on Windows.</summary>
internal static class ReadOnlyMarks
{
    private static readonly EnumerationOptions Whole = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };

    /// <summary>Takes it off every file below a folder, none of them one a link leads to; nothing where there is no such folder.</summary>
    public static void TakeOff(string folder)
    {
        foreach (FileInfo file in Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("*", Whole).Where(each => each.IsReadOnly) : [])
        {
            file.IsReadOnly = false;
        }
    }
}
