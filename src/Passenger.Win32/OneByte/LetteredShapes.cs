namespace Passenger.Win32;

/// <summary>Windows' structures with texts inside them, in their two shapes: the same but for those, which take half the room in the one of one byte a letter, so that all behind
/// them lies nearer.</summary>
internal static unsafe class LetteredShapes
{
    /// <summary>Where texts lie in a structure of two bytes a letter, and how many letters each has room for.</summary>
    public readonly record struct Text(int At, int Letters);

    public static readonly Text[] Font = [new(28, FontDescribed.NameLength)], Mode = [new(0, PrintMode.NameLength), new(102, PrintMode.NameLength)], Monitor = [new(40, MonitorDescribed.DeviceLength)],
        System = [new(20, 128)], File = [new(16, MachineCalls.FileTold.NameLength), new(536, MachineCalls.FileTold.KindLength)], Icon = [new(40, 128), new(304, 256), new(820, 64)],
        Listed = [new(28, FontDescribed.NameLength), new(92, FontTold.FullLength), new(220, FontTold.StyleLength), new(284, FontTold.StyleLength)],
        Frames = [new(52, FontDescribed.NameLength), new(152, FontDescribed.NameLength), new(252, FontDescribed.NameLength), new(344, FontDescribed.NameLength), new(436, FontDescribed.NameLength)],
        Icons = [new(44, FontDescribed.NameLength)];

    /// <summary>How large a structure is with one byte a letter.</summary>
    public static int Narrowed(int size, Text[] texts) => size - texts.Sum(each => each.Letters);

    public static void Narrow(void* from, int size, Text[] texts, void* into, int room) => Narrow(from, size, texts, into, room, OneByte.IsTurned(into));

    /// <summary>Gives a program a structure as far as it has room for it, and of the place of each text what that takes with its end: of one .NET reads back, as much as its place holds.</summary>
    public static void Narrow(void* from, int size, Text[] texts, void* into, int room, bool isTurned)
    {
        Span<byte> given = new(into, Math.Min(Narrowed(size, texts), Math.Max(0, room)));
        int read = 0, written = 0;
        foreach (Text each in texts)
        {
            Copy(given, new ReadOnlySpan<byte>((byte*)from + read, each.At - read));
            (read, written) = (each.At, written + each.At - read);
            ReadOnlySpan<char> text = new((byte*)from + read, each.Letters);
            int length = text.IndexOf('\0') is >= 0 and int end ? end : text.Length;
            byte[] letters = new byte[isTurned ? each.Letters : Math.Min(length + 1, each.Letters)];
            if (isTurned)
            {
                Copy(given, letters.AsSpan(0, OneByte.Turn(text[..length], letters.AsSpan(0, each.Letters - 1)) + 1));
            }
            else
            {
                OneByte.Write(text[..letters.Length], letters);
                Copy(given, letters);
            }
            (read, written) = (read + (each.Letters * sizeof(char)), written + each.Letters);
        }
        Copy(given, new ReadOnlySpan<byte>((byte*)from + read, size - read));

        void Copy(Span<byte> place, ReadOnlySpan<byte> bytes)
        {
            Span<byte> rest = place[Math.Min(written, place.Length)..];
            bytes[..Math.Min(bytes.Length, rest.Length)].CopyTo(rest);
        }
    }

    /// <summary>Reads a program's structure, as much of it as it says there is, into one of two bytes a letter.</summary>
    public static void Widen(void* from, int length, Text[] texts, void* into, int size)
    {
        byte[] given = new byte[Narrowed(size, texts)];
        new ReadOnlySpan<byte>(from, Math.Clamp(length, 0, given.Length)).CopyTo(given);
        new Span<byte>(into, size).Clear();
        int read = 0, written = 0;
        foreach (Text each in texts)
        {
            Copy(each.At - written);
            OneByte.ReadIn(given.AsSpan(read, each.Letters)).CopyTo(new Span<char>((byte*)into + written, each.Letters));
            (read, written) = (read + each.Letters, written + (each.Letters * sizeof(char)));
        }
        Copy(size - written);

        void Copy(int bytes)
        {
            given.AsSpan(read, bytes).CopyTo(new Span<byte>((byte*)into + written, bytes));
            (read, written) = (read + bytes, written + bytes);
        }
    }

    public static FontDescribed FontOf(void* given)
    {
        FontDescribed font;
        Widen(given, int.MaxValue, Font, &font, sizeof(FontDescribed));
        return font;
    }

    public static void Give(FontDescribed font, void* into) => Narrow(&font, sizeof(FontDescribed), Font, into, int.MaxValue);

    public static PrintMode ModeOf(void* given)
    {
        PrintMode mode;
        Widen(given, int.MaxValue, Mode, &mode, sizeof(PrintMode));
        // It says how large it is itself.
        mode.Size = (ushort)sizeof(PrintMode);
        return mode;
    }

    public static void Give(PrintMode mode, void* into)
    {
        mode.Size = (ushort)Narrowed(sizeof(PrintMode), Mode);
        Narrow(&mode, sizeof(PrintMode), Mode, into, int.MaxValue);
    }

    /// <summary>A font's measures, whose first, last, standing-in and breaking letters are of one byte: the last there is where they are beyond that, and the first as Windows has it,
    /// two before the one it says in two bytes.</summary>
    public static void Give(TextMetrics metrics, void* into)
    {
        const int LettersAt = 44, AfterThem = 52, Kinds = 5;
        new ReadOnlySpan<byte>(&metrics, LettersAt).CopyTo(new Span<byte>(into, LettersAt));
        byte* letters = (byte*)into + LettersAt;
        (letters[0], letters[1], letters[2], letters[3]) = ((byte)Math.Max(0, metrics.First - 2), Of(metrics.Last), Of(metrics.Default), Of(metrics.Break));
        new ReadOnlySpan<byte>((byte*)&metrics + AfterThem, Kinds).CopyTo(new Span<byte>(letters + 4, Kinds));

        static byte Of(char letter) => (byte)Math.Min(letter, (char)byte.MaxValue);
    }
}
