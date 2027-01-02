using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>Every console and log is found in, cleared and followed to its links in one way (#3810), wherever it stands.</summary>
public sealed class ConsolesTests : IDisposable
{
    private readonly string folder = TestFolders.Create("consoles-");

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void Consoles_are_found_in_and_cleared_where_they_are_and_open_what_runs_here_in_the_browser_chosen()
    {
        Flow.StepApart<ConsolesTests>("Find and Clear Console act on the console with the keys, never one not shown", t => t.Find_and_Clear_Console_act_on_the_console_shown());
        Flow.StepApart<ConsolesTests>("an address a program serves here opens in the browser Settings names, any other in the system's", t => t.An_address_served_here_opens_in_the_browser_chosen_and_any_other_in_the_systems());
    }

    private void Find_and_Clear_Console_act_on_the_console_shown()
    {
        TestFolders.Write(folder, "Notes.txt", "notes\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile("Notes.txt");
            window.EditorArea.CodeEditor.Focus();
            Assert.Equal(Refusals.NoConsoleShown, window.Actions.WhyNot(AppActions.ClearConsole, window.Actions.Context()));
            OutputView build = window.BottomPanel.Build;
            build.Append("built\n");
            window.ShowToolWindow(ToolWindowIds.Build);
            Ui.Settle();
            build.Editor.Focus();
            Ui.Press(window, Ui.Shortcut(AppActions.Find));
            Assert.True(build.Find.IsVisible && !window.EditorArea.FindBar.IsVisible, "Find with the keys in the Build window's console opened elsewhere");
            Ui.Press(window, "ESCAPE");
            build.Editor.Focus();
            Assert.True(window.Perform(AppActions.ClearConsole), $"Clear Console with the keys in a console: {window.Status}");
            Assert.Equal(0, build.Document.Snapshot.Length);

            // The Run window's Telemetry shows no console, so Find has none to go to there.
            window.ShowToolWindow(ToolWindowIds.Run);
            Ui.Settle();
            RunPane run = window.BottomPanel.RunWindow;
            Assert.NotNull(window.BottomPanel.Run.Find);
            run.Console.IsVisible = false;
            Ui.Settle();
            Assert.Equal(Refusals.NoConsoleShown, window.Actions.WhyNot(AppActions.ClearConsole, new ActionContext(null, window.EditorArea.CodeEditor, run, window.DockHost[ToolWindowIds.Run], null)));
            run.Console.IsVisible = true;
        }
        finally
        {
            window.Close();
        }
    }

    private void An_address_served_here_opens_in_the_browser_chosen_and_any_other_in_the_systems()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            string browser = Path.Combine(folder, OperatingSystem.IsWindows() ? "browser.exe" : "browser");
            File.Copy(Environment.ProcessPath!, browser);
            window.ApplySettings(window.Settings with { Browser = $"\"{browser}\"" });
            window.OpenLink(new WebLink(new Uri("https://example.com/docs")));
            Ui.Settle();
            Assert.Empty(window.BrowsersStarted);
            window.OpenLink(new WebLink(new Uri("http://localhost:5123/status")));
            Ui.WaitFor(() => window.BrowsersStarted.Count == 1, () => $"the page served here opened in the browser Settings names ({window.Status})");
            Assert.Contains("http://localhost:5123/status", window.BrowsersStarted[0], StringComparison.Ordinal);
            Assert.Equal(2, window.Browsed.Count);
        }
        finally
        {
            window.Close();
        }
    }
}
