using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Passenger.Win32;
using Passenger.WindowsForms;

namespace Passenger.FormsHost;

/// <summary>Runs a Windows Forms program where there is no Windows: <c>passenger-forms [--windows ASSEMBLY] PROGRAM [ARGUMENTS]</c>,
/// its windows shown by an assembly where one is named (Passenger.FormsWindows), else to nobody. Microsoft's own
/// Windows Forms, below winforms/ beside this host, are the runtime's here (the host's .deps.json names them), and every
/// Windows function they or the program's own assemblies import is Passenger.Win32's answer.</summary>
public static class Program
{
    private const string Forms = "winforms", Helpers = "Passenger.WindowsForms", Management = "System.Management";

    /// <summary>The variable naming a file what the answers cannot do is written to; none where it names none.</summary>
    private const string LogVariable = "PASSENGER_FORMS_LOG";

    /// <summary>What .NET keeps a program's folder under (AppContext.BaseDirectory).</summary>
    private const string FolderData = "APP_CONTEXT_BASE_DIRECTORY";

    /// <summary>The argument before the assembly that shows the windows, and the type of its own namespace there whose Start does.</summary>
    private const string WindowsArgument = "--windows", WindowsType = "Starting";

    public static int Main(string[] args)
    {
        string? windows = null;
        if (args is [WindowsArgument, { Length: > 0 } shows, .. string[] rest])
        {
            (windows, args) = (Path.GetFullPath(shows), rest);
        }
        if (args is not [{ Length: > 0 } named, ..] || Path.GetFullPath(named) is not { } program || !File.Exists(program))
        {
            Console.Error.WriteLine("passenger-forms: name a program's assembly, then its arguments");
            return 2;
        }
        string own = AppContext.BaseDirectory;
        AnswersContext answers = new(windows is null ? [own] : [own, Path.GetDirectoryName(windows)!]);
        AssemblyLoadContext.Default.Resolving += (_, wanted) => wanted.Name == AnswersContext.Answers ? answers.LoadFromAssemblyName(wanted) : null;
        Start(own);
        if (windows is not null)
        {
            answers.LoadFromAssemblyPath(windows).GetType($"{Path.GetFileNameWithoutExtension(windows)}.{WindowsType}", throwOnError: true)!.GetMethod("Start", [])!.CreateDelegate<Action>()();
        }
        AssemblyDependencyResolver resolver = new(program);
        AssemblyLoadContext.Default.Resolving += (context, wanted) => (wanted.Name == Helpers ? NewestHelpers(own, resolver.ResolveAssemblyToPath(wanted)) : wanted.Name == Management ? Path.Combine(own, Forms, Management + ".dll") : resolver.ResolveAssemblyToPath(wanted)) is { } path ? context.LoadFromAssemblyPath(path) : null;
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, library) => resolver.ResolveUnmanagedDllToPath(library) is { } path ? NativeLibrary.Load(path) : Answered(library);
        Assembly run = AssemblyLoadContext.Default.LoadFromAssemblyPath(program);
        Assembly.SetEntryAssembly(run);
        // An app looks beside itself for its files by this, which .NET reads anew each time.
        AppContext.SetData(FolderData, Path.GetDirectoryName(Path.GetFullPath(program)) + Path.DirectorySeparatorChar);
        if (Environment.ProcessPath is { } self)
        {
            // Started by its own program or by dotnet, whose first argument is this one's assembly.
            string[] starts = Path.GetFileNameWithoutExtension(self) == typeof(Program).Assembly.GetName().Name ? [self] : [self, typeof(Program).Assembly.Location];
            AppContext.SetData(WindowsForms.App.RunByData, (string[])[.. starts, .. windows is null ? Array.Empty<string>() : [WindowsArgument, windows], Path.GetFullPath(program)]);
        }
        MethodInfo main = run.EntryPoint ?? throw new InvalidOperationException($"{program} has no entry point");
        object?[]? given = main.GetParameters().Length == 0 ? null : [args[1..]];
        return WindowsForms.App.Run(() => main.Invoke(null, BindingFlags.DoNotWrapExceptions, null, given, null) is int code ? code : Environment.ExitCode);
    }

    /// <summary>What a program's calls go through, and Windows Forms' own: this host's, or the program's where that is newer.</summary>
    private static string NewestHelpers(string own, string? programs)
    {
        string ours = Path.Combine(own, Helpers + ".dll");
        return programs is not null && AssemblyName.GetAssemblyName(programs).Version > AssemblyName.GetAssemblyName(ours).Version ? programs : ours;
    }

    /// <summary>Puts the answers in place of Windows' libraries, before anything asks for one.</summary>
    private static void Start(string own)
    {
        if (Environment.GetEnvironmentVariable(LogVariable) is { Length: > 0 } log)
        {
            Answers.Log = told =>
            {
                lock (Forms)
                {
                    File.AppendAllText(log, told + Environment.NewLine);
                }
            };
        }
        Unanswered.Follow(Telling.Say);
        Answers.AtLogin = command => ProgramPlan.OfCommand(Environment.ExpandEnvironmentVariables(command), ProgramPlaces.Here);
        Answers.Said = words => Telling.Say($"passenger-forms: {words}");
        (Answers.PathAt, Answers.PathShown) = (path => Here.At(path), path => Here.Shown(path));
        (Answers.PanelStart, Answers.PanelUsed) = (PanelFolders.Start, PanelFolders.Used);
        (Answers.IconMenu, Answers.IconMenuChosen) = (IconMenus.Rows, IconMenus.Chosen);
        Answers.Start(Path.Combine(own, Answers.FileName));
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

    private static nint Answered(string library) => Answers.Library(library);
}

/// <summary>Where the answers, what they draw with and what shows the windows are loaded, apart from the program: one with a Skia
/// or an Avalonia of its own has its own.</summary>
internal sealed class AnswersContext(string[] folders) : AssemblyLoadContext("Passenger.Win32")
{
    public const string Answers = "Passenger.Win32";

    protected override Assembly? Load(AssemblyName name) => folders.Select(folder => Path.Combine(folder, name.Name + ".dll")).FirstOrDefault(File.Exists) is { } path ? LoadFromAssemblyPath(path) : null;

    /// <summary>Skia's and HarfBuzz's own libraries: beside the host in a publish, below runtimes/ in a build for no one system.</summary>
    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        string file = OperatingSystem.IsMacOS() ? $"{Prefixed(unmanagedDllName)}.dylib" : $"{Prefixed(unmanagedDllName)}.so";
        string system = OperatingSystem.IsMacOS() ? "osx" : RuntimeInformation.RuntimeIdentifier;
        foreach (string path in folders.SelectMany(folder => new[] { Path.Combine(folder, file), Path.Combine(folder, "runtimes", system, "native", file), Path.Combine(folder, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", file) }))
        {
            if (File.Exists(path))
            {
                return NativeLibrary.Load(path);
            }
        }
        return 0;

        static string Prefixed(string name) => name.StartsWith("lib", StringComparison.Ordinal) ? name : "lib" + name;
    }
}
