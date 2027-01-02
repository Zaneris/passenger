using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Terminal;

namespace Passenger.Tests;

/// <summary>A person typing in the Terminal while an agent attached to their window runs, builds and debugs: every letter
/// reaches their shell, whatever the agent starts waiting behind it, and the code open beside it stays as it was.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpKeysTests : McpRig, IClassFixture<RestoredFolders>
{
    private readonly RestoredFolders restored;

    public McpKeysTests(RestoredFolders folders)
        : base(folders) => restored = folders;

    /// <summary>A program whose end is a comment, so that letters typed there are built with it.</summary>
    private const string Code = "int round = 0;\nround++;\nSystem.Console.WriteLine($\"round {round}\");\n//";

    /// <summary>A letter no prompt and no answer of the shell's has.</summary>
    private const string Letter = "q";

    private const string InRunWindow = "In the Run window", InTerminal = "In the terminal";

    [AvaloniaFact]
    public void What_an_agent_starts_leaves_the_keys_in_the_terminal_the_person_types_in()
    {
        string folder = restored.Take("keys-", WriteProjects);
        string code = Path.Combine("App", "Program.cs");
        TestGit.Init(folder);
        File.WriteAllText(Path.Combine(folder, code), Code);
        MainWindow window = AgentsWindow(folder, languageServer: false);
        string project = Path.Combine(window.Folder!, "App", "App.csproj");
        RunConfiguration[] configurations = [new() { Name = InRunWindow, Project = project }, new() { Name = InTerminal, Project = project, Console = ConsoleKind.Terminal }];
        window.SetConfigurations(configurations, InRunWindow);
        window.OpenFile(code);
        Ui.Settle();
        TerminalSession shell = TerminalRig.OpenTerminal(window, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh", []);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Flow.Step("a run and a build wait behind the terminal", () =>
            {
                Typed(McpTools.RunStart, new() { ["configuration"] = InRunWindow, ["waitSeconds"] = 60 });
                Assert.False(window.DockHost.IsShown(ToolWindowIds.Run), "An agent's run took the place of the terminal typed in");
                Typed(McpTools.ProjectBuild, []);
            });
            Flow.Step("so does a program debugged as it stops steps and ends", () =>
            {
                Typed(McpTools.DebugBreakpoint, new() { ["path"] = code, ["line"] = 2 });
                CallToolResult stopped = Typed(McpTools.DebugStart, new() { ["waitSeconds"] = 60 });
                Assert.Contains("Program.cs:2", Text(stopped), StringComparison.Ordinal);
                Typed(McpTools.DebugStep, []);
                Typed(McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 60 });
                Assert.False(window.DockHost.IsShown(ToolWindowIds.Debug), "An agent's debugging took the place of the terminal typed in");
            });
            Flow.Step("a program and a command an agent runs in the terminal come as tabs behind the persons", () =>
            {
                Typed(McpTools.RunStart, new() { ["configuration"] = InTerminal, ["waitSeconds"] = 60 });
                Typed(McpTools.TerminalRun, new() { ["command"] = "echo done" });
                // In the program's ended tab too, which its next run leaves as it stands.
                StepTo(tab => tab.HasEnded, "the ended program's tab");
                TerminalSession ended = window.TerminalPanel.Active!;
                Await(Waiting.Apart(() => Call(client, McpTools.RunStart, new() { ["configuration"] = InTerminal, ["waitSeconds"] = 60 })), "the program run again");
                Assert.True(window.TerminalPanel.Active == ended && window.TerminalPanel.View.IsFocused, "An agent's run took the place of the ended program's tab the keys are in");
                StepTo(tab => tab.Session == shell, "the person's shell");
                // The agent's runs chose theirs.
                window.SetConfigurations(configurations, InRunWindow);
            });
            Flow.Step("a test run waits behind it and a diff comes as a tab behind the code or not at all", () =>
            {
                Assert.Contains("Tests passed: 1", Text(Typed(McpTools.TestRun, [])), StringComparison.Ordinal);
                window.ApplySettings(window.Settings with { OpenDiffsIn = DiffPlace.Tab });
                Typed(McpTools.IdeAction, new() { ["action"] = AppActions.ShowDiff });
                WaitFor(() => window.EditorArea.Diffs.Any(), "the diff an agent opens as a tab");
                Typed(McpTools.GitStatus, []);
                window.EditorArea.Close(window.EditorArea.Diffs.Single());
                // One in a window would take the keys, so it is refused as any that asks.
                window.ApplySettings(window.Settings with { OpenDiffsIn = DiffPlace.Window });
                CallToolResult refused = Typed(McpTools.IdeAction, new() { ["action"] = AppActions.ShowDiff });
                Assert.True(refused.IsError == true && Text(refused).Contains(Refusals.AsksThePerson.English, StringComparison.Ordinal), $"A diff in a window was answered: {Text(refused)}");
                Assert.Empty(window.OwnedWindows.OfType<DiffWindow>());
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
                Typed(McpTools.DebugBreakpoint, new() { ["path"] = code, ["line"] = 2 }, inCode: true);
                Assert.Contains("Program.cs:2", Text(Typed(McpTools.DebugStart, new() { ["waitSeconds"] = 60 }, inCode: true)), StringComparison.Ordinal);
                Typed(McpTools.IdeOpen, new() { ["path"] = code, ["line"] = 1 }, inCode: true);
                Typed(McpTools.RunStop, [], inCode: true);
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
            string now = window.EditorArea.Active!.Text.Snapshot.ToString();
            if (inCode)
            {
                Assert.Equal(was + new string(Letter[0], typed), now);
                return answer;
            }
            Assert.True(now == was, $"What was typed in the terminal while an agent called {tool} went into the code:\n{now}");
            Assert.Equal(was, File.ReadAllText(Path.Combine(window.Folder!, code)));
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

    /// <summary>An app and a project of tests, the app's code to be changed since its commit.</summary>
    private static string WriteProjects(string folder)
    {
        TestFolders.Write(folder, "App/App.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "App/Program.cs", "System.Console.WriteLine();\n");
        TestFolders.Write(folder, "Checks/Checks.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Microsoft.NET.Test.Sdk" Version="{TestPackages.TestSdk}" />
                <PackageReference Include="xunit" Version="{TestPackages.XunitTwo}" />
                <PackageReference Include="xunit.runner.visualstudio" Version="{TestPackages.XunitTwoRunner}" />
              </ItemGroup>
            </Project>
            """);
        TestFolders.Write(folder, "Checks/RoundChecks.cs", "public class RoundChecks\n{\n    [Xunit.Fact]\n    public void One_follows_none() => Xunit.Assert.Equal(1, 0 + 1);\n}\n");
        TestFolders.Write(folder, "Keys.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Checks/Checks.csproj\" />\n</Solution>\n");
        return Path.Combine(folder, "Keys.slnx");
    }
}
