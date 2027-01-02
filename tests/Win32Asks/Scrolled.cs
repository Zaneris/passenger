using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What a panel that holds more than it shows (AutoScroll) does by the wheel, its bars, the keys and as a control in it takes them, by the system's own keys and mouse
/// (SendInput): where it stands, what of its bars shows, and the events in their order.</summary>
internal static class Scrolled
{
    private const int Apart = 700, Bar = 17;

    public static void Ask()
    {
        using Form form = new() { Text = "Scrolled", StartPosition = FormStartPosition.Manual, Location = new Point(200, 120), ClientSize = new Size(400, 330), TopMost = true };
        Panel panel = new() { Name = "panel", AutoScroll = true, BorderStyle = BorderStyle.FixedSingle, Bounds = new Rectangle(10, 10, 200, 150) };
        TextBox top = new() { Name = "top", Bounds = new Rectangle(10, 10, 100, 23) }, foot = new() { Name = "foot", Bounds = new Rectangle(10, 400, 100, 23) }, far = new() { Name = "far", Bounds = new Rectangle(400, 200, 100, 23) };
        panel.Controls.AddRange([top, foot, far]);
        Button beside = new() { Name = "beside", Text = "Beside", Bounds = new Rectangle(230, 10, 80, 25) };
        FlowLayoutPanel flow = new() { Name = "flow", AutoScroll = true, Bounds = new Rectangle(10, 180, 200, 100) };
        for (int i = 0; i < 12; i++)
        {
            flow.Controls.Add(new Button { Name = $"button{i}", Text = $"{i}", Size = new Size(70, 25) });
        }
        form.Controls.AddRange([panel, beside, flow]);
        foreach (ScrollableControl each in new ScrollableControl[] { panel, flow })
        {
            each.Scroll += (_, told) => Log.Add($"scroll:{told.ScrollOrientation}:{told.Type}:{told.OldValue}>{told.NewValue}");
            each.MouseWheel += (_, told) => Log.Add($"wheel:{told.Delta}");
        }
        form.Show();
        form.Activate();
        On(top, () => $"{Of(panel)} top {top.Top} keys {form.ActiveControl?.Name}");
        void Over(int x, int y) => Typing.MoveOver(panel.Handle, x, y);
        Rectangle inner = panel.ClientRectangle;
        Alone("the wheel down over it", () => { Over(150, 60); Typing.Turn(-120); });
        Step("thrice more", () => { Typing.Turn(-120); Typing.Turn(-120); Typing.Turn(-120); });
        Step("the wheel up", () => Typing.Turn(120));
        Step("the wheel up past its start", () => { for (int i = 0; i < 6; i++) { Typing.Turn(120); } });
        Alone("a press on the arrow down of its bar", ByHand(() => { Over(inner.Right + 8, inner.Bottom - 8); Press(); }));
        Alone("a press below its thumb", ByHand(() => { Over(inner.Right + 8, inner.Bottom - Bar - 6); Press(); }));
        Alone("its thumb dragged", ByHand(() => { Over(inner.Right + 8, 60); Typing.Button(LeftDown); Over(inner.Right + 8, 75); Typing.Button(LeftUp); }));
        Alone("a press on the arrow to the right", ByHand(() => { Over(inner.Right - 8, inner.Bottom + 8); Press(); }));
        Step("back to its start by the program", () => panel.AutoScrollPosition = Point.Empty);
        Step("Tab to the one at its foot", Tab);
        Step("Tab to the one far to the right", Tab);
        Step("Tab with Shift, twice", () => { Typing.Key(Tab, Shift); Typing.Key(Tab, Shift); });
        Step("a control shown by the program", () => panel.ScrollControlIntoView(far));
        Alone("a press on the panel itself", () => { Over(150, 60); Press(); });
        Step("PageDown and End on it", PageDown, End);
        Step("what holds it made wide and high", () => panel.Size = new Size(380, 160));
        Step("its last ones taken out", () => { panel.Controls.Remove(foot); panel.Controls.Remove(far); });
        flow.Controls[0].Focus();
        On(flow.Controls[0], () => $"{Of(flow)} first at {flow.Controls[0].Location} keys {form.ActiveControl?.Name}");
        Step("Down five times", Down, Down, Down, Down, Down);
        Step("Tab four times", Tab, Tab, Tab, Tab);
        Alone("the wheel over a button in it", () => { Typing.MoveOver(flow.Handle, 100, 50); Typing.Turn(-120); });
        Step("made narrow", () => flow.Width = 110);
    }

    private static string Of(ScrollableControl holder) => $"at {-holder.AutoScrollPosition.X},{-holder.AutoScrollPosition.Y} shows {holder.ClientSize.Width}x{holder.ClientSize.Height} of {holder.DisplayRectangle.Width}x{holder.DisplayRectangle.Height} bars {(holder.HorizontalScroll.Visible ? "across" : "")}{(holder.VerticalScroll.Visible ? "down" : "")}";

    /// <summary>A bar waits by itself for the button to come up, so the hand is another thread.</summary>
    private static Action ByHand(Action does) => () => Clicks.Hand(does);

    private static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }
}
