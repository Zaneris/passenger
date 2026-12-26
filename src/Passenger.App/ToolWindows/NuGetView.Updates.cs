using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Host;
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
        // Several updates are chosen together here alone, to install as one.
        list.SelectionMode = SelectionMode.Multiple;
        // Every row made: a panel making those in sight alone guesses at rows of several heights, and left the first above its top.
        list.ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel());
        Show(packages);
        Hold(null);
        IdeErrors.Observe(RefreshAsync());
    }

    /// <summary>Update All and Update Selected, each there only where it does what no other button shown does: for one update
    /// the chosen package's own are enough, and for every one Update All is.</summary>
    private void ShowUpdateButtons()
    {
        IReadOnlyList<PackageRow> every = showsUpdates ? ToUpdate : [];
        IReadOnlyList<PackageRow> chosen = [.. ChosenUpdates.Where(r => r.MovesTo is not null)];
        bar.ShowUpdateAll(PastDetails(every));
        updateSelected.IsVisible = chosen.Count < every.Count && PastDetails(chosen);
    }

    /// <summary>Whether updates take more than one press of the chosen package's own buttons: several packages, or one whose
    /// fixes go into several projects or beside its moves, or whose frameworks each move by themselves.</summary>
    private static bool PastDetails(IReadOnlyList<PackageRow> updates) =>
        updates.Count > 1 || (updates is [{ } one] && (one.Fixes.Count > 0 || one.Own.Count > 0) && one.Fixes.Count + one.Moves.Count + one.Own.Count(v => v.MovesTo is not null) > 1);

    /// <summary>Update in All Projects as it stands for the chosen package: there where it moves more than one project's line,
    /// as one line's own Update is that line's.</summary>
    private void ShowEverywhere(Button button, PackageRow row)
    {
        button.IsVisible = ChosenVersion is { Length: > 0 } version && Once(row, Behind(row, version)).Count > 1;
        ToolButtons.Grey(button, UpdateEverywhereWhyNot, EverywhereTip(row));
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
            Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive = await folder.TransitiveAsync();
            CentralStandings central = await folder.CentralAsync(installed, transitive);
            cancel.Token.ThrowIfCancellationRequested();
            string[] asked = [.. installed.Keys.Concat(central.Pinned.Keys).Concat(central.Unreferenced.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
            IPackageFeed feed = Feed;
            List<PackageRow> found = [];
            List<Words> problems = [];
            Dictionary<string, FeedVersions> read = new(StringComparer.OrdinalIgnoreCase);
            int checkedCount = 0;
            foreach (string[] batch in asked.Chunk(4))
            {
                (PackageRow? Row, List<Words> Problems)[] answers = await Task.WhenAll(batch.Select(async id =>
                {
                    Dictionary<string, IReadOnlyList<InstalledVersion>> at = Movable(id, installed.GetValueOrDefault(id), central);
                    List<Words> failed = [];
                    if (await VersionsAsync(id, feed, read, failed, cancel.Token) is not { } answer)
                    {
                        return ((PackageRow?)null, failed);
                    }
                    if (at.Values.SelectMany(v => v).Any(v => v.Version is null))
                    {
                        failed.Add(ToolWindowWords.InstalledVersionUnknown(Words.Verbatim(id)));
                    }
                    if (answer.Versions.Count == 0)
                    {
                        failed.Add(ToolWindowWords.NoVersionsFrom(Words.Verbatim(id), Words.Verbatim(feed.Name)));
                    }
                    IReadOnlyList<FrameworkVersion> own = FrameworkVersions.Moving(FrameworkVersions.Of(folder.Projects, id), answer.Offered(Previews));
                    at = own.Count > 0 ? FrameworkVersions.Rest(at, own) : at;
                    Dictionary<string, string> moves = Moves(answer.Offered(Previews), at);
                    Words? held = Held(answer, at, path => Alone(id, central).FirstOrDefault(p => PathNames.Same(p.Project, path)) is { } place ? Path.GetFileName(place.File) : NameOf(path));
                    if (own.FirstOrDefault(v => v.Scope == CentralScope.Apart) is { } apart)
                    {
                        Words left = ToolWindowWords.LeftAsConditioned(Words.Verbatim(Path.GetFileName(apart.File)));
                        held = held is null ? left : Clauses.Then(held, left);
                    }
                    return (moves.Count > 0 || held is not null || own.Any(v => v.MovesTo is not null)
                        ? UpdateRow(id, installed.GetValueOrDefault(id) ?? [], [.. at.Values.SelectMany(v => v)]) with
                        {
                            UpdateVersion = moves.Values.Concat(own.Select(v => v.MovesTo).OfType<string>()).Max(VersionOrder.Instance),
                            Moves = moves,
                            Own = own,
                            HeldBack = held,
                        }
                        : (PackageRow?)null, failed);
                }));
                cancel.Token.ThrowIfCancellationRequested();
                found.AddRange(answers.Select(a => a.Row).OfType<PackageRow>());
                problems.AddRange(answers.SelectMany(a => a.Problems));
                checkedCount += batch.Length;
                Tell(ToolWindowWords.CheckingProgress(checkedCount, asked.Length));
            }
            VulnerabilityData known = await folder.VulnerabilitiesAsync();
            cancel.Token.ThrowIfCancellationRequested();
            int updates = found.Count(r => r.UpdateVersion is not null);
            found = [.. found.Select(r => Listing(Standing(Brought(r, transitive), central), read[r.Id]))];
            int fixes = await FixesAsync(found, installed, transitive, central, known, feed, read, problems, cancel.Token);
            found = WithBrought(found, installed, transitive, known, await OfferedAsync(installed, transitive, known, read, problems, cancel.Token), read);
            updateRows = Marked([.. found.OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase)], known);
            updatesChecked = (asked.Length, problems.Count > 0);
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

    /// <summary>A row for a package the projects reference or a central version alone moves: every version there is of it
    /// (<paramref name="versions"/>, else its references'), each once, and whether one of them is said by nothing.</summary>
    private static PackageRow UpdateRow(string id, Dictionary<string, IReadOnlyList<InstalledVersion>> byProject, IReadOnlyList<InstalledVersion>? versions = null)
    {
        IReadOnlyList<InstalledVersion> at = versions ?? [.. byProject.Values.SelectMany(v => v)];
        return new PackageRow(id, string.Join(PackageRow.Between, at.Select(v => v.Shown).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)), string.Empty, string.Empty, 0, byProject)
        {
            VersionUnknown = at.Any(v => v.Shown is null),
        };
    }

    /// <summary>Whether prereleases are offered wherever a package stands (Prerelease); without it what is installed decides
    /// (<see cref="OfferedVersions"/>).</summary>
    private bool Previews => prerelease.IsChecked == true;

    /// <summary>A row with the versions the feeds gave of its package, those its projects are offered listed to pick from.</summary>
    private PackageRow Listing(PackageRow row, FeedVersions answer) => row with
    {
        AvailableVersions = new OfferedVersions(answer.Versions, Previews).Listed(row.Had),
        TooNew = answer.TooNew,
    };

    /// <summary>By project, the version to choose of those <paramref name="offered"/> it (<see cref="OfferedVersions.Newest"/>),
    /// where that raises one of its references: what the Updates tab moves each to.</summary>
    private static Dictionary<string, string> Moves(OfferedVersions offered, IReadOnlyDictionary<string, IReadOnlyList<InstalledVersion>> byProject)
    {
        Dictionary<string, string> moves = new(PathNames.Comparer);
        foreach ((string path, IReadOnlyList<InstalledVersion> at) in byProject)
        {
            if (offered.Newest(at) is { } taken && at.Any(v => v.Version is { } now && VersionOrder.Instance.Compare(taken, now) > 0))
            {
                moves[path] = taken;
            }
        }
        return moves;
    }

    /// <summary>Why a version newer than a project has is offered to none: the newest too new for the feeds' minimum publish
    /// age ("2.0.0 was published 2 hours ago, within nuget.org's minimum publish age of 72 hours"), and the newest of the rest
    /// a range keeps out (<see cref="HeldBack"/>), each project's among those it is offered; null where neither is.</summary>
    private Words? Held(FeedVersions answer, IReadOnlyDictionary<string, IReadOnlyList<InstalledVersion>> byProject, Func<string, string> named)
    {
        OfferedVersions every = new(answer.Versions, Previews);
        string? young = byProject.Values.SelectMany(at => every.For(at).Where(v => answer.TooNew.ContainsKey(v)
            && at.Any(r => r.Version is { } now && VersionOrder.Instance.Compare(v, now) > 0))).Max(VersionOrder.Instance);
        Words[] said = [.. ((Words?[])[young is null ? null : NuGetWords.HeldBackVersion(Words.Verbatim(young), answer.TooNew[young]),
            HeldBack(answer.Offered(Previews), byProject, named)]).OfType<Words>()];
        return said.Length == 0 ? null : said.Aggregate(Clauses.Then);
    }

    /// <summary>Why the first version offered a project is not taken there, where its range or floating version keeps it out
    /// though it is newer than what the project has ("15.0.0 is outside [14.0.0] in Api"), each <paramref name="named"/> by
    /// its path; null where none does.</summary>
    private static Words? HeldBack(OfferedVersions offered, IReadOnlyDictionary<string, IReadOnlyList<InstalledVersion>> byProject, Func<string, string> named)
    {
        (string Newest, string Range, string Project)[] held = [.. byProject
            .SelectMany(p => offered.For(p.Value).Take(1).SelectMany(newest => p.Value
                .Where(v => v.Version is { } now && VersionOrder.Instance.Compare(newest, now) > 0 && !v.Takes(newest))
                .Select(v => (Newest: newest, Range: v.Given ?? string.Empty, Project: named(p.Key)))))
            .Distinct().OrderBy(h => h.Range, StringComparer.Ordinal).ThenBy(h => h.Project, StringComparer.Ordinal)];
        Words[] said = [.. held.GroupBy(h => h.Newest, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Key, VersionOrder.Instance)
            .Select(g => ToolWindowWords.OutsideRanges(Words.Verbatim(g.Key), Plural.Listed([.. g.Select(h => ToolWindowWords.GivenIn(Words.Verbatim(h.Range), Words.Verbatim(h.Project)))])))];
        return said.Length == 0 ? null : said.Aggregate(Clauses.Then);
    }

    /// <summary>The Updates tab's fixes of vulnerable versions projects get only through others, beside the updates: each
    /// package with such a use has its fix per project (<see cref="TransitiveFix.Of"/>) among the feeds' versions, on its
    /// row of updates where it has one, else on a row of its own; how many projects' uses are fixed.</summary>
    private async Task<int> FixesAsync(List<PackageRow> found, Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive, CentralStandings central, VulnerabilityData known, IPackageFeed feed,
        Dictionary<string, FeedVersions> read, List<Words> problems, CancellationToken cancel)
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
            if (await VersionsAsync(id, feed, read, problems, cancel) is not { } answer)
            {
                continue;
            }
            Dictionary<string, TransitiveFix> each = new(PathNames.Comparer);
            foreach ((string path, IReadOnlyList<TransitiveUse> uses) in row.Transitive)
            {
                // Pinned, it is fixed by its row's update, which moves its central version.
                if (central.Pinned.GetValueOrDefault(id)?.ContainsKey(path) != true && model.Projects.FirstOrDefault(p => PathNames.Same(p.Path, path)) is { } project
                    && TransitiveFix.Of(id, uses, at.GetValueOrDefault(path) ?? [], project.TargetFrameworks, known, answer.Offered(Previews)) is { } fix)
                {
                    each[path] = fix;
                }
            }
            if (each.Count == 0)
            {
                continue;
            }
            fixes += each.Count;
            int i = found.IndexOf(row);
            PackageRow fixing = Listing(row, answer) with
            {
                Version = row.Version.Length > 0 ? row.Version
                    : string.Join(PackageRow.Between, each.Values.SelectMany(f => f.Fixes).Select(u => u.Version).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, VersionOrder.Instance)),
                Fixes = each,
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
        [.. rows.SelectMany(r => Once(r, r.Moves.Keys.Where(UpdatesIn)).GroupBy(path => r.Moves[path], StringComparer.OrdinalIgnoreCase)
                .Select(g => new PackageUpdate(r.Id, g.Key, [.. g]))),
            .. rows.SelectMany(r => r.Own.Where(v => v.MovesTo is not null).Select(v => (Version: v, At: v.Uses.FirstOrDefault(u => UpdatesIn(u.Project))))
                .Where(v => v.At.Project is not null).Select(v => new PackageUpdate(r.Id, v.Version.MovesTo!, [v.At.Project]) { Within = v.Version.Frameworks })),
            .. rows.SelectMany(r => r.Fixes.Where(f => UpdatesIn(f.Key)).Select(f => new PackageUpdate(r.Id, f.Value.Version, [f.Key]) { Frameworks = f.Value.Frameworks }))];

    /// <summary>Why the chosen package can't be moved to the chosen version in every project referencing an older one
    /// (<see cref="UpdateEverywhereAsync"/>); null where it can.</summary>
    public Words? UpdateEverywhereWhyNot =>
        model.IsBusy || updatingMany ? Refusals.PackageChangeUnderWay
        : Selected is not { } row ? Refusals.NoPackageChosen
        : !row.IsInstalled && row.Pinned.Count == 0 ? Refusals.ReferencedByNoProject(row.Id)
        : ChosenVersion is not { Length: > 0 } version ? Refusals.NoVersionChosen(row.Id)
        : row.Own.Count > 0 && FrameworkVersions.Rest(row.Installed, row.Own).Count == 0 ? ToolWindowWords.UpdatedByFramework(Words.Verbatim(row.Id))
        : Behind(row, version).Count == 0 ? KeptStable(row, version) ?? Refusals.UpdatedEverywhere(row.Id, version)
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
        await UpdateAsync([new PackageUpdate(row.Id, version, Once(row, Behind(row, version)))], new UpdateRun(ToolWindowWords.UpdateEverywhereName(Words.Verbatim(row.Id), Words.Verbatim(version)),
            ToolWindowWords.UpdatingEverywhere(Words.Verbatim(row.Id), Words.Verbatim(version)), AppActions.NuGetUpdateEverywhere));
    }

    /// <summary>The projects referencing a package, or pinned to its central version, that a version would move up in some
    /// framework, those it would also move down in among them (which the run passes over, saying so).</summary>
    private IReadOnlyList<string> Behind(PackageRow row, string version) => Raised(row, at => MoveTo(version, at));

    /// <summary>The projects whose versions of a package a move raises, in their order.</summary>
    private static IReadOnlyList<string> Raised(PackageRow row, Func<IReadOnlyList<InstalledVersion>, PackageMove> move) =>
        [.. (row.Own.Count > 0 ? FrameworkVersions.Rest(row.Installed, row.Own) : row.Installed).Select(p => (p.Key, At: p.Value)).Concat(row.Pinned.Select(p => (p.Key, At: (IReadOnlyList<InstalledVersion>)[p.Value.At])))
            .Where(p => move(p.At) is PackageMove.Update or PackageMove.UpdateAndDowngrade).Select(p => p.Key)
            .Order(PathNames.Comparer)];

    /// <summary>The projects with a stable version a prerelease chosen for others would raise, left on stable versions.</summary>
    private string[] OnStable(PackageRow row, string version) =>
        [.. Raised(row, at => InstalledVersion.Move(version, at)).Except(Behind(row, version), PathNames.Comparer)];

    /// <summary>That projects stay on stable versions (<see cref="OnStable"/>) while Prerelease is off; null where none does.</summary>
    private Words? KeptStable(PackageRow row, string version) => OnStable(row, version) is { Length: > 0 } kept
        ? ToolWindowWords.KeptStable(kept.Length, Plural.Listed(Named(kept)), ToolWindowWords.Prerelease) : null;

    /// <summary>What Update in All Projects tells on hover: the projects it moves, and those it leaves as they are.</summary>
    private Words? EverywhereTip(PackageRow row)
    {
        if (ChosenVersion is not { Length: > 0 } version)
        {
            return null;
        }
        IReadOnlyList<string> behind = Behind(row, version);
        string[] kept = [.. row.Installed.Keys.Concat(row.Pinned.Keys).Except(behind, PathNames.Comparer).Except(OnStable(row, version), PathNames.Comparer)];
        if (behind.Count == 0)
        {
            return null;
        }
        return ((Words?[])[ToolWindowWords.MovesPackageIn(Words.Verbatim(row.Id), Words.Verbatim(version), Plural.Listed(Named(behind))),
            kept.Length > 0 ? ToolWindowWords.KeptNewer(kept.Length, Plural.Listed(Named(kept))) : null, KeptStable(row, version)]).OfType<Words>().Aggregate(Clauses.Then);
    }

    /// <summary>Projects by their names as the window lists them, in their names' order.</summary>
    private IReadOnlyList<Words> Named(IEnumerable<string> projects) => Words.Names(projects.Select(NameOf).Order(StringComparer.OrdinalIgnoreCase));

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
