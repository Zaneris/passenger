using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>A project whose XAML names files and whose files XAML names: the folder it is in now, the one it was in before files moved, and the
/// name its build gives its assembly.</summary>
public sealed record SourceProject(string Folder, string Was, string AssemblyName);

/// <summary>The files a XAML file names by their paths (an include's or a picture's <c>Source</c>, WPF's <c>StartupUri</c>) once files and folders
/// moved, it among them or not.</summary>
public static class XamlSources
{
    /// <summary>The attributes whose value is a file's path where it is a path from the file's own folder; one written from a project's folder
    /// or with an assembly's name (<c>/Theme/Tokens.axaml</c>, <c>avares://</c>) is one in any.</summary>
    private static readonly HashSet<string> Named = new(StringComparer.Ordinal) { "Source", "StartupUri", "UriSource", "ImageSource", "NavigateUri", "Icon" };

    /// <summary>The edits that have a file (at <paramref name="file"/> now) name what it named where that is now, each path written as it was: from its
    /// own folder, its project's, or with an assembly's name; and the paths that can't, as what they name is in another project now, as written.
    /// A path that named nothing <paramref name="there"/> finds is left.</summary>
    public static (IReadOnlyList<TextEdit> Edits, IReadOnlyList<string> Left) Followed(string text, string file, IReadOnlyList<(string From, string To)> moves, IReadOnlyList<SourceProject> projects,
        Func<string, bool> there)
    {
        List<TextEdit> edits = [];
        List<string> left = [];
        string was = PathNames.BeforeMoves(file, moves);
        foreach (XmlAttribute attribute in XmlTree.Parse(text).Elements.SelectMany(e => e.Attributes).Where(a => a is { IsValueClosed: true, Prefix.Length: 0 }))
        {
            if (attribute.Value.TrimStart().StartsWith('{') || SourceName.Of(attribute.Value) is not { } named || named.FromFile && !Named.Contains(attribute.LocalName))
            {
                continue;
            }
            SourceProject? own = Of(file, p => p.Folder);
            SourceProject? holding = named.FromFile ? own : named.Assembly is null ? own : projects.FirstOrDefault(p => string.Equals(p.AssemblyName, named.Assembly, named.Compared));
            string? before = named.FromFile ? Path.GetDirectoryName(was) : named.Assembly is null ? Of(was, p => p.Was)?.Was : holding?.Was;
            string? now = named.FromFile ? Path.GetDirectoryName(file) : holding?.Folder;
            if (before is null || now is null)
            {
                continue;
            }
            string target = PathNames.AfterMoves(Path.GetFullPath(Path.Combine(before, named.Inside)), moves);
            if (PathNames.Same(Path.GetFullPath(Path.Combine(now, named.Inside)), target) && Path.GetFileName(target) == Path.GetFileName(named.Inside) || !there(target))
            {
                continue;
            }
            if (Of(target, p => p.Folder) != holding)
            {
                left.Add(attribute.Value.Trim());
                continue;
            }
            string inside = Path.GetRelativePath(now, target).Replace('\\', '/');
            edits.Add(new TextEdit(attribute.ValueStart, attribute.ValueRange.Length, XmlEntities.Encode(named.With(inside), attribute.Quote)));
        }
        return (edits, left);

        // The nearest project above a file, which is the one that has it.
        SourceProject? Of(string path, Func<SourceProject, string> folder) => projects.Where(p => PathNames.IsUnder(path, folder(p))).MaxBy(p => folder(p).Length);
    }
}

/// <summary>What an include's or asset's <c>Source</c> names, as written: a file of an assembly by its name (compared as its kind of URI compares
/// it) and its path there, the project's own where it names none, or a path from the file's own folder.</summary>
/// <param name="Before">The value up to that path.</param>
/// <param name="Written">That path as the value writes it.</param>
/// <param name="Escaped">Whether the value is a URI, whose path is read unescaped.</param>
public sealed record SourceName(string? Assembly, StringComparison Compared, bool FromFile, string Before, string Written, bool Escaped)
{
    private const string Pack = "pack://application:,,,";
    private const string Component = ";component/";
    private const string Avares = "avares://";

    /// <summary>The path named, as the disk has it.</summary>
    public string Inside => Escaped ? Uri.UnescapeDataString(Written) : Written;

    /// <summary>What a value names; null for a URI of another scheme, or nothing.</summary>
    public static SourceName? Of(string source)
    {
        string value = source.Trim();
        bool escaped = false;
        string rooted = value;
        if (value.StartsWith(Pack, StringComparison.OrdinalIgnoreCase))
        {
            rooted = "/" + value[Pack.Length..].TrimStart('/');
        }
        else if (value.StartsWith(WinUIDialect.AppScheme, StringComparison.OrdinalIgnoreCase))
        {
            (rooted, escaped) = ("/" + value[WinUIDialect.AppScheme.Length..].TrimStart('/'), true);
        }
        int component = rooted.StartsWith('/') ? rooted.IndexOf(Component, StringComparison.OrdinalIgnoreCase) : -1;
        if (component > 0)
        {
            // /Assembly[;Version][;Key];component/path
            return Named(rooted[1..component].Split(';')[0], StringComparison.OrdinalIgnoreCase, rooted[(component + Component.Length)..], escaped: true);
        }
        if (value.StartsWith(Avares, StringComparison.Ordinal))
        {
            string rest = value[Avares.Length..];
            int slash = rest.IndexOf('/');
            return slash < 0 ? null : Named(rest[..slash], StringComparison.Ordinal, rest[(slash + 1)..], escaped: true);
        }
        if (rooted.Contains("://", StringComparison.Ordinal) || rooted.Length == 0)
        {
            return null;
        }
        return Named(null, StringComparison.Ordinal, rooted.TrimStart('/'), escaped, fromFile: !rooted.StartsWith('/'));

        // Each ends with its path.
        SourceName Named(string? assembly, StringComparison compared, string path, bool escaped, bool fromFile = false) =>
            new(assembly, compared, fromFile, value[..^path.Length], path, escaped);
    }

    /// <summary>The value naming another path there, escaped only where this one is or has to be.</summary>
    public string With(string inside) => Before + (Escaped && (Written.Contains('%') || inside.AsSpan().IndexOfAny("%#?") >= 0)
        ? string.Join('/', inside.Split('/').Select(Uri.EscapeDataString)) : inside);
}
