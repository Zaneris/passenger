using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Passenger.App.Editors;
using Passenger.App.Settings;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>The mark in the gutter beside the caret's line where Show Fixes and Refactorings lists something, a click on it
/// opening that list: a lit bulb where one of them fixes a problem the line shows, a quiet unlit one where there are
/// refactorings alone. What is offered is asked as the list asks it (<see cref="CodeActions.OffersAsync"/>), once the caret
/// has rested (the unlit one shows a longer rest later), for the editor with the keys alone, the question dropped as the
/// caret moves or the text changes; none shows in a file that takes no change, nor while a completion list or a template is
/// open. It stands in the bookmarks' strip: lit, over a bookmark there while it shows; unlit, only where there is
/// none.</summary>
internal sealed class FixMarks
{
    private readonly AssistContext context;
    private readonly CodeActions actions;
    private readonly ConditionalWeakTable<CodeEditor, Watch> watches = [];

    /// <summary>Whether a completion list is open over the active editor's caret, where no mark stands.</summary>
    private bool completing;

    /// <summary>Whether the person has asked for the list itself, whose answer is waited for before any new question of the
    /// mark's: one the mark already has in flight goes on, as the list takes it over (<see cref="CodeActions.OffersAsync"/>).</summary>
    private bool listing;

    public FixMarks(AssistContext context, CodeActions actions)
    {
        this.context = context;
        this.actions = actions;
        context.Editors.ForEachEditor(editor =>
        {
            if (EditorGutter.Of(editor) is not { } gutter)
            {
                return;
            }
            Watch watch = new(this, editor, gutter.Bookmarks);
            watches.Add(editor, watch);
            editor.SelectionChanged += (_, _) => watch.Moved();
            editor.GotFocus += (_, _) => watch.AskOnceRested();
        });
        actions.Asking += (_, asking) =>
        {
            listing = asking;
            if (watches.TryGetValue(context.Editor, out Watch? watch))
            {
                watch.Listing();
            }
        };
        // A new name may be another language's, its caret where it was.
        context.Editors.Moved += Renamed;
        context.Editors.Followed += Renamed;
        context.Editors.Opened += (_, document) =>
        {
            document.Text.Changed += (_, _) => Each(document, static watch => watch.Edited());
            document.Decorations.Changed += (_, kind) =>
            {
                if (kind == DecorationKind.Markers)
                {
                    Each(document, static watch => watch.Marked());
                }
                else if (kind == DecorationKind.Bookmarks)
                {
                    Each(document, static watch => watch.Bookmarked());
                }
            };
        };
    }

