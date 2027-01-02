using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Passenger.FormsLayer;
using Passenger.WindowsForms;

namespace Passenger.FormsHost;

/// <summary>Runs a Windows Forms program where there is no Windows: <c>passenger-forms [--windows ASSEMBLY] PROGRAM [ARGUMENTS]</c>,
/// its windows shown by an assembly where one is named (Passenger.FormsWindows), else to nobody. Microsoft's own
/// Windows Forms, below winforms/ beside this host, are the runtime's here (the host's .deps.json names them), and every
/// Windows function they or the program's own assemblies import is Passenger.Win32's answer.</summary>
public static class Program
{
    private const string Helpers = "Passenger.WindowsForms", Management = "System.Management";

    /// <summary>What .NET keeps a program's folder under (AppContext.BaseDirectory).</summary>
    private const string FolderData = "APP_CONTEXT_BASE_DIRECTORY";

    /// <summary>The argument before the assembly that shows the windows.</summary>
    private const string WindowsArgument = "--windows";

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
        AppContext.SetData(WindowsForms.App.NameData, Path.GetFileNameWithoutExtension(program));
        Layer.Start(own, windows);
        AssemblyDependencyResolver resolver = new(program);
        AssemblyLoadContext.Default.Resolving += (context, wanted) => (wanted.Name == Helpers ? NewestHelpers(own, resolver.ResolveAssemblyToPath(wanted)) : wanted.Name == Management ? Path.Combine(own, Layer.Forms, Management + ".dll") : resolver.ResolveAssemblyToPath(wanted)) is { } path ? context.LoadFromAssemblyPath(path) : null;
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, library) => resolver.ResolveUnmanagedDllToPath(library) is { } path ? NativeLibrary.Load(path) : Layer.Answered(library);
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
}
