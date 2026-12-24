using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Terminal;

namespace Passenger.Tests;

/// <summary>What the system asks of motion and carets, stood in for (<see cref="SystemMotion.StandIn(MotionAsked)"/>), is
/// what every window does: a caret the system keeps steady stays drawn in the editor and the terminal, and a field's never
/// blinks; one blinking at a rate blinks at it; a working ring taken out of its window and put back turns again; with less
/// motion a touch's fling stops where the finger leaves it, the working ring stands still and the editor lands a fling and
/// a page in the frame they come in; and a window coming in front reads the system again, as it reads the system's own on
/// each system; a window standing still as one nobody sees does draws no frame at rest. Settings' caret width draws the
/// editor's and terminal's carets that broad, and its wait for a shortcut's second key holds the first that long. Blinks,
/// frames and waits are counted over time, so run alone.</summary>
[Collection(Alone.Name)]
public sealed class SystemMotionTests
{
    private static readonly TimeSpan ThreeBlinks = TimeSpan.FromMilliseconds(3 * 530 + 100);

    private static MotionAsked Blinking(int shownMs, int hiddenMs) => new(false, new CaretBlink(TimeSpan.FromMilliseconds(shownMs), TimeSpan.FromMilliseconds(hiddenMs)));

    private static readonly MotionAsked Steady = new(false, CaretBlink.Steady);

    private static readonly MotionAsked Still = new(true, CaretBlink.Default);

    /// <summary>The editor's caret, a field's and the terminal's cursor blink at the system's rate or stay drawn where
    /// it keeps carets steady, drawn as broad as Settings says, the system read again as a window comes in front, as
    /// one flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void Carets_blink_as_the_system_asks_or_stand_still_where_it_keeps_them_steady()
    {
        Flow.StepApart<SystemMotionTests>("with the system keeping carets steady the editors caret stays drawn across what would be its blinks", t => t.With_the_system_keeping_carets_steady_the_editors_caret_stays_drawn_across_what_would_be_its_blinks());
        Flow.StepApart<SystemMotionTests>("the editors caret blinks at the rate the system names", t => t.The_editors_caret_blinks_at_the_rate_the_system_names());
        Flow.StepApart<SystemMotionTests>("with the system keeping carets steady the terminals cursor stays drawn though its setting blinks it", t => t.With_the_system_keeping_carets_steady_the_terminals_cursor_stays_drawn_though_its_setting_blinks_it());
        Flow.StepApart<SystemMotionTests>("a fields caret blinks as the system asks and not at all where it keeps carets steady", t => t.A_fields_caret_blinks_as_the_system_asks_and_not_at_all_where_it_keeps_carets_steady());
        Flow.StepApart<SystemMotionTests>("Settings caret width draws the editors caret and the terminals line cursor that broad", t => t.Settings_caret_width_draws_the_editors_caret_and_the_terminals_line_cursor_that_broad());
        Flow.StepApart<SystemMotionTests>("a window coming in front reads the system again", t => t.A_window_coming_in_front_reads_the_system_again());
        Flow.StepApart<SystemMotionTests>("a notch of the wheel moves the editor the lines the system says, read again as a window comes in front", t => t.A_notch_of_the_wheel_moves_the_editor_the_lines_the_system_says_read_again_as_a_window_comes_in_front());
        Flow.StepApart<SystemMotionTests>("the systems own answer is read whatever stands in for it", t => t.The_systems_own_answer_is_read_whatever_stands_in_for_it());
    }

    /// <summary>With less motion asked a fling stops where the finger lets go, the working ring stands still (one put back
    /// in its window turning again with full motion), the editor lands a fling or a page and the code map its fade at once, a window standing still
    /// as one nobody sees does draws no frame at rest, and a longer wait holds a chord's first key, as one flow, each step in
    /// an instance of its own.</summary>
    [AvaloniaFact]
    public void With_less_motion_nothing_moves_by_itself_and_a_chord_waits_longer()
    {
        Flow.StepApart<SystemMotionTests>("with less motion a touchs fling stops where the finger lets go", t => t.With_less_motion_a_touchs_fling_stops_where_the_finger_lets_go());
        Flow.StepApart<SystemMotionTests>("a working ring put back in its window turns again and with less motion stands still", t => t.A_working_ring_put_back_in_its_window_turns_again_and_with_less_motion_stands_still());
        Flow.StepApart<SystemMotionTests>("with less motion the editor lands a fling and a page in the frame they come in", t => t.With_less_motion_the_editor_lands_a_fling_and_a_page_in_the_frame_they_come_in());
        Flow.StepApart<SystemMotionTests>("with less motion the code map takes its strength under the pointer at once", t => t.With_less_motion_the_code_map_takes_its_strength_under_the_pointer_at_once());
        Flow.StepApart<SystemMotionTests>("a window standing still as one nobody sees draws no frame at rest and its picture whole", t => t.A_window_standing_still_as_one_nobody_sees_draws_no_frame_at_rest_and_its_picture_whole());
        Flow.StepApart<SystemMotionTests>("a longer wait for a shortcuts second key holds its first past two seconds", t => t.A_longer_wait_for_a_shortcuts_second_key_holds_its_first_past_two_seconds());
    }

