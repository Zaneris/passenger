using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Unity.Profiling.LowLevel.Unsafe;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;

namespace Passenger.Unity
{
    /// <summary>Play mode's frames as Unity's own profiler records them, for Passenger's Profiler while it records the editor
    /// (frames): each frame's time by Unity's clock, how long the game's part of it was, and what each profiler marker took on
    /// the main thread, the render thread and the job threads. Unity records only while Passenger reads: until it says it is
    /// done, its link goes, Play mode ends, or no read has come for two seconds. A profiler the person has recording is read
    /// as it is and left recording. Nothing of this runs otherwise.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerFrames
    {
        /// <summary>How long Unity records past the last read, in seconds.</summary>
        private const double Kept = 2;

        /// <summary>The least time a marker is told by, in milliseconds: the many under it are left to the frame's rest.</summary>
        private const float Least = 0.002f;

        /// <summary>The threads told apart, as Passenger numbers them.</summary>
        private const sbyte Main = 0;
        private const sbyte Render = 1;
        private const sbyte Jobs = 2;
        private const sbyte Other = -1;

        /// <summary>A marker's calls and time in the frame being read, on one kind of thread, and how deep in itself it is.</summary>
        private struct Work
        {
            public int Calls;
            public float Self;
            public float Total;
            public int Depth;
        }

        private static readonly Dictionary<ulong, sbyte> Threads = new Dictionary<ulong, sbyte>();
        private static readonly HashSet<int> Named = new HashSet<int>();
        private static readonly List<int> Touched = new List<int>();
        private static Work[] works = Array.Empty<Work>();
        private static JsonArray names = new JsonArray();
        private static MemoryStream taken = new MemoryStream();
        private static BinaryWriter writer = new BinaryWriter(taken);
        private static bool recording;
        private static bool startedHere;
        private static bool profiledEditor;
        private static double readAt;
        private static int last;

        [OnCodeInitializing]
        private static void Register()
        {
            if (PassengerLink.MainEditor)
            {
                PassengerLink.Handle("frames", asked => Read(asked["on"]?.GetValue<bool>() == true));
                EditorApplication.playModeStateChanged += PlayModeChanged;
            }
        }

        [OnCodeDeinitializing]
        private static void Unregister()
        {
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

        /// <summary>The frames taken since the last read, and the markers they name first; <paramref name="on"/> has Unity go on
        /// recording, from now where it did not, and otherwise ends it.</summary>
        private static JsonObject Read(bool on)
        {
            if (on && !EditorApplication.isPlaying)
            {
                throw new PassengerRefused("The Unity Editor is not playing: its frames are recorded only in Play mode");
            }
            if (recording)
            {
                Take();
            }
            writer.Flush();
            JsonObject read = new JsonObject { ["names"] = names, ["frames"] = Convert.ToBase64String(taken.GetBuffer(), 0, (int)taken.Length) };
            names = new JsonArray();
            taken.SetLength(0);
            readAt = EditorApplication.timeSinceStartup;
            if (!on)
            {
                Stop();
            }
            else if (!recording)
            {
                Start();
            }
            return read;
        }

        private static void Start()
        {
            recording = true;
            startedHere = !ProfilerDriver.enabled;
            if (startedHere)
            {
                profiledEditor = ProfilerDriver.profileEditor;
                ProfilerDriver.profileEditor = false;
                ProfilerDriver.enabled = true;
            }
            last = ProfilerDriver.lastFrameIndex;
            EditorApplication.update += Follow;
        }

        /// <summary>Ends Unity's recording where it began here, the person's own profiler settings put back.</summary>
        private static void Stop()
        {
            if (!recording)
            {
                return;
            }
            recording = false;
            EditorApplication.update -= Follow;
            if (startedHere)
            {
                ProfilerDriver.enabled = false;
                ProfilerDriver.profileEditor = profiledEditor;
            }
            Threads.Clear();
            Named.Clear();
            works = Array.Empty<Work>();
            names = new JsonArray();
            taken = new MemoryStream();
            writer = new BinaryWriter(taken);
        }

        private static void Follow()
        {
            if (!PassengerLink.Linked || EditorApplication.timeSinceStartup - readAt > Kept)
            {
                Stop();
                return;
            }
            Take();
        }

        /// <summary>Takes the frames Unity has finished since the last taken; one it no longer holds is passed over.</summary>
        private static void Take()
        {
            int newest = ProfilerDriver.lastFrameIndex;
            if (newest < last)
            {
                // The person cleared the profiler: its frames are numbered from the start again.
                last = -1;
            }
            for (int frame = Math.Max(last + 1, ProfilerDriver.firstFrameIndex); frame >= 0 && frame <= newest; frame++)
            {
                TakeFrame(frame);
            }
            last = newest;
        }

        private static void TakeFrame(int frame)
        {
            long start = 0;
            float whole = 0;
            float played = 0;
            float gpu = 0;
            for (int thread = 0; ; thread++)
            {
                using (RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, thread))
                {
                    if (view == null || !view.valid)
                    {
                        break;
                    }
                    if (thread == 0)
                    {
                        start = Moment(view.frameStartTimeNs);
                        whole = view.frameTimeMs;
                        gpu = view.frameGpuTimeMs;
                        played = Played(view);
                    }
                    if (KindOf(view, thread) is sbyte kind && kind != Other)
                    {
                        // The first sample is the thread's own, its time beyond its markers none of theirs.
                        for (int at = 1; at < view.sampleCount;)
                        {
                            Sum(view, ref at, kind);
                        }
                    }
                }
            }
            if (start != 0)
            {
                Write(frame, start, whole, played, gpu);
            }
            foreach (int slot in Touched)
            {
                works[slot] = default;
            }
            Touched.Clear();
        }

        /// <summary>A time of the profiler's clock as UTC's ticks: as long before now there as here.</summary>
        private static long Moment(ulong ns)
        {
            ProfilerUnsafeUtility.TimestampConversionRatio ratio = ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
            double now = (double)ProfilerUnsafeUtility.Timestamp * ratio.Numerator / ratio.Denominator;
            return DateTime.UtcNow.Ticks - (long)((now - ns) / 100);
        }

        /// <summary>How far into a frame the game's own part of it ends (its longest player loop), what follows being the editor's.</summary>
        private static float Played(RawFrameDataView view)
        {
            float longest = 0;
            double ends = view.frameTimeMs;
            for (int at = 1; at < view.sampleCount; at += 1 + view.GetSampleChildrenCountRecursive(at))
            {
                if (view.GetSampleTimeMs(at) is float ms && ms > longest && view.GetSampleName(at) == "PlayerLoop")
                {
                    longest = ms;
                    ends = view.GetSampleStartTimeMs(at) + ms - view.frameStartTimeMs;
                }
            }
            return (float)ends;
        }

        private static sbyte KindOf(RawFrameDataView view, int thread)
        {
            if (thread == 0)
            {
                return Main;
            }
            if (!Threads.TryGetValue(view.threadId, out sbyte kind))
            {
                kind = view.threadName == "Render Thread" ? Render : view.threadGroupName == "Job" ? Jobs : Other;
                Threads[view.threadId] = kind;
            }
            return kind;
        }

        /// <summary>Sums a sample and those under it into the frame's work, leaving <paramref name="at"/> past them: its time.</summary>
        private static float Sum(RawFrameDataView view, ref int at, sbyte kind)
        {
            int sample = at++;
            int marker = view.GetSampleMarkerId(sample);
            float whole = view.GetSampleTimeMs(sample);
            int slot = marker * 3 + kind;
            if (slot >= works.Length)
            {
                Array.Resize(ref works, slot * 2 + 3);
            }
            if (works[slot].Calls++ == 0)
            {
                Touched.Add(slot);
            }
            works[slot].Depth++;
            float inner = 0;
            for (int left = view.GetSampleChildrenCount(sample); left > 0; left--)
            {
                inner += Sum(view, ref at, kind);
            }
            works[slot].Self += whole - inner;
            if (--works[slot].Depth == 0)
            {
                works[slot].Total += whole;
            }
            if (works[slot].Total >= Least && Named.Add(marker))
            {
                names.Add(new JsonArray { marker, view.GetSampleName(sample), view.GetCategoryInfo(view.GetSampleCategoryIndex(sample)).name });
            }
            return whole;
        }

        private static void Write(int frame, long start, float whole, float played, float gpu)
        {
            writer.Write(frame);
            writer.Write(start);
            writer.Write(whole);
            writer.Write(played);
            writer.Write(gpu);
            int told = 0;
            foreach (int slot in Touched)
            {
                told += works[slot].Total >= Least ? 1 : 0;
            }
            writer.Write(told);
            foreach (int slot in Touched)
            {
                Work work = works[slot];
                if (work.Total >= Least)
                {
                    writer.Write(slot / 3);
                    writer.Write((byte)(slot % 3));
                    writer.Write(work.Calls);
                    writer.Write(work.Self);
                    writer.Write(work.Total);
                }
            }
        }
    }
}
