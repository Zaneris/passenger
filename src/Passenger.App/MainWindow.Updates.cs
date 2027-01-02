using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Passenger.App.Settings;
using Passenger.App.Updates;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;

namespace Passenger.App;

/// <summary>The check for updates, and the update: the person's window asks for the latest release as it starts and a
/// day after each answer by the wall clock (after a check that failed, soon and then hourly) while Check for updates is on. A copy its
/// installer, disk image or archive put in place downloads a newer one in the background, saying so in the status bar,
/// checks it, offers Restart to Update and installs it as Passenger ends (or says the command that installs it); any
/// other copy says once per version that one is out, linking this system's download, or the release's page with what
/// updates a portable copy or a package manager's. Help, Check for Updates asks when a person wants. The window watching
/// does it all once for the process, and every window shows its notice and offers Restart to Update, one opened later
/// too. Every answer is logged; only one a person asked for, or a download that did not land, is said. A release past a
/// security release this version lacks (<see cref="ReleaseNotes.SecurityOf"/>) is a security update in the notice, in the
/// warning colour, saying what it fixes, and the status bar says so once, offering a restart when it is ready.</summary>
public partial class MainWindow
{
    /// <summary>The words when there is nothing newer.</summary>
    public static Words UpToDate => UpdatesWords.UpToDate;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromDays(1);

    /// <summary>Ends a check or download under way as the window closes, so a feed that never answers holds nothing after it.</summary>
    private readonly CancellationTokenSource updatesEnd = new();
    private DispatcherTimer? updateTimer;
    private bool watchesUpdates;

    /// <summary>The window's own check under way, or its last.</summary>
    private Task? ownCheck;

    /// <summary>When the last check was answered, by <see cref="UpdateClock"/>; null before any was, and after one that
    /// failed.</summary>
    private DateTimeOffset? answeredAt;

    /// <summary>The clock a day between checks is counted on: the wall clock, which goes on while the machine sleeps, where
    /// a timer's own time does not.</summary>
    public TimeProvider UpdateClock { get; init; } = TimeProvider.System;

    /// <summary>How often the window looks whether a check is due, in the time the machine is awake.</summary>
    public TimeSpan UpdateLook { get; init; } = TimeSpan.FromHours(1);

    /// <summary>How long after each failed check in a row the next is made: a slow or waking network's answer comes minutes
    /// later. After the last of them, one comes at each look (<see cref="UpdateLook"/>).</summary>
    public IReadOnlyList<TimeSpan> UpdateRetries { get; init; } = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    /// <summary>How many checks in a row failed.</summary>
    private int failedChecks;

    /// <summary>What Check for Updates was last told of a release, and in which window: said anew there as the release comes
    /// further, while it still stands (<see cref="FollowAsked"/>).</summary>
    private (MainWindow Asker, Words Said)? askedSaid;

    /// <summary>What was told of releases, for a window that keeps no state; the person's keeps it in the store.</summary>
    private UpdatesState toldHere = new();

    /// <summary>What the checks keep of GitHub's list of releases, for a window that keeps no state; the person's keeps it in
    /// the store.</summary>
    private GitHubListing? listingHere;

    /// <summary>The download under way, ended when the setting goes off or a newer release replaces it.</summary>
    private CancellationTokenSource? downloading;
    private LatestRelease? downloadingRelease;
    private Task? downloadTask;

    /// <summary>The release downloaded, checked and waiting to install, and whether the person chose to restart into it.</summary>
    private LatestRelease? readyRelease;
    private bool restartToUpdate;

    /// <summary>Restart to Update's work from its click until Passenger has closed or a window kept open gave it up, its
    /// stages said in the window it was asked in; null while none is under way.</summary>
    private Working? restarting;

    /// <summary>What the status bar's notice offers, which its click does.</summary>
    private UpdateNotice notice;

    /// <summary>What the watching window's notice says, which every window shows; null while it says nothing.</summary>
    private NoticeSaid? said;

    /// <summary>Where this window asks for the latest release: GitHub's, or the one PASSENGER_RELEASES names, unless
    /// one is given.</summary>
    public ReleaseFeed Releases { get; init; } = ReleaseFeed.Default;

    /// <summary>The version of this copy, which a release offered is newer than and whether it gets previews may follow.</summary>
    public string RunningVersion { get; init; } = Product.Version;

    /// <summary>How this copy installs a newer release, or null for one that only says it is out: every window but the
    /// person's own (App gives it this copy's, which the window after it takes as it closes), and theirs too when
    /// Passenger runs from anywhere its installer or disk image did not put it.</summary>
    public Updater? SelfUpdate
    {
        get => selfUpdate;
        init => selfUpdate = value;
    }

    private Updater? selfUpdate;

    /// <summary>What a copy that never installs a release itself says of a newer one, linking its page or its download, where
    /// it has no <see cref="SelfUpdate"/>: a portable copy's, a package manager's (<see cref="Updater.LeftElsewhere"/>), or a
    /// Mac copy's that would update itself once moved (<see cref="Updater.OfThisCopy"/>), which App gives the person's window
    /// and the window after it takes as it closes. Null for any other.</summary>
    public UpdatedElsewhere? UpdatesElsewhere
    {
        get => updatesElsewhere;
        init => updatesElsewhere = value;
    }

    private UpdatedElsewhere? updatesElsewhere;

    /// <summary>The newer release the status bar shows, its version and what its link opens, or null while it shows
    /// none.</summary>
    public LatestRelease? UpdateShown => UpdatesOwner.shownRelease;

    private LatestRelease? shownRelease;

    /// <summary>The release downloaded and checked, which installs as Passenger ends, or null.</summary>
    public LatestRelease? UpdateReady => UpdatesOwner.readyRelease;

