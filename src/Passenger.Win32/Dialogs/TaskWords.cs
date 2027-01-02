using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A text in a dialog of tasks, broken where a word would pass its room, with links in it where the program has some: each can be pressed, and gone to by Tab.</summary>
internal sealed class TaskWords(Window window, Face face, Func<SKColor> ink, bool hasLinks) : SystemControl(window)
{
    private const string Opens = "<a", Closes = "</a>";

    /// <summary>A link: its part of the text as shown, and what it leads to.</summary>
    private readonly record struct Link(int From, int To, string Leads);

    private Link[] links = [];
    private string shown = string.Empty;
    private int current;

    /// <summary>What a pressed link tells: where it leads.</summary>
    public Action<string>? Pressed { get; set; }

    /// <summary>What draws the ground it stands on where that is of more than one color; whether it did.</summary>
    public Func<DeviceContext, bool>? Under { get; set; }

    protected override bool TakesKeys => links.Length > 0;

    protected override Face Face => face;

    public bool HasLinks => links.Length > 0;

    /// <summary>What is read of it.</summary>
    public string Shown => shown;

    public void Say(string text)
    {
        (shown, links) = hasLinks ? Read(text) : (text, []);
        current = 0;
        Window.Text = shown;
        Window.Style = links.Length > 0 ? Window.Style | 0x10000 : Window.Style & ~0x10000u;
        Repaint();
    }

    /// <summary>A text without the marks of its links.</summary>
    public static string Plain(string text) => text.Contains(Opens, StringComparison.OrdinalIgnoreCase) ? Read(text).Text : text;

    private static (string Text, Link[] Links) Read(string text)
    {
        System.Text.StringBuilder plain = new();
        List<Link> found = [];
        int at = 0;
        while (text.IndexOf(Opens, at, StringComparison.OrdinalIgnoreCase) is >= 0 and int opens && text.IndexOf('>', opens) is >= 0 and int ends && text.IndexOf(Closes, ends, StringComparison.OrdinalIgnoreCase) is >= 0 and int closes)
        {
            plain.Append(text, at, opens - at);
            string mark = text[opens..ends];
            int first = mark.IndexOf('"', StringComparison.Ordinal), last = mark.LastIndexOf('"');
            int from = plain.Length;
            plain.Append(text, ends + 1, closes - ends - 1);
            found.Add(new Link(from, plain.Length, last > first ? mark[(first + 1)..last] : string.Empty));
            at = closes + Closes.Length;
        }
        plain.Append(text, at, text.Length - at);
        return (plain.ToString(), [.. found]);
    }

    /// <summary>The lines a text comes to in a room: at each break of its own, and where a word would pass the room; one longer than that stays whole.</summary>
    public static List<(int From, int To)> Broken(Face face, string text, int room)
    {
        List<(int, int)> lines = [];
        int from = 0;
        while (true)
        {
            int ends = text.IndexOf('\n', from) is >= 0 and int next ? next : text.Length, stops = ends > from && text[ends - 1] == '\r' ? ends - 1 : ends;
            int at = from;
            do
            {
                int fits = at, space = -1;
                while (fits < stops && face.Width(text.AsSpan(at, fits - at + 1).TrimEnd(' '), kerned: true) <= room)
                {
                    space = text[fits] == ' ' ? fits : space;
                    fits++;
                }
                int to = fits >= stops ? stops : text[fits] == ' ' ? fits : space > at ? space : text.IndexOf(' ', at, stops - at) is >= 0 and int past ? past : stops;
                lines.Add((at, to));
                at = to < stops && text[to] == ' ' ? to + 1 : to;
            }
            while (at < stops);
            if (ends == text.Length)
            {
                return lines;
            }
            from = ends + 1;
        }
    }

