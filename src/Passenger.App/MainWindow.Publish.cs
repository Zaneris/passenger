using System.Globalization;
using System.Xml;
using Avalonia.Controls;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;
using Passenger.Workspace;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>Publish… and Publish Again: the chosen project (the Explorer's, the file shown's, or the solution's one app)
/// published to a folder or as its container image with a publish profile of its own, the SDK's .pubxml, which the Publish
/// dialog makes and changes as one step of global undo, asking before it changes a file there; an AppHost through its own
/// publishers, their files landed in its folder as one more step of it; the publish itself is the session's
/// <see cref="BuildRunController"/>'s, in the Build window. Publish Again publishes a project with the profile (an AppHost
/// to the folder, a game by the export) it last published with, kept with the folder.</summary>
public partial class MainWindow
{
    /// <summary>The Publish dialog open over the window, or null.</summary>
    public PublishDialog? PublishDialog { get; private set; }

    /// <summary>The Publish dialog of an AppHost open over the window, or null.</summary>
    public AppHostPublishDialog? AppHostPublishDialog { get; private set; }

    /// <summary>The publish the Publish dialog or Publish Again started last, with how it ended once it has; null from the
    /// dialog's opening until one starts.</summary>
    public Task<BuildOutcome>? LastPublish { get; private set; }

    private void AddPublishing()
    {
        // A Godot project's game is exported through its presets, a Unity project's players by platform, any other project published through its profiles.
        actions!.Add(new IdeAction(A.Publish, ActionTitles.Publish, ActionGroups.Build, c =>
        {
            if (GodotExportOf(c) is { } game)
            {
                ShowGodotExport(game, null);
            }
            else if (UnityExportOf(c) is { } unity)
            {
                ShowUnityExport(unity);
            }
            else
            {
                string project = PublishTarget(c).Project!.Path;
                if (Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { IsAspireHost: true })
                {
                    ShowAppHostPublish(project);
                }
                else
                {
                    ShowPublish(project);
                }
            }
        })
        {
            WhyNot = c => Untrusted() ?? PublishMeant(c).Why,
            TitleIn = c => c.ExplorerRow is null && PublishMeant(c).Place is { } place ? ActionTitles.PublishNamed(NameOfPublished(place)) : ActionTitles.Publish,
            Menus = [new MenuPlace("Build", 2, 0)],
            Words = ["dotnet publish", "Publish Profile", "Deploy", "Export", "Godot Export Presets", "Unity Player", "Build Profiles", "Container Image", MSBuildNames.PublishContainer, "aspire publish", "Docker Compose"],
            Works = A.Publish,
        });
        actions.Add(new IdeAction(A.PublishAgain, ActionTitles.PublishAgain, ActionGroups.Build, c => IdeErrors.Observe(PublishAgainAsync(c)))
        {
            WhyNot = c => Untrusted() ?? AgainTarget(c).Why,
            TitleIn = c => AgainTarget(c) is { Place: { } place, Again: { } again } ? ActionTitles.PublishAgainNamed(project: NameOfPublished(place), profile: again.With) : ActionTitles.PublishAgain,
            Menus = [new MenuPlace("Build", 2, 1)],
            Words = ["Republish", "dotnet publish"],
            Works = A.Publish,
        });
    }

    /// <summary>The project Publish publishes: the one meant (<see cref="ProjectsMeant"/>), else, where nothing there names one, the
    /// solution's one project that publishes; or why there is none, or it does not publish.</summary>
    private (ProjectModel? Project, Words? Why, bool Unsaid) PublishTarget(ActionContext context)
    {
        MeantProjects meant = ProjectsMeant(context);
        if (meant.Projects.Count > 1)
        {
            return (null, LaunchWords.ChooseOnePublishes, false);
        }
        if (meant.One is { } project)
        {
            return PublishProfiles.WhyNot(project) is { } why ? (null, why, false) : (project, null, false);
        }
        if (!meant.Unsaid)
        {
            return (null, meant.Why, false);
        }
        List<ProjectModel> publishable = [.. Projects.Where(p => PublishProfiles.WhyNot(p) is null)];
        return publishable.Count == 1 ? (publishable[0], null, true)
            : (null, publishable.Count == 0 ? LaunchWords.NothingPublishes : LaunchWords.NoPublishChosen, true);
    }

    /// <summary>What Publish is of: a Godot game's or Unity project's folder, which it exports, else a project's file; or why
    /// there is none (<see cref="PublishTarget"/>).</summary>
    private (string? Place, Words? Why, bool Unsaid) PublishMeant(ActionContext context)
    {
        if ((GodotExportOf(context) ?? UnityExportOf(context)) is { } exported)
        {
            return (exported, null, false);
        }
        (ProjectModel? project, Words? why, bool unsaid) = PublishTarget(context);
        return (project?.Path, why, unsaid);
    }

    /// <summary>What was published as words name it: its project, a Godot or Unity project without one by its folder.</summary>
    private string NameOfPublished(string place) =>
        (Projects.FirstOrDefault(p => PathNames.Same(p.Path, place)) ?? Projects.FirstOrDefault(p => p.GodotFolder is { } game && PathNames.Same(game, place)))?.Shown ?? Path.GetFileName(place);

    /// <summary>A publish done again: what it is published with (its profile, the folder of an AppHost's files, a preset or a
    /// platform) and what starts it.</summary>
    private sealed record PublishedBefore(Words With, Func<Task<BuildOutcome>> Publish);

    /// <summary>What a project, or a game by its folder, was last published with; null for one never published.</summary>
    private PublishedBefore? PublishedWith(string place) =>
        session.Publishing.GodotBuiltBy(place) is { } game ? new(Words.Verbatim(game.Preset), () => buildRun.ExportGodotAsync(game))
            : session.Publishing.UnityBuiltBy(place) is { } player ? new(Words.Verbatim(player.Platform.Name), () => buildRun.ExportUnityAsync(player))
            : session.Publishing.ProfileOf(place) is { } profile ? new(Words.Verbatim(profile), () => buildRun.PublishAsync(new PublishRequest(place, profile)))
            : session.Publishing.OutputOf(place) is { } folder ? new(Words.Verbatim(PathNames.Shown(folder, Folder)), () => buildRun.PublishAsync(new PublishRequest(place, null)))
            : null;

    /// <summary>What Publish Again publishes: what Publish would, with what it was last published with, never another in its
    /// place; what was published last only where nothing there names a project. Else why there is nothing to publish again.</summary>
    private (string? Place, PublishedBefore? Again, Words? Why) AgainTarget(ActionContext context)
    {
        (string? meant, Words? why, bool unsaid) = PublishMeant(context);
        Words publish = actions![A.Publish]!.Title;
        if (unsaid && session.Publishing.Last is { } last && StandsHere(last) && PublishedWith(last) is { } before)
        {
            return (last, before, null);
        }
        return meant is null ? (null, null, unsaid ? LaunchWords.NothingPublishedYet(publish) : why)
            : PublishedWith(meant) is { } again ? (meant, again, null)
            : (null, null, LaunchWords.NotPublishedYet(project: NameOfPublished(meant), action: publish));

        bool StandsHere(string place) => Projects.Any(p => PathNames.Same(p.Path, place) || p.GodotFolder is { } game && PathNames.Same(game, place))
            || session.Workspace is { } workspace && (workspace.Unity is { } unity && PathNames.Same(unity, place) || workspace.GodotGames.Contains(place, PathNames.Comparer));
    }

    private async Task PublishAgainAsync(ActionContext context)
    {
        if (AgainTarget(context) is { Again: { } again, Why: null })
        {
            await (LastPublish = again.Publish());
        }
    }

    /// <summary>The Publish dialog over a project: its profiles, the one it last published with chosen; Publish saves the
    /// profile and publishes with it. Null, saying why, for a project that does not publish.</summary>
    public PublishDialog? ShowPublish(string project)
    {
        if (Folder is not { } open || Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is not { } model)
        {
            Refuse(session.WhyNotLoaded(project));
            return null;
        }
        if (PublishProfiles.WhyNot(model) is { } why)
        {
            status.Text = why;
            return null;
        }
        WorkspaceModel? workspace = session.Workspace;
        PublishDialog? shown = null;
        PublishDialog dialog = shown = new PublishDialog(model, open, session.Publishing.ProfileOf(model.Path),
            (profile, configuration, framework, runtime, cancel) =>
                PublishProfiles.EvaluateAsync(open, model.Path, PublishProfiles.Globals(workspace, model, profile, configuration, framework, runtime), cancel),
            session.Packages, choice => SaveProfileAsync(choice, shown!))
        {
            Beforehand = session.AotProblems.BeforePublish(model.Path),
            WithoutAotLinker = session.Publishing.GoesWithoutAotLinker(model.Path),
            GoWithoutAotLinker = goes => session.Publishing.GoWithoutAotLinker(model.Path, goes),
            Busy = () => IsBuilding ? LaunchWords.PublishOnceBuilt(Refusals.Building) : null,
        };
        return Publishing(dialog, () => PublishDialog, shown => PublishDialog = shown);
    }

    /// <summary>The Publish dialog over an AppHost: the step it runs, publish or one of the deploy steps the AppHost declares
    /// (read from it as the dialog opens), and the folder its files land in, the one it published to last chosen; Publish
    /// runs the step there.</summary>
    public AppHostPublishDialog? ShowAppHostPublish(string project)
    {
        if (Folder is not { } open)
        {
            Refuse(Refusals.NoFolder);
            return null;
        }
        Containers.ContainerEngine engine = session.Containers.Engine;
        // Its steps run as the build configuration chosen gives it, its listing too.
        IReadOnlyList<string> configured = session.Workspace?.ConfigurationArgumentsFor(project) ?? [], listed = session.Workspace?.BuildArgumentsFor(project) ?? [];
        Func<CancellationToken, Task<Passenger.App.Aspire.DeployOffer>>? readSteps = Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { IsAspireHost: true } host
            ? cancel => ReadDeployStepsAsync(host, listed, engine, cancel)
            : null;
        AppHostPublishDialog dialog = new(project, open, session.Publishing.OutputOf(project), readSteps, configured, session.ProjectShown(project))
        {
            Busy = () => IsBuilding ? LaunchWords.PublishOnceBuilt(Refusals.Building) : null,
        };
        return Publishing(dialog, () => AppHostPublishDialog, shown => AppHostPublishDialog = shown);
    }

    /// <summary>A Publish dialog shown over the window, held through <paramref name="hold"/> while it is open: its request,
    /// once given, published by the session's builds as they stood when it opened, unless the session has ended since.</summary>
    private T Publishing<T>(T dialog, Func<T?> held, Action<T?> hold) where T : Window
    {
        hold(dialog);
        LastPublish = null;
        dialog.Closed += (_, _) =>
        {
            if (held() == dialog)
            {
                hold(null);
            }
        };
        BuildRunController publishing = buildRun;
        IdeErrors.Observe(PublishAfterAsync());
        return dialog;

        async Task PublishAfterAsync()
        {
            if (await dialog.ShowDialog<PublishRequest?>(this) is { } request && !session.IsEnded)
            {
                await (LastPublish = publishing.PublishAsync(request));
            }
        }
    }

    /// <summary>An AppHost's deploy steps read from it, as its build reads the files once their saves have landed; none
    /// while another build runs, whose files the AppHost's own build would take from under it.</summary>
    private async Task<Passenger.App.Aspire.DeployOffer> ReadDeployStepsAsync(ProjectModel host, IReadOnlyList<string> configured, Containers.ContainerEngine engine,
        CancellationToken cancel)
    {
        if (IsBuilding)
        {
            return new Passenger.App.Aspire.DeployOffer([], LaunchWords.StepsReadOnceBuilt(Refusals.Building));
        }
        if (await EditorArea.LandedAsync(null, cancel) is { } unlanded)
        {
            return new Passenger.App.Aspire.DeployOffer([], unlanded);
        }
        return await Passenger.App.Aspire.AppHostSteps.OfferAsync(host, configured, engine, cancel);
    }

    /// <summary>Lands the files a folder holds in another (an AppHost's publishers' output, in the order of their paths), each
    /// byte for byte, whatever it holds: those in the open folder as one command of global undo named by the title
    /// (<see cref="LandInFolderAsync"/>), a file there already written over, but for what a person filled in of a .env
    /// (<see cref="PublishedEnv"/>); any other folder's with <see cref="AtomicFile.Write"/>. The files written, or why not.</summary>
    private async Task<(IReadOnlyList<string> Written, Words? Problem)> LandFilesAsync(string from, string to, Words title)
    {
        List<(string From, string To)> files;
        try
        {
            files = [.. Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                .Select(file => (file, Path.Combine(to, Path.GetRelativePath(from, file))))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ([], RefusedException.Of(error));
        }
        List<string> written = [.. files.Select(file => file.To)];
        if (files.Count == 0)
        {
            return ([], null);
        }
        string[] filledIn = [.. written.Where(DotEnvFiles.Is)];
        if (SaveBeforeWriting(filledIn) is { } unsaved)
        {
            return ([], unsaved);
        }
        if (await UnlandedAsync(filledIn) is { } unlanded)
        {
            return ([], RefusedException.Of(unlanded));
        }
        try
        {
            return await LandTakenAsync(await BackgroundWork.Run(() => PublishedEnv.Filled(files, from)), written, to, title);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ([], RefusedException.Of(error));
        }
        finally
        {
            await BackgroundWork.Run(() => PublishedEnv.Forget(from));
        }
    }

    private async Task<(IReadOnlyList<string> Written, Words? Problem)> LandTakenAsync(IReadOnlyList<(string From, string To)> files, IReadOnlyList<string> written, string to, Words title)
    {
        if (Folder is { } open && (PathNames.IsUnder(to, open) || PathNames.Same(to, open)))
        {
            return await LandInFolderAsync(files, to, title) is { } refused ? ([], refused) : (written, null);
        }
        try
        {
            foreach ((string source, string target) in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                AtomicFile.Write(target, await File.ReadAllBytesAsync(source));
            }
            return (written, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ([], RefusedException.Of(error));
        }
    }

    /// <summary>Files landed in the open folder as one command of global undo, written off the window's thread in their turn,
    /// those open with unsaved edits saved first: an open file's text takes what landed as a step of its own, and every other
    /// is kept whole (<see cref="LandedFiles"/>), so Undo and Redo put back each byte. Null once landed, else why not, all of
    /// it taken back.</summary>
    private async Task<Words?> LandInFolderAsync(IReadOnlyList<(string From, string To)> files, string to, Words title)
    {
        IReadOnlyList<string> paths = [.. files.Select(file => file.To)];
        using CommandHistory.Recording made = Editors.Commands.RecordWrites(title);
        if (await made.ClearAsync(paths) is { } held)
        {
            return held;
        }
        if (SaveBeforeWriting(paths) is { } unsaved)
        {
            return unsaved;
        }
        HashSet<string> shown = new(paths.Where(path => Editors.Find(path) is { HoldsText: true }), PathNames.Comparer);
        foreach (string path in shown)
        {
            made.Watch(path);
        }
        string state = StateFolder;
        string aside = MadeFolders.Aside(state, to);
        LandedFiles landed = new(aside);
        Dictionary<string, bool> stood = Standing(paths);
        Words? refused = await Editors.Commands.InTurnAsync(title, paths, wrote =>
        {
            MadeFolders.Sweep(state);
            return landed.Land(files, shown, wrote);
        });
        FollowWritten(paths);
        refused ??= await UnlandedAsync(paths) is { } unlanded ? RefusedException.Of(unlanded) : null;
        Followed(stood, [], paths);
        if (landed.Paths.Count > 0)
        {
            made.Also(LandedPart(landed, aside, title));
        }
        if (refused is null)
        {
            return null;
        }
        Words said = await made.TakenBackAsync(refused);
        MadeFolders.Forget(aside);
        return said;
    }

    /// <summary>What Undo and Redo put of files landed whole, while each is as the command left it and none open holds edits.</summary>
    private CommandHistory.Part LandedPart(LandedFiles landed, string aside, Words title) =>
        new(Plural.Listed(Words.Names(landed.Paths.Select(Path.GetFileName).OfType<string>())),
            _ => landed.Paths.Select(Editors.Find).FirstOrDefault(open => open is { IsModified: true }) is { } edited ? EditorWords.EditsNotSaved(edited.Name) : null,
            redo => PutLandedAsync(landed, title, redo))
        {
            Read = redo => BackgroundWork.Run(() => landed.Unlike(redo)),
            Dropped = () => MadeFolders.Forget(aside),
            First = true,
        };

    /// <summary>Files landed whole put as they were before their command (or after it, given true), off the window's thread
    /// in their turn, then followed: what came or went, a tab taking what it now holds, or closing with a file gone. Null
    /// once put, else why not, none of them changed.</summary>
    private async Task<Words?> PutLandedAsync(LandedFiles landed, Words title, bool redo)
    {
        IReadOnlyList<string> paths = landed.Paths;
        if (await Editors.ClearAsync(paths) is { } held)
        {
            return held;
        }
        Dictionary<string, bool> stood = Standing(paths);
        Words? refused = await Editors.Commands.InTurnAsync(redo ? EditorWords.RedoNamed(title) : EditorWords.UndoNamed(title), paths, wrote => landed.Put(redo, wrote));
        refused ??= await UnlandedAsync(paths) is { } unlanded ? RefusedException.Of(unlanded) : null;
        FollowWritten(paths);
        foreach (Passenger.App.Workspace.OpenDocument gone in paths.Where(path => !File.Exists(path)).Select(Editors.Find).OfType<Passenger.App.Workspace.OpenDocument>().ToList())
        {
            Editors.CloseDeleted(gone);
        }
        Followed(stood, [], paths);
        return refused;
    }

    /// <summary>The number a profile's version counts to, kept in it once published: what came of the publish, so no step of Undo,
    /// which would have the next publish take a number people have already.</summary>
    private async Task<Words?> KeepCountAsync(string file, int number)
    {
        try
        {
            return await ChangeFileAsync([file], () =>
            {
                FileText had = FileText.Load(file)!;
                FileText.SaveOver(file, had, PubXml.Apply(had.Text, [(MSBuildNames.ApplicationRevision, number.ToString(CultureInfo.InvariantCulture))]));
                return null;
            }, into: null);
        }
        catch (XmlException error)
        {
            return RefusedException.Of(error);
        }
    }

    /// <summary>Writes a profile as the Publish dialog asks, as one step of global undo: a new one made, one there changed in
    /// place (what else it says kept, its encoding and line breaks too) once the person agrees, nothing written when nothing
    /// changed. Null once written and landed, else why not.</summary>
    private async Task<Words?> SaveProfileAsync(PublishChoice choice, Window owner)
    {
        string file = choice.File;
        string shownName = Path.GetFileName(file);
        if (SaveBeforeWriting([file]) is { } unsaved)
        {
            return LaunchWords.ProfileNotSaved(shownName, unsaved);
        }
        FileText? had = File.Exists(file) ? FileText.Load(file) : null;
        if (had is not null && !choice.Changed && !choice.Replacing)
        {
            return null;
        }
        string text;
        try
        {
            bool fresh = choice.Replacing || had is null;
            text = PubXml.Apply(fresh ? PubXml.Empty : had!.Text,
                PublishProfiles.Properties(choice.Options, choice.Before, fresh ? new Dictionary<string, string>() : choice.Raw, choice.MultiTargeted, fresh, choice.Older));
        }
        catch (XmlException error)
        {
            return LaunchWords.ProfileXmlUnread(shownName, RefusedException.Of(error));
        }
        if (had is not null && had.Text == text)
        {
            return null;
        }
        if (had is not null && !await AskOverAsync(owner, LaunchWords.ProfileTitle,
            choice.Replacing ? LaunchWords.ProfileReplaceAsked(shownName, choice.Profile) : LaunchWords.ProfileSaveAsked(shownName),
            choice.Replacing ? LaunchWords.ReplaceAnswer : LaunchWords.SaveAnswer))
        {
            return LaunchWords.ProfileLeft(shownName);
        }
        // What was asked about is what is written over: a change made while the question was open is never lost.
        if (had is not null && SaveBeforeWriting([file]) is { } unsavedSince)
        {
            return LaunchWords.ProfileNotSaved(shownName, unsavedSince);
        }
        if (had is not null && (File.Exists(file) ? FileText.Load(file)?.Text : null) != had.Text)
        {
            return LaunchWords.ProfileChangedMeanwhile(shownName);
        }
        if (await ChangeFileAsync(LaunchWords.SavePublishProfileCommand(choice.Profile), [file], () =>
        {
            _ = had is null ? FileText.SaveNew(file, text) : FileText.SaveOver(file, had, text);
            return null;
        }) is { } refused)
        {
            return LaunchWords.ProfileNotWritten(shownName, refused);
        }
        status.Text = LaunchWords.ProfileSaved(choice.Profile, Path.GetFileNameWithoutExtension(choice.Project));
        return null;
    }

    /// <summary>Asks as <see cref="Confirm"/> does, over the dialog that asks.</summary>
    private Task<bool> AskOverAsync(Window owner, Words title, Words text, Words yes) =>
        confirm is { } answer ? answer(title.Shown, text.Shown, yes.Shown) : new ConfirmDialog(title, text, yes) { Lasting = false }.AskAsync(owner);
}
