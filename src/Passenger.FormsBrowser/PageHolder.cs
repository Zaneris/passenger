using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Passenger.Win32;
using SystemColors = System.Drawing.SystemColors;

namespace Passenger.FormsBrowser;

/// <summary>The child window a page is shown over, with the system's web view. What the web view tells comes as a message to it, so an event of the control's is raised as any other.
/// For the thread that made it, but for <see cref="Later"/>.</summary>
internal sealed unsafe class PageHolder
{
    /// <summary>A message of a program's own (WM_APP).</summary>
    private const uint Told = 0x8001;

    private static readonly ConcurrentDictionary<nint, PageHolder> All = [];

    private readonly Queue<Action> told = [];

    /// <summary>The thread that hears of it, where that isn't the window's own.</summary>
    private readonly int? apart;

    private PageHolder(nint handle, int? apart) => (Handle, this.apart) = (handle, apart);

    /// <summary>0 once it is gone.</summary>
    public nint Handle { get; private set; }

    /// <summary>The web view; null where the system has none.</summary>
    public ShownPage? Page { get; private set; }

    /// <summary>A timer of the window's own came round.</summary>
    public Action? Ticks { get; set; }

    /// <summary>The keys came to the window, or went.</summary>
    public Action<bool>? Focused { get; set; }

    public Action? Ends { get; set; }

    /// <summary>Hears of the words in the page's place as they are painted where there is no room for all of them, and null where there is.</summary>
    public Action<string?>? Cut { get; set; }

    /// <summary>One in a window of the program's, with no page yet; null where the system makes no window.</summary>
    public static PageHolder? Make(nint parent, Rect place, int? hears = null)
    {
        const string Name = "Shell Embedding";
        const uint Look = Style.Child | Style.ClipSiblings;
        nint made;
        fixed (char* name = Name)
        {
            ClassDescribed described = new() { Procedure = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Heard, ClassName = name };
            WindowCalls.RegisterClassW(&described);
            made = WindowCalls.CreateWindowExW(0, name, null, Look, place.Left, place.Top, place.Width, place.Height, parent, 0, 0, 0);
        }
        return made == 0 ? null : All[made] = new PageHolder(made, hears == Environment.CurrentManagedThreadId ? null : hears);
    }

    /// <summary>Puts a page in the window. It may tell of itself on another thread before this comes back, so who hears it must have the window by then.</summary>
    public void Open(IPageHeard heard)
    {
        Page = WindowSystem.It?.Page(heard);
        if (Page is { } page)
        {
            PagePlaces.Add(Desk.Of(Handle)!, page);
        }
    }

    /// <summary>What a page says to the person or asks them, in the program's own box over it: whether they agree.</summary>
    public static bool Say(nint window, string text, bool asks)
    {
        const int Agrees = 1;
        const uint Warning = 0x30, Question = 0x20, OrCancel = 1;
        return Desk.Of(window) is { Destroyed: false } shown && Win32.MessageBox.Ask(shown.Top.Handle, text, BoxWords.Of(BoxWords.SaidByPage), asks ? Question | OrCancel : Warning) == Agrees;
    }

    public void Close()
    {
        if (Handle != 0)
        {
            WindowCalls.DestroyWindow(Handle);
        }
    }

    [UnmanagedCallersOnly]
    private static nint Heard(nint window, uint message, nint w, nint l)
    {
        if (All.TryGetValue(window, out PageHolder? shown))
        {
            switch (message)
            {
                case Told:
                    shown.Tell();
                    return 0;
                case Wm.Timer:
                    shown.Ticks?.Invoke();
                    return 0;
                case Wm.Paint:
                    shown.Paint();
                    return 0;
                case Wm.SetFocus or Wm.KillFocus:
                    shown.Focused?.Invoke(message == Wm.SetFocus);
                    break;
                case Wm.Destroy:
                    All.TryRemove(window, out _);
                    shown.End();
                    break;
            }
        }
        return MessageCalls.DefWindowProcW(window, message, w, l);
    }

    private void End()
    {
        Ends?.Invoke();
        Handle = 0;
        LetGo();
    }

    private void LetGo()
    {
        if (Page is { } shown)
        {
            Page = null;
            PagePlaces.Remove(shown);
            shown.End();
        }
    }

    /// <summary>What stands in the page's place where none can be shown.</summary>
    private string? lacking;

    /// <summary>There is no web view, by the name of what the system lacks: the window says so in its place.</summary>
    public void Lack(string what)
    {
        Failures.Tell($"a web page can't be shown, as {what} is missing on this system");
        LetGo();
        Say(BoxWords.With(BoxWords.NoWebView, what));
    }

