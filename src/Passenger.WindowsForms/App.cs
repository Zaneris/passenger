using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;

namespace Passenger.WindowsForms;

/// <summary>Runs an app's Main where its windows can be shown beside it.</summary>
public static class App
{
    /// <summary>AppContext's name for what serves the windows on the thread that calls it: it starts the thread it is given, the app's
    /// Main, once they can be shown, and comes back when that, every other with windows and all the app started have ended. Set by what shows them, where
    /// the system wants that to be the main thread.</summary>
    public const string ServesData = "Passenger.Forms.Serves";

    /// <summary>AppContext's name for the threads the app has started while its windows are served (a <see cref="List{Thread}"/>, held locked
    /// by who reads or adds): one may open its first window long after Main has ended. Kept there as passenger-forms and the app each
    /// have this class.</summary>
    public const string StartedData = "Passenger.Forms.Started";

    /// <summary>AppContext's name for the app's Main as it runs (a <see cref="Task"/>), which is done once Main has returned: what ends the program for the person waits for it.</summary>
    public const string ReturnsData = "Passenger.Forms.Returns";

    /// <summary>AppContext's name for what runs the app where no program of its own does (a string[]): a program and its arguments, the app's assembly last. Set by
    /// that program, for an app that starts itself again or another of its own (<see cref="ProgramPlaces.RunBy"/>).</summary>
    public const string RunByData = "Passenger.Forms.RunBy";

    /// <summary>AppContext's name for what the app is called (a string), where a program of another name runs it: the desktop lists and groups its windows by that. Set before
    /// its windows are begun, when .NET knows only who runs it.</summary>
    public const string NameData = "Passenger.Forms.Name";

    /// <summary>AppContext's name for how what the app gets less of here is told (an <see cref="Action{String}"/>). Set by what runs the app, whose way it is.</summary>
    public const string TellsData = "Passenger.Forms.Tells";

    /// <summary>AppContext's name for the assembly that shows the windows of an app that is its own program (a string, its path, empty for windows nobody sees), for who starts
    /// the app and wants another than the one it carries: a startup hook of a test's, or of the IDE an agent works in.</summary>
    public const string WindowsData = "Passenger.Forms.Windows";

    /// <summary>AppContext's name for whether the build put the app in one file by the package's own way (a switch, in the app's runtimeconfig.json).</summary>
    public const string OneFileData = "Passenger.Forms.OneFile";

    /// <summary>The main thread's room for its calls, which the thread the app's Main runs on in its place has too.</summary>
    private const int MainStack = 8 * 1024 * 1024;

    /// <summary>Tells the app's author, once a run, what the app gets less of here or otherwise, as the answers to Windows' functions do: for an assembly that lies beside the app
    /// in the place of one of .NET's. Nothing where nobody runs the app but .NET, as on Windows.</summary>
    public static void Tell(string limit) => (AppContext.GetData(TellsData) as Action<string>)?.Invoke(limit);

    /// <summary>Runs an app's own Main, which its build has handed here; what it returns. An app that is only started here runs it as it is;
    /// where the main thread is the windows', Main has a thread of its own and the main one serves them until Main, every
    /// thread with windows and each the app started has ended. .NET then waits for the threads that are left, as after any Main.</summary>
    [DebuggerNonUserCode]
    public static int Run(RuntimeMethodHandle main, string[] arguments)
    {
        MethodInfo entry = (MethodInfo)MethodBase.GetMethodFromHandle(main)!;
        return Run(() => Invoke(entry, arguments));
    }

    [DebuggerNonUserCode]
    internal static int Run(Func<int> program)
    {
        MakeFolders();
        EnglishTimes.Begin();
        StartLayer();
        Watch();
        Stand();
        TaskCompletionSource returned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        AppContext.SetData(ReturnsData, returned.Task);
        if (AppContext.GetData(ServesData) is not Action<Thread> serves)
        {
            Threads.Main = Thread.CurrentThread;
            return Returns();
        }
        // Said once: an app whose build has it start here too is already on its own thread by then.
        AppContext.SetData(ServesData, null);
        AppContext.SetData(StartedData, new List<Thread>());
        int code = 0;
        Thread runs = new(() => code = Returns(), MainStack) { Name = "Main" };
        Threads.Main = runs;
        serves(runs);
        return code;

        [DebuggerNonUserCode]
        int Returns()
        {
            int gave = program();
            returned.SetResult();
            return gave;
        }
    }

    /// <summary>Has an app's tests make and use its forms in a program that isn't the app and has no screen to show them on, and on a Mac no main thread to give: nobody sees them, and
    /// all else of them is as in the app.</summary>
    internal static void StartUnseen()
    {
        AppContext.SetData(WindowsData, AppContext.GetData(WindowsData) ?? string.Empty);
        MakeFolders();
        EnglishTimes.Begin();
        StartLayer();
        Watch();
    }

    private static bool isWatched;

    /// <summary>The folder beside the app that its build has put in it what it runs over where there is no Windows, and the one in it for what stands for its SQL Server.</summary>
    private const string Folder = "Passenger.WindowsForms", ServerFolder = "sql";

