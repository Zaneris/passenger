using System.IO;
using System.Reflection;

namespace Passenger.WinFormsDesigner;

/// <summary>Types by the names designer code writes them, read as the C# compiler reads them there: a keyword, a full name, a
/// name in the class's namespace or one around it, or one the usings bring, among the assemblies the app runs with (the
/// framework's, the project's and those it references), a nested type's after its holder's.</summary>
internal sealed class Types
{
    private static readonly Dictionary<string, Type> Keywords = new(StringComparer.Ordinal)
    {
        ["object"] = typeof(object), ["string"] = typeof(string), ["bool"] = typeof(bool), ["char"] = typeof(char), ["byte"] = typeof(byte),
        ["sbyte"] = typeof(sbyte), ["short"] = typeof(short), ["ushort"] = typeof(ushort), ["int"] = typeof(int), ["uint"] = typeof(uint),
        ["long"] = typeof(long), ["ulong"] = typeof(ulong), ["float"] = typeof(float), ["double"] = typeof(double), ["decimal"] = typeof(decimal),
    };

    private readonly IReadOnlyList<string> scopes;
    private readonly IReadOnlyList<string> around;
    private readonly IReadOnlyList<string> usings;
    private readonly Dictionary<string, Type?> found = new(StringComparer.Ordinal);
    private readonly Assembly? project;

    /// <param name="space">The class's namespace, whose own and outer namespaces' names it reads first.</param>
    /// <param name="usings">The namespaces the file's usings and the project's global ones bring.</param>
    public Types(string? space, IReadOnlyList<string> usings, Assembly? project)
    {
        this.project = project;
        List<string> outward = [];
        for (string? at = space; at is { Length: > 0 }; at = at.LastIndexOf('.') is var dot and > 0 ? at[..dot] : null)
        {
            outward.Add(at);
        }
        around = outward;
        this.usings = [.. usings.Distinct(StringComparer.Ordinal)];
        scopes = [.. around, .. this.usings, string.Empty];
    }

    /// <summary>A type as the code is to name it: its keyword, else its name alone where the class's namespaces or its usings
    /// bring that name to this type and no other (two usings bringing it make it ambiguous), else its full name.</summary>
    public string Spelled(Type type)
    {
        if (Keywords.FirstOrDefault(k => k.Value == type).Key is { } keyword)
        {
            return keyword;
        }
        if (type.IsArray)
        {
            return $"{Spelled(type.GetElementType()!)}[]";
        }
        string full = (type.FullName ?? type.Name).Replace('+', '.');
        if (type.IsGenericType || type.Namespace is not { Length: > 0 } space)
        {
            return full;
        }
        string local = full[(space.Length + 1)..];
        foreach (string outer in around)
        {
            if (Full($"{outer}.{local}") is { } shadowing)
            {
                return shadowing == type ? local : full;
            }
        }
        List<Type> brought = [.. usings.Select(u => Full($"{u}.{local}")).OfType<Type>().Distinct()];
        return brought is [var only] && only == type || brought.Count == 0 && Full(local) == type ? local : full;
    }

    /// <summary>A type by a name as the runtime writes one (assembly-qualified, a nested type's after a '+'), else by its
    /// name in the code's scope; null where neither finds one.</summary>
    public Type? Named(string name, bool ignoreCase = false) => Type.GetType(name, false, ignoreCase) ?? Find(name.Split(',')[0].Trim().Replace('+', '.'));

    /// <summary>Whether a failure is of a type, or of what it is made of, that can't be loaded.</summary>
    public static bool Unloaded(Exception failure) => failure is TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException;

    /// <summary>A type by its written name; null where none of that name is found. One that is there and can't be loaded throws why.</summary>
    public Type? Find(string written)
    {
        if (Keywords.TryGetValue(written, out Type? keyword))
        {
            return keyword;
        }
        if (found.TryGetValue(written, out Type? known))
        {
            return known;
        }
        Type? resolved = null;
        foreach (string scope in scopes)
        {
            if ((resolved = Full(scope.Length == 0 ? written : $"{scope}.{written}")) is not null)
            {
                break;
            }
        }
        if (resolved is null && Places.FirstOrDefault(p => p.Project == project).Assemblies is { } places)
        {
            Held(written, places);
        }
        found[written] = resolved;
        return resolved;
    }

