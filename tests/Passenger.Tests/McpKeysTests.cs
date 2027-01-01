using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Terminal;

namespace Passenger.Tests;

/// <summary>A person typing in the Terminal while an agent attached to their window runs, builds and debugs: every letter
/// reaches their shell, whatever the agent starts waiting behind it, and the code open beside it stays as it was.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpKeysTests : McpRig, IClassFixture<RestoredFolders>
{
    public McpKeysTests(RestoredFolders folders)
        : base(folders) => folders.Expect(1);

    /// <summary>A program whose end is a comment, so that letters typed there are built with it.</summary>
    private const string Code = "int round = 0;\nround++;\nSystem.Console.WriteLine($\"round {round}\");\n//";

    /// <summary>A letter no prompt and no answer of the shell's has.</summary>
    private const string Letter = "q";

    private const string InRunWindow = "In the Run window", InTerminal = "In the terminal";

    [AvaloniaFact]
    public void What_an_agent_starts_leaves_the_keys_in_the_terminal_the_person_types_in()
    {
        Write("Program.cs", Code);
        MainWindow window = AgentsWindow(Folder, languageServer: false);
        string project = Path.Combine(window.Folder!, "Sum.csproj");
        RunConfiguration[] configurations = [new() { Name = InRunWindow, Project = project }, new() { Name = InTerminal, Project = project, Console = ConsoleKind.Terminal }];
        window.SetConfigurations(configurations, InRunWindow);
        window.OpenFile("Program.cs");
        Ui.Settle();
        TerminalSession shell = TerminalRig.OpenTerminal(window, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh", []);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Flow.Step("a run and a build wait behind the terminal", () =>
            {
                Typed(McpTools.Run, new() { ["configuration"] = InRunWindow, ["waitSeconds"] = 60 });
                Assert.False(window.DockHost.IsShown(ToolWindowIds.Run), "An agent's run took the place of the terminal typed in");
                Typed(McpTools.Build, []);
            });
            Flow.Step("so does a program debugged as it stops steps and ends", () =>
            {
                Typed(McpTools.BreakpointSet, new() { ["path"] = "Program.cs", ["line"] = 2 });
                CallToolResult stopped = Typed(McpTools.DebugStart, new() { ["waitSeconds"] = 60 });
                Assert.Contains("Program.cs:2", Text(stopped), StringComparison.Ordinal);
                Typed(McpTools.DebugStep, []);
                Typed(McpTools.DebugContinue, new() { ["waitSeconds"] = 60 });
                Assert.False(window.DockHost.IsShown(ToolWindowIds.Debug), "An agent's debugging took the place of the terminal typed in");
            });
            Flow.Step("a program and a command an agent runs in the terminal come as tabs behind the persons", () =>
            {
                Typed(McpTools.Run, new() { ["configuration"] = InTerminal, ["waitSeconds"] = 60 });
                Typed(McpTools.TerminalRun, new() { ["command"] = "echo done" });
                // In the program's ended tab too, which its next run leaves as it stands.
                StepTo(tab => tab.HasEnded, "the ended program's tab");
                TerminalSession ended = window.TerminalPanel.Active!;
                Await(Waiting.Apart(() => Call(client, McpTools.Run, new() { ["configuration"] = InTerminal, ["waitSeconds"] = 60 })), "the program run again");
                Assert.True(window.TerminalPanel.Active == ended && window.TerminalPanel.View.IsFocused, "An agent's run took the place of the ended program's tab the keys are in");
                StepTo(tab => tab.Session == shell, "the person's shell");
                // The agent's runs chose theirs.
                window.SetConfigurations(configurations, InRunWindow);
            });
            Flow.Step("a tool window shown in its place or the terminal hidden is refused saying why", () =>
            {
                foreach (string action in (string[])[AppActions.ShowRun, AppActions.HideToolWindow])
                {
                    CallToolResult refused = Typed(McpTools.IdeAction, new() { ["action"] = action });
                    Assert.True(refused.IsError == true && Text(refused).Contains(Refusals.PersonsKeys.English, StringComparison.Ordinal), $"{action} was answered: {Text(refused)}");
                }
            });
            Flow.Step("a stop in the file the person types in leaves their caret where it is", () =>
            {
                window.EditorArea.CodeEditor.Focus();
                Ui.Run(window, EditorActions.TextEnd);
                Typed(McpTools.BreakpointSet, new() { ["path"] = "Program.cs", ["line"] = 2 }, inCode: true);
                Assert.Contains("Program.cs:2", Text(Typed(McpTools.DebugStart, new() { ["waitSeconds"] = 60 }, inCode: true)), StringComparison.Ordinal);
                Typed(McpTools.Open, new() { ["path"] = "Program.cs", ["line"] = 1 }, inCode: true);
                Typed(McpTools.Stop, [], inCode: true);
            });
            Flow.Step("a program an agent started that the person steps on shows its stop in front", () =>
            {
                Ui.Run(window, AppActions.ShowTerminal);
                WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the terminal");
                Typed(McpTools.DebugStart, new() { ["waitSeconds"] = 60 });
                Assert.False(window.DockHost.IsShown(ToolWindowIds.Debug), "An agent's stop took the place of the terminal typed in");
                window.Perform(AppActions.StepOver);
                WaitFor(() => window.DockHost.IsShown(ToolWindowIds.Debug), "the stop the person stepped to to show the Debug window");
                window.Perform(AppActions.Stop);
                WaitFor(() => !window.Debugger.IsDebugging, "the program debugged to end");
            });
            Flow.Step("the persons own run still shows its window", () =>
            {
                window.Perform(AppActions.RunProgram);
                WaitFor(() => window.DockHost.IsShown(ToolWindowIds.Run), "the person's run to show its window");
            });
        }
        finally
        {
            Gone(client);
            window.Close();
        }

        // The agent's call made while the person types, each letter to be found in their shell and none in the code, or at the code's end.
        CallToolResult Typed([IdentifierOf(typeof(McpTools))] string tool, Dictionary<string, object?> arguments, bool inCode = false)
        {
            string was = window.EditorArea.Active!.Text.Snapshot.ToString();
            int before = Letters();
            int typed = 0;
            Task<CallToolResult> calling = Waiting.Apart(() => Result(client, tool, arguments));
            while (!calling.IsCompleted && typed < 4000)
            {
                if (Questions(window).FirstOrDefault() is { } question)
                {
                    Press(question, McpWords.AllowUntilClose.English);
                }
                Ui.Type(window, Letter, Letter, settle: false);
                typed++;
                Ui.Hold(TimeSpan.FromMilliseconds(50), "a person types at a person's pace");
            }
            CallToolResult answer = Await(calling, $"the agent's {tool}");
            Ui.Settle();
            Ui.Type(window, Letter, Letter);
            typed++;
            string code = window.EditorArea.Active!.Text.Snapshot.ToString();
            if (inCode)
            {
                Assert.Equal(was + new string(Letter[0], typed), code);
                return answer;
            }
            Assert.True(code == was, $"What was typed in the terminal while an agent called {tool} went into the code:\n{code}");
            Assert.Equal(was, File.ReadAllText(Path.Combine(window.Folder!, "Program.cs")));
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Terminal) && window.TerminalPanel.View.IsFocused && window.TerminalPanel.Active == shell,
                $"After an agent's {tool} the keys are no longer in the person's shell");
            TerminalRig.WaitForScreen(window, shell, _ => Letters() == before + typed, $"each of the {typed} letters typed while an agent called {tool}");
            return answer;
        }

        void StepTo(Func<Passenger.App.ToolWindows.TerminalTab, bool> wanted, string what)
        {
            for (int step = 0; step < 8 && window.TerminalPanel.ActiveTab is { } shown && !wanted(shown); step++)
            {
                window.TerminalPanel.StepTab(1);
                Ui.Settle();
            }
            Assert.True(window.TerminalPanel.ActiveTab is { } at && wanted(at), $"The Terminal has no tab for {what}");
        }

        int Letters() => TerminalRig.Lines(shell.Screen).Sum(line => line.Count(c => c == Letter[0]));
    }
}
