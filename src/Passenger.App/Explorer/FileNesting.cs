using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Workspace;
using Passenger.Xaml.Localization;

namespace Passenger.App.Explorer;

/// <summary>File nesting in the Solution view: a file shown under the one it belongs to, one level deep, by its
/// project's DependentUpon and, while "Show files with the same names as nested" is on, by name, a suffix on a parent's
/// name and another on its dependent's after the same start (Counter.razor, Counter.razor.cs), a compose file's override
/// under the file it overrides. A move or rename of the parent takes its dependents along, renamed as it is.</summary>
public static partial class FileNesting
{
    /// <summary>The languages the CLR rules are made for.</summary>
    private static readonly string[] Languages = [".cs", ".vb"];

    /// <summary>The default rules, (parent suffix, child suffix), Rider 2026.2's: its own, Razor's and Web Forms',
    /// JavaScript's and TypeScript's, Less's and Sass's; shown by File Nesting.</summary>
    public static IReadOnlyList<(string Parent, string Child)> Defaults { get; } = [.. RiderRules().Distinct()];

    /// <summary>The rules matched: the defaults, each combined with those that go on from its child or lead to its
    /// parent (.cs to .resx and .resx to .designer.cs make .cs to .designer.cs).</summary>
    private static readonly IReadOnlyList<(string Parent, string Child)> Combined = Combine(Defaults);

    private static IEnumerable<(string Parent, string Child)> RiderRules()
    {
        foreach (string code in Languages)
        {
            yield return (code, ".designer" + code);
            yield return (code, ".resx");
            yield return (code, ".context" + code);
            yield return (".xaml", ".xaml" + code);
            yield return (".resx", ".designer" + code);
            yield return (".settings", ".designer" + code);
            yield return (".tt", ".generated" + code);
            yield return (".edmx", ".designer" + code);
            yield return (".xsd", ".designer" + code);
            yield return (RazorFiles.Page, RazorFiles.Page + code);
            yield return (RazorFiles.Component, RazorFiles.Component + code);
            foreach (string page in (string[])[".aspx", ".asax", ".ascx", ".master"])
            {
                yield return (page, page + code);
                yield return (page, page + ".designer" + code);
            }
        }
        foreach (string markup in (string[])[RazorFiles.Component, RazorFiles.Page])
        {
            foreach (string asset in (string[])[".css", ".scss", ".sass", ".js"])
            {
                yield return (markup, markup + asset);
            }
        }
        foreach (string child in (string[])[".min.js", ".min.js.map", ".map", ".js.map", "-compiled.js", "-compiled.js.map"])
        {
            yield return (".js", child);
        }
        yield return (".cjs", ".cjs.map");
        yield return (".mjs", ".mjs.map");
        yield return (".jsx", ".js");
        yield return (".jsx", ".js.map");
        yield return (".es6", ".js");
        yield return (".es6", ".js.map");
        foreach ((string source, string[] outputs) in (IEnumerable<(string, string[])>)[(".ts", [".js", ".mjs", ".cjs"]), (".mts", [".js", ".mjs"]), (".cts", [".js", ".cjs"]), (".tsx", [".js", ".jsx"])])
        {
            foreach (string output in outputs)
            {
                yield return (source, output);
                yield return (source, output + ".map");
            }
        }
        foreach (string style in (string[])[".less", ".sass", ".scss"])
        {
            yield return (style, ".css");
            yield return (style, ".css.map");
        }
    }

    private static List<(string Parent, string Child)> Combine(IReadOnlyList<(string Parent, string Child)> rules)
    {
        List<(string Parent, string Child)> all = [.. rules];
        HashSet<(string, string)> known = [.. all.Select(r => (r.Parent.ToLowerInvariant(), r.Child.ToLowerInvariant()))];
        // A rule found by combining is combined in turn, until no new one comes.
        for (int at = 0; at < all.Count; at++)
        {
            (string parent, string child) = all[at];
            foreach ((string p, string c) in all.ToList())
            {
                if (string.Equals(p, child, StringComparison.OrdinalIgnoreCase) && known.Add((parent.ToLowerInvariant(), c.ToLowerInvariant())))
                {
                    all.Add((parent, c));
                }
                if (string.Equals(c, parent, StringComparison.OrdinalIgnoreCase) && known.Add((p.ToLowerInvariant(), child.ToLowerInvariant())))
                {
                    all.Add((p, child));
                }
            }
        }
        return all;
    }

    /// <summary>ASP.NET Core's settings for an environment (appsettings.Development.json) go under its settings for all
    /// (appsettings.json), which no suffix rule says.</summary>
    public const string EnvironmentParent = AppSettingsFiles.Base;

