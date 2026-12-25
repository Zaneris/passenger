using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A Unity package's Git address as a manifest gives it (<c>https://host/repo.git?path=/Package#v1.2.0</c>): what
/// stands before its revision, and the revision it asks for (a tag, a branch, a commit), null where it names none.</summary>
public sealed partial record UnityGitAddress(string Before, string? Revision)
{
    /// <summary>What npm's protocol puts before an address's scheme, which git takes none of.</summary>
    private const string GitScheme = "git+";

    public static UnityGitAddress Of(string given)
    {
        string address = given.Trim();
        int revision = address.IndexOf('#', StringComparison.Ordinal);
        return revision < 0 ? new(address, null) : new(address[..revision], address[(revision + 1)..] is { Length: > 0 } named ? named : null);
    }

    /// <summary>The repository git is asked at: the address without the folder of the package in it.</summary>
    public string Repository
    {
        get
        {
            string whole = Before.StartsWith(GitScheme, StringComparison.OrdinalIgnoreCase) ? Before[GitScheme.Length..] : Before;
            int query = whole.IndexOf('?', StringComparison.Ordinal);
            return query < 0 ? whole : whole[..query];
        }
    }

    /// <summary>The address asking for another revision.</summary>
    public string At(string revision) => $"{Before}#{revision}";

    /// <summary>The version a revision names after the words before it (v1.2.0, release-1.2.0), or null for one that names none:
    /// a branch, a commit, or a tag of one number, which its maker moves.</summary>
    private static (string Before, string Version)? VersionIn(string revision) =>
        Named().Match(revision) is { Success: true } named ? (named.Groups["before"].Value, named.Groups["version"].Value) : null;

    /// <summary>The repository's tags that name a version, newest first: those written as the revision asked for is, or where
    /// it names no version, as 1.2.0 or v1.2.0; prereleases only where <paramref name="prerelease"/>.</summary>
    public IReadOnlyList<string> Offered(IEnumerable<string> tags, bool prerelease)
    {
        string? before = Revision is { } asked ? VersionIn(asked)?.Before : null;
        return [.. tags.Select(tag => (Tag: tag, Named: VersionIn(tag)))
            .Where(t => t.Named is { } named && (before is null ? named.Before is "" or "v" : named.Before == before) && (prerelease || !named.Version.Contains('-', StringComparison.Ordinal)))
            .OrderByDescending(t => t.Named!.Value.Version, VersionOrder.Instance)
            .Select(t => t.Tag)];
    }

    /// <summary>How a revision stands to the one asked for, as versions do: above it, below it, or 0 where either names none.</summary>
    public int Moves(string revision) =>
        Revision is { } asked && VersionIn(asked) is { } from && VersionIn(revision) is { } to ? VersionOrder.Instance.Compare(to.Version, from.Version) : 0;

    /// <summary>The newest of the repository's tags above the version asked for; null where there is none, or it asks for no version.</summary>
    public string? Newer(IEnumerable<string> tags, bool prerelease) => Offered(tags, prerelease).FirstOrDefault(tag => Moves(tag) > 0);

    [GeneratedRegex(@"^(?<before>(.*?[^0-9.])??)(?<version>[0-9]+(\.[0-9]+){1,3}(-[0-9A-Za-z][0-9A-Za-z.-]*)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex Named();
}
