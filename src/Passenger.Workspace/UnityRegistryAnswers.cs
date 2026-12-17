using System.Globalization;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A package a Unity registry's search finds: its name, its newest version, the name it shows and what it says of itself.</summary>
public sealed record UnityRegistryPackage(string Name, string Version, string DisplayName, string Description);

/// <summary>A version of a package as its registry documents it, with the least Unity editor it takes ("2022.3"), null
/// where it names none.</summary>
public sealed record UnityRegistryVersion(string Version, string? Unity);

/// <summary>A package as its registry documents it (npm's package document): the name it shows and its description, its
/// latest version as the registry tags it, and its versions, newest first.</summary>
public sealed record UnityPackageDocument(string Name, string DisplayName, string Description, string? Latest, IReadOnlyList<UnityRegistryVersion> Versions)
{
    /// <summary>The versions offered, newest first: releases alone, or prereleases too.</summary>
    public IReadOnlyList<string> Offered(bool prerelease) =>
        [.. Versions.Where(v => prerelease || !VersionOrder.IsPrerelease(v.Version)).Select(v => v.Version)];

    /// <summary>The newest version offered that an editor of <paramref name="editor"/>'s version takes (any, where it is
    /// unknown); null where none does.</summary>
    public string? NewestFor(string? editor, bool prerelease) =>
        Versions.Where(v => (prerelease || !VersionOrder.IsPrerelease(v.Version)) && UnityRegistryAnswers.Takes(editor, v.Unity)).Select(v => v.Version).FirstOrDefault();

    /// <summary>The least editor a version takes, as its registry says; null where it says none, or has no such version.</summary>
    public string? EditorOf(string version) => Versions.FirstOrDefault(v => v.Version == version)?.Unity;
}

/// <summary>What a Unity registry answers, read as data, through the npm protocol Unity's Package Manager reads registries
/// with: a package's document (<c>/name</c>), a search (<c>/-/v1/search</c>), or every package it has (<c>/-/all</c>).</summary>
public static class UnityRegistryAnswers
{
    /// <summary>A package's document as its registry's answer gives it; null where the answer is no package's document.</summary>
    public static UnityPackageDocument? Document(byte[] answer)
    {
        if (Parsed(answer) is not { } read)
        {
            return null;
        }
        using JsonDocument document = read;
        JsonElement root = document.RootElement;
        if (JsonMembers.Text(root, "name") is not { Length: > 0 } name)
        {
            return null;
        }
        string? latest = JsonMembers.Text(JsonMembers.Object(root, "dist-tags"), "latest");
        List<UnityRegistryVersion> versions = [];
        JsonElement? newest = null;
        foreach (JsonProperty version in JsonMembers.Properties(root, "versions"))
        {
            if (version.Value.ValueKind == JsonValueKind.Object && version.Name.Length > 0)
            {
                versions.Add(new UnityRegistryVersion(version.Name, JsonMembers.Text(version.Value, "unity")));
                if (version.Name == latest || newest is null)
                {
                    newest = version.Value;
                }
            }
        }
        versions.Sort((a, b) => VersionOrder.Instance.Compare(b.Version, a.Version));
        string description = JsonMembers.Text(newest, "description") ?? JsonMembers.Text(root, "description") ?? string.Empty;
        return new UnityPackageDocument(name, JsonMembers.Text(newest, "displayName") ?? name, description, latest, versions);
    }

    /// <summary>The packages a search's answer (<c>/-/v1/search</c>) finds, in its order.</summary>
    public static IReadOnlyList<UnityRegistryPackage> Search(byte[] answer)
    {
        if (Parsed(answer) is not { } read)
        {
            return [];
        }
        using JsonDocument document = read;
        return [.. JsonMembers.Items(document.RootElement, "objects").Select(found => JsonMembers.Object(found, "package")).OfType<JsonElement>()
            .Select(Found).OfType<UnityRegistryPackage>()];
    }

    /// <summary>The packages of every one a registry lists (<c>/-/all</c>) whose name, shown name or description holds each
    /// of the words asked, by name.</summary>
    public static IReadOnlyList<UnityRegistryPackage> All(byte[] answer, string words)
    {
        if (Parsed(answer) is not { } read)
        {
            return [];
        }
        using JsonDocument document = read;
        string[] asked = words.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        List<UnityRegistryPackage> found = [];
        foreach (JsonProperty package in document.RootElement.EnumerateObject())
        {
            if (package.Value.ValueKind == JsonValueKind.Object && Found(package.Value) is { } listed
                && asked.All(word => listed.Name.Contains(word, StringComparison.OrdinalIgnoreCase) || listed.DisplayName.Contains(word, StringComparison.OrdinalIgnoreCase)
                    || listed.Description.Contains(word, StringComparison.OrdinalIgnoreCase)))
            {
                found.Add(listed);
            }
        }
        return [.. found.OrderBy(p => p.Name, StringComparer.Ordinal)];
    }

    /// <summary>Whether an editor of a version (7000.0.0a23) takes a package version that asks for at least
    /// <paramref name="least"/> (2022.3), by their years or majors, then minors; either unknown, it does.</summary>
    public static bool Takes(string? editor, string? least)
    {
        if (editor is null || least is null || Numbers(editor) is not { } have || Numbers(least) is not { } needs)
        {
            return true;
        }
        return have.Major != needs.Major ? have.Major > needs.Major : have.Minor >= needs.Minor;
    }

    /// <summary>A version's first two numbers; null where it does not begin with one.</summary>
    private static (long Major, long Minor)? Numbers(string version)
    {
        string[] parts = version.Split('.', 3);
        return long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out long major)
            ? (major, parts.Length > 1 && long.TryParse(new string([.. parts[1].TakeWhile(char.IsAsciiDigit)]), NumberStyles.None, CultureInfo.InvariantCulture, out long minor) ? minor : 0)
            : null;
    }

    /// <summary>A package as a search or a listing of every package gives it; null with no name.</summary>
    private static UnityRegistryPackage? Found(JsonElement package)
    {
        if (JsonMembers.Text(package, "name") is not { Length: > 0 } name)
        {
            return null;
        }
        string version = JsonMembers.Text(package, "version") ?? JsonMembers.Text(JsonMembers.Object(package, "dist-tags"), "latest") ?? string.Empty;
        return new UnityRegistryPackage(name, version, JsonMembers.Text(package, "displayName") ?? name, JsonMembers.Text(package, "description") ?? string.Empty);
    }

    private static JsonDocument? Parsed(byte[] answer) => UnityManifest.Parsed(answer);
}
