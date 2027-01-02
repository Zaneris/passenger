using System.Runtime.InteropServices;
using Passenger.Win32;

namespace Passenger.FormsBrowser;

/// <summary>The child window a page is shown over, with the system's web view. What the web view tells comes as a message to it, so an event of the control's is raised as any other.
/// For the thread that made it, but for <see cref="Later"/>.</summary>
internal sealed unsafe class PageHolder
{
    /// <summary>A message of a program's own (WM_APP).</summary>
    private const uint Told = 0x8001;

    private static readonly Dictionary<nint, PageHolder> All = [];

    private readonly Queue<Action> told = [];

    private PageHolder(nint handle) => Handle = handle;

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
    public static PageHolder? Make(nint parent, Rect place)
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
        return made == 0 ? null : All[made] = new PageHolder(made);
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
                    All.Remove(window);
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
        const uint Centered = 0x1, Lines = 0x10, Measured = 0x400;
        const int Beside = 12, High = -12, Plain = 400;
        Painting paint;
        nint context = PaintCalls.BeginPaint(Handle, &paint);
        Rect whole = Desk.Of(Handle)?.Client ?? default;
        whole = new Rect(0, 0, whole.Width, whole.Height);
        SystemCalls.FillRect(context, &whole, SystemCalls.GetSysColorBrush(SystemColor.Window));
        if (lacking is { } words)
        {
            Rect area = new(Beside, 0, Math.Max(Beside, whole.Right - Beside), 0);
            nint font = Handles.Add(new GdiFont(FontDescribed.Of("Segoe UI", High, Plain, italic: false))), before = Contexts.SelectObject(context, font);
            fixed (char* text = words)
            {
                TextCalls.DrawTextW(context, text, words.Length, &area, Lines | Measured);
                Cut?.Invoke(area.Height > whole.Height || area.Right > whole.Right ? words : null);
                int top = Math.Max(0, (whole.Height - area.Height) / 2);
                area = new Rect(Beside, top, whole.Right - Beside, whole.Bottom);
                TextCalls.DrawTextW(context, text, words.Length, &area, Centered | Lines);
            }
            Contexts.SelectObject(context, before);
            Contexts.DeleteObject(font);
        }
        PaintCalls.EndPaint(Handle, &paint);
    }

    /// <summary>Leaves something for the thread of the window, to be done as it next takes a message.</summary>
    public void Later(Action does)
    {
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