    /// <summary>Has the window say something in place of a page, to who reads the screen as well.</summary>
    public void Say(string words)
    {
        lacking = words;
        fixed (char* text = words)
        {
            WindowCalls.SetWindowTextW(Handle, text);
        }
        PaintCalls.InvalidateRect(Handle, null, 1);
    }

    private void Paint()
    {
        Painting paint;
        nint context = PaintCalls.BeginPaint(Handle, &paint);
        Rect whole = Desk.Of(Handle)?.Client ?? default;
        whole = new Rect(0, 0, whole.Width, whole.Height);
        nint ground = Contexts.CreateSolidBrush((uint)ColorTranslator.ToWin32(SystemColors.Window));
        SystemCalls.FillRect(context, &whole, ground);
        Contexts.DeleteObject(ground);
        if (lacking is { } words)
        {
            Write(context, whole, words);
        }
        PaintCalls.EndPaint(Handle, &paint);
    }

    /// <summary>The words in the middle of the place, in whole lines and with dots after the last where there are more, and an edge around them, as an empty place would look like a part of the form.</summary>
    private void Write(nint context, Rect whole, string words)
    {
        const uint Centered = 0x1, Lines = 0x10, Single = 0x20, Measured = 0x400, AsWritten = 0x800, WholeLines = 0x2000, Dots = 0x8000;
        const int High = -12, Plain = 400, Transparent = 1, LeastBeside = 3, MostBeside = 12, PartBeside = 16;
        nint edge = Contexts.CreateSolidBrush((uint)ColorTranslator.ToWin32(SystemColors.ControlDark));
        SystemCalls.FrameRect(context, &whole, edge);
        Contexts.DeleteObject(edge);
        nint font = Handles.Add(new GdiFont(FontDescribed.Of("Segoe UI", High, Plain, italic: false))), before = Contexts.SelectObject(context, font);
        Contexts.SetTextColor(context, (uint)ColorTranslator.ToWin32(SystemColors.WindowText));
        Contexts.SetBkMode(context, Transparent);
        int beside = Math.Clamp(whole.Width / PartBeside, LeastBeside, MostBeside), room = Math.Max(0, whole.Width - (2 * beside));
        Rect one = Lay(words, default, Single);
        int line = Math.Max(1, one.Height), fit = Math.Max(1, whole.Height / line);
        // One line is cut where it ends, and not at a part of the name before that.
        uint how = fit == 1 ? Centered | Single | Dots : Centered | Lines | WholeLines | Dots;
        string shown = fit == 1 ? words : Parted(words, room, text => Lay(text, default, Single).Width);
        int needs = fit == 1 ? line : Lay(shown, new Rect(0, 0, room, 0), Lines | WholeLines).Height, height = Math.Min(needs, fit * line), top = (whole.Height - height) / 2;
        Cut?.Invoke(height < needs || (fit == 1 && one.Width > room) ? words : null);
        Rect area = new(beside, top, beside + room, top + height);
        fixed (char* text = shown)
        {
            TextCalls.DrawTextW(context, text, shown.Length, &area, how | AsWritten);
        }
        Contexts.SelectObject(context, before);
        Contexts.DeleteObject(font);

        Rect Lay(string text, Rect within, uint format)
        {
            fixed (char* read = text)
            {
                TextCalls.DrawTextW(context, read, text.Length, &within, format | Measured | AsWritten);
            }
            return within;
        }
    }

    /// <summary>A text whose words wider than the room, as a class's long name is, go on in the next line before one of their capitals.</summary>
    private static string Parted(string words, int room, Func<string, int> width) => string.Join(' ', words.Split(' ').Select(word =>
    {
        StringBuilder parted = new();
        int from = 0, last = 0;
        for (int i = 1; i <= word.Length; i++)
        {
            if (i < word.Length && !char.IsUpper(word[i]))
            {
                continue;
            }
            if (last > from && width(word[from..i]) > room)
            {
                parted.Append(word, from, last - from).Append('\n');
                from = last;
            }
            last = i;
        }
        return parted.Append(word, from, word.Length - from).ToString();
    }));

    /// <summary>Leaves something for the thread of the window, to be done as it next takes a message.</summary>
    public void Later(Action does)
    {
        if (apart is { } thread)
        {
            Desk.Queue(thread).Tell(does);
            return;
        }
        lock (told)
        {
            told.Enqueue(does);
        }
        MessageCalls.PostMessageW(Handle, Told, 0, 0);
    }

    private void Tell()
    {
        Action? next;
        lock (told)
        {
            told.TryDequeue(out next);
        }
        next?.Invoke();
    }
}
