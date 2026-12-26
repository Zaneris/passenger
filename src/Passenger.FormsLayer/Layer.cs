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

    /// <summary>Starts it for an app that is its own program, its windows shown by the assembly beside this one, or by another whoever started the app has named.</summary>
    public static void Start()
    {
        string own = Path.GetDirectoryName(typeof(Layer).Assembly.Location)!;
        Start(own, AppContext.GetData(WindowsForms.App.WindowsData) as string ?? Path.Combine(own, "Passenger.FormsWindows.dll"));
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

    /// <summary>The library that answers for one of Windows'; zero for any other.</summary>
    public static nint Answered(string library) => Answers.Library(library);

    /// <summary>Puts the answers in place of Windows' libraries, before anything asks for one.</summary>
    private static void Answer(string own)
    {
        Unanswered.Follow(Telling.Say);
        Answers.AtLogin = command => ProgramPlan.OfCommand(Environment.ExpandEnvironmentVariables(command), ProgramPlaces.Here);
        Answers.BrowserMade = () => (nint)AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(own, "Passenger.FormsBrowser.dll")).GetType("Passenger.FormsBrowser.Browsers", throwOnError: true)!.GetMethod("Make", [])!.Invoke(null, null)!;
        Answers.Said = words => Telling.Say($"passenger-forms: {words}");
        AppContext.SetData(WindowsForms.App.TellsData, (Action<string>)Answers.Tell);
        (Answers.PathAt, Answers.PathInto, Answers.PathShown) = (path => Here.At(path), path => Here.Into(path), path => Here.Shown(path));
        (Answers.PanelStart, Answers.PanelUsed) = (PanelFolders.Start, PanelFolders.Used);
        (Answers.IconMenu, Answers.IconMenuChosen) = (IconMenus.Rows, IconMenus.Chosen);
        Answers.Start(AnswersContext.Native(own, Answers.FileName) ?? Path.Combine(own, Answers.FileName));
        // Windows Forms' own calls are answered at once, with no look for a library of that name first.
        AppDomain.CurrentDomain.AssemblyLoad += (_, loaded) => Answer(loaded.LoadedAssembly);
    }

    private static void Answer(Assembly assembly)
    {
        if (!assembly.IsDynamic && Path.GetFileName(Path.GetDirectoryName(assembly.Location)) == Forms)
        {
            NativeLibrary.SetDllImportResolver(assembly, (library, _, _) => Answered(library));
        }
    }
}
