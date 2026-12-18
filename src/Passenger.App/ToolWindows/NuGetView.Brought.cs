using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App;
using Passenger.App.MSBuild;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.ToolWindows;

public sealed partial class NuGetView
{
    /// <summary>Versions a list already asked a feed for, by package and whether prerelease is included, so the other tab
    /// and a fix of the same package do not ask again.</summary>
    private readonly Dictionary<string, (IReadOnlyList<string> Versions, IReadOnlyDictionary<string, Words> TooNew)> offeredVersions = new(StringComparer.OrdinalIgnoreCase);

    private readonly object offeredGate = new();

    /// <summary>The restore the Packages list was built from, so the audit's completion can mark what brings a vulnerable
    /// package in without reading the restore again. Null while a search is listed.</summary>
    private Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>>? broughtUses;

    private Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>>? broughtInstalled;

    /// <summary>The chosen package's warning about a dependency it brings in.</summary>
    private StackPanel? broughtIn;

    /// <summary>Drops versions remembered from a feed once the sources are read again.</summary>
    private void ForgetOffered()
    {
        lock (offeredGate)
        {
            offeredVersions.Clear();
        }
    }

    private static string OfferedKey(string id, bool preview) => preview ? "preview\n" + id : id;

    /// <summary>Keeps versions a check already read, so a later list of the same feed does not ask for them again.</summary>
    private void RememberOffered(string id, bool preview, IReadOnlyList<string> versions, IReadOnlyDictionary<string, Words> tooNew)
    {
        lock (offeredGate)
        {
            offeredVersions[OfferedKey(id, preview)] = (versions, tooNew);
        }
    }

    private bool TryOffered(string id, bool preview, out (IReadOnlyList<string> Versions, IReadOnlyDictionary<string, Words> TooNew) held)
    {
        lock (offeredGate)
        {
            return offeredVersions.TryGetValue(OfferedKey(id, preview), out held);
        }
    }

    /// <summary>A package's versions, the ones remembered where a list already read them, else the feed's, which are then
    /// remembered. Null where the feed did not answer; <paramref name="problems"/> says why.</summary>
    private async Task<(IReadOnlyList<string> Versions, IReadOnlyDictionary<string, Words> TooNew)?> OfferedAsync(
        string id, bool preview, IPackageFeed feed, List<Words>? problems, CancellationToken cancel)
    {
        if (TryOffered(id, preview, out (IReadOnlyList<string> Versions, IReadOnlyDictionary<string, Words> TooNew) held))
        {
            return held;
        }
        try
        {
            FeedVersions answer = await feed.VersionsEachAsync(id, preview, cancel);
            problems?.AddRange(answer.Failed.Select(f => ToolWindowWords.FeedPackageProblem(Words.Verbatim(id), Words.Verbatim(f.Feed), f.Problem)));
            (IReadOnlyList<string> Versions, IReadOnlyDictionary<string, Words> TooNew) read = (answer.Versions, answer.TooNew);
            RememberOffered(id, preview, read.Versions, read.TooNew);
            return read;
        }
        catch (Exception failed) when (!cancel.IsCancellationRequested && FeedSet.IsFeedFailure(failed))
        {
            problems?.Add(ToolWindowWords.PackageProblem(Words.Verbatim(id), RefusedException.Of(failed)));
            return null;
        }
    }

