using Passenger.Core;
using Passenger.Packages;

namespace Passenger.App.ToolWindows;

public sealed partial class NuGetView
{
    /// <summary>A package's versions for one list, asked of the feed once whatever in the list needs them (its updates, its
    /// fixes, what a referenced package brings in) and kept in <paramref name="read"/>; null where the feed did not answer,
    /// as <paramref name="problems"/> then says.</summary>
    private static async Task<FeedVersions?> VersionsAsync(string id, bool preview, IPackageFeed feed, Dictionary<string, FeedVersions> read,
        List<Words> problems, CancellationToken cancel)
    {
        if (read.TryGetValue(id, out FeedVersions? held))
        {
            return held;
        }
        try
        {
            FeedVersions answer = await feed.VersionsEachAsync(id, preview, cancel);
            problems.AddRange(answer.Failed.Select(f => ToolWindowWords.FeedPackageProblem(Words.Verbatim(id), Words.Verbatim(f.Feed), f.Problem)));
            return read[id] = answer;
        }
        catch (Exception failed) when (!cancel.IsCancellationRequested && FeedSet.IsFeedFailure(failed))
        {
            problems.Add(ToolWindowWords.PackageProblem(Words.Verbatim(id), RefusedException.Of(failed)));
            return null;
        }
    }

    /// <summary>The versions the feeds offer of each package a referenced package brings in vulnerable
    /// (<see cref="BroughtVulnerabilities.Wanted"/>), none too new to be chosen; a package no feed answered for is left out,
    /// as <paramref name="problems"/> then says.</summary>
    private async Task<Dictionary<string, IReadOnlyList<string>>> OfferedAsync(Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive, VulnerabilityData known, Dictionary<string, FeedVersions> read,
        List<Words> problems, CancellationToken cancel)
    {
        IPackageFeed feed = Feed;
        bool preview = prerelease.IsChecked == true;
        Dictionary<string, IReadOnlyList<string>> offered = new(StringComparer.OrdinalIgnoreCase);
        foreach (string id in BroughtVulnerabilities.Wanted(transitive, installed, known).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (await VersionsAsync(id, preview, feed, read, problems, cancel) is { NoneAnswered: false } answer)
            {
                offered[id] = answer.Chosen;
            }
        }
        cancel.ThrowIfCancellationRequested();
        return offered;
    }

    /// <summary>The rows, each referenced package marked with the vulnerable packages it brings in
    /// (<see cref="BroughtVulnerabilities"/>) and what fixes them among the versions <paramref name="offered"/>: with none
    /// offered, as before the feeds are asked, the mark alone. Where <paramref name="read"/> is given (the Updates tab's
    /// versions), a package bringing in one a project can fix that has no row of its own is listed at its own version, no
    /// update of its own made up for it.</summary>
    private List<PackageRow> WithBrought(IReadOnlyList<PackageRow> rows, Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive, VulnerabilityData known,
        IReadOnlyDictionary<string, IReadOnlyList<string>> offered, Dictionary<string, FeedVersions>? read = null)
    {
        IReadOnlyDictionary<string, IReadOnlyList<BroughtVulnerability>> brings = BroughtVulnerabilities.Of(transitive, installed,
            model.Projects.ToDictionary(p => p.Path, p => p.TargetFrameworks, PathNames.Comparer), known, offered);
        List<PackageRow> marked = [.. rows.Select(r => r with { Brings = brings.GetValueOrDefault(r.Id) ?? [] })];
        foreach ((string id, Dictionary<string, IReadOnlyList<InstalledVersion>> at) in installed)
        {
            if (read is not null && brings.GetValueOrDefault(id) is { } its && its.Any(b => b.ByProject.Count > 0)
                && !marked.Any(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            {
                FeedVersions? versions = read.GetValueOrDefault(id);
                marked.Add(Brought(UpdateRow(id, at), transitive) with
                {
                    Brings = its,
                    AvailableVersions = versions?.Versions ?? [],
                    TooNew = versions?.TooNew ?? new Dictionary<string, Words>(),
                });
            }
        }
        return marked;
    }

    /// <summary>What a row's warning says: its own gravest advisory, the vulnerable packages it brings in, or both.</summary>
    private static Words? RowWarning(PackageRow row)
    {
        Words? own = row.IsVulnerable ? ToolWindowWords.VulnerabilityTip(Severity(row.Advisories[0].Severity), Words.Verbatim(row.Advisories[0].Address)) : null;
        Words? brought = row.Brings.Count > 0 ? BroughtWords(row.Brings) : null;
        return own is null ? brought : brought is null ? own : Clauses.Below(own, brought);
    }

    /// <summary>The vulnerable packages a package brings in, a line each: its version and the version that fixes it, or
    /// that none offered does.</summary>
    private static Words BroughtWords(IReadOnlyList<BroughtVulnerability> brings) => brings.Select(finding =>
    {
        Words dependency = Words.Verbatim(finding.Dependency);
        Words version = Words.Verbatim(finding.Version);
        return finding.Fixed is { } fix ? ToolWindowWords.BringsVulnerableFixed(dependency, version, Words.Verbatim(fix))
            : finding.VersionsRead ? Clauses.Below(ToolWindowWords.BringsVulnerable(dependency, version), ToolWindowWords.NoFixOffered)
            : ToolWindowWords.BringsVulnerable(dependency, version);
    }).Aggregate(Clauses.Below);
}
