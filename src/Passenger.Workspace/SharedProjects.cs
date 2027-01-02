using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>A shared project (.shproj): a solution's project whose files each project importing its items file (.projitems)
/// compiles as its own. It is never evaluated (its imports are Visual Studio's alone): what it holds is the items its items
/// file names, read as text, <c>$(MSBuildThisFileDirectory)</c> being that file's folder, and a file made, moved or
/// deleted in its folder is written into or out of that file, through <see cref="XmlText"/> as <see cref="ProjectEdits"/>
/// writes a project, the rest of its text as it was.</summary>
public static class SharedProjects
{
    public const string Extension = ".shproj";

    /// <summary>The item types that are files, beside which an item naming a file that is there is one too.</summary>
    private static readonly HashSet<string> FileTypes = new(MSBuildNames.FileItemTypes, StringComparer.OrdinalIgnoreCase);

    public static bool Is(string path) => Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase);

    public static bool IsItemsFile(string path) => Path.GetExtension(path).Equals(EvaluatedItem.SharedItemsExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>The items file a shared project imports (its Import labelled Shared, else the first naming a .projitems),
    /// else the one named as it is beside it.</summary>
    public static string ItemsFileOf(string shproj)
    {
        string folder = Path.GetDirectoryName(shproj)!;
        if (Text(shproj) is { } text && Parsed(text) is { Root: { } root })
        {
            List<(bool Labelled, string Path)> imports = [.. root.Descendants().Where(e => e.Name.LocalName == "Import")
                .Select(e => (Labelled: (string?)e.Attribute("Label") == "Shared", Path: Resolved(folder, (string?)e.Attribute("Project") ?? string.Empty)))
                .Where(i => i.Path is { } path && IsItemsFile(path))
                .Select(i => (i.Labelled, i.Path!))];
            if (imports.Count > 0)
            {
                return NamedPaths.Canonical(imports.OrderByDescending(i => i.Labelled).First().Path, shproj);
            }
        }
        return NamedPaths.Canonical(Path.ChangeExtension(shproj, EvaluatedItem.SharedItemsExtension), shproj);
    }

    /// <summary>The id a shared project gives itself (its ProjectGuid, braced, in capitals), which a solution lists it by
    /// and its items file shares; null where it gives none.</summary>
    public static string? GuidOf(string shproj) => Text(shproj) is { } text && Parsed(text) is { Root: { } root }
        && root.Descendants().FirstOrDefault(e => e.Name.LocalName == "ProjectGuid" && !e.HasElements)?.Value.Trim() is { } written
        && Guid.TryParse(written, out Guid id) ? id.ToString("B").ToUpperInvariant() : null;

    /// <summary>The files an items file names as they are on disk now, a wildcard's found under its folder; none for one
    /// that is not there or does not read.</summary>
    public static IReadOnlyList<EvaluatedItem> ItemsOf(string projitems) => Text(projitems) is { } text
        ? ItemsIn(text, projitems, folder => PathNames.FilesUnder(folder, ProjectFolders.Enters).SelectMany(f => f.Files))
        : [];

    /// <summary>The files an items file's text names, each by its canonical path once: every item of a file's type (or naming
    /// a path with no wildcard) in its item groups, but those it hides (Visible false), a wildcard's from what
    /// <paramref name="filesUnder"/> finds under its folder, then what an Exclude or a later Remove takes out. A value naming
    /// anything else MSBuild expands (a property but its own folder, an item list) names nothing here.</summary>
    public static IReadOnlyList<EvaluatedItem> ItemsIn(string text, string projitems, Func<string, IEnumerable<string>> filesUnder)
    {
        if (Parsed(text) is not { Root: { } root })
        {
            return [];
        }
        string folder = Path.GetDirectoryName(projitems)!;
        List<EvaluatedItem> items = [];
        foreach (XElement item in ItemsIn(root))
        {
            string type = item.Name.LocalName;
            if (Patterns(folder, ProjectItems.Value(item, "Remove")) is { Count: > 0 } removed)
            {
                items.RemoveAll(i => i.Type == type && removed.Any(r => r(i.Path)));
            }
            if (ProjectItems.Value(item, "Include") is not { } include || "false".Equals(ProjectItems.Value(item, MSBuildNames.Visible)?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            List<Func<string, bool>> excluded = Patterns(folder, ProjectItems.Value(item, "Exclude"), exclude: true);
            string? link = ProjectItems.Value(item, MSBuildNames.Link) is { Length: > 0 } linked ? linked : null;
            string? dependent = ProjectItems.Value(item, MSBuildNames.DependentUpon) is { Length: > 0 } upon ? upon : null;
            foreach (string part in ItemPaths.Parts(include))
            {
                if (ProjectItems.PathOf(folder, part) is not { } named)
                {
                    continue;
                }
                IEnumerable<string> found = !named.Glob ? [named.Whole] : NamedPaths.MayAsk(named.Path, projitems) ? filesUnder(named.Path).Where(Matching(named)) : [];
                foreach (string path in found.Where(p => !excluded.Any(e => e(p))))
                {
                    if (!items.Any(i => i.Type == type && PathNames.Same(i.Path, path)) && (FileTypes.Contains(type) || NamedPaths.IsFile(path, projitems)))
                    {
                        items.Add(new EvaluatedItem(type, path, named.Glob ? null : link, dependent));
                    }
                }
            }
        }
        return items;
    }

    /// <summary>The namespace its files' code takes, as Visual Studio names it in the items file (Import_RootNamespace);
    /// null where it names none.</summary>
    public static string? RootNamespaceOf(string projitems) => Text(projitems) is { } text && Parsed(text) is { Root: { } root }
        ? root.Descendants().FirstOrDefault(e => e.Name.LocalName == "Import_RootNamespace" && !e.HasElements)?.Value.Trim() is { Length: > 0 } named ? named : null
        : null;

    /// <summary>Files made in a shared project's folder written into its items file, those it takes already (<see cref="WithAdded"/>)
    /// left as they are. Whether it changed; a file that does not read as a project throws.</summary>
    public static bool Add(string projitems, IReadOnlyCollection<string> files) => Write(projitems, text => WithAdded(text, projitems, files));

    /// <summary>The files and folders deleted taken out of an items file: every name of one, or of a file under one
    /// (<see cref="WithRemoved"/>). Whether it changed.</summary>
    public static bool Remove(string projitems, IReadOnlyCollection<string> paths) => Write(projitems, text => WithRemoved(text, projitems, paths));

    /// <summary>Files left on disk taken out of an items file, as Exclude from Project takes them (<see cref="WithExcluded"/>).
    /// Whether it changed; one it would still take throws, saying so.</summary>
    public static bool Exclude(string projitems, IReadOnlyCollection<string> files) => Write(projitems, text => WithExcluded(text, projitems, files));

    /// <summary>An items file following files and folders moved: what moved within its folder is named where it went, in a
    /// list too, unless a wildcard of its type takes it there (<see cref="ProjectEdits.MoveItems"/>), what left it is taken
    /// out, and the files of what came into it from elsewhere are written in (<paramref name="came"/>, those now under it).
    /// Whether it changed.</summary>
    public static bool Follow(string projitems, IReadOnlyList<(string From, string To)> moves, Func<string, IEnumerable<string>> came)
    {
        string folder = Path.GetDirectoryName(projitems)!;
        string was = PathNames.BeforeMoves(folder, moves);
        bool changed = ProjectEdits.MoveItems(projitems, moves);
        List<string> left = [.. moves.Where(m => PathNames.IsUnder(m.From, was) && !PathNames.IsUnder(m.To, folder)).Select(m => m.To)];
        List<string> come = [.. moves.Where(m => !PathNames.IsUnder(m.From, was) && PathNames.IsUnder(m.To, folder)).SelectMany(m => came(m.To))];
        changed |= Leave(projitems, left, came);
        changed |= come.Count > 0 && Add(projitems, come);
        return changed;
    }

    /// <summary>What a move took out of a project's or an items file's folder taken out of its text, which names it where it went by now
    /// (<paramref name="left"/>, with the files under each): the items naming it, a wildcard over it too, and the Updates of its
    /// files. Whether it changed.</summary>
    public static bool Leave(string file, IReadOnlyCollection<string> left, Func<string, IEnumerable<string>> files) => left.Count > 0
        && Write(file, text => WithoutUpdates(WithRemoved(text, file, left, wildcards: true), file, [.. left.SelectMany(files)]));

    /// <summary>An items file's text with files written in as Visual Studio writes one (from <c>$(MSBuildThisFileDirectory)</c>,
    /// the separators its items have), of the type its kind takes (<see cref="TypeOf"/>), as <see cref="AddTo"/> writes
    /// them; a file outside its folder is left out.</summary>
    public static string WithAdded(string text, string projitems, IEnumerable<string> files)
    {
        XmlText xml = new(text);
        string folder = Path.GetDirectoryName(projitems)!;
        AddTo(xml, projitems, [.. files.Distinct(PathNames.Comparer).Where(f => PathNames.IsUnder(f, folder)).Select(f => new AddedItem(TypeOf(f), f))]);
        return xml.Text;
    }

    /// <summary>Items written into an items file's or a project's text (<paramref name="file"/>), each of its type, named from
    /// the file's folder with the separators its items have, its Link and DependentUpon where it has them: after the last item
    /// of that type every build sees, else, in an items file, the last of any, else in a group of its own. A file the text takes
    /// is left out (<see cref="Takes"/>); one a lone Remove of its type names (<see cref="WithExcluded"/>) comes back by that
    /// Remove going, written in only where nothing takes it then (a wildcarded one's taken by the project's wildcards).</summary>
    internal static void AddTo(XmlText xml, string file, IReadOnlyList<AddedItem> items)
    {
        string folder = Path.GetDirectoryName(file)!;
        bool imported = IsItemsFile(file);
        bool forward = Forward(xml);
        foreach ((string type, string path, string? link, bool wildcarded, string? dependentUpon, bool updates) in items)
        {
            bool unremoved = false;
            while (ItemsIn(xml.Root).FirstOrDefault(e => Is(e, type) && ProjectItems.Unconditioned(e) && e.Attribute("Include") is null
                && ProjectItems.Value(e, "Remove") is { } removed && ItemPaths.Parts(removed) is [{ } one]
                && ProjectItems.PathOf(folder, one) is { Glob: false } named && PathNames.Same(named.Whole, path)) is { } removing)
            {
                RemoveItem(xml, removing);
                unremoved = true;
            }
            if (!updates && (unremoved && wildcarded || Takes(xml.Text, file, path, type)))
            {
                continue;
            }
            string linked = link is null ? string.Empty : $" {MSBuildNames.Link}=\"{XmlEntities.Encode(ItemPaths.Named(Separated(link, forward)), '"')}\"";
            string depending = dependentUpon is null ? string.Empty : $" {MSBuildNames.DependentUpon}=\"{XmlEntities.Encode(ItemPaths.Named(dependentUpon), '"')}\"";
            string element = $"<{type} {(updates ? "Update" : "Include")}=\"{XmlEntities.Encode(Written(folder, path, forward, imported), '"')}\"{linked}{depending} />";
            List<XElement> seen = [.. ItemsIn(xml.Root).Where(e => (e.Attribute("Include") ?? e.Attribute("Remove")) is not null && ProjectItems.Unconditioned(e))];
            if (EntryOf(xml, file, type, path, seen) is { } entry)
            {
                xml.Before(entry, element);
            }
            else if ((seen.LastOrDefault(e => Is(e, type)) ?? (imported ? seen.LastOrDefault() : null)) is { } after)
            {
                xml.After(after, element);
            }
            else
            {
                ProjectEdits.InGroupOfItsOwn(xml, element);
            }
        }
    }

    /// <summary>The item an F# program's new source file goes before, as F#'s own templates place one: F# compiles a project's
    /// files in the order it names them and takes its entry point only from the last, so in an .fsproj a .fs or .fsi file goes
    /// before the last Compile item where the project's text makes it a program (OutputType Exe or WinExe) or that item's
    /// file declares <c>[&lt;EntryPoint&gt;]</c>; null elsewhere, the file then going last.</summary>
    private static XElement? EntryOf(XmlText xml, string file, string type, string path, IReadOnlyList<XElement> seen)
    {
        if (!Path.GetExtension(file).Equals(".fsproj", StringComparison.OrdinalIgnoreCase) || !type.Equals(MSBuildNames.Compile, StringComparison.OrdinalIgnoreCase)
            || Path.GetExtension(path).ToLowerInvariant() is not (".fs" or ".fsi") || seen.LastOrDefault(e => Is(e, type) && e.Attribute("Include") is not null) is not { } last)
        {
            return null;
        }
        if (ProjectEdits.PropertyIn(xml.Text, MSBuildNames.OutputType) is { } output && (output.Equals("Exe", StringComparison.OrdinalIgnoreCase) || output.Equals("WinExe", StringComparison.OrdinalIgnoreCase)))
        {
            return last;
        }
        return ProjectItems.Value(last, "Include") is { } include && ItemPaths.Parts(include) is [{ } one]
            && ProjectItems.PathOf(Path.GetDirectoryName(file)!, one) is { Glob: false } named && DeclaresEntryPoint(named.Whole) ? last : null;
    }

    /// <summary>Whether an F# file's code declares an entry point, an <c>[&lt;EntryPoint&gt;]</c> attribute outside a comment's
    /// line; a file that cannot be read declares none.</summary>
    private static bool DeclaresEntryPoint(string path)
    {
        try
        {
            return File.ReadLines(path).Any(line => line.TrimStart() is { } code && !code.StartsWith("//", StringComparison.Ordinal)
                && code.Replace(" ", string.Empty, StringComparison.Ordinal).Contains("[<EntryPoint>]", StringComparison.Ordinal));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>An items file's text without the names of these files or folders, or of a file under one: an item naming
    /// nothing else goes (an item group left empty going with its last), one naming others too keeps them as written. What
    /// a wildcard takes is left: a file deleted is no longer there for it to find; <paramref name="wildcards"/> takes out those over
    /// the folders too.</summary>
    public static string WithRemoved(string text, string projitems, IReadOnlyCollection<string> paths, bool wildcards = false)
    {
        XmlText xml = new(text);
        string folder = Path.GetDirectoryName(projitems)!;
        bool Gone(string part) => ProjectItems.PathOf(folder, XmlEntities.DecodeText(part).Trim()) is { } named && (wildcards || !named.Glob) && paths.Any(p => PathNames.Within(named.Whole, p));
        while (ItemsIn(xml.Root).Select(e => (Item: e, Span: xml.ValueOf(e, "Include"))).FirstOrDefault(i => i.Span is { } span && xml.PartsOf(span).Select(xml.Written).Any(Gone)) is
            { Item: { } gone, Span: { } at })
        {
            List<string> kept = [.. xml.PartsOf(at).Select(xml.Written).Where(part => !Gone(part) && part.Trim().Length > 0)];
            if (kept.Count == 0)
            {
                RemoveItem(xml, gone);
            }
            else
            {
                xml.Apply([(at.Start, at.Length, string.Join(';', kept).Trim())]);
            }
        }
        return xml.Text;
    }

    /// <summary>An items file's text with files left on disk taken out of it, as Exclude from Project takes them: each name
    /// of them taken out (<see cref="WithRemoved"/>), then, for each type still taking one by a wildcard, a Remove naming it
    /// written after the last item of that type taking it (in a group of its own where that has a condition), as MSBuild
    /// reads one in order. One it would still take throws, saying what takes it. A project file's text takes its links out
    /// alike, a Remove naming its file from the project's folder.</summary>
    public static string WithExcluded(string text, string projitems, IReadOnlyCollection<string> files)
    {
        XmlText xml = new(WithRemoved(text, projitems, files));
        string folder = Path.GetDirectoryName(projitems)!;
        bool forward = Forward(xml);
        foreach (string file in files.Distinct(PathNames.Comparer))
        {
            foreach (string type in Taking(xml.Text, projitems, file).Select(i => i.Type).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                if (ItemsIn(xml.Root).LastOrDefault(e => Is(e, type) && Includes(folder, e, file)) is not { } last)
                {
                    continue;
                }
                string removal = $"<{last.Name.LocalName} Remove=\"{XmlEntities.Encode(Written(folder, file, forward, IsItemsFile(projitems)), '"')}\" />";
                // Beside a conditioned item it would hold only where that does: after every item, it holds in each build.
                if (ProjectItems.Unconditioned(last))
                {
                    xml.After(last, removal);
                }
                else
                {
                    ProjectEdits.InGroupOfItsOwn(xml, removal);
                }
            }
            if (Taking(xml.Text, projitems, file).FirstOrDefault() is { } still)
            {
                throw new DiskRefusedException(ProjectWords.SharedStillTakes(Words.Verbatim(System.IO.Path.GetFileName(projitems)), Words.Verbatim(System.IO.Path.GetFileName(file)), Words.Verbatim(still.Type)));
            }
        }
        return xml.Text;
    }

    /// <summary>Whether a project's text says more of a file by an Update naming it alone.</summary>
    internal static bool Updates(string text, string project, string file) => UpdatesOf(new XmlText(text), project, [file]).Any();

    /// <summary>A project's text without the Updates that name one of these files alone.</summary>
    public static string WithoutUpdates(string text, string project, IReadOnlyCollection<string> files)
    {
        XmlText xml = new(text);
        RemoveUpdates(xml, project, files);
        return xml.Text;
    }

    internal static void RemoveUpdates(XmlText xml, string project, IReadOnlyCollection<string> files)
    {
        while (UpdatesOf(xml, project, files).FirstOrDefault() is { } item)
        {
            RemoveItem(xml, item);
        }
    }

    private static IEnumerable<XElement> UpdatesOf(XmlText xml, string project, IReadOnlyCollection<string> files) => ItemsIn(xml.Root).Where(e => ProjectItems.Value(e, "Update") is { } updated
        && ItemPaths.Parts(updated) is [{ } one] && ProjectItems.PathOf(Path.GetDirectoryName(project)!, one) is { Glob: false } named && files.Any(f => PathNames.Same(f, named.Whole)));

    /// <summary>Whether an items file's text takes a file: an item of its type naming it or a wildcard of one finding it,
    /// or an item of any type naming it.</summary>
    internal static bool Takes(string text, string projitems, string file, string type) =>
        ItemsIn(text, projitems, _ => []).Any(i => PathNames.Same(i.Path, file)) || Taking(text, projitems, file).Any(i => i.Type.Equals(type, StringComparison.OrdinalIgnoreCase));

    /// <summary>The items an items file's text takes a file as, its wildcards' too.</summary>
    internal static IEnumerable<EvaluatedItem> Taking(string text, string projitems, string file) =>
        ItemsIn(text, projitems, folder => PathNames.IsUnder(file, folder) ? [file] : []).Where(i => PathNames.Same(i.Path, file));

    /// <summary>Whether an item's Include names or finds a file and its Exclude leaves it.</summary>
    internal static bool Includes(string folder, XElement item, string file) =>
        ProjectItems.Value(item, "Include") is { } include
        && ItemPaths.Parts(include).Select(p => ProjectItems.PathOf(folder, p)).OfType<ItemPath>().Any(named => named.Glob ? Matching(named)(file) : PathNames.Same(named.Whole, file))
        && !Patterns(folder, ProjectItems.Value(item, "Exclude"), exclude: true).Any(excluded => excluded(file));

    private static bool Is(XElement item, string type) => item.Name.LocalName.Equals(type, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the file's items name their paths with forward slashes: where some do and none has a backslash.</summary>
    private static bool Forward(XmlText xml)
    {
        List<string> includes = [.. ItemsIn(xml.Root).Select(e => ProjectItems.Value(e, "Include")).OfType<string>()];
        return includes.Any(v => v.Contains('/')) && !includes.Any(v => v.Contains('\\'));
    }

    /// <summary>A file named from <c>$(MSBuildThisFileDirectory)</c>, as Visual Studio writes it in an items file
    /// (<paramref name="imported"/>), else from the project's own folder.</summary>
    private static string Written(string folder, string file, bool forward, bool imported = true) =>
        (imported ? ProjectItems.ThisFolder : string.Empty) + ItemPaths.Named(Separated(System.IO.Path.GetRelativePath(folder, file), forward));

    /// <summary>A path with the separators a file's items have.</summary>
    private static string Separated(string path, bool forward) => forward ? path.Replace('\\', '/') : path.Replace('/', '\\');

    /// <summary>An item taken out, its item group with it where it was the last.</summary>
    internal static void RemoveItem(XmlText xml, XElement item)
    {
        if (item.Parent is { } group && group.Nodes().All(n => n == item || n is XText { Value: var space } && string.IsNullOrWhiteSpace(space)))
        {
            xml.Remove(group, spaced: true);
        }
        else
        {
            xml.Remove(item);
        }
    }

    /// <summary>The item type a file goes into an items file as: C# and Visual Basic code compiled, a .resx embedded, a
    /// Razor component or page as content, anything else none.</summary>
    public static string TypeOf(string file) => RazorFiles.Is(file) ? MSBuildNames.Content : System.IO.Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".cs" or ".vb" => MSBuildNames.Compile,
        ".resx" or ".licx" => MSBuildNames.EmbeddedResource,
        _ => MSBuildNames.None,
    };

    /// <summary>A shared project's or items file's text as a save reads it; null for one that is not there or is no text.</summary>
    private static string? Text(string path)
    {
        try
        {
            return NamedPaths.IsUnasked(path) ? null : FileText.Load(path)?.Text;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static XDocument? Parsed(string text)
    {
        try
        {
            return XDocument.Parse(text);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>Changes an items file's text and writes it back as a save does, unless nothing changed.</summary>
    private static bool Write(string projitems, Func<string, string> change)
    {
        ProjectEdits.ProjectText file = new(projitems);
        string changed;
        try
        {
            changed = change(file.Text);
        }
        catch (XmlException error)
        {
            throw new DiskRefusedException(ProjectWords.SharedNotXml(Words.Verbatim(System.IO.Path.GetFileName(projitems)), SystemFailures.Of(error)), error);
        }
        if (changed == file.Text)
        {
            return false;
        }
        file.Write(changed);
        return true;
    }

    /// <summary>The items of the file's own item groups, in its order: none a target makes.</summary>
    internal static IEnumerable<XElement> ItemsIn(XElement root) =>
        root.Descendants().Where(e => e.Parent is { } group && ProjectItems.IsItemGroup(group) && !group.Ancestors().Any(a => a.Name.LocalName == "Target"));

    /// <summary>What an Exclude or Remove names, each a test of a path; an <paramref name="exclude"/> read as MSBuild reads
    /// one.</summary>
    private static List<Func<string, bool>> Patterns(string folder, string? value, bool exclude = false) =>
        [.. ItemPaths.Parts(value).Select(p => ProjectItems.PathOf(folder, p, exclude: exclude)).OfType<ItemPath>().Select(Matching)];

    private static Func<string, bool> Matching(ItemPath named) => path => ItemPaths.Matches(named, path, PathNames.CaseIgnoredIn);

    /// <summary>An Import's path from a file's folder (its own folder named as such), made whole; null for one naming
    /// anything else MSBuild expands.</summary>
    private static string? Resolved(string folder, string written) =>
        ProjectItems.PathOf(folder, written) is { Glob: false } named ? named.Whole : null;
}
