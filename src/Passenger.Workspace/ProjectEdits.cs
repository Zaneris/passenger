using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>A property to set in a project file, or to take out of it with no value.</summary>
public sealed record PropertyChange(string Name, string? Value);

/// <summary>A line of a project file that sets a property: its name as asked for, its line (from 1), its value as written with
/// XML's entities read, the conditions it stands under joined by MSBuild's And (null for none), and whether it is a plain
/// value, naming no other property or item, on one line with no comment inside.</summary>
public sealed record PropertyLine(string Name, int Line, string Value, string? Condition, bool Plain);

/// <summary>Add Reference and Remove on a project or assembly reference, a package reference added (or its central version set), its
/// paths following a file moved, an existing file added or linked, an empty folder kept by a Folder item, and a property set (Add &gt; Docker Support's container properties), made to the project file's text through
/// <see cref="XmlText"/>: a reference goes beside the project's others, or in an item group of its own before
/// &lt;/Project&gt;, written relative with backslashes; taking it out takes the group it leaves empty, so the file is as
/// it was. What a comment holds is never read or changed, and the rest of the file keeps its bytes, its byte order mark,
/// line endings and indentation. Paths are canonical. An edit returns null when it was done, else why not; a file that
/// cannot be read or written throws.</summary>
public static class ProjectEdits
{
    /// <summary>A condition's Exists('path'), which an Import's condition checks its own path with.</summary>
    private static readonly Regex ExistsIn = new(@"Exists\(\s*'(?<path>[^']*)'\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static Words? AddReference(string project, string referenced) => Change(project, xml =>
    {
        if (References(xml, project).Any(r => r.Path is { } path && PathNames.Same(path, referenced)))
        {
            return ProjectWords.AlreadyReferences(Path.GetFileNameWithoutExtension(project), Path.GetFileNameWithoutExtension(referenced));
        }
        string include = ItemPaths.Named(Path.GetRelativePath(Path.GetDirectoryName(project)!, referenced).Replace('/', '\\'));
        string element = $"<ProjectReference Include=\"{XmlEntities.Encode(include, '"')}\" />";
        if (References(xml, project).LastOrDefault(r => r.Element.Parent is { } group && ProjectItems.IsItemGroup(group) && !ProjectItems.Conditioned(group)).Element is { } last)
        {
            xml.After(last, element);
            return null;
        }
        InGroupOfItsOwn(xml, element);
        return null;
    });

