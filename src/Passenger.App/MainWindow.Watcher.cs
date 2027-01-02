using Passenger.App.Editors;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.Aspire;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Changes made outside the IDE, seen at once: the Explorer, Go to File, Git and the open files follow what
/// another program does in the folder, a solution changed on disk is read again and a project evaluated again, an open
/// file with unsaved edits that changed on disk asks which to keep (File Cache Conflict), and a project's folder deleted
/// while the project host builds it ends that host. The folder itself gone is <see cref="FolderGoes"/>'s.</summary>
public partial class MainWindow
{
    /// <summary>How long an open file found gone has to come back before it is taken for deleted: Git's checkout and
    /// rollback, and editors and formatters that save so, delete a file and write it anew, and the changes seen may be
    /// handed over between the two.</summary>
    private static readonly TimeSpan ComeBack = TimeSpan.FromMilliseconds(500);

    private readonly HashSet<OpenDocument> conflicted = [];
    private readonly HashSet<OpenDocument> gone = [];

    /// <summary>The .editorconfig files the open files' conventions and Settings' lines were read from, followed as they change.</summary>
    private readonly ConventionsWatch conventions = new();

    /// <summary>The watch of the .editorconfig files the open files' conventions were read from, for a test.</summary>
    public ConventionsWatch ConventionsWatch => conventions;

    /// <summary>Each file opened follows the .editorconfig files its conventions were read from, until it closes or the
    /// window does.</summary>
    private void AddConventions()
    {
        Editors.Opened += (_, document) => conventions.Open(document);
        Editors.Closed += (_, document) => conventions.Close(document);
        Closed += (_, _) => conventions.Dispose();
    }

    /// <summary>A save that found the file changed on disk asks which version to keep, as a change seen does.</summary>
    private void AddConflicts() => Editors.SaveConflicted += (_, document) =>
    {
        if (conflicted.Add(document))
        {
            IdeErrors.Observe(ResolveConflictAsync(document));
        }
    };

    /// <summary>How long after an agent's call began its next looks again first (<see cref="AgentCalling"/>): long enough for
    /// the agent to have worked through its own shell meanwhile, as a person comes back from a terminal.</summary>
    public static readonly TimeSpan AgentAway = TimeSpan.FromSeconds(1);

    /// <summary>When an agent's call last began, a timestamp of <see cref="System.Diagnostics.Stopwatch.GetTimestamp"/>'s, or
    /// none yet; and the look the calls since wait for.</summary>
    private long agentCalled;
    private Task agentLook = Task.CompletedTask;

    /// <summary>When the call the last look was asked in began, of <see cref="agentCalled"/>'s timestamps.</summary>
    private long agentLookedIn;

    /// <summary>Back from another program, the window looks again (<see cref="LookAgainAsync"/>). It holds the system's
    /// watcher's beat (<see cref="WatchLag.Hold"/>) while it is in front, or, nobody seeing it, while it is open: in the
    /// background, the look as it comes in front finds what went unheard meanwhile.</summary>
    private void AddLookingAgain()
    {
        IDisposable? beat = null;
        // A window's coming in front the system posted before it closed may land after: it holds nothing then.
        bool closed = false;
        Opened += (_, _) => beat ??= Unseen && !closed ? Beat() : null;
        Activated += (_, _) =>
        {
            beat ??= closed ? null : Beat();
            IdeErrors.Observe(LookAgainAsync());
        };
        Deactivated += (_, _) =>
        {
            if (!Unseen)
            {
                beat?.Dispose();
                beat = null;
            }
        };
        Closed += (_, _) =>
        {
            closed = true;
            beat?.Dispose();
            beat = null;
        };
    }

    /// <summary>What a window in front keeps going, until let go of: the looks of a system's watcher that is behind, and the
    /// questions of a share that is away.</summary>
    private static IDisposable Beat() => new Beats(WatchLag.Hold(), RemoteVolume.Heed());

