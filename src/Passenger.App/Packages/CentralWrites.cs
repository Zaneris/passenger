using System.Globalization;
using Passenger.App.MSBuild;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>What a package change writes itself, as dotnet add package would but each version where the project's
/// evaluation keeps it: under central package management the PackageVersion in force, in whichever file the project
/// imports it from, else a new one in the project's Directory.Packages.props, or a VersionOverride in the project; and a
/// version written as one property alone has that property set where the evaluation last set it, so the packages sharing
/// it move together. Every other character of each file is as it was. The files' texts by path, as read and as moved, or
/// why the change cannot be written.</summary>
internal sealed record CentralWrites(IReadOnlyDictionary<string, (FileText Had, string Text)> Texts, Words? Refused)
{
    public static CentralWrites None { get; } = new(new Dictionary<string, (FileText, string)>(), null);

    /// <summary>The packages whose versions the writes move, those sharing a property set among them; null where who else
    /// shares a property set is not known (one a project's own references name, which other projects may name too).</summary>
    public IReadOnlyCollection<string>? Moved { get; init; } = [];

    /// <summary>Whether a central version written floats, so only a restore resolving it again takes a newer one.</summary>
    public bool Floats { get; init; }

    /// <summary>The packages left to dotnet add package: references whose versions are written as versions.</summary>
    public IReadOnlyList<(string Id, string Version)> Left { get; init; } = [];

    /// <summary>What becomes of the central version of a package whose last reference the change takes out; null for any other.</summary>
    public Words? Along { get; init; }

    public static CentralWrites Refusing(Words why) => None with { Refused = why };

