using System.Globalization;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Passenger.App;

/// <summary>The search of a list or menu that has the keys and no field of its own (a menu's, <see cref="MenuSearch"/>; the
/// lists of choices at the code, <see cref="CSharp.ChoicePopup"/>): letters typed on it narrow it, Backspace takes the last
/// back, and Escape all of them before it closes what it is in. A space before any letter is the list's own, as it chooses.</summary>
public sealed class LettersTyped
{
    private readonly Action<string> narrow;

    /// <param name="on">What has the keys, itself or by what is in it.</param>
    /// <param name="narrow">Shows what holds the letters typed, all of it for none.</param>
    public LettersTyped(InputElement on, Action<string> narrow)
    {
        this.narrow = narrow;
        on.AddHandler(InputElement.TextInputEvent, OnTyped, RoutingStrategies.Tunnel);
        on.AddHandler(InputElement.KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    /// <summary>What is typed; empty for nothing.</summary>
    public string Typed { get; private set; } = string.Empty;

    /// <summary>What is typed less the last of what a person sees as one, a letter with its marks or an emoji whole, as the
    /// editor's Backspace takes it.</summary>
    public static string LessLast(string typed) => typed.Length == 0 ? typed : typed[..StringInfo.ParseCombiningCharacters(typed)[^1]];

    /// <summary>Takes back every letter, as Escape does; false with none typed.</summary>
    public bool Clear()
    {
        if (Typed.Length == 0)
        {
            return false;
        }
        Narrow(string.Empty);
        return true;
    }

    private void OnTyped(object? sender, TextInputEventArgs e)
    {
        if (e.Text is { Length: > 0 } text && !text.Any(char.IsControl) && (Typed.Length > 0 || !string.IsNullOrWhiteSpace(text)))
        {
            Narrow(Typed + text);
            e.Handled = true;
        }
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (Typed.Length == 0 || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Back:
                Narrow(LessLast(Typed));
                e.Handled = true;
                break;
            case Key.Escape:
                Clear();
                e.Handled = true;
                break;
            case Key.Space:
                // At the key, as a list takes it for its row before it comes as text.
                Narrow(Typed + " ");
                e.Handled = true;
                break;
        }
    }

    private void Narrow(string typed)
    {
        Typed = typed;
        narrow(typed);
    }
}