    private sealed class Beats(params IDisposable[] beats) : IDisposable
    {
        public void Dispose()
        {
            foreach (IDisposable beat in beats)
            {
                beat.Dispose();
            }
        }
    }

    /// <summary>An agent's call begins: its first, and one coming <see cref="AgentAway"/> or more after the last, looks again
    /// first, as the window coming in front does, which an agent's own IDE never does; a call meanwhile waits for the same
    /// look. The look to wait for, done once the window took in what it found.</summary>
    public Task AgentCalling()
    {
        UiThread.Check();
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (agentCalled == 0 || System.Diagnostics.Stopwatch.GetElapsedTime(agentCalled, now) >= AgentAway)
        {
            agentLook = LookAgainAsync();
            agentLookedIn = now;
        }
        agentCalled = now;
        return agentLook;
    }

    /// <summary>An agent's question of the code, answered from the files as they stand: the watchers look again once in the
    /// call it came in, however soon after the last that call began, as another program may have made or deleted a file
    /// meanwhile that the system never told of. The look to wait for.</summary>
    public Task AgentAsksOfCode()
    {
        UiThread.Check();
        if (agentCalled != 0 && agentLookedIn != agentCalled)
        {
            agentLook = LookAgainAsync();
            agentLookedIn = agentCalled;
        }
        return agentLook;
    }

    /// <summary>The open folder's watcher, those of Git's folders outside it and the language server's own look again, off the
    /// window's thread, for what the system dropped without a word (macOS's watcher passes over its word that it did): each
    /// folder they recorded whose stamp moved is listed again, and what came or went there is handed over as heard, which
    /// the task waits for, as it waits for the open files to read their conventions again where their places moved; the
    /// secrets files its configuration reads and the builds of the solution's own analyzer projects are looked at again.</summary>
    private async Task LookAgainAsync()
    {
        ProjectSession open = session;
        // A share whose host is away has every file said gone: it is looked at once it is back (FollowVolume).
        if (open.Volume is { } volume && (!await BackgroundWork.Run(volume.Answers) || session != open))
        {
            return;
        }
        session.Secrets.LookAgain();
        session.StaleAnalyzers.LookAgain();
        session.MissingAotTools.Back();
        session.LookAtPackagesAgain();
        session.UncheckedPackages.LookAgain();
        await Task.WhenAll(SeekFolderAsync(), session.Watcher?.LookAgainAsync() ?? Task.CompletedTask, session.Vcs.WatchersLookAgainAsync(),
            session.CSharp?.Watching?.LookAgainAsync() ?? Task.CompletedTask, conventions.LookAgainAsync());
    }

    /// <summary>How the folders opened from now on are watched: the system's way, unless another is chosen.</summary>
    public FolderWatching Watching { get; set; } = FolderWatching.Platform;

    /// <summary>The open folder's watcher.</summary>
    public FolderWatcher? FolderWatcher => session.Watcher;

