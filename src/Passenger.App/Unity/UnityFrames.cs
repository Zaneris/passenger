using System.Globalization;
using System.Text.Json;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.App.Unity;

/// <summary>Play mode's frames as Passenger's package answers them (frames), taken into the profiler's recording: the markers
/// named since the last read, each its number, name and category, then the frames packed, as the package's PassengerFrames
/// writes them: a frame's number, when it began (UTC), how long it and the game's part of it were, the GPU's time, and each
/// marker's thread, calls and times.</summary>
public static class UnityFrames
{
    public static void Take(JsonElement answer, GameRecording recording)
    {
        foreach (JsonElement named in JsonMembers.Items(answer, "names"))
        {
            if (named.ValueKind == JsonValueKind.Array && named.GetArrayLength() == 3 && named[0].TryGetInt32(out int number))
            {
                recording.Marker(number, new EngineMarker(named[1].GetString() ?? string.Empty, named[2].GetString() ?? string.Empty));
            }
        }
        byte[] packed = Convert.FromBase64String(JsonMembers.Text(answer, "frames") ?? string.Empty);
        using BinaryReader reader = new(new MemoryStream(packed));
        while (reader.BaseStream.Position < packed.Length)
        {
            // Unity's Profiler window counts frames from one.
            int number = reader.ReadInt32() + 1;
            DateTime began = new(reader.ReadInt64(), DateTimeKind.Utc);
            double frameMs = reader.ReadSingle();
            double playedMs = reader.ReadSingle();
            double gpuMs = reader.ReadSingle();
            int count = reader.ReadInt32();
            if (count < 0 || count > packed.Length)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"frame {number} names {count} markers"));
            }
            MarkerWork[] markers = new MarkerWork[count];
            for (int i = 0; i < count; i++)
            {
                markers[i] = new MarkerWork(reader.ReadInt32(), (EngineThread)reader.ReadByte(), reader.ReadInt32(), reader.ReadSingle(), reader.ReadSingle());
            }
            recording.Took(new GameFrame(number, 0, frameMs, frameMs, 0, 0, 0, [], []) { EditorMs = Math.Max(0, frameMs - playedMs), GpuMs = gpuMs, Markers = markers },
                began.AddMilliseconds(frameMs));
        }
    }
}
