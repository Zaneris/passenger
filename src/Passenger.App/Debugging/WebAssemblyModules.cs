using System.Text.Json;
using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>The modules of a page's .NET code, as .NET's browser debug proxy tells their sources (every source of each
/// module it has symbols for), each judged the user's code as a debugger judges a module (<see cref="OwnCode.HoldsModule"/>):
/// its symbols name a file of the user's, or it was built unoptimized, as <paramref name="builtUnoptimized"/> reads its
/// assembly. A frame of a module not the user's is shown as outside their code, as every debugger shows one.
/// <paramref name="types"/> are those a module declares, by which its frames are named.</summary>
public sealed class WebAssemblyModules(OwnCode own, Func<string, bool> builtUnoptimized, Func<string, IReadOnlyDictionary<string, int>?> types)
{
    /// <summary>Each source's module, by the script id the proxy names it by.</summary>
    private readonly Dictionary<string, string> modules = new(StringComparer.Ordinal);

    /// <summary>The modules whose symbols name a file of the user's.</summary>
    private readonly HashSet<string> naming = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each module's judgement, made at the first of its frames shown.</summary>
    private readonly Dictionary<string, bool> judged = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A source the proxy told of, its file read only while its module names none of the user's; the browser's
    /// own scripts are passed over.</summary>
    public void Heard(JsonElement parsed)
    {
        if (WebAssemblyValues.SourceOf(parsed) is not var (script, module, url))
        {
            return;
        }
        modules[script] = module;
        if (!naming.Contains(module) && WebAssemblyValues.PathOf(url) is { } path && own.Holds(path))
        {
            naming.Add(module);
            judged.Remove(module);
        }
    }

    /// <summary>The module a frame's code is of ("Wasm.dll"); null where the proxy told none.</summary>
    public string? ModuleOf(WebAssemblyFrame frame) => frame.Script is { } script ? modules.GetValueOrDefault(script) : null;

    /// <summary>Each module's types, read at the first of its frames shown.</summary>
    private readonly Dictionary<string, IReadOnlyDictionary<string, int>?> declared = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A frame by its type and method, without its namespace.</summary>
    public string NameOf(WebAssemblyFrame frame)
    {
        if (ModuleOf(frame) is not { } module)
        {
            return frame.ShortMethod(null);
        }
        if (!declared.TryGetValue(module, out IReadOnlyDictionary<string, int>? its))
        {
            declared[module] = its = types(module);
        }
        return frame.ShortMethod(its);
    }

    /// <summary>Whether a frame is of the user's code: its module's judgement, or, of a module the proxy told nothing of,
    /// whether its file is the user's.</summary>
    public bool IsOwn(WebAssemblyFrame frame)
    {
        if (ModuleOf(frame) is not { } module)
        {
            return frame.Path is { } path && own.Holds(path);
        }
        if (!judged.TryGetValue(module, out bool theirs))
        {
            judged[module] = theirs = own.HoldsModule(naming.Contains(module), builtUnoptimized(module));
        }
        return theirs;
    }

    /// <summary>Whether a module of the page was built unoptimized (a Debug build), as its assembly says in the first of
    /// <paramref name="built"/> that holds it, where the page's build left what the page loads; false where none does.</summary>
    public static bool BuiltUnoptimized(IReadOnlyList<string> built, string module) => InBuilt(built, module, AssemblyFacts.Read) is { Optimized: false };

    /// <summary>What is read of a module's assembly in the first of <paramref name="built"/> that holds it; null where none does.</summary>
    public static T? InBuilt<T>(IReadOnlyList<string> built, string module, Func<string, T?> read)
        where T : class
    {
        string file = Path.ChangeExtension(module, ".dll");
        return Path.GetFileName(file) != file ? null : built.Select(folder => read(Path.Combine(folder, file))).FirstOrDefault(found => found is not null);
    }
}
