using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Input.TextInput;

namespace Passenger.Editor;

/// <summary>The platform's input method (accents, Chinese, Japanese and Korean composition) as a view drawing its own text
/// takes it: the text being composed, which the view draws at its caret until the input method commits it as text input,
/// and the caret's place, the surrounding text and the selection, each told once as it changes.</summary>
public abstract class ViewInputMethod : TextInputMethodClient
{
    /// <summary>Each view's own, for as long as the view is.</summary>
    private static readonly ConditionalWeakTable<Visual, ViewInputMethod> Views = [];

    private readonly Visual view;

    /// <summary>Whether a composition ended and its text is still to come.</summary>
    private bool hasEnded;

    protected ViewInputMethod(Visual view)
    {
        this.view = view;
        Views.AddOrUpdate(view, this);
        MacFirstLetter.Follow();
        HalfWords.Follow();
    }

    /// <summary>The input method of a view that draws its own text; null for any other, and until it has composed once.</summary>
    internal static ViewInputMethod? Of(Visual view) => Views.TryGetValue(view, out ViewInputMethod? own) ? own : null;

    /// <summary>What the input method was last told, so it hears of each change once.</summary>
    private (string Text, TextSelection Selection, Rect Cursor)? told;

    public override Visual TextViewVisual => view;
    public override bool SupportsPreedit => true;

    /// <summary>The text being composed; empty when nothing is.</summary>
    public string Composition { get; private set; } = string.Empty;

    /// <summary>Where in the composition the input method's cursor is; null at its end.</summary>
    public int? CompositionCursor { get; private set; }

    public sealed override void SetPreeditText(string? preeditText) => SetPreeditText(preeditText, null);

    public sealed override void SetPreeditText(string? preeditText, int? cursorPos)
    {
        string before = Composition;
        Composition = preeditText ?? string.Empty;
        CompositionCursor = cursorPos;
        hasEnded = Composition.Length == 0 && (hasEnded || before.Length > 0);
        if (Composition.Length > 0)
        {
            MacFirstLetter.Composes();
        }
        Composed();
    }

    /// <summary>The composition changed: the view draws it and tells where its caret is now.</summary>
    protected abstract void Composed();

    /// <summary>Forgets the composition as its text comes in as typed.</summary>
    public void Committed()
    {
        Composition = string.Empty;
        CompositionCursor = null;
    }

    /// <summary>Has what is composed typed in a way of the view's own, and says whether it did; most take it as they take any text.</summary>
    internal bool FinishesItself()
    {
        if (Composition.Length == 0 || !Finishes(Composition))
        {
            return false;
        }
        SetPreeditText(null);
        return true;
    }

    /// <summary>Whether the view types a half composed word itself, which it has done then.</summary>
    protected virtual bool Finishes(string word) => false;

    /// <summary>The composition as it stands, over for the view, to be typed as the input method would have it (<see cref="HalfWords"/>).</summary>
    internal string Take()
    {
        string word = Composition;
        if (word.Length > 0)
        {
            SetPreeditText(null);
        }
        return word;
    }

    /// <summary>Whether a typed text isn't the view's yet, as macOS composes it at the second asking (<see cref="MacFirstLetter"/>): asked by a view that tells of no text of its own,
    /// before it takes one.</summary>
    /// <param name="types">Takes it after all, where nothing comes of that.</param>
    public bool Keeps(string text, Action<string> types)
    {
        bool ends = hasEnded;
        hasEnded = false;
        return MacFirstLetter.Keeps(text, ends, types);
    }

    /// <summary>Drops a composition under way, the platform's input method's too, so it is never finished where it was
    /// not begun.</summary>
    public void Discard()
    {
        if (Composition.Length == 0)
        {
            return;
        }
        Committed();
        RequestReset();
    }

    /// <summary>Raises what changed since the input method was last told: the surrounding text, the selection in it,
    /// the caret's rectangle.</summary>
    public void Follow()
    {
        (string Text, TextSelection Selection, Rect Cursor) now = (SurroundingText, Selection, CursorRectangle);
        (string Text, TextSelection Selection, Rect Cursor)? before = told;
        told = now;
        if (before?.Text != now.Text)
        {
            RaiseSurroundingTextChanged();
        }
        if (before?.Selection != now.Selection)
        {
            RaiseSelectionChanged();
        }
        if (before?.Cursor != now.Cursor)
        {
            RaiseCursorRectangleChanged();
        }
    }
}
