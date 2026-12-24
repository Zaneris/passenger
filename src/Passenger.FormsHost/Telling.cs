using Microsoft.Win32.SafeHandles;
using Passenger.WindowsForms;

namespace Passenger.FormsHost;

/// <summary>What a program's author is to know: said on its error output, and where nobody reads that, as with an app started from the
/// desktop, in a file too, for a person to hand on. It names functions and the program's methods, never what the person gave it.</summary>
internal static class Telling
{
    /// <summary>The file's name, in the program's own folder among the person's app data.</summary>
    private const string FileName = "passenger-forms.log";

    private static readonly Lock Writing = new();

    /// <summary>The file, made anew by the first line of a start; none where the error output is read, or it can't be made.</summary>
    private static readonly Lazy<StreamWriter?> Kept = new(Made);

    public static void Say(string line)
    {
        Console.Error.WriteLine(line);
        lock (Writing)
        {
            Kept.Value?.WriteLine(line);
        }
    }

    private static StreamWriter? Made()
    {
        if (IsRead())
        {
            return null;
        }
        try
        {
            Directory.CreateDirectory(Here.Places.Drives);
            return new StreamWriter(Path.Combine(Here.Places.Drives, FileName), append: false) { AutoFlush = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Whether somebody has the error output: a terminal, a file or a program that takes it (Passenger's Run window). The one
    /// device that is no terminal is that which keeps nothing, and a socket is the system's journal.</summary>
    private static bool IsRead()
    {
        const int ErrorOutput = 2;
        using SafeFileHandle output = new(ErrorOutput, ownsHandle: false);
        return !Console.IsErrorRedirected || output.Type is not (FileHandleType.CharacterDevice or FileHandleType.Socket);
    }
}
