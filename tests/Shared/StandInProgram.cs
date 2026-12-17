namespace Passenger.TestTables;

/// <summary>A file standing in for a program, which a search for one passes over on macOS and Linux unless the person may
/// run it. Linked into both test projects.</summary>
public static class StandInProgram
{
    /// <summary>The text written at a path, its folder made first, the person's to run; its path.</summary>
    public static string Write(string path, string text = "") => Write(path, System.Text.Encoding.UTF8.GetBytes(text));

    /// <summary>The bytes written at a path, its folder made first, the person's to run; its path.</summary>
    public static string Write(string path, byte[] program)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, program);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return path;
    }
}
