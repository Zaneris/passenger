using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The open folder's trust (<see cref="WorkspaceTrust"/>): a folder opened untrusted runs none of its code, the
/// banner over the editors saying so with Trust Folder; one the person never answered for asks once as it opens
/// (<see cref="WorkspaceTrustDialog"/>), the answer kept in their state where the window keeps it, and changed or forgotten
/// in Settings' Trusted Folders. A folder in a Git repository is trusted with the repository, as each of these says. A
/// folder trusted here, in another window or through a parent, has its session begin at once what it held back, as an open
/// begins it; one whose trust is taken back holds back what it can, the banner naming what runs on.</summary>
public partial class MainWindow
{
    /// <summary>The trust question while it asks, else null.</summary>
    public WorkspaceTrustDialog? AskingTrust { get; private set; }

    /// <summary>What the banner over an untrusted folder says, null while it says nothing.</summary>
    public string? TrustSaid => TrustBanner.Said;

    private void AddTrust()
    {
        actions!.Add(new IdeAction(AppActions.TrustFolder, ActionTitles.TrustFolder, ActionGroups.Ide, _ => TrustFolder(session.Folder!))
        {
            WhyNot = context => context.ByAgent ? Refusals.TrustIsThePersons
                : session.Folder is null ? Refusals.NoFolder
                : session.Trusted ? Refusals.TrustedAlready
                : null,
            Words = ["Workspace Trust", "Restricted", "Safe Mode"],
            Works = AppActions.TrustFolder,
        });
        Explorer.TrustAsked += (_, _) => AskTrustAgain();
        TrustBanner.Link(actions[AppActions.TrustFolder]!.Title, () =>
        {
            if (session.Trusted && ProjectHeld() is { } held)
            {
                IdeErrors.Observe(AnswersTrustAsync(held));
                return;
            }
            Request(AppActions.TrustFolder);
        });
        Editors.ActiveChanged += (_, _) => SayTrust();
        Editors.Opened += (_, document) => document.Saved += (_, _) => SayTrust();
        EventHandler changed = (_, _) => UiThread.Post(() => IdeErrors.Observe(FollowTrustAsync()));
        WorkspaceTrust.Changed += changed;
        Closed += (_, _) => WorkspaceTrust.Changed -= changed;
    }

    /// <summary>The folders the person trusted as their state keeps them, read off the window's thread and taken in, before
    /// a folder opens; at once in a window keeping no state. One kept below the top of its Git repository was trusted
    /// before trusting it named the repository (<see cref="WorkspaceTrust.FolderToTrust"/>): it is forgotten instead, so
    /// the folder asks again, naming the repository, as it opens. One not trusted kept so is kept by the repository the
    /// question named.</summary>
    private async Task TakeKeptTrustAsync()
    {
        if (!keepsWorkspace)
        {
            return;
        }
        State.TrustState answers = await Store().Trust.ValueAsync();
        string[] taking = [.. answers.Trusted.Where(f => !WorkspaceTrust.Trusts(f))];
        if (taking.Length == 0 && answers.Untrusted.Count == 0)
        {
            return;
        }
        (string[] below, (string Folder, string Named)[] declined) = await BackgroundWork.Run(() =>
        {
            string[] widened = [.. taking.Where(f => !PathNames.Same(WorkspaceTrust.FolderToTrust(f), f))];
            WorkspaceTrust.Trust(taking.Except(widened, PathNames.Comparer));
            (string Folder, string Named)[] named = [.. answers.Untrusted.Select(f => (f, WorkspaceTrust.FolderToTrust(f)))];
            // None of a folder they said yes to itself, which was the last they said of it.
            WorkspaceTrust.Decline(named.Select(no => no.Named).Except(answers.Trusted, PathNames.Comparer));
            // Those trusted in a folder said no to, which the trust around that folder held until now.
            WorkspaceTrust.Trust(taking.Except(widened, PathNames.Comparer).Where(f => !WorkspaceTrust.Trusts(f)));
            return (widened, named.Where(no => !PathNames.Same(no.Folder, no.Named)).ToArray());
        });
        if (below.Length > 0)
        {
            IdeErrors.Write($"Trust kept of {Plural.Listed(below)}, below the top of a Git repository, forgotten: each asks again, naming its repository");
        }
        if (below.Length > 0 || declined.Length > 0)
        {
            State.TrustState kept = below.Aggregate(state!.Trust.Value, (now, folder) => now.Forgotten(folder));
            state.Trust.Set(declined.Aggregate(kept, (now, no) => now.Trusted.Contains(no.Named, PathNames.Comparer) ? now.Forgotten(no.Folder) : now.Forgotten(no.Folder).Declined(no.Named)));
        }
    }

