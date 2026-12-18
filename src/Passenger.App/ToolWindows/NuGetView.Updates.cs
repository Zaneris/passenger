using Avalonia.Controls;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.App.ToolWindows;

public sealed partial class NuGetView
{
    private readonly Button updateAll;
    private readonly Button updateSelected;
    private bool showsUpdates;
    private bool checkingUpdates;
    /// <summary>Whether a run of updates (<see cref="UpdateAsync"/>) is under way, whose changes' own ends say nothing.</summary>
    private bool updatingMany;
    private IReadOnlyList<PackageRow> updateRows = [];

    /// <summary>What the Updates tab's last check came to: how many packages it asked of, and whether a feed or package
    /// left it incomplete, so its empty list never says every package is current where none is, or that is unknown.</summary>
    private (int Packages, bool Incomplete) updatesChecked;

    public bool ShowsUpdates => showsUpdates;

    public bool CanUpdateAll => showsUpdates && !checkingUpdates && !updatingMany && !model.IsBusy && ToUpdate.Count > 0;

    public Words? UpdateAllWhyNot => CanUpdateAll ? null
        : UpdatesWhyNot ?? (updateRows.Any(r => r.MovesTo is not null) ? ToolWindowWords.FiltersLeaveNoUpdate : ToolWindowWords.NoUpdatesAvailable);

    /// <summary>Why the Updates tab's rows can't be updated now: a package change under way, the tab not shown, or its
    /// check still running; null where they can.</summary>
    private Words? UpdatesWhyNot => model.IsBusy || updatingMany ? Refusals.PackageChangeUnderWay
        : checkingUpdates ? ToolWindowWords.CheckingUpdatesWhy : !showsUpdates ? Refusals.UpdatesNotShown : null;

    /// <summary>The rows whose updates and fixes Update All makes: those the Sort and Filter leave, the search's words
    /// hiding none.</summary>
    private IReadOnlyList<PackageRow> ToUpdate => [.. Filtered(updateRows).Where(r => r.MovesTo is not null)];

    /// <summary>Whether the Updates tab's runs move a project's references: every project's, else the one Used By names alone.</summary>
    private bool UpdatesIn(string project) => usedBy is null || PathNames.Same(usedBy, project);

    /// <summary>The updates chosen in the Updates tab, in the list's order; none in another tab.</summary>
    public IReadOnlyList<PackageRow> ChosenUpdates => showsUpdates && list.SelectedItems is { } chosen ? [.. rows.Where(chosen.Contains)] : [];

    /// <summary>Why Update Selected can't run: as <see cref="UpdatesWhyNot"/> says, or no update chosen; null where it can.</summary>
    public Words? UpdateSelectedWhyNot => UpdatesWhyNot ?? (ChosenUpdates.Count == 0 ? Refusals.NoUpdateChosen : null);

    public void ShowUpdates()
    {
        showsUpdates = true;
        picked = null;
        updateAll.IsVisible = true;
        updateSelected.IsVisible = true;
        // Several updates are chosen together here alone, to install as one.
        list.SelectionMode = SelectionMode.Multiple;
        Show(packages);
        Hold(null);
        IdeErrors.Observe(RefreshAsync());
    }

    private Task SearchAsync()
    {
        if (!showsUpdates)
        {
            return RefreshAsync();
        }
        FilterUpdates();
        return Task.CompletedTask;
    }

    private void FilterUpdates(string? chosen = null)
    {
        string query = Query.Trim();
        List([.. updateRows.Where(r => r.Id.Contains(query, StringComparison.OrdinalIgnoreCase))], chosen ?? Selected?.Id);
    }

