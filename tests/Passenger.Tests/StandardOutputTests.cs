using System.Collections.Concurrent;
using System.Diagnostics;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A process of Passenger's that keeps its standard output for its protocol (<see cref="StandardOutput"/>) and what
/// the code it runs writes to the console meanwhile.</summary>
[Collection(Beside.Name)]
public sealed class StandardOutputTests
{
    /// <summary>How many lines each of the program's two threads writes at each request: together ten times the 64 KB a pipe
    /// holds at most.</summary>
    private const int Lines = 4000;

    /// <summary>The program: it answers each request on its protocol once two threads have each filled the console.</summary>
    private static readonly string Code = $$"""
        using System;
        using System.IO;
        using System.Threading;
        using Passenger.Core;

        internal static class Loud
        {
            private static void Main()
            {
                using StreamWriter protocol = new StreamWriter(StandardOutput.Take("Loud wrote: ")) { AutoFlush = true };
                using StreamReader requests = new StreamReader(Console.OpenStandardInput());
                while (requests.ReadLine() is string asked)
                {
                    Thread one = new Thread(() => Say("one", asked)), two = new Thread(() => Say("two", asked));
                    one.Start();
                    two.Start();
                    one.Join();
                    two.Join();
                    protocol.WriteLine("answered " + asked);
                }
            }

            private static void Say(string who, string asked)
            {
                for (int line = 0; line < {{Lines}}; line++)
                {
                    Console.WriteLine($"{who} at {asked}: line {line} of what a task, a control or a library says as it works");
                }
            }
        }
        """;

    /// <summary>Code that says far more than a pipe holds, from two threads at once, stops neither the process nor its
    /// protocol: each request is answered, the log has every line of each thread in its order, and the process ends once its
    /// requests do. On macOS and Linux it once stopped for good, its log waiting for the lock the full pipe's writer held.</summary>
    [Fact]
    public async Task Code_that_floods_the_console_stops_neither_the_protocol_nor_the_log()
    {
        string program = Path.Combine(TestFolders.Create("standard-output-"), "Loud.dll");
        TestProjects.CompileProgram(program, Code, "the program that floods its console", typeof(StandardOutput).Assembly.Location);
        ProcessStartInfo start = ChildProcesses.DotnetCommand(["exec", program]);
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using Process loud = ChildProcesses.Start(start);
        ConcurrentQueue<string> answers = new(), log = new();
        using SemaphoreSlim answered = new(0);
        Task heard = ChildProcesses.Hear(loud, line =>
        {
            answers.Enqueue(line);
            answered.Release();
        }, log.Enqueue);
        try
        {
            foreach (string asked in (string[])["first", "second"])
            {
                await loud.StandardInput.WriteLineAsync(asked);
                await loud.StandardInput.FlushAsync(TestContext.Current.CancellationToken);
                Assert.True(await Waiting.Within(answered.WaitAsync(TestContext.Current.CancellationToken), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken),
                    $"A process whose code floods its console did not answer its {asked} request, its log at {log.Count} lines: a person sees its preview, or its project's load, wait for good");
            }
            Assert.Equal(["answered first", "answered second"], answers);
            string[] said = [.. from asked in (string[])["first", "second"] from who in (string[])["one", "two"] from line in Enumerable.Range(0, Lines)
                select $"Loud wrote: {who} at {asked}: line {line} of what a task, a control or a library says as it works"];
            Assert.True(await Waiting.UntilAsync(() => log.Count >= said.Length, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"The log has {log.Count} of the {said.Length} lines written");
            string[] kept = [.. from asked in (string[])["first", "second"] from who in (string[])["one", "two"] from line in log where line.Contains($"{who} at {asked}:", StringComparison.Ordinal) select line];
            Assert.Equal(said, kept);
            loud.StandardInput.Close();
            Assert.True(await Waiting.Within(heard, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "The process did not end once its requests had");
        }
        finally
        {
            ChildProcesses.Kill(loud);
            await heard.Ended();
        }
    }
}
