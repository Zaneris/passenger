using Avalonia;
using Avalonia.Input.TextInput;
using Passenger.Editor;
using Passenger.Win32;
using Rect = Avalonia.Rect;

namespace Passenger.FormsWindows;

/// <summary>The system's input method over a window whose program types somewhere in it now: what is being composed (Chinese, Japanese, Korean, an
/// accent before its letter) goes to the program as it changes, which draws it where it types; what it comes to arrives as typed text.</summary>
internal sealed class Composing(nint window, Visual face) : ViewInputMethod(face)
{
    /// <summary>Where on the window the program types.</summary>
    public Rect At { get; set; }

    public override Rect CursorRectangle => At;

    /// <summary>The program's text is its own: a system that asks for what stands round the caret is told of none.</summary>
    public override bool SupportsSurroundingText => false;

    public override string SurroundingText => string.Empty;

    public override TextSelection Selection { get; set; }

    /// <summary>By the program itself, all at once: as text of a person's it would wait behind the word that the keys are gone.</summary>
    protected override bool Finishes(string word)
    {
        Heard.Finished(window, word);
        return true;
    }

    protected override void Composed() => Heard.Composed(window, Composition, CompositionCursor ?? Composition.Length);
}
