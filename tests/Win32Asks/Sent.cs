using System.Globalization;

namespace Win32Asks;

/// <summary>What ordinary controls answer to messages an app sends them by hand (SendMessage), as many do for what Windows Forms has no member for: a progress bar's
/// colors and place, a slider's and a scroll bar's, a text's lines, tab stops and place.</summary>
internal static unsafe class Sent
{
    private static nint to;

    public static void Ask()
    {
        using Form form = new() { Text = "Sent", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(500, 400) };
        ProgressBar progress = new() { Name = "progress", Maximum = 80, Value = 30, Bounds = new Rectangle(10, 10, 200, 20) };
        TrackBar track = new() { Name = "track", Maximum = 50, Value = 20, TickFrequency = 10, Bounds = new Rectangle(10, 40, 200, 45) };
        HScrollBar scroll = new() { Name = "scroll", Maximum = 100, LargeChange = 10, Value = 40, Bounds = new Rectangle(10, 90, 200, 17) };
        TextBox lines = new() { Name = "lines", Multiline = true, ScrollBars = ScrollBars.Vertical, Bounds = new Rectangle(10, 120, 200, 80), Text = string.Join("\r\n", Enumerable.Range(1, 40).Select(line => $"line {line}")) };
        RichTextBox rich = new() { Name = "rich", Bounds = new Rectangle(10, 210, 200, 80), Text = string.Join("\n", Enumerable.Range(1, 40).Select(line => $"line {line}")) };
        TabControl tabs = new() { Name = "tabs", Bounds = new Rectangle(250, 10, 200, 60) };
        tabs.TabPages.AddRange([new TabPage("A"), new TabPage("B")]);
        ListView icons = new() { Name = "icons", View = View.LargeIcon, Bounds = new Rectangle(250, 90, 200, 100) };
        icons.Items.AddRange([new ListViewItem("One"), new ListViewItem("Two")]);
        form.Controls.AddRange([progress, track, scroll, lines, rich, tabs, icons]);
        form.Show();
        Typing.Pump();
        Progress(progress);
        Track(track);
        Scroll(scroll);
        Text(lines);
        Rich(rich);
        to = tabs.Handle;
        Each("least width of a tab", 0x1331, 0, 90, () => $"tab {tabs.GetTabRect(0).Width}");
        Each("least width of a tab as before", 0x1331, 0, -1, () => $"tab {(tabs.GetTabRect(0).Width < 90 ? "less" : "as wide")}");
        to = icons.Handle;
        int across = Across(), down = icons.Items[0].Bounds.Top;
        Each("icons further apart", 0x1035, 0, (140 << 16) | 120, () => $"{Across()} apart");
        Program.Tell("sent icons: apart before", across);

        int Across() => icons.Items[1].Bounds.Left - icons.Items[0].Bounds.Left;
    }

    private static void Each(string asked, uint message, nint w, nint l, Func<string>? then = null)
    {
        nint answer = Native.SendMessageW(to, message, w, l);
        Typing.Pump();
        Program.Tell($"sent {Control.FromHandle(to)?.Name}: {asked}", then is null ? $"{answer}" : $"{answer}: {then()}");
    }

    private static void Progress(ProgressBar progress)
    {
        to = progress.Handle;
        string At() => $"at {Native.SendMessageW(to, 0x408, 0, 0)}";
        Each("its place", 0x408, 0, 0);
        Each("its state", 0x411, 0, 0);
        Each("in error", 0x410, 2, 0, () => $"state {Native.SendMessageW(to, 0x411, 0, 0)}");
        Each("paused", 0x410, 3, 0, () => $"state {Native.SendMessageW(to, 0x411, 0, 0)}");
        Each("a state there is none of", 0x410, 7, 0, () => $"state {Native.SendMessageW(to, 0x411, 0, 0)}");
        Each("as ever", 0x410, 1, 0, () => $"state {Native.SendMessageW(to, 0x411, 0, 0)}");
        Each("its step", 0x40D, 0, 0);
        Each("a step", 0x405, 0, 0, At);
        Each("its step set", 0x404, 25, 0, At);
        Each("a step of that", 0x405, 0, 0, At);
        Each("a step past its end", 0x405, 0, 0, At);
        Each("on by some", 0x403, 7, 0, At);
        Each("back by more than there is", 0x403, -200, 0, At);
        Each("its place set past its end", 0x402, 500, 0, At);
        Each("its range's end", 0x407, 0, 0);
        Each("its range's start", 0x407, 1, 0);
        Each("a range in one", 0x401, 0, (60 << 16) | 10, At);
        Each("a range of two", 0x406, 0, 200, At);
        int* range = stackalloc int[2];
        Each("its range", 0x407, 0, (nint)range, () => $"{range[0]}..{range[1]}");
    }

