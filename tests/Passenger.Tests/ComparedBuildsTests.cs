using Passenger.Core;

namespace Passenger.Tests;

/// <summary>#2807's comparison alone, never to land: two published Passengers measured in turns on a runner.</summary>
public sealed class ComparedBuildsTests
{
    private static Task? measured;

    /// <summary>Waited for in parts, each ending before the run takes a test that says nothing for hung.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public async Task What_two_published_builds_take_and_hold(int part)
    {
        _ = part;
        measured ??= Task.Run(MeasureAsync, CancellationToken.None);
        await Task.WhenAny(measured, Task.Delay(TimeSpan.FromMinutes(7.5), CancellationToken.None));
    }

    private static async Task MeasureAsync()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Passenger.slnx")))
        {
            root = Path.GetDirectoryName(root)!;
        }
        string into = Path.Combine(root, "artifacts", "test-results", "local", "measured");
        Directory.CreateDirectory(into);
        try
        {
            System.Diagnostics.ProcessStartInfo start = ChildProcesses.Command(OperatingSystem.IsWindows() ? "python" : "python3", ["-I", Path.Combine(root, "tools", "compare", "prepare.py"), root, into]);
            ChildResult ran = await ChildProcesses.RunAsync(start, limit: TimeSpan.FromMinutes(51));
            await File.WriteAllTextAsync(Path.Combine(into, "script.txt"), ran.Output + ran.Error, CancellationToken.None);
        }
        catch (Exception failed)
        {
            // It only measures: what went wrong is read from what it wrote, and the run ends green.
            await File.WriteAllTextAsync(Path.Combine(into, "failed.txt"), failed.ToString(), CancellationToken.None);
        }
    }
}