    /// <summary>The window follows the trust of its folder (<see cref="FollowTrust"/>), one just trusted once its documents are in
    /// its .passenger (<see cref="State.StateStore.PlaceAsync"/>): the projects it keeps unloaded and the configurations it
    /// brings are there before anything of its code begins.</summary>
    private async Task FollowTrustAsync()
    {
        if (keepsWorkspace && session is { Folder: { } folder, Trusted: false } && WorkspaceTrust.Trusts(folder) && heldFolder?.Documents.InFolder == false)
        {
            using IDisposable held = BackgroundWork.Scope();
            foreach (OpenDocument edited in Editors.Documents.Where(d => d.IsModified && session.State is { } state && PathNames.IsUnder(d.Path, state.Folder)).ToList())
            {
                Editors.Save(edited);
            }
            KeepWorkspace();
            await Store().PlaceAsync(folder);
            if (Ended is not null)
            {
                return;
            }
        }
        FollowTrust();
    }

    /// <summary>A folder trusted since its session began (here, in another window, or a folder above it) has the session
    /// begin what it held back, and its XAML previews start; one whose trust was taken back has the session hold back what
    /// trusting began, and its previews end; the banner says what stands.</summary>
    private void FollowTrust()
    {
        if (session.Folder is { } folder && session.Trusted != WorkspaceTrust.Trusts(folder))
        {
            if (session.Trusted)
            {
                session.Untrust();
            }
            else
            {
                AskingTrust?.Close();
                session.Trust();
            }
            // Each preview runs the project's build, or said why it drew nothing: it starts again as the trust now stands.
            RestartPreviews(null);
            buildRun.FollowTrust();
            // The Unit Tests, NuGet and Problems windows say what the projects hold, which are read only while the folder is trusted.
            FindTests();
            nuget?.SayEmpty();
            ReadPackageSourcesAgain();
            ShowUncheckedProblems();
            // DB Deck's connections the folder's files name wait for its trust, their rows greyed meanwhile.
            databaseExplorer?.FollowTrust();
            IdeErrors.Observe(FollowRepositorySettingsAsync());
            IdeErrors.Observe(TeamFilesInAsync(folder));
            UpdateStatus();
        }
        // An open project file from outside the folder waits for its own folder's trust.
        session.MSBuild.ProjectsEvaluated();
        ShowTrust();
    }

    /// <summary>The banner over the editors says the open folder is untrusted, while it is, naming the Git repository its
    /// Trust Folder trusts where it is in one, and what the person started there runs on until it ends; the toolbar's
    /// buttons follow it as their actions do (<see cref="FollowActionButtons"/>), Build, Run, Debug and Profile greyed
    /// meanwhile saying why (<see cref="Untrusted"/>).</summary>
    private void ShowTrust()
    {
        SayTrust();
        Explorer.Tree.ShowTrust(session.Folder is not null && !session.Trusted);
        FollowActionButtons();
    }

    private void SayTrust() =>
        TrustBanner.Say(session.Folder is not { } folder ? null
            : session.Trusted ? ProjectHeld() is { } held ? Clauses.Below(Words.Verbatim(PathNames.Shown(held, null)), Refusals.Untrusted) : null
            : session.StillRunning() is { Count: > 0 } running ? Refusals.UntrustedRunsOn(running)
            : WorkspaceTrust.FolderToTrust(folder) is { } trusting && !PathNames.Same(trusting, folder) ? Refusals.UntrustedInRepository(trusting)
            : Refusals.Untrusted);

