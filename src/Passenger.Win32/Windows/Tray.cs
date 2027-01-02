using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The program's icons in the notification area. Where the system shows none (a GNOME without the extension for them), asking for
/// one fails as on a Windows whose taskbar isn't there, and a program that hides its last window behind its icon keeps that window in
/// the system's list, made small, or a person could never reach it again. Once icons can be shown the program is told as Windows
/// tells it of a new taskbar (TaskbarCreated), and asks again.</summary>
internal static class Tray
{
    private sealed record Held(uint Message, SKBitmap? Picture, string Tip, bool IsShown);

    private static readonly Lock Gate = new();
    private static readonly Dictionary<IconKey, Held> Icons = [];

    /// <summary>The window hidden last that the system lists, and the one that is kept in its list in spite of that; zero for none.</summary>
    private static nint hidden, kept;

    /// <summary>Adds an icon; whether the system shows it.</summary>
    public static bool Add(IconKey key, uint message, SKBitmap? picture, string tip)
    {
        bool isShown = WindowSystem.It is { ShowsIcons: true };
        lock (Gate)
        {
            if (Icons.TryGetValue(key, out Held? before) && before.IsShown)
            {
                return false;
            }
            Icons[key] = new Held(message, picture, tip, isShown);
        }
        if (isShown)
        {
            WindowSystem.It!.PutIcon(new ShownIcon(key, picture, tip));
        }
        else
        {
            Failures.Tell("this system shows no icons in a notification area, so the program's isn't there; a window it hides stays in the list of windows");
        }
        Keep();
        return isShown;
    }

    /// <summary>Changes what is given of an icon; whether there is one.</summary>
    public static bool Change(IconKey key, uint? message, (SKBitmap? Picture, bool IsGiven) picture, string? tip)
    {
        Held now;
        lock (Gate)
        {
            if (!Icons.TryGetValue(key, out Held? before))
            {
                return false;
            }
            Icons[key] = now = before with { Message = message ?? before.Message, Picture = picture.IsGiven ? picture.Picture : before.Picture, Tip = tip ?? before.Tip };
        }
        if (now.IsShown)
        {
            WindowSystem.It?.PutIcon(new ShownIcon(key, now.Picture, now.Tip));
        }
        return now.IsShown;
    }

    public static bool Remove(IconKey key)
    {
        Held? held;
        lock (Gate)
        {
            Icons.Remove(key, out held);
        }
        if (held is { IsShown: true })
        {
            WindowSystem.It?.EndIcon(key);
        }
        Keep();
        return held is not null;
    }

    /// <summary>A window is gone, and its icons with it.</summary>
    public static void Forget(nint window)
    {
        IconKey[] gone;
        lock (Gate)
        {
            gone = [.. Icons.Keys.Where(key => key.Window == window)];
            hidden = hidden == window ? 0 : hidden;
            kept = kept == window ? 0 : kept;
        }
        Array.ForEach(gone, key => Remove(key));
    }

    public static bool Note(ShownNote note)
    {
        lock (Gate)
        {
            if (!Icons.ContainsKey(note.From))
            {
                return false;
            }
        }
        WindowSystem.It?.Note(note);
        return true;
    }

    /// <summary>What Windows posts to the window an icon is of: the message it asked for, the icon's number, and what happened to it.</summary>
    public static void Tell(IconKey key, params ReadOnlySpan<uint> what)
    {
        uint message;
        lock (Gate)
        {
            if (!Icons.TryGetValue(key, out Held? held))
            {
                return;
            }
            message = held.Message;
        }
        foreach (uint each in what)
        {
            MessageCalls.PostMessageW(key.Window, message, (nint)key.Id, (nint)each);
        }
    }

    /// <summary>The rows of an icon's own menu, read on its window's thread as it <paramref name="opens"/>, or the menu of its row of that number (0 the whole); those read are none where the program is too busy to say.</summary>
    public static async Task<IReadOnlyList<IconMenuRow>?> MenuAsync(IconKey key, int? opens)
    {
        TaskCompletionSource<IReadOnlyList<IconMenuRow>?> read = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (Desk.Of(key.Window) is not { } window)
        {
            return null;
        }
        Desk.Queue(window.Thread).Tell(() => read.TrySetResult(Answers.IconMenu(key.Window, opens)));
        TimeSpan aWhile = TimeSpan.FromSeconds(1);
        return await Task.WhenAny(read.Task, Task.Delay(aWhile)) == read.Task ? await read.Task : [];
    }

    /// <summary>A person chose a row of an icon's menu.</summary>
    public static void Choose(IconKey key, int row)
    {
        if (Desk.Of(key.Window) is { } window)
        {
            Desk.Queue(window.Thread).Tell(() => Answers.IconMenuChosen(key.Window, row));
        }
    }

    /// <summary>The system shows icons from now on, or no longer: none it had is there any more, and each of the program's top windows hears of
    /// the new taskbar.</summary>
    public static void Came()
    {
        lock (Gate)
        {
            foreach (IconKey key in Icons.Keys.ToArray())
            {
                Icons[key] = Icons[key] with { IsShown = false };
            }
        }
        if (WindowSystem.It is { ShowsIcons: true })
        {
            uint created = MessageCalls.NumberOf("TaskbarCreated");
            foreach (Window top in Desk.Tops)
            {
                MessageCalls.PostMessageW(top.Handle, created, 0, 0);
            }
        }
        Keep();
    }

    /// <summary>Whether a hidden window stays in the system's list.</summary>
    public static bool Keeps(Window window) => window.Handle == Volatile.Read(ref kept);

    /// <summary>A window the system lists was hidden, or shown again.</summary>
    public static void Follow(Window window, bool isListed)
    {
        lock (Gate)
        {
            if (!window.IsVisible && isListed)
            {
                hidden = window.Handle;
            }
            else if (window.IsVisible && hidden == window.Handle)
            {
                hidden = 0;
            }
        }
        Keep();
    }

    /// <summary>Finds which window is to be kept in the list, if any: the one hidden last, while the program has asked for an icon nobody shows
    /// and has no other window a person could go to.</summary>
    private static void Keep()
    {
        nint before, now;
        lock (Gate)
        {
            before = kept;
            now = hidden != 0 && Icons.Values.Any(icon => !icon.IsShown) && !Shown.HasListed ? hidden : 0;
            Volatile.Write(ref kept, now);
        }
        if (before == now)
        {
            return;
        }
        foreach (nint each in new[] { before, now })
        {
            if (Desk.Of(each) is { } window)
            {
                Shown.Follow(window);
            }
        }
    }
}