    private void With_the_system_keeping_carets_steady_the_editors_caret_stays_drawn_across_what_would_be_its_blinks()
    {
        EditorRig rig = new("class One { }\n");
        long blinks = rig.Editor.Blinks;
        Ui.Hold(ThreeBlinks, "three of Passenger's own blinks");
        Assert.True(rig.Editor.Blinks > blinks, "The editor's caret never blinked at Passenger's own rate, so a steady one proves nothing");

        using (SystemMotion.StandIn(Steady))
        {
            Ui.Settle();
            blinks = rig.Editor.Blinks;
            Ui.Hold(ThreeBlinks, "what would be three blinks");
            Ui.Draw();
            Assert.True(rig.Editor.Blinks == blinks, $"With the system keeping carets steady the editor's caret blinked {rig.Editor.Blinks - blinks} times");
            Assert.True(CaretDrawn(rig.Window, rig.Editor), "With the system keeping carets steady the editor's caret was not drawn");
        }
        rig.Window.Close();
    }

    private void The_editors_caret_blinks_at_the_rate_the_system_names()
    {
        EditorRig rig = new("class One { }\n");
        using (SystemMotion.StandIn(Blinking(5000, 5000)))
        {
            Ui.Settle();
            long blinks = rig.Editor.Blinks;
            Ui.Hold(ThreeBlinks, "three of Passenger's own blinks, inside one of the system's");
            Assert.True(rig.Editor.Blinks == blinks, $"With the system's caret shown five seconds at a time the editor's blinked {rig.Editor.Blinks - blinks} times in {ThreeBlinks.TotalSeconds} s");
        }
        using (SystemMotion.StandIn(Blinking(100, 100)))
        {
            Ui.Settle();
            long blinks = rig.Editor.Blinks;
            Ui.Hold(TimeSpan.FromMilliseconds(1200), "twelve of the system's blinks, two of Passenger's own");
            Assert.True(rig.Editor.Blinks - blinks >= 4, $"With the system's caret blinking every tenth of a second the editor's blinked {rig.Editor.Blinks - blinks} times in 1.2 s");
        }
        rig.Window.Close();
    }

