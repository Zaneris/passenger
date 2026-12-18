using System.Text.Json;
using System.Xml.Linq;
using NuGet.Frameworks;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>A package version's license as its metadata states it: an SPDX expression as written, the file in the package
/// it names, or, for a package of before either, the page its licenseUrl gives (only https, the package's own data).</summary>
public sealed record PackageLicense(string? Expression, string? File, Uri? Page)
{
    /// <summary>A license read from its parts; null where the package states none.</summary>
    internal static PackageLicense? Of(string? expression, string? file, string? url)
    {
        string? named = Trimmed(expression);
        string? carried = Trimmed(file);
        // A package with an expression or a file carries nuget.org's placeholder licenseUrl beside it, which is no license.
        Uri? page = named is null && carried is null ? PackageDetails.Https(url) : null;
        return named is null && carried is null && page is null ? null : new PackageLicense(named, carried, page);
    }

    private static string? Trimmed(string? text) => text?.Trim() is { Length: > 0 } given ? given : null;
}

/// <summary>What a package version's metadata says beyond its description, for one deciding on it: its license, its
/// project page and release notes, and its dependencies by target framework, as its nuspec or a feed's catalog entry
/// gives them. A page is kept only where it is https, as it is opened in the person's browser.</summary>
public sealed record PackageDetails(PackageLicense? License, Uri? ProjectPage, string? ReleaseNotes, PackageDependencies Dependencies)
{
    /// <summary>The release notes' page where the notes are that address alone, an https one; null where they are words.</summary>
    public Uri? ReleaseNotesPage => Https(ReleaseNotes);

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
            Https(Field("projectUrl")?.Value), Notes(Field("releaseNotes")?.Value), PackageDependencies.FromNuspec(Field("dependencies")));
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
            Https(JsonMembers.Text(entry, "projectUrl")), Notes(JsonMembers.Text(entry, "releaseNotes")), new PackageDependencies(groups));
    }

    /// <summary>An https address as text gives it whole; null for any other text, an http one too.</summary>
    internal static Uri? Https(string? text) =>
        text?.Trim() is { Length: > 0 } given && Uri.TryCreate(given, UriKind.Absolute, out Uri? address) && address.Scheme == Uri.UriSchemeHttps ? address : null;

    private static string? Notes(string? text) => text?.Trim() is { Length: > 0 } given ? given : null;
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
