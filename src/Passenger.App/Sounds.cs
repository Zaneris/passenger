using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A sound file played through the system's own player, one at a time, a new one ending the last: macOS's afplay
/// (WAV, MP3, AIFF), a Linux desktop's pw-play or paplay (WAV, Ogg, FLAC, MP3), else aplay (WAV), and on Windows its own
/// PlaySound (WAV), in Passenger's process. An Ogg Vorbis or MP3 sound, a Godot game's other kinds, is decoded to a WAV first
/// (<see cref="Playable"/>), so each plays on every system. What the system's player cannot play is said as why.</summary>
public static partial class Sounds
{
    private static readonly OnePlaying<Process> Playing = new(static last =>
    {
        ChildProcesses.Kill(last);
        last.Dispose();
    });

    [VerbatimWords("a format's name")]
    private const string OggVorbis = "Ogg Vorbis";

    /// <summary>How many decoded sounds the cache keeps, the newest.</summary>
    private const int Kept = 16;

    /// <summary>A sound as the system's player is handed it: the file itself, or an Ogg Vorbis or MP3 decoded to a 16-bit
    /// WAV in <paramref name="cache"/>, named by the file's path, length and time so a sound is decoded once while it
    /// stands; why where it cannot be read. A worker's.</summary>
    public static (string? Playable, Words? WhyNot) Playable(string file, string cache)
    {
        string extension = Path.GetExtension(file).ToLowerInvariant();
        if (extension is not (".ogg" or ".mp3"))
        {
            return (file, null);
        }
        string kind = extension == ".ogg" ? OggVorbis : "MP3";
        try
        {
            FileInfo source = new(file);
            string key = string.Create(CultureInfo.InvariantCulture, $"{PathNames.Canonical(file)}\n{source.Length}\n{source.LastWriteTimeUtc.Ticks}");
            string wav = Path.Combine(cache, $"{FileNames.Hash(key, 24)}.wav");
            if (!File.Exists(wav))
            {
                Directory.CreateDirectory(cache);
                AtomicFile.Write(wav, stream => Decode(file, extension, stream), null, AtomicFile.Temporary, AtomicFile.Move);
                Prune(cache);
            }
            return (wav, null);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException
            or InvalidOperationException or IndexOutOfRangeException)
        {
            return (null, WindowWords.SoundUnread(Path.GetFileName(file), kind, RefusedException.Of(unread)));
        }
    }

    /// <summary>A sound's samples written as a 16-bit PCM WAV, its sizes written once the samples are.</summary>
    private static void Decode(string file, string extension, Stream wav)
    {
        if (extension == ".ogg")
        {
            using NVorbis.VorbisReader reader = new(file);
            Write(wav, reader.Channels, reader.SampleRate, buffer => reader.ReadSamples(buffer, 0, buffer.Length));
        }
        else
        {
            using NLayer.MpegFile mpeg = new(file);
            Write(wav, mpeg.Channels, mpeg.SampleRate, buffer => mpeg.ReadSamples(buffer, 0, buffer.Length));
        }
    }