    /// <summary>The packages moved in a project under central package management as its evaluation (<paramref name="insight"/>)
    /// has them, read off the window's thread; those <paramref name="centrally"/> by their central version alone, no reference
    /// written; <paramref name="alongside"/>, which the project need not reference, only where a central version of theirs
    /// moves the way the packages' own do (up, unless they all go down); those with versions <paramref name="ofFrameworks"/>
    /// (<see cref="FrameworkVersions"/>) keep them, the reference alone written.</summary>
    public static CentralWrites Of(MSBuildInsight insight, string project, string props, IReadOnlyList<(string Id, string Version)> packages,
        IReadOnlyList<(string Id, string Version)> centrally, IReadOnlyList<(string Id, string Version)> alongside, IReadOnlyCollection<string> ofFrameworks)
    {
        Writer writer = new(insight);
        bool floats = false;
        IReadOnlyDictionary<string, (string Version, MSBuildPlace Place)> central = insight.CentralVersions();
        PackageMove[] own = [.. packages.Concat(centrally).Select(p => central.TryGetValue(p.Id, out (string Version, MSBuildPlace) held) ? Move(p.Version, held.Version) : PackageMove.None)
            .Where(m => m != PackageMove.None)];
        PackageMove way = own.Length > 0 && own.All(m => m == PackageMove.Downgrade) ? PackageMove.Downgrade : PackageMove.Update;
        try
        {
            foreach ((string id, string version) in packages)
            {
                floats |= VersionRange.Parse(version) is { Floating: true };
                (string text, bool overridden) = ProjectEdits.WithCentralPackage(writer.Text(project), id, version);
                writer.Set(project, text);
                if (!overridden && !ofFrameworks.Contains(id) && Central(id, version) is { } why)
                {
                    return Refusing(why);
                }
            }
            foreach ((string id, string version) in centrally)
            {
                if (!central.TryGetValue(id, out (string Version, MSBuildPlace) held))
                {
                    return Refusing(PackagesWords.VersionUnread(Words.Verbatim(id), Words.Verbatim(Path.GetFileName(props))));
                }
                string written = InstalledVersion.Written(version, [new InstalledVersion(null, held.Version)]);
                floats |= VersionRange.Parse(written) is { Floating: true };
                if (Central(id, written) is { } why)
                {
                    return Refusing(why);
                }
            }
            foreach ((string id, string version) in alongside)
            {
                if (central.TryGetValue(id, out (string Version, MSBuildPlace) held) && Move(version, held.Version) == way
                    && Central(id, InstalledVersion.Written(version, [new InstalledVersion(null, held.Version)])) is { } why)
                {
                    return Refusing(why);
                }
            }
            // A property moves every package whose central version names it, whichever project references each.
            foreach ((string id, (string _, MSBuildPlace place)) in central)
            {
                if (place.Path.Length > 0 && ProjectEdits.VersionWritten(writer.Text(place.Path), MSBuildNames.PackageVersion, id, place.Line) is { } written
                    && ProjectEdits.PropertyNamed(written) is { } property && writer.Sets(property))
                {
                    writer.Moved.Add(id);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Refusing(RefusedException.Of(error));
        }
        return writer.Written() with { Moved = writer.Moved, Floats = floats };

        Words? Central(string id, string version)
        {
            writer.Moved.Add(id);
            if (!central.TryGetValue(id, out (string Version, MSBuildPlace Place) held) || held.Place.Path.Length == 0)
            {
                writer.Set(props, ProjectEdits.WithPackageVersion(writer.Text(props), id, version) ?? CentralPackages.Pinned(writer.Text(props), [(id, version)]));
                return null;
            }
            string file = held.Place.Path;
            string? written = ProjectEdits.VersionWritten(writer.Text(file), MSBuildNames.PackageVersion, id, held.Place.Line);
            if (written is null)
            {
                return PackagesWords.VersionUnread(Words.Verbatim(id), Words.Verbatim(Path.GetFileName(file)));
            }
            if (ProjectEdits.PropertyNamed(written) is { } property)
            {
                return writer.Property(id, property, version);
            }
            if (Expression(written))
            {
                return PackagesWords.VersionWrittenAs(Words.Verbatim(id), Words.Verbatim(Path.GetFileName(file)), Words.Verbatim(written));
            }
            writer.Set(file, ProjectEdits.WithPackageVersion(writer.Text(file), id, version, held.Place.Line)!);
            return null;
        }
    }

    /// <summary>The packages moved in a project without central package management, as its evaluation has them, read off
    /// the window's thread: each reference whose version is one property alone has that property set; the rest are left
    /// to dotnet add package (<see cref="Left"/>), which writes a version in place of a property.</summary>
    public static CentralWrites OfReferences(MSBuildInsight insight, IReadOnlyList<(string Id, string Version)> packages)
    {
        Writer writer = new(insight);
        List<(string Id, string Version)> left = [];
        try
        {
            foreach ((string id, string version) in packages)
            {
                InsightItem? reference = insight.Raw.Items.LastOrDefault(i => i.Type.Equals(MSBuildNames.PackageReference, StringComparison.OrdinalIgnoreCase)
                    && i.Includes.Contains(id, StringComparer.OrdinalIgnoreCase));
                MSBuildPlace place = reference is null ? default : insight.Place(reference.Element);
                if (place.Path is not { Length: > 0 } || ProjectEdits.VersionWritten(writer.Text(place.Path), MSBuildNames.PackageReference, id, place.Line) is not { } written
                    || ProjectEdits.PropertyNamed(written) is not { } property)
                {
                    left.Add((id, version));
                    continue;
                }
                if (writer.Property(id, property, version) is { } why)
                {
                    return Refusing(why);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Refusing(RefusedException.Of(error));
        }
        return writer.Written() with { Moved = left.Count == packages.Count ? None.Moved : null, Left = left };
    }

    /// <summary>A package referenced in some of a project's frameworks alone at a version, as a vulnerable version they get
    /// through others is fixed (<see cref="ProjectEdits.WithFrameworkPackage"/>), read off the window's thread: without central
    /// package management (no <paramref name="props"/>) each reference carries the version; under it, none where the central
    /// version (the frameworks' <paramref name="own"/>, else <paramref name="insight"/>'s) is at or above it, a VersionOverride
    /// where below, so frameworks referencing the package keep theirs, and a PackageVersion added where there is none.</summary>
    public static CentralWrites InFrameworks(MSBuildInsight? insight, string project, string? props, string id, string version, IReadOnlyList<string> frameworks, string? own)
    {
        try
        {
            if (props is null)
            {
                FileText had = FileText.Load(project) ?? throw new NotTextFileException(project);
                (string? text, Words? why) = ProjectEdits.WithFrameworkPackage(had.Text, id, version, overriding: false, frameworks);
                return text is null ? Refusing(PackagesWords.CannotTake(Words.Verbatim(Path.GetFileName(project)), Words.Verbatim(id), why ?? Words.Verbatim(string.Empty)))
                    : new CentralWrites(new Dictionary<string, (FileText, string)>(PathNames.Comparer) { [project] = (had, text) }, null);
            }
            if (insight is null)
            {
                return Refusing(PackagesWords.VersionsPlaceUnknown(Words.Verbatim(Path.GetFileName(project))));
            }
            Writer writer = new(insight);
            string? central = own ?? insight.CentralVersions().GetValueOrDefault(id).Version;
            bool held = central is { Length: > 0 };
            bool overriding = held && Move(version, central!) == PackageMove.Update;
            if (overriding && insight.Value("CentralPackageVersionOverrideEnabled").Equals("false", StringComparison.OrdinalIgnoreCase))
            {
                return Refusing(PackagesWords.CentralBelow(Words.Verbatim(id), Words.Verbatim(central!), Words.Verbatim(version)));
            }
            (string? moved, Words? refused) = ProjectEdits.WithFrameworkPackage(writer.Text(project), id, overriding ? version : null, overriding, frameworks);
            if (moved is null)
            {
                return Refusing(PackagesWords.CannotTake(Words.Verbatim(Path.GetFileName(project)), Words.Verbatim(id), refused ?? Words.Verbatim(string.Empty)));
            }
            writer.Set(project, moved);
            if (!held)
            {
                writer.Set(props, ProjectEdits.WithPackageVersion(writer.Text(props), id, version) ?? CentralPackages.Pinned(writer.Text(props), [(id, version)]));
                writer.Moved.Add(id);
            }
            return writer.Written() with { Moved = writer.Moved };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Refusing(RefusedException.Of(error));
        }
    }

    /// <summary>Packages' central versions taken out of the files that give them, every element of each or none
    /// (<see cref="ProjectEdits.WithoutPackageVersions"/>), read off the window's thread.</summary>
    public static CentralWrites Without(IEnumerable<(string Id, IReadOnlyList<string> Files)> versions)
    {
        Writer writer = new(null);
        try
        {
            foreach ((string id, IReadOnlyList<string> files) in versions)
            {
                foreach (string file in files)
                {
                    if (Refusals.ReadOnlyProject(file) is { } readOnly)
                    {
                        return Refusing(readOnly);
                    }
                    if (ProjectEdits.WithoutPackageVersions(writer.Text(file), id) is not { } text)
                    {
                        return Refusing(PackagesWords.VersionUnread(Words.Verbatim(id), Words.Verbatim(Path.GetFileName(file))));
                    }
                    writer.Set(file, text);
                }
                writer.Moved.Add(id);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Refusing(RefusedException.Of(error));
        }
        return writer.Written() with { Moved = writer.Moved };
    }

    /// <summary>Whether a framework's version among these is written as a property, so where that is set matters.</summary>
    public static bool NamesProperty(IReadOnlyList<(string Id, string Version, FrameworkVersion At)> moves) =>
        moves.Any(m => FileText.Load(m.At.File) is { } had && ProjectEdits.CentralVersionAt(had.Text, m.Id, m.At.Line) is { } written && ProjectEdits.PropertyNamed(written) is not null);

    /// <summary>Frameworks' own central versions moved, read off the window's thread, each in the one element its evaluation
    /// takes it from, no other element of the package touched; one written as a property has that set where the framework's
    /// evaluation (<paramref name="each"/>) last sets it, unless another framework takes the same.</summary>
    public static CentralWrites OfFrameworks(IReadOnlyList<(string Id, string Version, FrameworkVersion At)> moves, IReadOnlyDictionary<string, MSBuildInsight> each)
    {
        Writer writer = new(null);
        bool floats = false;
        try
        {
            foreach ((string id, string asked, FrameworkVersion at) in moves)
            {
                Words package = Words.Verbatim(id);
                Words file = Words.Verbatim(Path.GetFileName(at.File));
                string version = InstalledVersion.Written(asked, [at.At]);
                floats |= VersionRange.Parse(version) is { Floating: true };
                string? written = ProjectEdits.CentralVersionAt(writer.Text(at.File), id, at.Line);
                if (written is not null && ProjectEdits.PropertyNamed(written) is { } property)
                {
                    MSBuildInsight[] own = [.. at.Frameworks.Select(f => each.GetValueOrDefault(f)).OfType<MSBuildInsight>()];
                    MSBuildPlace? set = own.Length == 0 ? null : SetAt(own[0], property);
                    if (own.Skip(1).Any(insight => SetAt(insight, property) != set)
                        || each.Any(other => !at.Frameworks.Contains(other.Key, StringComparer.OrdinalIgnoreCase) && SetAt(other.Value, property) == set))
                    {
                        return Refusing(PackagesWords.PropertyOfOthers(package, Words.Verbatim(property)));
                    }
                    if (own.Length == 0)
                    {
                        return Refusing(PackagesWords.VersionUnread(package, file));
                    }
                    if (writer.Property(id, property, version, own[0], conditioned: true) is { } why)
                    {
                        return Refusing(why);
                    }
                    writer.Moved.UnionWith(own[0].CentralVersions().Where(v => v.Value.Place.Path.Length > 0
                        && ProjectEdits.CentralVersionAt(writer.Text(v.Value.Place.Path), v.Key, v.Value.Place.Line) is { } its && ProjectEdits.PropertyNamed(its) == property).Select(v => v.Key));
                }
                else if (written is not null && Expression(written))
                {
                    return Refusing(PackagesWords.VersionWrittenAs(package, file, Words.Verbatim(written)));
                }
                else if (written?.Trim() != at.At.Given || ProjectEdits.WithCentralVersionAt(writer.Text(at.File), id, at.Line, version) is not { } text)
                {
                    return Refusing(PackagesWords.VersionUnread(package, file));
                }
                else
                {
                    writer.Set(at.File, text);
                }
                writer.Moved.Add(id);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Refusing(RefusedException.Of(error));
        }
        return writer.Written() with { Moved = writer.Moved, Floats = floats };

        static MSBuildPlace? SetAt(MSBuildInsight insight, string property) => insight.Property(property) is { Set: [InsightPlace at, ..] } ? insight.Place(at) : null;
    }

    /// <summary>What moving a central version held to <paramref name="version"/> is.</summary>
    private static PackageMove Move(string version, string held) => InstalledVersion.Move(version, [new InstalledVersion(null, held)]);

    private static bool Expression(string written) =>
        written.Contains("$(", StringComparison.Ordinal) || written.Contains("@(", StringComparison.Ordinal) || written.Contains("%(", StringComparison.Ordinal);

    /// <summary>The files a change reads and writes, each read once, and the properties it sets.</summary>
    private sealed class Writer(MSBuildInsight? insight)
    {
        private readonly Dictionary<string, (FileText Had, string Text)> texts = new(PathNames.Comparer);
        private readonly Dictionary<(string Name, MSBuildPlace At), (string Id, string Version)> properties = [];

        public HashSet<string> Moved { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string Text(string path)
        {
            if (!texts.TryGetValue(path, out (FileText Had, string Text) held))
            {
                FileText had = FileText.Load(path) ?? throw new NotTextFileException(path);
                texts[path] = held = (had, had.Text);
            }
            return held.Text;
        }

        public void Set(string path, string text) => texts[path] = (texts[path].Had, text);

        public bool Sets(string property) => properties.Keys.Any(k => k.Name.Equals(property, StringComparison.OrdinalIgnoreCase));

        /// <summary>A property set to a version where the evaluation last set it, once for all the packages sharing it,
        /// which a second asking another version would split: null once set, else why not. As a framework's evaluation
        /// (<paramref name="framework"/>) has it where given, one set under a condition (<paramref name="conditioned"/>) too.</summary>
        public Words? Property(string id, string name, string version, MSBuildInsight? framework = null, bool conditioned = false)
        {
            if ((framework ?? insight) is not { } evaluated || evaluated.Property(name) is not { Origin: PropertyOrigin.Set, Set: [InsightPlace at, ..] }
                || evaluated.Place(at) is not { Path.Length: > 0 } place)
            {
                return PackagesWords.PropertyUnset(Words.Verbatim(id), Words.Verbatim(name));
            }
            if (properties.TryGetValue((name, place), out (string Id, string Version) moved))
            {
                return moved.Version == version ? null
                    : PackagesWords.SharedProperty(Words.Verbatim(moved.Id), Words.Verbatim(id), Words.Verbatim(name), Words.Verbatim(moved.Version), Words.Verbatim(version));
            }
            (string? text, Words? why) = ProjectEdits.WithPropertyAt(Text(place.Path), name, place.Line, version, conditioned);
            if (text is null)
            {
                return PackagesWords.PropertyElsewhere(Words.Verbatim(id), Words.Verbatim(name), Words.Verbatim(Path.GetFileName(place.Path)),
                    Words.Verbatim(place.Line.ToString(CultureInfo.InvariantCulture)), why ?? Words.Verbatim(string.Empty));
            }
            Set(place.Path, text);
            properties[(name, place)] = (id, version);
            return null;
        }

        public CentralWrites Written() => new(texts.Where(t => t.Value.Text != t.Value.Had.Text).ToDictionary(t => t.Key, t => t.Value, PathNames.Comparer), null);
    }
}
