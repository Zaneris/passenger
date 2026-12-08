using System.Diagnostics;

namespace Passenger.Core;

/// <summary>A temporary folder of its own for one of Passenger's own programs (what the helper host runs, the project
/// host), taken as the program starts, never started with. A .NET runtime makes its diagnostic port's socket and its
/// debugger's pipes in the TMPDIR it starts with, and no socket where that folder leaves its name no room in the 104
/// bytes macOS gives a socket's path (108 on Linux), as a folder in the user's own does. So off Windows the program
/// starts with this process's TMPDIR, where the diagnostics tools and a debugger look for it, its own folder named in
/// <see cref="Variable"/>; on Windows, whose runtime names its pipes for the process alone, with the folder itself.
/// Framework-free, linked into each program that takes one.</summary>
public static class HelperTemporary
{
    /// <summary>The variable naming the temporary folder a program takes as it starts (<see cref="Take"/>).</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_HELPER_TMPDIR";

    /// <summary>A start of such a program given <paramref name="folder"/> as its temporary folder.</summary>
    public static void Give(ProcessStartInfo start, string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            start.Environment["TMP"] = folder;
            start.Environment["TEMP"] = folder;
        }
        else
        {
            start.Environment[Variable] = folder;
        }
    }

    /// <summary>Makes the folder this program's start named (<see cref="Give"/>) its temporary folder, which what it starts
    /// inherits as theirs: first in its Main, before anything asks for one.</summary>
    public static void Take()
    {
        if (!OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } own)
        {
            OwnEnvironment.Set("TMPDIR", own);
            OwnEnvironment.Set(Variable, null);
        }
    }
}
