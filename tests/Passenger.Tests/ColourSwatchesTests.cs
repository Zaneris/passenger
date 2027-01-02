using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Mcp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A C# colour's swatch, drawn before the colour in its line, picked while its file changes: the colour chosen is
/// written where the call is as the file now stands, a line an agent added above it kept, and refused, writing nothing,
/// where the call's own text was changed meanwhile; each colour of a line its own swatch, picked alone.</summary>
[SameOnEverySystem]
public sealed class ColourSwatchesTests : IDisposable
{
    private const string Palette = "class Palette\n{\n    static object Brand = Avalonia.Media.Color.FromRgb(0x33, 0x66, 0x99);\n}\n";

    /// <summary>A line of four colours: two named, one a call, and one that lets everything through.</summary>
    private const string Theme = "using Avalonia.Media;\n\nclass Theme\n{\n    static object[] All = [Colors.RoyalBlue, Colors.Plum, Color.FromRgb(220, 20, 60), Colors.Transparent];\n}\n";

    private readonly string folder = TestFolders.Create("swatches-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>A colour chosen in the picker changes its call where a line added above moved it, writes nothing where
    /// the call's text changed, saying so, and a picker closes as an editor window becomes active, the one opened there
    /// writing its own colour.</summary>
    [AvaloniaFact]
    public void A_colour_chosen_writes_its_own_call_or_nothing_saying_why()
    {
        Flow.StepApart<ColourSwatchesTests>("a colour chosen after a line was added above its call changes the call and keeps the line", t => t.A_colour_chosen_after_a_line_was_added_above_its_call_changes_the_call_and_keeps_the_line());
        Flow.StepApart<ColourSwatchesTests>("a colour chosen after its call's text was changed writes nothing and says so", t => t.A_colour_chosen_after_its_calls_text_was_changed_writes_nothing_and_says_so());
        Flow.StepApart<ColourSwatchesTests>("a picker closes as an editor window becomes active and the one opened there writes its own colour", t => t.A_picker_closes_as_an_editor_window_becomes_active_and_the_one_opened_there_writes_its_own_colour());
        Flow.StepApart<ColourSwatchesTests>("a colour chosen keeps to the calls its project's framework has", t => t.A_colour_chosen_keeps_to_the_calls_its_projects_framework_has());
        Flow.StepApart<ColourSwatchesTests>("a shade taken at the square's grey edge keeps the hue the picker had", t => t.A_shade_taken_at_the_squares_grey_edge_keeps_the_hue_the_picker_had());
        Flow.StepApart<ColourSwatchesTests>("each colour of a line has its own swatch before it and each is picked and written alone", t => t.Each_colour_of_a_line_has_its_own_swatch_before_it_and_each_is_picked_and_written_alone());
    }

    /// <summary>A line of four colours shows a swatch before each, left to right in the line, a transparent one's square the
    /// editor's own ground: a click on the second opens the picker on its colour alone and writes over its own text, the
    /// others' left as they were, and Choose Color… in Show Fixes and Refactorings, with the caret in the third, opens the
    /// picker on that one.</summary>
    private void Each_colour_of_a_line_has_its_own_swatch_before_it_and_each_is_picked_and_written_alone()
    {
        string path = TestFolders.Write(folder, "Theme.cs", Theme);
        MainWindow window = Ui.OpenFolder(folder, 1200, 800, languageServer: false);
        window.OpenFile(path);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Point[] swatches = [Ui.Swatch(editor, "Colors.RoyalBlue"), Ui.Swatch(editor, "Colors.Plum"), Ui.Swatch(editor, "Color.FromRgb"), Ui.Swatch(editor, "Colors.Transparent")];
        Assert.True(swatches.Skip(1).Select((s, i) => swatches[i].X < s.X && s.Y == swatches[0].Y).All(along => along),
            $"The line's swatches stand at {string.Join(", ", swatches)}, not one before each colour along the line");
        Assert.Equal(Avalonia.Media.Colors.Plum, Ui.Pixel(window, editor.TranslatePoint(swatches[1], window)!.Value));
        // The empty line under the using shows the editor's ground, at the same column and as far into its row.
        double row = swatches[3].Y - editor.PointOf(editor.Document.Snapshot.GetLineStart(4)).Y;
        Point ground = new(swatches[3].X, editor.PointOf(editor.Document.Snapshot.GetLineStart(1)).Y + row);
        Assert.True(Ui.Pixel(window, editor.TranslatePoint(swatches[3], window)!.Value) == Ui.Pixel(window, editor.TranslatePoint(ground, window)!.Value),
            "A transparent colour's swatch is filled, where it shows the editor's ground as the colour lets it through");

        Ui.Click(editor, swatches[1]);
        Assert.Equal("#DDA0DD", window.PickingColour);
        window.KeyTextInput("#AA0000");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Equal("    static object[] All = [Colors.RoyalBlue, Color.FromRgb(170, 0, 0), Color.FromRgb(220, 20, 60), Colors.Transparent];", editor.Document.Snapshot.GetLineText(4));

        Ui.PlaceAfter(editor, "FromRgb(220");
        Ui.Run(window, AppActions.QuickFix);
        string choose = WindowWords.ChooseColour.Shown;
        Ui.WaitFor(() => window.Assist.Offered.Contains(choose), () => $"'{choose}' among the fixes offered: {string.Join("; ", window.Assist.Offered)}");
        for (int down = window.Assist.Offered.ToList().IndexOf(choose); down > 0; down--)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Equal("#DC143C", window.PickingColour);
        Ui.Press(window, "ESCAPE");
        window.Close();
    }

    /// <summary>An opaque colour chosen for System.Drawing's FromArgb leaves it FromArgb, and one that lets through chosen for
    /// a FromRgb of a .NET MAUI project is FromRgba: neither framework has the other call, so the file would stop compiling (#4172).</summary>
    private void A_colour_chosen_keeps_to_the_calls_its_projects_framework_has()
    {
        TestFolders.Write(folder, "Shop.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n"
            + "  <ItemGroup>\n    <PackageReference Include=\"Microsoft.Maui.Graphics\" Version=\"10.0.0\" />\n  </ItemGroup>\n</Project>\n");
        string path = TestFolders.Write(folder, "Shades.cs", "class Shades\n{\n    object a = System.Drawing.Color.FromArgb(128, 0, 0, 0);\n    object b = Microsoft.Maui.Graphics.Color.FromRgb(1, 2, 3);\n}\n");
        MainWindow window = Ui.OpenFolder(folder, 1200, 800, languageServer: false);
        window.OpenFile(path);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        foreach ((string call, string chosen) in new[] { ("System.Drawing.Color", "#102030"), ("Microsoft.Maui.Graphics.Color", "#80102030") })
        {
            Ui.Click(editor, Ui.Swatch(editor, call));
            window.KeyTextInput(chosen);
            Ui.Press(window, "ENTER");
            Ui.Settle();
        }
        Assert.Equal("class Shades\n{\n    object a = System.Drawing.Color.FromArgb(255, 16, 32, 48);\n    object b = Microsoft.Maui.Graphics.Color.FromRgba(16, 32, 48, 128);\n}\n",
            editor.Document.Snapshot.ToString());
        window.Close();
    }

    /// <summary>A grey has no hue of its own, so a shade taken at the square's left edge leaves the hue as it was: the
    /// square's full corner taken next is the brand's blue at its brightest, never the red a grey's hex reads as.</summary>
    private void A_shade_taken_at_the_squares_grey_edge_keeps_the_hue_the_picker_had()
    {
        (MainWindow window, CodeEditor editor) = Open();
        Pick(window, editor);
        Passenger.App.Xaml.ColourPicker picker = window.GetVisualDescendants().OfType<Passenger.App.Xaml.ColourPicker>().Single(p => p.IsEffectivelyVisible);
        Control shades = picker.Shades;
        // Dragged past the square's edges, the pointer held there takes the edge itself.
        void Drag(Point from, Point past)
        {
            window.MouseDown(shades.TranslatePoint(from, window)!.Value, Avalonia.Input.MouseButton.Left);
            window.MouseMove(shades.TranslatePoint(past, window)!.Value, Avalonia.Input.RawInputModifiers.LeftMouseButton);
            window.MouseUp(shades.TranslatePoint(past, window)!.Value, Avalonia.Input.MouseButton.Left);
            Ui.Settle();
        }
        Drag(new Point(4, shades.Bounds.Height / 2), new Point(-20, shades.Bounds.Height / 2));
        (int red, int green, int blue) = Channels(window.PickingColour);
        Assert.True(red == green && green == blue, $"The square's left edge took {window.PickingColour}, not a grey");
        Drag(new Point(shades.Bounds.Width / 2, shades.Bounds.Height / 2), new Point(shades.Bounds.Width + 20, -20));
        (red, green, blue) = Channels(window.PickingColour);
        Assert.True(red < 8 && green is > 120 and < 136 && blue > 247, $"The square's corner after its grey edge took {window.PickingColour}, not #336699's hue at its brightest");
        Ui.Press(window, "ESCAPE");
        Assert.Equal(Palette, editor.Document.Snapshot.ToString());
        window.Close();
    }

    private void A_colour_chosen_after_a_line_was_added_above_its_call_changes_the_call_and_keeps_the_line()
    {
        (MainWindow window, CodeEditor editor) = Open();
        PassengerTools agent = new(window);
        Pick(window, editor);
        Ui.Await(agent.Edit("Palette.cs", "class Palette\n{\n", "class Palette\n{\n    // The brand's own blue, as the style guide gives it.\n"), "the agent's line above the call");
        Assert.Equal("#336699", window.PickingColour);
        window.KeyTextInput("#AA0000");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        string now = editor.Document.Snapshot.ToString();
        Assert.True(now == "class Palette\n{\n    // The brand's own blue, as the style guide gives it.\n    static object Brand = Avalonia.Media.Color.FromRgb(170, 0, 0);\n}\n",
            $"The colour was not written over the call where it is now ({window.Status}):\n{now}");
        window.Close();
    }

    private void A_colour_chosen_after_its_calls_text_was_changed_writes_nothing_and_says_so()
    {
        (MainWindow window, CodeEditor editor) = Open();
        PassengerTools agent = new(window);
        Pick(window, editor);
        Ui.Await(agent.Edit("Palette.cs", "FromRgb(0x33,", "FromRgb(0x44,"), "the agent's change of the call");
        string changed = editor.Document.Snapshot.ToString();
        window.KeyTextInput("#AA0000");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Equal("The color was edited meanwhile: choose it again", window.Status);
        Assert.Equal(changed, editor.Document.Snapshot.ToString());
        window.Close();
    }

    /// <summary>A picker open in the main window closes once an editor in a window of its own becomes the active one, as the
    /// popups placed at a line do, and the picker opened there is that window's own: its Choose writes its colour over its
    /// own call and closes it there, the main window's file left as it was.</summary>
    private void A_picker_closes_as_an_editor_window_becomes_active_and_the_one_opened_there_writes_its_own_colour()
    {
        string accent = TestFolders.Write(folder, "Accent.cs", "class Accent\n{\n    static object Shade = Avalonia.Media.Color.FromRgb(0x11, 0x22, 0x33);\n}\n");
        (MainWindow window, CodeEditor editor) = Open();
        List<Window> opened = [];
        using IDisposable watching = Window.WindowOpenedEvent.AddClassHandler<Window>((shown, _) => opened.Add(shown));
        window.OpenFile(accent);
        OpenDocument accentShown = window.EditorArea.Active!;
        Ui.WaitFor(() => accentShown.Swatches.Count == 1, "the swatch of Accent's colour");
        Ui.Press(window, "shift F4");
        Ui.Settle();
        Window editors = opened.LastOrDefault(w => w is not MainWindow && w.IsVisible) ?? throw new Xunit.Sdk.XunitException("Open Tab in New Window opened no window of its own");
        CodeEditor there = editors.GetVisualDescendants().OfType<EditorGroup>().Single().Editor;
        Assert.Same(accentShown.Text, there.Document);

        Pick(window, editor);
        Passenger.App.Xaml.ColourPicker first = window.GetVisualDescendants().OfType<Passenger.App.Xaml.ColourPicker>().Single(p => p.IsEffectivelyVisible);
        Ui.Click(there, Ui.Swatch(there, "Avalonia.Media.Color.FromRgb"));
        Assert.Equal("#112233", window.PickingColour);
        Assert.False(first.IsAttachedToVisualTree(), "The main window's picker stayed open once an editor in a window of its own became the active one and opened its own");
        Passenger.App.Xaml.ColourPicker second = editors.GetVisualDescendants().OfType<Passenger.App.Xaml.ColourPicker>().Single(p => p.IsEffectivelyVisible);

        editors.KeyTextInput("#AA0000");
        Ui.Click(second.GetVisualDescendants().OfType<Button>().Single(b => b.Content is "Choose"));
        Ui.Settle();
        Assert.False(second.IsAttachedToVisualTree(), "The editor window's picker stayed open once its Choose was pressed");
        Assert.Null(window.PickingColour);
        Assert.True(there.Document.Snapshot.ToString().Contains("FromRgb(170, 0, 0)", StringComparison.Ordinal),
            $"Choose in the editor window's picker did not write its colour over its own call ({window.Status}):\n{there.Document.Snapshot}");
        Assert.Equal(Palette, editor.Document.Snapshot.ToString());
        window.Close();
    }

    /// <summary>The folder open with no C# language server, which swatches ask nothing of, the palette shown with its
    /// call's swatch; in a window of the size given.</summary>
    private (MainWindow Window, CodeEditor Editor) Open(double width = 1200, double height = 800)
    {
        string path = TestFolders.Write(folder, "Palette.cs", Palette);
        MainWindow window = Ui.OpenFolder(folder, width, height, languageServer: false);
        window.OpenFile(path);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        OpenDocument shown = window.EditorArea.Active!;
        Ui.WaitFor(() => shown.Swatches.Count == 1, "the swatch of the colour FromRgb makes");
        return (window, editor);
    }

    /// <summary>A picker's opaque colour's red, green and blue, from its hex.</summary>
    private static (int Red, int Green, int Blue) Channels(string? hex)
    {
        Assert.NotNull(hex);
        int Of(int at) => int.Parse(hex.AsSpan(at, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
        return (Of(1), Of(3), Of(5));
    }

    /// <summary>Opens the picker on the call's swatch, as a click on it does.</summary>
    private static void Pick(MainWindow window, CodeEditor editor)
    {
        Ui.Click(editor, Ui.Swatch(editor, "Avalonia.Media.Color.FromRgb"));
        Assert.Equal("#336699", window.PickingColour);
    }
}