    private async Task CheckUpdatesAsync(CancellationTokenSource cancel, string? chosen)
    {
        FolderPackages folder = model;
        Task deprecating = Task.CompletedTask;
        checkingUpdates = true;
        updateRows = [];
        List([], null);
        EnableActions();
        Tell(ToolWindowWords.CheckingForUpdates);
        try
        {
            Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed = await folder.InstalledAsync();
            cancel.Token.ThrowIfCancellationRequested();
            IPackageFeed feed = Feed;
            bool preview = prerelease.IsChecked == true;
            List<PackageRow> found = [];
            List<Words> problems = [];
            int checkedCount = 0;
            foreach (KeyValuePair<string, Dictionary<string, IReadOnlyList<InstalledVersion>>>[] batch in installed.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Chunk(4))
            {
                (PackageRow? Row, IReadOnlyList<Words> Problems)[] answers = await Task.WhenAll(batch.Select(async package =>
                {
                    try
                    {
                        FeedVersions answer = await feed.VersionsEachAsync(package.Key, preview, cancel.Token);
                        List<Words> failed = [.. answer.Failed.Select(f => ToolWindowWords.FeedPackageProblem(Words.Verbatim(package.Key), Words.Verbatim(f.Feed), f.Problem))];
                        InstalledVersion[] at = [.. package.Value.Values.SelectMany(v => v)];
                        if (at.Any(v => v.Version is null))
                        {
                            failed.Add(ToolWindowWords.InstalledVersionUnknown(Words.Verbatim(package.Key)));
                        }
                        if (answer.Versions.Count == 0)
                        {
                            failed.Add(ToolWindowWords.NoVersionsFrom(Words.Verbatim(package.Key), Words.Verbatim(feed.Name)));
                        }
                        RememberOffered(package.Key, preview, answer.Versions, answer.TooNew);
                        Dictionary<string, string> moves = Moves(answer.Chosen, package.Value);
                        Words? held = Held(answer, package.Value);
                        PackageRow? row = moves.Count > 0 || held is not null
                            ? new PackageRow(package.Key, string.Join(", ", at.Select(v => v.Shown).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)),
                                string.Empty, string.Empty, 0, package.Value)
                            {
                                VersionUnknown = at.Any(v => v.Shown is null),
                                UpdateVersion = moves.Values.Max(VersionOrder.Instance),
                                Moves = moves,
                                HeldBack = held,
                                TooNew = answer.TooNew,
                                AvailableVersions = answer.Versions,
                            }
                            : null;
                        return (row, (IReadOnlyList<Words>)failed);
                    }
                    catch (Exception failed) when (!cancel.IsCancellationRequested && FeedSet.IsFeedFailure(failed))
                    {
                        return ((PackageRow?)null, (IReadOnlyList<Words>)[ToolWindowWords.PackageProblem(Words.Verbatim(package.Key), RefusedException.Of(failed))]);
                    }
                }));
                cancel.Token.ThrowIfCancellationRequested();
                found.AddRange(answers.Select(a => a.Row).OfType<PackageRow>());
                problems.AddRange(answers.SelectMany(a => a.Problems));
                checkedCount += batch.Length;
                Tell(ToolWindowWords.CheckingProgress(checkedCount, installed.Count));
            }
            Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive = await folder.TransitiveAsync();
            VulnerabilityData known = await folder.VulnerabilitiesAsync();
            cancel.Token.ThrowIfCancellationRequested();
            int updates = found.Count(r => r.UpdateVersion is not null);
            found = [.. found.Select(r => Brought(r, transitive))];
            found = [.. await WithBringsAsync(found, transitive, installed, known, addParents: true, problems, cancel.Token)];
            cancel.Token.ThrowIfCancellationRequested();
            int fixes = await FixesAsync(found, installed, transitive, known, feed, preview, problems, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            updateRows = Marked([.. found.OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase)], known);
            updatesChecked = (installed.Count, problems.Count > 0);
            FilterUpdates(chosen);
            Words? result = problems.Count == 0 && updates == 0 && fixes == 0 ? ToolWindowWords.NoUpdatesFound
                : ((Words?[])[updates > 0 || fixes == 0 ? ToolWindowWords.UpdatesFound(updates) : null, fixes > 0 ? ToolWindowWords.FixesFound(fixes) : null])
                    .OfType<Words>().Aggregate(Clauses.Beside);
            if (problems.Count > 0)
            {
                result = Clauses.Then(result, ToolWindowWords.CheckIncomplete(problems.Distinct().Aggregate(Clauses.Then)));
            }
            Tell(result);
            deprecating = DeprecatedAsync(updateRows, cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // The next view owns its results.
        }
        finally
        {
            if (asking == cancel)
            {
                checkingUpdates = false;
                SayEmpty();
                EnableActions();
            }
        }
        await deprecating;
    }

