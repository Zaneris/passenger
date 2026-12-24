using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>A Windows Forms app (tests/FormsApp) in windows of the system it runs on, where that is not Windows: they open where it
/// says, take the mouse and the keys, and move, size and close as the system has it, the app hearing of each as on Windows.
/// Once on a platform that shows nothing, on every system, and on Linux in an X server's own windows with its own input.</summary>
[Collection(Beside.Name)]
public sealed class FormsWindowsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_windows_forms_app_runs_in_windows_of_the_system(bool seen)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own windows");
        Assert.SkipWhen(seen && !OperatingSystem.IsLinux(), "An X server's windows are Linux's");
        await using FormsAppRun? started = await FormsAppRun.StartAsync(seen);
        Assert.SkipWhen(started is null, "Xvfb is not installed, so no X server draws to memory here");
        FormsAppRun app = started;
        IHands hands = app.Hands;
        Dictionary<string, SKRectI> parts = [];
        await Flow.StepAsync("a form opens as a window of its title, where it says it is", async () =>
        {
            SKRectI form = FormsAppRun.Place(await app.SaysAsync("form at "));
            foreach (string part in new[] { "button", "other", "surface", "menu" })
            {
                parts[part] = FormsAppRun.Place(await app.SaysAsync($"{part} at "));
            }
            await app.SaysAsync("there");
            IReadOnlyList<SystemWindow> windows = [];
            await UntilAsync(async () => (windows = await hands.WindowsAsync()).Any(window => window.Title == "Forms app" && window.Place == form),
                () => $"the form says it is at {form}, the windows are {string.Join(", ", windows)}");
        });
        await Flow.StepAsync("a press reaches the control under the mouse, which it entered first", async () =>
        {
            SKRectI button = parts["button"];
            await hands.MoveAsync(button.MidX, button.MidY);
            await app.SaysAsync("button enter");
            await PressAsync(hands, button.MidX, button.MidY);
            await app.SaysAsync("button click");
            SKRectI other = parts["other"];
            await PressAsync(hands, other.MidX, other.MidY);
            await app.SaysAsync("other enter");
            await app.SaysAsync("button leave");
            await app.SaysAsync("other click");
        });
        await Flow.StepAsync("a control that draws itself hears each press, turn and move at its own points", async () =>
        {
            SKRectI surface = parts["surface"];
            (int x, int y) = (surface.Left + 41, surface.Top + 31);
            List<string> since = [];
            await hands.ButtonAsync("Left", down: true, x, y);
            string at = (await app.SaysAsync("surface down Left ", since))["surface down Left ".Length..];
            Assert.False(since.Contains("button enter"), "a button the mouse has left hears that it is over it again");
            await hands.MoveAsync(x + 600, y + 500);
            Assert.StartsWith("surface move Left 6", await app.SaysAsync("surface move Left 6"));
            await hands.ButtonAsync("Left", down: false, x, y);
            await app.SaysAsync("surface up Left");
            Assert.True(at is "40,30 1" or "41,31 1", $"pressed at 41,31 of the surface it hears {at}");
            await hands.ButtonAsync("Right", down: true, x, y);
            await hands.ButtonAsync("Right", down: false, x, y);
            await app.SaysAsync("surface down Right");
            await hands.TurnAsync(-1, x, y);
            await app.SaysAsync("surface wheel -120");
        });
        await Flow.StepAsync("the keys go to the control with the focus, with what they type", async () =>
        {
            await hands.KeyAsync("A", "a");
            await app.SaysAsync("surface key A");
            await app.SaysAsync("surface char 61");
            await hands.KeyAsync("A", "A", shift: true);
            await app.SaysAsync("surface key A, Shift");
            await app.SaysAsync("surface char 41");
            await hands.KeyAsync("C", "-", control: true);
            await app.SaysAsync("surface key C, Control");
            await app.SaysAsync("surface char 3");
        });
        await Flow.StepAsync("a menu drops down, and a press on its item chooses it", async () =>
        {
            SKRectI menu = parts["menu"];
            await PressAsync(hands, menu.Left + 20, menu.MidY);
            string down = await app.SaysAsync("menu down ");
            SKRectI item = FormsAppRun.Place(down[down.IndexOf("item", StringComparison.Ordinal)..]);
            await PressOnceOverAsync(app, item, "menu over open");
            await app.SaysAsync("menu open");
        });
        await Flow.StepAsync("the system sizes the window and the form is as large, never under its least", async () =>
        {
            await hands.SizeAsync("Forms app", 420, 330);
            await app.SaysAsync("form size 420,330 Normal");
            await app.AskAsync("size 380 300");
            await app.SaysAsync("sized 380,300");
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Forms app" && window.Place.Size == new SKSizeI(380, 300)), "the window is not the size the form was given");
            await app.AskAsync("title Renamed");
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Renamed"), "the window keeps the form's old title");
        });
        if (hands.HasManager)
        {
            await Flow.StepAsync("a window made small or large by the system or the app is so to both", async () =>
            {
                await hands.StateAsync("Renamed", "Minimized");
                await UntilAsync(async () =>
                {
                    await app.AskAsync("where");
                    return (await app.SaysAsync("form at ")).Contains("Minimized", StringComparison.Ordinal);
                }, "the form is not small, which its window is");
                await app.AskAsync("state Normal");
                await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window is { Title: "Renamed", State: "Normal" }), "the window stays small, which the form is not");
            });
        }
        await Flow.StepAsync("a dialog stands over its form, which takes nothing until it is answered", async () =>
        {
            app.Said();
            await app.AskAsync("dialog");
            SKRectI yes = FormsAppRun.Place(await app.SaysAsync("dialog shown yes at "));
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Asking"), "the dialog has no window");
            await PressAsync(hands, parts["other"].Right - 4, parts["other"].Top + 3);
            await PressOnceOverAsync(app, yes, "dialog over yes");
            await app.SaysAsync("dialog yes");
            await app.SaysAsync("dialog said Yes");
            Assert.DoesNotContain("other click", app.Said());
        });
        await Flow.StepAsync("a dialog that opens as another closes has the keys, not the form both stand over", async () =>
        {
            await app.AskAsync("dialogs");
            await PressOnceOverAsync(app, FormsAppRun.Place(await app.SaysAsync("dialog shown yes at ")), "dialog over yes");
            await app.SaysAsync("dialogs said Yes");
            await app.SaysAsync("next shown yes at ");
            // The first one's window has the same title: it is the second that hears of the mouse, still where both have their yes.
            await app.SaysAsync("next over yes");
            await hands.KeyAsync("Y", "y");
            await app.SaysAsync("next yes");
            await app.SaysAsync("dialogs said Yes");
        });
        await Flow.StepAsync("a window that opens under a mouse at rest knows it is there, with no move of it", async () =>
        {
            // The mouse is still where the dialog's yes was, and is again.
            await app.AskAsync("dialog");
            SKRectI yes = FormsAppRun.Place(await app.SaysAsync("dialog shown yes at "));
            await app.SaysAsync("dialog over yes");
            await PressAsync(hands, yes.MidX, yes.MidY);
            await app.SaysAsync("dialog said Yes");
        });
        await Flow.StepAsync("a message box waits for the person, and answers with the button they press or whose letter they type", async () =>
        {
            // Where Windows has its first button in a box with an icon and two more (tests/Win32Asks' boxes).
            const int YesX = 27 + 37, YesY = 88 + 11;
            SystemWindow? box = null;
            app.Said();
            await app.AskAsync("box");
            await UntilAsync(async () => (box = (await hands.WindowsAsync()).FirstOrDefault(window => window.Title == "Keep")) is not null, "the box has no window");
            Assert.True(box!.Place.Size == new SKSizeI(284, 120) && !app.Said().Any(line => line.StartsWith("box said", StringComparison.Ordinal)), $"the box is {box.Place}, or was answered by nobody");
            (int x, int y) = (box.Place.Left + YesX, box.Place.Top + YesY);
            await hands.MoveAsync(x, y);
            await UntilAsync(async () =>
            {
                await app.AskAsync("mouse");
                return await app.SaysAsync("mouse at ") == $"mouse at {x},{y}";
            }, "the app doesn't hear of the mouse while its box is up");
            await PressAsync(hands, x, y);
            await app.SaysAsync("box said Yes");
            await UntilAsync(async () => (await hands.WindowsAsync()).All(window => window.Title != "Keep"), "the box stays once it is answered");
            await app.AskAsync("box");
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Keep"), "a second box has no window");
            await hands.KeyAsync("N", "n");
            await app.SaysAsync("box said No");
        });
        await Flow.StepAsync("timers run and an await comes back on the form's thread", async () =>
        {
            await app.AskAsync("await");
            Assert.Equal("awaited on its thread True", await app.SaysAsync("awaited "));
            await app.AskAsync("ticks");
            Assert.NotEqual("ticks 0", await app.SaysAsync("ticks "));
        });
        await Flow.StepAsync("a second thread has a form of its own, which stays once the first is closed by the system and Main has ended", async () =>
        {
            await app.AskAsync("thread");
            SKRectI yes = FormsAppRun.Place(await app.SaysAsync("second shown yes at "));
            await hands.CloseAsync("Renamed");
            await app.SaysAsync("form closed UserClosing");
            await app.SaysAsync("Main ends");
            await UntilAsync(async () => (await hands.WindowsAsync()) is [{ Title: "Second" }], "the second thread's window is not the one left");
            await PressOnceOverAsync(app, yes, "second over yes");
            await app.SaysAsync("second yes");
            await app.SaysAsync("second ends");
            Assert.Equal(0, await app.EndsAsync());
        });
    }

    private static async Task PressAsync(IHands hands, int x, int y)
    {
        await hands.ButtonAsync("Left", down: true, x, y);
        await hands.ButtonAsync("Left", down: false, x, y);
    }

    /// <summary>Main only starts a thread and ends, and the thread's form comes long after: as with a splash screen, or a program whose
    /// forms each have a thread.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_form_a_thread_opens_once_main_has_ended_is_shown_and_used(bool seen)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own windows");
        Assert.SkipWhen(seen && !OperatingSystem.IsLinux(), "An X server's windows are Linux's");
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen, "late");
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("Main ends");
        SKRectI yes = FormsAppRun.Place(await app.SaysAsync("late shown yes at "));
        await PressOnceOverAsync(app, yes, "late over yes");
        await app.SaysAsync("late yes");
        await app.SaysAsync("late ends");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>Windows Forms tells the system's windows of each change of its colors, by functions an app calls for nothing else.</summary>
    [Fact]
    public async Task An_app_that_sets_its_color_mode_goes_on_in_each_of_them()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows answers its own functions");
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen: false, "modes");
        await app!.SaysAsync("Classic goes on, light");
        await app.SaysAsync("System goes on");
        await app.SaysAsync("Dark goes on, dark");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>A press as a person makes one on what has just come up: once the mouse is over it and it shows that.</summary>
    private static async Task PressOnceOverAsync(FormsAppRun app, SKRectI part, string says)
    {
        await app.Hands.MoveAsync(part.MidX, part.MidY);
        await app.SaysAsync(says);
        await PressAsync(app.Hands, part.MidX, part.MidY);
    }

    private static Task UntilAsync(Func<Task<bool>> holds, string consequence) => UntilAsync(holds, () => consequence);

    private static async Task UntilAsync(Func<Task<bool>> holds, Func<string> consequence)
    {
        if (!await Waiting.UntilAsync(holds, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken))
        {
            Assert.Fail(consequence());
        }
    }
}