    /// <summary>The command that installs the release downloaded and checked where this copy cannot install it itself,
    /// which the notice's click copies; or null.</summary>
    public string? UpdateByHand => UpdatesOwner.byHand;

    private string? byHand;

    /// <summary>The window that checks, downloads and installs for every window, whose notice each shows: the one
    /// watching for updates while it is open, else this one.</summary>
    private MainWindow UpdatesOwner => PassengerApp.UpdatesWatcher is { } watcher && watcher != this && watcher.IsVisible ? watcher : this;

    private void AddUpdates()
    {
        actions!.Add(new IdeAction(AppActions.CheckForUpdates, ActionTitles.CheckForUpdates, ActionGroups.Help,
            context => IdeErrors.Observe(CheckForUpdatesAskedAsync()))
        {
            Menus = OperatingSystem.IsMacOS() ? [] : [new MenuPlace("Help", 3, 1)],
        });
        actions.Add(new IdeAction(AppActions.RestartToUpdate, ActionTitles.RestartToUpdate, ActionGroups.Help, _ => RestartToUpdate())
        {
            WhyNot = context => AskedByAgent(context) ? Refusals.RestartIsThePersons
                : UpdatesOwner.restarting is { } under ? ActionWork.Busy(under)
                : UpdatesOwner.readyRelease is null ? Refusals.NoUpdateReady
                : null,
        });
        // The agents an install would cut off come and go: the notice says who, as the pointer comes to it.
        UpdateButton.PointerEntered += (_, _) =>
        {
            if (UpdatesOwner is { notice: UpdateNotice.Ready, readyRelease: { } ready } owner)
            {
                owner.ShowReady(ready);
            }
        };
        // A window opened while a release is said says it too.
        if (UpdatesOwner is { said: { } shown } watching && watching != this)
        {
            ShowNotice(shown);
        }
        Closed += (_, _) =>
        {
            updateTimer?.Stop();
            updatesEnd.Cancel();
            // With another window open, that one takes the watch over with its state, a download under way included (PassengerApp).
            if (!HandsOnUpdates())
            {
                downloading?.Cancel();
            }
            if (readyRelease is { } ready && !HandsOnUpdates())
            {
                IdeErrors.Write($"Updates: closing with Passenger {ready.Version} ready to install{(SystemEnd.Ending ? ", left for later as the system ends Passenger" : restartToUpdate ? ", to start it again" : string.Empty)}");
                // One that asks for a password, or any as the system ends Passenger, is not tried, so the next start must not say it failed.
                if (keepsSettings && !SystemEnd.Ending && (restartToUpdate || selfUpdate?.Asks is null))
                {
                    state!.Updates.Set(state.Updates.Value with { Installing = ready.Version });
                    state.Updates.Flush();
                }
            }
        };
    }

    /// <summary>The person's window asks for the latest release now and once a day after, while its setting is on; a
    /// headless window (a test's, an agent's, a screenshot's) asks only when Check for Updates is chosen. It says first
    /// how the update the last session installed went.</summary>
    public void WatchForUpdates()
    {
        PassengerApp.WatchUpdatesIn(this);
        watchesUpdates = true;
        SayInstalled();
        if (selfUpdate is { } tidying)
        {
            // Not held: removing a release replaced is the disk's work, which nothing drawn waits for.
            IdeErrors.Observe(BackgroundWork.Unheld(tidying.TidyAsync));
        }
        if (!settings.CheckForUpdates)
        {
            // Off: nothing left from a session it was on in installs.
            Discard();
        }
        WatchUpdates(settings.CheckForUpdates);
    }

    /// <summary>Whether the window closing hands its watch for updates to another window open, rather than installing
    /// what it made ready as Passenger ends: another stays open, as Passenger quits too, whose windows close in turn, the
    /// last installing it.</summary>
    internal bool HandsOnUpdates() => PassengerApp.Windows.Any(w => w != this && w.IsVisible);

    /// <summary>The process's one watch for updates, moved here from the window that had it as that one closed with this one
    /// open, with all it held: its way of installing, the release found and what the notice says, a download under way
    /// (which lands here), the update made ready and a Restart to Update under way, which this window offers, carries on
    /// and installs as Passenger ends; and the checks, the first now unless a download or a restart is under way.</summary>
    internal void TakeOverUpdates(MainWindow from)
    {
        selfUpdate ??= from.selfUpdate;
        updatesElsewhere ??= from.updatesElsewhere;
        if (from.said is not null)
        {
            (said, notice) = (from.said, from.notice);
        }
        shownRelease = from.shownRelease ?? shownRelease;
        byHand = from.byHand ?? byHand;
        toldHere = from.toldHere;
        listingHere ??= from.listingHere;
        answeredAt ??= from.answeredAt;
        failedChecks = from.failedChecks;
        askedSaid = from.askedSaid;
        if (selfUpdate is not null)
        {
            (readyRelease, restartToUpdate, restarting) = (from.readyRelease ?? readyRelease, from.restartToUpdate, from.restarting);
            (downloading, downloadingRelease, downloadTask) = (from.downloading, from.downloadingRelease, from.downloadTask);
        }
        (from.readyRelease, from.restartToUpdate, from.restarting, from.downloading, from.downloadingRelease, from.downloadTask) = (null, false, null, null, null, null);
        watchesUpdates = true;
        WatchUpdates(settings.CheckForUpdates, askNow: restarting is null && downloading is null);
    }

    /// <summary>Has the agents' relays of the install wait for the update about to be installed as the last window closes,
    /// rather than start the app being replaced (<see cref="Updater.HoldRelays"/>); not where <see cref="InstallUpdate"/> installs none.</summary>
    public void HoldRelaysForUpdate()
    {
        if (!SystemEnd.Ending && readyRelease is not null && SelfUpdate is { } updater)
        {
            updater.HoldRelays();
        }
    }

