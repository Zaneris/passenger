using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Settings › Editor › Middle click: left at the keymap's gesture, a plain middle press does what the keymap gives
/// it, as ever; set to Autoscroll, a plain middle press on a long file's text marks it and scrolls toward the pointer, both
/// ways, until a click, a key or the keys going elsewhere, or, held and dragged, its release, while a middle press with a
/// modifier still runs the keymap's gesture and one on the gutter starts nothing. Real pointer input in a window.</summary>
public sealed class AutoscrollTests : IDisposable
{
    /// <summary>How far from the press the pointer goes to scroll: well past the still zone, slowly enough to watch.</summary>
    private const double Away = 80;

    private readonly string folder = TestFolders.Create("autoscroll-");

    public void Dispose()
    {
        // The keymap in force is the process's: whatever the test left chosen, the next starts on the platform's.
        AppActions.Choose(KeymapPreset.VisualStudio, new Dictionary<string, string[]>());
        TestFolders.Delete(folder);
    }

    /// <summary>The middle click's two ways, in one window on a file of long lines: a step of
    /// <see cref="KeymapChoiceTests"/>' flow of the keymap's mouse gestures.</summary>
    internal void A_middle_press_autoscrolls_only_where_Settings_says_and_ends_on_a_click_a_key_or_the_keys_going_elsewhere()
    {
        string file = Path.Combine(folder, "Long.cs");
        File.WriteAllText(file, string.Concat(Enumerable.Range(0, 400).Select(i => $"// {i:D4} {new string('x', 300)}\n")));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            // A keymap giving a plain middle drag a column and Alt+Shift+middle a column from the caret, on this system.
            window.ApplySettings(window.Settings with { Keymap = OperatingSystem.IsMacOS() ? KeymapPreset.VisualStudio : KeymapPreset.IntelliJ });
            window.OpenFile(file);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.Focus();
            Flow.Step("left at the keymap's gesture a plain middle drag selects a column and starts no autoscroll", () => KeymapsGestureAsEver(window, editor));
            window.ApplySettings(window.Settings with { MiddleClick = MiddleClick.Autoscroll });
            Ui.Settle();
            Flow.Step("a plain middle click on the text autoscrolls toward the pointer both ways and not while it rests near the press", () => ScrollsTowardThePointer(window, editor));
            Flow.Step("Escape ends autoscroll where the text stands", () => EndsBy(window, editor, "Escape", () => Ui.Press(window, "ESCAPE")));
            Flow.Step("a key ends autoscroll and does what it does", () => AKeyEndsItAndActs(window, editor));
            Flow.Step("a click ends autoscroll and is taken by it", () => AClickEndsItAndIsTaken(window, editor));
            Flow.Step("the keys going elsewhere end autoscroll", () => EndsBy(window, editor, "the keys going elsewhere", () =>
            {
                // The window's first other control that takes the keys takes them, as a tool window the IDE brings up does.
                InputElement elsewhere = window.GetVisualDescendants().OfType<InputElement>()
                    .First(c => c != editor && c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && !editor.IsVisualAncestorOf((Visual)c));
                Assert.True(elsewhere.Focus(), $"{elsewhere.GetType().Name} did not take the keys from the editor");
                Ui.Settle();
            }));
            Flow.Step("a middle press held and dragged autoscrolls until it is let go", () => HeldAndDragged(window, editor));
            Flow.Step("a middle press with a modifier runs the keymap's gesture and one on the gutter starts nothing", () => ModifiedAndGutterPresses(window, editor));
        }
        finally
        {
            window.ApplySettings(window.Settings with { MiddleClick = MiddleClick.Gesture, Keymap = KeymapPreset.VisualStudio });
            window.Close();
        }
    }

    private static void KeymapsGestureAsEver(MainWindow window, CodeEditor editor)
    {
        Place(editor, 5, 0);
        Ui.Drag(window, Spot(window, editor, 1, 4), Spot(window, editor, 3, 6), MouseButton.Middle, RawInputModifiers.None);
        Assert.True(Selected(editor) == "1:4-1:6, 2:4-2:6, 3:4-3:6", $"A plain middle drag from 1:4 to 3:6 left {Selected(editor)}, where the keymap's gesture selects that column");
        Assert.False(editor.Autoscrolls, "A plain middle drag started autoscroll with Middle click left at the keymap's gesture");
    }

    private static void ScrollsTowardThePointer(MainWindow window, CodeEditor editor)
    {
        Place(editor, 0, 0);
        Point origin = Begin(window, editor);
        Vector start = editor.ScrollOffset;
        Ui.Hold(TimeSpan.FromMilliseconds(400), "the pointer resting at the press, where nothing is to scroll");
        Assert.True(editor.ScrollOffset == start, $"The text scrolled from {start} to {editor.ScrollOffset} with the pointer at rest where it was pressed");
        Assert.True(Selected(editor) == "0:0", $"A middle click that began autoscroll moved the caret to {Selected(editor)}");

        window.MouseMove(origin + new Vector(0, Away), RawInputModifiers.None);
        Ui.PumpUntil(() => editor.ScrollOffset.Y > start.Y + (5 * editor.LineHeight), $"the text to scroll down toward the pointer {Away} below the press");
        Assert.True(editor.ScrollOffset.X == 0, $"The pointer straight below the press scrolled the text sideways to {editor.ScrollOffset.X}");

        window.MouseMove(origin + new Vector(Away, 0), RawInputModifiers.None);
        double down = editor.ScrollOffset.Y;
        Ui.PumpUntil(() => editor.ScrollOffset.X > 40, $"the text to scroll right toward the pointer {Away} right of the press");
        Assert.True(editor.ScrollOffset.Y == down, $"The pointer level with the press scrolled the text from {down} to {editor.ScrollOffset.Y} down");

        window.MouseMove(origin - new Vector(Away, Away), RawInputModifiers.None);
        Vector before = editor.ScrollOffset;
        Ui.PumpUntil(() => editor.ScrollOffset.X < before.X && editor.ScrollOffset.Y < before.Y,
            $"the text to scroll up and left toward the pointer above and left of the press, from {before}");
        End(window, editor);
    }

    /// <summary>Autoscroll begun, the pointer taken past the still zone and the text seen moving, then what ends it done: it
    /// ends there, and the text stays where it stood.</summary>
    private static void EndsBy(MainWindow window, CodeEditor editor, string what, Action end)
    {
        Point origin = Begin(window, editor);
        window.MouseMove(origin + new Vector(0, Away), RawInputModifiers.None);
        double start = editor.ScrollOffset.Y;
        Ui.PumpUntil(() => editor.ScrollOffset.Y > start, $"the text to scroll down before {what}");
        end();
        Assert.False(editor.Autoscrolls, $"Autoscroll went on after {what}");
        Vector ended = editor.ScrollOffset;
        Ui.Hold(TimeSpan.FromMilliseconds(300), $"the text to stand still after {what}");
        Assert.True(editor.ScrollOffset == ended, $"The text scrolled from {ended} to {editor.ScrollOffset} after {what} ended autoscroll");
        editor.Focus();
        Ui.Settle();
    }

    private static void AKeyEndsItAndActs(MainWindow window, CodeEditor editor)
    {
        Place(editor, 0, 2);
        EndsBy(window, editor, "Right", () => Ui.Press(window, "RIGHT"));
        Assert.True(Selected(editor) == "0:3", $"Right, which ended autoscroll, left the caret at {Selected(editor)}, where it goes on to move it to 0:3");
    }

    private static void AClickEndsItAndIsTaken(MainWindow window, CodeEditor editor)
    {
        Place(editor, 0, 2);
        int heard = 0;
        int tapped = 0;
        EventHandler<PointerReleasedEventArgs> released = (_, _) => heard++;
        EventHandler<TappedEventArgs> tap = (_, _) => tapped++;
        editor.AddHandler(InputElement.PointerReleasedEvent, released);
        editor.AddHandler(InputElement.TappedEvent, tap, handledEventsToo: true);
        try
        {
            EndsBy(window, editor, "a click", () => Ui.Click(editor, new Point(editor.Bounds.Width / 3, editor.Bounds.Height / 3)));
        }
        finally
        {
            editor.RemoveHandler(InputElement.PointerReleasedEvent, released);
            editor.RemoveHandler(InputElement.TappedEvent, tap);
        }
        Assert.True(Selected(editor) == "0:2", $"The click that ended autoscroll moved the caret to {Selected(editor)}, where autoscroll takes it");
        Assert.True(heard == 0, "The release of the click that ended autoscroll reached the editor, where autoscroll takes it with its press");
        Assert.True(tapped == 0, "The click that ended autoscroll tapped the editor under it, where autoscroll takes it: a list that acts on a tap (the Structure window's, going to its chosen member) would act on the click that only ended autoscroll");
    }

    private static void HeldAndDragged(MainWindow window, CodeEditor editor)
    {
        editor.ScrollTo(default);
        Ui.Settle();
        Point origin = editor.TranslatePoint(Middle(editor), window)!.Value;
        window.MouseDown(origin, MouseButton.Middle, RawInputModifiers.None);
        Assert.True(editor.Autoscrolls, "A plain middle press on the text did not begin autoscroll");
        window.MouseMove(origin + new Vector(0, Away), RawInputModifiers.MiddleMouseButton);
        Ui.PumpUntil(() => editor.ScrollOffset.Y > 5 * editor.LineHeight, $"the text to scroll down toward the held pointer");
        window.MouseUp(origin + new Vector(0, Away), MouseButton.Middle, RawInputModifiers.None);
        Assert.False(editor.Autoscrolls, "A middle press dragged past the still zone went on autoscrolling after its release");
        Vector ended = editor.ScrollOffset;
        Ui.Hold(TimeSpan.FromMilliseconds(300), "the text to stand still after the release");
        Assert.True(editor.ScrollOffset == ended, $"The text scrolled from {ended} to {editor.ScrollOffset} after the release ended autoscroll");
    }

    private static void ModifiedAndGutterPresses(MainWindow window, CodeEditor editor)
    {
        editor.ScrollTo(default);
        Place(editor, 0, 1);
        Ui.Drag(window, Spot(window, editor, 2, 4), Spot(window, editor, 3, 5), MouseButton.Middle, RawInputModifiers.Alt | RawInputModifiers.Shift);
        Assert.True(Selected(editor) == "0:1-0:5, 1:1-1:5, 2:1-2:5, 3:1-3:5",
            $"Alt+Shift+middle pressed at 2:4 and dragged to 3:5 left {Selected(editor)}, where the keymap's gesture makes a column from the caret at 0:1 with Autoscroll chosen too");
        Assert.False(editor.Autoscrolls, "A middle press with Alt+Shift held began autoscroll, where a modified press runs the keymap's gesture");

        Ui.MiddleClick(editor, new Point(12, editor.Bounds.Height / 2));
        Assert.False(editor.Autoscrolls, "A middle click on the gutter began autoscroll, where it begins only on the text");
    }

    /// <summary>Autoscroll begun by a plain middle click at the middle of the editor, the text at its start; where it was
    /// pressed, in the window.</summary>
    private static Point Begin(MainWindow window, CodeEditor editor)
    {
        editor.ScrollTo(default);
        Ui.Settle();
        Ui.MiddleClick(editor, Middle(editor));
        Assert.True(editor.Autoscrolls, "A plain middle click on the text with Autoscroll chosen did not begin autoscroll");
        return editor.TranslatePoint(Middle(editor), window)!.Value;
    }

    private static void End(MainWindow window, CodeEditor editor)
    {
        Ui.Press(window, "ESCAPE");
        Assert.False(editor.Autoscrolls, "Escape did not end autoscroll");
    }

    private static Point Middle(CodeEditor editor) => new(editor.Bounds.Width / 2, editor.Bounds.Height / 2);

    /// <summary>Where in the window a line and column of the editor are, inside the character there.</summary>
    private static Point Spot(MainWindow window, CodeEditor editor, int line, int column)
    {
        Point at = editor.PointOf(editor.Document.Snapshot.GetOffset(new TextPosition(line, column))) + new Point(1, editor.LineHeight / 2);
        return editor.TranslatePoint(at, window) ?? throw new Xunit.Sdk.XunitException("The editor is not laid out in its window");
    }

    private static void Place(CodeEditor editor, int line, int column)
    {
        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.GetOffset(new TextPosition(line, column)));
        Ui.Settle();
    }

    /// <summary>The editor's carets and selections in order, each as line:column from zero, a selection as its two ends.</summary>
    private static string Selected(CodeEditor editor)
    {
        TextSnapshot text = editor.Document.Snapshot;
        string At(int offset)
        {
            TextPosition place = text.GetPosition(offset);
            return $"{place.Line}:{place.Column}";
        }

        return string.Join(", ", editor.Selections.Items.Select(s => s.IsEmpty ? At(s.Caret) : $"{At(s.Start)}-{At(s.End)}"));
    }
}
