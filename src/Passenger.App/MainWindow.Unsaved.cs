using Passenger.App.Editors;
using Passenger.App.History;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Text typed and never saved, as Passenger or the system ended first: Local History has it as last kept (<see
/// cref="UnsavedTexts"/>), and the file says so under its tabs as it opens, or the window over the editors for one no tab
/// shows (deleted since, its folder gone and back). Compare shows it beside the file now; Put It Back, only while the file on
/// disk is as it was then, puts it in the editor as one undoable step, unsaved; Hide leaves it among the file's versions.</summary>
public partial class MainWindow
{
    private UnsavedTexts? unsavedTexts;

    /// <summary>What Local History is kept of the window's changed files until a save takes them.</summary>
    public UnsavedTexts UnsavedTexts => unsavedTexts!;

    /// <summary>The texts of the open folder that were never saved, as last read.</summary>
    private IReadOnlyList<UnsavedText> leftTexts = [];

    /// <summary>Whether a banner may say one of them, so files opening and closing with none cost nothing.</summary>
    private bool saysUnsaved;

    /// <summary>What the banner over the editors says of a text never saved, null while it says nothing.</summary>
    public string? UnsavedSaid => UnsavedBanner.Said;

    /// <summary>The text the banner over the editors speaks of: the first of a file no tab shows.</summary>
    private UnsavedText? UnshownText => leftTexts.FirstOrDefault(left => !Editors.Documents.Any(d => PathNames.Same(d.Path, left.Path) && Editors.HasTab(d)));

    private void AddUnsaved()
    {
        unsavedTexts = new UnsavedTexts(Editors, () => session.LocalHistory) { Keeps = () => Autosaves };
        // Each link goes before those made earlier.
        UnsavedBanner.Link(WindowWords.HideBanner, () => AnswerUnsaved(UnshownText, UnsavedAnswer.Hide));
        UnsavedBanner.Link(EditorWords.CompareUnsaved, () => AnswerUnsaved(UnshownText, UnsavedAnswer.Compare));
        Editors.UnsavedAnswered += (_, asked) => AnswerUnsaved(asked.Document.LeftUnsaved, asked.Answer);
        Editors.Opened += (_, document) =>
        {
            ShowUnsaved();
            if (leftTexts.Any(l => PathNames.Same(l.Path, document.Path)) && ShareFiles.Is(document.Path))
            {
                // Its host has just answered: whether the file is as it was typed over can be told now.
                session.LocalHistory?.LookAnew(document.Path);
                IdeErrors.Observe(ReadUnsavedAsync());
            }
        };
        Editors.Closed += (_, _) => ShowUnsaved();
        Editors.ActiveChanged += (_, _) => ShowUnsaved();
        // Another Passenger on the same state may have ended, or been answered, while the person was away.
        Activated += (_, _) => IdeErrors.Observe(ReadUnsavedAsync());
    }

    /// <summary>The folder's files open with it: what was never saved of them is read and said, again as its history changes.</summary>
    private void FollowUnsaved(ProjectSession opened)
    {
        if (opened.LocalHistory is { } history)
        {
            history.Changed += (_, _) => WhileBound(opened, () => IdeErrors.Observe(ReadUnsavedAsync()));
        }
        IdeErrors.Observe(ReadUnsavedAsync());
    }

    /// <summary>The window takes another session: nothing of the last one's folder is said.</summary>
    private void BindUnsaved()
    {
        leftTexts = [];
        ShowUnsaved();
    }

    private async Task ReadUnsavedAsync()
    {
        ProjectSession asked = session;
        IReadOnlyList<UnsavedText> read = asked.LocalHistory is { } history ? await history.UnsavedAsync() : [];
        if (session == asked)
        {
            leftTexts = read;
            ShowUnsaved();
        }
    }

    private void ShowUnsaved()
    {
        if (leftTexts.Count == 0 && !saysUnsaved)
        {
            return;
        }
        saysUnsaved = leftTexts.Count > 0;
        foreach (OpenDocument document in Editors.Documents)
        {
            document.LeftUnsaved = document.HoldsText ? leftTexts.FirstOrDefault(left => PathNames.Same(left.Path, document.Path)) : null;
        }
        UnsavedBanner.Say(UnshownText is { } left && session.Folder is { } folder
            // A console lies where Passenger keeps the folder's things, a place that says nothing: its name does.
            ? WindowWords.UnsavedIn(session.LocalHistory?.IsConsole(left.Path) == true ? Path.GetFileName(left.Path) : PathNames.Shown(left.Path, folder), Moments.Words(left.Time, MomentParts.InSentence)) : null);
    }

    private void AnswerUnsaved(UnsavedText? left, UnsavedAnswer answer)
    {
        if (left is null || session.LocalHistory is not { } history)
        {
            return;
        }
        switch (answer)
        {
            case UnsavedAnswer.Compare:
                ShowLocalHistory(left.Path)?.SelectSet(left.Set);
                break;
            case UnsavedAnswer.PutBack:
                IdeErrors.Observe(PutBackAsync(history, left));
                break;
            default:
                history.AnswerUnsaved(left.Path, left.Set);
                TakeKeysBack();
                break;
        }
    }

    /// <summary>Put It Back: the text in the editor again as one undoable step, unsaved as it was, and kept so before it is
    /// answered for.</summary>
    private async Task PutBackAsync(LocalHistory history, UnsavedText left)
    {
        byte[]? bytes = await BackgroundWork.Run(() => history.Content(left.Hash));
        if (Editors.Find(left.Path) is not { IsModified: false, IsReadOnly: false } document || document.LeftUnsaved != left)
        {
            return;
        }
        if (bytes is null)
        {
            status.Text = WindowWords.RevertContentGone(document.Name);
            return;
        }
        document.PutBack(bytes);
        TakeKeysBack();
        await unsavedTexts!.KeepNowAsync([document]);
        history.AnswerUnsaved(left.Path, left.Set);
        await ReadUnsavedAsync();
    }

    /// <summary>The keys go to the file shown, for its Undo or the next word typed, where what had them goes: a banner with the
    /// link pressed in it, a tool window hidden.</summary>
    private void TakeKeysBack() => Editors.ActiveGroup.FocusShown();

    /// <summary>Whether every text no save took is on the disk in Local History, waited for a moment, so that the system's end
    /// of the session loses none and nobody need be asked; the log names those that are not.</summary>
    private bool KeepUnsavedAtEnd()
    {
        IReadOnlyList<OpenDocument> left = NotKeptAtClose([.. Editors.Documents.Where(d => d.IsModified || d.Landing is { IsCompleted: false })]);
        if (left.Count > 0)
        {
            IdeErrors.Write($"The system ends the session with changes no file took and Local History does not keep: {string.Join(", ", left.Select(d => d.Path))}");
        }
        return left.Count == 0;
    }

    /// <summary>Those of the files whose text Local History does not have on the disk, once it was given a moment to.</summary>
    private IReadOnlyList<OpenDocument> NotKeptAtClose(IReadOnlyList<OpenDocument> unsaved)
    {
        Task<IReadOnlyList<OpenDocument>> keeping = unsavedTexts!.KeepNowAsync(unsaved);
        // The window's thread waits, as the window closes, or the system ends the process, once it is answered.
        Synchronously.Run(() => keeping.EndedWithin(UnsavedTexts.CloseLimit));
        return keeping.IsCompletedSuccessfully ? keeping.Result : unsaved;
    }
}
