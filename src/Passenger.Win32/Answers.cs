using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>A class whose public static methods each answer the Win32 function of its name: native code reaches one through
/// the entry Passenger.Analyzers' Win32Entries writes for it.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class AnswersAttribute : Attribute
{
    /// <summary>What a function of the class answers where its answer threw: its library's word for a failure.</summary>
    public int Failed { get; init; }
}

/// <summary>A function answered the same whatever it is asked, as what it speaks of is not here: the author of a
/// program that calls it by hand is told so.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SameAttribute : Attribute;

/// <summary>A function Windows does in the program's own mode: what the program's code throws while it is called goes on to whoever called the function, as
/// FormsExceptionsTests has asked of Windows. Out of any other, which its kernel calls that code from, none does (<see cref="Failures.Leaves"/>).</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class HandsOnAttribute : Attribute;

/// <summary>A parameter behind which a text may lie though its type doesn't say so, as a message's second: where a program hands an address of its own there and means letters of
/// one byte, the package's build step gives it the function of that kind.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
internal sealed class HasTextAttribute : Attribute;

/// <summary>A place a function of one byte a letter gives a text in, or what it calls back with one. It is there once more for each of these .NET reads back itself, by the function's name
/// and their places among its parameters: off Windows .NET takes UTF-8 for it (<see cref="OneByte.IsTurned"/>).</summary>
[AttributeUsage(AttributeTargets.Parameter)]
internal sealed class GivesTextAttribute : Attribute;

/// <summary>The answers put in place of the system libraries a program names in its P/Invokes: the native library whose
/// exports are the functions answered, its table filled once.</summary>
public static unsafe class Answers
{
    private static readonly Lock Starting = new();
    private static nint library;

    /// <summary>The native library's file name on this system.</summary>
    public static string FileName => OperatingSystem.IsMacOS() ? "libpassenger_win32.dylib" : "libpassenger_win32.so";

    /// <summary>Loads the native library at a path and fills its table, once: every later call leaves it as it is.</summary>
    public static void Start(string path)
    {
        lock (Starting)
        {
            if (library == 0)
            {
                nint loaded = NativeLibrary.Load(path);
                nint* table = ((delegate* unmanaged<nint, nint*>)NativeLibrary.GetExport(loaded, "passenger_win32_table"))(Entries.Count);
                Entries.Fill(table);
                table[Entries.Count] = Unanswered.Start(NativeLibrary.GetExport(loaded, "passenger_win32_lost"));
                library = loaded;
            }
        }
    }

    /// <summary>The library a P/Invoke names where it is one of the system's answered, C's own as this system has it, else zero.</summary>
    public static nint Library(string name) => WindowsLibraries.Has(name) ? library : name.Equals("msvcrt.dll", StringComparison.OrdinalIgnoreCase) || name.Equals("msvcrt", StringComparison.OrdinalIgnoreCase) ? OfC.Value : 0;

    private static readonly Lazy<nint> OfC = new(() => NativeLibrary.TryLoad(OperatingSystem.IsMacOS() ? "/usr/lib/libSystem.B.dylib" : "libc.so.6", out nint found) ? found : 0);

    /// <summary>Where a path lies that the program gives, and how one it is answered with is written: as they are, unless what runs the
    /// program reads Windows' paths (Passenger.WindowsForms' Here).</summary>
    public static Func<string, string> PathAt { get; set; } = path => path;

    /// <summary><see cref="PathAt"/> for a file that is to be written, whose folder may have to be made first.</summary>
    public static Func<string, string> PathInto { get; set; } = path => path;

    public static Func<string, string> PathShown { get; set; } = path => path;

    /// <summary>The program's own path as it is told it; what runs it may know another for it than the system does.</summary>
    public static Func<string?> ProgramPath { get; set; } = () => Environment.ProcessPath;

    /// <summary>Where the system's panel for files opens, given the folder the program asks for, if any; and a folder the person chose
    /// something in, for the next.</summary>
    public static Func<string?, string?> PanelStart { get; set; } = folder => folder;

    public static Action<string> PanelUsed { get; set; } = _ => { };

    /// <summary>The menu the program gives an icon in the notification area, by the icon's window, for a panel that shows such menus itself: its
    /// rows, asked as it or one of its rows opens (by its number, 0 for the whole) or before, by none; and that a person chose one of them. Both on that window's thread.</summary>
    public static Func<nint, int?, IReadOnlyList<IconMenuRow>?> IconMenu { get; set; } = (_, _) => null;

    public static Action<nint, int> IconMenuChosen { get; set; } = (_, _) => { };

    /// <summary>Makes a web browser as Windows Forms holds Internet Explorer's, to be let go of as any of COM's objects; null where the host has none.</summary>
    public static Func<nint>? BrowserMade { get; set; }

    /// <summary>Makes what stands in a form for an ActiveX control that isn't there, by the control's class; null where the host has none.</summary>
    public static Func<Guid, nint>? StandInMade { get; set; }

    /// <summary>What a command starts that the program would have run at login, as Windows writes one: a program that is here and its arguments; null where it names none.</summary>
    public static Func<string, (string Program, string[] Arguments)?> AtLogin { get; set; } = _ => null;

    /// <summary>Hears of what a program's author or the person is to know, in words: something of Windows' that can't be changed here, a file that can't be read.</summary>
    public static Action<string>? Said { get; set; }

    /// <summary>Tells a limit as the answers do (<see cref="Failures.Tell"/>), for what stands beside them.</summary>
    public static void Tell(string limit) => Failures.Tell(limit);

    /// <summary>Hears of what is worth knowing only where the program's own code asked for it, as the call it is told in comes from there; whether it did.</summary>
    public static Func<string, bool>? SaidToCaller { get; set; }

    /// <summary>Hears of each function called that nobody answers, once: its name, and what it is for.</summary>
    public static Action<string, string>? Missing { get; set; }

    /// <summary>Hears of each answer that threw, once for each place it did: the function, and what was thrown.</summary>
    public static Action<string, Exception>? Broke { get => Failures.Broke; set => Failures.Broke = value; }

    /// <summary>An answered function's own address, as GetProcAddress gives it; zero for one not answered.</summary>
    internal static nint Address(string name) => !Unanswered.Holds(name) && NativeLibrary.TryGetExport(library, name, out nint found) ? found : 0;
}