    private void OnFolderChanged(FolderChanges changes)
    {
        if (session.Folder is not { } folder || FolderGoes(changes))
        {
            return;
        }
        // What an agent's terminal command changed is the agent's, first, as what follows may ask whose a file is.
        Mcp.AgentReach.Heard(folder, changes.Paths);
        session.Ignored.Heard(changes.Paths, changes.Lost);
        // Lost changes may have brought anything.
        session.LocalHistory?.Noticed(changes.Paths, changes.Lost ? changes.Paths : changes.ComeOrGone);
        Godot.GodotScripts.FolderChanged(changes);
        session.DesignTimeBuilds.FolderChanged(changes);
        session.FilesChanged(changes);
        session.Debug.FilesChanged(changes.Paths);
        session.Continuous.FilesChanged(changes.Paths, every: changes.Lost);
        ConsolesCameOrWent(changes.Lost ? changes.Paths : changes.ComeOrGone, own: false);
        // What came or went is the index's to weigh against what the folder's read found (ProjectSession.ProjectsCameOrWent).
        string[] written = [.. changes.Written];
        (bool programsMade, bool programsWritten) = ProgramsChanged(written);
        // Lost changes may have made or moved anything in the folder.
        IReadOnlyCollection<string> cameOrWent = changes.Lost ? [folder] : changes.ComeOrGone;
        // A project's own file written is its evaluation's alone to read again, never the whole folder's.
        bool projectsWritten = written.Any(WorkspaceModel.IsProjectFile);
        bool readAgain = changes.Lost || programsMade || written.Any(p => FolderWatcher.IsReadFor(p) && !WorkspaceModel.IsProjectFile(p));
        if (readAgain)
        {
            // Lost changes may have been a project's or the solution's: read again where the solution was written, else shown anew.
            if (written.Any(p => PathNames.HasExtension(p, [Passenger.Workspace.SharedProjects.Extension, Passenger.Host.EvaluatedItem.SharedItemsExtension])))
            {
                // A shared project's items are read as text with the folder's read.
                session.CameOrWent(cameOrWent, readAgain: true);
            }
            else
            {
                session.ReadAgainHeard(cameOrWent, changes.Lost);
            }
        }
        else if (changes.Structure)
        {
            // Only what came or went changes a folder's rows: Windows names a folder too as what is in it changes.
            Explorer.RefreshFolders(changes.ComeOrGone.Select(Path.GetDirectoryName).OfType<string>());
            // A file come or gone may be one a project's wildcards take in (its folder's stamp says which), or a project's own.
            session.CameOrWent(cameOrWent);
        }
        else if (changes.Restored.Count > 0 || programsWritten || projectsWritten || session.Models.SdkMayCome(changes.Paths))
        {
            // A restore writes what a project imports; a project's file or a program's directives make its project; a global.json may name an SDK there is.
            session.Evaluate();
        }
        if (session.Models.SdkPlaceChanged(changes.Paths) || (changes.Lost && session.Models.MissingSdk is not null))
        {
            SdkComing();
        }
        // A Docker Compose project is never evaluated: what it holds and how it runs are read from its text as written.
        IReadOnlyList<ProjectModel> composed = ComposeProjectsWritten(changes.Paths);
        if (composed.Count > 0)
        {
            Explorer.UpdateProjects(session.Workspace!, composed);
        }
        if (changes.LaunchProfiles || composed.Count > 0 || changes.ComeOrGone.Any(p => Containers.ComposeFiles.IsCompose(p) || Containers.ContainerConfigurations.MayBeDockerfile(p)))
        {
            // Only the run configurations are made of launch profiles, compose files, Dockerfiles and compose projects, so the solution stays as it is.
            session.Configurations.Configure(Projects);
        }
        // A Godot project's page shows its export presets and plugins as their files say.
        if (changes.Lost || changes.Paths.Any(Godot.GodotProjectPages.Follows))
        {
            Editors.GodotPages?.Refresh();
        }
        // A C# file written may have gained or lost the AppHost SDK's line; one come or gone is the index's to find.
        session.AspireFiles.Changed(changes.Paths, changes.ComeOrGone, every: changes.Lost);
        // The SDK the aspire CLI generates beside an AppHost of another language, written: the open AppHosts are read by it again.
        if (changes.Lost || changes.Paths.Any(AppHostScripts.IsSdk))
        {
            session.AppHostChecks.Changed();
        }
        // A package.json or lockfile written: the packages' scripts and managers are read again.
        session.NodeFiles.FilesChanged(changes.Paths, every: changes.Lost);
        if (changes.Lost)
        {
            session.Index.Build(folder);
        }
        else if (changes.Structure)
        {
            session.Index.Apply(folder, changes.ComeOrGone);
        }
        // An .editorconfig written, made or deleted: each open file it stands over follows what they say now, as do Settings' lines.
        conventions.Heard(changes.Paths, every: changes.Lost || changes.Overflowed);
        if (changes.Paths.Any(p => Path.GetFileName(p) == EditorConfig.FileName))
        {
            IdeErrors.Observe(OfferGodotTemplatesAsync());
        }
        // A settings file, a launch profile, a .env or a compose file written: the reads of keys nothing gave are looked at again.
        if (changes.Lost || changes.LaunchProfiles || changes.Paths.Any(p => AppSettingsFiles.Is(p, session.SettingsLoaded) || DotEnvFiles.Is(p) || Containers.ComposeFiles.IsCompose(p)))
        {
            session.CSharp?.ConfigurationChanged();
        }
        // C# files written on disk: the dependency map asks its open levels again once the code rests.
        if (changes.Paths.Any(p => Languages.Language.ForPath(p) == Languages.Language.CSharp))
        {
            dependencyMap?.CodeMoved();
        }
        // C# files no editor holds written on disk: the signposts count again once the server has taken them in.
        if (changes.Lost || changes.Paths.Any(p => Languages.Language.ForPath(p) == Languages.Language.CSharp && Editors.Find(p) is null))
        {
            signposts?.Written();
        }
        // XAML written on disk: what it binds is counted again among the signposts' usages.
        if (changes.Lost || changes.Paths.Any(Passenger.App.Xaml.XamlService.IsXaml))
        {
            signposts?.Recount();
        }
        // The class diagram's .cd written: shown again as it now stands.
        DiagramFilesChanged(changes.Paths, every: changes.Lost);
        // The folder's layer rules written, made or deleted: read again, and every open C# file checked against them.
        if (changes.Lost || changes.Paths.Any(p => Path.GetFileName(p) == Roslyn.Extension.LayerRules.FileName))
        {
            ReadLayers();
        }
        // A .resx or XLIFF file written: the reads of localized keys are looked at again.
        if (changes.Lost || changes.Paths.Any(Passenger.Xaml.Localization.ResourceFiles.Holds))
        {
            session.CSharp?.LocalizationChanged();
            session.Xaml.LocalizationChanged();
        }
        PackageSourcesChanged(changes);
        UnityManifestsChanged(changes);
        RestoresWritten(changes);
        session.Tests.Finder.FolderChanged(changes);
        session.Xaml.CameOrWent(changes.ComeOrGone, every: changes.Lost);
        session.Xaml.FilesChanged(changes.Paths.Concat(changes.Restored));
        session.Pages.FilesChanged(changes.Paths);
        session.Views.FilesChanged(changes.Paths);
        if (changes.Lost || changes.Paths.Any(session.SiteCode.Concerns))
        {
            session.SiteCode.Read();
        }
        FormFilesChanged(changes.Paths, every: changes.Lost);
        IdeErrors.Observe(XamlWrittenAsync(changes.Paths));
        session.GodotScenes.CameOrWent(changes.ComeOrGone, every: changes.Lost);
        session.GodotScenes.FilesChanged(changes.Paths);
        session.UnityAssets.CameOrWent(changes.ComeOrGone, every: changes.Lost);
        session.UnityAssets.FilesChanged(changes.Paths);
        session.MSBuild.FilesChanged(changes.Paths, changes.Structure);
        session.MSBuild.Restored(changes.Restored);
        session.EfProjects.Restored(changes.Restored, changes.Lost);
        session.Web?.FilesChanged(changes.Paths);
        session.Stylesheets.FilesChanged([.. changes.Paths, .. changes.ComeOrGone, .. changes.Restored], every: changes.Lost || changes.Overflowed);
        EndpointFilesChanged(changes);
        DatabaseFilesChanged(changes);
        FollowOpenFiles(changes.Paths, every: changes.Lost || changes.Overflowed);
        if (changes.Paths.Count > 0 || changes.Git)
        {
            IdeErrors.Observe(session.Vcs.FolderChangedAsync(changes.Git || changes.Lost, changes.Paths, changes.Lost));
        }
        // Another repository the folder holds hears what changed under its top, its own Git's folder among it.
        foreach (VcsController other in session.Others)
        {
            if (other.Repository is { } its && (changes.Lost || changes.Paths.Any(p => PathNames.Within(p, its.Root))))
            {
                IdeErrors.Observe(other.FolderChangedAsync(changes.Lost || changes.Paths.Any(p => PathNames.Within(p, its.GitDir)), changes.Paths, changes.Lost));
            }
        }
    }

