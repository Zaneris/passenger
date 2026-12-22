using System.Diagnostics;
using System.Diagnostics.Metrics;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.Tests;

/// <summary>A count of things under way, told by a program's runtime as an up-down counter's level: read with a thing
/// under way as the reading starts, its level never shows below zero, and stands where the count stood once another thing
/// is begun; an instrument whose level the app itself reports below zero is told as it is. The program read is one the
/// test starts, for a session a program's own runtime is asked for from outside it, as the profiler does.</summary>
public sealed class LiveMetricsTests
{
    [Fact]
    public async Task A_count_under_way_as_the_reading_starts_never_shows_below_zero_and_an_apps_own_level_below_zero_is_shown()
    {
        string folder = TestFolders.Create("live-metrics-count-");
        TestFolders.Write(folder, "Count.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <InvariantGlobalization>true</InvariantGlobalization>
              </PropertyGroup>
            </Project>
            """);
        TestFolders.Write(folder, "Program.cs", """
            using System.Diagnostics.Metrics;
            using Meter meter = new("Passenger.Tests.LiveMetrics");
            UpDownCounter<int> things = meter.CreateUpDownCounter<int>("things.under.way");
            ObservableUpDownCounter<int> level = meter.CreateObservableUpDownCounter<int>("app.level", () => -5);
            // A thing under way before any reading: its coming is not the session's to hear.
            things.Add(1);
            Console.Out.WriteLine("ready");
            while (await Console.In.ReadLineAsync() is { } line)
            {
                if (int.TryParse(line, out int by))
                {
                    things.Add(by);
                }
            }
            """);
        string dotnet = Path.Combine(Dotnet.Root(), OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        string built = Path.Combine(folder, "out");
        string said = await Said(new ProcessStartInfo(dotnet, $"build \"{Path.Combine(folder, "Count.csproj")}\" -c Release -o \"{built}\" --nologo -v q")
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        }, TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Path.Combine(built, "Count.dll")), $"the count program to build: {said}");

        ProcessStartInfo start = new(dotnet, $"\"{Path.Combine(built, "Count.dll")}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder,
        };
        using Process child = Process.Start(start) ?? throw new Xunit.Sdk.XunitException("the count program to start");
        Dictionary<string, List<double>> told = [];
        SemaphoreSlim batches = new(0);
        object gate = new();
        string? refused = null;
        try
        {
            Assert.Equal("ready", await Line(child, $"the count program to say it is ready: {child.Id}"));
            LiveMetrics live = await Heard(child.Id, ["Passenger.Tests.LiveMetrics"], told, batches, gate, why => refused ??= why);
            try
            {
                // The runtime says nothing of a plain count until it hears a delta of its own — the thing under way as the
                // reading starts is not the session's to hear, so the count's first word comes as it ends.
                Assert.Empty(Levels("things.under.way"));

                // The thing ends: the sum dips below zero only because its coming was never heard, so the count shows zero, never minus one.
                child.StandardInput.WriteLine(-1);
                Assert.Equal(0, await Next("things.under.way"));

                // Another thing begins: the count stands at one, where the dip had said the session began from one under way.
                child.StandardInput.WriteLine(1);
                Assert.True(await Waiting.UntilAsync(() => Levels("things.under.way") is [.., double last] && last == 1, TimeSpan.FromSeconds(45).Scaled(), TestContext.Current.CancellationToken),
                    $"the count to stand at one once another thing began, where it said: {string.Join(", ", Levels("things.under.way"))}");

                // No reading of the count ever showed below zero.
                Assert.DoesNotContain(Levels("things.under.way"), value => value < 0);

                // A level the app itself reports below zero is told as it is.
                Assert.Equal(-5, await Next("app.level"));
                Assert.Null(refused);
            }
            finally
            {
                await live.DisposeAsync();
            }
        }
        finally
        {
            ChildProcesses.Kill(child);
        }

        async Task<LiveMetrics> Heard(int processId, string[] meters, Dictionary<string, List<double>> told, SemaphoreSlim batches, object gate, Action<string> refused)
        {
            MetricsHeard heard = new(Collected: readings =>
            {
                lock (gate)
                {
                    foreach (MetricReading reading in readings)
                    {
                        if (!told.TryAdd(reading.Instrument, [reading.Value]))
                        {
                            told[reading.Instrument].Add(reading.Value);
                        }
                    }
                }
                batches.Release();
            }, Published: _ => { }, Refused: refused);
            for (DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(60);; await Waiting.ForAsync(TimeSpan.FromMilliseconds(500), "the program's runtime to make its diagnostic port", TestContext.Current.CancellationToken))
            {
                try
                {
                    return await LiveMetrics.AttachAsync(processId, meters, heard, cancel: TestContext.Current.CancellationToken);
                }
                catch (ProfilingException) when (DateTime.UtcNow < until)
                {
                    // The program's diagnostic port comes as its runtime starts; the session is asked again until it is there.
                }
            }
        }

        async Task<double> Next(string instrument)
        {
            int seen = Levels(instrument).Length;
            Assert.True(await Waiting.UntilAsync(() => Levels(instrument).Length > seen, TimeSpan.FromSeconds(45).Scaled(), TestContext.Current.CancellationToken),
                $"{instrument} to be read again in 45 s, where {seen} readings had come{(refused is null ? "" : $"; the session said: {refused}")}");
            return Levels(instrument)[^1];
        }

        double[] Levels(string instrument)
        {
            lock (gate)
            {
                return told.TryGetValue(instrument, out List<double>? heard) && heard is not null ? [.. heard] : [];
            }
        }
    }

    /// <summary>A program run for its last word, waited out to its end; its output and errors together.</summary>
    private static async Task<string> Said(ProcessStartInfo start, CancellationToken cancel)
    {
        using Process run = Process.Start(start) ?? throw new Xunit.Sdk.XunitException($"nothing started for {start.FileName} {start.Arguments}");
        string output = await run.StandardOutput.ReadToEndAsync(cancel);
        string errors = await run.StandardError.ReadToEndAsync(cancel);
        await run.WaitForExitAsync(cancel);
        return $"{output}\n{errors}".Trim();
    }

    /// <summary>A program's next line of output, with what it said on its errors where none comes.</summary>
    private static async Task<string> Line(Process child, string waited)
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Task<string?> line = child.StandardOutput.ReadLineAsync(cancel).AsTask();
        _ = child.StandardError.ReadToEndAsync(cancel);
        string? said = await Waiting.Within(line, TimeSpan.FromMinutes(1), cancel) && line.Status == TaskStatus.RanToCompletion ? await line : null;
        Assert.True(said is not null, waited);
        return said!.Trim();
    }
}