    private IEnumerable<(int From, int To, int Left, int Right, int Top, int Link)> Parts()
    {
        int y = 0;
        foreach ((int from, int to) in Broken(face, shown, Client.Width))
        {
            for (int at = from; at < to;)
            {
                int link = Array.FindIndex(links, each => at >= each.From && at < each.To);
                int next = Math.Min(to, link >= 0 ? links[link].To : links.Where(each => each.From > at).Select(each => each.From).DefaultIfEmpty(to).Min());
                yield return (at, next, face.Width(shown.AsSpan(from, at - from), kerned: true), face.Width(shown.AsSpan(from, next - from), kerned: true), y, link);
                at = next;
            }
            y += face.Height;
        }
    }

    protected override void Draw(DeviceContext context)
    {
        const uint LinkInk = 0xFF0066CC, LinkInkDark = 0xFF4CC2FF;
        if (Under?.Invoke(context) != true)
        {
            context.Fill(Client, Ground(context, Wm.ColorStatic, SystemColor.Window));
        }
        SKColor led = new(Window.HasDarkTheme ? LinkInkDark : LinkInk);
        foreach ((int from, int to, int left, int right, int top, int link) in Parts())
        {
            Write(context, shown[from..to], new Rect(left, top, Math.Min(right, Client.Width), top + face.Height), TextFormat.SingleLine | TextFormat.NoPrefix | (right > Client.Width ? TextFormat.EndEllipsis : TextFormat.NoClip), link >= 0 ? led : ink());
            if (link >= 0)
            {
                context.Fill(new Rect(left, top + face.Ascent + 1, right, top + face.Ascent + 2), led);
                if (link == current && MarksFocus)
                {
                    MarkFocus(context, new Rect(left - 1, top, right + 1, top + face.Height));
                }
            }
        }
    }

    private int LinkAt(Point point) => Parts().Where(each => each.Link >= 0 && point.X >= each.Left && point.X < each.Right && point.Y >= each.Top && point.Y < each.Top + face.Height).Select(each => each.Link).DefaultIfEmpty(-1).First();

    protected override unsafe nint? Answer(uint message, nint w, nint l)
    {
        Point at = new((short)l, (short)(l >> 16));
        switch (message)
        {
            case Wm.NcHitTest when links.Length == 0:
                return Hit.Transparent;
            case Wm.GetDialogCode when links.Length == 0:
                return DialogCode.Label;
            case Wm.GetDialogCode:
                bool goesOn = l != 0 && ((Message*)l)->Number == Wm.KeyDown && (((Message*)l)->W == VirtualKey.Enter || (((Message*)l)->W == VirtualKey.Tab && Next is not null));
                return goesOn ? DialogCode.All | DialogCode.Tabs : 0;
            case Wm.KeyDown when w == VirtualKey.Tab && Next is { } next:
                current = next;
                Marks.Show(Window.Top, Marks.Focus);
                Repaint();
                return 0;
            case Wm.KeyDown when links.Length > 0 && w is VirtualKey.Enter or VirtualKey.Space:
            case Bm.Click when links.Length > 0:
                Pressed?.Invoke(links[current].Leads);
                return 0;
            case Wm.SetCursor when LinkAt(new Point(Desk.Mine.Input.At.X - Window.ClientCorner.X, Desk.Mine.Input.At.Y - Window.ClientCorner.Y)) >= 0:
                const int Hand = 32649;
                InputCalls.SetCursor(InputCalls.LoadCursorW(0, Hand));
                return 1;
            case Wm.LeftButtonUp when LinkAt(at) is >= 0 and int pressed:
                current = pressed;
                Pressed?.Invoke(links[pressed].Leads);
                return 0;
            case Wm.SetFocus or Wm.KillFocus:
                current = message == Wm.SetFocus ? InputCalls.GetKeyState(VirtualKey.Shift) < 0 ? links.Length - 1 : 0 : current;
                Repaint();
                return 0;
            default:
                return null;
        }
    }

    /// <summary>The link Tab goes on to, or back with Shift; none past the last.</summary>
    private int? Next => (current + (InputCalls.GetKeyState(VirtualKey.Shift) < 0 ? -1 : 1)) is >= 0 and int next && next < links.Length ? next : null;
}