    /// <summary>The solution's Docker Compose projects (.dcproj) among the files written.</summary>
    private IReadOnlyList<ProjectModel> ComposeProjectsWritten(IReadOnlySet<string> paths) =>
        session.Workspace?.Solution is { } solution && paths.Any(WorkspaceModel.IsComposeProject)
            ? [.. solution.Projects.Where(p => WorkspaceModel.IsComposeProject(p.Path) && paths.Any(written => PathNames.Same(written, p.Path)))]
            : [];

    /// <summary>What the C# files written in place change of the folder's file-based programs: one that is a program now and
    /// was not, or the reverse, has the folder read again; one a program compiles (its own file, or one it includes) has the
    /// projects evaluated again, its directives being its project's.</summary>
    private (bool Made, bool Written) ProgramsChanged(IEnumerable<string> paths)
    {
        if (session.Workspace is not { } workspace)
        {
            return (false, false);
        }
        IReadOnlyList<ProjectModel> projects = Projects;
        bool written = false;
        foreach (string path in paths.Where(Passenger.Host.ProgramFiles.IsProgram))
        {
            bool known = projects.Any(p => p.IsProgram && PathNames.Same(p.Path, path));
            if (known != workspace.IsProgramNow(path, projects))
            {
                return (true, false);
            }
            written |= projects.Any(p => p.IsProgram && p.Holds(path));
        }
        return (false, written);
    }

