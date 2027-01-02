using System.Text.Json;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.App.Unity;

/// <summary>A Unity Editor's Play mode's counters as Passenger's package last read them from Unity's profiler: the frames
/// it had run, the frames a second since the read before, the main thread's time in its last frame (seconds), what the GC
/// allocated in that frame and holds, the memory Unity uses (bytes), and that frame's draw calls, batches, SetPass calls
/// and triangles; each null where Unity recorded no frame of it yet (a batch editor drawing nothing records none).</summary>
internal sealed record UnityMonitors(long Frame, double? Fps, double? MainThread, double? GcAllocated, double? GcUsed, double? Used, double? DrawCalls,
    double? Batches, double? SetPassCalls, double? Triangles)
{
    /// <summary>The meter the counters are charted under.</summary>
    public const string Engine = "Unity";

    public static UnityMonitors Read(JsonElement read) => new(JsonMembers.Number(read, "frame") ?? 0, Real(read, "fps"),
        Real(read, "mainThread") is double ns ? ns / 1e9 : null, Real(read, "gcAllocated"), Real(read, "gcUsed"), Real(read, "used"), Real(read, "drawCalls"),
        Real(read, "batches"), Real(read, "setPassCalls"), Real(read, "triangles"));

    private static double? Real(JsonElement read, string name) =>
        JsonMembers.Value(read, name) is { ValueKind: JsonValueKind.Number } number ? number.GetDouble() : null;

    /// <summary>The counters as readings a metrics chart takes, those Unity recorded.</summary>
    public IReadOnlyList<MetricReading> Readings()
    {
        List<MetricReading> readings = [];
        Add(UnityWording.CounterFrames, string.Empty, Fps);
        Add(UnityWording.CounterMainThread, "s", MainThread);
        Add(UnityWording.CounterGcAllocated, "By", GcAllocated);
        Add(UnityWording.CounterGcUsed, "By", GcUsed);
        Add(UnityWording.CounterUsed, "By", Used);
        Add(UnityWording.CounterDrawCalls, string.Empty, DrawCalls);
        Add(UnityWording.CounterBatches, string.Empty, Batches);
        Add(UnityWording.CounterSetPassCalls, string.Empty, SetPassCalls);
        Add(UnityWording.CounterTriangles, string.Empty, Triangles);
        return readings;

        void Add(Words name, string unit, double? value)
        {
            if (value is double number)
            {
                readings.Add(new MetricReading(Engine, name.English, unit, MetricKind.Gauge, string.Empty, number, null) { Named = (Words.Verbatim(Engine), name) });
            }
        }
    }

    /// <summary>The counters in a line of words, "60 FPS · 1.2 ms main thread · 2.1 KB allocated a frame · 410 MB used · 12
    /// draw calls"; null before Unity recorded a frame of them.</summary>
    public Words? Said => (Fps, MainThread, GcAllocated, Used, DrawCalls) is (double fps, double main, double allocated, double used, double draws)
        ? UnityWording.Monitors(fps, Numbers.Column(main * 1000, 1), Sizes.Words((long)allocated), Sizes.Words((long)used), draws)
        : null;
}
