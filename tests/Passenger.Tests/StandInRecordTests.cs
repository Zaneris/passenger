using System.Globalization;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A stand-in program's record of its calls (TestFolders.RecordsCmd, RecordsSh) keeps a line for every call,
/// however many are made at the same moment, as Passenger makes them of a stand-in engine: a line lost has its test wait
/// for a call that was made.</summary>
[Collection(Beside.Name)]
public sealed class StandInRecordTests
{
    [Fact]
    public async Task A_stand_ins_record_keeps_the_line_of_every_call_made_at_the_same_moment()
    {
        string folder = TestFolders.Create("stand-in-record-");
        string record = Path.Combine(folder, "calls");
        string standIn = TestFolders.StandIn(folder, "called", TestFolders.RecordsCmd(record), TestFolders.RecordsSh(record));
        // Each call ends in a lone digit, which cmd reads as a handle where it stands before a redirection.
        string[] calls = [.. Enumerable.Range(0, 24).Select(call => string.Create(CultureInfo.InvariantCulture, $"call {call:00} 1"))];
        for (int round = 1; round <= 3; round++)
        {
            File.Delete(record);
            ChildResult[] ended = await Task.WhenAll(calls.Select(call => ChildProcesses.RunAsync(ChildProcesses.Command(standIn, call.Split(' '), folder),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken)));
            string[] failed = [.. ended.Where(call => !call.Succeeded).Select(call => $"exit {call.ExitCode}: {call.Output}{call.Error}".Trim())];
            Assert.True(failed.Length == 0, $"{failed.Length} of the stand-in's {calls.Length} calls made at once failed in round {round}, so its record says nothing of them:\n{string.Join('\n', failed)}");
            string[] kept = [.. File.ReadAllLines(record).Select(line => line.Trim()).Order(StringComparer.Ordinal)];
            Assert.True(kept.SequenceEqual(calls), $"The stand-in's record holds {kept.Length} lines of its {calls.Length} calls made at once in round {round}, so a test "
                + $"waiting for a call it made never sees it: it lacks {string.Join(", ", calls.Except(kept))} and holds {string.Join(" | ", kept.Except(calls))}");
        }
    }
}