    /// <summary>The open files a change names, or names a folder over (a folder moved, renamed or trashed is seen as that
    /// folder alone): each still there takes the disk's text, and its spelling where it was renamed in letter case alone;
    /// one gone follows its folder where a folder just come holds it as it was (a move, whose halves may be seen apart),
    /// else is awaited as a file deleted. With <paramref name="every"/> (changes lost) every open file is looked at so.</summary>
    private void FollowOpenFiles(IReadOnlySet<string> paths, bool every)
    {
        if (session.Folder is { } folder && !RemoteVolume.Reaches(folder))
        {
            // All is read again once the share is back.
            return;
        }
        List<string>? come = null;
        foreach (OpenDocument document in Editors.Documents.ToList())
        {
            // A file by any spelling its names take; a folder still there is named too as a file in it changes (Windows').
            bool named = every || paths.Contains(document.Path)
                || paths.Any(p => PathNames.Same(p, document.Path) || (PathNames.IsUnder(document.Path, p) && !RemoteVolume.FolderThere(p, unknown: true)));
            if (RemoteVolume.FileThere(document.Path, unknown: true))
            {
                database?.FileBack(document.Path);
                if (FollowSpelling(document, paths, every) || named)
                {
                    FollowDisk(document);
                }
                continue;
            }
            come ??= [.. paths.Where(p => RemoteVolume.FolderThere(p))];
            if (!FollowMove(document, come) && named)
            {
                AwaitReturn(document);
            }
        }
    }

    /// <summary>An open file renamed in letter case alone, or under a folder so renamed, where names ignore case (mv C1.cs
    /// c1.cs on macOS or Windows): still there by its old spelling, the change naming its new one, it follows the disk's;
    /// whether it did.</summary>
    private bool FollowSpelling(OpenDocument document, IReadOnlySet<string> paths, bool every)
    {
        if (!(every || paths.Any(p => PathNames.Within(document.Path, p))) || PathNames.Canonical(document.Path) is not { } spelled
            || string.Equals(spelled, document.Path, StringComparison.Ordinal) || !PathNames.Same(spelled, document.Path))
        {
            return false;
        }
        Editors.FollowSpelling(document, spelled);
        return true;
    }