    /// <summary>By project, the newest of a package's versions (newest first) that every framework's reference of it takes,
    /// where that raises one of them: what the Updates tab moves each to.</summary>
    private static Dictionary<string, string> Moves(IReadOnlyList<string> newestFirst, IReadOnlyDictionary<string, IReadOnlyList<InstalledVersion>> byProject)
    {
        Dictionary<string, string> moves = new(PathNames.Comparer);
        foreach ((string path, IReadOnlyList<InstalledVersion> at) in byProject)
        {
            if (InstalledVersion.Newest(newestFirst, at) is { } taken && at.Any(v => v.Version is { } now && VersionOrder.Instance.Compare(taken, now) > 0))
            {
                moves[path] = taken;
            }
        }
        return moves;
    }

    /// <summary>Why a version newer than a project has is offered to none: the newest too new for the feeds' minimum publish
    /// age ("2.0.0 was published 2 hours ago, within nuget.org's minimum publish age of 72 hours"), and the newest of the rest
    /// a range keeps out (<see cref="HeldBack"/>); null where neither is.</summary>
    private Words? Held(FeedVersions answer, IReadOnlyDictionary<string, IReadOnlyList<InstalledVersion>> byProject)
    {
        string? young = answer.Versions.FirstOrDefault(v => answer.TooNew.ContainsKey(v)
            && byProject.Values.Any(at => at.Any(r => r.Version is { } now && VersionOrder.Instance.Compare(v, now) > 0)));
        Words[] said = [.. ((Words?[])[young is null ? null : NuGetWords.HeldBackVersion(Words.Verbatim(young), answer.TooNew[young]),
            answer.Chosen.FirstOrDefault() is { } newest ? HeldBack(newest, byProject) : null]).OfType<Words>()];
        return said.Length == 0 ? null : said.Aggregate(Clauses.Then);
    }

    /// <summary>Why the newest version is offered to no project whose range or floating version keeps it out though it is
    /// newer than what the project has ("15.0.0 is outside [14.0.0] in Api"); null where none does.</summary>
    private Words? HeldBack(string newest, IReadOnlyDictionary<string, IReadOnlyList<InstalledVersion>> byProject)
    {
        (string Range, string Project)[] held = [.. byProject
            .SelectMany(p => p.Value.Where(v => v.Version is { } now && VersionOrder.Instance.Compare(newest, now) > 0 && !v.Takes(newest))
                .Select(v => (Range: v.Given ?? string.Empty, Project: NameOf(p.Key))))
            .Distinct().OrderBy(h => h.Range, StringComparer.Ordinal).ThenBy(h => h.Project, StringComparer.Ordinal)];
        return held.Length == 0 ? null
            : ToolWindowWords.OutsideRanges(Words.Verbatim(newest), Plural.Listed([.. held.Select(h => ToolWindowWords.GivenIn(Words.Verbatim(h.Range), Words.Verbatim(h.Project)))]));
    }