    public static string EnvironmentChildren => AppSettingsFiles.Of("*");

    /// <summary>A form's .resx for a language (Form1.de.resx) goes under the form's code beside its neutral one, which no suffix
    /// rule says; a language's of no code of its name stays beside the neutral one.</summary>
    public const string LanguageParent = "Form1.cs, Form1.vb";

    public const string LanguageChildren = "Form1.de.resx";

    private static string? Spoken(string name, Dictionary<string, string> named)
    {
        if (!name.EndsWith(".resx", StringComparison.OrdinalIgnoreCase) || ResourceFiles.CultureOf(name[..^".resx".Length]) is not { Length: > 0 } culture)
        {
            return null;
        }
        string stem = name[..^(culture.Length + 1 + ".resx".Length)];
        return !named.ContainsKey(stem + ".resx") ? null : named.GetValueOrDefault(stem + ".cs") ?? named.GetValueOrDefault(stem + ".vb");
    }

    /// <summary>A compose file's override (docker-compose.api.override.yml, compose.override.yaml) goes under the compose
    /// file of its name without .override, of its extension else the other, which no suffix rule says alone.</summary>
    public const string ComposeParent = "docker-compose.api.yml, compose.yaml";

    public const string ComposeChildren = "docker-compose.api.override.yml, compose.override.yaml";

