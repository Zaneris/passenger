using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace Passenger.FormsLayer;

/// <summary>Where the answers, what they draw with and what shows the windows are loaded, apart from the program: one with a Skia
/// or an Avalonia of its own has its own.</summary>
internal sealed class AnswersContext(string[] folders) : AssemblyLoadContext("Passenger.Win32")
{
    public const string Answers = "Passenger.Win32";

    protected override Assembly? Load(AssemblyName name) => folders.Select(folder => Path.Combine(folder, name.Name + ".dll")).FirstOrDefault(File.Exists) is { } path ? LoadFromAssemblyPath(path) : null;

    /// <summary>Skia's and HarfBuzz's own libraries: beside the host in a publish, below runtimes/ in a build for no one system.</summary>
    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        string name = unmanagedDllName.StartsWith("lib", StringComparison.Ordinal) ? unmanagedDllName : "lib" + unmanagedDllName;
        return folders.Select(folder => Native(folder, name + (OperatingSystem.IsMacOS() ? ".dylib" : ".so"))).OfType<string>().FirstOrDefault() is { } path ? NativeLibrary.Load(path) : 0;
    }

    /// <summary>Where a library of this system's lies below a folder; null for none. The system is named by hand, as a .NET that a Linux distribution has built names that one alone.</summary>
    public static string? Native(string folder, string file)
    {
        string system = OperatingSystem.IsMacOS() ? "osx" : "linux", processor = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        return new[] { Path.Combine(folder, file), Path.Combine(folder, "runtimes", system, "native", file), Path.Combine(folder, "runtimes", $"{system}-{processor}", "native", file) }.FirstOrDefault(File.Exists);
    }
}