    /// <summary>What lies under a folder (from the project's own, with forward slashes) left out of the project's C#
    /// (<c>&lt;Compile Remove="…/**" /&gt;</c>), in an item group of its own before &lt;/Project&gt;, where nothing every
    /// build sees removes it already. Null once done, else why not.</summary>
    public static Words? RemoveCompiled(string project, string folder) => Change(project, xml =>
    {
        if (!Removes(xml, folder))
        {
            InGroupOfItsOwn(xml, $"<Compile Remove=\"{XmlEntities.Encode(ItemPaths.Under(folder), '"')}\" />");
        }
        return null;
    });

    /// <summary>Whether the project leaves what lies under a folder out of its C# in every build, no condition on the removal
    /// or its item group (<see cref="RemoveCompiled"/>); true for a file that reads as no project, which nothing is to be added to.</summary>
    public static bool RemovesCompiled(string project, string folder) => Read(new ProjectText(project).Text) is not { Root.Name.LocalName: "Project" } xml || Removes(xml, folder);

    private static bool Removes(XmlText xml, string folder) => xml.Root.Elements().Where(g => ProjectItems.IsItemGroup(g) && !ProjectItems.Conditioned(g)).SelectMany(g => g.Elements())
        .Any(e => e.Name.LocalName == MSBuildNames.Compile && !ProjectItems.Conditioned(e) && e.Attribute("Remove")?.Value == ItemPaths.Under(folder));

    /// <summary>A package reference added as dotnet add package writes one, its version given (none under central package
    /// management, whose Directory.Packages.props holds it): after the project's last package reference that every build
    /// sees (no condition on it or its item group), else in an item group of its own before &lt;/Project&gt;. Null once
    /// done, else why not.</summary>
    public static Words? AddPackage(string project, string id, string? version) => Change(project, xml =>
    {
        List<XElement> references = PackageReferences(xml);
        if (references.Any(r => string.Equals((string?)r.Attribute("Include"), id, StringComparison.OrdinalIgnoreCase)))
        {
            return ProjectWords.AlreadyReferences(Path.GetFileNameWithoutExtension(project), id);
        }
        Referenced(xml, references, Reference(id, version));
        return null;
    });

    /// <summary>A project file's text with a package referenced as <see cref="AddPackage"/> references it, where it isn't yet; null for text that does not read as XML.</summary>
    public static string? WithPackage(string text, string id, string? version)
    {
        if (Read(text) is not { } xml)
        {
            return null;
        }
        List<XElement> references = PackageReferences(xml);
        if (!references.Any(r => Names(r, id)))
        {
            Referenced(xml, references, Reference(id, version));
        }
        return xml.Text;
    }

    private static string Reference(string id, string? version) => version is null ? $"<PackageReference Include=\"{XmlEntities.Encode(id, '"')}\" />"
        : $"<PackageReference Include=\"{XmlEntities.Encode(id, '"')}\" Version=\"{XmlEntities.Encode(version, '"')}\" />";

    /// <summary>A project file's text with a package at a version under central package management, as dotnet add package
    /// leaves it: a reference with no version added where it has none (<see cref="AddPackage"/>'s place), the version left
    /// to Directory.Packages.props (<see cref="WithPackageVersion"/>); or the VersionOverride of a reference that has one
    /// set, the version its own (true). The text unchanged where it does not read as XML.</summary>
    public static (string Text, bool Overridden) WithCentralPackage(string text, string id, string version)
    {
        if (Read(text) is not { } xml)
        {
            return (text, false);
        }
        List<XElement> references = PackageReferences(xml);
        if (references.FirstOrDefault(r => Names(r, id)) is not { } reference)
        {
            Referenced(xml, references, $"<PackageReference Include=\"{XmlEntities.Encode(id, '"')}\" />");
            return (xml.Text, false);
        }
        if (reference.Attribute(MSBuildNames.VersionOverride) is not null)
        {
            xml.SetAttribute(reference, MSBuildNames.VersionOverride, version);
            return (xml.Text, true);
        }
        if (reference.Elements().FirstOrDefault(e => e.Name.LocalName == MSBuildNames.VersionOverride && !e.HasElements) is { } element)
        {
            xml.Replace(element, $"<VersionOverride>{XmlEntities.Encode(version)}</VersionOverride>");
            return (xml.Text, true);
        }
        return (text, false);
    }

    /// <summary>A project file's text with a package referenced in some of its frameworks alone, as dotnet add package
    /// --framework writes it: for each a reference in the item group of its condition, the project's own, else a new one after
    /// its last group of package references (else before &lt;/Project&gt;), with <paramref name="version"/> (none under central
    /// package management), a VersionOverride where <paramref name="overriding"/>. Else why not: the text does not read as
    /// XML, or a framework's group references the package already.</summary>
    public static (string? Text, Words? Why) WithFrameworkPackage(string text, string id, string? version, bool overriding, IReadOnlyList<string> frameworks)
    {
        if (Read(text) is not { } xml)
        {
            return (null, ProjectWords.ProjectNotXml);
        }
        string versioned = version is null ? string.Empty : $" {(overriding ? MSBuildNames.VersionOverride : MSBuildNames.Version)}=\"{XmlEntities.Encode(version, '"')}\"";
        string element = $"<PackageReference Include=\"{XmlEntities.Encode(id, '"')}\"{versioned} />";
        foreach (string framework in frameworks)
        {
            XElement? group = xml.Root.Elements().FirstOrDefault(g => ProjectItems.IsItemGroup(g) && ForFramework(g, framework));
            if (group?.Elements().Any(e => e.Name.LocalName == MSBuildNames.PackageReference && Names(e, id)) == true)
            {
                return (null, ProjectWords.ReferencesForAlready(id, framework));
            }
            if (group?.Elements().LastOrDefault(e => e.Name.LocalName == MSBuildNames.PackageReference) is { } last)
            {
                xml.After(last, element);
            }
            else if (group is not null)
            {
                xml.Append(group, element, ownLine: true);
            }
            else
            {
                string condition = XmlEntities.Encode(FrameworkCondition(framework, " == "), '"');
                string outer = xml.IndentIn(xml.Root);
                string written = $"<ItemGroup Condition=\"{condition}\">{xml.NewLine}{outer}{xml.Unit}{element}{xml.NewLine}{outer}</ItemGroup>";
                if (xml.Root.Elements().LastOrDefault(g => ProjectItems.IsItemGroup(g) && g.Elements().Any(e => e.Name.LocalName == MSBuildNames.PackageReference)) is { } referencing)
                {
                    xml.After(referencing, written);
                }
                else
                {
                    xml.Append(xml.Root, written, ownLine: true);
                }
            }
        }
        return (xml.Text, null);
    }

    /// <summary>Whether an item group's condition holds for one framework alone, as dotnet add package --framework writes
    /// it ('$(TargetFramework)' == 'net10.0', spaces and letter case aside).</summary>
    private static bool ForFramework(XElement group, string framework) =>
        group.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("Condition", StringComparison.OrdinalIgnoreCase)) is { } condition
        && string.Concat(condition.Value.Where(c => !char.IsWhiteSpace(c))).Equals(FrameworkCondition(framework, "=="), StringComparison.OrdinalIgnoreCase);

    /// <summary>The condition an item group takes for one framework, as dotnet add package --framework writes it, its
    /// operator spaced as <paramref name="equals"/> says.</summary>
    private static string FrameworkCondition(string framework, string equals) => $"'$({MSBuildNames.TargetFramework})'{equals}'{framework}'";

    /// <summary>A Directory.Packages.props' text with its PackageVersion of a package set to a version, as dotnet add
    /// package sets it (its Version attribute, else element); null where it has none for the package or does not read as
    /// XML. The PackageVersion at <paramref name="line"/> (MSBuild's, from 1) where one is, else its first.</summary>
    public static string? WithPackageVersion(string text, string id, string version, int line = 0)
    {
        if (Read(text) is not { } xml || Item(xml, MSBuildNames.PackageVersion, id, line) is not { } held)
        {
            return null;
        }
        SetVersion(xml, held, version);
        return xml.Text;
    }

    /// <summary>A central version as the one element at a line writes it (MSBuild's line, from 1), that names the package alone,
    /// by Include or by Update; null where none is there.</summary>
    public static string? CentralVersionAt(string text, string id, int line) => Read(text) is { } xml && CentralAt(xml, id, line) is { } held ? VersionOf(held) : null;

    /// <summary>A file's text with the central version of the element <see cref="CentralVersionAt"/> reads set to another, no
    /// other element of the package touched; null where none is there.</summary>
    public static string? WithCentralVersionAt(string text, string id, int line, string version)
    {
        if (Read(text) is not { } xml || CentralAt(xml, id, line) is not { } held)
        {
            return null;
        }
        SetVersion(xml, held, version);
        return xml.Text;
    }

    /// <summary>A file's text without a package's central versions: every PackageVersion that names it, by Include or by Update
    /// and under any condition, taken out with its line, one that names several packages losing that name alone, every other
    /// character as it was; null where the file names it in none, or does not read as XML.</summary>
    public static string? WithoutPackageVersions(string text, string id)
    {
        string left = text;
        while (Read(left) is { } xml)
        {
            if (xml.Root.Descendants().Where(e => e.Name.LocalName == MSBuildNames.PackageVersion)
                .SelectMany(e => ((string[])["Include", "Update"]).Select(name => (Element: e, Name: name, Ids: ((string?)e.Attribute(name))?.Split(';') ?? [])))
                .FirstOrDefault(e => e.Ids.Any(Is)) is not { Element: { } element } held)
            {
                return left == text ? null : left;
            }
            string[] others = [.. held.Ids.Where(other => !Is(other))];
            if (others.All(string.IsNullOrWhiteSpace))
            {
                xml.Remove(element);
            }
            else
            {
                xml.SetAttribute(element, held.Name, string.Join(';', others));
            }
            left = xml.Text;
        }
        return null;

        bool Is(string name) => name.Trim().Equals(id, StringComparison.OrdinalIgnoreCase);
    }

    private static XElement? CentralAt(XmlText xml, string id, int line) => xml.Root.Descendants().FirstOrDefault(e => e.Name.LocalName == MSBuildNames.PackageVersion
        && ((IXmlLineInfo)e).LineNumber == line && (Names(e, id) || string.Equals(((string?)e.Attribute("Update"))?.Trim(), id, StringComparison.OrdinalIgnoreCase)));

    /// <summary>An item's version, its Version attribute, else element.</summary>
    private static string? VersionOf(XElement item) =>
        (string?)item.Attribute("Version") ?? item.Elements().FirstOrDefault(e => e.Name.LocalName == "Version" && !e.HasElements)?.Value;

    private static void SetVersion(XmlText xml, XElement item, string version)
    {
        if (item.Attribute("Version") is null && item.Elements().FirstOrDefault(e => e.Name.LocalName == "Version" && !e.HasElements) is { } element)
        {
            xml.Replace(element, $"<Version>{XmlEntities.Encode(version)}</Version>");
        }
        else
        {
            xml.SetAttribute(item, "Version", version);
        }
    }

    /// <summary>A package's version as a file's item of it writes it, XML's entities read: a PackageVersion's in a
    /// Directory.Packages.props, a PackageReference's in a project or what it imports (<paramref name="item"/>), its Version
    /// attribute, else element; null where the text has no such item with a version or does not read as XML. The item at
    /// <paramref name="line"/> (MSBuild's, from 1) where one is, else its first.</summary>
    public static string? VersionWritten(string text, [IdentifierOf(typeof(MSBuildNames))] string item, string id, int line = 0)
    {
        if (Read(text) is not { } xml || Item(xml, item, id, line) is not { } held)
        {
            return null;
        }
        return VersionOf(held);
    }

    /// <summary>The property a version written as one names alone ("$(Linq2DbVersion)", spaces aside); else null.</summary>
    public static string? PropertyNamed(string written) =>
        written.Trim() is ['$', '(', .. string inside, ')'] && inside.Trim() is { Length: > 0 } name && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
            ? name : null;

    /// <summary>A file's text with a property's value set where its element at <paramref name="line"/> (MSBuild's, from 1)
    /// sets it, every other character as it was; else why not: no element there sets it, it is set under a condition, or
    /// its value is written as more than a value (another property, an item, a function). A condition is no reason where the
    /// caller knows what decides it (<paramref name="conditioned"/>).</summary>
    public static (string? Text, Words? Why) WithPropertyAt(string text, string name, int line, string value, bool conditioned = false)
    {
        if (Read(text) is not { } xml)
        {
            return (null, ProjectWords.FileNotXml);
        }
        if (xml.Root.Descendants().FirstOrDefault(e => e.Name.LocalName == name && ((IXmlLineInfo)e).LineNumber == line && e.Parent?.Name.LocalName == "PropertyGroup")
            is not { HasElements: false, Parent: { } group } set || xml.InnerOf(set) is not { } inner)
        {
            return (null, ProjectWords.NoGroupSetsAt(line.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        if (!conditioned && (ProjectItems.Conditioned(set) || ProjectItems.Conditioned(group)) || group.Parent != xml.Root)
        {
            return (null, ProjectWords.SetUnderCondition);
        }
        string written = xml.Written(inner);
        string held = XmlEntities.DecodeText(written).Trim();
        if (held.Length == 0 || held.Contains("$(", StringComparison.Ordinal) || held.Contains("@(", StringComparison.Ordinal) || held.Contains("%(", StringComparison.Ordinal))
        {
            return (null, held.Length == 0 ? ProjectWords.SetAsNothing : ProjectWords.SetAsNotVersion(held));
        }
        int start = inner.Start + (written.Length - written.TrimStart().Length);
        xml.Apply([(start, written.Trim().Length, XmlEntities.Encode(value))]);
        return (xml.Text, null);
    }

    /// <summary>The item of a type naming a package at a line where one is, else its first.</summary>
    private static XElement? Item(XmlText xml, [IdentifierOf(typeof(MSBuildNames))] string item, string id, int line)
    {
        XElement[] held = [.. xml.Root.Descendants().Where(e => e.Name.LocalName == item && Names(e, id))];
        return held.FirstOrDefault(e => ((IXmlLineInfo)e).LineNumber == line) ?? held.FirstOrDefault();
    }

    /// <summary>Whether a project file's text references a package; false for text that does not read as XML.</summary>
    public static bool HasPackage(string text, string id) =>
        Read(text) is { } xml && PackageReferences(xml).Any(r => string.Equals((string?)r.Attribute("Include"), id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The package references a project file's text gives a version, each by its package and that version, in the
    /// file's order; none for text that does not read as XML.</summary>
    public static IReadOnlyList<(string Id, string Version)> VersionedPackages(string text) =>
        Read(text) is { } xml ? [.. PackageReferences(xml).Select(Versioned).OfType<(string, string)>()] : [];

    /// <summary>A project file's text in central package management's form, its versions held by Directory.Packages.props
    /// (<paramref name="central"/>, by package): each package reference of those given (all, with none given) has its
    /// version taken out, kept as a VersionOverride where it differs from the central one and the folder allows one
    /// (<paramref name="overrides"/>); a package with no central version is named, with its version, among those to pin
    /// there. The text unchanged and nothing to pin where it does not read as XML.</summary>
    public static (string Text, IReadOnlyList<(string Id, string Version)> Pinned) Centralized(string text, IReadOnlyDictionary<string, string> central,
        bool overrides, IReadOnlyCollection<string>? only = null)
    {
        if (Read(text) is not { } xml)
        {
            return (text, []);
        }
        List<(string Id, string Version)> pinned = [];
        // Each change reads the text again, so the next reference to change is looked up afresh.
        while (PackageReferences(xml).FirstOrDefault(r => Versioned(r) is { } named && (only is null || only.Contains(named.Id, StringComparer.OrdinalIgnoreCase)))
            is { } reference)
        {
            (string id, string version) = Versioned(reference)!.Value;
            string? held = central.GetValueOrDefault(id) ?? pinned.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)).Version;
            if (held is null)
            {
                pinned.Add((id, version));
            }
            bool overriding = overrides && held is not null && !string.Equals(held, version, StringComparison.OrdinalIgnoreCase);
            if (reference.Attribute("Version") is not null)
            {
                if (overriding)
                {
                    xml.RenameAttribute(reference, MSBuildNames.Version, MSBuildNames.VersionOverride);
                }
                else
                {
                    xml.RemoveAttribute(reference, "Version");
                }
            }
            else if (reference.Elements().FirstOrDefault(e => e.Name.LocalName == "Version" && !e.HasElements) is { } element)
            {
                if (overriding)
                {
                    xml.Replace(element, $"<VersionOverride>{XmlEntities.Encode(version)}</VersionOverride>");
                }
                else
                {
                    xml.Remove(element);
                }
            }
        }
        return (xml.Text, pinned);
    }

    public static Words? RemoveReference(string project, string referenced) => Change(project, xml =>
    {
        if (References(xml, project).FirstOrDefault(r => r.Path is { } path && PathNames.Same(path, referenced)).Element is not { } reference)
        {
            return ProjectWords.DoesNotReference(Path.GetFileNameWithoutExtension(project), Path.GetFileNameWithoutExtension(referenced));
        }
        RemoveItem(xml, reference);
        return null;
    });

    /// <summary>An assembly referenced by its file as Visual Studio writes one, <c>&lt;Reference Include="Name"&gt;</c> with
    /// a HintPath from the project's folder, separated as its other HintPaths are, else with backslashes as its project
    /// references are, which MSBuild reads on every system: after its last such reference that every build sees, else in
    /// an item group of its own before &lt;/Project&gt;. Null once done, else why not: it references an assembly of
    /// <paramref name="name"/>, or the file, already.</summary>
    public static Words? AddAssemblyReference(string project, string assembly, string name) => Change(project, xml =>
    {
        List<(XElement Element, string Name, string? Path)> references = AssemblyReferences(xml, project);
        if (references.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || r.Path is { } path && PathNames.Same(path, assembly)))
        {
            return ProjectWords.AlreadyReferences(Path.GetFileNameWithoutExtension(project), name);
        }
        string written = references.Select(r => ProjectItems.Value(r.Element, MSBuildNames.HintPath)).FirstOrDefault(h => h is not null && h.IndexOfAny(['/', '\\']) >= 0) ?? "\\";
        string hint = XmlEntities.Encode(ItemPaths.Named(Written(Path.GetRelativePath(Path.GetDirectoryName(project)!, assembly), written)));
        string include = XmlEntities.Encode(ItemPaths.Named(name), '"');
        string Element(string? indent) => indent is null
            ? $"<Reference Include=\"{include}\"><HintPath>{hint}</HintPath></Reference>"
            : $"<Reference Include=\"{include}\">{xml.NewLine}{indent}{xml.Unit}<HintPath>{hint}</HintPath>{xml.NewLine}{indent}</Reference>";
        if (references.LastOrDefault(r => r.Element.Parent is { } group && ProjectItems.IsItemGroup(group) && !ProjectItems.Conditioned(group) && !ProjectItems.Conditioned(r.Element)).Element is { } last)
        {
            xml.After(last, Element(xml.IndentAfter(last)));
            return null;
        }
        InGroupOfItsOwn(xml, Element(xml.IndentIn(xml.Root) + xml.Unit));
        return null;
    });

    /// <summary>A project's reference to an assembly taken out, by the assembly's name (<see cref="AddAssemblyReference"/>'s,
    /// or its file's where the Reference names a file), its item group with it where that is left empty. Null once done, else
    /// why not.</summary>
    public static Words? RemoveAssemblyReference(string project, string name) => Change(project, xml =>
    {
        if (AssemblyReferences(xml, project).FirstOrDefault(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Element is not { } reference)
        {
            return ProjectWords.DoesNotReference(Path.GetFileNameWithoutExtension(project), name);
        }
        RemoveItem(xml, reference);
        return null;
    });

    /// <summary>An item taken out, with the item group it leaves empty and the blank line that set that apart from the next.</summary>
    internal static void RemoveItem(XmlText xml, XElement item)
    {
        if (item.Parent is { } group && ProjectItems.IsItemGroup(group) && group.Nodes().All(n => n == item || n is XText { Value: var space } && string.IsNullOrWhiteSpace(space)))
        {
            xml.Remove(group, spaced: true);
        }
        else
        {
            xml.Remove(item);
        }
    }

    /// <summary>A shared project's items imported into a project as Visual Studio imports them (<c>&lt;Import Project="…"
    /// Label="Shared" /&gt;</c>, relative with backslashes): after its last import of shared items, else on a line of its own
    /// before &lt;/Project&gt;. Null once done, else why not.</summary>
    public static Words? AddSharedImport(string project, string items) => Change(project, xml =>
    {
        List<(XElement Element, string Path)> imported = SharedImports(xml, project);
        if (imported.Any(i => PathNames.Same(i.Path, items)))
        {
            return ProjectWords.ImportsAlready(Path.GetFileNameWithoutExtension(project), Path.GetFileName(items));
        }
        string written = ItemPaths.Named(Path.GetRelativePath(Path.GetDirectoryName(project)!, items).Replace('/', '\\'));
        string element = $"<Import Project=\"{XmlEntities.Encode(written, '"')}\" Label=\"Shared\" />";
        if (imported.LastOrDefault().Element is { } last)
        {
            xml.After(last, element);
        }
        else
        {
            xml.Append(xml.Root, element, ownLine: true);
        }
        return null;
    });

    /// <summary>A shared project's items no longer imported into a project: its Import taken out, an ImportGroup it leaves
    /// empty with it. Null once done, else why not.</summary>
    public static Words? RemoveSharedImport(string project, string items) => Change(project, xml =>
    {
        if (SharedImports(xml, project).FirstOrDefault(i => PathNames.Same(i.Path, items)).Element is not { } import)
        {
            return ProjectWords.DoesNotImport(Path.GetFileNameWithoutExtension(project), Path.GetFileName(items));
        }
        if (import.Parent is { Name.LocalName: "ImportGroup" } group && group.Elements().All(e => e == import))
        {
            xml.Remove(group, spaced: true);
        }
        else
        {
            xml.Remove(import);
        }
        return null;
    });

    /// <summary>Files written into a project as Add Existing Item adds them (<see cref="SharedProjects.AddTo"/>): one in its
    /// folder named from there, one from elsewhere with its Link, where it shows in the project. Null once done, else why
    /// not.</summary>
    public static Words? AddItems(string project, IReadOnlyList<AddedItem> items) => Change(project, xml =>
    {
        SharedProjects.AddTo(xml, project, items);
        return null;
    });

    /// <summary>The Updates that name one of these files alone taken out of a project (<see cref="SharedProjects.WithoutUpdates"/>), once
    /// the files are to go. Null once done, else why not.</summary>
    public static Words? RemoveUpdates(string project, IReadOnlyCollection<string> files) => Change(project, xml =>
    {
        SharedProjects.RemoveUpdates(xml, project, files);
        return null;
    });

    /// <summary>Files a project links from outside its folder taken out of it and left on disk, as Exclude from Project takes
    /// a shared project's (<see cref="SharedProjects.WithExcluded"/>): each name of one in its items taken out, one its own
    /// wildcard still takes left out by a Remove. Null once done, else why not: a file the project's own text takes nowhere
    /// (a file it imports links it); one it would still take throws, saying so.</summary>
    public static Words? RemoveLinks(string project, IReadOnlyCollection<string> files)
    {
        ProjectText file = new(project);
        if (Read(file.Text) is not { } xml)
        {
            return ProjectWords.NotXml(Path.GetFileName(project));
        }
        if (xml.Root.Name.LocalName != "Project")
        {
            return ProjectWords.NotProjectFile(Path.GetFileName(project));
        }
        if (files.FirstOrDefault(f => !SharedProjects.Taking(file.Text, project, f).Any()) is { } imported)
        {
            return ProjectWords.LinkedByImport(file: Path.GetFileName(imported), project: Path.GetFileName(project));
        }
        string changed = SharedProjects.WithExcluded(file.Text, project, files);
        if (changed != file.Text)
        {
            file.Write(changed);
        }
        return null;
    }

    /// <summary>The project (at its path now) keeping its empty folders as <see cref="WithFoldersKept"/> writes them. Whether
    /// it changed.</summary>
    public static bool KeepFolders(string project, IReadOnlyCollection<string> keep, Func<string, bool> letGo)
    {
        ProjectText file = new(project);
        if (WithFoldersKept(file.Text, project, keep, letGo) is not { } kept)
        {
            return false;
        }
        file.Write(kept);
        return true;
    }

    /// <summary>A project file's or a shared items file's text keeping empty folders as Visual Studio does, each by an item of
    /// its own (<c>&lt;Folder Include="Models\Old\" /&gt;</c>, relative with backslashes, an items file's from its own folder,
    /// escaped as MSBuild reads it): those <paramref name="letGo"/> says no longer need theirs taken out (a group left empty
    /// with them), then one for each folder of <paramref name="keep"/> none keeps yet, after the last such item, else in an
    /// item group of its own before &lt;/Project&gt;. Null where nothing changed or the text is no project.</summary>
    public static string? WithFoldersKept(string text, string project, IReadOnlyCollection<string> keep, Func<string, bool> letGo)
    {
        if (Read(text) is not { Root.Name.LocalName: "Project" } xml)
        {
            return null;
        }
        string folder = Path.GetDirectoryName(project)!;
        bool changed = false;
        while (FolderItems(xml, folder).FirstOrDefault(f => letGo(f.Folder)).Element is { } gone)
        {
            SharedProjects.RemoveItem(xml, gone);
            changed = true;
        }
        foreach (string kept in keep)
        {
            List<(XElement Element, string Folder)> items = FolderItems(xml, folder);
            if (items.Any(i => PathNames.Same(i.Folder, kept)))
            {
                continue;
            }
            // A shared project's items file names its own folder, as Visual Studio writes its items there.
            string include = (SharedProjects.IsItemsFile(project) ? ProjectItems.ThisFolder : string.Empty) + ItemPaths.Named(Path.GetRelativePath(folder, kept).Replace('/', '\\')) + "\\";
            string element = $"<{MSBuildNames.Folder} Include=\"{XmlEntities.Encode(include, '"')}\" />";
            if (items.LastOrDefault().Element is { } last)
            {
                xml.After(last, element);
            }
            else
            {
                InGroupOfItsOwn(xml, element);
            }
            changed = true;
        }
        return changed ? xml.Text : null;
    }

    /// <summary>The folders a project's text keeps by an item of their own: a Folder item every build sees naming one
    /// folder and saying nothing more of it, each with the folder made whole from the project's.</summary>
    public static IReadOnlyList<string> FoldersKept(string text, string project) =>
        Read(text) is { Root.Name.LocalName: "Project" } xml ? [.. FolderItems(xml, Path.GetDirectoryName(project)!).Select(f => f.Folder)] : [];

    private static List<(XElement Element, string Folder)> FolderItems(XmlText xml, string folder) =>
        [.. xml.Root.Elements().Where(g => ProjectItems.IsItemGroup(g) && !ProjectItems.Conditioned(g)).SelectMany(g => g.Elements())
            .Where(e => e.Name.LocalName == MSBuildNames.Folder && !e.HasElements && e.Attributes().All(a => a.Name.LocalName == "Include"))
            .Select(e => (Element: e, Named: ProjectItems.PathOf(folder, (string?)e.Attribute("Include") ?? string.Empty)))
            .Where(f => f.Named is { Glob: false, Path.Length: > 0 })
            .Select(f => (f.Element, f.Named!.Path))];

    /// <summary>The project's imports of shared projects' items files, in the file's order, each with the file it names.</summary>
    private static List<(XElement Element, string Path)> SharedImports(XmlText xml, string project)
    {
        string folder = Path.GetDirectoryName(project)!;
        List<(XElement, string)> found = [];
        foreach (XElement import in xml.Root.Descendants().Where(e => e.Name.LocalName == "Import" && e.Attribute("Sdk") is null))
        {
            if (ProjectItems.PathOf(folder, (string?)import.Attribute("Project") ?? string.Empty, once: true) is { Glob: false } named
                && named.Path.EndsWith(EvaluatedItem.SharedItemsExtension, StringComparison.OrdinalIgnoreCase))
            {
                found.Add((import, NamedPaths.Canonical(named.Path, project)));
            }
        }
        return found;
    }

    /// <summary>Sets a property in the project file, as Add > Docker Support sets the SDK's container properties and Manage User
    /// Secrets a UserSecretsId (<see cref="WithProperty"/>). Null once done, else why not.</summary>
    public static Words? SetProperty(string project, string name, string value)
    {
        ProjectText file = new(project);
        (string? text, Words? problem) = WithProperty(file.Text, project, name, value);
        if (text is not null && text != file.Text)
        {
            file.Write(text);
        }
        return problem;
    }

    /// <summary>A project file's text with a property set, as <see cref="WithProperties"/> sets it. The text, else why not.</summary>
    public static (string? Text, Words? Problem) WithProperty(string text, string project, string name, string value) => WithProperties(text, project, [new(name, value)]);

    /// <summary>A project file's text with properties set or taken out, only the lines concerned changed. A value goes where
    /// the last line under no condition sets the property already, the spaces around it kept; else on a line of its own at the
    /// end of the first property group under none, before any line that sets it under one, which goes on saying over it; else
    /// in a group of its own. Null takes out every line under no condition, with the group that leaves empty. The text, else
    /// why not.</summary>
    public static (string? Text, Words? Problem) WithProperties(string text, string project, IReadOnlyList<PropertyChange> changes)
    {
        if (Read(text) is not { } xml)
        {
            return (null, ProjectWords.NotXml(Path.GetFileName(project)));
        }
        if (xml.Root.Name.LocalName != "Project")
        {
            return (null, ProjectWords.NotProjectFile(Path.GetFileName(project)));
        }
        foreach ((string name, string? value) in changes)
        {
            if (value is null)
            {
                TakeOut(xml, name);
            }
            else if (Setting(xml, name).LastOrDefault() is { } set)
            {
                SetValue(xml, set, value);
            }
            else
            {
                AddProperty(xml, name, value);
            }
        }
        return (xml.Text, null);
    }

    /// <summary>Sets properties in a project file or takes them out (<see cref="WithProperties"/>), only while its text is still
    /// <paramref name="was"/>. Null once done, else why not.</summary>
    public static Words? SetProperties(string project, string was, IReadOnlyList<PropertyChange> changes)
    {
        ProjectText file = new(project);
        if (file.Text != was)
        {
            return ProjectWords.ChangedMeanwhile(Path.GetFileName(project));
        }
        (string? text, Words? problem) = WithProperties(was, project, changes);
        if (text is not null && text != was)
        {
            file.Write(text);
        }
        return problem;
    }

    /// <summary>The lines of a project file that set properties of these names as it is evaluated, in its order; none where the
    /// text does not read as XML.</summary>
    public static IReadOnlyList<PropertyLine> PropertyLines(string text, IReadOnlyCollection<string> names)
    {
        if (Read(text) is not { } xml)
        {
            return [];
        }
        List<PropertyLine> found = [];
        foreach (XElement set in xml.Root.Descendants().Where(e => e.Parent?.Name.LocalName == "PropertyGroup" && !e.Ancestors().Any(a => a.Name.LocalName == "Target")))
        {
            if (names.FirstOrDefault(n => n.Equals(set.Name.LocalName, StringComparison.OrdinalIgnoreCase)) is not { } name)
            {
                continue;
            }
            string[] conditions = [.. set.AncestorsAndSelf().Reverse().Select(e => e.Name.LocalName == "Otherwise" ? "Otherwise" : ConditionOf(e)).OfType<string>()];
            string written = set.Value.Trim();
            bool plain = set.Nodes().All(n => n is XText and not XCData) && written.IndexOfAny(['\r', '\n']) < 0
                && !written.Contains("$(", StringComparison.Ordinal) && !written.Contains("@(", StringComparison.Ordinal) && !written.Contains("%(", StringComparison.Ordinal);
            found.Add(new PropertyLine(name, ((IXmlLineInfo)set).LineNumber, written, conditions.Length == 0 ? null : string.Join(" And ", conditions), plain));
        }
        return found;
    }

    /// <summary>The assemblies a project file opens its internals to by an InternalsVisibleTo item, a list's each apart, under a
    /// condition or not; none where the text does not read as XML.</summary>
    public static IReadOnlyList<string> Friends(string text) =>
        Read(text) is { } xml
            ? [.. xml.Root.Descendants().Where(e => e.Name.LocalName == MSBuildNames.InternalsVisibleTo).SelectMany(e => ((string?)e.Attribute("Include") ?? string.Empty).Split(';'))
                .Select(f => f.Split(',')[0].Trim()).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];

    private static string? ConditionOf(XElement element) =>
        element.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("Condition", StringComparison.OrdinalIgnoreCase))?.Value.Trim();

    /// <summary>The elements that set a property under no condition of their own or their group's, in the file's order.</summary>
    private static IEnumerable<XElement> Setting(XmlText xml, string name) =>
        PropertyGroups(xml).SelectMany(g => g.Elements()).Where(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase) && !e.HasElements && !ProjectItems.Conditioned(e));

    /// <summary>A property's element given another value, what stands around the one it had kept.</summary>
    private static void SetValue(XmlText xml, XElement set, string value)
    {
        string encoded = XmlEntities.Encode(value);
        if (xml.InnerOf(set) is not { } inner)
        {
            xml.Replace(set, $"<{set.Name.LocalName}>{encoded}</{set.Name.LocalName}>");
            return;
        }
        string written = xml.Written(inner);
        if (written.Trim() != encoded)
        {
            xml.Apply([(inner.Start + (written.Length - written.TrimStart().Length), written.Trim().Length, encoded)]);
        }
    }

    /// <summary>A property's lines under no condition taken out, and each group that leaves with nothing in it.</summary>
    private static void TakeOut(XmlText xml, string name)
    {
        while (Setting(xml, name).LastOrDefault() is { Parent: { } group } set)
        {
            bool alone = group.Elements().Count() == 1 && !group.Nodes().OfType<XComment>().Any();
            xml.Remove(alone ? group : set, spaced: alone);
        }
    }

    /// <summary>A line of its own for a property no line sets under no condition yet, where <see cref="WithProperties"/> says.</summary>
    private static void AddProperty(XmlText xml, string name, string value)
    {
        string line = $"<{name}>{XmlEntities.Encode(value)}</{name}>";
        XElement? conditioned = xml.Root.Elements().SelectMany(e => e.DescendantsAndSelf())
            .FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase) && e.Parent?.Name.LocalName == "PropertyGroup" && !e.Ancestors().Any(a => a.Name.LocalName == "Target"));
        // The root's own child that holds the first line under a condition.
        XElement? holder = conditioned?.AncestorsAndSelf().First(e => e.Parent == xml.Root);
        XElement? group = PropertyGroups(xml).FirstOrDefault(g => g.HasElements);
        if (conditioned is not null && holder == group)
        {
            xml.Before(conditioned, line);
        }
        else if (group is not null && (holder is null || group.IsBefore(holder)))
        {
            xml.Append(group, line);
        }
        else if (holder is not null)
        {
            string outer = xml.IndentIn(xml.Root);
            xml.Before(holder, $"<PropertyGroup>{xml.NewLine}{outer}{xml.Unit}{line}{xml.NewLine}{outer}</PropertyGroup>{xml.NewLine}");
        }
        else
        {
            InGroupOfItsOwn(xml, line, "PropertyGroup");
        }
    }