    private static void Track(TrackBar track)
    {
        to = track.Handle;
        string At() => $"at {track.Value}";
        Each("its place", 0x400, 0, 0);
        Each("its least", 0x401, 0, 0);
        Each("its most", 0x402, 0, 0);
        Each("its page", 0x416, 0, 0);
        Each("its line", 0x418, 0, 0);
        Each("a tick's place", 0x403, 1, 0);
        Each("a tick there is none of", 0x403, 99, 0);
        Each("its range in one", 0x406, 1, (30 << 16) | 5, () => $"{Native.SendMessageW(to, 0x401, 0, 0)}..{Native.SendMessageW(to, 0x402, 0, 0)} {At()}");
        Each("its place set", 0x405, 1, 12, At);
    }

    private static void Scroll(HScrollBar scroll)
    {
        to = scroll.Handle;
        string At() => $"at {Native.SendMessageW(to, 0xE1, 0, 0)}";
        Each("its place", 0xE1, 0, 0);
        Each("its place set", 0xE0, 55, 1, At);
        Each("its place set past its end", 0xE0, 500, 1, At);
        int* range = stackalloc int[2];
        Each("its range", 0xE3, (nint)range, (nint)(range + 1), () => $"{range[0]}..{range[1]}");
        Each("its range set", 0xE2, 10, 60, At);
        Each("its range set and drawn", 0xE6, 0, 100, At);
        const int Size = 7, All = 0x17;
        int* told = stackalloc int[Size];
        (told[0], told[1]) = (Size * sizeof(int), All);
        Each("all of it", 0xEA, 0, (nint)told, () => $"{told[2]}..{told[3]} page {told[4]} at {told[5]}");
        (told[1], told[2], told[3], told[4], told[5]) = (All, 0, 40, 5, 20);
        Each("all of it set", 0xE9, 1, (nint)told, At);
    }

    private static void Text(TextBox lines)
    {
        to = lines.Handle;
        string First() => $"first {Native.SendMessageW(to, 0xCE, 0, 0)}";
        Each("scrolled a page down", 0xB5, 3, 0, First);
        Each("scrolled a line down", 0xB5, 1, 0, First);
        Each("scrolled a line up", 0xB5, 0, 0, First);
        Each("scrolled a page up", 0xB5, 2, 0, First);
        Each("scrolled past its start", 0xB5, 0, 0, First);
        Each("to its end", 0x115, 7, 0, First);
        Each("to its start", 0x115, 6, 0, First);
        const int Room = 20;
        char* line = stackalloc char[Room];
        *(ushort*)line = Room;
        Each("a line's words", 0xC4, 4, (nint)line, () => new string(line, 0, 6));
        *(ushort*)line = 3;
        Each("a line's words in less room", 0xC4, 4, (nint)line, () => new string(line, 0, 3));
        *(ushort*)line = Room;
        Each("the words of a line there is none of", 0xC4, 400, (nint)line);
        lines.Text = "a\tb";
        int four = 16, before = lines.GetPositionFromCharIndex(2).X;
        Each("tab stops", 0xCB, 1, (nint)(&four), () => { lines.Refresh(); return lines.GetPositionFromCharIndex(2).X < before ? "nearer" : "as before"; });
        Each("tab stops as before", 0xCB, 0, 0, () => { lines.Refresh(); return lines.GetPositionFromCharIndex(2).X == before ? "as before" : "others"; });
    }

    private static void Rich(RichTextBox rich)
    {
        to = rich.Handle;
        string First() => $"first {Native.SendMessageW(to, 0xCE, 0, 0)}";
        const int Room = 14;
        char* few = stackalloc char[Room];
        Each("its window's text", 0xD, Room, (nint)few, () => new string(few).Replace("\r", "<CR>", StringComparison.Ordinal).Replace("\n", "<LF>", StringComparison.Ordinal));
        Program.Tell("sent rich: its window's text's length less its own", string.Create(CultureInfo.InvariantCulture, $"{Native.SendMessageW(to, 0xE, 0, 0) - rich.TextLength}"));
        Each("to its end", 0x115, 7, 0, () => $"{(Native.SendMessageW(to, 0xCE, 0, 0) > 20 ? "far down" : First())}");
        int* at = stackalloc int[2];
        Each("where it is scrolled to", 0x4DD, 0, (nint)at, () => at[0] == 0 && at[1] > 100 ? "down" : $"{at[0]},{at[1]}");
        (at[0], at[1]) = (0, 0);
        Each("scrolled to its start", 0x4DE, 0, (nint)at, First);
        Each("a line down", 0xB5, 1, 0, First);
        Each("a page down", 0xB5, 3, 0, () => Native.SendMessageW(to, 0xCE, 0, 0) > 1 ? "further" : First());
    }
}