    /// <summary>The Updates tab's fixes of vulnerable versions projects get only through others, beside the updates: each
    /// package with such a use has its fix per project (<see cref="TransitiveFix.Of"/>) among the feeds' versions, on its
    /// row of updates where it has one, else on a row of its own; how many projects' uses are fixed.</summary>
    private async Task<int> FixesAsync(List<PackageRow> found, Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive, VulnerabilityData known, IPackageFeed feed, bool preview, List<Words> problems,
        CancellationToken cancel)
    {
        int fixes = 0;
        foreach (string id in transitive.Keys.Order(StringComparer.OrdinalIgnoreCase))
        {
            Dictionary<string, IReadOnlyList<InstalledVersion>> at = installed.GetValueOrDefault(id) ?? [];
            PackageRow row = found.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                ?? Brought(new PackageRow(id, string.Empty, string.Empty, string.Empty, 0, at), transitive);
            if (!row.Transitive.Values.SelectMany(u => u).Any(u => known.Of(id, u.Version).Count > 0))
            {
                continue;
            }
            IReadOnlyList<string> offered = row.AvailableVersions;
            IReadOnlyDictionary<string, Words> tooNew = row.TooNew;
            if (offered.Count == 0)
            {
                (IReadOnlyList<string> Versions, IReadOnlyDictionary<string, Words> TooNew)? read = await OfferedAsync(id, preview, feed, problems, cancel);
                if (cancel.IsCancellationRequested || read is null)
                {
                    continue;
                }
                offered = read.Value.Versions;
                tooNew = read.Value.TooNew;
            }
            else
            {
                RememberOffered(id, preview, offered, tooNew);
            }
            int i = found.IndexOf(row);
            Dictionary<string, TransitiveFix> each = new(PathNames.Comparer);
            foreach ((string path, IReadOnlyList<TransitiveUse> uses) in row.Transitive)
            {
                if (model.Projects.FirstOrDefault(p => PathNames.Same(p.Path, path)) is { } project
                    && TransitiveFix.Of(id, uses, at.GetValueOrDefault(path) ?? [], project.TargetFrameworks, known, [.. offered.Where(v => !tooNew.ContainsKey(v))]) is { } fix)
                {
                    each[path] = fix;
                }
            }
            if (each.Count == 0)
            {
                if (i < 0 && row.Transitive.Count > 0)
                {
                    string version = string.Join(", ", row.Transitive.Values.SelectMany(u => u).Select(u => u.Version).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, VersionOrder.Instance));
                    found.Add(row with { Version = row.Version.Length > 0 ? row.Version : version, AvailableVersions = offered, TooNew = tooNew });
                }
                continue;
            }
            fixes += each.Count;
            PackageRow fixing = row with
            {
                Version = row.Version.Length > 0 ? row.Version
                    : string.Join(", ", each.Values.SelectMany(f => f.Fixes).Select(u => u.Version).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, VersionOrder.Instance)),
                Fixes = each,
                AvailableVersions = offered,
                TooNew = tooNew,
            };
            if (i >= 0)
            {
                found[i] = fixing;
            }
            else
            {
                found.Add(fixing);
            }
        }
        return fixes;
    }

    public async Task UpdateAllAsync()
    {
        if (!CanUpdateAll)
        {
            Hold(UpdateAllWhyNot);
            return;
        }
        await UpdateAsync(Targets(ToUpdate), UpdateRun.All);
    }

    /// <summary>Update Selected: the updates chosen in the Updates tab, each in every project its row moves, and their
    /// fixes, as one command of Undo; every update not chosen left as it is.</summary>
    public async Task UpdateSelectedAsync()
    {
        if (UpdateSelectedWhyNot is { } why)
        {
            Hold(why);
            return;
        }
        IReadOnlyList<PackageRow> chosen = ChosenUpdates;
        Words named = ChosenNamed(chosen);
        await UpdateAsync(Targets(chosen), new UpdateRun(ToolWindowWords.UpdateNamed(named), ToolWindowWords.UpdatingNamed(named), AppActions.NuGetUpdateSelected));
    }

    /// <summary>The updates chosen, by their packages' ids where they are few, else counted.</summary>
    private static Words ChosenNamed(IReadOnlyList<PackageRow> chosen) =>
        chosen.Count is > 0 and <= 3 ? Plural.Listed(Words.Names(chosen.Select(r => r.Id))) : ToolWindowWords.NuGetPackagesCount(chosen.Count);

    /// <summary>What Update Selected tells on hover while it can run: the packages it updates.</summary>
    private Words SelectedTip() => ToolWindowWords.UpdateSelectedTip(ChosenNamed(ChosenUpdates));

    /// <summary>The Updates tab's rows as a run's moves, in every project or the one Used By names: each row's update in the
    /// projects it moves, each to the newest version its references take, and its fixes.</summary>
    private PackageUpdate[] Targets(IReadOnlyList<PackageRow> rows) =>
        [.. rows.SelectMany(r => r.Moves.Where(m => UpdatesIn(m.Key)).GroupBy(m => m.Value, StringComparer.OrdinalIgnoreCase)
                .Select(g => new PackageUpdate(r.Id, g.Key, [.. g.Select(m => m.Key)]))),
            .. rows.SelectMany(r => r.Fixes.Where(f => UpdatesIn(f.Key)).Select(f => new PackageUpdate(r.Id, f.Value.Version, [f.Key]) { Frameworks = f.Value.Frameworks }))];

    /// <summary>Why the chosen package can't be moved to the chosen version in every project referencing an older one
    /// (<see cref="UpdateEverywhereAsync"/>); null where it can.</summary>
    public Words? UpdateEverywhereWhyNot =>
        model.IsBusy || updatingMany ? Refusals.PackageChangeUnderWay
        : Selected is not { } row ? Refusals.NoPackageChosen
        : !row.IsInstalled ? Refusals.ReferencedByNoProject(row.Id)
        : ChosenVersion is not { Length: > 0 } version ? Refusals.NoVersionChosen(row.Id)
        : Behind(row, version).Count == 0 ? Refusals.UpdatedEverywhere(row.Id, version)
        : model.IsAuditing ? Refusals.VulnerabilitiesUnread
        : null;

    /// <summary>Update in All Projects: the chosen package moved to the chosen version in every project referencing an
    /// older one, each as its own Update moves it (a pin kept a pin, a central version where the evaluation keeps it), as
    /// one command of Undo; every other package left as it is. A project one of whose frameworks has a newer version is
    /// left too, saying so, as an update never takes a framework down.</summary>
    public async Task UpdateEverywhereAsync()
    {
        if (UpdateEverywhereWhyNot is { } why)
        {
            Hold(why);
            return;
        }
        PackageRow row = Selected!;
        string version = ChosenVersion!;
        await UpdateAsync([new PackageUpdate(row.Id, version, Behind(row, version))], new UpdateRun(ToolWindowWords.UpdateEverywhereName(Words.Verbatim(row.Id), Words.Verbatim(version)),
            ToolWindowWords.UpdatingEverywhere(Words.Verbatim(row.Id), Words.Verbatim(version)), AppActions.NuGetUpdateEverywhere));
    }

    /// <summary>The projects referencing a package that a version would move up in some framework, those it would also move
    /// down in among them (which the run passes over, saying so).</summary>
    private static IReadOnlyList<string> Behind(PackageRow row, string version) =>
        [.. row.Installed.Where(p => InstalledVersion.Move(version, p.Value) is PackageMove.Update or PackageMove.UpdateAndDowngrade).Select(p => p.Key)
            .Order(PathNames.Comparer)];

    /// <summary>What Update in All Projects tells on hover: the projects it moves, and those it leaves as they are.</summary>
    private Words? EverywhereTip(PackageRow row)
    {
        if (ChosenVersion is not { Length: > 0 } version)
        {
            return null;
        }
        IReadOnlyList<string> behind = Behind(row, version);
        string[] moved = [.. behind.Select(NameOf).Order(StringComparer.OrdinalIgnoreCase)];
        string[] kept = [.. row.Installed.Keys.Where(p => !behind.Contains(p, PathNames.Comparer)).Select(NameOf).Order(StringComparer.OrdinalIgnoreCase)];
        if (moved.Length == 0)
        {
            return null;
        }
        Words moves = ToolWindowWords.MovesPackageIn(Words.Verbatim(row.Id), Words.Verbatim(version), Plural.Listed(Words.Names(moved)));
        return kept.Length > 0 ? Clauses.Then(moves, ToolWindowWords.KeptNewer(kept.Length, Plural.Listed(Words.Names(kept)))) : moves;
    }

    /// <summary>A project's name by its path, as the window lists it.</summary>
    private string NameOf(string project) => model.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project))?.Name ?? Path.GetFileNameWithoutExtension(project);

    /// <summary>A run of updates as one command of Undo, the window's actions greyed until it ends, its words held in the
    /// status after, and the list read again.</summary>
    private async Task UpdateAsync(IReadOnlyList<PackageUpdate> targets, UpdateRun run)
    {
        FolderPackages folder = model;
        updatingMany = true;
        EnableActions();
        try
        {
            PackageUpdateResult result = await folder.UpdateAsync(targets, BeforeInstall, run);
            if (model == folder)
            {
                Hold(result.Message);
            }
        }
        finally
        {
            updatingMany = false;
            await RefreshAsync();
            EnableActions();
        }
    }
}