    /// <summary>Installs the update made ready, once the window has closed and what it started has ended, as the
    /// process ends: at once on macOS, by Velopack's Update.exe once this process has gone on Windows, then starting
    /// the new version when the person chose Restart to Update. Nothing as the system ends Passenger, which would cut it
    /// short, and may leave no version at all: the next start offers it again.</summary>
    public void InstallUpdate()
    {
        if (!SystemEnd.Ending && readyRelease is not null && SelfUpdate is { } updater)
        {
            updater.Install(restartToUpdate, why =>
            {
                // As the process ends, with no window left to keep the state, and before Restart to Update's start reads it.
                if (keepsSettings)
                {
                    state!.Updates.ChangeNow(kept => kept with { NotInstalled = why.Keep() });
                }
            });
            IdeErrors.Flush();
        }
    }

    /// <summary>Starts the checks, the first now unless <paramref name="askNow"/> is false, as the setting comes on, and
    /// stops them (and drops a download made or under way) as it goes off. A look after asks once a check is due: a day
    /// after the last answer, after a check that failed (<see cref="LookNext"/>), or with the clock set back before the
    /// last answer.</summary>
    private void WatchUpdates(bool on, bool askNow = true)
    {
        if (!watchesUpdates || on == (updateTimer is not null))
        {
            return;
        }
        if (!on)
        {
            updateTimer!.Stop();
            updateTimer = null;
            Discard();
            return;
        }
        updateTimer = new DispatcherTimer();
        LookNext();
        updateTimer.Tick += (_, _) =>
        {
            DateTimeOffset now = UpdateClock.GetUtcNow();
            if (answeredAt is not { } at || now - at >= UpdateInterval || now < at)
            {
                AskForUpdates();
            }
        };
        updateTimer.Start();
        if (askNow)
        {
            AskForUpdates();
        }
    }

    /// <summary>Follows Get preview releases in the window watching for updates: a preview found, downloading or made ready is
    /// dropped as it goes off, and the latest release asked for anew, once a download under way has ended, and told whatever
    /// was told before.</summary>
    private void FollowPreviews(AppSettings before, AppSettings next)
    {
        if (!watchesUpdates || before.PreviewsFor(RunningVersion) == next.PreviewsFor(RunningVersion))
        {
            return;
        }
        ToldOfReleases = ToldOfReleases with { Announced = null, AnnouncedPreview = null };
        // A check with no download yet asks again by itself (AskReleasesAsync).
        Task? under = downloading is null ? null : ownCheck;
        if (!next.GetsPreviews(RunningVersion) && shownRelease is { Preview: true })
        {
            Discard();
            HideNotice();
        }
        if (next.CheckForUpdates)
        {
            IdeErrors.Observe(AskAfterAsync(under));
        }
    }

    /// <summary>The window's own check, once <paramref name="under"/> has ended.</summary>
    private async Task AskAfterAsync(Task? under)
    {
        if (under is not null)
        {
            await under.Ended();
        }
        if (updateTimer is not null && !updatesEnd.IsCancellationRequested)
        {
            AskForUpdates();
        }
    }

    /// <summary>When the next look comes, counted from now: sooner after a check that failed, by how many did in a row.</summary>
    private void LookNext()
    {
        if (updateTimer is { } timer)
        {
            timer.Interval = failedChecks > 0 && failedChecks <= UpdateRetries.Count ? UpdateRetries[failedChecks - 1] : UpdateLook;
        }
    }

    /// <summary>The window's own check, unless one is under way (its download included).</summary>
    private void AskForUpdates()
    {
        if (ownCheck is { IsCompleted: false })
        {
            return;
        }
        ownCheck = CheckForUpdatesAsync(asker: null);
        IdeErrors.Observe(ownCheck);
    }

    /// <summary>Check for Updates: the check held as this window's work from its first moment until it has found what there
    /// is, telling it; a download it begins goes on as the window's own.</summary>
    private async Task CheckForUpdatesAskedAsync()
    {
        using Working? checking = BeginWork(AppActions.CheckForUpdates, UpdatesWords.Checking);
        if (checking is not null)
        {
            await UpdatesOwner.CheckForUpdatesAsync(asker: this, checking);
        }
    }

    /// <summary>What Check for Updates was told, said anew where it was asked now that the release has come further, unless
    /// something else has been said there since: the notice beside it must not say another thing of the same release.</summary>
    private void FollowAsked(Words now)
    {
        if (askedSaid is var (asker, before) && asker.IsVisible && asker.status.Text == before && now != before)
        {
            asker.status.Text = now;
            askedSaid = (asker, now);
        }
    }

