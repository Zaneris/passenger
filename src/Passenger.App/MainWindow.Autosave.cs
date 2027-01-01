using Avalonia.Controls;
using Avalonia.Threading;
using Passenger.App.Database;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Autosave: an edit is never lost and closing never asks. Every changed file is saved before the window
/// closes (quitting included) or another folder opens, and, each as Settings says, when the focus goes to another
/// program or to the terminal and once the IDE has been idle a while. Nor is a character the file's encoding cannot
/// hold: the file is saved as UTF-8 instead, and the status bar says so. A file whose folder another program moved or
/// deleted is never written back there but by the person's Save, which the status bar says.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer idleSave = new();

    /// <summary>Whether the window closes, all asked and answered.</summary>
    private bool savesNoMore;

    /// <summary>Whether changed files are saved without being asked; off for a screenshot, which only looks.</summary>
    public bool Autosaves { get; set; } = true;

    private void AddAutosave()
    {
        idleSave.Tick += (_, _) =>
        {
            idleSave.Stop();
            if (settings.SaveWhenIdle)
            {
                Autosave();
            }
        };
        // Leaving Passenger saves (OnLeft), as does going to its terminal; going to one of its own windows does not.
        Editors.Opened += (_, document) => document.Text.Changed += (_, _) => RestartIdleSave();
        Editors.Opened += (_, document) => document.Converted += (_, message) => status.Text = message;
    }

    private void SaveOnLeaving()
    {
        if (settings.SaveOnDeactivation)
        {
            Autosave();
        }
    }

    private void RestartIdleSave()
    {
        idleSave.Stop();
        if (settings.SaveWhenIdle && Editors.Documents.Any(d => d.IsModified))
        {
            idleSave.Interval = TimeSpan.FromSeconds(Math.Max(1, settings.IdleSeconds));
            idleSave.Start();
        }
    }

    /// <summary>Saves before anything else hears of the close (but one refused to an agent's input, <see cref="CloseRefused"/>, or asked about
    /// first, <see cref="ConfirmFirst"/>), a save still landing holding it (<see cref="CloseLandedAsync"/>) unless it is a share's whose text is kept, and asks about what it would lose or
    /// stop: text no file takes (<see cref="CloseUnsavedAsync"/>), a repository Git changes or files a change writes (<see cref="FinishedAsync"/>), programs Hot Reload changed, runs Detach let go of, database changes
    /// not written and a class diagram not saved (<see cref="CloseAskedAsync"/>). The system's end of the session it asks
    /// only of text Local History does not keep (<see cref="KeepUnsavedAtEnd"/>), its end of Passenger of nothing (<see cref="SystemEnd.Asked"/>).</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (CloseRefused())
        {
            e.Cancel = true;
            return;
        }
        if (ConfirmFirst(e) is { } asking)
        {
            e.Cancel = true;
            IdeErrors.Observe(asking);
            return;
        }
        // Nobody is at an agent's own IDE to ask, nor does the system's shutdown wait for an answer: its close stops them unasked.
        bool system = SystemEnd.Ends(e);
        // Passenger's quit (File, Exit; Restart to Update) and the system's (the application menu's Quit) keep each solution.
        bool quit = PassengerApp.Quitting || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown;
        // What is typed in place and not entered goes into its file first, or the window stays open saying why it can't.
        if (system)
        {
            // The system waits for nothing: a form's item, which its designer tries first, is let go of.
            TakeTypedCell();
        }
        else if (TakeTyped() is { } making)
        {
            e.Cancel = true;
            IdeErrors.Observe(CloseAskedAsync(() => making, quit));
            return;
        }
        if (Autosaves && !(Editors.SaveAll(new HashSet<OpenDocument>(conflicted.Concat(leftUnsaved))) && conflicted.Count == 0))
        {
            // The session ends with the text kept for the next start; only one that is not is worth holding it up.
            if (!(system && KeepUnsavedAtEnd()) && !SystemEnd.Asked)
            {
                e.Cancel = true;
                IdeErrors.Observe(CloseUnsavedAsync(quit));
                return;
            }
        }
        List<OpenDocument> landing = [.. Editors.Documents.Where(d => d.Landing is { IsCompleted: false })];
        // A share whose host is away would hold the close for as long as the system tries it: its text is kept, for the next start.
        if (landing.Count > 0 && !(landing.All(d => ShareFiles.Is(d.Path)) && NotKeptAtClose(landing).Count == 0))
        {
            e.Cancel = true;
            IdeErrors.Observe(CloseLandedAsync([.. landing.Select(d => d.Landing!)], quit));
            return;
        }
        if (!system && (closeWaits?.Work ?? LeftHalfDone(quit)) is { } work)
        {
            e.Cancel = true;
            IdeErrors.Observe(closeWaits is { } waits ? StopAskedAsync(work, waits.Stops, quit) : CloseAskedAsync(() => FinishedAsync(work, quit), quit));
            return;
        }
        if (!system && AsksOfHeld)
        {
            e.Cancel = true;
            IdeErrors.Observe(CloseAskedAsync(() => StopHeldAskedAsync(HeldByLeaving(), quit ? WindowWords.StopAndQuit : WindowWords.StopAndClose, quit ? Quitting : LeavingWindow), quit));
            return;
        }
        // The containers of runs Detach let go of: stopped with the folder, or left running as the person's.
        if (!system && AsksOfLetGo)
        {
            e.Cancel = true;
            IdeErrors.Observe(CloseAskedAsync(() => LetGoAskedAsync(quit ? Quitting : LeavingWindow), quit));
            return;
        }
        // A table's changes not submitted and a console's open transaction: written, or dropped, as the person answers.
        if (!system && AsksOfDatabase)
        {
            e.Cancel = true;
            IdeErrors.Observe(CloseAskedAsync(() => DatabaseAskedAsync(quit ? DatabaseWords.AsPassengerQuits : DatabaseWords.AsWindowCloses), quit));
            return;
        }
        if (!system && HoldsNewDiagram)
        {
            e.Cancel = true;
            IdeErrors.Observe(CloseAskedAsync(() => DiagramAskedAsync(), quit));
            return;
        }
        // Last, as what it agrees to ends with the window and nothing more is asked.
        if (!system && AsksOfTerminal)
        {
            e.Cancel = true;
            IdeErrors.Observe(CloseAskedAsync(() => TerminalAskedAsync(quit ? Quitting : LeavingWindow), quit));
            return;
        }
        quitting = quit;
        savesNoMore = true;
        unsavedTexts!.Stop();
        SystemEnd.Closing(e);
        base.OnClosing(e);
    }

    /// <summary>The window was closed while saves another program held their files against were still landing: it closes
    /// once they have, its thread free meanwhile, saving what was typed since, or asks about the changes of those that
    /// never did (<see cref="CloseUnsavedAsync"/>).</summary>
    private async Task CloseLandedAsync(IReadOnlyList<Task<bool>> landing, bool quit)
    {
        bool[] landed;
        ClosesLater = true;
        try
        {
            landed = await Task.WhenAll(landing);
        }
        finally
        {
            ClosesLater = false;
        }
        if (landed.Contains(false))
        {
            await CloseUnsavedAsync(quit);
        }
        else if (quit)
        {
            PassengerApp.Answered(carryOn: true);
        }
        else
        {
            CloseAsAnswered();
        }
    }

    /// <summary>File, Save (the file shown as it is pressed, its form's others with a design) or Save All: each changed file
    /// first gets what Settings ask of a save (Run eslint --fix on save, then Prettier's Run on save, or a GDScript's Reformat
    /// on save, else Reformat on save), which an explicit save runs and autosave never does, each one undoable edit. All are saved
    /// whatever came of those, a file Reformat on save left as it was said once, and what runs then takes the edits that wait. An agent's ide_action that ran it answers
    /// once its saves have landed (<see cref="ActionWork.Unseen"/>), the person seeing nothing of it.</summary>
    private async Task SaveExplicitly(bool all)
    {
        using Working underWay = work.Unseen(all ? AppActions.SaveAll : AppActions.Save);
        // An agent's ide_action saves too, whose C# waits for its run_hot_reload.
        bool persons = !AgentActs;
        OpenDocument? pressed = all ? null : Editors.Active?.Saves;
        if (pressed is not null)
        {
            TakeUnsavedOnceGone(pressed);
        }
        List<OpenDocument> saving = all ? [.. Editors.Documents.Where(d => d.IsModified)] : pressed is { IsModified: true } ? [pressed, .. FormUnsaved(pressed)] : FormUnsaved(pressed);
        Words? held = await Editors.ClearAsync([.. saving.Select(d => d.Path)]);
        if (held is not null)
        {
            // The rest are saved as asked, those held left as they are.
            status.Text = held;
            saving.RemoveAll(d => Editors.HeldElsewhere(d.Path) is not null);
        }
        List<Words> unformatted = [];
        BackgroundWork.Begin();
        try
        {
            foreach (OpenDocument document in saving.Where(d => Editors.Documents.Contains(d)).ToList())
            {
                try
                {
                    if (await assist.BeforeSave(document) is { } why)
                    {
                        unformatted.Add(why);
                    }
                }
                catch (Exception error)
                {
                    // The save goes on without what failed, which IDE Internal Errors shows.
                    IdeErrors.Report(error);
                }
            }
            if (unformatted.Count > 0)
            {
                status.Text = unformatted.Count == 1 ? unformatted[0] : WindowWords.FirstAndMore(unformatted[0], unformatted.Count - 1);
            }
            if (all && held is null)
            {
                Editors.SaveAll(asked: true);
            }
            else
            {
                foreach (OpenDocument document in saving.Where(d => d.IsModified))
                {
                    Editors.SaveAsked(document);
                }
            }
        }
        finally
        {
            BackgroundWork.End();
        }
        if (held is not null || saving.Any(d => d.IsModified && Editors.Documents.Contains(d)))
        {
            Cue(SoundCue.SaveRefused);
        }
        else if (persons && (all || pressed is not null && ReachesPrograms(pressed.Path) || saving.Any(d => ReachesPrograms(d.Path))))
        {
            SavedByPerson();
        }
        if (ActionWork.Heard is not null)
        {
            await EditorArea.LandedAsync(saving.Select(d => d.Path), null);
        }
        AskHotReload(saving);
        // Not held while the person is asked, so a screenshot or a test finds the question.
        await SaveReadOnlyAsync(saving);
    }

    /// <summary>Saves every changed file but those awaiting a File Cache Conflict answer, unless this window does not
    /// autosave or closes: text its share never took is kept for the next start by then, and the pause or the leaving that
    /// saves may come after. Whether nothing was left unsaved.</summary>
    private bool Autosave() => savesNoMore || !Autosaves || (Editors.SaveAll(conflicted) && conflicted.Count == 0);

    /// <summary>Whether one of Passenger's own windows has the focus (this one, a dialog over it, another window).</summary>
    private bool OwnWindowActive() =>
        IsActive || OwnedWindows.Any(w => w.IsActive)
        || (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
            && desktop.Windows.Any(w => w.IsActive));
}
