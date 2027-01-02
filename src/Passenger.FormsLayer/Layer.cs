using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Passenger.Win32;
using Passenger.WindowsForms;

namespace Passenger.FormsLayer;

/// <summary>Has a Windows Forms program run where there is no Windows, before anything of it does: Microsoft's own Windows Forms, below winforms/ beside
/// this, are the runtime's there (the .deps.json names them), and every Windows function they or the program's own assemblies import is Passenger.Win32's
/// answer. For a program started by passenger-forms, and for an app that is its own (Passenger.WindowsForms' App).</summary>
public static class Layer
{
    /// <summary>The folder of Microsoft's assemblies, beside this one.</summary>
    public const string Forms = "winforms";

    /// <summary>The type, of its assembly's own namespace, whose Start shows the windows.</summary>
    private const string WindowsType = "Starting";

    /// <summary>Starts it for an app that is its own program, its windows shown by the assembly beside this one, or by another whoever started the app has named, none for
    /// windows nobody sees.</summary>
    public static void Start()
    {
        const string Watched = "DOTNET_WATCH", Edited = "DOTNET_MODIFIABLE_ASSEMBLIES";
        string own = Path.GetDirectoryName(typeof(Layer).Assembly.Location)!;
        if (Environment.GetEnvironmentVariable(Watched) == "1" && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Edited)))
        {
            // Its edits reach the app past the build's step, and past Passenger's own Hot Reload, which has them go where the build has the others.
            Telling.Say("passenger-forms: under dotnet watch, a method edited while the app runs calls Windows itself until the next build, so what the package does in its place fails there; press Ctrl+R in dotnet watch to build and start it again, or run the app from Passenger");
        }
        string? shown = AppContext.GetData(WindowsForms.App.WindowsData) as string;
        Action<string> says = Telling.Say;
        if (OperatingSystem.IsLinux() && !HasIcu())
        {
            // .NET has the last word on it, by a look of its own.
            says = Telling.SayBare;
            says("passenger-forms: no libicu is found on this system, which its package manager has, and .NET ends a program without it");
        }
        if (shown is null && OperatingSystem.IsLinux() && Lacking() is { } lacking)
        {
            // It is the system's to have, and whoever starts the app is told so, and not where in the code that was found.
            says($"passenger-forms: this app can't show its windows: {lacking}");
            Environment.Exit(1);
        }
        Start(own, shown is { Length: 0 } ? null : shown ?? Path.Combine(own, "Passenger.FormsWindows.dll"));
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, library) => Answered(library);
    }

    /// <param name="own">The folder of this, the answers and Windows Forms.</param>
    /// <param name="windows">The assembly that shows the windows; null for windows nobody sees.</param>
    public static void Start(string own, string? windows)
    {
        AnswersContext answers = new(windows is null ? [own] : [own, Path.GetDirectoryName(windows)!]);
        AssemblyLoadContext.Default.Resolving += (_, wanted) => wanted.Name == AnswersContext.Answers ? answers.LoadFromAssemblyName(wanted) : null;
        Answer(own);
        if (windows is not null)
        {
            answers.LoadFromAssemblyPath(windows).GetType($"{Path.GetFileNameWithoutExtension(windows)}.{WindowsType}", throwOnError: true)!.GetMethod("Start", [])!.CreateDelegate<Action>()();
        }
    }

    /// <summary>What a Linux system lacks to show windows; null where it has all of it. Its libraries are loaded for the windows in any case.</summary>
    private static string? Lacking()
    {
        const string Display = "DISPLAY";
        string[] missing = [.. new[] { "libfontconfig.so.1", "libX11.so.6", "libICE.so.6", "libSM.so.6" }.Where(library => !NativeLibrary.TryLoad(library, out _))];
        return missing.Length > 0 ? $"this system has no {string.Join(", ", missing)}, which its package manager has"
            : string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Display)) ? $"there is no display here ({Display} names none)" : null;
    }

    /// <summary>Whether .NET is likely to find the library of languages it ends a program without, at the first text that asks for one: by the names it mostly has, or where the
    /// app says it needs none or brings its own.</summary>
    private static bool HasIcu()
    {
        const int First = 50, Last = 120;
        return (AppContext.TryGetSwitch("System.Globalization.Invariant", out bool isWithout) && isWithout) || AppContext.GetData("System.Globalization.AppLocalIcu") is not null
            || new[] { "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "DOTNET_SYSTEM_GLOBALIZATION_APPLOCALICU", "CLR_ICU_VERSION_OVERRIDE" }.Any(name => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)))
            || NativeLibrary.TryLoad("libicuuc.so", out _) || Enumerable.Range(First, Last - First).Reverse().Any(version => NativeLibrary.TryLoad($"libicuuc.so.{version}", out _));
    }

    /// <summary>The library that answers for one of Windows'; zero for any other.</summary>
    public static nint Answered(string library) => Answers.Library(library);

    /// <summary>Puts the answers in place of Windows' libraries, before anything asks for one.</summary>
    private static void Answer(string own)
    {
        Unanswered.Follow(Telling.Say);
        Answers.AtLogin = command => ProgramPlan.OfCommand(Environment.ExpandEnvironmentVariables(command), ProgramPlaces.Here);
        Answers.BrowserMade = () => (nint)Browser(own, "Browsers").GetMethod("Make", [])!.Invoke(null, null)!;
        Answers.StandInMade = which => (nint)Browser(own, "Browsers").GetMethod("StandIn", [typeof(Guid)])!.Invoke(null, [which])!;
        AppContext.SetData("Passenger.WebPages", (Func<object>)(() => Activator.CreateInstance(Browser(own, "WebViews"))!));
        Answers.Said = words => Telling.Say($"passenger-forms: {words}");
        AppContext.SetData(WindowsForms.App.TellsData, (Action<string>)Answers.Tell);
        (Answers.PathAt, Answers.PathInto, Answers.PathShown) = (path => Here.At(path), path => Here.Into(path), path => Here.Shown(path));
        Answers.ProgramPath = () => OwnFolder.Program;
        (Answers.PanelStart, Answers.PanelUsed) = (PanelFolders.Start, PanelFolders.Used);
        (Answers.IconMenu, Answers.IconMenuChosen) = (IconMenus.Rows, IconMenus.Chosen);
        Answers.Start(AnswersContext.Native(own, Answers.FileName) ?? Path.Combine(own, Answers.FileName));
        // Windows Forms' own calls are answered at once, with no look for a library of that name first.
        AppDomain.CurrentDomain.AssemblyLoad += (_, loaded) => Answer(loaded.LoadedAssembly);
    }

    /// <summary>A type of what shows web pages, which is loaded only once a program shows one.</summary>
    private static Type Browser(string own, string name) => AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(own, "Passenger.FormsBrowser.dll")).GetType($"Passenger.FormsBrowser.{name}", throwOnError: true)!;

    private static void Answer(Assembly assembly)
    {
        if (!assembly.IsDynamic && Path.GetFileName(Path.GetDirectoryName(assembly.Location)) == Forms)
        {
            NativeLibrary.SetDllImportResolver(assembly, (library, _, _) => Answered(library));
        }
    }
}
