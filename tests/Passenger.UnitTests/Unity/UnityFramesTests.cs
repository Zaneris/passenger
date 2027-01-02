using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.Unity;
using Passenger.Profiler;

namespace Passenger.UnitTests.Unity;

/// <summary>Play mode's frames as Passenger's package packs them, read into the profiler's recording: kept beside a run's trace
/// and read back with their markers, each told by what it times, and a Godot game's frames kept by an earlier Passenger.</summary>
public sealed class UnityFramesTests
{
    private static readonly DateTime Began = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>The package's answer of one frame a marker's list: 17 ms from its place in the run, the last 1.5 the editor's.</summary>
    private static JsonElement Answer(int first, params (int Marker, byte Thread, int Calls, float Self, float Total)[][] frames)
    {
        using MemoryStream packed = new();
        using BinaryWriter writer = new(packed);
        for (int i = 0; i < frames.Length; i++)
        {
            writer.Write(first + i);
            writer.Write(Began.AddMilliseconds((first + i) * 17).Ticks);
            writer.Write(17f);
            writer.Write(15.5f);
            writer.Write(0f);
            writer.Write(frames[i].Length);
            foreach ((int marker, byte thread, int calls, float self, float total) in frames[i])
            {
                writer.Write(marker);
                writer.Write(thread);
                writer.Write(calls);
                writer.Write(self);
                writer.Write(total);
            }
        }
        writer.Flush();
        JsonArray names =
        [
            new JsonArray(7, "Assembly-CSharp.dll!Game::Mover.Update() [Invoke]", "Scripts"), new JsonArray(8, "Physics.Simulate", "Physics"),
            new JsonArray(9, "WaitForTargetFPS", "VSync"), new JsonArray(10, "Profiler.FlushCounters", "Overhead"),
        ];
        return JsonSerializer.SerializeToElement(new JsonObject { ["names"] = names, ["frames"] = Convert.ToBase64String(packed.ToArray()) });
    }

