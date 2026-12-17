using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Passenger.Win32;

namespace Passenger.FormsHost;

/// <summary>Runs a Windows Forms program where there is no Windows: <c>passenger-forms PROGRAM [ARGUMENTS]</c>. Microsoft's own
/// Windows Forms, below winforms/ beside this host, are the runtime's here (the host's .deps.json names them), and every
/// Windows function they or the program's own assemblies import is Passenger.Win32's answer.</summary>
public static class Program
{
    private const string Forms = "winforms";

    /// <summary>The variable naming a file what the answers cannot do is written to; none where it names none.</summary>
    private const string LogVariable = "PASSENGER_FORMS_LOG";

    public static int Main(string[] args)
    {
        if (args is not [{ Length: > 0 } named, ..] || Path.GetFullPath(named) is not { } program || !File.Exists(program))
        {
            Console.Error.WriteLine("passenger-forms: name a program's assembly, then its arguments");
            return 2;
        }
        string own = AppContext.BaseDirectory;
        AnswersContext answers = new(own);
        AssemblyLoadContext.Default.Resolving += (_, wanted) => wanted.Name == AnswersContext.Answers ? answers.LoadFromAssemblyName(wanted) : null;
        Start(own);
        AssemblyDependencyResolver resolver = new(program);
        AssemblyLoadContext.Default.Resolving += (context, wanted) => resolver.ResolveAssemblyToPath(wanted) is { } path ? context.LoadFromAssemblyPath(path) : null;
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, library) => resolver.ResolveUnmanagedDllToPath(library) is { } path ? NativeLibrary.Load(path) : Answered(library);
        Assembly run = AssemblyLoadContext.Default.LoadFromAssemblyPath(program);
        Assembly.SetEntryAssembly(run);
        MethodInfo main = run.EntryPoint ?? throw new InvalidOperationException($"{program} has no entry point");
        object?[]? given = main.GetParameters().Length == 0 ? null : [args[1..]];
        return main.Invoke(null, BindingFlags.DoNotWrapExceptions, null, given, null) is int code ? code : Environment.ExitCode;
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

/// <summary>Where the answers and what they draw with are loaded, apart from the program: one with a Skia of its own has its
/// own.</summary>
internal sealed class AnswersContext(string folder) : AssemblyLoadContext("Passenger.Win32")
{
    public const string Answers = "Passenger.Win32";

    protected override Assembly? Load(AssemblyName name) => Path.Combine(folder, name.Name + ".dll") is var path && File.Exists(path) ? LoadFromAssemblyPath(path) : null;

    /// <summary>Skia's and HarfBuzz's own libraries: beside the host in a publish, below runtimes/ in a build for no one system.</summary>
    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        string file = OperatingSystem.IsMacOS() ? $"{Prefixed(unmanagedDllName)}.dylib" : $"{Prefixed(unmanagedDllName)}.so";
        string system = OperatingSystem.IsMacOS() ? "osx" : RuntimeInformation.RuntimeIdentifier;
        foreach (string path in new[] { Path.Combine(folder, file), Path.Combine(folder, "runtimes", system, "native", file), Path.Combine(folder, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", file) })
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
