using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Passenger.Core;

namespace Passenger.Editor;

/// <summary>The language whose letter forms text is drawn in, where a character has one for each region (a Han character's
/// Japanese and Chinese ones, each in a face of its own: <see cref="FallbackFonts"/>). A window says it and all it holds
/// inherits it, so as another language is put in force every text already laid out is laid out again, its words changed or
/// not (code, a file's name, a commit's), one out of the window then as it comes back.</summary>
public static class LetterForms
{
    /// <summary>The language's tag (<see cref="UiLanguage.Letters"/>), which a control laying its text out itself follows as it
    /// follows its font.</summary>
    public static readonly AttachedProperty<string> LanguageProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, string>("Language", typeof(LetterForms), string.Empty, inherits: true);

    static LetterForms()
    {
        LanguageProperty.Changed.AddClassHandler<TextBlock>((words, _) => LayAgain(words));
        LanguageProperty.Changed.AddClassHandler<TextPresenter>((typed, _) => LayAgain(typed));
    }

    /// <summary>Has a window's text drawn in the language in force's forms.</summary>
    public static void TakeInForce(StyledElement window) => window.SetValue(LanguageProperty, UiLanguage.InForce.Letters.Name);

    /// <summary>Has words shaped again: Avalonia keeps the runs it shaped, each in its face, through every layout but one this
    /// asks for, which it does itself as a font changes.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "InvalidateTextLayout")]
    private static extern void LayAgain(TextBlock words);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "InvalidateTextLayout")]
    private static extern void LayAgain(TextPresenter typed);
}