    /// <summary>Asks for the latest release, off the UI thread. A newer one downloads when this copy installs updates
    /// and the setting is on; otherwise it is shown when a person asked or it is newer than the one announced last. A
    /// person who asked is told the rest too, in the window they asked in, and by the work they asked with, while a check of
    /// the window's own only logs it.</summary>
    private async Task CheckForUpdatesAsync(MainWindow? asker, Working? checking = null)
    {
        bool asked = asker is not null;
        if (asker is not null)
        {
            asker.status.Text = UpdatesWords.Checking;
        }
        void Found(bool succeeded, Words said)
        {
            asker!.status.Text = said;
            askedSaid = (asker, said);
            checking?.Tell(succeeded, said);
        }
        if (await AskReleasesAsync() is not var (check, elsewhere))
        {
            return;
        }
        ReleaseAnswer answer = check.Answer;
        switch (answer)
        {
            case ReleaseAnswer.Newer { Release: var release } when SelfUpdate is { } updater && settings.CheckForUpdates && elsewhere is null:
                Announce(release);
                if (readyRelease?.Version == release.Version)
                {
                    ShowReady(release);
                    if (asker is not null)
                    {
                        Found(true, UpdatesWords.ReadyRestart(release.Version));
                    }
                    else
                    {
                        FollowAsked(UpdatesWords.ReadyRestart(release.Version));
                    }
                }
                else
                {
                    Words coming = release.Security is null ? UpdatesWords.AvailableDownloading(release.Version) : UpdatesWords.SecurityDownloading(SecurityWords(release));
                    if (asker is not null)
                    {
                        Found(true, coming);
                    }
                    else
                    {
                        FollowAsked(coming);
                    }
                    checking?.Dispose();
                    if (downloadingRelease?.Version != release.Version)
                    {
                        await DownloadAsync(updater, release);
                    }
                }
                break;
            case ReleaseAnswer.Newer { Release: var release }:
                bool told = (release.Preview ? ToldOfReleases.AnnouncedPreview : ToldOfReleases.Announced) is { } before && VersionOrder.Instance.Compare(release.Version, before) <= 0;
                if (asked || !told)
                {
                    ShowUpdate(release, elsewhere is { Download: false } ? release.Page : release.Link, elsewhere?.WhyFor(release));
                }
                Words offered = Offered(release);
                if (asker is null)
                {
                    FollowAsked(offered);
                }
                if (!told)
                {
                    Announce(release);
                    if (release.Security is not null && asker is null)
                    {
                        Say(offered, new StatusPlace(UpdatesWords.OpenItsReleasePage, () => Browse(release.Page)));
                    }
                }
                if (asker is not null)
                {
                    Found(true, offered);
                }
                break;
            case ReleaseAnswer.Failed { Reason: var reason } when asker is not null:
                Found(false, UpdatesWords.CouldNotCheck(reason));
                break;
            case ReleaseAnswer.Current when check.Below is { } lacking && !(Notes with { Version = lacking.Version }).Exists:
                SayLacking(lacking, asker is null ? null : lacks => Found(true, lacks));
                break;
            case ReleaseAnswer.Current when asker is not null:
                Found(true, UpToDate);
                break;
            case ReleaseAnswer.Current:
                FollowAsked(UpToDate);
                break;
        }
    }

    /// <summary>What asking for the latest release came to, with what this copy leaves a newer one to where it does: asked
    /// again where the person changed whether previews are among them meanwhile. Null once the window has closed.</summary>
    private async Task<(ReleaseCheck Check, UpdatedElsewhere? Elsewhere)?> AskReleasesAsync()
    {
        ReleaseFeed feed = Releases;
        CancellationToken end = updatesEnd.Token;
        TimeProvider clock = UpdateClock;
        string running = RunningVersion;
        while (true)
        {
            PreviewsTaken previews = settings.PreviewsFor(running);
            GitHubListing kept = GitHubKept;
            ReleaseCheck check = await BackgroundWork.Run(() => Updates.Releases.AskAsync(feed, running, previews, kept, clock, end));
            if (end.IsCancellationRequested)
            {
                return null;
            }
            if (check.Kept != kept)
            {
                GitHubKept = check.Kept;
            }
            bool failed = check.Answer is ReleaseAnswer.Failed;
            answeredAt = failed ? null : UpdateClock.GetUtcNow();
            failedChecks = failed ? failedChecks + 1 : 0;
            LookNext();
            IdeErrors.Write($"Updates: {check.Answer.Said}{(failed && updateTimer is { } next ? $"; asks again in {Durations.Said(next.Interval)}" : string.Empty)}");
            UpdatedElsewhere? elsewhere = SelfUpdate is null ? updatesElsewhere : null;
            if (check.Answer is ReleaseAnswer.Newer { Release: var release } && SelfUpdate is { } installs && settings.CheckForUpdates)
            {
                try
                {
                    elsewhere = await BackgroundWork.Run(() => installs.ElsewhereAsync(end));
                }
                catch (OperationCanceledException) when (end.IsCancellationRequested)
                {
                    return null;
                }
                if (end.IsCancellationRequested)
                {
                    return null;
                }
                if (elsewhere is not null)
                {
                    IdeErrors.Write($"Updates: this copy does not install it: {elsewhere.WhyFor(release).English}");
                }
            }
            if (settings.PreviewsFor(running) == previews)
            {
                return (check, elsewhere);
            }
        }
    }

