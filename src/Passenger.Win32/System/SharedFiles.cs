using System.Diagnostics;

namespace Passenger.Win32;

/// <summary>Files several programs of the person's change: by one at a time, written whole beside where they go, so one that fails leaves what was there.</summary>
internal static class SharedFiles
{
    /// <summary>What a file only the person may use is made with, and a folder of such.</summary>
    private const UnixFileMode OfFile = UnixFileMode.UserRead | UnixFileMode.UserWrite, OfFolder = OfFile | UnixFileMode.UserExecute;

    /// <summary>Where what the person's apps share is: of no one app, and named after what a published one runs over.</summary>
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Passenger.WindowsForms");

    /// <summary>A folder only the person may open.</summary>
    public static void Make(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, OfFolder);
        }
    }

    /// <summary>Holds what a folder stands for against every other program of the person's, for as long as what it gives is open.</summary>
    /// <exception cref="IOException">Another holds it for too long.</exception>
    public static FileStream Hold(string folder)
    {
        const int Most = 5;
        Make(folder);
        long from = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return new FileStream(Path.Combine(folder, "lock"), Persons(FileMode.OpenOrCreate));
            }
            catch (IOException) when (Stopwatch.GetElapsedTime(from).TotalSeconds < Most)
            {
                Thread.Sleep(2);
            }
        }
    }

    /// <summary>The file itself where one is kept elsewhere and linked to, as with a person's dotfiles.</summary>
    public static string End(string file) => new FileInfo(file) is { LinkTarget: not null } link ? link.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? file : file;

    /// <summary>Writes a file whole, where a link leads if it is one; the rights of one that is there stay.</summary>
    /// <param name="isPersons">Whether only the person may ever read it, whatever its rights were.</param>
    public static void Write(string file, ReadOnlySpan<byte> bytes, bool isPersons)
    {
        string end = End(file), written = $"{end}.{Guid.NewGuid():N}.tmp";
        bool isThere = File.Exists(end);
        try
        {
            using (FileStream writes = isPersons || isThere ? new FileStream(written, Persons(FileMode.CreateNew)) : new FileStream(written, FileMode.CreateNew))
            {
                writes.Write(bytes);
            }
            if (isThere && !isPersons && !OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(written, File.GetUnixFileMode(end));
            }
            File.Move(written, end, overwrite: true);
        }
        finally
        {
            // Of a folder that isn't there it would fail anew, over what failed first.
            if (File.Exists(written))
            {
                File.Delete(written);
            }
        }
    }

    /// <summary>How a file only the person may read is opened to write, by this program alone.</summary>
    private static FileStreamOptions Persons(FileMode mode)
    {
        FileStreamOptions options = new() { Mode = mode, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OfFile;
        }
        return options;
    }
}
