using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>Tab pressed while the list for the name at the caret is still on its way: held until the list's first rows
/// come, whose first it then writes, as it would have with the list open. It is the editor's Tab after all where no row
/// comes, at the next key or press (which then does what it does after it, so nothing typed changes places) and after
/// <see cref="TabWaits"/>.</summary>
internal sealed partial class CodeCompletion
{
    /// <summary>The longest Tab is held, past which a person sees a key that did nothing.</summary>
    private static readonly TimeSpan TabWaits = TimeSpan.FromSeconds(1);

    private readonly Debounce tabWaited;

    /// <summary>The Tab held: the editor it was pressed in, the window heard for the next key, and where its caret stood.</summary>
    private (CodeEditor Editor, TopLevel Window, ChangeTracker Text, int Caret)? heldTab;

    /// <summary>Whether a Tab is held for the list on its way.</summary>
    public bool HoldsTab => heldTab is not null;

    /// <summary>Holds a Tab pressed after a name begun, or a member's dot, whose list is asked for or has yet to show a row;
    /// false where none is on its way.</summary>
    private bool HoldTab()
    {
        if ((open?.Start ?? asking?.From) is not { } from || completion.IsVisible || Editor.Selections.HasMultiple || Editor.IsComposing
            || Editor.Selections.Primary is not { IsEmpty: true, Caret: var caret } || TopLevel.GetTopLevel(Editor) is not { } window)
        {
            return false;
        }
        TextSnapshot text = Editor.Document.Snapshot;
        if (caret <= from && (caret == 0 || text[caret - 1] != '.'))
        {
            return false;
        }
        heldTab = (Editor, window, new ChangeTracker(Editor.Document), caret);
        // Added last, so heard before the window's own keys and the editor's text.
        window.AddHandler(InputElement.KeyDownEvent, BeforeKey, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(InputElement.TextInputEvent, BeforeInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(InputElement.PointerPressedEvent, BeforeInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        tabWaited.Restart();
        return true;
    }

    private void BeforeKey(object? sender, KeyEventArgs e)
    {
        if (!KeymapDispatcher.IsModifierOnly(e.Key))
        {
            Close();
        }
    }

    private void BeforeInput(object? sender, RoutedEventArgs e) => Close();

    /// <summary>The Tab held, if any, let go: typed as the editor's own where <paramref name="types"/> says so and its caret
    /// stands where it was pressed.</summary>
    private void LetGoOfTab(bool types)
    {
        if (heldTab is not { } held)
        {
            return;
        }
        heldTab = null;
        tabWaited.Stop();
        held.Window.RemoveHandler(InputElement.KeyDownEvent, BeforeKey);
        held.Window.RemoveHandler(InputElement.TextInputEvent, BeforeInput);
        held.Window.RemoveHandler(InputElement.PointerPressedEvent, BeforeInput);
        using ChangeTracker text = held.Text;
        if (types && held.Editor.Document == text.Document && held.Editor.Selections is { HasMultiple: false, Primary: { IsEmpty: true, Caret: var caret } }
            && caret == text.MapOffset(held.Caret))
        {
            held.Editor.TryExecute(EditorActions.Indent);
        }
    }

    /// <summary>The rows just shown answer a Tab held for them: their first written, or the Tab typed where none is chosen.</summary>
    private bool TakesHeldTab()
    {
        if (heldTab is null)
        {
            return false;
        }
        if (completion.Selected is null || Editor.IsComposing)
        {
            Close();
            return true;
        }
        LetGoOfTab(types: false);
        IdeErrors.Observe(Commit());
        return true;
    }
}