    /// <summary>Downloads and checks the release's package, the status bar saying how far it has come, then offers
    /// Restart to Update; a package refused, or one that would not come, is said, and the notice links the release
    /// instead. All of it lands in the window watching then, which may have taken the watch over from this one.</summary>
    private async Task DownloadAsync(Updater updater, LatestRelease release)
    {
        downloading?.Cancel();
        // Ended as the window closes, but where another takes the watch over with it.
        CancellationTokenSource mine = new();
        downloading = mine;
        downloadingRelease = release;
        readyRelease = null;
        byHand = null;
        if (keepsSettings)
        {
            (updater.Unpatched, updater.Altered) = (state!.Updates.Value.Unpatched, state.Updates.Value.Altered);
        }
        ShowDownloading(release, 0, 0);
        CancellationToken cancel = mine.Token;
        // Progress posted before the download ended can land after its outcome, which it must not cover.
        Action<(int Percent, long Size)> shown = UiThread.Marshal<(int Percent, long Size)>(come =>
        {
            if (UpdatesOwner is { } owner && owner.downloading == mine && !cancel.IsCancellationRequested)
            {
                owner.ShowDownloading(release, come.Percent, come.Size);
            }
        });
        // Not BackgroundWork: a download of minutes would hold every screenshot; its progress lands as it goes.
        Task<UpdateOutcome> running = BackgroundWork.Unheld(() => updater.DownloadAsync(release, percent => shown((percent, updater.Downloading)), cancel), cancel);
        downloadTask = running;
        UpdateOutcome? outcome = null;
        try
        {
            outcome = await running;
            UpdatesOwner.KeepUnpatched(updater);
        }
        catch (OperationCanceledException)
        {
            // Ended by the setting going off, a newer release or the window closing, each of which says what follows.
        }
        catch (Exception error)
        {
            // Not one an updater expects (those are its outcomes): an IDE error, and the download did not land.
            IdeErrors.Report(error);
            outcome = new UpdateOutcome.Failed(RefusedException.Of(error), $"could not download Passenger {release.Version}: {error.Message}");
        }
        finally
        {
            MainWindow holder = UpdatesOwner;
            if (holder.downloading == mine)
            {
                holder.downloading = null;
                holder.downloadingRelease = null;
            }
            if (cancel.IsCancellationRequested)
            {
                outcome = null;
            }
            mine.Dispose();
        }
        if (outcome is not null)
        {
            UpdatesOwner.Downloaded(release, outcome);
        }
    }

    /// <summary>Keeps the release a patch failed to make here and the version no patch fits, so no later start tries one in vain.</summary>
    private void KeepUnpatched(Updater updater)
    {
        if (keepsSettings && state!.Updates.Value is var kept && (kept.Unpatched, kept.Altered) != (updater.Unpatched, updater.Altered))
        {
            state.Updates.Set(kept with { Unpatched = updater.Unpatched, Altered = updater.Altered });
        }
    }

    /// <summary>What a download of <paramref name="release"/> came to, shown by the window watching.</summary>
    private void Downloaded(LatestRelease release, UpdateOutcome outcome)
    {
        IdeErrors.Write($"Updates: {outcome.Said}");
        switch (outcome)
        {
            case UpdateOutcome.Ready:
                readyRelease = release;
                ShowReady(release);
                FollowAsked(release.Security is null ? UpdatesWords.ReadyRestart(release.Version) : UpdatesWords.SecurityChecked(SecurityWords(release)));
                if (release.Security is not null)
                {
                    Say(UpdatesWords.SecurityChecked(SecurityWords(release)), new StatusPlace(UpdatesWords.RestartIntoItNow, () => Request(AppActions.RestartToUpdate)));
                }
                break;
            case UpdateOutcome.ByHand { Command: var command }:
                byHand = command;
                ShowByHand(release, command);
                FollowAsked(release.Security is null ? UpdatesWords.ReadyToInstall(release.Version) : UpdatesWords.SecurityReadyToInstall(release.Version));
                break;
            case UpdateOutcome.Refused { Reason: var reason }:
                ShowRefused(release, UpdatesWords.NotInstalledBecause(release.Version, reason));
                FollowAsked(UpdatesWords.NotInstalledBecause(release.Version, reason));
                status.Text = UpdatesWords.NotInstalledBecause(release.Version, reason);
                break;
            case UpdateOutcome.Failed { Reason: var reason }:
                ShowUpdate(release, release.Link, UpdatesWords.NotDownloaded(release.Version, reason));
                FollowAsked(UpdatesWords.NotDownloaded(release.Version, reason));
                status.Text = UpdatesWords.NotDownloaded(release.Version, reason);
                break;
            default:
                ShowUpdate(release, release.Link);
                FollowAsked(Offered(release));
                break;
        }
    }

    /// <summary>Restart to Update asked in this window, wherever it was asked (its notice, the status bar, Find Action):
    /// refused to an agent's input (<see cref="RefusedToAgentsInput"/>), else the window watching for updates restarts,
    /// its stages said here.</summary>
    private void RestartToUpdate()
    {
        if (!RefusedToAgentsInput(Refusals.RestartIsThePersons))
        {
            IdeErrors.Observe(UpdatesOwner.RestartToUpdateAsync(this));
        }
    }

    /// <summary>Quits Passenger, every window closing, to install the update and start it, as the person chose, answered at
    /// once: the notice greyed and turning in every window, and the stages said in <paramref name="asking"/>, drawn before
    /// any of the close's work. A window that does not close (a file it could not save) installs nothing yet and puts the
    /// notice back, saying why; one that asks first restarts once answered. Another program running from the install (but
    /// an agent's relay, which follows the update) holds it back, named in the notice.</summary>
    private async Task RestartToUpdateAsync(MainWindow asking)
    {
        if (readyRelease is not { } ready || SelfUpdate is not { } updater || restarting is not null
            || asking.work.Begin(AppActions.RestartToUpdate, UpdatesWords.RestartClosing(ready.Version), stoppable: false) is not { } under)
        {
            return;
        }
        restarting = under;
        ShowRestarting(ready);
        OtherCopy[] blocking;
        using (BackgroundWork.Scope())
        {
            await FrameApart.TakenAsync(asking);
            blocking = await BackgroundWork.Run(() => updater.Others().Where(other => !other.Relay).ToArray());
        }
        if (readyRelease != ready)
        {
            // Dropped meanwhile (Check for updates turned off), which put the notice back.
            Restarted(under);
            return;
        }
        if (blocking.Length > 0)
        {
            Words[] named = await BackgroundWork.Run(() => Task.WhenAll(blocking.Select(other => Updater.NamedAsync(other.ProcessId))));
            if (readyRelease == ready)
            {
                ShowBlocked(ready, updater.Installed, named);
            }
            under.Tell(false, UpdatesWords.WaitsForPrograms(ready.Version, named.Length));
            Restarted(under);
            return;
        }
        // A window kept open keeps the update for the next end, which starts nothing.
        restartToUpdate = true;
        updater.HoldRelays();
        EventHandler closed = (_, _) => under.Dispose();
        asking.Closed += closed;
        PassengerApp.Quit(givenUp: () =>
        {
            // The window watching now, which took the watch over where this one closed first.
            MainWindow owner = UpdatesOwner;
            owner.restartToUpdate = false;
            updater.LetRelaysGo();
            asking.Closed -= closed;
            if (owner.readyRelease == ready)
            {
                owner.ShowReady(ready);
            }
            if (PassengerApp.Windows.LastOrDefault(w => w.IsVisible) is { } kept)
            {
                Words why = UpdatesWords.RestartKeptOpen(ready.Version, kept.SolutionTitle);
                if (under.HasEnded)
                {
                    kept.status.Text = why;
                }
                else
                {
                    under.Tell(false, why);
                }
            }
            owner.Restarted(under);
        });
        // The windows closing in turn, the last first: the one still open holds the rest.
        if (UpdatesOwner.restarting == under && !under.HasEnded && PassengerApp.Windows.LastOrDefault(w => w.IsVisible) is { } holding)
        {
            under.Say(UpdatesWords.RestartWaitsFor(holding.SolutionTitle, ready.Version));
        }
    }