    /// <summary>What each full name asked was found to be, looked for from a project (none for a blank form's), and the
    /// assemblies looked in, while no other is loaded: a drawing asks thousands of names, nearly all of them again.</summary>
    private static readonly Dictionary<(Assembly? Project, string Name), Type?> Known = [];
    private static readonly List<(Assembly? Project, Assembly[] Assemblies)> Places = [];

    /// <summary>How many assemblies were loaded since the start, and how many as <see cref="Known"/> was begun.</summary>
    private static int loads;
    private static int knownAt;

    /// <summary>How many names were looked for in the assemblies since the start.</summary>
    public static int Looked { get; private set; }

    static Types() => AppDomain.CurrentDomain.AssemblyLoad += (_, e) =>
    {
        if (!e.LoadedAssembly.IsDynamic)
        {
            Interlocked.Increment(ref loads);
        }
    };

    /// <summary>A type by a full name, its dots past a type's name read as nesting.</summary>
    private Type? Full(string name)
    {
        if (Volatile.Read(ref loads) is var now && now != knownAt)
        {
            Known.Clear();
            Places.Clear();
            knownAt = now;
        }
        if (!Known.TryGetValue((project, name), out Type? known))
        {
            known = LookedFor(name);
            Known[(project, name)] = known;
        }
        return known;
    }

    /// <summary>Throws why a type can't be loaded where an assembly has one of this name: asked not to throw, .NET answers that there is none where what it is built on is in a library that isn't there.</summary>
    private static void Held(string written, Assembly[] places)
    {
        foreach (Assembly assembly in places.Where(p => written.Contains('.') && Outside(p)))
        {
            try
            {
                assembly.GetType(written, throwOnError: true);
            }
            catch (TypeLoadException)
            {
                // It has none of the name.
            }
        }
    }

    /// <summary>Whether an assembly is none of .NET's or Windows Forms' own, whose types are all there or not at all.</summary>
    public static bool Outside(Assembly assembly) => !assembly.IsDynamic && Path.GetDirectoryName(assembly.Location) is { } folder && folder != OfNet && folder != OfDesktop;

    private static readonly string? OfNet = Path.GetDirectoryName(typeof(object).Assembly.Location), OfDesktop = Path.GetDirectoryName(typeof(System.Windows.Forms.Form).Assembly.Location);

    private Type? LookedFor(string name)
    {
        Looked++;
        if (Places.FirstOrDefault(p => p.Project == project).Assemblies is not { } places)
        {
            places = [.. Assemblies().Distinct()];
            Places.Add((project, places));
        }
        string runtime = name;
        while (true)
        {
            foreach (Assembly assembly in places)
            {
                if (assembly.GetType(runtime, throwOnError: false) is { } type)
                {
                    return type;
                }
            }
            int dot = runtime.LastIndexOf('.');
            if (dot < 0)
            {
                return null;
            }
            runtime = $"{runtime[..dot]}+{runtime[(dot + 1)..]}";
        }
    }

    /// <summary>The assemblies of the types designer code names most, loaded whether or not anything has used them yet.</summary>
    private static readonly Assembly[] Framework = [.. new[] { typeof(System.Windows.Forms.Form), typeof(System.Drawing.Point), typeof(System.Drawing.Color),
        typeof(System.Drawing.Font), typeof(System.ComponentModel.Component), typeof(System.ComponentModel.TypeConverter) }.Select(t => t.Assembly).Distinct()];

    /// <summary>The assemblies a name is looked for in: the project's, Windows Forms', every one loaded, then those the project
    /// references.</summary>
    private IEnumerable<Assembly> Assemblies()
    {
        if (project is not null)
        {
            yield return project;
        }
        foreach (Assembly framework in Framework)
        {
            yield return framework;
        }
        foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (loaded != project && !loaded.IsDynamic)
            {
                yield return loaded;
            }
        }
        foreach (Assembly taken in Referenced(project, string.Empty))
        {
            yield return taken;
        }
    }

    /// <summary>The assemblies a project references that load, why one did not said on standard error, for a purpose
    /// (" for the Toolbox") where it has one.</summary>
    public static IEnumerable<Assembly> Referenced(Assembly? project, string purpose)
    {
        foreach (AssemblyName referenced in project?.GetReferencedAssemblies() ?? [])
        {
            Assembly? taken = null;
            try
            {
                taken = Assembly.Load(referenced);
            }
            catch (Exception missing) when (missing is FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                Console.Error.WriteLine($"{referenced.Name} did not load{purpose}: {missing.Message}");
            }
            if (taken is not null)
            {
                yield return taken;
            }
        }
    }
}
