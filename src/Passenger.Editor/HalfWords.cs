using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Passenger.Editor;

/// <summary>A word an input method still composes as the keys leave its field, for another or another window, is typed as it stands where it was begun, as Windows' own text boxes
/// do (#3745). Avalonia throws it away at a click; and on Windows, where one input method serves all windows of a thread, types it into the next one. Every
/// field's: a view that draws its own text (<see cref="ViewInputMethod"/>) and Avalonia's. On the windows' thread alone.</summary>
public static partial class HalfWords
{
    private static bool follows;

    /// <summary>Has every field's word finished from now on.</summary>
    public static void Follow()
    {
        if (follows)
        {
            return;
        }
        follows = true;
        // Before LostFocus, whose handlers take a field's text for whole.
        InputElement.LosingFocusEvent.AddClassHandler<InputElement>((field, left) => Finish(left.Source == field ? field : null), RoutingStrategies.Bubble, handledEventsToo: true);
        if (OperatingSystem.IsWindows())
        {
            // Avalonia tells of the lost keys once the composition is over, which is once the next window has the input method.
            WindowBase.IsActiveProperty.Changed.AddClassHandler<WindowBase>((window, _) => Finish(window.IsActive ? null : window.FocusManager?.GetFocusedElement() as InputElement));
        }
        else if (OperatingSystem.IsMacOS())
        {
            MacHalfWords.Follow();
        }
    }

    private static void Finish(InputElement? field)
    {
        if (field is null)
        {
            return;
        }
        if (ViewInputMethod.Of(field)?.FinishesItself() != true)
        {
            if (Take(field) is not { Length: > 0 } word)
            {
                return;
            }
            if (!Completes(field))
            {
                field.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Source = field, Text = word });
            }
        }
        if (OperatingSystem.IsMacOS())
        {
            MacHalfWords.Finished(field);
        }
    }

    /// <summary>What is composed in a field, which shows it no more.</summary>
    private static string? Take(InputElement field)
    {
        if (ViewInputMethod.Of(field) is { } own)
        {
            return own.Take();
        }
        if (field is not TextBox || field.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { PreeditText: { Length: > 0 } word } shows)
        {
            return null;
        }
        shows.SetCurrentValue(TextPresenter.PreeditTextProperty, null);
        return word;
    }

    /// <summary>Has Windows' input method type the word now, while the field still has the keys and its window the input method: whether it did, as only one of the two may. Elsewhere
    /// none does, as Avalonia has the system forget the composition once the keys are gone.</summary>
    private static bool Completes(InputElement field)
    {
        const int CompositionString = 0x15, Complete = 1;
        if (!OperatingSystem.IsWindows() || TopLevel.GetTopLevel(field)?.TryGetPlatformHandle()?.Handle is not (not 0 and { } window))
        {
            return false;
        }
        nint context = ImmGetContext(window);
        if (context == 0)
        {
            return false;
        }
        bool typed = false;
        field.AddHandler(InputElement.TextInputEvent, Hear, RoutingStrategies.Tunnel, handledEventsToo: true);
        ImmNotifyIME(context, CompositionString, Complete, 0);
        field.RemoveHandler(InputElement.TextInputEvent, Hear);
        ImmReleaseContext(window, context);
        return typed;

        void Hear(object? sender, TextInputEventArgs e) => typed = true;
    }

    [LibraryImport("imm32.dll")]
    private static partial nint ImmGetContext(nint window);

    [LibraryImport("imm32.dll")]
    private static partial int ImmReleaseContext(nint window, nint context);

    [LibraryImport("imm32.dll")]
    private static partial int ImmNotifyIME(nint context, int action, int index, int value);
}