    /// <summary>Restart to Update over, given up or held back: asked again, it starts anew.</summary>
    private void Restarted(Working under)
    {
        restarting = null;
        under.Dispose();
    }

    /// <summary>Stops a download and drops what was downloaded, the notice going back to a link to the release.</summary>
    private void Discard()
    {
        downloading?.Cancel();
        downloading = null;
        downloadingRelease = null;
        if (SelfUpdate is not { } updater)
        {
            return;
        }
        if (notice is UpdateNotice.Downloading or UpdateNotice.Ready or UpdateNotice.Restarting or UpdateNotice.Blocked or UpdateNotice.ByHand && shownRelease is { } shown)
        {
            ShowUpdate(shown, shown.Link);
            FollowAsked(Offered(shown));
        }
        readyRelease = null;
        byHand = null;
        // Once the download stopped has let go of its files. Not drawn: removing hundreds of megabytes is the disk's work.
        Task? stopping = downloadTask;
        IdeErrors.Observe(BackgroundWork.Unheld(async () =>
        {
            if (stopping is not null)
            {
                await stopping.Ended();
            }
            await updater.DiscardAsync();
        }));
    }

    /// <summary>What the last session's install came to, said once: the version it installed, or that it did not.</summary>
    private void SayInstalled()
    {
        if (!keepsSettings || state!.Updates.Value.Installing is not { } installing)
        {
            return;
        }
        Words? why = state.Updates.Value.NotInstalled is { } kept ? Words.Of(kept, typeof(UpdatesWords).Assembly) : null;
        state.Updates.Set(state.Updates.Value with { Installing = null, NotInstalled = null });
        if (installing == RunningVersion)
        {
            status.Text = UpdatesWords.UpdatedTo(installing);
            IdeErrors.Write($"Updates: Passenger {installing} was installed as the last session ended");
        }
        else if (why is null && selfUpdate is { } updater)
        {
            IdeErrors.Observe(SayNotInstalledAsync(installing, updater));
        }
        else
        {
            SayNotInstalled(installing, why);
        }
    }

    /// <summary>That a version did not install, in its installer's words where it kept them (Velopack's log).</summary>
    private async Task SayNotInstalledAsync(string installing, Updater updater) =>
        SayNotInstalled(installing, await BackgroundWork.Run(() => updater.WhyNotInstalled(installing)));

    private void SayNotInstalled(string installing, Words? why)
    {
        Say(why is null ? UpdatesWords.DidNotInstallSeeLog(installing, MainMenu.PlaceOf("Help", ActionTitles.ShowLog(FileManager.Name))) : UpdatesWords.DidNotInstall(installing, why), LogPlace);
        IdeErrors.Write($"Updates: Passenger {installing} was to install as the last session ended, but this is {RunningVersion}{(why is null ? string.Empty : $": {why.English}")}");
    }

    /// <summary>Tells a preview's copy, once, that a stable security release out since has fixes it lacks, which its next preview
    /// brings, with that release's page: no notes of it came with this build, as they do with what is in one. A person who asked
    /// is told it (<paramref name="found"/>) each time.</summary>
    private void SayLacking(ListedSecurity lacking, Action<Words>? found)
    {
        Words lacks = UpdatesWords.PreviewLacksFix(Words.Verbatim(lacking.Version));
        if (found is not null)
        {
            found(lacks);
        }
        else if (ToldOfReleases.LackingSaid is { } before && VersionOrder.Instance.Compare(lacking.Version, before) <= 0)
        {
            return;
        }
        else
        {
            Uri page = new(ReleaseFeed.GitHubReleases, $"releases/tag/{Uri.EscapeDataString(lacking.Tag)}");
            Say(lacks, new StatusPlace(UpdatesWords.OpenItsReleasePage, () => Browse(page)));
        }
        ToldOfReleases = ToldOfReleases with { LackingSaid = lacking.Version };
    }

    /// <summary>What the person was told of releases, each once: the store's in the window a person uses, so a restart does
    /// not say it again.</summary>
    private UpdatesState ToldOfReleases
    {
        get => keepsSettings ? state!.Updates.Value : toldHere;
        set
        {
            toldHere = value;
            if (keepsSettings)
            {
                state!.Updates.Set(value);
            }
        }
    }

