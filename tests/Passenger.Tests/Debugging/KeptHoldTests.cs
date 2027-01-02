using System.Diagnostics;
using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;
using DebugSession = Passenger.Tests.Debugging.Helpers.DebugSession;

namespace Passenger.Tests.Debugging;

/// <summary>A program held before its Main by Passenger's startup hook, as a container run's services are (#4348): only while
/// the file that says Passenger is coming is there and keeps changing, and until what came lets it go.</summary>
[Collection(DebugSession.Collection)]
public sealed class KeptHoldTests(ITestOutputHelper output)
{
    private const string Says = """
        using System;

        static class Says
        {
            static void Main() => Console.WriteLine("main " + Environment.GetEnvironmentVariable("PASSENGER_START_HOLD") + Environment.GetEnvironmentVariable("DOTNET_STARTUP_HOOKS"));
        }

        """;

    /// <summary>Held while the file changes, a program goes on once let go or its debugger has come, which stops at its first
    /// line; with no file it goes on at once; with one that stays as it was, by itself, saying so. What it starts is held by
    /// nothing.</summary>
    [Fact]
    public async Task A_program_is_held_at_its_start_only_while_somebody_is_coming()
    {
        string folder = PathNames.Canonical(TestFolders.Create("start-hold-"));
        try
        {
            string source = TestFolders.Write(folder, "Says.cs", Says);
            RuntimePrograms.Make(RuntimePrograms.Installed[^1], "Says", source);
            await Cases.EachConcurrentAsync(4, ["gone", "stale", "let go", "debugged"], async way =>
            {
                string file = Path.Combine(folder, $"hold {way}");
                using CancellationTokenSource over = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
                if (way != "gone")
                {
                    File.WriteAllText(file, "0");
                }
                Task keeping = way is "let go" or "debugged" ? KeepAsync(file, over.Token) : Task.CompletedTask;
                ProcessStartInfo start = ChildProcesses.DotnetCommand([Path.Combine(folder, "Says.dll")], folder);
                start.RedirectStandardOutput = start.RedirectStandardError = true;
                start.Environment[RuntimeVariables.StartupHooks] = UpdateHandlerHook.HookPath;
                start.Environment[KeptHold.Variable] = file;
                using Process program = ChildProcesses.Start(start);
                int id = program.Id;
                // The debugger's session ends what it attached to.
                bool session = false;
                Task<string> wrote = ChildProcesses.Output(program).ReadToEndAsync(over.Token);
                Task<string> erred = ChildProcesses.Errors(program).ReadToEndAsync(over.Token);
                try
                {
                    if (way is "let go" or "debugged")
                    {
                        Assert.True(await Waiting.UntilAsync(() => Held(id), TimeSpan.FromMinutes(1)), $"The program was never held: {way}");
                        // Past the time a file left as it was lets it go.
                        Waiting.For(TimeSpan.FromSeconds(35), "a hold kept fresh to outlast a stale one");
                        Assert.False(wrote.IsCompleted, "The program went on though somebody was coming");
                    }
                    if (way == "let go")
                    {
                        KeptHold.LetGo(id);
                    }
                    else if (way == "debugged")
                    {
                        session = true;
                        await using DebugSession host = DebugSession.ForAttach(output, program);
                        await host.InitializeAsync().AttachAsync(id).WaitForInitializedEvent();
                        int main = Array.FindIndex(Says.Split('\n'), line => line.Contains("Main()", StringComparison.Ordinal)) + 1;
                        await host.BreakpointsAsync(main, source).ConfigurationDoneAsync();
                        Assert.Equal(main, (await host.WaitForStoppedEvent()).ReadStopInfo().line);
                        await host.ContinueAsync();
                        await host.WaitForEnd();
                    }
                    Assert.Equal("main", (await wrote.WaitAsync(TimeSpan.FromMinutes(2).Scaled(), TestContext.Current.CancellationToken)).Trim());
                    Assert.Equal(way == "stale", (await erred).Contains("Held at its start", StringComparison.Ordinal));
                    Assert.False(Held(id), "The program left its mark behind");
                }
                finally
                {
                    await over.CancelAsync();
                    await keeping;
                    if (!session)
                    {
                        ChildProcesses.Kill(program);
                    }
                }
            });
        }
        finally
        {
            TestFolders.Delete(folder);
        }

        static bool Held(int process) => File.Exists(Path.Combine(Path.GetTempPath(), $"passenger-held-{process}"));
    }

    /// <summary>The file written anew, as Passenger does it, until told to stop.</summary>
    private static async Task KeepAsync(string file, CancellationToken stop)
    {
        for (int beat = 1; ; beat++)
        {
            AtomicFile.Write(file, System.Text.Encoding.ASCII.GetBytes($"{beat}"));
            if (await Waiting.UntilAsync(() => stop.IsCancellationRequested, TimeSpan.FromSeconds(1)))
            {
                return;
            }
        }
    }
}
