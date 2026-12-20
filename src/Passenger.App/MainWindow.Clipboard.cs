using Avalonia.Input.Platform;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>What the window puts on the clipboard and takes off it again: the texts copied, newest first, for Paste from
/// History; Copy Reference's name of what the caret stands on, and Copy Path with Line's place of the lines; and the words
/// of the other open files, which Cyclic Expand Word offers after the file's own.</summary>
public partial class MainWindow
{
    /// <summary>The texts copied in the window (its editors', Copy Path's and Copy Reference's), newest first, each once, at
    /// most <see cref="MostCopied"/>, with whether each was whole lines.</summary>
    private readonly List<CopiedText> copied = [];

    private const int MostCopied = 100;

    /// <summary>The texts Paste from History offers, newest first.</summary>
    public IReadOnlyList<CopiedText> Copied => copied;

    private void AddClipboard()
    {
        Editors.ForEachEditor(editor =>
        {
            editor.Copied += (_, text) => Remember(text);
            editor.WordsElsewhere = () => Editors.Documents.Where(d => d.Text != editor.Document).Select(d => d.Text.Snapshot.ToString());
        });
    }

    private void Remember(CopiedText text)
    {
        copied.RemoveAll(c => c.Text == text.Text);
        copied.Insert(0, text);
        if (copied.Count > MostCopied)
        {
            copied.RemoveAt(MostCopied);
        }
    }

    /// <summary>Text put on the clipboard and remembered for Paste from History, said in the status bar (as <paramref name="said"/>
    /// where it is given).</summary>
    private async Task CopyAsync(string text, Words? said = null)
    {
        if (await ClipboardText.CopyAsync(this, text))
        {
            Remember(new CopiedText(text, WholeLines: false));
            status.Text = (said ?? WindowWords.Copied(text));
        }
    }

    /// <summary>Paste from History: the texts copied, newest first (the clipboard's own first where another program put it
    /// there), each by its first line in the code's look, in a popup narrowed as words are typed; the one chosen is pasted at the carets of
    /// the editor shown as it opened, as Paste pastes, and goes on the clipboard.</summary>
    public async Task<ChoicePopup> ShowPasteHistoryAsync()
    {
        // The clipboard's read is the action's work until its popup shows, which an agent's ide_action hears.
        using Working reading = actions!.Work.Unseen(AppActions.PasteFromHistory);
        CodeEditor editor = Editors.CodeEditor;
        if (await ClipboardText.ReadAsync(this) is { Length: > 0 } now && !copied.Any(c => c.Text == now))
        {
            Remember(new CopiedText(now, WholeLines: false));
        }
        ChoicePopup popup = new(TitleOf(AppActions.PasteFromHistory), WindowWords.SearchCopied, [.. copied.Select(c => Choice.OfLines(c.Text, c, code: true))], Refusals.NothingCopied);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is CopiedText text)
            {
                editor.PasteText(text.Text, text.WholeLines);
            }
        });
        return popup;
    }

    /// <summary>Copy Reference: the symbol at the caret named whole where C# names one there, else the file's path and the
    /// caret's line (<see cref="CSharp.CodeAssist.ReferenceAsync"/>), put on the clipboard.</summary>
    private async Task CopyReferenceAsync() =>
        await CopyAsync(await Assist.ReferenceAsync(Editors.Active!, Editors.CodeEditor.Selections.Primary.Caret, session.Folder));

    /// <summary>Copy Path with Line's text (<see cref="LinePlaces"/>): the place of the lines the pane with the keys shows (a
    /// diff's side, a merge's result) or the file shown, and its caret's line or its selection's lines; null where they are
    /// no file's or version's.</summary>
    private string? PathWithLine(ActionContext context)
    {
        (string? place, CodeEditor pane) = PlaceWithKeys(context);
        return place is null ? null : LinePlaces.WithLines(place, pane.Document.Snapshot, pane.Selections.Primary);
    }

    /// <summary>Why Copy Path with Line cannot run: no file's lines are shown, or the pane with the keys shows lines of none.</summary>
    private Words? WhyNotPathWithLine(ActionContext context) => DiffWithKeys(context) is null && MergeWithKeys(context) is null
        ? Refusals.NeedsLines(context)
        : PlaceWithKeys(context).Place is null ? Refusals.LinesOfNoFile : null;

    /// <summary>Where the lines of the pane with the keys are, and the pane: a diff's side, a merge's result (its two other
    /// panes no file's), else the editor of the file shown.</summary>
    private (string? Place, CodeEditor Pane) PlaceWithKeys(ActionContext context)
    {
        if (DiffWithKeys(context) is { } diff)
        {
            return diff.Left.IsKeyboardFocusWithin ? (diff.Places.Left, diff.Left) : (diff.Places.Right, diff.Right);
        }
        if (MergeWithKeys(context) is { } merge)
        {
            return merge.Result.IsKeyboardFocusWithin ? (merge.Place, merge.Result) : (null, merge.Result);
        }
        return (context.File is { } file ? LinePlaces.OfFile(file.Path, session.Folder) : null, Editors.CodeEditor);
    }
}