    private void Announce(LatestRelease release) =>
        ToldOfReleases = release.Preview ? ToldOfReleases with { AnnouncedPreview = release.Version } : ToldOfReleases with { Announced = release.Version };

    /// <summary>What the checks keep of GitHub's list of releases: the store's in the window a person uses, so a restart
    /// neither asks before GitHub said to nor takes the whole list again where it has not changed.</summary>
    private GitHubListing GitHubKept
    {
        get => (keepsSettings ? state!.Updates.Value.GitHub : listingHere) ?? GitHubListing.None;
        set
        {
            listingHere = value;
            if (keepsSettings)
            {
                state!.Updates.Set(state.Updates.Value with { GitHub = value });
            }
        }
    }

    /// <summary>What a security release fixes, as its notice and the status bar say it.</summary>
    private static Words SecurityWords(LatestRelease release) =>
        release.Security is { Length: > 0 } fixes ? UpdatesWords.SecurityUpdateFixes(release.Version, Words.Verbatim(fixes)) : UpdatesWords.SecurityUpdate(release.Version);

    /// <summary>That a release is out, which this copy has not downloaded, as the status bar says it to a person who asked.</summary>
    private static Words Offered(LatestRelease release) =>
        release.Security is null ? UpdatesWords.Available(release.Version) : UpdatesWords.SecurityInstallSoon(SecurityWords(release));

    /// <summary>A security release's first lines in its notice's tip, asking for it soon; nothing for any other release.</summary>
    private static IEnumerable<Words> SecurityTip(LatestRelease release, Words soon) => release.Security is null ? [] : [SecurityWords(release), soon];

    /// <summary>A tip's lines, one below another.</summary>
    private static Words Lines(IEnumerable<Words> lines) => lines.Aggregate((above, below) => Clauses.Below(above, below));

    /// <summary>The release as a link to this system's download (or its page, for a release without one).</summary>
    private void ShowUpdate(LatestRelease release, Uri link, Words? why = null)
    {
        shownRelease = release with { Link = link };
        Words opens = link == release.Link && release.Asset is { } asset ? UpdatesWords.DownloadAsset(Words.Verbatim(asset)) : UpdatesWords.OpenReleasePageOf(Words.Verbatim(release.Tag));
        bool security = release.Security is not null;
        Notice(UpdateNotice.Available, security ? IconKeys.Lock : IconKeys.ArrowDown, security ? TokenKeys.StatusBar_Warning : TokenKeys.StatusBar_Link,
            security ? UpdatesWords.SecurityAvailableNotice(release.Version) : UpdatesWords.AvailableNotice(release.Version),
            Lines([.. SecurityTip(release, UpdatesWords.InstallAsSoonAsYouCan), .. why is null ? [] : new[] { why }, opens, Words.Verbatim(link.ToString())]));
    }

    /// <summary>The download's progress, of how much where that is known, then, once it has all come (100), its check, which takes
    /// a while for a disk image or a patch.</summary>
    private void ShowDownloading(LatestRelease release, int percent, long size)
    {
        shownRelease = release;
        bool security = release.Security is not null;
        Notice(UpdateNotice.Downloading, security ? IconKeys.Lock : IconKeys.ArrowDown, security ? TokenKeys.StatusBar_Warning : TokenKeys.StatusBar_Link,
            (percent < 100, security) switch
            {
                (true, true) => size > 0 ? UpdatesWords.DownloadingSecurityOf(release.Version, percent, Sizes.Words(size)) : UpdatesWords.DownloadingSecurity(release.Version, percent),
                (true, false) => size > 0 ? UpdatesWords.DownloadingReleaseOf(release.Version, percent, Sizes.Words(size)) : UpdatesWords.DownloadingRelease(release.Version, percent),
                (false, true) => UpdatesWords.CheckingSecurity(release.Version),
                _ => UpdatesWords.CheckingRelease(release.Version),
            },
            Lines([.. SecurityTip(release, UpdatesWords.RestartOnceReady), UpdatesWords.DownloadingFromGitHub(release.Version), UpdatesWords.ClickToOpenPage]));
    }

    private void ShowReady(LatestRelease release)
    {
        shownRelease = release;
        Words ready = SelfUpdate?.Asks is { } asks ? UpdatesWords.ReadyAsks(release.Version, asks) : UpdatesWords.ReadyInstallsAsItCloses(release.Version);
        bool security = release.Security is not null;
        Notice(UpdateNotice.Ready, IconKeys.Rerun, security ? TokenKeys.StatusBar_Warning : TokenKeys.StatusBar_Link,
            security ? UpdatesWords.RestartToInstallSecurity(release.Version) : UpdatesWords.RestartToUpdateTo(release.Version),
            Lines([.. SecurityTip(release, UpdatesWords.RestartNowRatherThanLater), ready, .. SelfUpdate?.HowInstalled is { } how ? new[] { how } : [],
                .. RelaysEnded() is { } relays ? new[] { relays } : []]));
    }

    /// <summary>Restart to Update under way: the notice greyed and turning in every window, saying so.</summary>
    private void ShowRestarting(LatestRelease release)
    {
        shownRelease = release;
        Notice(UpdateNotice.Restarting, IconKeys.Rerun, TokenKeys.StatusBar_Text, UpdatesWords.RestartingTo(release.Version), UpdatesWords.RestartingTip(release.Version),
            busy: true);
    }

