using System.Text.Json;
using System.Xml.Linq;
using NuGet.Frameworks;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>A package version's license as its metadata states it: an SPDX expression as written, the file in the package
/// it names, or, for a package of before either, the page its licenseUrl gives.</summary>
public sealed record PackageLicense(string? Expression, string? File, PackagePage? Page)
{
    /// <summary>A license read from its parts; null where the package states none.</summary>
    internal static PackageLicense? Of(string? expression, string? file, string? url)
    {
        string? named = Trimmed(expression);
        string? carried = Trimmed(file);
        // A package with an expression or a file carries nuget.org's placeholder licenseUrl beside it, which is no license.
        PackagePage? page = named is null && carried is null ? PackagePage.Of(url) : null;
        return named is null && carried is null && page is null ? null : new PackageLicense(named, carried, page);
    }

    private static string? Trimmed(string? text) => text?.Trim() is { Length: > 0 } given ? given : null;
}

/// <summary>A page a package names, the package's own data: its address, shown before it opens, and the link the person's
/// browser is given, only where it is https; an http one is its address alone.</summary>
public sealed record PackagePage(string Address, Uri? Link)
{
    /// <summary>The page an address names whole; null for text that is none, or of another scheme than https or http.</summary>
    internal static PackagePage? Of(string? text) =>
        text?.Trim() is { Length: > 0 } given && Uri.TryCreate(given, UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            ? new PackagePage(address.AbsoluteUri, address.Scheme == Uri.UriSchemeHttps ? address : null) : null;
}

/// <summary>What a package version's metadata says beyond its description, for one deciding on it: its license, its
/// project page and release notes, and its dependencies by target framework, as its nuspec or a feed's catalog entry
/// gives them.</summary>
public sealed record PackageDetails(PackageLicense? License, PackagePage? ProjectPage, string? ReleaseNotes, PackageDependencies Dependencies)
{
    /// <summary>How many lines, and how many characters, of release notes are shown before the rest is asked for.</summary>
    private const int NotesLines = 4, NotesCharacters = 320;

    /// <summary>The release notes' page where the notes are an address alone; null where they are words.</summary>
    public PackagePage? ReleaseNotesPage => PackagePage.Of(ReleaseNotes);

    /// <summary>The first few lines of release notes that run long, their end marked; null where they are short enough to show whole.</summary>
    public string? ReleaseNotesStart
    {
        get
        {
            if (ReleaseNotes is not { } notes)
            {
                return null;
            }
            string[] lines = notes.Split('\n');
            string start = TextCuts.To(string.Join('\n', lines.Take(NotesLines)).TrimEnd(), NotesCharacters);
            return start.Length < notes.Length ? start.EndsWith('…') ? start : $"{start} …" : null;
        }
    }

    /// <summary>Whether it states none of its license, project page, release notes and dependencies.</summary>
    public bool StatesNothing => License is null && ProjectPage is null && ReleaseNotes is null && Dependencies.Groups.Count == 0;

    /// <summary>A nuspec's metadata element read.</summary>
    public static PackageDetails FromNuspec(XElement metadata)
    {
        XElement? Field(string name) => metadata.Elements().FirstOrDefault(e => e.Name.LocalName == name);
        XElement? license = Field("license");
        string? type = (string?)license?.Attribute("type");
        return new PackageDetails(
            PackageLicense.Of(type == "expression" ? license?.Value : null, type == "file" ? license?.Value : null, Field("licenseUrl")?.Value),
            PackagePage.Of(Field("projectUrl")?.Value), Notes(Field("releaseNotes")?.Value), PackageDependencies.FromNuspec(Field("dependencies")));
    }

    /// <summary>A v3 feed's catalog entry read, as a registration gives it.</summary>
    internal static PackageDetails FromCatalogEntry(JsonElement entry)
    {
        List<DependencyGroup> groups = [];
        foreach (JsonElement group in JsonMembers.Items(entry, "dependencyGroups").Where(g => g.ValueKind == JsonValueKind.Object))
        {
            List<(string, string)> packages = [];
            foreach (JsonElement dependency in JsonMembers.Items(group, "dependencies").Where(d => d.ValueKind == JsonValueKind.Object))
            {
                packages.Add((JsonMembers.Text(dependency, "id") ?? string.Empty, JsonMembers.Text(dependency, "range") ?? string.Empty));
            }
            groups.Add(new DependencyGroup(JsonMembers.Text(group, "targetFramework"), packages));
        }
        return new PackageDetails(
            PackageLicense.Of(JsonMembers.Text(entry, "licenseExpression"), JsonMembers.Text(entry, "licenseFile"), JsonMembers.Text(entry, "licenseUrl")),
            PackagePage.Of(JsonMembers.Text(entry, "projectUrl")), Notes(JsonMembers.Text(entry, "releaseNotes")), new PackageDependencies(groups));
    }

    /// <summary>Release notes as a package gives them, each line ended alike; null for none.</summary>
    internal static string? Notes(string? text) => text?.Trim() is { Length: > 0 } given ? given.ReplaceLineEndings("\n") : null;
}

/// <summary>What feeds said of a package version's details: the first that has the version, and the feeds that did not
/// answer, and why.</summary>
public sealed record FeedDetails(PackageDetails? Found, IReadOnlyList<(string Feed, Words Problem)> Failed)
{
    public static FeedDetails None { get; } = new(null, []);
}

/// <summary>Which of a package's dependency groups a solution's projects use: for each project's framework, the group
/// NuGet takes for it, the nearest it can reference (a group of no framework for any).</summary>
public static class DependencyGroups
{
    /// <summary>The groups the frameworks given take, in the package's order; none where none can.</summary>
    public static IReadOnlyList<DependencyGroup> UsedBy(PackageDependencies dependencies, IEnumerable<string> frameworks)
    {
        HashSet<DependencyGroup> used = [];
        foreach (string framework in frameworks.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            NuGetFramework wanted = NuGetFramework.Parse(framework);
            if (wanted.IsUnsupported)
            {
                continue;
            }
            if (NuGetFrameworkUtility.GetNearest(dependencies.Groups, wanted, FrameworkOf) is { } nearest)
            {
                used.Add(nearest);
            }
        }
        return [.. dependencies.Groups.Where(used.Contains)];
    }

    /// <summary>Whether a package's dependencies are given for a framework, by NuGet's own rule of the nearest group: a package
    /// that gives none, or gives them for any framework, is for every one.</summary>
    public static bool Takes(PackageDependencies dependencies, string framework) => dependencies.Groups.Count == 0
        || NuGetFramework.Parse(framework) is not { IsUnsupported: false } wanted || NuGetFrameworkUtility.GetNearest(dependencies.Groups, wanted, FrameworkOf) is not null;

    /// <summary>A group's framework as a project names it (net8.0, netstandard2.0, net462); null for the group of no
    /// framework, which any takes.</summary>
    public static string? ShortName(DependencyGroup group)
    {
        if (group.Framework is not { Length: > 0 } named)
        {
            return null;
        }
        NuGetFramework framework = NuGetFramework.Parse(named);
        return framework.IsUnsupported || framework.IsAny ? named : framework.GetShortFolderName();
    }

    private static NuGetFramework FrameworkOf(DependencyGroup group) =>
        group.Framework is { Length: > 0 } named ? NuGetFramework.Parse(named) : NuGetFramework.AnyFramework;
}