    /// <summary>Whether an open file gone with a folder followed it to a folder just come, with the other open files in it:
    /// the highest folder over it that is gone is the one moved, and the new one holds the file as last loaded or saved.</summary>
    private bool FollowMove(OpenDocument document, IReadOnlyList<string> come)
    {
        string? moved = null;
        for (string? folder = Path.GetDirectoryName(document.Path); folder is not null && !RemoteVolume.FolderThere(folder, unknown: true); folder = Path.GetDirectoryName(folder))
        {
            moved = folder;
        }
        if (moved is null || come.FirstOrDefault(to => !PathNames.IsUnder(moved, to) && document.IsSavedAt(PathNames.Moved(document.Path, moved, to))) is not { } place)
        {
            return false;
        }
        Editors.FollowMove(moved, place);
        return true;
    }

    /// <summary>Files a program the IDE ran has just written (dotnet add package's project file): those open take the
    /// disk's text now, as the folder watcher would have them a moment later, so what ran it answers with them changed.</summary>
    public void FollowWritten(IEnumerable<string> paths)
    {
        HashSet<string> written = new(paths.Select(PathNames.Canonical), StringComparer.Ordinal);
        foreach (OpenDocument document in Editors.Documents.Where(d => written.Contains(d.Path) && RemoteVolume.FileThere(d.Path)).ToList())
        {
            FollowDisk(document);
        }
    }

    /// <summary>Each open file with nothing unsaved takes the disk's text now, whether or not the folder's watcher has told of it; one with
    /// edits is asked about as it is saved.</summary>
    private void TakeDisk()
    {
        foreach (OpenDocument document in Editors.Documents.Where(d => !d.IsModified && RemoteVolume.FileThere(d.Path)).ToList())
        {
            FollowDisk(document);
        }
    }

    /// <summary>Waits for the saves still landing of files the IDE just wrote (<see cref="EditorArea.LandedAsync(IEnumerable{string}, Action{Words}?)"/>),
    /// the status bar saying meanwhile which another program holds: why the first that never landed did not, or null once
    /// each has, so the change says what the disk holds in the words a write refused at once gets.</summary>
    private async Task<Exception?> UnlandedAsync(IEnumerable<string> paths) =>
        await EditorArea.LandedAsync(paths, waiting => status.Text = waiting) is [(_, Exception refused), ..] ? refused : null;

    /// <summary>As <see cref="UnlandedAsync(IEnumerable{string})"/> for the files not open a command wrote, within its recording,
    /// a file never written left out of its Undo (<see cref="CommandHistory.Recording.LandedAsync"/>).</summary>
    private async Task<Exception?> UnlandedAsync(CommandHistory.Recording recording) =>
        await recording.LandedAsync(waiting => status.Text = waiting) is [(_, Exception refused), ..] ? refused : null;

    /// <summary>Files the IDE itself is about to write on disk (a project's references or items, the solution's entries):
    /// those open with unsaved edits are saved first, so what is written holds the edits and no File Cache Conflict asks
    /// afterwards which of the two to keep, losing the other. Null once saved, else why not, and nothing is to be written.</summary>
    private Words? SaveBeforeWriting(IEnumerable<string> paths)
    {
        HashSet<string> writing = new(paths.Select(PathNames.Canonical), PathNames.Comparer);
        foreach (OpenDocument document in Editors.Documents.Where(d => d.IsModified && writing.Contains(d.Path)).ToList())
        {
            if (!Editors.Save(document))
            {
                return WindowWords.NotSavedFirst(document.Name);
            }
        }
        return null;
    }

    /// <summary>An open file changed on disk: its text is taken, or with unsaved edits the person is asked which to keep.</summary>
    private void FollowDisk(OpenDocument document)
    {
        if (document.IsWorkbook)
        {
            // Its tab holds no text to take: its table reads the file again.
            Tables.TableFile.For(document)?.Follow();
            return;
        }
        if (document.Asset is not null)
        {
            // Nor does a preview's: its picture or face is decoded again off the UI thread, the one shown kept until then.
            document.Reload();
            return;
        }
        if (ShareFiles.Is(document.Path))
        {
            IdeErrors.Observe(FollowShareAsync(document));
            return;
        }
        if (!document.ChangedOnDisk())
        {
            return;
        }
        if (!document.IsModified)
        {
            document.Reload();
        }
        else if (conflicted.Add(document))
        {
            IdeErrors.Observe(ResolveConflictAsync(document));
        }
    }