    /// <summary>The folder to trust of the file shown, where that is a project or a file-based program from outside the open,
    /// trusted folder whose own folder isn't trusted: the project isn't evaluated then (<see cref="MSBuild.MSBuildService"/>)
    /// and the program read as any loose file, without its directives (<see cref="CSharp.CSharpService"/>), which the banner
    /// says, its Trust Folder asking of that folder. Null for any other.</summary>
    private string? ProjectHeld() => Editors.Active is { OfNoFile: false, Path: { } path } shown && !WorkspaceTrust.Trusts(path)
        && (Passenger.Workspace.WorkspaceModel.IsProjectFile(path) || Passenger.Host.ProgramFiles.IsProgram(path)
            && Passenger.Host.ProgramFiles.Head(Enumerable.Range(0, shown.Text.Snapshot.LineCount).Select(line => shown.Text.Snapshot.GetLineText(line))).Count > 0)
            ? WorkspaceTrust.FolderToTrust(Path.GetDirectoryName(path)!)
            : null;

    /// <summary>The trust question for the open folder, asked by the person in the Explorer whatever they answered before.</summary>
    private void AskTrustAgain()
    {
        if (session is { Folder: { } folder, Trusted: false } && !AgentsOwn && AskingTrust is null)
        {
            IdeErrors.Observe(AnswersTrustAsync(folder));
        }
    }

    /// <summary>Settings' Trusted Folders put in force: each folder trusted there trusted, one in a Git repository with the
    /// repository (<see cref="WorkspaceTrust.FolderToTrust"/>), each no longer trusted taken back (every window of it holding
    /// back what trusting began, <see cref="FollowTrust"/>), and the answers kept as changed from those Settings showed, so
    /// another window's change meanwhile stays; the answers as now kept, for Settings to list.</summary>
    private State.TrustState ApplyTrust(State.TrustState from, State.TrustState to)
    {
        UiThread.Check();
        static bool In(IReadOnlyList<string> folders, string folder) => folders.Any(f => PathNames.Same(f, folder));
        State.TrustState kept = Store().Trust.Value;
        foreach (string forgotten in from.Trusted.Concat(from.Untrusted).Where(f => !In(to.Trusted, f) && !In(to.Untrusted, f)))
        {
            kept = kept.Forgotten(forgotten);
            WorkspaceTrust.Forget(forgotten);
        }
        foreach (string declined in to.Untrusted.Where(f => !In(from.Untrusted, f)))
        {
            kept = kept.StoppedTrusting(declined);
        }
        string[] trusting = [.. to.Trusted.Where(f => !In(from.Trusted, f)).Select(WorkspaceTrust.FolderToTrust)];
        foreach (string trusted in trusting)
        {
            kept = kept.With(trusted);
        }
        state!.Trust.Set(kept);
        foreach (string taken in from.Trusted.Where(f => !In(to.Trusted, f)))
        {
            WorkspaceTrust.TakeBack(taken);
        }
        WorkspaceTrust.Trust(trusting);
        WorkspaceTrust.Decline(kept.Untrusted);
        return kept;
    }

    /// <summary>Asks of a folder opened untrusted whether the person trusts it, unless they answered for it, or a folder
    /// above it, before: once the window shows, and never while it asks of it already, nor in an agent's own Passenger, where
    /// nobody is.</summary>
    private void AskTrust(string folder)
    {
        if (session.Trusted || AgentsOwn || (keepsWorkspace && Store().Trust.Value.Answered(folder)) || AskingTrust is { } asking && PathNames.Same(asking.Folder, folder))
        {
            return;
        }
        if (!IsVisible)
        {
            EventHandler? shown = null;
            shown = (_, _) =>
            {
                Opened -= shown;
                if (PathNames.Same(session.Folder ?? string.Empty, folder))
                {
                    AskTrust(folder);
                }
            };
            Opened += shown;
            return;
        }
        IdeErrors.Observe(AnswersTrustAsync(folder));
    }

