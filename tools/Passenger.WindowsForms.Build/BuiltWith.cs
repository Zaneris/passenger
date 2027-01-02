using System.Reflection;

namespace Passenger.WindowsForms.Build;

/// <summary>The assemblies an app is compiled with, by the file the build lists them in, a path a line: each asked its version as it is
/// named. .NET's own have versions apart (Microsoft.VisualBasic.Core's is no System.Runtime's), and what the step names besides the
/// app's own must be the very one the compiler names, or no edit can be made of the app while it runs.</summary>
public sealed class BuiltWith(string file)
{
    private readonly Dictionary<string, string> paths = File.ReadAllLines(file).Where(path => path.Length > 0).DistinctBy(path => Path.GetFileNameWithoutExtension(path), StringComparer.Ordinal)
        .ToDictionary(path => Path.GetFileNameWithoutExtension(path), StringComparer.Ordinal);
    private readonly Dictionary<string, Version?> versions = new(StringComparer.Ordinal);

    /// <summary>An assembly's version there; null for one the app isn't compiled with.</summary>
    public Version? VersionOf(string name)
    {
        if (!versions.TryGetValue(name, out Version? version))
        {
            versions[name] = version = paths.TryGetValue(name, out string? path) && File.Exists(path) ? AssemblyName.GetAssemblyName(path).Version : null;
        }
        return version;
    }
}
