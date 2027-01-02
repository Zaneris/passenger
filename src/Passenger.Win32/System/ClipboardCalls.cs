using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>user32's clipboard as programs use it by hand: opened, emptied, given one format after another and closed, which is when what stands on it changes for
/// every other program (<see cref="Clip"/>).</summary>
[Answers]
internal static unsafe class ClipboardCalls
{
    private const uint RenderFormat = 0x305, Updated = 0x31D;

    private static readonly Lock Gate = new();
    private static readonly List<nint> Listeners = [];
    private static readonly List<ClipMedium> Lent = [];

    /// <summary>The thread that has it open, 0 for none, for which window, and what it put there since; null where it changed nothing.</summary>
    private static int thread;
    private static nint opener;
    private static List<(uint Format, nint Memory)>? given;

    /// <summary>The window it was emptied for, whose it is from then on.</summary>
    private static nint owner;
    private static uint changes = 1;

    /// <summary>The bitmaps programs gave it, which are its own from then on.</summary>
    private static nint[] bitmaps = [];

    private static bool IsMine => thread == Environment.CurrentManagedThreadId || LastError.Is(LastError.ClipboardNotOpen) != 0;

    public static int OpenClipboard(nint window)
    {
        const int Denied = 5;
        lock (Gate)
        {
            if (thread != 0 && (thread != Environment.CurrentManagedThreadId || opener != window))
            {
                return LastError.Is(Denied);
            }
            (thread, opener) = (Environment.CurrentManagedThreadId, window);
            LetGo();
            return 1;
        }
    }

    /// <summary>What was handed out of it stays the program's to read until it is opened anew.</summary>
    private static void LetGo()
    {
        foreach (ClipMedium each in Lent)
        {
            ClipMedium lent = each;
            Clip.Release(&lent);
        }
        Lent.Clear();
    }

    public static int EmptyClipboard()
    {
        lock (Gate)
        {
            if (!IsMine)
            {
                return 0;
            }
            (given, owner) = ([], opener);
            return 1;
        }
    }

    /// <summary>Puts one format on it, whose memory is the clipboard's from then on; one given none is asked of the window as it closes.</summary>
    public static nint SetClipboardData(uint format, nint memory)
    {
        lock (Gate)
        {
            if (!IsMine)
            {
                return 0;
            }
            // A program that doesn't empty it first adds to what stands there.
            given ??= [.. Clip.Copied().Select(each => ((uint)each.Format, each.Make())).Where(each => each.Item2 != 0)];
            given.RemoveAll(each => each.Format == format);
            given.Add((format, memory));
            return memory;
        }
    }

    public static int CloseClipboard()
    {
        List<(uint Format, nint Memory)>? put;
        nint asked;
        lock (Gate)
        {
            if (!IsMine)
            {
                return 0;
            }
            (put, asked) = (given, owner);
        }
        foreach ((uint format, nint none) in put?.ToArray() ?? [])
        {
            if (none == 0 && Desk.Of(asked) is { } window)
            {
                Desk.Send(window, RenderFormat, (nint)format);
            }
        }
        lock (Gate)
        {
            (put, given, thread, opener) = (given, null, 0, 0);
        }
        if (put is not null)
        {
            nint[] left;
            lock (Gate)
            {
                // A bitmap given before is let go of only now, as a program may go on drawing one that is there.
                (left, bitmaps) = (bitmaps, [.. put.Where(each => Handles.Of<GdiBitmap>(each.Memory) is not null).Select(each => each.Memory)]);
            }
            Array.ForEach(left, each => Contexts.DeleteObject(each));
            Put([.. put.Where(each => each.Memory != 0).Select(Held)]);
        }
        return 1;
    }

    private static void Put((ushort, uint, Func<nint>)[] formats)
    {
        nint made;
        if (formats.Length == 0)
        {
            Clip.Hold(0, null);
        }
        else if (ComCalls.Made(new ClippedData(formats), typeof(IDataHeld).GUID, &made) == Results.Ok)
        {
            Clip.Hold(made, Clip.Read(made));
            Marshal.Release(made);
        }
    }

    /// <summary>A format as an object of COM's gives it, copied each time it is asked for; its memory is let go of.</summary>
    private static (ushort, uint, Func<nint>) Held((uint Format, nint Memory) each)
    {
        if (each.Format == ClipFormat.Bitmap && Handles.Of<GdiBitmap>(each.Memory) is { } drawn)
        {
            SkiaSharp.SKBitmap picture = ImageCalls.Upright(drawn).Bitmap;
            return (ClipFormat.Bitmap, ClipFormat.AsPicture, () => ClippedData.Pictured(picture));
        }
        byte[] bytes = new ReadOnlySpan<byte>((void*)KernelCalls.GlobalLock(each.Memory), (int)KernelCalls.GlobalSize(each.Memory)).ToArray();
        KernelCalls.GlobalUnlock(each.Memory);
        KernelCalls.GlobalFree(each.Memory);
        return ((ushort)each.Format, ClipFormat.InMemory, () => ClippedData.Written(bytes));
    }

    public static nint GetClipboardData(uint format)
    {
        lock (Gate)
        {
            if (!IsMine)
            {
                return 0;
            }
            if (given is not null)
            {
                return given.Find(each => each.Format == format).Memory;
            }
            ClipMedium medium;
            if (!Clip.Give((ushort)format, &medium))
            {
                return 0;
            }
            Lent.Add(medium);
            return medium.Memory;
        }
    }

    private static uint[] Formats()
    {
        lock (Gate)
        {
            return given is not null && thread == Environment.CurrentManagedThreadId ? [.. given.Select(each => each.Format)] : [.. Clip.Formats()];
        }
    }

    public static int IsClipboardFormatAvailable(uint format) => Formats().Contains(format) ? 1 : 0;

    public static int CountClipboardFormats() => Formats().Length;

    public static uint EnumClipboardFormats(uint after)
    {
        lock (Gate)
        {
            if (!IsMine)
            {
                return 0;
            }
        }
        uint[] all = Formats();
        return after == 0 ? all.FirstOrDefault() : all.SkipWhile(each => each != after).Skip(1).FirstOrDefault();
    }

    public static nint GetClipboardOwner() => Desk.Of(owner) is null ? 0 : owner;

    public static nint GetOpenClipboardWindow() => opener;

    /// <summary>Counts what the program itself puts there: what others do is seen as it is asked for.</summary>
    public static uint GetClipboardSequenceNumber() => changes;

    /// <summary>A window told of each change (WM_CLIPBOARDUPDATE): of the program's own, as no system tells a program of others'.</summary>
    public static int AddClipboardFormatListener(nint window)
    {
        Failures.Tell("a window that listens to the clipboard hears of what the program itself puts there, and not of what other programs do");
        lock (Gate)
        {
            if (Desk.Of(window) is null || Listeners.Contains(window))
            {
                return 0;
            }
            Listeners.Add(window);
            return 1;
        }
    }

    public static int RemoveClipboardFormatListener(nint window)
    {
        lock (Gate)
        {
            return Listeners.Remove(window) ? 1 : 0;
        }
    }

    /// <summary>What stands there changed.</summary>
    internal static void Changed()
    {
        nint[] told;
        lock (Gate)
        {
            changes++;
            told = [.. Listeners];
        }
        foreach (nint each in told)
        {
            MessageCalls.PostMessageW(each, Updated, 0, 0);
        }
    }
}