    /// <summary>Samples, from -1 to 1 and as many channels as given interleaved, written as a 16-bit PCM WAV: each read fills
    /// as much of the buffer as it has and says how much, none at the end.</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    internal static void Write(Stream wav, int channels, int rate, Func<float[], int> read)
    {
        if (channels is < 1 or > 8 || rate <= 0)
        {
            throw new RefusedException(WindowWords.SoundStreamOdd(channels, rate));
        }
        Span<byte> header = stackalloc byte[44];
        "RIFF"u8.CopyTo(header);
        "WAVEfmt "u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(header[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(header[22..], (short)channels);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..], rate * channels * 2);
        BinaryPrimitives.WriteInt16LittleEndian(header[32..], (short)(channels * 2));
        BinaryPrimitives.WriteInt16LittleEndian(header[34..], 16);
        "data"u8.CopyTo(header[36..]);
        wav.Write(header);
        float[] samples = new float[4096 * channels];
        byte[] pcm = new byte[samples.Length * 2];
        long written = 0;
        for (int count; (count = read(samples)) > 0;)
        {
            for (int i = 0; i < count; i++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), (short)Math.Clamp(MathF.Round(samples[i] * short.MaxValue), short.MinValue, short.MaxValue));
            }
            wav.Write(pcm, 0, count * 2);
            written += count * 2;
            if (written > uint.MaxValue - 36)
            {
                throw new InvalidDataException("it is longer than a WAV holds");
            }
        }
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)(36 + written));
        BinaryPrimitives.WriteUInt32LittleEndian(header[40..], (uint)written);
        wav.Position = 0;
        wav.Write(header);
    }

    /// <summary>The cache's decoded sounds but the newest <see cref="Kept"/> deleted.</summary>
    private static void Prune(string cache)
    {
        foreach (FileInfo old in new DirectoryInfo(cache).EnumerateFiles("*.wav").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Kept))
        {
            try
            {
                old.Delete();
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                // One a player still reads (Windows) goes at a later prune.
            }
        }
    }

    /// <summary>The program that plays a file here and its arguments, or why none can; neither for a WAV on Windows, which
    /// plays it itself.</summary>
    public static (ProcessStartInfo? Start, Words? WhyNot) Player(string file)
    {
        string extension = Path.GetExtension(file).ToLowerInvariant();
        if (OperatingSystem.IsMacOS())
        {
            return extension is ".wav" or ".mp3" or ".aiff" or ".aif" or ".m4a"
                ? (ChildProcesses.Command("/usr/bin/afplay", [file]), null)
                : (null, WindowWords.SoundMacPlaysNone(extension));
        }
        if (OperatingSystem.IsWindows())
        {
            // Windows plays a WAV itself (PlayOnWindows), no program started.
            return (null, extension == ".wav" ? null : WindowWords.SoundWindowsPlaysWav(extension));
        }
        foreach (string program in (string[])["pw-play", "paplay"])
        {
            if (Programs.OnPath(program) is { } found)
            {
                return (ChildProcesses.Command(found, [file]), null);
            }
        }
        return extension == ".wav" && Programs.OnPath("aplay") is { } aplay ? (ChildProcesses.Command(aplay, ["-q", file]), null)
            : (null, WindowWords.SoundNoPlayer);
    }

    /// <summary>Plays a file, ending what played before and any sound still starting; why it cannot, where it cannot, and
    /// nothing of one a later sound overtook. On the UI thread.</summary>
    public static async Task<Words?> PlayAsync(string file)
    {
        UiThread.Check();
        if (OperatingSystem.IsWindows())
        {
            return Player(file).WhyNot ?? PlayOnWindows(file);
        }
        int ask = Playing.Ask();
        (ProcessStartInfo? start, Words? whyNot) = await BackgroundWork.Run(() => Player(file));
        if (Playing.Overtaken(ask))
        {
            return null;
        }
        if (start is null)
        {
            return whyNot;
        }
        try
        {
            Playing.Started(ask, await ChildProcesses.StartAsync(start));
            return null;
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            return WindowWords.SoundPlayerUnstarted(RefusedException.Of(failed));
        }
    }

    /// <summary>Ends the sound playing, if one is, and any still starting. On the UI thread.</summary>
    public static void Stop()
    {
        UiThread.Check();
        Playing.Stop();
        if (OperatingSystem.IsWindows())
        {
            PlaySound(null, 0, 0);
        }
    }

    /// <summary>SND_ASYNC, SND_NODEFAULT and SND_FILENAME: the file played while PlaySound returns, a sound playing ended,
    /// and no sound of the system's own where the file cannot be.</summary>
    private const uint FileAtOnce = 0x1 | 0x2 | 0x20000;

    /// <summary>A WAV played by Windows' own player, the sound playing ended; why where it cannot be.</summary>
    private static Words? PlayOnWindows(string file) =>
        PlaySound(file, 0, FileAtOnce) ? null : WindowWords.SoundWindowsUnplayed(Path.GetFileName(file));

    [System.Runtime.InteropServices.LibraryImport("winmm.dll", EntryPoint = "PlaySoundW", StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool PlaySound(string? sound, nint module, uint flags);
}