    [GeneratedRegex(@"^(?<stem>.+)\.override\.(?<extension>ya?ml)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComposeOverride();

    /// <summary>The compose file an override of a folder goes under, by the rule <see cref="ComposeParent"/> says; null for
    /// a file that is no compose file's override, or whose file is not there.</summary>
    private static string? Overridden(string name, Dictionary<string, string> named)
    {
        if (!Containers.ComposeFiles.IsCompose(name) || ComposeOverride().Match(name) is not { Success: true } over)
        {
            return null;
        }
        string extension = over.Groups["extension"].Value;
        string other = extension.Length == 3 ? "yaml" : "yml";
        return named.GetValueOrDefault($"{over.Groups["stem"].Value}.{extension}") ?? named.GetValueOrDefault($"{over.Groups["stem"].Value}.{other}");
    }

    /// <summary>The files of one folder shown under another of them, each to the file it goes under, by path: what the
    /// project says it depends on first, then the name rules when <paramref name="byName"/>, names compared as their folder
    /// tells letter case. Nesting is one level: a file whose parent is nested itself goes under that one's parent.</summary>
    public static IReadOnlyDictionary<string, string> Parents(IReadOnlyCollection<string> files, ProjectModel? project, bool byName) =>
        Parents(files, project?.DependentUpon() ?? [], byName);

    /// <summary><see cref="Parents(IReadOnlyCollection{string}, ProjectModel?, bool)"/> with what the project's files depend
    /// on given, each file's path to its parent's.</summary>
    public static IReadOnlyDictionary<string, string> Parents(IReadOnlyCollection<string> files, IReadOnlyDictionary<string, string> dependentUpon, bool byName)
    {
        Dictionary<string, string> named = new(files.Count == 0 ? StringComparer.Ordinal : PathNames.NamesIn(Path.GetDirectoryName(files.First())!));
        foreach (string file in files)
        {
            named.TryAdd(Path.GetFileName(file), file);
        }
        Dictionary<string, List<string>> candidates = new(StringComparer.Ordinal);
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            List<string> found = [];
            if (dependentUpon.TryGetValue(file, out string? declared) && named.TryGetValue(Path.GetFileName(declared), out string? owner)
                && PathNames.Same(owner, declared) && owner != file)
            {
                found.Add(owner);
            }
            if (byName)
            {
                foreach ((string parent, string child) in Combined)
                {
                    if (name.Length > child.Length && name.EndsWith(child, StringComparison.OrdinalIgnoreCase)
                        && named.TryGetValue(name[..^child.Length] + parent, out string? match) && match != file && !found.Contains(match))
                    {
                        found.Add(match);
                    }
                }
                if (AppSettingsFiles.EnvironmentOf(name) is not null && named.TryGetValue(EnvironmentParent, out string? settings) && !found.Contains(settings))
                {
                    found.Add(settings);
                }
                if (Spoken(name, named) is { } spoken && !found.Contains(spoken))
                {
                    found.Add(spoken);
                }
                if (Overridden(name, named) is { } overridden && overridden != file && !found.Contains(overridden))
                {
                    found.Add(overridden);
                }
            }
            if (found.Count > 0)
            {
                candidates[file] = found;
            }
        }
        Dictionary<string, string> parents = new(StringComparer.Ordinal);
        foreach ((string child, List<string> found) in candidates)
        {
            if (Top(child, found, candidates) is { } top)
            {
                parents[child] = top;
            }
        }
        return parents;
    }

    /// <summary>The file a nested one goes under: of those it could, the first nested in none, else the one the first
    /// goes under; none when they go round in a circle.</summary>
    private static string? Top(string child, List<string> found, Dictionary<string, List<string>> candidates)
    {
        if (found.FirstOrDefault(p => !candidates.ContainsKey(p)) is { } top)
        {
            return top;
        }
        HashSet<string> seen = [child];
        string at = found[0];
        while (candidates.TryGetValue(at, out List<string>? above))
        {
            if (!seen.Add(at))
            {
                return null;
            }
            at = above.FirstOrDefault(p => !candidates.ContainsKey(p)) ?? above[0];
        }
        return at == child ? null : at;
    }

    /// <summary>The files shown under one, where it is on disk now, by name.</summary>
    public static IReadOnlyList<string> DependentsOf(string path, ProjectModel? project, bool byName) =>
        DependentsOf([(path, project)], byName).GetValueOrDefault(path) ?? [];

    /// <summary>The files the Solution view shows under each of several (each with its project), by the path given, those in
    /// its own folder on disk: an evaluated project's from the files it holds where the file shows (none under one it does
    /// not hold, none it removes or hides), until then its folder's on disk. Each place is read and nested once, so files
    /// chosen together in a folder of thousands cost the folder once, not once each.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> DependentsOf(IReadOnlyCollection<(string Path, ProjectModel? Project)> files, bool byName)
    {
        Dictionary<string, IReadOnlyList<string>> found = new(StringComparer.Ordinal);
        Dictionary<string, ProjectFiles> held = new(StringComparer.Ordinal);
        Dictionary<(string Place, string? Project), (ProjectModel? Project, List<string> Chosen)> places = [];
        foreach ((string path, ProjectModel? project) in files)
        {
            if (Path.GetDirectoryName(path) is not { } folder || !File.Exists(path))
            {
                continue;
            }
            string? place = folder;
            if (project is { IsEvaluated: true })
            {
                if (!held.TryGetValue(project.Path, out ProjectFiles? shown))
                {
                    held[project.Path] = shown = new ProjectFiles(project);
                }
                place = shown.PlaceOf(path);
            }
            if (place is null)
            {
                found[path] = [];
                continue;
            }
            if (!places.TryGetValue((place, project?.Path), out (ProjectModel? Project, List<string> Chosen) together))
            {
                places[(place, project?.Path)] = together = (project, []);
            }
            together.Chosen.Add(path);
        }
        foreach (((string place, string? owner), (ProjectModel? project, List<string> chosen)) in places)
        {
            if ((owner is not null && held.TryGetValue(owner, out ProjectFiles? shown) ? Shown(shown, place) : OnDisk(place)) is not { } listed)
            {
                continue;
            }
            ILookup<string, string> under = Parents(listed, project, byName).ToLookup(p => p.Value, p => p.Key, PathNames.Comparer);
            foreach (string path in chosen)
            {
                string folder = Path.GetDirectoryName(path)!;
                found[path] = [.. under[PathNames.Canonical(path)].Where(d => PathNames.Same(Path.GetDirectoryName(d)!, folder)).Order(NameOrder.Instance)];
            }
        }
        return found;

        static List<string> Shown(ProjectFiles shown, string place) => [.. shown.FilesIn(place).Where(f => !FolderWalk.IsMomentary(f.Name)).Select(f => f.Path)];

        static List<string>? OnDisk(string folder)
        {
            try
            {
                return [.. Directory.EnumerateFiles(folder)
                    .Where(f => !FolderWalk.IsMomentary(Path.GetFileName(f)) && !PathNames.IsSystemFile(Path.GetFileName(f)))
                    .Select(PathNames.Canonical)];
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary>A dependent's name once its parent is renamed: the part named after the parent (its name without its
    /// extension) takes the new one's, Counter.razor.cs going with Counter.razor to Clicker.razor.cs; a name that does not
    /// begin with it is kept.</summary>
    public static string Renamed(string dependent, string parentName, string newParentName)
    {
        string name = Path.GetFileName(dependent);
        string stem = Path.GetFileNameWithoutExtension(parentName);
        return stem.Length > 0 && name.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(newParentName) + name[stem.Length..]
            : name;
    }
}
