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

/// <summary>A function answered the same whatever it is asked, as what it speaks of is not here: it says so to the log at its
/// first call, so a wrong answer can be found.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SameAttribute : Attribute;

/// <summary>The answers put in place of the system libraries a program names in its P/Invokes: the native library whose
/// exports are the functions answered, its table filled once.</summary>
public static unsafe class Answers
{
    private static readonly Lock Starting = new();
    private static nint library;

    /// <summary>The native library's file name on this system.</summary>
    public static string FileName => OperatingSystem.IsMacOS() ? "libpassenger_win32.dylib" : "libpassenger_win32.so";

    /// <summary>The system libraries answered, as a P/Invoke names them.</summary>
    private static readonly HashSet<string> Libraries = new(StringComparer.OrdinalIgnoreCase)
    {
        "user32", "gdi32", "gdiplus", "uxtheme", "comctl32", "comdlg32", "kernel32", "ntdll", "advapi32", "ole32", "oleaut32", "shell32", "shlwapi", "shcore", "imm32",
        "dwmapi", "msimg32", "msftedit", "riched20", "oleacc", "uiautomationcore", "wtsapi32", "winspool.drv", "powrprof", "hhctrl.ocx", "api-ms-win-shcore-scaling-l1-1-1",
        "api-ms-win-core-winrt-l1-1-0", "api-ms-win-core-winrt-string-l1-1-0", "crypt32", "cryptui", "wevtapi", "winmm",
    };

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

    /// <summary>The library a P/Invoke names where it is one of the system's answered, else zero.</summary>
    public static nint Library(string name) => Libraries.Contains(name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name) ? library : 0;

    /// <summary>Where each answer's failure, each unknown message and each answer that never varies is written, once each.</summary>
    public static Action<string>? Log { get => Failures.Log; set => Failures.Log = value; }

    /// <summary>Where a path lies that the program gives, and how one it is answered with is written: as they are, unless what runs the
    /// program reads Windows' paths (Passenger.WindowsForms' Here).</summary>
    public static Func<string, string> PathAt { get; set; } = path => path;

    public static Func<string, string> PathShown { get; set; } = path => path;

    /// <summary>Where the system's panel for files opens, given the folder the program asks for, if any; and a folder the person chose
    /// something in, for the next.</summary>
    public static Func<string?, string?> PanelStart { get; set; } = folder => folder;

    public static Action<string> PanelUsed { get; set; } = _ => { };

    /// <summary>The menu the program gives an icon in the notification area, by the icon's window, for a panel that shows such menus itself: its
    /// rows, asked as it opens or before; and that a person chose one of them. Both on that window's thread.</summary>
    public static Func<nint, bool, IReadOnlyList<IconMenuRow>?> IconMenu { get; set; } = (_, _) => null;

    public static Action<int> IconMenuChosen { get; set; } = _ => { };

    /// <summary>What a command starts that the program would have run at login, as Windows writes one: a program that is here and its arguments; null where it names none.</summary>
    public static Func<string, (string Program, string[] Arguments)?> AtLogin { get; set; } = _ => null;

    /// <summary>Hears of what a program's author or the person is to know, in words: something of Windows' that can't be changed here, a file that can't be read.</summary>
    public static Action<string>? Said { get; set; }

    /// <summary>Hears of each function called that nobody answers, once: its name, and what it is for.</summary>
    public static Action<string, string>? Missing { get; set; }

    /// <summary>Hears of each answer that threw, once for each place it did: the function, and what was thrown.</summary>
    public static Action<string, Exception>? Broke { get => Failures.Broke; set => Failures.Broke = value; }

    /// <summary>An answered function's own address, as GetProcAddress gives it; zero for one not answered.</summary>
    internal static nint Address(string name) => !Unanswered.Holds(name) && NativeLibrary.TryGetExport(library, name, out nint found) ? found : 0;
}
