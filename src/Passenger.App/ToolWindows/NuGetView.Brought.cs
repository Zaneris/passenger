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

    /// <summary>The rows, each referenced package marked with the vulnerable packages it brings in and what fixes them
    /// (<see cref="BroughtVulnerabilities"/>), their versions asked of the feed once the audit is known. Where
    /// <paramref name="addParents"/> (the Updates tab), a package bringing in one a project can fix that has no row of its
    /// own is listed at its own version, no update of its own made up for it.</summary>
    private async Task<List<PackageRow>> WithBroughtAsync(IReadOnlyList<PackageRow> rows,
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive, VulnerabilityData known,
        Dictionary<string, FeedVersions> read, bool addParents, List<Words> problems, CancellationToken cancel)
    {
        IPackageFeed feed = Feed;
        bool preview = prerelease.IsChecked == true;
        Dictionary<string, IReadOnlyList<string>> offered = new(StringComparer.OrdinalIgnoreCase);
        foreach (string id in BroughtVulnerabilities.Wanted(transitive, installed, known).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (await VersionsAsync(id, preview, feed, read, problems, cancel) is { } answer)
            {
                offered[id] = [.. answer.Versions.Where(v => !answer.TooNew.ContainsKey(v))];
            }
        }
        cancel.ThrowIfCancellationRequested();
        IReadOnlyDictionary<string, IReadOnlyList<BroughtVulnerability>> brings = BroughtVulnerabilities.Of(transitive, installed,
            model.Projects.ToDictionary(p => p.Path, p => p.TargetFrameworks, PathNames.Comparer), known, offered);
        List<PackageRow> marked = [.. rows.Select(r => r with { Brings = brings.GetValueOrDefault(r.Id) ?? [] })];
        foreach ((string id, Dictionary<string, IReadOnlyList<InstalledVersion>> at) in installed)
        {
            if (addParents && brings.GetValueOrDefault(id) is { } its && its.Any(b => b.ByProject.Count > 0)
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

    /// <summary>The Packages tab's rows marked with what each referenced package brings in, as far as the audit knows; a
    /// search's rows as found.</summary>
    private async Task<IReadOnlyList<PackageRow>> BroughtInAsync(IReadOnlyList<PackageRow> rows,
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive, VulnerabilityData known, List<Words> problems, CancellationToken cancel) =>
        Query.Trim().Length > 0 ? rows : await WithBroughtAsync(rows, installed, transitive, known, new(StringComparer.OrdinalIgnoreCase), addParents: false, problems, cancel);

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
