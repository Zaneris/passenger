using System.Diagnostics;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>A browser a person names for a run's page, as a command line (<see cref="Line"/>), and where they named it, in
/// words that begin a sentence (<see cref="Where"/>).</summary>
public sealed record PageBrowser(string Line, Words Where);

/// <summary>The browser a run's page opens in, and Debug drives to debug a Blazor app's WebAssembly half: the one its run
/// configuration names (<see cref="RunConfiguration.Browser"/>), else Settings' (<see cref="AppSettings.Browser"/>), else
/// none, the system's default browser. Each is the person's, never an agent's (<see cref="AppSettings.NamingPrograms"/>),
/// started apart from Passenger, as the browser is theirs and outlives it.</summary>
public static partial class PageBrowsers
{
    /// <summary>The row naming it, in Settings and in a run configuration.</summary>
    public static Words Row => SettingsWords.BrowserLabel;

    /// <summary>Where Settings names it, in words.</summary>
    public static Words SettingPlace => SettingsDialog.PlaceOf(SettingsDialog.RunPage, Row);

    /// <summary>Where a run configuration names its own, in words.</summary>
    public static Words ConfigurationPlace(string configuration) => PlacePath.Of(RunConfigurations.Place, Words.Verbatim(configuration), Row);

    /// <summary>What a browser row left empty says: the system's own opens the page.</summary>
    public static Words SystemDefault => LaunchWords.SystemDefaultBrowser;

    /// <summary>The browser of the run of <paramref name="configuration"/>: the line it names (<paramref name="own"/>), else
    /// Settings' (<paramref name="setting"/>); null for the system's default.</summary>
    public static PageBrowser? Of(string? own, string configuration, string? setting) =>
        !string.IsNullOrWhiteSpace(own) ? new PageBrowser(own.Trim(), ConfigurationPlace(configuration))
        : !string.IsNullOrWhiteSpace(setting) ? new PageBrowser(setting.Trim(), SettingPlace)
        : null;

    /// <summary>The browser Settings names (<paramref name="setting"/>), for a page no run of a configuration opens; null
    /// for the system's default.</summary>
    public static PageBrowser? Of(string? setting) => Of(null, string.Empty, setting);