    /// <summary>The frameworks a project file's TargetFramework and TargetFrameworks elements name, under a condition or not,
    /// each once, those written as a property passed over; none where the text does not read as XML.</summary>
    public static IReadOnlyList<string> FrameworksWritten(string text) =>
        Read(text) is { } xml
            ? [.. FrameworkElements(xml).SelectMany(e => e.Value.Split(';')).Select(f => f.Trim()).Where(f => f.Length > 0 && !f.Contains("$(", StringComparison.Ordinal))
                .Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];

    /// <summary>The TargetFramework and TargetFrameworks elements of a project's property groups.</summary>
    private static IEnumerable<XElement> FrameworkElements(XmlText xml) =>
        xml.Root.Descendants().Where(e => e.Name.LocalName is MSBuildNames.TargetFramework or MSBuildNames.TargetFrameworks && !e.HasElements && e.Parent?.Name.LocalName == "PropertyGroup");

    /// <summary>A project file's text with each framework of <paramref name="moves"/> named anew wherever a TargetFramework or
    /// TargetFrameworks element names it among its frameworks, under a condition or not, every other character as it was;
    /// null where none names one or the text does not read as XML.</summary>
    public static string? WithFrameworksMoved(string text, IReadOnlyDictionary<string, string> moves)
    {
        if (Read(text) is not { } xml)
        {
            return null;
        }
        List<(int Start, int Length, string With)> edits = [];
        foreach (XElement set in FrameworkElements(xml))
        {
            if (xml.InnerOf(set) is not { } inner)
            {
                continue;
            }
            int at = inner.Start;
            foreach (string part in xml.Written(inner).Split(';'))
            {
                string named = part.Trim();
                if (moves.FirstOrDefault(m => string.Equals(m.Key, named, StringComparison.OrdinalIgnoreCase)).Value is { } moved)
                {
                    edits.Add((at + part.IndexOf(named, StringComparison.Ordinal), named.Length, moved));
                }
                at += part.Length + 1;
            }
        }
        if (edits.Count == 0)
        {
            return null;
        }
        xml.Apply(edits);
        return xml.Text;
    }

