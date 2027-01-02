using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>A Windows Forms app (tests/FormsApp) in windows of the system it runs on, where that is not Windows: they open where it
/// says, take the mouse and the keys, and move, size and close as the system has it, the app hearing of each as on Windows.
/// Once on a platform that shows nothing, on every system, and on Linux in an X server's own windows with its own input.</summary>
[Collection(Beside.Name)]
[AboutMacOS]
public sealed class FormsWindowsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_windows_forms_app_runs_in_windows_of_the_system(bool seen)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own windows");
        await using FormsAppRun? started = await InWindowsAsync(seen);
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
        if (hands is UnseenHands unseen)
        {
            await Flow.StepAsync("a press on a window the person has moved while the program was busy reaches what is under it", async () =>
            {
                const int Across = 240, Down = 130;
                SKRectI window = (await hands.WindowsAsync()).Single(each => each.Title == "Forms app").Place, button = parts["button"];
                await app.AskAsync("busy");
                await app.SaysAsync("busy");
                await unseen.PlaceAsync("Forms app", window.Left + Across, window.Top + Down);
                await PressAsync(hands, button.MidX + Across, button.MidY + Down);
                await app.AskAsync("free");
                await app.SaysAsync("button click");
                await unseen.PlaceAsync("Forms app", window.Left, window.Top);
                await PressOnceOverAsync(app, parts["other"], "other enter");
                await app.SaysAsync("other click");
            });
        }
        if (hands is UnseenHands early)
        {
            await Flow.StepAsync("a window moved as soon as it has come stays there, and the next one comes where the app puts it", async () =>
            {
                const int Across = 240, Down = 130;
                async Task<SKRectI> BesideAsync()
                {
                    await app.AskAsync("beside");
                    await app.SaysAsync("beside shown");
                    return (await hands.WindowsAsync()).Single(window => window.Title == "Beside").Place;
                }
                async Task CloseAsync()
                {
                    await hands.CloseAsync("Beside");
                    await UntilAsync(async () => (await hands.WindowsAsync()).All(window => window.Title != "Beside"), "the second form stays once it is closed");
                }
                SKRectI first = await BesideAsync(), moved = SKRectI.Create(first.Left + Across, first.Top + Down, first.Width, first.Height);
                await early.PlaceAsync("Beside", moved.Left, moved.Top);
                await Waiting.ForAsync(TimeSpan.FromSeconds(1.2), "the window comes to rest", TestContext.Current.CancellationToken);
                Assert.Equal(moved, (await hands.WindowsAsync()).Single(window => window.Title == "Beside").Place);
                await CloseAsync();
                Assert.Equal(first, await BesideAsync());
                await CloseAsync();
            });
        }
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
            Assert.True(at is "40,30 1" or "41,31 1" || (IsBetweenPixels && at is "40,31 1" or "41,30 1"), $"pressed at 41,31 of the surface it hears {at}");
            await hands.ButtonAsync("Right", down: true, x, y);
            await hands.ButtonAsync("Right", down: false, x, y);
            await app.SaysAsync("surface down Right");
            await hands.TurnAsync(-1, x, y);
            await app.SaysAsync("surface wheel -120");
            if (hands is MacHands mac)
            {
                List<string> told = [];
                await mac.StrokeAsync(pixels: 10, times: 10);
                await app.SaysAsync("surface wheel 120", told);
                await app.SaysAsync("surface wheel 120", told);
                Assert.All(told.Where(each => each.StartsWith("surface wheel", StringComparison.Ordinal)), each => Assert.Equal("surface wheel 120", each));
            }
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
            if (hands is UnseenHands keys && !OperatingSystem.IsMacOS())
            {
                // AltGr, which X11 tells as the right Alt that holds nothing.
                await keys.HeldAsync("RightAlt", "-", "None");
                await hands.KeyAsync("A", "a");
                await app.SaysAsync("surface char 61");
            }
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
            await Waiting.ForAsync(TimeSpan.FromSeconds(1.5), "a window that has only just come may still be getting its frame, which is no person's sizing", TestContext.Current.CancellationToken);
            await hands.SizeAsync("Forms app", 420, 330);
            await app.SaysAsync("form resize begins");
            await app.SaysAsync("form size 420,330 Normal");
            await app.SaysAsync("form resize ends at 420,330");
            await app.AskAsync("size 380 300");
            await app.SaysAsync("sized 380,300");
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Forms app" && window.Place.Size == new SKSizeI(380, 300)), "the window is not the size the form was given");
            if (hands is UnseenHands system && OperatingSystem.IsLinux())
            {
                // With no frame in between, in which GNOME may tell of a size of its own that the app's would be lost to.
                Assert.Equal("set 380,300 asked 380,300", await system.OfDeskAsync("sized"));
            }
            await app.AskAsync("title Renamed");
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Renamed"), "the window keeps the form's old title");
        });
        await WindowStands.HoldAsync(app, "Renamed");
        if (hands.HasManager)
        {
            await Flow.StepAsync("a button is pressed in a form the person came back to, over another form of the app's now behind it", async () =>
            {
                await app.AskAsync("beside");
                await app.SaysAsync("beside shown");
                await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Beside"), "the second form has no window");
                await PressAsync(hands, parts["other"].Right - 4, parts["other"].Bottom - 4);
                await app.SaysAsync("other click");
                await PressOnceOverAsync(app, parts["button"], "button enter");
                await app.SaysAsync("button click");
                await hands.CloseAsync("Beside");
                await UntilAsync(async () => (await hands.WindowsAsync()).All(window => window.Title != "Beside"), "the second form stays once it is closed");
            });
        }
        if (hands.HasManager)
        {
            await Flow.StepAsync("a form that another owns stays over it as that one is pressed", async () =>
            {
                await app.AskAsync("over");
                await app.SaysAsync("beside shown");
                await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Beside"), "the owned form has no window");
                SKRectI beside = (await hands.WindowsAsync()).Single(window => window.Title == "Beside").Place;
                await PressAsync(hands, parts["other"].Right - 4, parts["other"].Bottom - 4);
                await app.SaysAsync("other click");
                await PressAsync(hands, beside.MidX, beside.MidY);
                await app.SaysAsync("beside pressed");
                await hands.CloseAsync("Beside");
                await UntilAsync(async () => (await hands.WindowsAsync()).All(window => window.Title != "Beside"), "the owned form stays once it is closed");
            });
        }
        if (hands is MacHands onMac)
        {
            await Flow.StepAsync("a press with Command, an app's Control, brings a form forward, with the keys", async () =>
            {
                await app.AskAsync("beside");
                await app.SaysAsync("beside shown");
                await UntilAsync(() => Task.FromResult(onMac.KeysAt() == "Beside"), () => $"the second form comes up without the keys, which are at \"{onMac.KeysAt()}\"");
                await onMac.PressWithCommandAsync(parts["other"].Right - 4, parts["other"].Bottom - 4);
                await app.SaysAsync("other click");
                await UntilAsync(() => Task.FromResult(onMac.KeysAt() == "Renamed"), () => $"the app takes its form for the one in front, and macOS has the keys at \"{onMac.KeysAt()}\"");
                await hands.CloseAsync("Beside");
                await UntilAsync(async () => (await hands.WindowsAsync()).All(window => window.Title != "Beside"), "the second form stays once it is closed");
            });
        }
        await Flow.StepAsync("a dialog stands over its form, which takes nothing until it is answered", async () =>
        {
            app.Said();
            await app.AskAsync("dialog");
            SKRectI yes = FormsAppRun.Place(await app.SaysAsync("dialog shown yes at "));
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Asking"), "the dialog has no window");
            await PressAsync(hands, parts["other"].Right - 4, parts["other"].Top + 3);
            // An X server without a window manager leaves the keys where they are: a desktop gives them to the form that is pressed.
            (hands as XHands)?.Front("Renamed");
            if (hands is UnseenHands heard)
            {
                await UntilAsync(async () => await heard.OfDeskAsync("beeps") == "1", "the form that waits for its dialog lets a press on it go by without a sound");
            }
            // It is still over the form that was pressed: what lies under the mouse there is its button.
            List<string> said = [];
            await hands.MoveAsync(yes.MidX, yes.MidY);
            await app.SaysAsync("dialog over yes", said);
            await PressAsync(hands, yes.MidX, yes.MidY);
            await app.SaysAsync("dialog yes", said);
            Assert.DoesNotContain("dialog left", said);
            await app.SaysAsync("dialog said Yes", said);
            Assert.DoesNotContain("other click", said.Concat(app.Said()));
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
                int[] told = [.. (await app.SaysAsync("mouse at "))["mouse at ".Length..].Split(',').Select(each => int.Parse(each, CultureInfo.InvariantCulture))];
                int near = IsBetweenPixels ? 1 : 0;
                return Math.Abs(told[0] - x) <= near && Math.Abs(told[1] - y) <= near;
            }, "the app doesn't hear of the mouse while its box is up");
            await PressAsync(hands, x, y);
            await app.SaysAsync("box said Yes");
            await UntilAsync(async () => (await hands.WindowsAsync()).All(window => window.Title != "Keep"), "the box stays once it is answered");
            await app.AskAsync("box");
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Keep"), "a second box has no window");
            await hands.KeyAsync("N", "n");
            await app.SaysAsync("box said No");
            // One press of a letter is one answer: the question behind it is the person's own to read. Typed ahead as the program works, it waits in the form's name, and goes with no box.
            const int Works = 600;
            await UntilAsync(async () => (await hands.WindowsAsync()).All(window => window.Title != "Keep"), "the box stays once its letter is typed");
            await app.AskAsync($"boxes {Works}");
            await app.SaysAsync("at work");
            await hands.KeyAsync("Y", "y");
            await app.SaysAsync("first said Yes");
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Second"), () => $"the second question was answered by the letter pressed for the first: {string.Join(" | ", app.Said())}");
            await hands.KeyAsync("N", "n");
            await app.SaysAsync("second said No");
        });
        await Flow.StepAsync("the space bar presses the button and ticks the box that has the keys, and Enter and Escape answer a dialog", async () =>
        {
            await app.AskAsync("readers");
            await app.SaysAsync("spoken there");
            await ShownAsync("Spoken");
            await SpaceAsync("saved");
            await hands.KeyAsync("Tab", "-");
            await hands.KeyAsync("Tab", "-");
            await SpaceAsync("loud True");
            await hands.KeyAsync("Tab", "-");
            await hands.KeyAsync("Right", "-");
            await app.SaysAsync("large True");
            await hands.CloseAsync("Spoken");
            await UntilAsync(async () => (await hands.WindowsAsync()).All(window => window.Title != "Spoken"), "the form stays once it is closed");
            foreach ((string key, string says) in new[] { ("Return", "dialog said Yes"), ("Escape", "dialog said No") })
            {
                await app.AskAsync("dialog");
                await app.SaysAsync("dialog shown");
                await ShownAsync("Asking");
                await hands.KeyAsync(key, "-");
                await app.SaysAsync(says);
            }

            Task ShownAsync(string title) => UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == title), $"\"{title}\" has no window");

            // A space bar types as well, and what it types is no key that goes up before it does.
            async Task SpaceAsync(string says)
            {
                await hands.KeyAsync("Space", "␣");
                await app.SaysAsync(says);
            }
        });
        await Flow.StepAsync("a field that suppresses letters as their keys go down holds the figures alone", async () =>
        {
            await app.AskAsync("texts");
            SKRectI figures = FormsAppRun.Place(await app.SaysAsync("figures at "));
            await app.SaysAsync("texts there");
            await UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == "Texts"), "\"Texts\" has no window");
            await PressAsync(hands, figures.MidX, figures.MidY);
            await app.SaysAsync("figures pressed, with the keys");
            foreach (string key in new[] { "A", "1", "B", "2" })
            {
                await hands.KeyAsync(hands is UnseenHands && char.IsDigit(key[0]) ? $"D{key}" : key, key.ToLowerInvariant());
            }
            await app.SaysAsync("figures holds [12]");
            await hands.CloseAsync("Texts");
            await UntilAsync(async () => (await hands.WindowsAsync()).All(window => window.Title != "Texts"), "the form stays once it is closed");
        });
        await Flow.StepAsync("an icon of the system's is saved and read again", async () =>
        {
            await app.AskAsync("icon");
            await app.SaysAsync("icon of 32 by 32");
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

    internal static async Task PressAsync(IHands hands, int x, int y)
    {
        await hands.ButtonAsync("Left", down: true, x, y);
        await hands.ButtonAsync("Left", down: false, x, y);
    }

    /// <summary>Whether a window's corner can lie between two of the app's points, which are more than one of the screen's pixels and not twice as many: what stands there is a point
    /// off, as nothing can stand on half a pixel.</summary>
    private static bool IsBetweenPixels => FormsAppRun.Scale.Value is { } scale && scale != Math.Floor(scale);

    /// <summary>The app counts as on any screen, and each window stands and is pressed where it says.</summary>
    [Fact]
    public async Task A_windows_forms_app_is_used_the_same_at_every_scale_of_a_screen()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "An X server's windows are Linux's");
        await Cases.EachAsync([1.25, 1.5, 1.75, 2], async scale =>
        {
            FormsAppRun.Scale.Value = scale;
            await A_windows_forms_app_runs_in_windows_of_the_system(seen: true);
            await new FormsInsideTests().Windows_inside_an_apps_window_go_by_the_mouse_and_the_keys(seen: true);
        });
    }

    /// <summary>Cut to a shape, by a color that stands for none, and as a picture with a see-through of its own, as splash screens and windows with round corners are.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_window_is_seen_through_where_it_is_clear_and_a_press_there_is_the_one_behinds(bool seen)
    {
        const uint Lime = 0x00FF00, Blue = 0x0000FF, Lightest = 0x60;
        (int clear, int half, int solid, int down) = (650, 730, 800, 240);
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own windows");
        await using FormsAppRun? started = await InWindowsAsync(seen);
        Assert.SkipWhen(started is null, "Xvfb is not installed, so no X server draws to memory here");
        FormsAppRun app = started;
        await app.SaysAsync("there");
        await Cases.EachAsync(["shape", "color", "picture"], async kind =>
        {
            await app.AskAsync($"through {kind}");
            await app.SaysAsync($"{kind} there");
            await UntilAsync(async () => (await app.Hands.WindowsAsync()).Any(window => window.Title == $"over {kind}"), "the window that is seen through isn't there");
            if (app.Hands is XHands hands)
            {
                (uint through, uint own) = (0, 0);
                await UntilAsync(() => Task.FromResult((through = hands.ColorAt(clear, down)) == Lime && (own = hands.ColorAt(solid, down)) == Blue), () => $"where it is clear {through:X6} is seen, and {own:X6} where it is not");
                // No compositor blends windows there: what is half clear stands on white, and not on black.
                Assert.True(kind != "picture" || hands.ColorAt(half, down) >> 16 > Lightest, $"what is half clear is seen as {hands.ColorAt(half, down):X6}");
            }
            await PressAsync(app.Hands, clear, down);
            await app.SaysAsync("behind pressed at 50,40");
            await PressAsync(app.Hands, solid, down);
            await app.SaysAsync("over pressed at 160,20");
            await app.AskAsync("through none");
            await app.SaysAsync("none there");
        });
    }

    /// <summary>Main only starts a thread and ends, and the thread's form comes long after: as with a splash screen, or a program whose
    /// forms each have a thread.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_form_a_thread_opens_once_main_has_ended_is_shown_and_used(bool seen)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own windows");
        await using FormsAppRun? app = await InWindowsAsync(seen, "late");
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("Main ends");
        SKRectI yes = FormsAppRun.Place(await app.SaysAsync("late shown yes at "));
        if (app.Hands is MacHands)
        {
            // The app says that the form is there before macOS shows it, and another program may be in front: the first press is the button's all the same, with no move before it.
            await UntilAsync(async () => (await app.Hands.WindowsAsync()).Any(window => window.Title == "Late"), "macOS shows no window of the form that came late");
            await PressAsync(app.Hands, yes.MidX, yes.MidY);
        }
        else
        {
            await PressOnceOverAsync(app, yes, "late over yes");
        }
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

    /// <summary>One that Windows Forms calls fails as Windows' own would, one that the program declares itself throws, as a member of .NET's does that it refuses here;
    /// each is told of once, with the program's own method that led there.</summary>
    [Fact]
    public async Task A_windows_function_nobody_answers_is_named_once_with_who_called_it_and_the_program_goes_on()
    {
        const string NotImplemented = "80004001";
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows answers its own functions");
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen: false, "unanswered");
        Assert.Contains(NotImplemented, await app!.SaysAsync("asked, "), StringComparison.Ordinal);
        await app.SaysAsync("goes on");
        IReadOnlyList<string> told = await app.ErrorsAsync();
        Assert.True(told.Count == 3, $"each function is not told of once: {string.Join('\n', told)}");
        foreach ((string line, string function, string caller) in new[] { (told[0], "PassengerAnswersNoSuchFunction", "FormsApp.Program.Swallows"), (told[1], "System.Console.Title", "FormsApp.Program.Swallows"), (told[2], "HitTestThemeBackground", "FormsApp.Program.Asks") })
        {
            Assert.True(line.Contains(function, StringComparison.Ordinal) && line.Contains(caller, StringComparison.Ordinal), $"{function} or who called it isn't named: {line}");
        }
    }

    /// <summary>Most programs that send keys mean another program's window, which nothing here gives them: theirs goes on all the same, and nothing comes to its own later.</summary>
    [Fact]
    public async Task A_program_that_types_with_none_of_its_windows_in_front_goes_on_and_its_author_is_told_once()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows would type into whatever window is in front");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, "types"))!;
        await app.SaysAsync("typed a");
        Assert.EndsWith("goes on with a", await app.SaysAsync("goes on with"), StringComparison.Ordinal);
        Assert.Contains("SendKeys", Assert.Single(await app.ErrorsAsync()), StringComparison.Ordinal);
    }

    /// <summary>A program hears here of the keys pressed in its own windows alone: its author is to know, once, though it may ask a hundred times a second.</summary>
    [Fact]
    public async Task A_program_that_asks_which_keys_are_held_while_another_is_in_front_is_told_once_that_it_hears_of_its_own_alone()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows tells every program of every key");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        await app.AskAsync("held Shift");
        await app.SaysAsync("held False");
        UnseenHands hands = (UnseenHands)app.Hands;
        await UntilAsync(async () => (await hands.OfDeskAsync("windows")).Contains($";{true};", StringComparison.Ordinal), "the form never comes to the front, so nothing is in front of it");
        // The desktop may tell of the form's own coming to the front only after another's: then it is in front once more, and is asked anew.
        await UntilAsync(async () =>
        {
            await AskElsewhereAsync();
            return app.ErrorsNow.Count > 0;
        }, "a program that asks which keys are held behind another's window is never told what it hears of");
        await AskElsewhereAsync();
        await app.AskAsync("close");
        string told = Assert.Single(await app.ErrorsAsync());
        Assert.True(told.Contains("GetAsyncKeyState", StringComparison.Ordinal) && told.Contains("FormsApp.ByHand.IsHeld", StringComparison.Ordinal), $"what it asked or where isn't named: {told}");

        async Task AskElsewhereAsync()
        {
            Assert.Equal("done", await hands.OfDeskAsync("away"));
            await app.AskAsync("held Shift");
            await app.SaysAsync("held False");
        }
    }

    /// <summary>Windows Forms' own code finds what an app names by a path written for Windows: pictures, icons, text, and My.Computer's files.</summary>
    [Fact]
    public async Task What_windows_forms_itself_opens_is_found_by_a_path_written_for_windows()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "This would write on the machine's own drive");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home: PathNames.Canonical(TestFolders.Create("forms-paths-")), ["paths"]))!;
        foreach (string told in new[] { "a bitmap: 7", "a picture: 5", "an icon: True", "a picture box: 7", "rich text: kept", @"My.Computer: C:\Pictures\", "beside: True True True", "app data: True True" })
        {
            await app.SaysAsync(told);
        }
        await app.SaysAsync("paths end");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>A form that comes to a screen of another scale is drawn anew in that screen's own pixels, and not its picture enlarged or made smaller: it is, byte for byte, the
    /// one that the app draws there when it is told to draw all of it.</summary>
    [Fact]
    public async Task A_form_is_drawn_anew_on_each_screen_of_another_scale_it_goes_to()
    {
        const int Wide = 300, Whole = 100;
        int[] scales = [125, 150, 175, 200];
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own windows");
        string folder = PathNames.Canonical(TestFolders.Create("forms-scales-"));
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        Dictionary<int, byte[]> drawn = [];
        foreach (int percent in scales.Prepend(Whole))
        {
            await ToAsync(percent);
            await app.AskAsync("paint");
            await app.SaysAsync("painted");
            // Shown once the app has gone on after drawing it.
            await app.AskAsync("where");
            await app.SaysAsync("there");
            drawn[percent] = await PictureAsync(percent);
        }
        Assert.Equal(drawn.Count, drawn.Values.Select(Convert.ToBase64String).Distinct().Count());
        // One drawn small and enlarged is four times the same, or smoothed, which leaves no more than half of any edge.
        Assert.False(IsDoubled(drawn[200], Wide * 2), "at 200 % each pixel is only four times the one of 100 %");
        (int hardest, int before) = (Hardest(drawn[200], Wide * 2), Hardest(drawn[Whole], Wide));
        Assert.True(hardest * 4 > before * 3, $"at 200 % the hardest edge is {hardest}, and {before} at 100 %");
        // From the largest down, from one to the next but one, and to the first again.
        foreach (int percent in new[] { 150, 125, 200, Whole, 175, 125, 150, Whole, 200, 175 })
        {
            await ToAsync(percent);
            await UntilAsync(async () => (await PictureAsync(percent)).AsSpan().SequenceEqual(drawn[percent]), $"at {percent} % the form is another than the app draws there");
        }
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());

        Task ToAsync(int percent) => ((UnseenHands)app.Hands).OfDeskAsync($"scale Forms_app {percent}");

        static bool IsDoubled(byte[] picture, int wide)
        {
            ReadOnlySpan<int> pixels = MemoryMarshal.Cast<byte, int>(picture);
            for (int at = 0; at + 1 < pixels.Length; at += at % wide + 2 >= wide ? wide + 2 : 2)
            {
                if (pixels[at] != pixels[at + 1])
                {
                    return false;
                }
            }
            return true;
        }

        // The most that one pixel's green differs from its neighbor's.
        static int Hardest(byte[] picture, int wide) => Enumerable.Range(1, picture.Length / 4 - 1).Where(at => at % wide != 0).Max(at => Math.Abs(picture[at * 4 + 1] - picture[(at - 1) * 4 + 1]));

        // By its pixels: a file could say the same ones otherwise.
        async Task<byte[]> PictureAsync(int percent)
        {
            string file = Path.Combine(folder, $"at-{percent}.png");
            await ((UnseenHands)app.Hands).OfDeskAsync($"picture Forms_app {file}");
            using SKBitmap picture = SKBitmap.Decode(file);
            Assert.True(picture.Width == Wide * percent / Whole, $"at {percent} % the window has {picture.Width} pixels across");
            return picture.Bytes;
        }
    }

    /// <summary>The system's dialogs for a color and a font, which are the program's own windows here: chosen in by the keys, applied, refused and left.</summary>
    [Fact]
    public async Task A_person_chooses_a_color_and_a_font()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own windows");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        IHands hands = app.Hands;
        await app.SaysAsync("there");
        await Flow.StepAsync("a color gone to by the arrows is the program's once Enter is pressed", async () =>
        {
            await AskedAsync("color small");
            await KeysAsync("Right");
            // The second of those always there.
            Assert.Equal("color said OK 255,255,128 and keeps 112233", await EndsAsync("Enter", "color said "));
        });
        await Flow.StepAsync("a color is typed, a letter goes to its box, and one left is the one there was", async () =>
        {
            await AskedAsync("color full");
            await hands.KeyAsync("R", "r");
            await hands.KeyAsync("D1", "1");
            await hands.KeyAsync("D0", "0");
            Assert.Equal("color said OK 10,100,50 and keeps 112233", await EndsAsync("Enter", "color said "));
            await AskedAsync("color full");
            await hands.KeyAsync("R", "r");
            await hands.KeyAsync("D1", "1");
            Assert.Equal("color said Cancel 200,100,50 and keeps 112233", await EndsAsync("Escape", "color said "));
        });
        await Flow.StepAsync("a style chosen by the arrows is applied while the dialog is up, and the font's once it is agreed to", async () =>
        {
            await AskedAsync("font 0 0");
            await KeysAsync("Tab", "Down");
            await UntilAsync(async () => await ChosenIn("Font", new SKRectI(216, 71, 340, 83)) > 1000, "the arrow chose no second style");
            Assert.True(await ChosenIn("Font", new SKRectI(14, 54, 180, 174)) > 1000, "the list of fonts is gone from the dialog once the keys left it");
            // The boxes to tick take no letters, so there one goes to the button it marks.
            await KeysAsync("Tab", "Tab");
            await hands.KeyAsync("A", "a");
            Assert.StartsWith("font applied Arial 12 Italic", await app.SaysAsync("font applied "), StringComparison.Ordinal);
            await ((UnseenHands)hands).HeldAsync("Tab", "-", "Shift");
            await KeysAsync("Down");
            Assert.StartsWith("font said OK Arial 14 Italic", await EndsAsync("Enter", "font said "), StringComparison.Ordinal);
        });
        await Flow.StepAsync("a size past the program's most is refused in a box, the dialog staying up", async () =>
        {
            await AskedAsync("font 8 20");
            await KeysAsync("Tab", "Tab");
            await hands.KeyAsync("D9", "9");
            await hands.KeyAsync("D9", "9");
            await KeysAsync("Enter");
            await UntilAsync(async () => (await hands.WindowsAsync()).Count == 3, "nothing is said of a size no font may have here");
            await KeysAsync("Enter");
            await UntilAsync(async () => (await hands.WindowsAsync()).Count == 2, "the dialog is gone with the box that refused its size");
            await hands.KeyAsync("D9", "9");
            Assert.StartsWith("font said OK Arial 9 Regular", await EndsAsync("Enter", "font said "), StringComparison.Ordinal);
        });

        async Task AskedAsync(string line)
        {
            await app.AskAsync(line);
            await UntilAsync(async () => (await hands.WindowsAsync()).Count == 2, $"\"{line}\" has no window");
        }

        // How many pixels of a part of a dialog are drawn as chosen.
        async Task<int> ChosenIn(string title, SKRectI part)
        {
            string file = Path.Combine(TestFolders.Create("forms-chosen-"), "dialog.png");
            await ((UnseenHands)hands).OfDeskAsync($"picture {title} {file}");
            using SKBitmap drawn = SKBitmap.Decode(file);
            return Enumerable.Range(part.Top, part.Height).Sum(y => Enumerable.Range(part.Left, part.Width).Count(x => drawn.GetPixel(x, y) is { Red: < 20, Green: > 100 and < 140, Blue: > 200 }));
        }

        async Task KeysAsync(params string[] keys)
        {
            foreach (string key in keys)
            {
                await hands.KeyAsync(key, "-");
            }
        }

        async Task<string> EndsAsync(string key, string says)
        {
            await KeysAsync(key);
            return await app.SaysAsync(says);
        }
    }

    /// <summary>A Mac's menu bar and Dock take it from there; what an X server's desktop goes by is HotkeyTests'.</summary>
    [Fact]
    public async Task The_desktop_is_told_the_apps_own_name_and_not_that_of_what_runs_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows names it itself");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        Assert.Equal("FormsApp", await ((UnseenHands)app.Hands).OfDeskAsync("called"));
    }

    /// <summary>What other programs show isn't in it: round the app's own windows it is black, which is said.</summary>
    [Fact]
    public async Task A_picture_of_the_screen_has_the_apps_own_windows_where_they_stand()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the whole screen");
        string home = PathNames.Canonical(TestFolders.Create("forms-screen-")), screen = Path.Combine(home, "screen.png"), form = Path.Combine(home, "form.png");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home, []))!;
        SKRectI place = FormsAppRun.Place(await app.SaysAsync("form at "));
        await app.SaysAsync("there");
        await app.AskAsync($"picture {form}");
        // Of the whole window, its frame too, as Windows draws it.
        SKRectI whole = FormsAppRun.Place(await app.SaysAsync("pictured at "));
        await app.AskAsync($"screen {screen}");
        await app.SaysAsync("screen taken");
        await app.AskAsync("close");
        Assert.Single(await app.ErrorsAsync());
        using SKBitmap taken = SKBitmap.Decode(screen), own = SKBitmap.Decode(form);
        foreach ((int x, int y) in new[] { (12, own.Height - 5), (own.Width / 4, own.Height * 3 / 5), (own.Width / 2, own.Height * 4 / 5) })
        {
            Assert.Equal(own.GetPixel(x, y), taken.GetPixel(whole.Left + x, whole.Top + y));
        }
        Assert.Equal(SKColors.Black, taken.GetPixel(place.Left - 20, place.Top + 5));
    }

    /// <summary>A date box's calendar comes up in a window of its own, over the program's and without taking the front from it; a day is chosen in it by the mouse
    /// and by the keys, none past the program's last. Tabs, a slider and a number box beside it take the same hands.</summary>
    [Fact]
    public async Task A_person_chooses_a_date_a_tab_and_a_number()
    {
        const int Week = 15, Column = 31;
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows opens its own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("days");
        Dictionary<string, SKRectI> at = [];
        foreach (string each in new[] { "date", "tabs", "slider", "number", "beside" })
        {
            at[each] = FormsAppRun.Place(await app.SaysAsync($"{each} at "));
        }
        await app.SaysAsync("days there");
        SKRectI date = at["date"];
        await Flow.StepAsync("a press on the arrow opens the calendar, and a day pressed in it is chosen as it closes", async () =>
        {
            await PressAsync(hands, date.Right - 10, date.MidY);
            await app.SaysAsync("date opens");
            await PressAsync(hands, date.Left + (3 * Column) + 20, date.Bottom + 50 + (3 * Week));
            await app.SaysAsync("date is 2024-02-");
            await app.SaysAsync("date closes");
        });
        await Flow.StepAsync("a press beside the open calendar closes it and presses nothing else, and the next one does", async () =>
        {
            await PressAsync(hands, date.Right - 10, date.MidY);
            await app.SaysAsync("date opens");
            await PressAsync(hands, at["beside"].MidX, at["beside"].MidY);
            List<string> before = [];
            await app.SaysAsync("date closes", before);
            await PressAsync(hands, at["beside"].MidX, at["beside"].MidY);
            await app.SaysAsync("beside pressed", before);
            Assert.DoesNotContain("days behind", before);
        });
        await Flow.StepAsync("the keys go through the open calendar and no further than the last day", async () =>
        {
            await PressAsync(hands, date.Left + 15, date.MidY);
            await hands.HeldAsync("F4", "-", "None");
            await app.SaysAsync("date opens");
            await hands.HeldAsync("PageDown", "-", "None");
            await app.SaysAsync("date is 2024-03-10");
            await hands.HeldAsync("PageDown", "-", "None");
            await hands.HeldAsync("Up", "-", "None");
            await app.SaysAsync("date is 2024-03-03");
            await hands.HeldAsync("Escape", "-", "None");
            await app.SaysAsync("date is 2024-02-");
            await app.SaysAsync("date closes");
            await hands.HeldAsync("Down", "-", "Alt");
            await app.SaysAsync("date opens");
            await hands.HeldAsync("Up", "-", "Alt");
            await app.SaysAsync("date closes");
        });
        await Flow.StepAsync("a tab, a slider and a number box go by a press and a key", async () =>
        {
            await PressAsync(hands, at["tabs"].Left + 50, at["tabs"].Top + 10);
            await app.SaysAsync("tab Two");
            await hands.HeldAsync("Right", "-", "None");
            await app.SaysAsync("tab Three");
            await PressAsync(hands, at["slider"].MidX, at["slider"].Top + 15);
            await hands.HeldAsync("Home", "-", "None");
            await app.SaysAsync("slider at 0");
            await PressAsync(hands, at["number"].Right - 8, at["number"].Top + 6);
            await app.SaysAsync("number is 8");
        });
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>A form that opens as the one before it has only just come keeps the front: the system's word that the first is there comes when the program has gone on already.</summary>
    [Fact]
    public async Task A_form_opened_over_one_that_has_just_come_stays_in_front()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows tells of its windows as it shows them");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        Task<string> late = ((UnseenHands)app.Hands).OfDeskAsync("late Forms_app");
        await app.AskAsync("choices");
        List<string> said = [];
        await app.SaysAsync("choices there", said);
        Assert.Equal("done", await late);
        await Waiting.ForAsync(TimeSpan.FromSeconds(1.5), "the word is asked for again after a second", TestContext.Current.CancellationToken);
        await app.AskAsync("where");
        await app.SaysAsync("form at ", said);
        Assert.DoesNotContain("choices behind", said);
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>A combo box's list comes up in a window of its own, over the program's and without taking the front from it; a row is chosen in it by the mouse and
    /// by the keys, and a press beside it is nobody's.</summary>
    [Fact]
    public async Task A_person_chooses_in_combo_boxes_and_lists()
    {
        const int Row = 15;
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows opens its own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("choices");
        Dictionary<string, SKRectI> at = [];
        foreach (string each in new[] { "kind", "fruit", "list", "other" })
        {
            at[each] = FormsAppRun.Place(await app.SaysAsync($"{each} at "));
        }
        await app.SaysAsync("choices there");
        await Flow.StepAsync("a press opens the list, and a row pressed in it is chosen as it closes", async () =>
        {
            await PressAsync(hands, at["kind"].MidX, at["kind"].MidY);
            await app.SaysAsync("kind opens");
            await PressAsync(hands, at["kind"].MidX, at["kind"].Bottom + (2 * Row) + 8);
            await app.SaysAsync("kind is taken as 2");
            await app.SaysAsync("kind closes");
            await app.SaysAsync("kind is [Frozen]");
        });
        await Flow.StepAsync("a press beside the open list closes it and presses nothing else, and the next one does", async () =>
        {
            await PressAsync(hands, at["kind"].MidX, at["kind"].MidY);
            await app.SaysAsync("kind opens");
            await PressAsync(hands, at["other"].MidX, at["other"].MidY);
            List<string> before = [];
            await app.SaysAsync("kind closes", before);
            await PressAsync(hands, at["other"].MidX, at["other"].MidY);
            await app.SaysAsync("other pressed", before);
            Assert.DoesNotContain("choices behind", before);
        });
        await Flow.StepAsync("the keys open the list, go through it and take a row, and what is typed finds one", async () =>
        {
            await PressAsync(hands, at["fruit"].Left + 20, at["fruit"].MidY);
            await hands.HeldAsync("F4", "-", "None");
            await app.SaysAsync("fruit opens");
            await hands.HeldAsync("Down", "-", "None");
            await app.SaysAsync("fruit is [Fresh]");
            await hands.HeldAsync("Down", "-", "None");
            await app.SaysAsync("fruit is [Dried]");
            await hands.HeldAsync("Enter", "-", "None");
            await app.SaysAsync("fruit closes");
            await hands.HeldAsync("C", "c", "None");
            await app.SaysAsync("fruit says [c]");
            await hands.HeldAsync("Down", "-", "None");
            await app.SaysAsync("fruit is [Cooked]");
        });
        await Flow.StepAsync("several rows of a list are chosen by the keys and the mouse with Shift", async () =>
        {
            await PressAsync(hands, at["list"].Left + 30, at["list"].Top + Row + 8);
            await app.SaysAsync("list has 1");
            await hands.HeldAsync("Down", "-", "Shift");
            await app.SaysAsync("list has 1,2");
            await hands.HeldAsync("End", "-", "None");
            await app.SaysAsync("list has 11");
        });
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>A list is sorted by its headings and opened by a double click, a tree's label is written in its place, and a grid's cell takes what is typed.</summary>
    [Fact]
    public async Task A_person_goes_through_lists_trees_and_grids()
    {
        const int Row = 19, Heading = 26;
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has its own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("tables");
        Dictionary<string, SKRectI> at = [];
        foreach (string each in new[] { "list", "tree", "grid", "few", "note" })
        {
            at[each] = FormsAppRun.Place(await app.SaysAsync($"{each} at "));
        }
        // Two side by side, each of the size the program gives it, as Windows says of the same.
        await app.SaysAsync("tiles 0,2,156,42 160,2,156,42 0,46,156,42");
        await app.SaysAsync("icon hit [a] and beside it []");
        await app.SaysAsync("tables there");
        await Flow.StepAsync("the wheel over what lists or holds rich text is its own, also where nothing is to be scrolled, and not the form's as well", async () =>
        {
            const int Beside = 5;
            string[] own = ["list", "tree", "few", "note"];
            foreach (string each in own)
            {
                await hands.TurnAsync(-1, at[each].MidX, at[each].MidY);
            }
            await hands.TurnAsync(-1, at["list"].Right + Beside, at["list"].MidY);
            List<string> heard = [];
            await app.SaysAsync("form turned", heard);
            Assert.Equal(own.Select(each => $"{each} turned"), heard);
        });
        await Flow.StepAsync("a heading pressed sorts the list, and a row is chosen and opened", async () =>
        {
            await PressAsync(hands, at["list"].Left + 40, at["list"].Top + 14);
            await app.SaysAsync("list sorted Apple,Lemon,Pear");
            await PressAsync(hands, at["list"].Left + 40, at["list"].Top + Heading + Row + 8);
            await app.SaysAsync("list has [Lemon]");
            await hands.HeldAsync("Down", "-", "Shift");
            await app.SaysAsync("list has [Lemon,Pear]");
            await hands.HeldAsync("Enter", "-", "None");
            await app.SaysAsync("list opens Pear");
        });
        await Flow.StepAsync("the keys go through the tree and open a node, and its label is written in its place", async () =>
        {
            await PressAsync(hands, at["tree"].Left + 40, at["tree"].Top + 10);
            await hands.HeldAsync("Right", "-", "None");
            await app.SaysAsync("tree opened Fruit");
            await hands.HeldAsync("Right", "-", "None");
            await app.SaysAsync("tree at Pear");
            await hands.HeldAsync("F2", "-", "None");
            await hands.HeldAsync("F", "f", "None");
            await hands.HeldAsync("I", "i", "None");
            await hands.HeldAsync("Enter", "-", "None");
            await app.SaysAsync("tree wrote [fi]");
        });
        await Flow.StepAsync("a cell takes what is typed as the keys go on to the next", async () =>
        {
            await PressAsync(hands, at["grid"].Left + 30, at["grid"].Top + 34);
            await hands.HeldAsync("N", "n", "None");
            await hands.HeldAsync("O", "o", "None");
            await hands.HeldAsync("Tab", "-", "None");
            await app.SaysAsync("grid 0:0 is [no]");
            await app.SaysAsync("grid at 0:1");
        });
        await Flow.StepAsync("what is composed for a cell stands in it from the first letter on, though its field opens only by that", async () =>
        {
            const int Letter = 5;
            await hands.OfDeskAsync("compose 1 ㅎ");
            // The input method is told of the field's caret then, and no more of the grid as a whole.
            await UntilAsync(async () => FormsAppRun.Place(await hands.OfDeskAsync("compose 1 한")).Height > Letter, "the first letter opens no field, so nobody sees what is composed");
            await hands.HeldAsync("None", "한", "None");
            await hands.HeldAsync("Tab", "-", "None");
            await app.SaysAsync("grid 0:1 is [한]");
        });
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>What a person types in a program's boxes, copies to and from other programs, and composes with an input method, by the keys of the system
    /// it runs on.</summary>
    [Fact]
    public async Task A_person_types_in_text_boxes_with_the_systems_own_keys()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows types in its own");
        bool isMac = OperatingSystem.IsMacOS();
        string command = isMac ? "Meta" : "Control";
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("texts");
        Dictionary<string, SKRectI> at = [];
        foreach (string box in new[] { "line", "lines", "secret", "word" })
        {
            at[box] = FormsAppRun.Place(await app.SaysAsync($"{box} at "));
        }
        await app.SaysAsync("texts there");
        await Flow.StepAsync("what is typed and deleted is in the box, and is taken back", async () =>
        {
            await OnAsync("line");
            await TypeAsync("one two");
            await app.SaysAsync("line holds [one two] 7+0");
            await hands.HeldAsync("Left", "-", isMac ? "Alt" : "Control");
            await app.SaysAsync("line stands [one two] 4+0");
            await hands.OfDeskAsync("made é");
            await app.SaysAsync("line holds [one étwo] 5+0");
            await hands.HeldAsync("Z", "-", command);
            await app.SaysAsync("line holds [one two]");
            await hands.OfDeskAsync("made @ D2");
            await app.SaysAsync("line holds [one @two] 5+0");
            await hands.HeldAsync("Z", "-", command);
            await app.SaysAsync("line holds [one two]");
            await hands.HeldAsync("Left", "-", "None");
            await app.SaysAsync("line stands [one two] 3+0");
            await hands.HeldAsync("Right", "-", "None");
            await app.SaysAsync("line stands [one two] 4+0");
            await hands.HeldAsync("Left", "-", isMac ? "Meta" : "None");
            await app.SaysAsync($"line stands [one two] {(isMac ? 0 : 3)}+0");
            await hands.HeldAsync("End", "-", "None");
            await hands.HeldAsync("Back", "-", "None");
            await app.SaysAsync("line holds [one tw]");
            await hands.HeldAsync("Z", "-", command);
            await app.SaysAsync("line holds [one two]");
        });
        await Flow.StepAsync("what is copied is the system's, and what another program copied is pasted", async () =>
        {
            await hands.HeldAsync("A", "-", command);
            await app.SaysAsync("line stands [one two] 0+7");
            await hands.HeldAsync("C", "-", command);
            await UntilAsync(async () => await hands.OfDeskAsync("clip") == "one two", "what was copied is not on the system's clipboard");
            await hands.OfDeskAsync("clip-put from elsewhere");
            await hands.HeldAsync("V", "-", command);
            await app.SaysAsync("line holds [from elsewhere] 14+0");
        });
        await Flow.StepAsync("a right press brings what can be done with the text, which its keys choose in and Escape leaves", async () =>
        {
            // From its top: undo, cut, copy, paste, delete and all of it, the last being the first one up.
            await FromMenuAsync("line", "Up", "Enter");
            await app.SaysAsync("line stands [from elsewhere] 0+14");
            await FromMenuAsync("line", "Down", "Down", "Enter");
            await app.SaysAsync("line holds [] 0+0");
            await FromMenuAsync("line", "Down", "Enter");
            await app.SaysAsync("line holds [from elsewhere]");
            // The program hears of the press itself only once the menu is gone.
            await app.SaysAsync("line pressed, with the keys");
            await app.SaysAsync("line stands [from elsewhere]");
            await FromMenuAsync("line", "Down", "Down", "Escape");
            await app.SaysAsync("line stands [from elsewhere]");
            Assert.DoesNotContain(app.Said(), line => line.StartsWith("line holds", StringComparison.Ordinal));
        });
        await Flow.StepAsync("Enter takes the word a box completes, and is no sign its program hears of", async () =>
        {
            await OnAsync("word");
            await TypeAsync("ap");
            await app.SaysAsync("word stands [apple] 2+3");
            await hands.HeldAsync("Enter", "-", "None");
            List<string> heard = [];
            await app.SaysAsync("word stands [apple] 0+5", heard);
            Assert.DoesNotContain("word typed 13", heard);
        });
        await Flow.StepAsync("a password is typed and composed by nobody, and never copied", async () =>
        {
            await OnAsync("secret");
            await TypeAsync("key");
            await app.SaysAsync("secret holds [key]");
            Assert.Equal("nothing is composed here", await hands.OfDeskAsync("compose 1 k"));
            await hands.HeldAsync("A", "-", command);
            await app.SaysAsync("secret stands [key] 0+3");
            await hands.HeldAsync("C", "-", command);
            await hands.HeldAsync("X", "-", command);
            // Neither from its menu, where the two are there and can't be chosen: it stays open.
            await FromMenuAsync("secret", "Down", "Down", "Enter", "Down", "Enter", "Escape");
            await hands.HeldAsync("End", "-", "None");
            await app.SaysAsync("secret stands [key] 3+0");
            Assert.Equal("from elsewhere", await hands.OfDeskAsync("clip"));
        });
        await Flow.StepAsync("what is composed is the program's text only once it is done, and is shown where one types", async () =>
        {
            await OnAsync("lines");
            await TypeAsync("a");
            await app.SaysAsync("lines holds [a]");
            SKRectI typesAt = FormsAppRun.Place(await hands.OfDeskAsync("compose 1 k"));
            Assert.True(typesAt.Top >= 40 && typesAt.Bottom <= 120 && typesAt.Height > 5, $"an input method is told that one types at {typesAt}");
            await hands.OfDeskAsync("compose 1 か");
            Assert.DoesNotContain(app.Said(), line => line.StartsWith("lines holds", StringComparison.Ordinal));
            await hands.HeldAsync("None", "か", "None");
            await app.SaysAsync("lines holds [aか] 2+0");
            await hands.HeldAsync("Enter", "-", "None");
            await app.SaysAsync("lines holds [aか|]");
            // A tab, which alone goes on to the next box.
            await hands.HeldAsync("Tab", "-", "Control");
            await app.SaysAsync("lines holds [aか|\t]");
        });
        await Flow.StepAsync("what is composed stands in place of what is chosen, which goes only once it is done", async () =>
        {
            await OnAsync("line");
            await hands.HeldAsync("A", "-", command);
            await hands.HeldAsync("Back", "-", "None");
            await app.SaysAsync("line stands [] 0+0");
            SKRectI begins = FormsAppRun.Place(await hands.OfDeskAsync("compose 0 k"));
            await hands.OfDeskAsync("compose");
            await TypeAsync("wide");
            await app.SaysAsync("line holds [wide] 4+0");
            await hands.HeldAsync("A", "-", command);
            await app.SaysAsync("line stands [wide] 0+4");
            await UntilAsync(async () => FormsAppRun.Place(await hands.OfDeskAsync("compose 0 か")) == begins, "what is composed stands behind the word it takes the place of");
            Assert.DoesNotContain(app.Said(), line => line.StartsWith("line holds", StringComparison.Ordinal));
            await hands.HeldAsync("None", "か", "None");
            await app.SaysAsync("line holds [か] 1+0");
        });
        await Flow.StepAsync("half a word is typed where it was begun as the keys go to another box", async () =>
        {
            await hands.OfDeskAsync("compose 2 にほ");
            await PressAsync(hands, at["lines"].MidX, at["lines"].MidY);
            await app.SaysAsync("line holds [かにほ] 3+0");
            await TypeAsync("x");
            string typed = await app.SaysAsync("lines holds [");
            Assert.True(typed.Contains('x', StringComparison.Ordinal) && !typed.Contains('に', StringComparison.Ordinal), $"the word went on to the box the keys came to: {typed}");
        });
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());

        async Task OnAsync(string box)
        {
            await PressAsync(hands, at[box].MidX, at[box].MidY);
            await app.SaysAsync($"{box} pressed, with the keys");
        }

        async Task FromMenuAsync(string box, params string[] keys)
        {
            await hands.ButtonAsync("Right", down: true, at[box].MidX, at[box].MidY);
            await hands.ButtonAsync("Right", down: false, at[box].MidX, at[box].MidY);
            foreach (string key in keys)
            {
                await hands.HeldAsync(key, "-", "None");
            }
        }

        async Task TypeAsync(string text)
        {
            foreach (char each in text)
            {
                await app.Hands.KeyAsync(each == ' ' ? "Space" : char.ToUpperInvariant(each).ToString(), each == ' ' ? "␣" : each.ToString());
            }
        }
    }

    /// <summary>A GIF in a picture box, the sign of many programs that something is being worked on (#4113). Its frames are held to Windows by tests/Win32Asks.</summary>
    [Fact]
    public async Task A_GIF_in_a_picture_box_moves_while_it_is_shown()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows moves it itself");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        await app.AskAsync("moves");
        await app.SaysAsync("moves from red to green");
        await app.AskAsync("moves-hidden");
        await app.SaysAsync("stands still hidden");
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>Pictures and files on the clipboard, as text is held by the typing above.</summary>
    [Fact]
    public async Task What_a_program_copies_besides_text_is_the_systems_and_the_other_way_round()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has its own clipboard");
        string home = PathNames.Canonical(TestFolders.Create("forms-clipboard-"));
        string first = Path.Combine(home, "one.txt"), second = Path.Combine(home, "two.txt");
        await File.WriteAllTextAsync(first, "one", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(second, "two", TestContext.Current.CancellationToken);
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home, []))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await Flow.StepAsync("a picture an app copies is the system's, and still the app's own to paste", async () =>
        {
            await CopiesAsync("copy-picture", "picture 3x2");
            await app.AskAsync("clipped");
            await app.SaysAsync("clipped text '' picture 3x2 FF0AC81E files ");
        });
        await Flow.StepAsync("it has the app's size from a screen of another scale too", async () =>
        {
            foreach (int percent in new[] { 150, 200, 100 })
            {
                await hands.OfDeskAsync($"scale Forms_app {percent}");
                await CopiesAsync("copy-picture", "picture 3x2");
            }
        });
        await Flow.StepAsync("a picture another program copied is pasted", async () =>
        {
            Assert.Equal("picture 4x3", await hands.OfDeskAsync("clip-put a picture"));
            await app.AskAsync("clipped");
            await app.SaysAsync("clipped text '' picture 4x3 FF1E0AC8 files ");
        });
        await Flow.StepAsync("lines end as others here end them once they are copied, and as Windows' do once they are pasted", async () =>
        {
            await CopiesAsync("copy-lines", @"one\ntwo");
            await hands.OfDeskAsync(@"clip-put three\nfour");
            await app.AskAsync("clipped-lines");
            await app.SaysAsync(@"clipped lines three\r\nfour");
        });
        await Flow.StepAsync("files an app copies are the system's by where they are", () => CopiesAsync($"copy-files {first} {second}", $"files {first} {second}"));
        await Flow.StepAsync("a file another program copied is pasted by its name", async () =>
        {
            Assert.Equal($"files {second}", await hands.OfDeskAsync($"clip-put file {second}"));
            await app.AskAsync("clipped");
            await app.SaysAsync($"clipped text '' picture none files {second}");
        });
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());

        async Task CopiesAsync(string asked, string there)
        {
            await app.AskAsync(asked);
            await app.SaysAsync("copied");
            await UntilAsync(async () => await hands.OfDeskAsync("clip") == there, $"the system's clipboard has not {there}");
        }
    }

    /// <summary>A person writes in a rich text box, has a word made red, takes that back and does it again, and presses the address written there.</summary>
    [Fact]
    public async Task A_person_writes_in_a_rich_text_box()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows writes in its own");
        string command = OperatingSystem.IsMacOS() ? "Meta" : "Control";
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("notes");
        SKRectI rich = FormsAppRun.Place(await app.SaysAsync("rich at ")), red = FormsAppRun.Place(await app.SaysAsync("red at "));
        await app.SaysAsync("notes there");
        // Its right press brings no menu, as on Windows: one would have the letters.
        await hands.ButtonAsync("Right", down: true, rich.MidX, rich.MidY);
        await hands.ButtonAsync("Right", down: false, rich.MidX, rich.MidY);
        foreach (char each in "www.example.org or not")
        {
            await hands.HeldAsync(each switch { ' ' => "Space", '.' => "OemPeriod", _ => char.ToUpperInvariant(each).ToString() }, each == ' ' ? "␣" : each.ToString(), "None");
        }
        await app.SaysAsync("rich holds [www.example.org or not]");
        SKRectI address = FormsAppRun.Place(await app.SaysAsync("address at "));
        await Flow.StepAsync("a word is chosen and made red, which is taken back and done again", async () =>
        {
            await hands.HeldAsync("Home", "-", "None");
            await hands.HeldAsync("End", "-", "None");
            for (int i = 0; i < "not".Length; i++)
            {
                await hands.HeldAsync("Left", "-", "Shift");
            }
            await app.SaysAsync("rich has 19+3 plain");
            await PressAsync(hands, red.MidX, red.MidY);
            await app.SaysAsync("rich has 19+3 red");
            await hands.HeldAsync("Z", "-", command);
            await app.SaysAsync("rich holds");
            await PressAsync(hands, rich.Right - 40, rich.Bottom - 30);
            await app.SaysAsync("rich has 22+0 plain");
            await hands.HeldAsync("Y", "-", command);
            await app.SaysAsync("rich has 19+3 red");
        });
        await Flow.StepAsync("the address is pressed, and its program hears which", async () =>
        {
            await PressAsync(hands, address.Left + 20, address.MidY);
            await app.SaysAsync("pressed www.example.org");
        });
        await Flow.StepAsync("where the keys are is marked from the first Tab on, and the letters from the first Alt, by the system's own controls too", async () =>
        {
            string folder = PathNames.Canonical(TestFolders.Create("forms-marks-"));
            byte[] plain = await SystemsAsync("plain");
            await hands.HeldAsync("Tab", "-", "None");
            await app.SaysAsync("marks focus");
            await hands.HeldAsync("Tab", "-", "None");
            byte[] marked = await UnlikeAsync(plain, "focus", "the system's check box isn't marked though it has the keys");
            await hands.HeldAsync("LeftAlt", "-", "Alt");
            await app.SaysAsync("marks letters");
            await UnlikeAsync(marked, "letters", "the system's check box doesn't mark its letter");

            async Task<byte[]> SystemsAsync(string name)
            {
                string file = Path.Combine(folder, name + ".png");
                await hands.OfDeskAsync($"picture Notes {file}");
                using SKBitmap whole = SKBitmap.Decode(file);
                using SKBitmap part = new();
                // Its words alone: the box beside them shows the mouse too.
                Assert.True(whole.ExtractSubset(part, new SKRectI(115, 160, 220, 185)), "the picture is smaller than the form");
                return part.Bytes;
            }

            async Task<byte[]> UnlikeAsync(byte[] before, string name, string why)
            {
                byte[] now = before;
                await UntilAsync(async () => !(now = await SystemsAsync(name)).AsSpan().SequenceEqual(before), why);
                return now;
            }
        });
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>What a person drags from one control to another, and what another program drags over the window or drops there.</summary>
    [Fact]
    public async Task A_person_drags_within_a_program_and_to_it_from_another()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows drags itself");
        string home = PathNames.Canonical(TestFolders.Create("forms-drops-"));
        string file = Path.Combine(home, "one.txt");
        await File.WriteAllTextAsync(file, "one", TestContext.Current.CancellationToken);
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home, []))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("drops");
        SKRectI gives = FormsAppRun.Place(await app.SaysAsync("gives at ")), takes = FormsAppRun.Place(await app.SaysAsync("takes at "));
        await app.SaysAsync("drops there");
        await Flow.StepAsync("words are dragged from a label to a panel, which takes them", async () =>
        {
            await hands.ButtonAsync("Left", down: true, gives.MidX, gives.MidY);
            await hands.MoveAsync(gives.MidX + 10, gives.MidY);
            await app.SaysAsync("drags");
            await hands.MoveAsync(takes.MidX, takes.MidY);
            await app.SaysAsync("entered with words 'from the app'");
            await hands.ButtonAsync("Left", down: false, takes.MidX, takes.MidY);
            await app.SaysAsync("given words 'from the app'");
            await app.SaysAsync("dragged Copy");
        });
        await Flow.StepAsync("dropped where nothing takes them they are nobody's", async () =>
        {
            await hands.ButtonAsync("Left", down: true, gives.MidX, gives.MidY);
            await hands.MoveAsync(gives.MidX + 10, gives.MidY);
            await app.SaysAsync("drags");
            await hands.MoveAsync(takes.MidX, takes.MidY);
            await app.SaysAsync("entered with words");
            await hands.MoveAsync(gives.MidX, gives.Bottom + 40);
            await app.SaysAsync("left");
            await hands.ButtonAsync("Left", down: false, gives.MidX, gives.Bottom + 40);
            await app.SaysAsync("dragged None");
        });
        await Flow.StepAsync("a file another program drags over the panel and off again is told of, and dropped it is given; what may be done with it is answered at the first place told, as there may be no other", async () =>
        {
            await DragAsync("DragEnter", takes.MidX, takes.MidY, $"file {file}", "Copy");
            await app.SaysAsync($"entered with files {file}");
            await DragAsync("DragLeave", takes.MidX, takes.MidY, $"file {file}", "None");
            await app.SaysAsync("left");
            await DragAsync("DragEnter", takes.MidX, takes.MidY, $"file {file}", "Copy");
            await app.SaysAsync($"entered with files {file}");
            await DragAsync("Drop", takes.MidX, takes.MidY, $"file {file}", "Copy");
            await app.SaysAsync($"given files {file}");
        });
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());

        async Task DragAsync(string what, int x, int y, string given, string does) => Assert.Equal($"done {does}", await hands.OfDeskAsync($"drag {what} {x} {y} {given}"));
    }

    /// <summary>A program that lives by its icon in the notification area: it hears each press, its own menu comes up there and closes by a press
    /// elsewhere, and where a desktop shows no icons the window it hides stays in reach.</summary>
    [Fact]
    public async Task A_program_is_reached_by_its_icon_and_where_none_is_shown_by_its_window()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has a notification area of its own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("tray");
        await app.SaysAsync("tray asked");
        await Flow.StepAsync("the icon is shown with what it says", async () => Assert.StartsWith("Watching 32x32;", await hands.OfIconsAsync("icons"), StringComparison.Ordinal));
        await Flow.StepAsync("a hidden window comes back by a double click", async () =>
        {
            await app.AskAsync("hide-changing");
            await app.SaysAsync("hidden");
            await UntilAsync(async () => (await hands.WindowsAsync()).Count == 0, "the window is still there");
            Assert.True(await hands.OfIconsAsync("settling") == string.Empty, "A timer runs for a window nobody sees, so the app never rests (#4003)");
            await hands.OfIconsAsync("icon Left once 700 20");
            await app.SaysAsync("tray Left click");
            await hands.OfIconsAsync("icon Left twice 700 20");
            await app.SaysAsync("tray double click");
            await UntilAsync(async () => (await hands.WindowsAsync()).Count == 1, "the window did not come back");
        });
        await Flow.StepAsync("its menu comes up at the press, is chosen from, and closes by a press elsewhere", async () =>
        {
            await hands.OfIconsAsync("icon Right once 700 20");
            SKRectI menu = FormsAppRun.Place(await app.SaysAsync("tray menu at "));
            Assert.True(menu.Contains(700, 20) || Math.Abs(menu.Left - 700) <= 1 || Math.Abs(menu.Right - 700) <= 1, $"the menu stands at {menu}, away from the press");
            const int InTheFirstRow = 12;
            await PressAsync(hands, menu.MidX, menu.Top + InTheFirstRow);
            await app.SaysAsync("tray menu closed, ItemClicked");
            await app.SaysAsync("tray told");
            await hands.OfIconsAsync("icon Right once 700 20");
            await app.SaysAsync("tray menu at ");
            await hands.OfIconsAsync("away");
            await app.SaysAsync("tray menu closed");
        });
        await Flow.StepAsync("a panel that shows menus itself reads the program's rows as they open, and what is chosen there reaches it", async () =>
        {
            Assert.Equal("Tell,line,&More[Loud+,Never-],As it opens,Recent[Nothing yet]", await hands.OfIconsAsync("icon-rows"));
            await hands.OfIconsAsync("icon-choose Loud");
            await app.SaysAsync("tray Loud chosen");
            Assert.Equal("Tell,line,&More[Loud0,Never-],As it opens,Recent[Nothing yet]", await hands.OfIconsAsync("icon-rows"));
            await hands.OfIconsAsync("icon-choose Tell");
            await app.SaysAsync("tray told");
        });
        await Flow.StepAsync("a row's own menu is filled as it opens there, and what it holds then can be chosen", async () =>
        {
            Assert.Equal("Tell,line,&More[Loud0,Never-],As it opens,Recent[letter.txt]", await hands.OfIconsAsync("icon-opens Recent"));
            await hands.OfIconsAsync("icon-choose letter.txt");
            await app.SaysAsync("tray letter opened");
        });
        await Flow.StepAsync("a press in one icon's menu is that icon's, though another's was read since", async () =>
        {
            string tell = await hands.OfIconsAsync("icon-number Tell");
            await app.AskAsync("tray-second");
            await app.SaysAsync("tray second there");
            await UntilAsync(async () => await hands.OfIconsAsync("icon-rows") == "Exit", "the second icon has its own rows");
            await hands.OfIconsAsync($"icon-press-row Watching {tell}");
            List<string> before = [];
            await app.SaysAsync("tray told", before);
            Assert.DoesNotContain("tray second exit", before);
            await app.AskAsync("tray-second-gone");
            await app.SaysAsync("tray second gone");
        });
        await Flow.StepAsync("a note is the system's, and a press on it is heard", async () =>
        {
            await app.AskAsync("note");
            await app.SaysAsync("note clicked");
            Assert.Contains("Warning Low: Little is left", await hands.OfIconsAsync("icons"), StringComparison.Ordinal);
            await app.SaysAsync("note ends");
        });
        await Flow.StepAsync("where the desktop stops showing icons a hidden window stays in its list, and leaves it as they come again", async () =>
        {
            await hands.OfIconsAsync("panel gone");
            await app.AskAsync("hide");
            await app.SaysAsync("hidden");
            await UntilAsync(async () => (await hands.WindowsAsync()) is [{ State: "Minimized" }], "the hidden window is out of reach");
            await hands.OfIconsAsync("panel there");
            await UntilAsync(async () => (await hands.WindowsAsync()).Count == 0, "the window stays in the list though the icon is there");
            Assert.StartsWith("Watching ", await hands.OfIconsAsync("icons"), StringComparison.Ordinal);
            await hands.OfIconsAsync("panel gone");
            await UntilAsync(async () => (await hands.WindowsAsync()).Count == 1, "the hidden window is out of reach once the icons are gone again");
            await hands.StateAsync("Forms_app", "Normal");
            await app.SaysAsync("form ");
            await app.AskAsync("close");
        });
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>macOS's own part of an icon with nothing on the screen: its picture is one macOS draws, and each kind of press on its button, by
    /// an event of the system's, reaches the program as Windows would say it.</summary>
    [Fact]
    public async Task On_a_Mac_each_press_on_an_icons_button_reaches_the_program()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The menu bar's icons are macOS's");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("tray");
        await app.SaysAsync("tray asked");
        Assert.Equal("Watching drawn", await hands.OfIconsAsync("mac-icons"));
        foreach ((string press, string says) in new[] { ("Left once", "tray Left click"), ("Left twice", "tray double click"), ("Middle once", "tray Middle click"), ("Right once", "tray menu at "), ("Control once", "tray menu at ") })
        {
            Assert.Equal("done", await hands.OfIconsAsync($"mac-icon {press}"));
            await app.SaysAsync(says);
            await hands.OfIconsAsync("away");
        }
        await hands.OfIconsAsync("mac-notes on");
        await hands.OfDeskAsync("listens");
        // Told as the icon is shown, before macOS has given it its place: the note waits for that.
        await hands.OfIconsAsync("mac-bar not-yet");
        await app.AskAsync("tray-note Warning Low Little is left");
        await Waiting.ForAsync(TimeSpan.FromMilliseconds(500), "a note without a place would be shown by now", TestContext.Current.CancellationToken);
        Assert.Equal("no note", await hands.OfIconsAsync("mac-note said"));
        await hands.OfIconsAsync("mac-bar there");
        await app.SaysAsync("tray note shown");
        // By the form the person is in: a reader passes over what a window without the keys says.
        await UntilAsync(async () => (await hands.OfDeskAsync("heard")).Contains("Low. Little is left", StringComparison.Ordinal), "who reads the screen isn't told what the note says");
        SKRectI low = FormsAppRun.Place(await hands.OfIconsAsync("mac-note said"));
        Assert.True(Math.Abs(low.MidX - 1515) <= 1 && low.Top is > 0 and < 30, $"the note is at {low}, not below its icon");
        // macOS moves an icon it has just put into the bar, and the others as one comes or goes.
        await hands.OfIconsAsync("mac-bar there -300");
        await UntilAsync(async () => Math.Abs(FormsAppRun.Place(await hands.OfIconsAsync("mac-note said")).MidX - 1215) <= 1, "the note stays where its icon was");
        await hands.OfIconsAsync("mac-note press");
        await app.SaysAsync("tray note clicked");
        Assert.Equal("no note", await hands.OfIconsAsync("mac-note said"));
        // The next takes its place, and one that nobody presses goes by itself, but not from below the mouse.
        await NoteAsync("None First Of two");
        await app.AskAsync("tray-note Error Second Of two");
        await app.SaysAsync("tray note closed");
        await app.SaysAsync("tray note shown");
        await hands.OfIconsAsync("mac-note over");
        await Waiting.ForAsync(TimeSpan.FromSeconds(6), "a note goes by itself after five", TestContext.Current.CancellationToken);
        Assert.StartsWith("Second at ", await hands.OfIconsAsync("mac-note said"), StringComparison.Ordinal);
        await hands.OfIconsAsync("mac-note away");
        await app.SaysAsync("tray note closed");
        Assert.Equal("no note", await hands.OfIconsAsync("mac-note said"));
        await NoteAsync("Info Last Gone with its icon");
        await app.AskAsync("tray-gone");
        await app.SaysAsync("tray gone");
        await UntilAsync(async () => await hands.OfIconsAsync("mac-note said") == "no note", "a note stays without its icon");
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());

        async Task NoteAsync(string note)
        {
            await app.AskAsync($"tray-note {note}");
            await app.SaysAsync("tray note shown");
        }
    }

    /// <summary>The icon in a real menu bar, a web page with what lies over it and macOS's own panels for files, looked at on a runner alone, as they would come up on a
    /// person's own screen: the pictures are in the run's results.</summary>
    [Fact]
    public async Task On_a_runners_Mac_the_menu_bar_has_the_icon_and_the_panels_are_the_systems()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "Shows windows and an icon on the screen, which a runner's alone is for");
        string folder = PathNames.Canonical(TestFolders.Create("looked-at-"));
        await File.WriteAllTextAsync(Path.Combine(folder, "list.csv"), "a;b", TestContext.Current.CancellationToken);
        await using (FormsAppRun app = await FormsAppRun.OnScreenAsync())
        {
            await app.SaysAsync("there");
            await app.AskAsync("tray");
            await app.SaysAsync("tray asked");
            // At once, as a program does it that shows its icon to tell something.
            await app.AskAsync("tray-note Info Done All is written, and lies where it was asked for");
            await app.SaysAsync("tray note shown");
            MacHands hands = (MacHands)app.Hands;
            SKRectI note = (await hands.WindowsAsync()).Single(window => window.Title == "Done").Place;
            // Left of its sign, past the shadow's room; what is pressed before it is drawn lies below it.
            await MacHands.SeesAsync(new SKPointI(note.Left + 21, note.MidY), new SKColor(0xF6, 0xF6, 0xF6));
            await LookAsync("menu bar and the note below its icon");
            Assert.NotEqual("Done", hands.KeysAt());
            await PressAsync(hands, note.MidX, note.MidY);
            await app.SaysAsync("tray note clicked");
            await app.AskAsync("close");
            Assert.Equal(0, await app.EndsAsync());
        }
        await using (FormsAppRun app = await FormsAppRun.OnScreenAsync())
        {
            await app.SaysAsync("there");
            await app.AskAsync("web-tries");
            await app.SaysAsync("there about:blank 'Tried'");
            await LookAsync("web page");
            foreach (string over in new[] { "tip", "menu", "context" })
            {
                await DoAsync(over);
                await LookAsync($"web page below a {over}");
                await DoAsync($"{over}-off");
            }
            await app.AskAsync("web-do dialog");
            await LookAsync("web page below a dialog");
            await app.AskAsync("web-do dialog-off");
            await app.SaysAsync("dialog OK");
            await DoAsync("size 720 460");
            await LookAsync("web page made wide");
            await DoAsync("tab 1");
            await LookAsync("web page hidden with its tab");
            await DoAsync("tab 0");
            await LookAsync("web page shown again");
            await DoAsync("close");
            await app.AskAsync("where");
            await app.SaysAsync("form at ");

            async Task DoAsync(string what)
            {
                await app.AskAsync($"web-do {what}");
                await app.SaysAsync($"did {what}");
            }
        }
        foreach ((string name, string asks) in new[] { ("open panel", $"open {folder}"), ("save panel", $"save-as {folder} csv 1 asks"), ("folder panel", $"folder {folder}") })
        {
            // Nothing here presses a panel's button: the program ends with its panel up.
            await using FormsAppRun app = await FormsAppRun.OnScreenAsync();
            await app.SaysAsync("there");
            await app.AskAsync(asks);
            await LookAsync(name);
            Assert.False(app.Said().Any(line => line.Contains(" said ", StringComparison.Ordinal)), $"the {name} was left before anyone saw it");
        }

        async Task LookAsync(string name)
        {
            Waiting.For(TimeSpan.FromSeconds(3), "macOS draws its menu bar and its panels when it likes and tells nobody");
            string picture = Path.Combine(folder, name + ".png");
            ChildResult looked = await ChildProcesses.RunAsync(new ProcessStartInfo("/usr/sbin/screencapture") { ArgumentList = { "-x", picture } }, cancel: TestContext.Current.CancellationToken);
            if (File.Exists(picture))
            {
                TestContext.Current.AddAttachment(name, await File.ReadAllBytesAsync(picture, TestContext.Current.CancellationToken), "image/png");
            }
            else
            {
                TestContext.Current.SendDiagnosticMessage($"no picture of the {name}: {looked.Error}");
            }
        }
    }

    /// <summary>On a runner's screen alone: how high a title bar is shows only once the first window has one, and a window goes along with the one that owns it, so two that come up
    /// right after another each find their place late, and by macOS' own word stay there.</summary>
    [Fact]
    public async Task On_a_runners_Mac_forms_that_open_right_after_another_stand_where_they_were_put()
    {
        const int IntoForm = 10;
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "Shows windows on the screen, which a runner's alone is for");
        Assert.SkipUnless(MacHands.MaySee, "macOS tells no test of another program's windows here");
        await using FormsAppRun app = await FormsAppRun.OnScreenAsync();
        await app.AskAsync("texts");
        SKRectI form = FormsAppRun.Place(await app.SaysAsync("form at ")), line = FormsAppRun.Place(await app.SaysAsync("line at "));
        IReadOnlyList<SystemWindow> windows = [];
        await UntilAsync(async () =>
        {
            windows = await app.Hands.WindowsAsync();
            return windows.Any(window => window.Title == "Forms app" && window.Place.Location == form.Location) && windows.Any(window => window.Title == "Texts" && window.Place.Location == new SKPointI(line.Left - IntoForm, line.Top - IntoForm));
        }, () => $"the forms were put at {form} and round {line}, and macOS has {string.Join(", ", windows)}");
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>On a runner's screen alone: macOS takes the window along by a press the program handed on, each of the two ways programs do, and the program hears that the person has done with it.</summary>
    [Fact]
    public async Task On_a_runners_Mac_a_window_without_a_title_bar_is_moved_by_the_bar_the_program_draws()
    {
        const int Across = 90, Down = 60, Steps = 6, Near = 3;
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "Shows windows on the screen, which a runner's alone is for");
        Assert.SkipUnless(MacHands.MayPress, "macOS lets no test press its mouse here");
        await using FormsAppRun app = await FormsAppRun.OnScreenAsync();
        await app.SaysAsync("there");
        await app.AskAsync("bare None");
        SKRectI at = FormsAppRun.Place(await app.SaysAsync("bare there "));
        foreach ((string bar, int left) in new[] { ("command", 50), ("title", 150) })
        {
            (int x, int y) = (at.Left + left, at.Top + 30);
            // The app says it is there before macOS has it on the screen, and a press until then is another's.
            Assert.True(await Waiting.UntilAsync(async () =>
            {
                await app.Hands.MoveAsync(x, y);
                await app.Hands.ButtonAsync("Left", down: true, x, y);
                if (await Waiting.UntilAsync(() => app.Said().Contains($"bar {bar} taken"), TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken))
                {
                    return true;
                }
                await app.Hands.ButtonAsync("Left", down: false, x, y);
                return false;
            }, TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken), $"no press reaches the bar \"{bar}\"");
            for (int step = 1; step <= Steps; step++)
            {
                await app.Hands.MoveAsync(x + (Across * step / Steps), y + (Down * step / Steps));
                await Waiting.ForAsync(TimeSpan.FromMilliseconds(50), "macOS follows a mouse that moves as a hand does, and passes over one that jumps", TestContext.Current.CancellationToken);
            }
            await app.Hands.ButtonAsync("Left", down: false, x + Across, y + Down);
            await app.SaysAsync("bare let go of");
            SKRectI before = at;
            Assert.True(await Waiting.UntilAsync(async () =>
            {
                await app.AskAsync("bare Normal");
                at = FormsAppRun.Place(await app.SaysAsync("bare Normal "));
                return Math.Abs(at.Left - before.Left - Across) <= Near && Math.Abs(at.Top - before.Top - Down) <= Near;
            }, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"the bar \"{bar}\" left the window at {at}, from {before}");
            Assert.Equal(before.Size, at.Size);
        }
        await app.AskAsync("close");
    }

    /// <summary>Visual Basic's copies and deletes with the system's questions: done with none where the app wants only errors shown, else asked
    /// once before anything is touched, and a no leaves what is there.</summary>
    [Fact]
    public async Task Files_are_copied_and_deleted_as_a_person_answers_and_nothing_is_lost_by_a_no()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows asks itself");
        string folder = PathNames.Canonical(TestFolders.Create("forms-copies-"));
        Dictionary<string, string> made = new() { ["new.txt"] = "new", ["old.txt"] = "old", ["other.txt"] = "other", ["from/a.txt"] = "a", ["from/b.txt"] = "b", ["from/In/c.txt"] = "c", ["to/a.txt"] = "was a", ["to/b.txt"] = "was b" };
        foreach ((string name, string text) in made)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, name))!);
            await File.WriteAllTextAsync(Path.Combine(folder, name), text, TestContext.Current.CancellationToken);
        }
        string home = PathNames.Canonical(TestFolders.Create("forms-trash-"));
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home, []))!;
        await app.SaysAsync("there");
        if (OperatingSystem.IsLinux())
        {
            await app.AskAsync($"trash {Path.Combine(folder, "old.txt")}");
            await app.SaysAsync("trashed");
            Assert.Equal("old", await File.ReadAllTextAsync(Path.Combine(home, "data", "Trash", "files", "old.txt"), TestContext.Current.CancellationToken));
            Assert.False(File.Exists(Path.Combine(folder, "old.txt")), "what went to the Trash is still where it was");
            await File.WriteAllTextAsync(Path.Combine(folder, "old.txt"), "old", TestContext.Current.CancellationToken);
        }
        else if (OperatingSystem.IsMacOS() && TestRun.OnRunner)
        {
            // The Trash of whoever runs this, so only a runner's, and nothing of it is left there.
            string name = $"passenger-{Guid.NewGuid():N}.txt";
            await File.WriteAllTextAsync(Path.Combine(folder, name), "trash", TestContext.Current.CancellationToken);
            await app.AskAsync($"trash {Path.Combine(folder, name)}");
            await app.SaysAsync("trashed");
            Assert.False(File.Exists(Path.Combine(folder, name)), "what went to the Trash is still where it was");
            string[] went = [.. new[] { home, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }.Select(each => Path.Combine(each, ".Trash", name)).Where(File.Exists)];
            TestContext.Current.SendDiagnosticMessage($"in the Trash: {string.Join(", ", went)}");
            Array.ForEach(went, File.Delete);
        }
        await app.AskAsync($"copies {folder}");
        await app.SaysAsync("without a question: done");
        Assert.Equal("new", Text("old.txt"));
        await AnswerAsync("N");
        await app.SaysAsync("asked, and no: done");
        Assert.Equal("new", Text("old.txt"));
        await AnswerAsync("Y");
        await app.SaysAsync("a folder, all replaced: done");
        Assert.Equal("a b c", $"{Text("to/a.txt")} {Text("to/b.txt")} {Text("to/In/c.txt")}");
        await AnswerAsync("N");
        await app.SaysAsync("deleted, and no: left");
        Assert.Equal("other", Text("other.txt"));
        await app.SaysAsync("moved: done");
        Assert.Equal("c", Text("Made/there/In/c.txt"));
        Assert.False(Directory.Exists(Path.Combine(folder, "from")), "what was moved is still where it was");
        await TwoOfOneNameAsync("N", first: "first", second: "second", says: "sh said done, some left");
        await TwoOfOneNameAsync("Y", first: "second", second: null, says: "sh said done");
        Assert.Empty(Directory.GetFiles(folder, "*.tmp", SearchOption.AllDirectories));
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());

        // Moves two files of one name into a folder: only the person may have one of them replace the other.
        async Task TwoOfOneNameAsync(string letter, string first, string? second, string says)
        {
            const int Move = 1;
            string at = Directory.CreateDirectory(Path.Combine(folder, "two" + letter)).FullName;
            foreach (string name in new[] { "first", "second" })
            {
                Directory.CreateDirectory(Path.Combine(at, name));
                await File.WriteAllTextAsync(Path.Combine(at, name, "x.txt"), name, TestContext.Current.CancellationToken);
            }
            string goes = Directory.CreateDirectory(Path.Combine(at, "goes")).FullName;
            await app.AskAsync($"sh {Move} {at}/first/x.txt {at}/second/x.txt {goes}");
            await AnswerAsync(letter);
            await app.SaysAsync(says);
            Assert.Equal(first, Text($"two{letter}/goes/x.txt"));
            Assert.Equal(second, File.Exists(Path.Combine(at, "second", "x.txt")) ? Text($"two{letter}/second/x.txt") : null);
        }

        string Text(string name) => File.ReadAllText(Path.Combine(folder, name));

        async Task AnswerAsync(string letter)
        {
            IReadOnlyList<SystemWindow> windows = [];
            await UntilAsync(async () => (windows = await app.Hands.WindowsAsync()).Count == 2, () => $"no question came up, but {string.Join(", ", windows)}; the app has said {string.Join(" | ", app.Said())}");
            await app.Hands.KeyAsync(letter, letter.ToLowerInvariant());
        }
    }

    /// <summary>An app started from the desktop has an error output nobody reads: what its author is to know is in a file beside its data then,
    /// of the last start alone, and there is none where the error output is read. So it is of a function nobody answers, of what .NET refuses, and of what the app gets less of here.</summary>
    [Theory]
    [InlineData("unanswered", "PassengerAnswersNoSuchFunction", "System.Console.Title", "HitTestThemeBackground")]
    [InlineData("less", "", "AllocConsole")]
    public async Task What_an_apps_author_is_to_know_is_told_once_where_a_person_reads_it(string asked, params string[] told)
    {
        const string Read = "2>&1", Unread = "2>/dev/null", Ours = "passenger-forms: ";
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows answers its own functions");
        string home = PathNames.Canonical(TestFolders.Create("forms-log-"));
        foreach (string where in new[] { Read, Unread, Unread })
        {
            ProcessStartInfo app = FormsAppRun.Command(asked), start = new("/bin/sh") { ArgumentList = { "-c", $"exec \"$0\" \"$@\" {where}", app.FileName } };
            Array.ForEach([.. app.ArgumentList], start.ArgumentList.Add);
            foreach ((string name, string? value) in app.Environment)
            {
                start.Environment[name] = value;
            }
            FormsAppRun.AtHome(start, home);
            ChildResult ended = await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken);
            Assert.True(ended.ExitCode == 0, $"the app ended with {ended.ExitCode}: {ended.Output}{ended.Error}");
            string[] kept = [.. Directory.EnumerateFiles(home, "passenger-forms.log", SearchOption.AllDirectories)];
            Assert.True(kept.Length == (where == Read ? 0 : 1), $"with {where} there are {kept.Length} files");
            string[] lines = [.. (where == Read ? ended.Output.Split('\n') : await File.ReadAllLinesAsync(kept[0], TestContext.Current.CancellationToken)).Where(line => line.StartsWith(Ours, StringComparison.Ordinal))];
            Assert.True(lines.Length == told.Length && lines.Zip(told).All(pair => pair.First.Contains(pair.Second, StringComparison.Ordinal)), $"with {where} they aren't told once each: {string.Join('\n', lines)}");
        }
    }

    /// <summary>An app has never seen empty what Windows always tells of a machine: each such thing is told here too, or stands in Questions.txt as one that may be
    /// missing, and then the app's author hears of it.</summary>
    [Fact]
    public async Task What_windows_always_tells_of_a_machine_is_told_here_or_listed_as_missing()
    {
        const string Always = "always";
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows answers for itself");
        HashSet<string> always = [];
        string of = string.Empty;
        foreach (string line in await File.ReadAllLinesAsync(Path.Combine(Debugging.Helpers.Debuggees.Root, "src", "Passenger.Management", "Questions.txt"), TestContext.Current.CancellationToken))
        {
            string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            (of, bool isProperty) = line.StartsWith(' ') ? (of, true) : (words.FirstOrDefault() ?? of, false);
            if (isProperty && words is [_, _, Always])
            {
                always.Add($"empty {of} {words[0]}");
            }
        }
        ProcessStartInfo app = FormsAppRun.Command("management");
        FormsAppRun.AtHome(app, PathNames.Canonical(TestFolders.Create("forms-empties-")));
        ChildResult ended = await ChildProcesses.RunAsync(app, cancel: TestContext.Current.CancellationToken);
        string[] told = [.. ended.Output.Split('\n').Select(line => line.Trim()).Distinct()];
        Assert.True(told.Contains("all asked"), $"the app ended with {ended.ExitCode}: {ended.Output}{ended.Error}");
        Assert.True(always.Count > 0 && !told.Any(always.Contains), $"Empty here, and Questions.txt says there is always one: {string.Join(", ", told.Where(always.Contains))}");
    }

    /// <summary>What its designer has as large from the start is so as it is first drawn, with all that is laid out in it, and has the designer's size once it is itself again.</summary>
    [Fact]
    public async Task A_form_large_from_its_start_is_laid_out_as_large_as_its_window()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        await app.AskAsync("large");
        await HoldAsync("loads Maximized", isLarge: true);
        await HoldAsync("shown Maximized", isLarge: true);
        await app.AskAsync("large Normal");
        await HoldAsync("Normal Normal", isLarge: false);
        await app.AskAsync("large Maximized");
        await HoldAsync("Maximized Maximized", isLarge: true);
        // Placed as large by hand while it is that already, as a program does that goes back from the whole screen, it stays so, and where it was told is where it comes to stand after.
        await app.AskAsync("large placed");
        Assert.EndsWith(" at {X=80,Y=70,Width=500,Height=400}", await HoldAsync("placed Maximized", isLarge: true), StringComparison.Ordinal);
        await app.AskAsync("close");

        async Task<string> HoldAsync(string when, bool isLarge)
        {
            string said = await app.SaysAsync($"large {when} ");
            string[] told = said.Split(' ');
            SKSizeI client = Size(told[3]);
            Assert.Equal(client, Size(told[5]));
            Assert.Equal(isLarge ? int.Parse(told[7], CultureInfo.InvariantCulture) : 400, client.Width);
            await UntilAsync(async () => (await app.Hands.WindowsAsync()).Any(window => window.Title == "Large" && window.Place.Size == client), $"the window isn't as large as its form, {client}");
            return said;
        }

        static SKSizeI Size(string told) => told.Split(',') is [var width, var height] ? new SKSizeI(int.Parse(width, CultureInfo.InvariantCulture), int.Parse(height, CultureInfo.InvariantCulture)) : default;
    }

    /// <summary>An app that writes to Excel, or calls another program by COM, says to the person that it isn't installed, by what .NET on Windows throws then.</summary>
    [Fact]
    public async Task A_class_of_com_that_is_not_there_fails_as_it_does_on_windows()
    {
        ProcessStartInfo app = OperatingSystem.IsWindows() ? ChildProcesses.DotnetCommand([FormsAppRun.Built("FormsApp"), "com"]) : FormsAppRun.Command("com");
        FormsAppRun.AtHome(app, PathNames.Canonical(TestFolders.Create("forms-com-")));
        ChildResult ended = await ChildProcesses.RunAsync(app, cancel: TestContext.Current.CancellationToken);
        string[] told = [.. ended.Output.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("com ", StringComparison.Ordinal))];
        Assert.Equal([.. Enumerable.Repeat("com System.__ComObject True True COMException 80040154", 3), "com declared COMException 80040154"], told);
    }

    /// <summary>One made large has all of its screen, the desktop's bars too, and is where it was once it is itself again.</summary>
    [Theory]
    [InlineData("None")]
    [InlineData("Sizable")]
    public async Task A_window_without_a_title_bar_is_as_large_as_the_screen_and_itself_again(string frame)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        await app.AskAsync($"bare {frame}");
        string[] first = (await app.SaysAsync("bare there ")).Split(' ');
        await app.AskAsync("bare Maximized");
        string[] large = (await app.SaysAsync("bare Maximized ")).Split(' ');
        await app.AskAsync("bare Normal");
        string[] again = (await app.SaysAsync("bare Normal ")).Split(' ');
        // bare WHEN BOUNDS client CLIENT of SCREEN
        Assert.Equal(large[6], large[4]);
        Assert.Equal(first[2], again[2]);
        Assert.Equal(first[4], again[4]);
        await app.AskAsync("close");
    }

    /// <summary>A program's dialogs for files and folders are the system's own panels, off-screen a stand-in for them; what the program says
    /// to an answer (FileOk) and adds to it holds as on Windows.</summary>
    [Fact]
    public async Task A_person_chooses_files_and_folders_in_the_systems_own_panel()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own dialogs");
        string folder = PathNames.Canonical(TestFolders.Create("forms-files-"));
        (string one, string two) = (Path.Combine(folder, "one.txt"), Path.Combine(folder, "two.md"));
        await File.WriteAllTextAsync(one, "one", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(two, "two", TestContext.Current.CancellationToken);
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home: folder, []))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");

        await app.AskAsync($"open {folder}");
        Assert.Equal($"Open many;Pick;{folder};;Text=*.txt *.md,All=*.*;1;;over its window", await hands.ChooseAsync(kind: 0, one));
        await hands.ChooseAsync(kind: 0, one, two);
        await app.SaysAsync($"open said OK {one}|{two} of 1 at the 2. time");

        await app.AskAsync($"save {folder} new");
        Assert.StartsWith($"Save one;;{folder};new;", await hands.ChooseAsync(kind: null, Path.Combine(folder, "other")));
        await app.SaysAsync($"save said OK {Path.Combine(folder, "other.txt")}");
        await app.SaysAsync($"saved as other.txt in {folder}");

        await app.AskAsync($"folder {folder}");
        Assert.StartsWith($"Folder one;Where;{folder};", await hands.ChooseAsync(kind: null, folder));
        await app.SaysAsync($"folder said OK {folder}");
        // As macOS' panel gives it: Windows has a separator at the end of a disk's own folder alone (asked of it: Win32Asks folders).
        foreach ((string given, string comes) in new[] { (folder + "/", folder), ("/", "/") })
        {
            await app.AskAsync($"folder {folder}");
            await hands.ChooseAsync(kind: null, given);
            string said = await app.SaysAsync("folder said OK ");
            Assert.Equal($"folder said OK {comes}", said);
        }

        // A name with a date in it is no path: it stands in the panel whole.
        await app.AskAsync($"save {folder} 25/12/2026");
        Assert.StartsWith($"Save one;;{folder};25/12/2026;", await hands.ChooseAsync(kind: null));
        await app.SaysAsync("save said Cancel");

        // A file on the app's own drive is handed back as the app names it.
        await app.AskAsync(@"save C:\ C:\list.csv");
        await hands.ChooseAsync(kind: null, Path.Combine(folder, "kept.csv"));
        await app.SaysAsync($"save said OK {Path.Combine(folder, "kept.csv")}");
        string drive = Assert.Single(Directory.GetDirectories(folder, "Drive C", SearchOption.AllDirectories));
        await File.WriteAllTextAsync(Path.Combine(drive, "list.csv"), "a;b", TestContext.Current.CancellationToken);
        await app.AskAsync(@"open C:\");
        await hands.ChooseAsync(kind: null, Path.Combine(drive, "list.csv"));
        await hands.ChooseAsync(kind: null, Path.Combine(drive, "list.csv"));
        await app.SaysAsync(@"open said OK C:\list.csv of 2");

        await app.AskAsync($"open {folder}");
        await hands.ChooseAsync(kind: null);
        await app.SaysAsync("open said Cancel");
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>The system's panel asks about the name as it was typed, before it has its extension, and Windows Forms asks no more: a file is
    /// replaced only once the person agreed to that very name, and a no opens the panel again, before the program hears of any.</summary>
    [Fact]
    public async Task A_dialog_replaces_no_file_the_person_was_not_asked_about()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own dialogs");
        string folder = PathNames.Canonical(TestFolders.Create("forms-replace-"));
        await File.WriteAllTextAsync(Path.Combine(folder, "list.csv"), "kept", TestContext.Current.CancellationToken);
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home: folder, []))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");

        foreach (string extension in new[] { "csv", "-" })
        {
            await app.AskAsync($"save-as {folder} {extension} 1 asks");
            await TypeAsync("list");
            await AnswerAsync("N");
            Assert.Contains(";list.csv;", await TypeAsync("list"), StringComparison.Ordinal);
            await AnswerAsync("Y");
            await app.SaysAsync("save-as said OK list.csv at the 1. time");
        }
        await Flow.StepAsync("a name typed whole was asked about by the panel", () => SavesAsync("csv 1 asks", "list.csv", "list.csv"));
        await Flow.StepAsync("a program that wants no question has none", () => SavesAsync("csv 1 never", "list", "list.csv"));
        await Flow.StepAsync("a name that is no file's yet is asked about by nobody", () => SavesAsync("csv 1 asks", "other", "other.csv"));
        await Flow.StepAsync("a name typed bare among files of every kind stays so", () => SavesAsync("- 2 asks", "list", "list"));
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());

        async Task SavesAsync(string asked, string typed, string saved)
        {
            await app.AskAsync($"save-as {folder} {asked}");
            await TypeAsync(typed);
            await app.SaysAsync($"save-as said OK {saved} at the 1. time");
        }

        Task<string> TypeAsync(string name) => hands.ChooseAsync(kind: null, Path.Combine(folder, name));

        async Task AnswerAsync(string letter)
        {
            await UntilAsync(async () => (await hands.WindowsAsync()).Count == 2, "the person is not asked before the file is replaced");
            await app.Hands.KeyAsync(letter, letter.ToLowerInvariant());
            await UntilAsync(async () => (await hands.WindowsAsync()).Count == 1, "the question stays once it is answered");
        }
    }

    /// <summary>A program that asks for C:\, as Windows' own sample does, or for a folder there that holds nothing would have a person look at an
    /// empty folder deep in a hidden one: its panel opens where they were last in this program, else in their documents.</summary>
    [Fact]
    public async Task A_panel_opens_where_a_person_finds_their_files_and_not_in_an_empty_drive()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own dialogs");
        string home = PathNames.Canonical(TestFolders.Create("forms-panels-"));
        string documents = Directory.CreateDirectory(Path.Combine(home, "Documents")).FullName, sheets = Directory.CreateDirectory(Path.Combine(home, "Sheets")).FullName;
        await using (FormsAppRun app = await RunAsync())
        {
            Assert.Equal(documents, await OpensAsync(app, @"open C:\"));
            Assert.Equal(documents, await OpensAsync(app, @"save C:\ C:\list.csv", Path.Combine(sheets, "list.csv")));
            Assert.Equal(sheets, await OpensAsync(app, @"folder C:\Never\Made"));
            string drive = Assert.Single(Directory.GetDirectories(home, "Drive C", SearchOption.AllDirectories)), made = Directory.CreateDirectory(Path.Combine(drive, "Made")).FullName;
            Assert.Equal(sheets, await OpensAsync(app, @"open C:\Made"));
            await File.WriteAllTextAsync(Path.Combine(made, "one.txt"), "one", TestContext.Current.CancellationToken);
            Assert.Equal(made, await OpensAsync(app, @"open C:\Made"));
            Assert.Equal(sheets, await OpensAsync(app, @"open C:\"));
        }
        await using FormsAppRun again = await RunAsync();
        Assert.Equal(sheets, await OpensAsync(again, @"open C:\"));

        async Task<FormsAppRun> RunAsync()
        {
            FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home, []))!;
            await app.SaysAsync("there");
            return app;
        }

        // The folder a panel was asked to open on, left or answered with a path.
        static async Task<string> OpensAsync(FormsAppRun app, string asked, params string[] chosen)
        {
            const int Folder = 2;
            await app.AskAsync(asked);
            string told = await ((UnseenHands)app.Hands).ChooseAsync(kind: null, chosen);
            await app.SaysAsync($"{asked.Split(' ')[0]} said {(chosen.Length == 0 ? "Cancel" : "OK")}");
            // macOS names a folder below /private without that.
            return PathNames.Canonical(told.Split(';')[Folder]);
        }
    }

    /// <summary>The app with nobody seeing it, in an X server of the test's, or on a runner's own Mac; null where there is no X server.</summary>
    private static Task<FormsAppRun?> InWindowsAsync(bool seen, params string[] arguments)
    {
        if (!seen || !OperatingSystem.IsMacOS())
        {
            return FormsAppRun.StartAsync(seen, arguments);
        }
        Assert.SkipUnless(TestRun.OnRunner, "Takes the pointer and the keys of a Mac's own screen, which a runner's alone is for");
        Assert.SkipUnless(MacHands.MayPress && MacHands.MaySee, $"macOS lets no test press its mouse ({MacHands.MayPress}) and see its windows ({MacHands.MaySee}) here");
        return OnScreenAsync();

        async Task<FormsAppRun?> OnScreenAsync() => await FormsAppRun.OnScreenAsync(arguments);
    }

    /// <summary>A press as a person makes one on what has just come up: once the mouse is over it and it shows that.</summary>
    private static async Task PressOnceOverAsync(FormsAppRun app, SKRectI part, string says)
    {
        await app.Hands.MoveAsync(part.MidX, part.MidY);
        await app.SaysAsync(says);
        await PressAsync(app.Hands, part.MidX, part.MidY);
    }

    internal static Task UntilAsync(Func<Task<bool>> holds, string consequence) => UntilAsync(holds, () => consequence);

    internal static async Task UntilAsync(Func<Task<bool>> holds, Func<string> consequence)
    {
        if (!await Waiting.UntilAsync(holds, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken))
        {
            Assert.Fail(consequence());
        }
    }
}
