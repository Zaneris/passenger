using System.Collections.Concurrent;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>Where modern .NET has a type of .NET Framework's: with Windows Forms or WPF (<paramref name="Desktop"/>), in a package,
/// in name alone, every use of it throwing (<paramref name="Hollow"/>), or nowhere.</summary>
public sealed record TypePlace(string? Desktop, string? Package, bool Hollow)
{
    /// <summary>Windows Forms' own references bring it.</summary>
    public const string Forms = "forms";

    /// <summary>WPF's own references bring it.</summary>
    public const string Wpf = "wpf";

    /// <summary>Whether a project that uses Windows Forms, or WPF, has it by that alone: what a package has as well, both bring.</summary>
    public bool IsIn(bool forms, bool wpf) => Desktop switch { Forms => forms || (wpf && Package is not null), Wpf => wpf, _ => false };

    /// <summary>Whether code using it can't run on modern .NET, whatever the project references.</summary>
    public bool IsGone => Hollow || (Desktop is null && Package is null);
}

/// <summary>The types of .NET Framework that one release of modern .NET doesn't have in every project, as tools/framework-types.py
/// read both's reference assemblies (NetFrameworkTypes.10.txt). A release without a table is none a project is moved to
/// (<see cref="Knows"/>), as nothing found there would say nothing.</summary>
public sealed class ModernTypes
{
    private const string Named = "Passenger.Workspace.NetFrameworkTypes.";

    private static readonly ConcurrentDictionary<int, Lazy<ModernTypes>> Tables = new();

    private readonly Dictionary<string, Dictionary<string, TypePlace>> table = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> packages = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> absent = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> components = new(StringComparer.Ordinal);

    private ModernTypes(int major)
    {
        using Stream held = typeof(ModernTypes).Assembly.GetManifestResourceStream(NameOf(major)) ?? throw new ArgumentOutOfRangeException(nameof(major), major, "a .NET no table is of");
        using StreamReader reader = new(held);
        TypePlace? place = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("; ", StringComparison.Ordinal))
            {
                MadeFrom = line[2..];
                foreach (string[] package in MadeFrom[(MadeFrom.IndexOf(" from ", StringComparison.Ordinal) + " from ".Length)..].Split(", ").Select(p => p.Split(' ')).Where(p => p.Length == 2))
                {
                    packages[package[0]] = package[1];
                }
            }
            else if (line.StartsWith("! ", StringComparison.Ordinal))
            {
                absent.UnionWith(line[2..].Split(' '));
            }
            else if (line.StartsWith("+ ", StringComparison.Ordinal) && line.IndexOf(": ", StringComparison.Ordinal) is var of)
            {
                components[line[2..of]] = [.. line[(of + 2)..].Split(' ')];
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                string[] named = line[2..].Split(' ');
                string? desktop = named[0] is TypePlace.Forms or TypePlace.Wpf ? named[0] : null;
                place = new TypePlace(desktop, named[0] is "gone" or "hollow" || (desktop is not null && named.Length == 1) ? null : named[^1], named[0] == "hollow");
            }
            else if (place is not null && line.IndexOf(": ", StringComparison.Ordinal) is > 0 and int colon)
            {
                string space = line[..colon];
                Dictionary<string, TypePlace> types = table.TryGetValue(space, out Dictionary<string, TypePlace>? had) ? had : table[space] = new(StringComparer.Ordinal);
                foreach (string name in line[(colon + 2)..].Split(' '))
                {
                    types[name] = place;
                }
            }
        }
        if (table.Count == 0 || absent.Count == 0 || components.Count == 0)
        {
            throw Empty(major);
        }
    }

    [VerbatimWords("a table the app carries gone, which only a broken build reaches and a bug report reads")]
    private static InvalidDataException Empty(int major) => new($"{NameOf(major)} holds no types: nothing would be found missing");

    /// <summary>What the table was made from, by its own first line.</summary>
    public string MadeFrom { get; } = string.Empty;

    /// <summary>The packages the table was read from, each at that version: one there is, whichever numbers its maker gives it.</summary>
    public IReadOnlyDictionary<string, string> Packages => packages;

    /// <summary>Whether a release has a table, so that what it lacks is found.</summary>
    public static bool Knows(int major) => typeof(ModernTypes).Assembly.GetManifestResourceInfo(NameOf(major)) is not null;

    /// <summary>A release's table, read once.</summary>
    public static ModernTypes For(int major) => Tables.GetOrAdd(major, m => new Lazy<ModernTypes>(() => new ModernTypes(m))).Value;

    /// <summary>Where a type of a namespace is; null for one every project has, and for any that isn't .NET Framework's.</summary>
    public TypePlace? Of(string space, string name) => table.TryGetValue(space, out Dictionary<string, TypePlace>? types) ? types.GetValueOrDefault(name) : null;

    /// <summary>The names of a namespace's types that aren't in every project, each with its place.</summary>
    public IReadOnlyDictionary<string, TypePlace> In(string space) => table.GetValueOrDefault(space) ?? [];

    /// <summary>Whether a namespace of .NET Framework's isn't in every project, so a using of it compiles only beside what
    /// brings it.</summary>
    public bool IsAbsent(string space) => absent.Contains(space);

    /// <summary>Whether a class of modern .NET's own is a component, whose properties a designer saves.</summary>
    public bool IsComponent(string space, string name) => components.TryGetValue(space, out HashSet<string>? named) && named.Contains(name);

    private static string NameOf(int major) => $"{Named}{ModernProject.Said(major)}.txt";
}
