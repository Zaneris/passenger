using System.Collections.Generic;
using System.Text.Json.Nodes;
using Unity.Profiling;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Passenger.Unity
{
    /// <summary>Play mode's counters as Unity's profiler records them, read for Passenger's Live Visual Tree while it shows them
    /// (counters): the frames a second the game ran since the last read, the main thread's time a frame, what the GC allocated
    /// in the last frame and holds, the memory Unity uses, and the last frame's draw calls, batches, SetPass calls and
    /// triangles. Each is recorded from the first read on and let go once none has come for a few seconds or Play mode ends;
    /// one with no frame recorded yet (a batch editor drawing nothing) is left out.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerCounters
    {
        /// <summary>How long the counters are recorded past the last read.</summary>
        private const double Kept = 5;

        /// <summary>Each counter by the name Passenger reads it by, with the profiler's category and name of it.</summary>
        private static readonly (string Key, ProfilerCategory Category, string Name)[] Counted =
        {
            ("mainThread", ProfilerCategory.Internal, "Main Thread"),
            ("gcAllocated", ProfilerCategory.Memory, "GC Allocated In Frame"),
            ("gcUsed", ProfilerCategory.Memory, "GC Used Memory"),
            ("used", ProfilerCategory.Memory, "Total Used Memory"),
            ("drawCalls", ProfilerCategory.Render, "Draw Calls Count"),
            ("batches", ProfilerCategory.Render, "Batches Count"),
            ("setPassCalls", ProfilerCategory.Render, "SetPass Calls Count"),
            ("triangles", ProfilerCategory.Render, "Triangles Count"),
        };

        private static readonly List<(string Key, ProfilerRecorder Recorder)> Recorders = new List<(string, ProfilerRecorder)>();

        /// <summary>When the counters were last read, and the frame and time then, which the next read's frames a second count from.</summary>
        private static double readAt;
        private static int lastFrame;
        private static float lastTime;

        [OnCodeInitializing]
        private static void Register()
        {
            if (!PassengerLink.MainEditor)
            {
                return;
            }
            PassengerLink.Handle("counters", _ => Read());
            EditorApplication.update += LetGoUnread;
            EditorApplication.playModeStateChanged += PlayModeChanged;
        }

        [OnCodeDeinitializing]
        private static void Unregister()
        {
            EditorApplication.update -= LetGoUnread;
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            Stop();
        }

        private static void PlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                Stop();
            }
        }

        private static void LetGoUnread()
        {
            if (Recorders.Count > 0 && EditorApplication.timeSinceStartup - readAt > Kept)
            {
                Stop();
            }
        }

        private static void Stop()
        {
            foreach ((string _, ProfilerRecorder recorder) in Recorders)
            {
                recorder.Dispose();
            }
            Recorders.Clear();
        }

        private static JsonObject Read()
        {
            if (!EditorApplication.isPlaying)
            {
                throw new PassengerRefused("The Unity Editor is not playing: its counters are read only in Play mode");
            }
            readAt = EditorApplication.timeSinceStartup;
            JsonObject read = new JsonObject { ["frame"] = Time.frameCount };
            if (Recorders.Count == 0)
            {
                foreach ((string key, ProfilerCategory category, string name) in Counted)
                {
                    Recorders.Add((key, ProfilerRecorder.StartNew(category, name)));
                }
            }
            else if (Time.frameCount > lastFrame && Time.realtimeSinceStartup > lastTime)
            {
                read["fps"] = (Time.frameCount - lastFrame) / (double)(Time.realtimeSinceStartup - lastTime);
            }
            lastFrame = Time.frameCount;
            lastTime = Time.realtimeSinceStartup;
            foreach ((string key, ProfilerRecorder recorder) in Recorders)
            {
                if (recorder.Valid && recorder.Count > 0)
                {
                    read[key] = recorder.LastValueAsDouble;
                }
            }
            return read;
        }
    }
}
