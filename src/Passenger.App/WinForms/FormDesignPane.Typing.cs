using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Media;
using Passenger.Editor;
using Passenger.Workspace.WinForms;

namespace Passenger.App.WinForms;

/// <summary>Text typed with a component chosen on the form, which is its property's (<see cref="TextTyped"/>): a key's as it comes,
/// an input method's once it is composed, shown at the component until then.</summary>
public sealed partial class FormDesignPane
{
    private readonly TextBlock composed = new() { TextDecorations = TextDecorations.Underline };
    private readonly Border composing = new() { Classes = { StyleClasses.Box }, Padding = new Thickness(Gaps.Small, Gaps.Hair), IsVisible = false };
    private DesignInputMethod? inputMethod;

    /// <summary>Text was typed for the chosen component's property; raised on the UI thread.</summary>
    public event EventHandler<string>? TextTyped;

    /// <summary>What an input method is composing for the chosen component; null while it composes nothing.</summary>
    public string? Composing => composing.IsVisible ? composed.Text : null;

    private void HearTyping()
    {
        composing.Child = composed;
        composing.Bind(Border.BackgroundProperty, composing.GetResourceObservable(TokenKeys.Editor_Background));
        AddHandler(TextInputMethodClientRequestedEvent, (_, e) =>
        {
            if (e.Source == this && ordering is null && Chosen is not null)
            {
                e.Client = inputMethod ??= new DesignInputMethod(this);
            }
        });
        LostFocus += (_, _) => inputMethod?.Discard();
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        // A field on the form keeps what is typed in it.
        if (e.Handled || e.Source != this || ordering is not null || Chosen is null || e.Text is not { Length: > 0 } text || text.Any(char.IsControl))
        {
            return;
        }
        e.Handled = true;
        if (inputMethod?.Keeps(text, Take) != true)
        {
            Take(text);
        }
    }

    private void Take(string text)
    {
        inputMethod?.Committed();
        ShowComposed();
        TextTyped?.Invoke(this, text);
    }

    /// <summary>What is being composed, over the foot of the component it is for; the form's corner for one drawn nowhere.</summary>
    private void ShowComposed()
    {
        composing.IsVisible = inputMethod is { Composition.Length: > 0 } && Chosen is not null;
        if (composing.IsVisible)
        {
            composed.Text = inputMethod!.Composition;
            Point at = ComposesAt();
            Canvas.SetLeft(composing, at.X);
            Canvas.SetTop(composing, at.Y);
        }
        if (IsFocused)
        {
            inputMethod?.Follow();
        }
    }

    private Point ComposesAt() => Chosen is { Width: > 0 } box ? new Point(box.X, box.Y + (box.Field.Length == 0 ? 0 : box.Height)) : default;

    /// <summary>What the platform's input method reads of a design: where what it composes shows, and no text round it.</summary>
    private sealed class DesignInputMethod(FormDesignPane pane) : ViewInputMethod(pane)
    {
        public override bool SupportsSurroundingText => true;

        public override string SurroundingText => string.Empty;

        public override Rect CursorRectangle => pane.image.TranslatePoint(pane.ComposesAt(), pane) is { } at ? new Rect(at, new Size(1, ListRow.Height)) : default;

        /// <summary>Always none: there is no text here to select.</summary>
        public override TextSelection Selection
        {
            get => default;
            set { }
        }

        protected override void Composed() => pane.ShowComposed();
    }
}