    /// <summary>A release downloaded and checked that this copy cannot install itself: the command that does, which a
    /// click copies.</summary>
    private void ShowByHand(LatestRelease release, string command)
    {
        shownRelease = release with { Link = release.Page };
        bool security = release.Security is not null;
        Notice(UpdateNotice.ByHand, security ? IconKeys.Lock : IconKeys.ArrowDown, security ? TokenKeys.StatusBar_Warning : TokenKeys.StatusBar_Link,
            security ? UpdatesWords.SecurityReadyToInstall(release.Version) : UpdatesWords.ReadyToInstall(release.Version),
            Lines([.. SecurityTip(release, UpdatesWords.InstallAsSoonAsYouCan),
                UpdatesWords.ByHandTip(release.Version, Words.Verbatim(SelfUpdate?.Installed ?? string.Empty), Words.Verbatim(command))]));
    }

    /// <summary>What installing does to the agents connected through relays of this install, said before, with the folders
    /// they work in: each goes on into the new version, or, on Windows, is ended and reconnects.</summary>
    private Words? RelaysEnded()
    {
        if (SelfUpdate is not { } updater)
        {
            return null;
        }
        string[] folders = [.. updater.Others().Where(other => other.Relay).Select(other => other.Folder!)];
        if (folders.Length == 0)
        {
            return null;
        }
        Words on = Words.Verbatim(string.Join(", ", folders.Distinct(PathNames.Comparer)));
        return OperatingSystem.IsWindows() ? UpdatesWords.RelaysEndedWindows(folders.Length, on) : UpdatesWords.RelaysGoOn(folders.Length, on);
    }

    /// <summary>The update held back by programs running from the install, each named in full, with what to do; a click
    /// tries again.</summary>
    private void ShowBlocked(LatestRelease release, string installed, IReadOnlyList<Words> named)
    {
        shownRelease = release;
        Notice(UpdateNotice.Blocked, IconKeys.Error, TokenKeys.StatusBar_Warning, UpdatesWords.WaitsForPrograms(release.Version, named.Count),
            Lines([UpdatesWords.CannotInstallWhile(release.Version, named.Count, Words.Verbatim(installed)), .. named.Select(UpdatesWords.BlockingProgram),
                UpdatesWords.QuitThenRestart(named.Count)]));
    }

    /// <summary>A download refused, in the editor's warning colour, its link the release's page rather than the file
    /// that did not match.</summary>
    private void ShowRefused(LatestRelease release, Words why)
    {
        shownRelease = release with { Link = release.Page };
        Notice(UpdateNotice.Refused, IconKeys.Error, TokenKeys.StatusBar_Warning, UpdatesWords.NotInstalledNotice(release.Version),
            Lines([why, UpdatesWords.OpenReleasePageOf(Words.Verbatim(release.Tag)), Words.Verbatim(release.Page.ToString())]));
    }

    /// <summary>The notice as it now stands, said in every window; <paramref name="busy"/>, greyed and turning, its tip
    /// saying why.</summary>
    private void Notice(UpdateNotice now, string icon, string brush, Words text, Words tip, bool busy = false)
    {
        notice = now;
        said = new NoticeSaid(icon, brush, text, tip, busy);
        foreach (MainWindow window in PassengerApp.Windows.Where(w => w != this).Append(this))
        {
            window.ShowNotice(said);
        }
    }

    /// <summary>No notice in any window: what it offered is no longer.</summary>
    private void HideNotice()
    {
        shownRelease = null;
        said = null;
        notice = UpdateNotice.Available;
        foreach (MainWindow window in PassengerApp.Windows.Append(this))
        {
            window.UpdateButton.IsVisible = false;
        }
    }

    private void ShowNotice(NoticeSaid shown)
    {
        Passenger.Editor.ShownWords.Set(UpdateText, TextBlock.TextProperty, shown.Text);
        ToolButtons.Grey(UpdateButton, shown.Busy ? shown.Tip : null, shown.Tip);
        UpdateIcon.IsVisible = !shown.Busy;
        UpdateWorking.IsVisible = shown.Busy;
        UpdateIcon.Bind(PathIcon.DataProperty, UpdateIcon.GetResourceObservable(shown.Icon));
        UpdateIcon.Bind(PathIcon.ForegroundProperty, UpdateIcon.GetResourceObservable(shown.Brush));
        UpdateText.Bind(TextBlock.ForegroundProperty, UpdateText.GetResourceObservable(shown.Brush));
        UpdateButton.IsVisible = true;
    }

    /// <summary>The notice's click, in whichever window shows it: the download (or the release's page) in the person's
    /// browser, through the system's own launcher as a link anywhere opens; Restart to Update once the update is
    /// ready, refused while it is under way.</summary>
    private void OnUpdateClicked(object? sender, RoutedEventArgs e)
    {
        MainWindow owner = UpdatesOwner;
        if (owner.notice is UpdateNotice.Ready or UpdateNotice.Blocked or UpdateNotice.Restarting)
        {
            Request(AppActions.RestartToUpdate);
        }
        else if (owner.notice == UpdateNotice.ByHand && owner.byHand is { } command && owner.shownRelease is { } ready)
        {
            IdeErrors.Observe(CopyCommandAsync(command, ready.Version));
        }
        else if (owner.shownRelease is { } shown)
        {
            Browse(owner.notice == UpdateNotice.Downloading ? shown.Page : shown.Link);
        }
    }

    /// <summary>The command that installs a release, on the clipboard for the person to paste into a terminal.</summary>
    private async Task CopyCommandAsync(string command, string version)
    {
        await ClipboardText.CopyAsync(this, command);
        status.Text = UpdatesWords.CopiedCommand(version);
    }

    /// <summary>What a notice shows: its icon and colour by their keys, its words and its tip, and whether it is greyed and
    /// turning, its work under way.</summary>
    private sealed record NoticeSaid(string Icon, string Brush, Words Text, Words Tip, bool Busy);

    private enum UpdateNotice
    {
        Available,
        Downloading,
        Ready,
        Restarting,
        Blocked,
        Refused,
        ByHand,
    }
}
