using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The Breakpoints window's rows turn a breakpoint off and on (#4133), by their box and by their menu alike, and leave what is typed
/// in its properties.</summary>
public sealed class BreakpointsWindowTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("breakpoints-window-"));

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void Disable_and_Enable_in_a_rows_menu_and_its_box_turn_the_breakpoint_and_keep_what_is_typed()
    {
        string file = TestFolders.Write(folder, "One.cs", "class One\n{\n    void M()\n    {\n        int x = 1;\n    }\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        LineBreakpoint breakpoint = window.Debugger.Breakpoints.Set(file, 4);
        window.ShowBreakpoints(breakpoint);
        Ui.Settle();
        BreakpointsWindow shown = Assert.IsType<BreakpointsWindow>(window.Popup);
        ListBox list = shown.GetVisualDescendants().OfType<ListBox>().First(l => l.Items.OfType<ListBoxItem>().Any(i => i.Tag == breakpoint));
        ListBoxItem Row() => list.Items.OfType<ListBoxItem>().Single(i => i.Tag == breakpoint);
        CheckBox Box() => Row().GetVisualDescendants().OfType<CheckBox>().First();
        CheckBox Pane() => shown.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Content is not null && Ui.WordsOf(b) == DebuggingWords.BreakpointEnabled.English);

        foreach ((Words title, bool on) in new[] { (DebuggingWords.Disable, false), (DebuggingWords.Enable, true) })
        {
            Ui.ChooseFromRowMenu(list, Row(), title.Shown);
            Assert.True(breakpoint.Enabled == on && Box().IsChecked == on && Pane().IsChecked == on,
                $"{title.English} left the breakpoint {(breakpoint.Enabled ? "on" : "off")}, its row's box {Box().IsChecked} and the pane's {Pane().IsChecked}");
        }

        TextBox condition = shown.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.PlaceholderText == DebuggingWords.CSharpCondition.Shown);
        condition.Focus();
        window.KeyTextInput("x > 1");
        foreach (bool on in new[] { false, true })
        {
            Ui.Click(Box());
            Assert.True(breakpoint.Enabled == on && Pane().IsChecked == on, $"The row's box left the breakpoint {(breakpoint.Enabled ? "on" : "off")}");
            Assert.Equal("x > 1", condition.Text);
        }
        window.Close();
    }
}