    /// <summary>Asks whether the person trusts a folder about to open, so it opens on what its .passenger keeps, which is read
    /// for a trusted folder alone; false where they closed the question unanswered. True unasked where a folder opened there
    /// would ask nothing.</summary>
    private async Task<bool> AsksTrustFirstAsync(string folder)
    {
        if (WorkspaceTrust.Trusts(folder) || AgentsOwn)
        {
            return true;
        }
        IReadOnlyList<LinkAway> away = await LinksNotToldAsync(folder, CancellationToken.None);
        return (away.Count == 0 && keepsWorkspace && Store().Trust.Value.Answered(folder)) || await AnswersTrustAsync(folder, away);
    }

    /// <summary>The trust question asked over the window and its answer taken, naming what the folder's links lead to
    /// (<paramref name="away"/>) before it opens: whether there was one, or nobody was asked of a folder with none.</summary>
    private async Task<bool> AnswersTrustAsync(string folder, IReadOnlyList<LinkAway>? away = null)
    {
        AskingTrust?.Close();
        WorkspaceTrustDialog dialog;
        try
        {
            dialog = new WorkspaceTrustDialog(folder, away);
        }
        catch (AgentRefusedException)
        {
            // Opened by an agent's action, which asks the person nothing: the banner offers Trust Folder.
            return away is not { Count: > 0 };
        }
        AskingTrust = dialog;
        dialog.Closed += (_, _) =>
        {
            if (AskingTrust == dialog)
            {
                AskingTrust = null;
            }
            if (dialog.Answered is not null && away is { Count: > 0 })
            {
                KeepLinksTold(dialog.Trusting, away);
            }
            switch (dialog.Answered)
            {
                case TrustAnswer.Trusted:
                    TrustFolder(dialog.Trusting);
                    break;
                case TrustAnswer.ParentTrusted:
                    TrustFolder(dialog.Above ?? dialog.Trusting);
                    break;
                case TrustAnswer.Untrusted:
                    WorkspaceTrust.Decline(dialog.Trusting);
                    if (keepsWorkspace)
                    {
                        state!.Trust.Set(state.Trust.Value.Declined(dialog.Trusting));
                    }
                    break;
            }
        };
        await dialog.ShowDialog(this);
        return dialog.Answered is not null || WorkspaceTrust.Trusts(folder);
    }

    /// <summary>Done once the person answered whether the open folder is trusted, or closed the question, and the session
    /// follows the answer: whether it was asked; at once not where none shows, nor in a window nobody sees, where nobody
    /// answers.</summary>
    private async Task<bool> TrustAnsweredAsync()
    {
        if (AskingTrust is not { } asking || Unseen)
        {
            return false;
        }
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        asking.Closed += (_, _) => answered.TrySetResult();
        await answered.Task;
        await FollowTrustAsync();
        return true;
    }

    /// <summary>Trusts a folder, with every folder under it, one in a Git repository with the whole repository
    /// (<see cref="WorkspaceTrust.FolderToTrust"/>), kept in the person's state where the window keeps it: every window's
    /// session of it begins what it held back (<see cref="FollowTrust"/>). Refused where an agent's input into the window
    /// asked for it, or started the work that does (<see cref="RefusedToAgentsInput"/>), the status bar saying why.</summary>
    private void TrustFolder(string folder)
    {
        UiThread.Check();
        if (RefusedToAgentsInput(Refusals.TrustIsThePersons))
        {
            return;
        }
        string trusted = WorkspaceTrust.FolderToTrust(folder);
        if (keepsWorkspace)
        {
            state!.Trust.Set(state.Trust.Value.With(trusted));
        }
        WorkspaceTrust.Trust(trusted);
    }
}
