using System.Diagnostics;
using System.Globalization;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A test that leaves running a game of a Godot editor it ended fails as it ends, the game ended then: a stand-in
/// game (a shell that sleeps, its command line naming the editor as Godot's Play names it) of a stand-in editor that has
/// gone.</summary>
public sealed class TestGodotEditorsTests
{
    [Fact]
    public void A_test_that_leaves_a_game_of_an_editor_it_ended_running_fails_and_the_game_ends()
    {
        bool windows = OperatingSystem.IsWindows();
        using Process editor = ChildProcesses.Start(windows ? ChildProcesses.Command("cmd.exe", ["/c", "exit", "0"]) : ChildProcesses.Command("/bin/sh", ["-c", "exit 0"]));
        editor.WaitForExit();
        string named = editor.Id.ToString(CultureInfo.InvariantCulture);
        using Process game = ChildProcesses.Start(windows
            ? ChildProcesses.Command("powershell.exe", ["-NoProfile", "-Command", "Start-Sleep", "-Seconds", "60;", "#", "--editor-pid", named])
            : ChildProcesses.Command("/bin/sh", ["-c", "sleep 60; :", "sh", "--editor-pid", named]));
        try
        {
            Assert.True(Waiting.Until(() => DotnetProcesses.Describe(game.Id) is { } running && TestGodotEditors.NamesEditor(running.CommandLine, editor.Id), TimeSpan.FromSeconds(10)),
                $"The stand-in game's command line does not name its editor: {DotnetProcesses.Describe(game.Id)?.CommandLine}");
            TestGodotEditors.Began(editor.Id);
            // A concurrent test ending must not consume an active test's registered editor or fail on its planted game.
            Assert.Empty(TestGodotEditors.LeftGames("other-test"));

            InvalidOperationException left = Assert.Throws<InvalidOperationException>(() => new TestsLeaveNothingBehindAttribute().After(
                typeof(TestGodotEditorsTests).GetMethod(nameof(A_test_that_leaves_a_game_of_an_editor_it_ended_running_fails_and_the_game_ends))!,
                (Xunit.v3.IXunitTest)TestContext.Current.Test!));

            Assert.Contains($"--editor-pid {named}", left.Message, StringComparison.Ordinal);
            Assert.True(Processes.Gone(game.Id), $"The game the test left (process {game.Id}) still runs after the test's end found it");

            // Once an editor's owning test has ended, a later test's sweep still catches an editor that outlived it.
            using Process outliving = ChildProcesses.Start(windows
                ? ChildProcesses.Command("powershell.exe", ["-NoProfile", "-Command", "Start-Sleep", "-Seconds", "60;", "#", "--editor-pid", named])
                : ChildProcesses.Command("/bin/sh", ["-c", "sleep 60; :", "sh", "--editor-pid", named]));
            try
            {
                Assert.True(Waiting.Until(() => DotnetProcesses.Describe(outliving.Id) is { } running && TestGodotEditors.NamesEditor(running.CommandLine, editor.Id), TimeSpan.FromSeconds(10)),
                    $"The stand-in outliving game's command line does not name its editor: {DotnetProcesses.Describe(outliving.Id)?.CommandLine}");
                TestGodotEditors.Began(editor.Id);
                IReadOnlyList<string> swept = TestGodotEditors.LeftGames("later-test");
                Assert.Contains(swept, entry => entry.Contains($"--editor-pid {named}", StringComparison.Ordinal));
                Assert.True(Processes.Gone(outliving.Id), $"The outliving game (process {outliving.Id}) still runs after a later test swept it");
            }
            finally
            {
                ChildProcesses.Kill(outliving);
            }

            // An earlier teardown failure before LeftGames still retires active ownership so later tests sweep the gone editor.
            using Process afterFailure = ChildProcesses.Start(windows
                ? ChildProcesses.Command("powershell.exe", ["-NoProfile", "-Command", "Start-Sleep", "-Seconds", "60;", "#", "--editor-pid", named])
                : ChildProcesses.Command("/bin/sh", ["-c", "sleep 60; :", "sh", "--editor-pid", named]));
            try
            {
                Assert.True(Waiting.Until(() => DotnetProcesses.Describe(afterFailure.Id) is { } running && TestGodotEditors.NamesEditor(running.CommandLine, editor.Id), TimeSpan.FromSeconds(10)),
                    $"The stand-in teardown-failure game's command line does not name its editor: {DotnetProcesses.Describe(afterFailure.Id)?.CommandLine}");
                string currentId = TestContext.Current.Test!.UniqueID;
                TestGodotEditors.BeginTest(currentId);
                TestGodotEditors.Began(editor.Id);
                Assert.Empty(TestGodotEditors.LeftGames("other-test"));
                Assert.Throws<ArgumentNullException>(() => new TestsLeaveNothingBehindAttribute().After(null!, (Xunit.v3.IXunitTest)TestContext.Current.Test!));
                IReadOnlyList<string> sweptAfterFailure = TestGodotEditors.LeftGames("later-test");
                Assert.Contains(sweptAfterFailure, entry => entry.Contains($"--editor-pid {named}", StringComparison.Ordinal));
                Assert.True(Processes.Gone(afterFailure.Id), $"The game after an earlier teardown failure (process {afterFailure.Id}) still runs");
            }
            finally
            {
                ChildProcesses.Kill(afterFailure);
            }
        }
        finally
        {
            ChildProcesses.Kill(game);
        }
    }
}