    /// <summary>A project file's text with a property set to <paramref name="value"/> where it sets <paramref name="was"/> for
    /// a platform (android): the one element whose condition, or its group's, names the platform, else the one under no
    /// condition, its value shaped as the one it replaces; null where none or several do, or the text does not read as XML.</summary>
    public static string? WithPlatformProperty(string text, string name, string platform, string was, string value)
    {
        if (Read(text) is not { } xml)
        {
            return null;
        }
        List<XElement> setting = [.. xml.Root.Descendants().Where(e => e.Name.LocalName == name && !e.HasElements && e.Parent is { Name.LocalName: "PropertyGroup" } group
            && group.Parent == xml.Root && SameValue(e.Value, was))];
        bool Names(XElement e) => $"{(string?)e.Attribute("Condition")} {(string?)e.Parent!.Attribute("Condition")}".Contains($"'{platform}'", StringComparison.OrdinalIgnoreCase);
        List<XElement> chosen = [.. setting.Where(Names)];
        if (chosen.Count == 0)
        {
            chosen = [.. setting.Where(e => !ProjectItems.Conditioned(e) && !ProjectItems.Conditioned(e.Parent!))];
        }
        if (chosen is not [{ } only] || xml.InnerOf(only) is not { } inner)
        {
            return null;
        }
        string written = xml.Written(inner);
        xml.Apply([(inner.Start + (written.Length - written.TrimStart().Length), written.Trim().Length, XmlEntities.Encode(Shaped(value, written.Trim())))]);
        return xml.Text;
    }

