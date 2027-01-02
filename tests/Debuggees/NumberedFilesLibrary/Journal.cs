using Microsoft.VisualBasic;

namespace NumberedFilesLibrary;

/// <summary>Files a library opens by numbers of its own.</summary>
public static class Journal
{
    public static int Open(string path, OpenMode mode = OpenMode.Output)
    {
        int number = FileSystem.FreeFile();
        FileSystem.FileOpen(number, path, mode);
        return number;
    }

    /// <summary>Opening is the last it does, which an optimized build may leave this method for.</summary>
    public static void OpenLast(int number, string path, OpenMode mode, OpenAccess access, OpenShare share, int recordLength) => FileSystem.FileOpen(number, path, mode, access, share, recordLength);

    /// <summary>As closing is.</summary>
    public static void CloseLast(int[] numbers) => FileSystem.FileClose(numbers);

    public static void Write(int number, string line) => FileSystem.PrintLine(number, line);

    public static string Read(int number) => FileSystem.LineInput(number);

    /// <summary>All of the library's, and no one else's.</summary>
    public static void CloseAll() => FileSystem.FileClose();
}