    [Fact]
    public void A_playing_editors_frames_are_kept_beside_the_run_with_what_each_marker_took()
    {
        string trace = Path.Combine(Directory.CreateTempSubdirectory("passenger-unit-").FullName, "Mover-20261225-120000.nettrace");
        try
        {
            new FileStream(trace, FileMode.CreateNew, FileAccess.Write).Dispose();
            GameRecording recording = new("Unity 7", "/games/mover", draws: true) { Kind = FrameEngine.Unity };
            UnityFrames.Take(Answer(0, [(7, 0, 20, 3, 4), (8, 0, 1, 2, 2), (9, 0, 1, 9, 9)], [(7, 0, 20, 5, 5), (8, 2, 3, 1, 1), (10, 0, 1, 0.5f, 0.5f)]), recording);
            UnityFrames.Take(Answer(2, [(7, 0, 20, 1, 1)]), recording);
            recording.Stop();
            recording.Write(trace);

            Snapshot run = Snapshot.Read(trace);

            Assert.Equal(FrameEngine.Unity, run.Game!.Kind);
            Assert.Equal([(1, 0.0, 15.5, 17.0), (2, 17.0, 32.5, 34.0), (3, 34.0, 49.5, 51.0)], run.GameFrames.Select(f => (f.Number, Math.Round(f.StartMs, 2), Math.Round(f.PlayedToMs, 2), Math.Round(f.EndMs, 2))));
            Assert.Equal([("Game.Mover.Update()", EngineThread.Main, 60, 9.0, 10.0), ("WaitForTargetFPS", EngineThread.Main, 1, 9.0, 9.0), ("Physics.Simulate", EngineThread.Main, 1, 2.0, 2.0),
                ("Physics.Simulate", EngineThread.Jobs, 3, 1.0, 1.0), ("Profiler.FlushCounters", EngineThread.Main, 1, 0.5, 0.5)],
                run.Game.MarkerSpots(run.GameFrames).Select(s => (s.Marker.Shown, s.Thread, s.Calls, s.SelfMs, s.TotalMs)));
            Assert.Equal([3.0, 5.0, 1.0], run.GameFrames.Select(f => run.Game.WorkMs(f, EngineWork.Scripts)));
            // The job threads' physics is none of the main thread's.
            Assert.Equal([2.0, 0.0, 0.0], run.GameFrames.Select(f => run.Game.WorkMs(f, EngineWork.Physics)));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(trace)!, recursive: true);
        }
    }

    [Fact]
    public void Each_marker_is_told_by_what_it_times() => Assert.Equal(
        [(EngineWork.Scripts, true), (EngineWork.Scripts, false), (EngineWork.Rendering, false), (EngineWork.Physics, false), (EngineWork.Waiting, false), (EngineWork.Waiting, false),
            (EngineWork.Editor, false), (EngineWork.Editor, false), (EngineWork.Engine, false)],
        new EngineMarker[]
        {
            new("Assembly-CSharp.dll!::Mover.Update() [Invoke]", "Scripts"), new("Default World Unity.Entities.SimulationSystemGroup", "Scripts"), new("Camera.Render", "Render"),
            new("Physics2D.Step", "Physics2D"), new("WaitForTargetFPS", "VSync"), new("Idle", "Internal"), new("EditorLoop", "Internal"), new("Profiler.ParseThreadData", "Other"),
            new("Animators.Update", "Animation"),
        }.Select(m => (m.Work, m.IsMethod)));

    /// <summary>The C# Unity called is sampled in the game's part of a frame alone, and the thread it runs on leads the others,
    /// which wait and so are caught far oftener.</summary>
    [Fact]
    public void The_samples_of_what_Unity_called_are_joined_to_the_games_part_of_a_frame()
    {
        const string Interop = "Unity.Private.Scripting.Interop.RuntimeInterop.runtime_invoke(int, int, int, int, int)";
        GameProfile game = new("Unity 7", "/games/mover", draws: true, null, [], []) { Kind = FrameEngine.Unity };
        Snapshot run = Snapshot.Of([([("Mover.Steer()", "Assembly-CSharp", null), ("Mover.Update()", "Assembly-CSharp", null), (Interop, "Unity.Private.Scripting", null)], 20)], game);

        GameJoin joined = run.Joined([new GameFrame(1, 20, 20, 20, 0, 0, 0, [], []) { EditorMs = 5 }]);

        Assert.Equal([15.0], joined.FrameMs);
        Assert.Equal(["Mover.Steer()", "Mover.Update()"], joined.CSharp.Select(h => h.Name));
        Assert.True(run.Threads[0].RunsMain, "The thread Unity runs the game's C# on is not named its main thread");
    }

    [Fact]
    public void A_Godot_games_frames_an_earlier_Passenger_kept_are_still_read()
    {
        string trace = Path.Combine(Directory.CreateTempSubdirectory("passenger-unit-").FullName, "Ticker-20261101-120000.nettrace");
        try
        {
            new FileStream(trace, FileMode.CreateNew, FileAccess.Write).Dispose();
            using (BinaryWriter writer = new(new FileStream(GameProfile.PathOf(trace), FileMode.CreateNew, FileAccess.Write)))
            {
                writer.Write("passenger-game-frames");
                writer.Write(1);
                writer.Write("Godot 4.7.2");
                writer.Write("/games/ticker");
                writer.Write(false);
                writer.Write(false);
                writer.Write(0);
                writer.Write(1);
                writer.Write(Began.Ticks);
                writer.Write(1);
                foreach (double ms in (double[])[5, 4, 1, 1, 0])
                {
                    writer.Write(ms);
                }
                foreach (int none in (int[])[0, 0, 0])
                {
                    writer.Write(none);
                }
            }

            Snapshot run = Snapshot.Read(trace);

            Assert.True(run.Game is { Kind: FrameEngine.Godot, Engine: "Godot 4.7.2", Why: null }, $"The kept frames were not read: {run.Game?.Why?.English}");
            Assert.Equal([(1, 5.0)], run.GameFrames.Select(f => (f.Number, f.FrameMs)));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(trace)!, recursive: true);
        }
    }
}