    /// <summary>Has an app that is its own program run where there is no Windows, by what lies in that folder, unless another program runs it and has done so already. It is
    /// found by its name, as nothing of it is an app's to refer to.</summary>
    [DebuggerNonUserCode]
    private static void StartLayer()
    {
        const string Layer = "Passenger.FormsLayer";
        string layer = Path.Combine(AppContext.BaseDirectory, Folder, Layer + ".dll");
        if (!OperatingSystem.IsWindows() && AppContext.GetData(TellsData) is null && File.Exists(layer))
        {
            _ = AssemblyLoadContext.Default.LoadFromAssemblyPath(layer).GetType($"{Layer}.Layer", throwOnError: true)!.GetMethod("Start", [])!.Invoke(null, BindingFlags.DoNotWrapExceptions, null, null, null);
        }
    }

    /// <summary>Has what stands for the app's SQL Server hear of the connections its libraries make by themselves, where its build has put that beside
    /// the app: before anything of the app can have opened one. Of an app in a single file nothing lies beside it, and it is asked for by its name.</summary>
    [DebuggerNonUserCode]
    private static void Watch()
    {
        const string Servers = "Passenger.WindowsForms.SqlServer";
        if (OperatingSystem.IsWindows() || isWatched)
        {
            return;
        }
        isWatched = true;
        string own = Path.Combine(AppContext.BaseDirectory, Folder, ServerFolder);
        if (Directory.Exists(own))
        {
            AssemblyLoadContext.Default.Resolving += (context, wanted) => Path.Combine(own, wanted.Name + ".dll") is var path && File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        }
        else if (!File.Exists(Path.Combine(AppContext.BaseDirectory, Servers + ".dll")) && Assembly.GetEntryAssembly()?.Location is { Length: > 0 })
        {
            return;
        }
        try
        {
            Assembly.Load(Servers).GetType(Servers + ".Openings", throwOnError: true)!.GetMethod("Watch")!.Invoke(null, null);
        }
        catch (FileNotFoundException)
        {
            // An app without a client of SQL Server has none of it.
        }
        catch (Exception e) when (e is IOException or BadImageFormatException or TypeLoadException or TargetInvocationException)
        {
            Tell($"connections to SQL Server that a library opens go where they say: {(e.InnerException ?? e).Message}");
        }
    }

    /// <summary>Has the app take the right folder for its own: that of its one file, as on Windows, and not where .NET has laid out what is in it; and where it may not write in
    /// that, one of the person's (<see cref="OwnFolder"/>). An app started where nobody chose a folder to work in, as the Finder starts every one in the disk's top folder, works in it
    /// too, as one opened from Windows' own menu or desktop does.</summary>
    [DebuggerNonUserCode]
    private static void Stand()
    {
        // The file is told by the app's assembly not lying beside the program that runs.
        const string Host = "dotnet", Nowhere = "/";
        if (OperatingSystem.IsWindows() || AppContext.GetData(NameData) is not null || Environment.ProcessPath is not { } program || Path.GetDirectoryName(program) is not { } beside)
        {
            return;
        }
        string laid = AppContext.BaseDirectory, lies = laid;
        if (AppContext.TryGetSwitch(OneFileData, out bool isOurs) && isOurs && Path.GetFileName(program) != Host && !File.Exists(Path.Combine(beside, Assembly.GetEntryAssembly()?.GetName().Name + ".dll")))
        {
            lies = Path.EndsInDirectorySeparator(beside) ? beside : beside + Path.DirectorySeparatorChar;
            Base(lies);
        }
        string own = OwnFolder.Take(lies, Path.Combine(laid, Folder), Here.Places.Drives, Base) ?? lies;
        string works = Environment.CurrentDirectory;
        if ((works == Nowhere || own != lies && works == Path.TrimEndingDirectorySeparator(lies)) && Directory.Exists(own))
        {
            Environment.CurrentDirectory = own;
        }

        // .NET's own name for what it keeps a program's folder under.
        static void Base(string folder) => AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", folder);
    }

    /// <summary>Makes the person's two folders for apps' data where they aren't there yet, as in a new account on Linux: .NET gives no path to one that isn't, and on
    /// Windows they always are. For the person alone, as the desktops' own rule for them has it.</summary>
    private static void MakeFolders()
    {
        const UnixFileMode Persons = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        foreach (Environment.SpecialFolder each in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
        {
            try
            {
                if (Environment.GetFolderPath(each, Environment.SpecialFolderOption.DoNotVerify) is { Length: > 0 } folder && !Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder, Persons);
                }
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                // An account with no home of its own has none, and the program goes on as .NET has it.
            }
        }
    }

    [DebuggerNonUserCode]
    private static int Invoke(MethodInfo entry, string[] arguments)
    {
        object?[]? given = entry.GetParameters().Length == 0 ? null : [arguments];
        return entry.Invoke(null, BindingFlags.DoNotWrapExceptions, null, given, null) is int code ? code : Environment.ExitCode;
    }
}