    /// <summary>The rows with what each referenced package brings in that the audit calls vulnerable, computed once for this
    /// list. Where <paramref name="addParents"/>, a referenced package that has no row of its own is added at the version
    /// it has, so the Updates tab can show its warning without treating the dependency's fix as a newer version of it.</summary>
    private async Task<IReadOnlyList<PackageRow>> WithBringsAsync(IReadOnlyList<PackageRow> rows,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive,
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        VulnerabilityData known, bool addParents, List<Words> problems, CancellationToken cancel)
    {
        IReadOnlyDictionary<string, IReadOnlyList<BroughtVulnerability>> brings = await BroughtAsync(transitive, installed, known, problems, cancel);
        if (cancel.IsCancellationRequested)
        {
            return rows;
        }
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        List<PackageRow> found = [];
        foreach (PackageRow row in rows)
        {
            seen.Add(row.Id);
            IReadOnlyList<BroughtVulnerability> its = brings.GetValueOrDefault(row.Id) ?? [];
            found.Add(its.Count > 0 ? row with { Brings = its } : row.Brings.Count > 0 ? row with { Brings = [] } : row);
        }
        if (!addParents)
        {
            return found;
        }
        bool preview = prerelease.IsChecked == true;
        foreach ((string parent, IReadOnlyList<BroughtVulnerability> its) in brings)
        {
            if (seen.Contains(parent) || its.Count == 0 || !installed.TryGetValue(parent, out Dictionary<string, IReadOnlyList<InstalledVersion>>? at))
            {
                continue;
            }
            string version = string.Join(", ", at.Values.SelectMany(v => v).Select(v => v.Shown).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase));
            TryOffered(parent, preview, out (IReadOnlyList<string> Versions, IReadOnlyDictionary<string, Words> TooNew) offered);
            found.Add(new PackageRow(parent, version, string.Empty, string.Empty, 0, at)
            {
                Brings = its,
                AvailableVersions = offered.Versions ?? [],
                TooNew = offered.TooNew ?? new Dictionary<string, Words>(),
            });
        }
        return found;
    }

    /// <summary>What each referenced package brings in, from this restore and audit. Versions are read once per dependency
    /// the audit calls vulnerable and a referenced package brings in.</summary>
    private async Task<IReadOnlyDictionary<string, IReadOnlyList<BroughtVulnerability>>> BroughtAsync(
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive,
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        VulnerabilityData known, List<Words> problems, CancellationToken cancel)
    {
        HashSet<string> packages = new(installed.Keys, StringComparer.OrdinalIgnoreCase);
        HashSet<string> wanted = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string dependency, Dictionary<string, IReadOnlyList<TransitiveUse>> byProject) in transitive)
        {
            foreach ((string project, IReadOnlyList<TransitiveUse> uses) in byProject)
            {
                IReadOnlyList<InstalledVersion> own = installed.GetValueOrDefault(dependency)?.GetValueOrDefault(project) ?? [];
                foreach (TransitiveUse use in TransitiveFix.Left(uses, own))
                {
                    if (known.Of(dependency, use.Version).Count > 0 && use.BroughtBy.Any(name => packages.Contains(name)))
                    {
                        wanted.Add(dependency);
                        break;
                    }
                }
            }
        }
        Dictionary<string, IReadOnlyList<string>> offered = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> read = new(StringComparer.OrdinalIgnoreCase);
        bool preview = prerelease.IsChecked == true;
        IPackageFeed feed = Feed;
        foreach (string id in wanted.Order(StringComparer.OrdinalIgnoreCase))
        {
            (IReadOnlyList<string> Versions, IReadOnlyDictionary<string, Words> TooNew)? answer = await OfferedAsync(id, preview, feed, problems, cancel);
            if (cancel.IsCancellationRequested)
            {
                break;
            }
            if (answer is not { } found)
            {
                continue;
            }
            read.Add(id);
            offered[id] = [.. found.Versions.Where(v => !found.TooNew.ContainsKey(v))];
        }
        Dictionary<string, IReadOnlyList<string>> frameworks = model.Projects.ToDictionary(p => p.Path, p => p.TargetFrameworks, PathNames.Comparer);
        return BroughtVulnerabilities.Of(transitive, packages, installed, frameworks, known, offered, read);
    }

    /// <summary>The Packages list's rows marked once the audit is known, including what a referenced package brings in.</summary>
    private async Task<IReadOnlyList<PackageRow>> MarkBroughtAsync(IReadOnlyList<PackageRow> found, VulnerabilityData known, List<Words> problems, CancellationToken cancel)
    {
        if (broughtUses is not { } uses || broughtInstalled is not { } have || Query.Trim().Length > 0)
        {
            return Marked(found, known);
        }
        IReadOnlyList<PackageRow> with = await WithBringsAsync(found, uses, have, known, addParents: false, problems, cancel);
        return cancel.IsCancellationRequested ? found : Marked(with, known);
    }

    /// <summary>What a row's warning says: its own advisory, a dependency it brings in, or both.</summary>
    private static Words? RowWarning(PackageRow row)
    {
        Words? own = row.IsVulnerable
            ? ToolWindowWords.VulnerabilityTip(Severity(row.Advisories[0].Severity), Words.Verbatim(row.Advisories[0].Address))
            : null;
        Words? brought = row.Brings.Count > 0 ? BroughtWords(row.Brings) : null;
        return own is null ? brought : brought is null ? own : Clauses.Below(own, brought);
    }

    private static Words BroughtWords(IReadOnlyList<BroughtVulnerability> brings) => brings.Select(BroughtWords).Aggregate(Clauses.Below);

    private static Words BroughtWords(BroughtVulnerability finding)
    {
        Words dependency = Words.Verbatim(finding.Dependency);
        Words version = Words.Verbatim(finding.Version);
        if (finding.Fixed is { } fix)
        {
            return ToolWindowWords.BringsVulnerableFixed(dependency, version, Words.Verbatim(fix));
        }
        Words told = ToolWindowWords.BringsVulnerable(dependency, version);
        return finding.VersionsRead ? Clauses.Apart(told, ToolWindowWords.NoFixOffered) : told;
    }

    /// <summary>The chosen package's warning that names each vulnerable dependency it brings in, and the version that fixes
    /// it where one is offered.</summary>
    private void ShowBrought(PackageRow row)
    {
        if (broughtIn is not { } said)
        {
            return;
        }
        said.Children.Clear();
        if (row.Brings.Count == 0)
        {
            said.IsVisible = false;
            return;
        }
        said.IsVisible = true;
        StackPanel text = new() { Spacing = Gaps.Tight };
        text.Children.Add(new WrappingWords { [ShownWords.TextProperty] = BroughtWords(row.Brings) });
        said.Children.Add(Warned("BroughtVulnerability", text));
    }

    /// <summary>The fix of a dependency this project gets through the chosen package, where the audit offers one.</summary>
    private static TransitiveFix? BroughtFix(BroughtVulnerability finding, string project)
    {
        foreach ((string path, TransitiveFix fix) in finding.ByProject)
        {
            if (PathNames.Same(path, project))
            {
                return fix;
            }
        }
        return null;
    }

    /// <summary>The buttons that reference a dependency the chosen package brings in, for one project. One such dependency
    /// keeps Fix; several name which.</summary>
    private List<Button> BroughtButtons(PackageRow row, ProjectModel project, bool ownFix)
    {
        List<(BroughtVulnerability Finding, TransitiveFix Fix)> fixes = [];
        foreach (BroughtVulnerability finding in row.Brings)
        {
            if (BroughtFix(finding, project.Path) is { } fix)
            {
                fixes.Add((finding, fix));
            }
        }
        bool central = CentralPackages.PropsOf(project) is not null;
        List<Button> buttons = [];
        foreach ((BroughtVulnerability finding, TransitiveFix fix) in fixes)
        {
            Words label = !ownFix && fixes.Count == 1 ? ToolWindowWords.FixPackage : ToolWindowWords.FixDependency(Words.Verbatim(finding.Dependency));
            buttons.Add(Action(label, putsIn: true, () => FixAsync(project, fix), BroughtFixTip(fix, central)));
        }
        return buttons;
    }

    /// <summary>What a project's Fix tells when it references a dependency the chosen package brings in.</summary>
    private static Words BroughtFixTip(TransitiveFix fix, bool central)
    {
        Words dependency = Words.Verbatim(fix.Id);
        Words version = Words.Verbatim(fix.Version);
        Words versions = Plural.Listed(Words.Names([.. fix.Fixes.Select(use => use.Version).Distinct(StringComparer.OrdinalIgnoreCase)]));
        Words by = Words.Verbatim(BroughtBy(fix.Fixes));
        Words frameworks = Words.Verbatim(string.Join(", ", fix.Frameworks));
        return (central, fix.Frameworks.Count > 0) switch
        {
            (true, true) => ToolWindowWords.FixBroughtCentralFor(dependency, version, frameworks, versions, by),
            (true, false) => ToolWindowWords.FixBroughtCentral(dependency, version, versions, by),
            (false, true) => ToolWindowWords.FixBroughtFor(dependency, version, frameworks, versions, by),
            _ => ToolWindowWords.FixBrought(dependency, version, versions, by),
        };
    }
}