    /// <summary>Where the mark shows, as Settings leaves it.</summary>
    public FixesMarked Shown
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }
            field = value;
            foreach (EditorGroup group in context.Editors.Groups)
            {
                if (watches.TryGetValue(group.Editor, out Watch? watch))
                {
                    watch.Edited();
                }
            }
        }
    }

    /// <summary>The active editor's mark while it stands: its button, the line (from zero) it stands beside and whether it is
    /// lit.</summary>
    public (Control Mark, int Line, bool Lit)? Standing => watches.TryGetValue(context.Editor, out Watch? watch) ? watch.Standing : null;

    /// <summary>The mark clicked: the action whose list it opens.</summary>
    public event EventHandler<string>? Requested;

    /// <summary>Asks again in every editor once its caret rests: a server has started, or loaded its projects.</summary>
    public void Refresh()
    {
        foreach (EditorGroup group in context.Editors.Groups)
        {
            if (watches.TryGetValue(group.Editor, out Watch? watch))
            {
                watch.AskOnceRested();
            }
        }
    }

    private void Renamed(object? sender, FileMove move)
    {
        foreach (OpenDocument document in move.Documents)
        {
            Each(document, static watch => watch.Came());
        }
    }

    /// <summary>Another editor or another file is shown: no mark stands until the caret rests there.</summary>
    public void Switched()
    {
        foreach (EditorGroup group in context.Editors.Groups)
        {
            if (watches.TryGetValue(group.Editor, out Watch? watch))
            {
                watch.Came();
            }
        }
    }

    /// <summary>A completion list opened over the caret, or closed, as it does at many a key with none open.</summary>
    public void Completing(bool open)
    {
        if (completing != open)
        {
            completing = open;
            if (watches.TryGetValue(context.Editor, out Watch? watch))
            {
                watch.Edited();
            }
        }
    }

    private void Each(OpenDocument document, Action<Watch> told)
    {
        foreach (EditorGroup group in context.Editors.Groups)
        {
            if (group.Active == document && watches.TryGetValue(group.Editor, out Watch? watch))
            {
                told(watch);
            }
        }
    }

    /// <summary>One editor's caret, watched, and its mark.</summary>
    private sealed class Watch(FixMarks owner, CodeEditor editor, Navigation.BookmarkColumn bookmarks)
    {
        private Debounce? rest;

        /// <summary>The longer rest before the unlit mark shows.</summary>
        private Debounce? longer;
        private CancellationTokenSource? asking;
        private RowIcon? icon;

        /// <summary>The mark, its button, over the gutter's own ground, so nothing of a bookmark it stands over shows round it.</summary>
        private Border? mark;
        private Button? button;

        /// <summary>The line the mark stands beside, while it shows.</summary>
        private int? line;

        /// <summary>The bookmark on the caret's line as the caret came there, a numbered one by its digit, and the text it came
        /// there in: one toggled in that text since shows at once, and no mark comes over it until the caret moves.</summary>
        private (TextSnapshot? Text, char? Bookmark) came;
        private bool toggled;

        public (Control, int, bool)? Standing => line is { } at ? (button!, at, icon!.DataKey == IconKeys.Fix) : null;

        /// <summary>The problems the caret's line showed as its offers were last asked for.</summary>
        private IReadOnlyList<(MarkerKind Kind, string Message)> asked = [];

        /// <summary>The caret moved: the mark of another line goes at once, the line's own staying until the place the caret
        /// rests at answers.</summary>
        public void Moved()
        {
            if (line is { } marked && marked != editor.CaretPosition.Line)
            {
                Hide();
            }
            toggled = false;
            came = (editor.Document.Snapshot, BookmarkHere());
            AskOnceRested();
        }

        /// <summary>The editor shows another file, or is another's: what stood for the last one goes.</summary>
        public void Came()
        {
            toggled = false;
            Edited();
        }

        /// <summary>The file's bookmarks changed: one set or numbered on the caret's line takes the mark away, and one taken off it
        /// lets the mark back at once. One an edit moved is none of these, told before the caret went through the edit.</summary>
        public void Bookmarked()
        {
            if (!StandsIn(came.Text))
            {
                return;
            }
            char? here = BookmarkHere();
            if (here == came.Bookmark)
            {
                return;
            }
            came.Bookmark = here;
            toggled = here is not null;
            if (toggled)
            {
                Hide();
            }
            else if (line is null && owner.Shown != FixesMarked.Never && editor == owner.context.Editor && !editor.IsReadOnly)
            {
                IdeErrors.Observe(AskAsync(atOnce: true));
            }
        }

        /// <summary>What the mark was asked for no longer stands: it goes, and is asked for again once the caret rests.</summary>
        public void Edited()
        {
            Hide();
            AskOnceRested();
        }

        /// <summary>The file's problems were reported anew: asked again where the caret's line shows others than it did, but within
        /// an edit, which asks again itself.</summary>
        public void Marked()
        {
            if (StandsIn(came.Text) && !ProblemsHere().SequenceEqual(asked))
            {
                AskOnceRested();
            }
        }

        /// <summary>The list itself is asked for, or its answer has come: the mark's own question in flight goes on, the list
        /// sharing it, and no other begins until the list's has come.</summary>
        public void Listing()
        {
            if (asking is null)
            {
                AskOnceRested();
            }
            else if (owner.listing)
            {
                rest?.Stop();
            }
        }

        public void AskOnceRested()
        {
            asking?.Cancel();
            asking = null;
            longer?.Stop();
            if (owner.listing)
            {
                rest?.Stop();
                return;
            }
            // Nothing is offered in plain text, so no key there starts a pause.
            if (owner.Shown != FixesMarked.Never && editor == owner.context.Editor && !editor.IsReadOnly && !toggled
                && owner.context.Editors.Active is { } file && file.Language != Languages.Language.PlainText)
            {
                (rest ??= new Debounce(TypingPauses.Fixes, () => AskAsync(atOnce: false))).Restart();
                return;
            }
            rest?.Stop();
            Hide();
        }

        private void Hide()
        {
            longer?.Stop();
            if (line is not null)
            {
                line = null;
                editor.Stand(mark!, bookmarks, null);
            }
        }

        /// <summary>Asks what is offered at the caret and shows the mark as that says, an unlit one after its longer rest but
        /// where it comes <paramref name="atOnce"/>.</summary>
        private async Task AskAsync(bool atOnce)
        {
            using IDisposable held = BackgroundWork.Scope();
            if (!editor.IsFocused || toggled)
            {
                return;
            }
            if (owner.context.Editors.Active is not { OfNoFile: false } file || editor.Document != file.Text || editor.IsInSnippet || owner.completing)
            {
                Hide();
                return;
            }
            // A server still loading answers late and for less than it will know: it is asked once it has (Refresh).
            if (owner.context.CSharp is { IsReady: false } loading && loading.For(file) is not null)
            {
                return;
            }
            // The window asks of itself, so nobody waits on the answer.
            LanguageServer.NobodyWaits();
            CancellationTokenSource cancel = new();
            asking = cancel;
            TextSnapshot text = file.Text.Snapshot;
            came = (text, BookmarkHere());
            asked = ProblemsHere();
            Offers? offers = await owner.actions.OffersAsync(new OffersAsked(file, editor.Selections.Primary) { Quietly = true, Cancel = cancel.Token });
            bool Dropped() => cancel.IsCancellationRequested || toggled || editor.Document != file.Text || !ReferenceEquals(file.Text.Snapshot, text);
            if (Dropped())
            {
                return;
            }
            (IReadOnlyList<Offer> listed, Task<Joining>? later) = (offers?.Listed ?? [], offers?.Later);
            // What joins the list later may fix a problem the line shows: an unlit mark comes meanwhile only where none stands.
            while (later is not null && !listed.Any(o => o.Fixes))
            {
                if (line is null && listed.Count > 0)
                {
                    Mark(listed, atOnce);
                }
                Joining joined = await later;
                if (Dropped())
                {
                    return;
                }
                (listed, later) = ([.. listed, .. joined.Listed], joined.Later);
            }
            asking = null;
            Mark(listed, atOnce);
        }

        /// <summary>The mark as what is offered says: lit for a fix, unlit after its longer rest but where it comes
        /// <paramref name="atOnce"/> or stands already, none where nothing is offered or the unlit one has no place.</summary>
        private void Mark(IReadOnlyList<Offer> listed, bool atOnce)
        {
            bool fixes = listed.Any(o => o.Fixes);
            if (listed.Count == 0 || (!fixes && (owner.Shown == FixesMarked.Fixes || BookmarkHere() is not null)))
            {
                Hide();
                return;
            }
            if (fixes || atOnce || line is not null)
            {
                longer?.Stop();
                Show(fixes);
                return;
            }
            if (longer is not { IsWaiting: true })
            {
                (longer ??= new Debounce(TypingPauses.Refactorings, () =>
                {
                    Show(false);
                    return Task.CompletedTask;
                })).Restart();
            }
        }

        /// <summary>The mark clicked: the action's list opens at it, its tip away until that list has closed.</summary>
        private void Clicked(string action)
        {
            ToolTip.SetIsOpen(button!, false);
            ToolTip.SetServiceEnabled(button!, false);
            owner.actions.ListAt = (mark!.TranslatePoint(default, editor) ?? default, () => ToolTip.SetServiceEnabled(button!, true));
            owner.Requested?.Invoke(owner, action);
            if (owner.actions.ListAt is { } unasked)
            {
                // The action was refused, so it took no place.
                owner.actions.ListAt = null;
                unasked.Closed();
            }
        }

        /// <summary>The mark beside the caret's line: lit in the gutter's gold (a tracepoint's), or an outline as quiet as a
        /// line number.</summary>
        private void Show(bool fixes)
        {
            if (mark is null)
            {
                icon = new RowIcon();
                button = ToolButtons.Small(AppActions.QuickFix, icon, ActionTitles.QuickFix, Clicked);
                // As far from the numbers as a bookmark's ribbon stands, its ground round it alone.
                button.Width = Navigation.BookmarkColumn.StripWidth - Gaps.Hair;
                button.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
                mark = new Border { Child = button, ClipToBounds = true };
                mark.Bind(Border.BackgroundProperty, mark.GetResourceObservable(TokenKeys.Editor_Gutter));
            }
            (icon!.DataKey, icon.ForegroundKey) = fixes ? (IconKeys.Fix, TokenKeys.Editor_Tracepoint) : (IconKeys.Refactoring, TokenKeys.Editor_LineNumber);
            line = editor.CaretPosition.Line;
            editor.Stand(mark, bookmarks, line);
        }

        private bool StandsIn(TextSnapshot? text) => ReferenceEquals(text, editor.Document.Snapshot);

        /// <summary>The bookmark on the caret's line: its digit, or a space for one with none; null for no bookmark.</summary>
        private char? BookmarkHere()
        {
            LineOrdered<int> lines = editor.Decorations.BookmarksByLine;
            int at = editor.CaretPosition.Line;
            int first = lines.Count == 0 ? 0 : lines.From(at);
            return first < lines.Count && lines.LineOf(first) == at ? editor.Decorations.BookmarkMnemonics.GetValueOrDefault(at, ' ') : null;
        }

        private IReadOnlyList<(MarkerKind, string)> ProblemsHere() =>
            [.. editor.Markers.Touching(editor.Document.Snapshot.LineAround(editor.Selections.Primary.Caret)).Select(m => (m.Kind, m.Message))];
    }
}
