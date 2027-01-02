using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>Windows inside an app's window (IsMdiContainer), which no system draws: used by the mouse and the keys on an app's title bars, over the
/// off-screen platform and on Linux in an X server's windows. What Windows tells of them is Win32AnswersTests' to hold.</summary>
[Collection(Beside.Name)]
public sealed class FormsInsideTests
{
    /// <summary>How far down a title bar's middle is, and how far from its right end the button that closes is.</summary>
    private const int Down = 14, ToClose = 26;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Windows_inside_an_apps_window_go_by_the_mouse_and_the_keys(bool seen)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own windows");
        Assert.SkipWhen(seen && !OperatingSystem.IsLinux(), "An X server's windows are Linux's");
        await using FormsAppRun? started = await FormsAppRun.StartAsync(seen, "inside");
        Assert.SkipWhen(started is null, "Xvfb is not installed, so no X server draws to memory here");
        FormsAppRun app = started;
        IHands hands = app.Hands;
        Dictionary<string, SKRectI> at = [];
        await Flow.StepAsync("each opens where it is told to, the last one active", async () =>
        {
            foreach (string each in new[] { "one", "two", "three" })
            {
                await app.SaysAsync($"active {each}");
                at[each] = await StandsAsync(each, "Normal");
            }
            await app.SaysAsync("inside there");
        });
        await Flow.StepAsync("a press on the title of one behind has it active, and what is typed is in it", async () =>
        {
            await PressTitleAsync("one");
            await app.SaysAsync("active one");
            await hands.KeyAsync("A", "a");
            await app.SaysAsync("one-box says [a]");
        });
        await Flow.StepAsync("a title dragged moves its window, and a corner sizes it", async () =>
        {
            // Taken elsewhere than it was pressed a moment ago, which would be a double click's second.
            const int Across = 60, Lower = 40, Steps = 2, Grip = 3, Aside = 50;
            SKRectI from = at["one"];
            int x = from.MidX - Aside;
            await DragAsync(x, from.Top + Down, x + Across, from.Top + Down + Lower, Steps);
            await UntilStandsAsync("one", SKRectI.Create(from.Left + Across, from.Top + Lower, from.Width, from.Height));
            from = at["one"];
            await DragAsync(from.Right - Grip, from.Bottom - Grip, from.Right - Grip + Across, from.Bottom - Grip + Lower, Steps);
            await UntilStandsAsync("one", SKRectI.Create(from.Left, from.Top, from.Width + Across, from.Height + Lower));
        });
        await Flow.StepAsync("Control+F6 goes on to the next", async () =>
        {
            await hands.KeyAsync("F6", "-", control: true);
            await app.SaysAsync("active three");
        });
        await Flow.StepAsync("a title pressed twice fills the window, whose title and menu are the inner one's too, and a button there puts it back", async () =>
        {
            SKRectI before = at["three"];
            await PressTitleAsync("three");
            await PressTitleAsync("three");
            await StandsAsync("three", "Maximized");
            SKRectI restores = FormsAppRun.Place(await app.SaysAsync("menu has Restore at "));
            await FormsWindowsTests.UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Inside - [three]"), "the window's title says nothing of the one that fills it");
            await FormsWindowsTests.PressAsync(hands, restores.MidX, restores.MidY);
            Assert.Equal(before, await StandsAsync("three", "Normal"));
        });
        await Flow.StepAsync("the button at a title's end closes its window, and another is active", async () =>
        {
            SKRectI three = at["three"];
            await FormsWindowsTests.PressAsync(hands, three.Right - ToClose, three.Top + Down);
            await app.SaysAsync("three closed");
            await app.SaysAsync("active two");
        });
        await Flow.StepAsync("a window's own menu opens from its icon and goes by its letters", async () =>
        {
            const int ToIcon = 16;
            await FormsWindowsTests.PressAsync(hands, at["two"].Left + ToIcon, at["two"].Top + Down);
            await hands.KeyAsync("N", "n");
            await StandsAsync("two", "Minimized");
            await app.SaysAsync("active one");
        });
        await Flow.StepAsync("an app closed with something typed in an inner window asks, and stays where that is taken back", async () =>
        {
            await hands.CloseAsync("Inside");
            await app.SaysAsync("one asks");
            await UntilThereAreAsync(2, "the question has no window");
            await hands.KeyAsync("Escape", "-");
            await app.SaysAsync("one stays");
            // The question has the app's own title: closed while it is still going, it would be taken for the app.
            await UntilThereAreAsync(1, "the question stays once it is answered");
            await hands.CloseAsync("Inside");
            await app.SaysAsync("one asks");
            await UntilThereAreAsync(2, "the second question has no window");
            await hands.KeyAsync("N", "n");
            await app.SaysAsync("one goes");
        });
        Assert.Equal(0, await app.EndsAsync());

        Task UntilThereAreAsync(int windows, string otherwise) => FormsWindowsTests.UntilAsync(async () => (await hands.WindowsAsync()).Count == windows, otherwise);

        Task PressTitleAsync(string name) => FormsWindowsTests.PressAsync(hands, at[name].MidX, at[name].Top + Down);

        async Task<SKRectI> StandsAsync(string name, string state) => FormsAppRun.Place(await app.SaysAsync($"{name} {state} at "));

        // Each step of a drag is told: the last is where it was let go.
        async Task UntilStandsAsync(string name, SKRectI place)
        {
            while (at[name] != place)
            {
                at[name] = await StandsAsync(name, "Normal");
            }
        }

        async Task DragAsync(int x, int y, int toX, int toY, int steps)
        {
            await hands.ButtonAsync("Left", down: true, x, y);
            for (int step = 1; step <= steps; step++)
            {
                await hands.MoveAsync(x + ((toX - x) * step / steps), y + ((toY - y) * step / steps));
            }
            await hands.ButtonAsync("Left", down: false, toX, toY);
        }
    }
}
