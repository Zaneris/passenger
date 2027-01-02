using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>What the window puts on the clipboard and takes off it again: the texts copied, newest first, for Paste from
/// History; Copy Reference's name of what the caret stands on, and Copy Path with Line's place of the lines; and the words
/// of the other open files, which Cyclic Expand Word offers after the file's own.</summary>
public partial class MainWindow
{
    /// <summary>The texts copied in the window and those over it (its editors', a console's, the terminal's, a row's), newest
    /// first, each once, at most <see cref="MostCopied"/>, with whether each was whole lines.</summary>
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
        ClipboardText.Copied += OnCopied;
        Closed += (_, _) => ClipboardText.Copied -= OnCopied;
    }

    /// <summary>A text copied anywhere in the window or one over it is in the history, still as whole lines where an editor just
    /// copied it as them; a tool window's row, which shows nothing of it itself, has the status bar say so.</summary>
    private void OnCopied(Visual from, string text)
    {
        if (!Holds(TopLevel.GetTopLevel(from) as Window))
        {
            return;
        }
        Remember(copied.FirstOrDefault(c => c.Text == text) is { Text: not null } known ? known : new CopiedText(text, WholeLines: false));
        if (from is not (CodeEditor or Terminal.TerminalView) && Dock.Windows.Any(w => w.Made is { } view && (view == from || view.IsVisualAncestorOf(from))))
        {
            status.Text = SharedWords.CopyDone;
        }
    }

    /// <summary>Whether a window is this one, or one over it.</summary>
    private bool Holds(Window? window) => window is not null && (window == this || Holds(window.Owner as Window));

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
    /// there), each by its first line in the code's look, in a popup narrowed as words are typed; the one chosen is pasted where the
    /// keys were as it was asked for (<see cref="HistoryPaste"/>), as Paste pastes there, and goes on the clipboard.</summary>
    public async Task<ChoicePopup> ShowPasteHistoryAsync(ActionContext asked)
    {
        // The clipboard's read is the action's work until its popup shows, which an agent's ide_action hears.
        using Working reading = actions!.Work.Unseen(AppActions.PasteFromHistory);
        Func<CopiedText, Task> paste = HistoryPaste(asked).Paste;
        if (await ClipboardText.ReadAsync(this) is { Length: > 0 } now && !copied.Any(c => c.Text == now))
        {
            Remember(new CopiedText(now, WholeLines: false));
        }
        ChoicePopup popup = new(TitleOf(AppActions.PasteFromHistory), WindowWords.SearchCopied, [.. copied.Select(c => Choice.OfLines(c.Text, c, code: true))], Refusals.NothingCopied);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is CopiedText text)
            {
                IdeErrors.Observe(paste(text));
            }
        });
        return popup;
    }

    /// <summary>What Paste from History pastes into, by what has the keys: a field, the terminal or a console's input by its own
    /// paste, a diff's or another editor, and the code only where it is asked of the code (<see cref="ActionContext.OnCode"/>);
    /// why not where what has them takes no text (a row, a button).</summary>
    private (Words? WhyNot, Func<CopiedText, Task> Paste) HistoryPaste(ActionContext context)
    {
        switch (context.Focused)
        {
            case TextBox box:
                return (box.IsReadOnly ? Refusals.TextReadOnly : null, text => OffClipboardAsync(text, box.Paste));
            case Terminal.TerminalView shell:
                return (null, text => OffClipboardAsync(text, () => IdeErrors.Observe(shell.PasteAsync())));
            case CodeEditor input when input.FindAncestorOfType<OutputView>() is { } console && console.TakesEdit(input, EditorActions.Paste):
                return (null, text => OffClipboardAsync(text, () => console.EditInput(input, EditorActions.Paste)));
            case CodeEditor other when other != context.Editor:
                return (other.IsReadOnly ? other.ReadOnlyWhy ?? Refusals.TextReadOnly : null, text => Into(other, text));
            default:
                return (context.WhyNotOnCode ?? Refusals.NeedsFile(context) ?? context.ReadOnlyWhy, text => Into(context.Editor, text));
        }

        static Task Into(CodeEditor editor, CopiedText text)
        {
            editor.PasteText(text.Text, text.WholeLines);
            return Task.CompletedTask;
        }
    }

    /// <summary>A text put on the clipboard, then pasted by what takes its paste from there.</summary>
    private async Task OffClipboardAsync(CopiedText text, Action paste)
    {
        if (await ClipboardText.CopyAsync(this, text.Text))
        {
            paste();
        }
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
