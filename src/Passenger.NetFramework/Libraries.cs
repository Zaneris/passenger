using System.Reflection;

namespace Passenger.NetFramework;

/// <summary>The libraries a project refers to, found by their names as what is loaded here asks for them. A reference assembly
/// holds no code to run, so what .NET Framework has itself comes from it first.</summary>
internal sealed class Libraries
{
    private readonly Dictionary<string, string> paths = new(StringComparer.OrdinalIgnoreCase);

    public Libraries(IEnumerable<string> references)
    {
        foreach (string path in references)
        {
            paths[Path.GetFileNameWithoutExtension(path)] = path;
        }
        AppDomain.CurrentDomain.AssemblyResolve += (_, asked) => paths.TryGetValue(new AssemblyName(asked.Name).Name, out string? path) ? Assembly.LoadFrom(path) : null;
    }

    /// <summary>A type as a licence file names it, in the library it names or, naming none, in whichever has it; null for none.</summary>
    public Type? Named(string name)
    {
        if (Type.GetType(name, throwOnError: false) is { } found)
        {
            return found;
        }
        string alone = name.Split(',')[0].Trim();
        return name.Contains(',') ? null : paths.Values.Select(path => Assembly.LoadFrom(path).GetType(alone, throwOnError: false)).FirstOrDefault(type => type is not null);
    }
}