    private void With_the_system_keeping_carets_steady_the_terminals_cursor_stays_drawn_though_its_setting_blinks_it()
    {
        string folder = TestFolders.Create("motion-");
        try
        {
            (MainWindow window, TerminalSession shell) = TerminalTests.Open(folder, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh");
            window.ApplySettings(window.Settings with { TerminalCursorBlinking = true, TerminalCursorStyle = CursorShape.Block });
            Ui.Settle();
            TerminalView view = window.TerminalPanel.View;
            long blinks = view.Blinks;
            Ui.Hold(ThreeBlinks, "three of Passenger's own blinks");
            Assert.True(view.Blinks > blinks, "The terminal's cursor never blinked with its setting on, so a steady one proves nothing");

            using (SystemMotion.StandIn(Steady))
            {
                Ui.Settle();
                blinks = view.Blinks;
                Ui.Hold(ThreeBlinks, "what would be three blinks");
                Ui.Draw();
                Assert.True(view.Blinks == blinks, $"With the system keeping carets steady the terminal's cursor blinked {view.Blinks - blinks} times");
                Assert.True(Ui.Pixel(window, CursorCell(window, view, shell)) != TerminalBackground(window, view),
                    "With the system keeping carets steady the terminal's cursor was not drawn");
            }
            window.Close();
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    private void A_fields_caret_blinks_as_the_system_asks_and_not_at_all_where_it_keeps_carets_steady()
    {
        TextBox field = new() { Width = 200 };
        Window window = new() { Width = 300, Height = 100, Content = field };
        window.Show();
        field.Focus();
        Ui.Settle();
        using (SystemMotion.StandIn(Steady))
        {
            Ui.Settle();
            Assert.True(field.CaretBlinkInterval == TimeSpan.Zero, $"With the system keeping carets steady a field's caret blinks every {field.CaretBlinkInterval.TotalMilliseconds} ms");
        }
        using (SystemMotion.StandIn(Blinking(300, 300)))
        {
            Ui.Settle();
            Assert.True(field.CaretBlinkInterval == TimeSpan.FromMilliseconds(300), $"With the system's caret blinking every 300 ms a field's blinks every {field.CaretBlinkInterval.TotalMilliseconds} ms");
        }
        window.Close();
    }

    private void With_less_motion_a_touchs_fling_stops_where_the_finger_lets_go()
    {
        double Fling()
        {
            StackPanel rows = new();
            for (int i = 0; i < 400; i++)
            {
                rows.Children.Add(new TextBlock { Text = $"Row {i}", Height = 24 });
            }
            ScrollViewer scroller = new() { Content = rows };
            Window window = new() { Width = 400, Height = 600, Content = scroller };
            window.Show();
            Ui.Settle();
            Ui.Fling(window, new Point(200, 500), new Point(200, 140), moves: 6);
            double let = scroller.Offset.Y;
            for (int frame = 0; frame < 30; frame++)
            {
                Ui.Hold(TimeSpan.FromMilliseconds(16), "a frame of a coast");
            }
            double coast = scroller.Offset.Y - let;
            Assert.True(let > 0, "The finger's drag never scrolled the list");
            window.Close();
            return coast;
        }

        double full = Fling();
        Assert.True(full > 0, "With full motion a fling never coasted, so one that stops proves nothing");
        using (SystemMotion.StandIn(Still))
        {
            double still = Fling();
            Assert.True(still == 0, $"With less motion asked a fling coasted {still:0} px after the finger let go");
        }
    }

    private void A_working_ring_put_back_in_its_window_turns_again_and_with_less_motion_stands_still()
    {
        WorkingRing ring = new() { Width = 16, Height = 16 };
        Window window = new() { Width = 100, Height = 100, Content = ring };
        window.Show();
        Ui.Settle();
        Assert.True(ring.Turning, "The working ring never turned with full motion");
        // As a tool window's tab left and shown again takes its buttons' rings out and puts them back at their size.
        window.Content = null;
        Ui.Settle();
        window.Content = ring;
        Ui.Settle();
        using (DrawnFrames frames = new(window))
        {
            Ui.Hold(TimeSpan.FromMilliseconds(500), "half a second of the ring's turns");
            Assert.True(ring.Turning && frames.Count > 2, $"A working ring taken out of its window and put back at its size drew {frames.Count} frames in half a second: it stood still while its work went on");
        }
        using (SystemMotion.StandIn(Still))
        {
            Ui.Settle();
            Assert.False(ring.Turning, "With less motion asked the working ring still turned");
        }
        Ui.Settle();
        Assert.True(ring.Turning, "Once full motion was asked again the working ring stood still");
        window.Close();
    }

    private void With_less_motion_the_editor_lands_a_fling_and_a_page_in_the_frame_they_come_in()
    {
        using IDisposable still = SystemMotion.StandIn(Still);
        EditorRig rig = new(string.Join('\n', Enumerable.Range(0, 2000).Select(i => $"int line{i} = {i};")));
        CodeEditor editor = rig.Editor;
        Ui.Press(rig.Window, "PAGEDOWN");
        Ui.Draw();
        Vector paged = editor.ScrollOffset;
        Ui.Hold(TimeSpan.FromMilliseconds(300), "frames after the page");
        Ui.Draw();
        Assert.True(paged.Y > 0 && editor.ScrollOffset == paged, $"A page down stood at {paged.Y:0} in its frame and at {editor.ScrollOffset.Y:0} after");

        Point over = editor.TranslatePoint(new Point(editor.Bounds.Width / 2, editor.Bounds.Height / 2), rig.Window)!.Value;
        for (int notch = 0; notch < 8; notch++)
        {
            rig.Window.MouseWheel(over, new Vector(0, -3));
        }
        Ui.Draw();
        Vector flung = editor.ScrollOffset;
        Ui.Hold(TimeSpan.FromMilliseconds(300), "frames after the fling");
        Ui.Draw();
        Assert.True(flung.Y > paged.Y && editor.ScrollOffset == flung, $"A fling from {paged.Y:0} stood at {flung.Y:0} in its frame and at {editor.ScrollOffset.Y:0} after");
        rig.Window.Close();
    }

    private void With_less_motion_the_code_map_takes_its_strength_under_the_pointer_at_once()
    {
        using IDisposable still = SystemMotion.StandIn(Still);
        EditorRig rig = new(string.Concat(Enumerable.Range(0, 40).Select(i => $"int line{i} = {i};\n")));
        CodeEditor editor = rig.Editor;
        editor.ShowCodeMap = true;
        Ui.Settle();
        double rest = editor.CodeMapStrength;
        Rect map = editor.CodeMapArea;
        rig.Window.MouseMove(editor.TranslatePoint(new Point(map.Center.X, map.Bottom - 4), rig.Window)!.Value);
        Ui.Draw();
        double over = editor.CodeMapStrength;
        Ui.Hold(TimeSpan.FromMilliseconds(400), "what would be the ease");
        Ui.Draw();
        Assert.True(over > rest && editor.CodeMapStrength == over, $"With less motion the map went from {rest} to {over} in the pointer's frame and {editor.CodeMapStrength} after");
        rig.Window.Close();
    }

    /// <summary>The window of a Passenger whose windows nobody sees (an agent's own), standing still as such a Passenger does
    /// (<see cref="MotionAsked.Unseen"/>), draws no frame at rest while its work's ring would turn and its editor's caret
    /// blink, where with full motion they drew frame after frame; the picture asked of it then shows both, whole.</summary>
    private void A_window_standing_still_as_one_nobody_sees_draws_no_frame_at_rest_and_its_picture_whole()
    {
        string folder = TestFolders.Create("motion-");
        try
        {
            File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            window.OpenFile(Path.Combine(folder, "One.cs"));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            // At the line's end, so no glyph stands beside the caret.
            Ui.Press(window, "END");
            using Working work = window.Actions.Work.Begin("test.packing", "Packing") ?? throw new Xunit.Sdk.XunitException("The work did not begin");
            WorkingRing ring = window.GetVisualDescendants().OfType<WorkingRing>().Single(r => r.Name == "StatusWorking");
            Ui.Settle();
            Assert.True(ring.IsEffectivelyVisible && ring.Turning, "The status bar's ring does not turn while work is under way with full motion");
            using DrawnFrames frames = new(window);
            Ui.Hold(TimeSpan.FromSeconds(1), "a second of the ring's turns and the caret's blinks");
            int moving = frames.Count;
            Assert.True(moving > 1, $"With full motion a second of the ring's turns and the caret's blinks drew {moving} frames, so none standing still proves nothing");

            using (SystemMotion.StandIn(MotionAsked.Unseen))
            {
                Ui.Settle();
                int still = frames.Count;
                Ui.Hold(TimeSpan.FromSeconds(1), "a second the ring would turn and the caret blink in");
                Assert.True(frames.Count == still, $"Standing still, the window drew {frames.Count - still} frames in a second at rest, where full motion drew {moving}");
                Assert.True(CaretDrawn(window, editor), "The picture of the window standing still has no caret");
                double radius = ring.Bounds.Width / 2 - WorkingRing.Stroke;
                Point centre = ring.TranslatePoint(new Point(ring.Bounds.Width / 2, ring.Bounds.Height / 2), window)!.Value;
                Assert.True(Ui.Pixel(window, centre + new Point(radius, 0)) != Ui.Pixel(window, centre), "The picture of the window standing still has no ring where its work is under way");
            }
            window.Close();
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>The frames the compositor draws of a window: a visual of the window's size over it, which every frame drawn
    /// draws, whatever part of the window changed.</summary>
    private sealed class DrawnFrames : CompositionCustomVisualHandler, IDisposable
    {
        private readonly Visual over;
        private int count;

        public DrawnFrames(Visual over)
        {
            this.over = over;
            CompositionVisual visual = ElementComposition.GetElementVisual(over) ?? throw new InvalidOperationException("The window has no composition visual");
            CompositionCustomVisual counter = visual.Compositor.CreateCustomVisual(this);
            counter.Size = new Vector(over.Bounds.Width, over.Bounds.Height);
            ElementComposition.SetElementChildVisual(over, counter);
        }

        public int Count => Volatile.Read(ref count);

        public override void OnRender(ImmediateDrawingContext drawingContext) => Interlocked.Increment(ref count);

        public void Dispose() => ElementComposition.SetElementChildVisual(over, null);
    }

    private void A_window_coming_in_front_reads_the_system_again()
    {
        MotionAsked system = MotionAsked.Default;
        using IDisposable asked = SystemMotion.StandIn(() => system);
        string folder = TestFolders.Create("motion-");
        try
        {
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            Assert.False(SystemMotion.InForce.ReducesMotion);
            system = new MotionAsked(true, CaretBlink.Steady);
            Ui.Settle();
            Assert.False(SystemMotion.InForce.ReducesMotion, "The system was read again with no window coming in front");
            window.Activate();
            Ui.Settle();
            Assert.True(SystemMotion.InForce == system, $"A window come in front left {SystemMotion.InForce} in force where the system asked {system}");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A notch of the wheel moves the editor whole lines of its own, as many as the system says a notch moves, or
    /// a page less a line where it says a page; a change in the system's settings reaches the open editor as a window
    /// comes in front, never before. Settings' own lines stand in the system's place, shown before Apply, kept whatever the
    /// system says next, and From the system gives them back (#3251).</summary>
    private void A_notch_of_the_wheel_moves_the_editor_the_lines_the_system_says_read_again_as_a_window_comes_in_front()
    {
        WheelAsked system = new(5, 3);
        using IDisposable asked = SystemWheel.StandIn(() => system);
        string folder = TestFolders.Create("motion-");
        try
        {
            string path = Path.Combine(folder, "Long.txt");
            File.WriteAllText(path, string.Concat(Enumerable.Range(0, 600).Select(i => $"line {i}\n")));
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            window.OpenFile(path);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Point middle = editor.TranslatePoint(new Point(editor.Bounds.Width / 2, editor.Bounds.Height / 2), window)!.Value;
            double first = Notch();
            Assert.True(Math.Abs(first - 5) < 0.01, $"A notch moved the editor {first} lines, not the five the system says a notch moves");
            system = new WheelAsked(2, 3);
            double unread = Notch();
            Assert.True(Math.Abs(unread - 5) < 0.01, $"A notch moved the editor {unread} lines, not five: the system was read again with no window coming in front");
            window.Activate();
            Ui.Settle();
            double read = Notch();
            Assert.True(Math.Abs(read - 2) < 0.01, $"A window come in front left a notch moving {read} lines, not the two the system now says");
            system = new WheelAsked(2, 3, ByPage: true);
            window.Activate();
            Ui.Settle();
            double page = Math.Floor(editor.Bounds.Height / editor.LineHeight) - 1;
            double moved = Notch();
            Assert.True(Math.Abs(moved - page) <= 1, $"With the system asking a page a notch, a notch moved {moved} lines, not a page of about {page}");

            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            string row = SettingsWords.WheelLinesLabel.Shown;
            CheckBox fromSystem = SettingsTests.Editor<CheckBox>(dialog, row);
            Assert.True(fromSystem.IsChecked == true && !SettingsTests.Editor<NumericUpDown>(dialog, row).IsEnabled,
                "The wheel's lines, never set, are not From the system, their number greyed");
            Ui.Click(fromSystem);
            SettingsTests.Editor<NumericUpDown>(dialog, row).Value = 7;
            Ui.Settle();
            Assert.True(WheelSteps.InForce is { Lines: 7, ByPage: false }, $"Seven lines a notch, not yet applied, left {WheelSteps.InForce} in force: Settings shows no wheel before Apply");
            dialog.Ok();
            Ui.Settle();
            window.Activate();
            Ui.Settle();
            double own = Notch();
            Assert.True(window.Settings.WheelLines == 7 && Math.Abs(own - 7) < 0.01,
                $"With Settings' seven lines a notch kept as {window.Settings.WheelLines}, a notch moved {own} lines after the system was read again");
            window.ApplySettings(window.Settings with { WheelLines = null });
            Ui.Settle();
            double back = Notch();
            Assert.True(Math.Abs(back - page) <= 1, $"From the system again, a notch moved {back} lines, not the system's page of about {page}");
            window.Close();

            double Notch()
            {
                double before = editor.ScrollOffset.Y;
                window.MouseWheel(middle, new Vector(0, -1));
                Ui.Settle();
                return (editor.ScrollOffset.Y - before) / editor.LineHeight;
            }
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    private void Settings_caret_width_draws_the_editors_caret_and_the_terminals_line_cursor_that_broad()
    {
        string folder = TestFolders.Create("motion-");
        try
        {
            using IDisposable steady = SystemMotion.StandIn(Steady);
            File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
            (MainWindow window, TerminalSession shell) = TerminalTests.Open(folder, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh");
            window.ApplySettings(window.Settings with { TerminalCursorStyle = CursorShape.Bar });
            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            SettingsTests.Editor<NumericUpDown>(dialog, "Caret width").Value = 6;
            dialog.Ok();
            Ui.Settle();
            Assert.Equal(6, window.Settings.CaretWidth);

            TerminalView view = window.TerminalPanel.View;
            Point cell = CursorCell(window, view, shell);
            Color cursor = ((ISolidColorBrush)view.FindResource(window.ActualThemeVariant, TokenKeys.Terminal_Cursor)!).Color;
            int line = Broad(x => Ui.Pixel(window, new Point(x, cell.Y)) == cursor, cell.X - (view.PointOf(0, 1).X - view.PointOf(0, 0).X) / 2 - 1);
            Assert.True(line == 6, $"The terminal's line cursor was drawn {line} broad where Settings asks 6 (its keys {(view.IsFocused ? "in it" : "elsewhere")}, its width {view.CursorWidth})");

            window.OpenFile(Path.Combine(folder, "One.cs"));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            // At the line's end, so no glyph stands beside the caret.
            Ui.Press(window, "END");
            Point caret = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret) + new Point(0, editor.LineHeight / 2), window)!.Value;
            Color colour = ((ISolidColorBrush)editor.FindResource(window.ActualThemeVariant, TokenKeys.Editor_Caret)!).Color;
            int drawn = Broad(x => Ui.Pixel(window, new Point(x, caret.Y)) == colour, caret.X - 2);
            Assert.True(drawn == 6, $"The editor's caret was drawn {drawn} broad where Settings asks 6");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    private void A_longer_wait_for_a_shortcuts_second_key_holds_its_first_past_two_seconds()
    {
        string folder = TestFolders.Create("motion-");
        try
        {
            File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            window.OpenFile(Path.Combine(folder, "One.cs"));
            window.ApplySettings(window.Settings with { ChordWaitSeconds = 8 });
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            string first = Ui.Shortcut(EditorActions.Comment);
            Ui.Press(window, first);
            Ui.Hold(TimeSpan.FromSeconds(3), "past the two seconds a first key waits by default");
            Assert.StartsWith("Prefix key pressed: ", window.Status);
            Ui.Type(window, "C", "c");
            Ui.Settle();
            Assert.StartsWith("//", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    private void The_systems_own_answer_is_read_whatever_stands_in_for_it()
    {
        MotionAsked read = Ui.Await(SystemMotion.ReadSystemAsync(), "the system's motion and caret settings");
        TestContext.Current.TestOutputHelper?.WriteLine($"{Environment.OSVersion}: the system asks for {read}");
        Assert.True(!read.Blink.Blinks || read.Blink.Shown >= TimeSpan.FromMilliseconds(50), $"The system's caret was read as blinking every {read.Blink.Shown.TotalMilliseconds} ms");
    }

    /// <summary>Whether the editor's caret is drawn where it stands, in the caret's colour.</summary>
    private static bool CaretDrawn(TopLevel window, CodeEditor editor)
    {
        Point at = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret) + new Point(1, editor.LineHeight / 2), window)!.Value;
        Color caret = ((ISolidColorBrush)editor.FindResource(window.ActualThemeVariant, TokenKeys.Editor_Caret)!).Color;
        return Ui.Pixel(window, at) == caret;
    }

    /// <summary>The middle of the cell the terminal's cursor stands in, in the window.</summary>
    private static Point CursorCell(TopLevel window, TerminalView view, TerminalSession shell) =>
        view.TranslatePoint(view.PointOf(shell.Screen.ScreenTop + shell.Screen.CursorRow, shell.Screen.CursorColumn), window)!.Value;

    private static Color TerminalBackground(TopLevel window, TerminalView view) =>
        ((ISolidColorBrush)view.FindResource(window.ActualThemeVariant, TokenKeys.Terminal_Background)!).Color;

    /// <summary>How many whole units in a row from <paramref name="from"/> on hold what <paramref name="drawn"/> asks, after
    /// any that do not.</summary>
    private static int Broad(Func<double, bool> drawn, double from)
    {
        double x = Math.Floor(from) + 0.5;
        for (int i = 0; i < 40 && !drawn(x); i++)
        {
            x++;
        }
        int broad = 0;
        while (broad < 40 && drawn(x + broad))
        {
            broad++;
        }
        return broad;
    }
}