    /// <summary>A version shaped as the one it replaces is written: 24 for 23, 24.0 for 21.0.</summary>
    private static string Shaped(string value, string was) =>
        was.Contains('.', StringComparison.Ordinal) == value.Contains('.', StringComparison.Ordinal) ? value
        : was.Contains('.', StringComparison.Ordinal) ? value + ".0"
        : value.EndsWith(".0", StringComparison.Ordinal) ? value[..^2] : value;

    /// <summary>A project file's text with a property set for its Debug configuration alone (and for one platform's
    /// framework, <paramref name="platform"/> where given): in its own property group conditioned on Debug alone, else
    /// under that condition in its first unconditioned group, else in a group of its own so conditioned; null where the
    /// project writes the property already, or the text does not read as XML.</summary>
    public static string? WithDebugProperty(string text, string name, string value, string? platform)
    {
        if (Read(text) is not { } xml || xml.Root.Descendants().Any(e => e.Name.LocalName == name))
        {
            return null;
        }
        string debug = $"'$({MSBuildNames.Configuration})' == 'Debug'";
        string condition = platform is null ? debug
            : $"{debug} And $([MSBuild]::GetTargetPlatformIdentifier('$({MSBuildNames.TargetFramework})')) == '{platform}'";
        string written = XmlEntities.Encode(value);
        List<XElement> groups = [.. xml.Root.Elements().Where(e => e.Name.LocalName == "PropertyGroup")];
        if (platform is null && groups.FirstOrDefault(g => ((string?)g.Attribute("Condition"))?.Replace(" ", string.Empty, StringComparison.Ordinal)
            .Equals(debug.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase) == true) is { } debugGroup)
        {
            xml.Append(debugGroup, $"<{name}>{written}</{name}>");
        }
        else if (groups.FirstOrDefault(g => !ProjectItems.Conditioned(g)) is { } plain)
        {
            xml.Append(plain, $"<{name} Condition=\"{XmlEntities.Encode(condition, '"')}\">{written}</{name}>");
        }
        else
        {
            string outer = xml.IndentIn(xml.Root);
            xml.Append(xml.Root, $"<PropertyGroup Condition=\"{XmlEntities.Encode(condition, '"')}\">{xml.NewLine}{outer}{xml.Unit}<{name}>{written}</{name}>{xml.NewLine}{outer}</PropertyGroup>",
                ownLine: true);
        }
        return xml.Text;
    }

    /// <summary>Whether a property's text is a value (15, 15.0, 23), the same as another, as versions where both read as one.</summary>
    private static bool SameValue(string written, string value)
    {
        string one = written.Trim();
        string two = value.Trim();
        return one == two || (Version.TryParse(one.Contains('.', StringComparison.Ordinal) ? one : one + ".0", out Version? a)
            && Version.TryParse(two.Contains('.', StringComparison.Ordinal) ? two : two + ".0", out Version? b) && a == b);
    }

    /// <summary>A property's value as the project file's own text sets it in an unconditioned property group; null where it
    /// sets none, or the text does not read as XML.</summary>
    public static string? PropertyIn(string text, string name) =>
        Read(text) is { } xml
            ? PropertyGroups(xml).SelectMany(g => g.Elements()).FirstOrDefault(e => e.Name.LocalName == name && !e.HasElements)?.Value.Trim()
            : null;

    /// <summary>The project (at its path now) following files and folders moved or renamed, as <see cref="WithItemsMoved"/>
    /// writes it. Whether it changed.</summary>
    public static bool MoveItems(string project, IReadOnlyList<(string From, string To)> moves)
    {
        ProjectText file = new(project);
        if (WithItemsMoved(file.Text, project, moves) is not { } moved)
        {
            return false;
        }
        file.Write(moved);
        return true;
    }

    /// <summary>A project file's text (the file at <paramref name="project"/> now) following files and folders moved: each path
    /// it names from its folder, or from $(MSBuildThisFileDirectory) (each of an item's Include, Update, Remove or Exclude, a
    /// glob by its folder; an Import's Project and its Condition's Exists; a HintPath), names where that went, unless another
    /// item of its type takes it there (<see cref="NamedOnce"/>), a DependentUpon or LastGenOutput names it from its item's
    /// file, a Link its file renamed. A project moved reads its paths from where it was. Null where nothing changed, or no XML.</summary>
    public static string? WithItemsMoved(string text, string project, IReadOnlyList<(string From, string To)> moves)
    {
        if (Read(text) is not { } xml)
        {
            return null;
        }
        string folder = Path.GetDirectoryName(project)!;
        string Moved(string path) => PathNames.AfterMoves(path, moves);
        string before = Path.GetDirectoryName(PathNames.BeforeMoves(project, moves))!;
        List<(int Start, int Length, string With)> edits = [];
        // Where the files an Include names went, which another item may take there.
        HashSet<string> arrived = new(PathNames.Comparer);
        foreach (XElement item in xml.Root.Descendants())
        {
            switch (item.Name.LocalName)
            {
                case "Import" when item.Attribute("Sdk") is null:
                    Follow(xml.ValueOf(item, "Project"), once: true);
                    if (xml.ValueOf(item, "Condition") is { } condition)
                    {
                        foreach (Group exists in ExistsIn.Matches(xml.Written(condition)).Select(m => m.Groups["path"]))
                        {
                            Follow((condition.Start + exists.Index, exists.Length), xml.Text[condition.Start - 1], once: true, quoted: true);
                        }
                    }
                    continue;
                case MSBuildNames.HintPath when !item.HasElements:
                    Follow(xml.InnerOf(item), '\0');
                    continue;
            }
            Follow(xml.ValueOf(item, MSBuildNames.HintPath));
            string? own = null;
            foreach (string kind in item.Attributes().Select(a => a.Name.LocalName).Where(n => n is "Include" or "Update" or "Remove" or "Exclude").ToList())
            {
                if (xml.ValueOf(item, kind) is not { } span)
                {
                    continue;
                }
                own ??= kind is "Include" or "Update" && ItemPaths.Read(ProjectItems.FromThisFolder(XmlEntities.DecodeText(xml.Written(span)).Trim())) is { Glob: false, Path.Length: > 0 } one ? one.Path : null;
                // Each name of a list (A.cs;B.cs) as MSBuild splits it, the rest of the list as written.
                foreach ((int Start, int Length) part in xml.PartsOf(span))
                {
                    Follow(part, xml.Text[span.Start - 1], once: kind == "Exclude", arriving: kind == "Include");
                }
            }
            if (own is null)
            {
                continue;
            }
            // What the item names beside it, relative to its file: where that is now, from where its file is now.
            string was = Path.GetDirectoryName(Full(before, own))!;
            string at = Path.GetDirectoryName(Moved(Full(before, own)))!;
            IEnumerable<((int Start, int Length)? Span, char? Quote)> related = ((string[])[MSBuildNames.DependentUpon, MSBuildNames.LastGenOutput]).Select(n => (xml.ValueOf(item, n), (char?)null))
                .Concat(item.Elements().Where(e => e.Name.LocalName is MSBuildNames.DependentUpon or MSBuildNames.LastGenOutput && !e.HasElements).Select(e => (xml.InnerOf(e), (char?)'\0')));
            foreach (((int Start, int Length)? named, char? quote) in related)
            {
                if (named is not { } span)
                {
                    continue;
                }
                string value = ItemPaths.Unescaped(XmlEntities.DecodeText(xml.Written(span)));
                string target = Moved(Full(was, value.Trim()));
                if (value.Trim().Length > 0 && !PathNames.Same(Full(at, value.Trim()), target))
                {
                    edits.Add((span.Start, span.Length, XmlEntities.Encode(ItemPaths.Named(Written(Path.GetRelativePath(at, target), value)), quote ?? xml.Text[span.Start - 1])));
                }
            }
            // Its file renamed: a Link naming the file by its name takes the new one, where the file shows in the project.
            string name = Path.GetFileName(Full(before, own));
            string renamed = Path.GetFileName(Moved(Full(before, own)));
            if (string.Equals(name, renamed, StringComparison.Ordinal))
            {
                continue;
            }
            IEnumerable<((int Start, int Length)? Span, char? Quote)> links = ((IEnumerable<((int Start, int Length)? Span, char? Quote)>)[(xml.ValueOf(item, MSBuildNames.Link), null)])
                .Concat(item.Elements().Where(e => e.Name.LocalName == MSBuildNames.Link && !e.HasElements).Select(e => (xml.InnerOf(e), (char?)'\0')));
            foreach (((int Start, int Length)? named, char? quote) in links)
            {
                if (named is not { } span)
                {
                    continue;
                }
                string link = ItemPaths.Unescaped(XmlEntities.DecodeText(xml.Written(span))).Trim();
                int cut = link.LastIndexOfAny(['/', '\\']) + 1;
                if (PathNames.NamesIn(was).Equals(link[cut..], name))
                {
                    edits.Add((span.Start, span.Length, XmlEntities.Encode(ItemPaths.Named(link[..cut] + renamed), quote ?? xml.Text[span.Start - 1])));
                }
            }
        }
        if (edits.Count == 0)
        {
            return null;
        }
        xml.Apply(edits);
        return arrived.Count == 0 ? xml.Text : NamedOnce(xml.Text, project, arrived);

        // A path named from the project's folder names where that is now; a glob, by its folder. Read and written as XML.
        void Follow((int Start, int Length)? at, char? quote = null, bool once = false, bool quoted = false, bool arriving = false)
        {
            if (at is not { } span)
            {
                return;
            }
            string raw = xml.Written(span);
            string written = raw.Trim();
            int start = span.Start + raw.Length - raw.TrimStart().Length;
            // A path from the file's own folder named as such is a path from the project's: only what follows it changes.
            int own = written.Length - ProjectItems.FromThisFolder(written).Length;
            (start, written) = (start + own, written[own..]);
            if (ItemPaths.Read(XmlEntities.DecodeText(written), once) is not { Path.Length: > 0 } item)
            {
                return;
            }
            string now = Moved(Full(before, item.Path));
            if (!PathNames.Same(Full(folder, item.Path), now))
            {
                string moved = item.At(Written(Path.GetRelativePath(folder, now), item.Path));
                edits.Add((start, written.Length, XmlEntities.Encode(quoted ? ItemPaths.InCondition(moved) : moved, quote ?? xml.Text[span.Start - 1])));
                if (arriving && !item.Glob)
                {
                    arrived.Add(now);
                }
            }
        }

        static string Full(string folder, string relative) => Path.GetFullPath(Path.Combine(folder, relative.Replace('\\', '/')));
    }

    /// <summary>A project's text without the names of files a move brought (<paramref name="arrived"/>) where another item of
    /// its type every build sees takes them already, a wildcard's too, as MSBuild would take such a file twice (NETSDK1022):
    /// each out of its list as written, an item naming no other going whole. One whose item says more of it than its name
    /// (a Link, its metadata) stays.</summary>
    private static string NamedOnce(string text, string project, IReadOnlySet<string> arrived)
    {
        string folder = Path.GetDirectoryName(project)!;
        while (Twice(text) is { } without)
        {
            text = without;
        }
        return text;

        // The text without the first such name; null where there is none.
        string? Twice(string now)
        {
            XmlText xml = new(now);
            List<XElement> items = [.. SharedProjects.ItemsIn(xml.Root)];
            for (int index = 0; index < items.Count; index++)
            {
                XElement item = items[index];
                string type = item.Name.LocalName;
                if (xml.ValueOf(item, "Include") is not { } span || item.Elements().Any() || item.Attributes().Any(a => a.Name.LocalName is not ("Include" or "Condition")))
                {
                    continue;
                }
                List<(int Start, int Length)> parts = xml.PartsOf(span);
                for (int at = 0; at < parts.Count; at++)
                {
                    if (ProjectItems.PathOf(folder, XmlEntities.DecodeText(xml.Written(parts[at]))) is not { Glob: false } named || !arrived.Contains(named.Whole)
                        || !items.Any(e => e != item && e.Name.LocalName.Equals(type, StringComparison.OrdinalIgnoreCase) && ProjectItems.Unconditioned(e)
                            && SharedProjects.Includes(folder, e, named.Whole)))
                    {
                        continue;
                    }
                    XmlText without = new(now);
                    List<string> kept = [.. parts.Where((_, other) => other != at).Select(xml.Written).Where(p => p.Trim().Length > 0)];
                    if (kept.Count == 0)
                    {
                        SharedProjects.RemoveItem(without, SharedProjects.ItemsIn(without.Root).ElementAt(index));
                    }
                    else
                    {
                        without.Apply([(span.Start, span.Length, string.Join(';', kept).Trim())]);
                    }
                    // A later Remove of it leaves the name it needs.
                    if (SharedProjects.Taking(without.Text, project, named.Whole).Any(i => i.Type.Equals(type, StringComparison.OrdinalIgnoreCase)))
                    {
                        return without.Text;
                    }
                }
            }
            return null;
        }
    }

    /// <summary>Reads the project, makes a change on its text, and writes it back unless the change says why not.</summary>
    private static Words? Change(string project, Func<XmlText, Words?> change)
    {
        ProjectText file = new(project);
        if (Read(file.Text) is not { } xml)
        {
            return ProjectWords.NotXml(Path.GetFileName(project));
        }
        if (xml.Root.Name.LocalName != "Project")
        {
            return ProjectWords.NotProjectFile(Path.GetFileName(project));
        }
        if (change(xml) is { } problem)
        {
            return problem;
        }
        if (xml.Text != file.Text)
        {
            file.Write(xml.Text);
        }
        return null;
    }

    private static XmlText? Read(string text)
    {
        try
        {
            return new XmlText(text);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>An item, or a property in a property group, put in a group of its own before &lt;/Project&gt;, indented as
    /// the file indents.</summary>
    internal static void InGroupOfItsOwn(XmlText xml, string element, string group = "ItemGroup")
    {
        string outer = xml.IndentIn(xml.Root);
        xml.Append(xml.Root, $"<{group}>{xml.NewLine}{outer}{xml.Unit}{element}{xml.NewLine}{outer}</{group}>", ownLine: true);
    }

    /// <summary>The project's references, in the file's order, each with the project it names; none for one naming a list,
    /// a wildcard or anything else MSBuild expands.</summary>
    private static List<(XElement Element, string? Path)> References(XmlText xml, string project)
    {
        string folder = Path.GetDirectoryName(project)!;
        return [.. xml.Root.Descendants().Where(e => e.Name.LocalName == MSBuildNames.ProjectReference && e.Attribute("Include") is not null)
            .Select(e => (e, ProjectItems.PathOf(folder, e.Attribute("Include")!.Value) is { Glob: false } named ? NamedPaths.Canonical(named.Path, project) : null))];
    }

    /// <summary>The project's references to assemblies, in the file's order, each with the assembly's name and its file: its
    /// HintPath's, else its own where it names a .dll or .exe, else none; none for one naming a list or a wildcard.</summary>
    private static List<(XElement Element, string Name, string? Path)> AssemblyReferences(XmlText xml, string project)
    {
        string folder = Path.GetDirectoryName(project)!;
        List<(XElement, string, string?)> found = [];
        foreach (XElement reference in xml.Root.Descendants().Where(e => e.Name.LocalName == MSBuildNames.Reference && e.Attribute("Include") is not null))
        {
            if (ProjectItems.PathOf(folder, reference.Attribute("Include")!.Value) is not { Glob: false } named)
            {
                continue;
            }
            string include = ItemPaths.Unescaped(reference.Attribute("Include")!.Value).Trim();
            if (AssemblyFiles.Is(include))
            {
                found.Add((reference, Path.GetFileNameWithoutExtension(named.Path), NamedPaths.Canonical(named.Path, project)));
                continue;
            }
            string? hint = ProjectItems.Value(reference, MSBuildNames.HintPath) is { } written && ProjectItems.PathOf(folder, written) is { Glob: false } file ? NamedPaths.Canonical(file.Path, project) : null;
            found.Add((reference, include.Split(',', 2)[0].Trim(), hint));
        }
        return found;
    }

    private static List<XElement> PackageReferences(XmlText xml) => [.. xml.Root.Descendants().Where(e => e.Name.LocalName == MSBuildNames.PackageReference)];

    /// <summary>Whether an item names a package, in any letter case.</summary>
    private static bool Names(XElement item, string id) => string.Equals(((string?)item.Attribute("Include"))?.Trim(), id, StringComparison.OrdinalIgnoreCase);

    /// <summary>A package reference put after the project's last one that every build sees, else in an item group of its
    /// own before &lt;/Project&gt;.</summary>
    private static void Referenced(XmlText xml, List<XElement> references, string element)
    {
        if (references.LastOrDefault(ProjectItems.Unconditioned) is { } last)
        {
            xml.After(last, element);
        }
        else
        {
            InGroupOfItsOwn(xml, element);
        }
    }

    /// <summary>A package reference's package and the version it writes (its Version attribute, else element); null for
    /// one that writes none.</summary>
    private static (string Id, string Version)? Versioned(XElement reference) =>
        ((string?)reference.Attribute("Include"))?.Trim() is { Length: > 0 } id && ProjectItems.Value(reference, MSBuildNames.Version)?.Trim() is { Length: > 0 } version
            ? (id, version) : null;

    /// <summary>The project's own property groups that no condition holds, in the file's order.</summary>
    private static List<XElement> PropertyGroups(XmlText xml) =>
        [.. xml.Root.Elements().Where(e => e.Name.LocalName == "PropertyGroup" && !ProjectItems.Conditioned(e))];

    /// <summary>A path as a project writes it, with the separators the value it replaces had.</summary>
    private static string Written(string relative, string was) => was.Contains('\\') ? relative.Replace('/', '\\') : relative.Replace('\\', '/');

    /// <summary>A project file read for one change as a save reads a file: its encoding, byte order mark and line breaks,
    /// which go back as they came.</summary>
    internal sealed class ProjectText
    {
        private readonly string path;
        private readonly FileText file;

        public ProjectText(string path)
        {
            this.path = path;
            file = FileText.Load(path) ?? throw new NotTextFileException(path);
            Text = file.Text;
        }

        public string Text { get; }

        /// <summary>Writes the project back as an editor's save does (<see cref="FileText.SaveOver"/>), in the encoding and
        /// line breaks it came with.</summary>
        public void Write(string text) => FileText.SaveOver(path, file, text);
    }
}