    /// <summary><see cref="FollowDisk"/> of a file on a share, read off the window's thread: what it holds is taken where nothing
    /// was typed or saved here meanwhile.</summary>
    private async Task FollowShareAsync(OpenDocument document)
    {
        using IDisposable held = BackgroundWork.Scope();
        if (document.Landing is { IsCompleted: false } landing)
        {
            await landing.Ended();
        }
        if (await document.WrittenOnShareAsync() is not { } read || !Editors.Documents.Contains(document) || document.Landing is { IsCompleted: false })
        {
            return;
        }
        if (!document.IsModified)
        {
            document.Reload(read);
        }
        else if (conflicted.Add(document))
        {
            IdeErrors.Observe(ResolveConflictAsync(document));
        }
    }

    /// <summary>An open file found gone: back within a moment, it takes the new text; still gone, it was deleted
    /// elsewhere and its tab goes, unless it holds edits that would go with it.</summary>
    private void AwaitReturn(OpenDocument document)
    {
        if (document.IsModified || !gone.Add(document))
        {
            return;
        }
        // Held while it waits, so a screenshot or a test finds the tab as the wait leaves it.
        IDisposable held = BackgroundWork.Scope();
        IdeErrors.Observe(Task.Delay(ComeBack).ContinueWith(_ =>
        {
            // A share that went meanwhile says nothing of its files: they are looked at again once it is back.
            bool said = File.Exists(document.Path) || RemoteVolume.Of(document.Path)?.Answers() != false;
            UiThread.Post(() =>
            {
                gone.Remove(document);
                if (!said || !Editors.Documents.Contains(document))
                {
                    return;
                }
                if (File.Exists(document.Path))
                {
                    FollowDisk(document);
                }
                else if (!document.IsModified && !WentWithSave(document) && database?.ConsoleOf(document.Path) is not { FileGone: true })
                {
                    Editors.CloseDeleted(document);
                }
            });
            held.Dispose();
        }, TaskScheduler.Default));
    }

    /// <summary>File Cache Conflict: the disk's version, or the edits made here, written over the disk's. Until it is
    /// answered the file is never saved, so the answer is the person's: closed unanswered, both stay as they are, and the
    /// file's next save asks again.</summary>
    private async Task ResolveConflictAsync(OpenDocument document)
    {
        try
        {
            bool? fromDisk = await AskConflict(document);
            if (fromDisk == true)
            {
                unsavedTexts!.LetGo([document]);
                if (!ShareFiles.Is(document.Path))
                {
                    document.Reload(overUnsaved: true);
                }
                else if (await document.WrittenOnShareAsync() is { } read)
                {
                    document.Reload(read);
                }
            }
            else if (fromDisk == false)
            {
                Editors.SaveOver(document);
            }
        }
        finally
        {
            conflicted.Remove(document);
        }
    }


    /// <summary>The question itself: true for Load File System Changes, false for Keep Memory Changes, null once closed
    /// unanswered. It comes on its own as another program writes the file, and either answer loses something, so no key
    /// typed for the editor answers it: Enter and Escape are Cancel.</summary>
    public Func<OpenDocument, Task<bool?>> AskConflict
    {
        get => askConflict ?? (async document => await new ChoiceDialog(WindowWords.FileCacheConflictTitle, WindowWords.FileCacheConflictAsked(document.Name),
            [WindowWords.LoadDiskChanges, WindowWords.KeepMemoryChanges], null).ShowDialog<Words?>(this) is { } answer ? answer == WindowWords.LoadDiskChanges : null);
        set => askConflict = value;
    }

    private Func<OpenDocument, Task<bool?>>? askConflict;
}