    /// <summary>The program and the arguments a browser's command line gives: the whole line when it is a path that is there
    /// (one with spaces needs no quotes; on macOS an app bundle too), else its first word, found on the PATH where it names
    /// no folder, and those after it; null for none.</summary>
    public static (string Program, IReadOnlyList<string> Arguments)? Named(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }
        string whole = line.Trim();
        if (FileLinks.LeadsToFile(whole) || IsBundle(whole))
        {
            return (whole, []);
        }
        IReadOnlyList<string> words = CommandLine.Split(whole);
        if (words is not [{ Length: > 0 } program, ..])
        {
            return null;
        }
        bool bare = Path.GetFileName(program) == program;
        return (bare && Programs.Command(program) is { } found ? found : program, [.. words.Skip(1)]);
    }

    /// <summary>Whether a path is a macOS app bundle that is there, which opens as the Finder opens it.</summary>
    private static bool IsBundle(string path) => OperatingSystem.IsMacOS() && MacBundles.Named(path) && Directory.Exists(path);

    /// <summary>What opens <paramref name="page"/> in the browser, and whether it is the system's open of an app bundle,
    /// which ends once the app has the page; or why nothing can, its words after "Unable to open … in the browser: ".</summary>
    public static (ProcessStartInfo? Start, bool Bundle, Words? WhyNot) Opening(PageBrowser browser, Uri page)
    {
        if (Named(browser.Line) is not ({ } program, { } arguments))
        {
            return (null, false, LaunchWords.BrowserNamesNoProgram(browser.Where));
        }
        bool bundle = IsBundle(program);
        if (!bundle && !FileLinks.LeadsToFile(program))
        {
            return (null, false, LaunchWords.BrowserNotThere(browser.Where, browser.Line));
        }
        (string started, IReadOnlyList<string> given) = BrowserPrograms.Opening(program, arguments, page, bundle);
        return (ChildProcesses.Command(started, given), bundle, null);
    }

    /// <summary>Whether a process is the browser a page opens in, by its program: the one named, else the system's default. One
    /// that can't be told is not. Asked on the UI thread, answered off it.</summary>
    public static async Task<bool> IsAsync(int process, PageBrowser? browser)
    {
        UiThread.Check();
        string? opens = browser is null && !OperatingSystem.IsLinux() ? SystemDefaultProgram() : null;
        return await BackgroundWork.Run(async () =>
        {
            if ((OperatingSystem.IsWindows() ? Kernel32.ExecutableOf(process) : Libc.ExecutableOf(process)) is not { } running)
            {
                return false;
            }
            if (browser is null && OperatingSystem.IsLinux())
            {
                return await IsSystemDefaultAsync(running);
            }
            string? program = browser is null ? opens : Named(browser.Line)?.Program;
            return program is not null && (OperatingSystem.IsMacOS() ? MacBundles.Of(running) is { } bundle && PathNames.Same(bundle, MacBundles.Named(program) ? program : MacBundles.Of(program) ?? program)
                : IsProgram(program, running));
        });
    }

    /// <summary>Whether a program's process runs it: the file itself, or, where that is a script starting it (Google Chrome's on
    /// Linux), a program beside the script.</summary>
    private static bool IsProgram(string program, string running) =>
        PathNames.Canonical(program) is var named && (PathNames.Same(named, running)
            || !OperatingSystem.IsWindows() && Path.GetDirectoryName(named) is { } beside && !Shared.Contains(beside) && PathNames.Same(beside, Path.GetDirectoryName(running)!));

    /// <summary>The folders many programs share, where one beside another says nothing.</summary>
    private static readonly string[] Shared = ["/usr/bin", "/bin", "/usr/local/bin", "/snap/bin"];

    /// <summary>Whether a program is Linux's default browser, by the desktop entry xdg-settings names it by ("firefox_firefox.desktop",
    /// "google-chrome.desktop"), which holds the program's own name or, for a snap, its folder's.</summary>
    private static async Task<bool> IsSystemDefaultAsync(string running)
    {
        if (Programs.Command("xdg-settings") is not { } settings)
        {
            return false;
        }
        try
        {
            ChildResult asked = await ChildProcesses.RunAsync(ChildProcesses.Command(settings, ["get", "default-web-browser"]), limit: Waits.Of(TimeSpan.FromSeconds(5)));
            string entry = Path.GetFileNameWithoutExtension(asked.Output.Trim());
            return asked.Succeeded && entry.Length > 0 && (entry.Split(['-', '_', '.']).Contains(Path.GetFileName(running), StringComparer.OrdinalIgnoreCase)
                || running.Split('/').Contains(entry.Split('_')[^1], StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception error) when (ChildFailures.Of(error))
        {
            return false;
        }
    }

    /// <summary>The program of the system's default browser, on macOS its app bundle; null where the system names none.</summary>
    private static unsafe string? SystemDefaultProgram()
    {
        if (OperatingSystem.IsMacOS())
        {
            nint address = MacObjC.Send(MacObjC.Class("NSURL"), MacObjC.Selector("URLWithString:"), MacObjC.Send(MacObjC.Class("NSString"), MacObjC.Selector("stringWithUTF8String:"), "https://localhost"));
            nint app = MacObjC.Send(MacObjC.Send(MacObjC.Class("NSWorkspace"), MacObjC.Selector("sharedWorkspace")), MacObjC.Selector("URLForApplicationToOpenURL:"), address);
            nint path = app == 0 ? 0 : MacObjC.Send(MacObjC.Send(app, MacObjC.Selector("path")), MacObjC.Selector("UTF8String"));
            return path == 0 ? null : System.Runtime.InteropServices.Marshal.PtrToStringUTF8(path);
        }
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        const uint executable = 2;
        char[] program = new char[1024];
        uint length = (uint)program.Length;
        fixed (char* room = program)
        {
            return AssocQueryString(0, executable, "https", null, room, ref length) == 0 ? new string(room) : null;
        }
    }

    [System.Runtime.InteropServices.LibraryImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
    private static unsafe partial int AssocQueryString(uint flags, uint wanted, string association, string? extra, char* found, ref uint length);

    /// <summary>What is said when a page could not open in the browser.</summary>
    public static Words NotOpened(Uri page, Words why) => LaunchWords.NotOpenedInBrowser(page.ToString(), why);
}
