using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.UnitTests.Profiler;

/// <summary>What Passenger's tools in a container tell the IDE: an answer in another version of the heap's wire refused,
/// saying both versions, never misread; their failures crossing as words kept, said again in the person's language; and
/// a line they did not keep, or kept words no pattern takes, said as written rather than thrown at its showing.</summary>
public sealed class HeapWireTests
{
    private static readonly UiLanguage German = UiLanguage.Of("de", UiLanguage.CarriedBy(typeof(ProfilerWords).Assembly))!;

    [Fact]
    public Task The_container_tools_are_read_in_their_own_version_and_their_failures_in_the_persons_language() => Cases.AllAsync(
        ("an answer in an older version of the wire is refused naming both versions", async () =>
        {
            byte older = (byte)(HeapWire.Version - 1);
            using MemoryStream answer = new([HeapWire.Snapshot, older, 0, 0, 0, 0, 0, 0, 0, 0]);
            ProfilerMisread refused = await Assert.ThrowsAsync<ProfilerMisread>(() => HeapWire.ReadFrameAsync(answer));
            Assert.Equal($"The container tools answer in version {older} of the heap's wire, and the IDE reads version {HeapWire.Version}", refused.Message);
        }),
        ("a failure the tools write is said again in the person's language, its English as written", async () =>
        {
            Words why = ProfilerWords.TimedOutWhile(SystemFailures.Of(new ProfilerTimeout(ProfilerWords.RuntimeTookNoSession(Durations.Words(TimeSpan.FromSeconds(30))))),
                SnapshotStages.Words(SnapshotStage.Following), ProfilerWords.NoPortInContainer(Words.Verbatim("7"), RuntimeVariables.EnableDiagnostics));
            using MemoryStream wire = new();
            HeapWire.WriteFailure(wire, why);
            wire.Position = 0;
            (byte kind, byte[] body) = await HeapWire.ReadFrameAsync(wire) ?? throw new InvalidOperationException("The failure's frame was not read");
            Words said = HeapWire.WordsOf(body) ?? throw new InvalidOperationException("The failure's frame said nothing");
            Assert.Equal(HeapWire.Failure, kind);
            Assert.Equal(why.English, said.English);
            Assert.Equal(why.In(German), said.In(German));
            Assert.NotEqual(said.English, said.In(German));
        }),
        ("a line the tools did not keep, or kept words no pattern takes, is said as written", () =>
        {
            Assert.Equal("Process 7 has ended", InContainer.WordsOf("Process 7 has ended\n")?.In(German));
            Assert.Equal("5 MB", InContainer.WordsOf(InContainer.Said + """ {"English":"5 MB","Said":{"Kind":"number","Value":5,"Places":99}}""")?.In(German));
            Assert.Equal("said {\"English\":", InContainer.WordsOf("said {\"English\":")?.In(German));
            Assert.Null(InContainer.WordsOf(" \n"));
            return Task.CompletedTask;
        }));
}
