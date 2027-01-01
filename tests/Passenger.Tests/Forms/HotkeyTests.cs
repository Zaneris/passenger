using System.Diagnostics;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>What an app asks of the desktop by hand on an X server with a second app beside it: keys it hears of wherever the person is (RegisterHotKey), the person's eye
/// (FlashWindow) and a picture of the screen. A Mac's are the real system's, asked on a runner alone.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class HotkeyTests
{
    private const string First = "Forms app", Other = "Other", Control = "2", Key = "K", None = "False", Taken = "True";

    private static readonly string[] Pressed = ["Control_L", "k"];

    /// <summary>An app and a second one of another title, both on the X server.</summary>
    private static async Task<(FormsAppRun One, FormsAppRun Two)> TwoAsync()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "An X server's keys are Linux's");
        FormsAppRun? one = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(one is null, "Xvfb is not installed, so no X server draws to memory here");
        await one.SaysAsync("there");
        FormsAppRun two = (await FormsAppRun.StartAsync(seen: true))!;
        await two.SaysAsync("there");
        await two.AskAsync($"title {Other}");
        await ShownAsync(two, Other);
        return (one, two);
    }

    /// <summary>Waits until the X server shows a window, which is after the app has said it is there.</summary>
    private static Task ShownAsync(FormsAppRun app, string title) =>
        Waiting.UntilAsync(async () => (await app.Hands.WindowsAsync()).Any(each => each.Title == title), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

    private static async Task<string> TakesAsync(FormsAppRun app, int number)
    {
        await app.AskAsync($"hotkey {number} {Control} {Key}");
        return (await app.SaysAsync($"hotkey {number} ")).Split(' ')[^1];
    }

    private static async Task LetsGoAsync(FormsAppRun app, int number)
    {
        await app.AskAsync($"hotkey-off {number}");
        Assert.EndsWith(Taken, await app.SaysAsync($"hotkey-off {number} "), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_is_heard_with_another_window_in_front_whatever_lock_is_on_and_is_anothers_once_let_go_of()
    {
        (FormsAppRun first, FormsAppRun second) = await TwoAsync();
        await using FormsAppRun one = first, two = second;
        XHands hands = (XHands)one.Hands;
        Assert.Equal(Taken, await TakesAsync(one, 1));
        Assert.Equal(None, await TakesAsync(one, 2));
        Assert.Equal(None, await TakesAsync(two, 1));
        hands.Front(Other);
        hands.PressTogether(Pressed);
        await one.SaysAsync("pressed 1");
        foreach (string locks in new[] { "Caps_Lock", "Num_Lock", "Caps_Lock", "Num_Lock" })
        {
            // Caps Lock alone, both, Num Lock alone, and none again.
            hands.PressTogether(locks);
            hands.PressTogether(Pressed);
            await one.SaysAsync("pressed 1");
        }
        await LetsGoAsync(one, 1);
        Assert.Equal(Taken, await TakesAsync(two, 3));
        hands.Front(First);
        hands.PressTogether(Pressed);
        await two.SaysAsync("pressed 3");
        Assert.DoesNotContain(one.Said(), line => line.StartsWith("pressed", StringComparison.Ordinal));
    }

    /// <summary>A digit of the keypad is heard with Num Lock on, as it is none without, and a key for what plays is heard too, where the keyboard has one.</summary>
    [Fact]
    public async Task A_key_of_the_keypad_and_one_for_what_plays_are_heard_with_another_window_in_front()
    {
        const string One = "NumPad1", Plays = "MediaPlayPause";
        (FormsAppRun first, FormsAppRun second) = await TwoAsync();
        await using FormsAppRun one = first, two = second;
        XHands hands = (XHands)one.Hands;
        await AsksAsync(one, One, 1);
        await one.AskAsync($"hotkey 2 0 {Plays}");
        Assert.EndsWith(Taken, await one.SaysAsync("hotkey 2 "), StringComparison.Ordinal);
        hands.Front(Other);
        hands.PressTogether("Num_Lock");
        hands.PressTogether("Control_L", "KP_1");
        await one.SaysAsync("pressed 1");
        hands.PressTogether("XF86AudioPlay");
        await one.SaysAsync("pressed 2");
        hands.PressTogether("Num_Lock");
        hands.PressTogether("Control_L", "KP_1");
        hands.PressTogether("XF86AudioPlay");
        List<string> before = [];
        await one.SaysAsync("pressed 2", before);
        Assert.DoesNotContain("pressed 1", before);
    }

    /// <summary>MOD_NOREPEAT, by a key that is held as long as another takes to be told of three times.</summary>
    [Fact]
    public async Task A_key_asked_for_without_repeats_is_heard_once_however_long_it_is_held()
    {
        const string ControlOnce = "16386", OtherKey = "L";
        (FormsAppRun first, FormsAppRun second) = await TwoAsync();
        await using FormsAppRun one = first, two = second;
        XHands hands = (XHands)one.Hands;
        await one.AskAsync($"hotkey 1 {ControlOnce} {Key}");
        Assert.EndsWith(Taken, await one.SaysAsync("hotkey 1 "), StringComparison.Ordinal);
        await one.AskAsync($"hotkey 2 {Control} {OtherKey}");
        Assert.EndsWith(Taken, await one.SaysAsync("hotkey 2 "), StringComparison.Ordinal);
        foreach (string front in new[] { Other, First })
        {
            hands.Front(front);
            long began = Stopwatch.GetTimestamp();
            hands.Hold("Control_L", "l");
            for (int i = 0; i < 3; i++)
            {
                await one.SaysAsync("pressed 2");
            }
            TimeSpan held = Stopwatch.GetElapsedTime(began);
            hands.LetGo("Control_L", "l");
            hands.Hold("Control_L", "k");
            Waiting.For(held, "the key is held as long as the other was for its repeats");
            hands.LetGo("Control_L", "k");
            Waiting.For(TimeSpan.FromMilliseconds(20), "nobody presses a key again in the moment it is let go of, as its repeats are told");
            hands.PressTogether("Control_L", "k");
            hands.PressTogether("Control_L", "l");
            List<string> before = [];
            await one.SaysAsync("pressed 1", before);
            await one.SaysAsync("pressed 1", before);
            await one.SaysAsync("pressed 2", before);
            Assert.DoesNotContain("pressed 1", before);
        }
    }

    /// <summary>The same by a Mac's own hot keys, with the Finder in front.</summary>
    [Fact]
    public async Task On_a_runners_Mac_a_key_is_heard_with_another_program_in_front_until_it_is_let_go_of()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "Takes the keys of a Mac's own screen, which a runner's alone is for");
        Assert.SkipUnless(MacHands.MayPress && MacHands.MaySee, "macOS lets no test press its keys and see its windows here");
        await using FormsAppRun app = await FormsAppRun.OnScreenAsync();
        await app.SaysAsync("there");
        Assert.Equal(Taken, await TakesAsync(app, 1));
        // The desktop beside the app's window is the Finder's: a press there goes to it, which no program may do for another.
        const int Beside = 200;
        MacHands hands = (MacHands)app.Hands;
        SKRectI window = (await hands.WindowsAsync()).First(each => each.Title == First).Place;
        await hands.ButtonAsync("Left", down: true, window.Right + Beside, window.MidY);
        await hands.ButtonAsync("Left", down: false, window.Right + Beside, window.MidY);
        await app.SaysAsync("form deactivated");
        await hands.KeyWithAsync(Key, MacHands.Control);
        await app.SaysAsync("pressed 1");
        await LetsGoAsync(app, 1);
        await hands.KeyWithAsync(Key, MacHands.Control);
        await app.AskAsync("where");
        await app.SaysAsync("there");
        Assert.DoesNotContain(app.Said(), line => line.StartsWith("pressed", StringComparison.Ordinal));
    }

    /// <summary>A desktop looks at what a window says of itself as it is to be shown, and gives it the keys or not by that. The window is held at that moment here, however long
    /// the app takes to ask for its front after it: a form wants the keys, but for one that is to come quietly and one that comes while the person is at another program. One a
    /// timer opens over the form they type in takes them, and so does the first form after a splash screen that has gone. Windows did each of these when it was asked, by a click
    /// in another program's window and on a machine whose lock on taking the front was the longest there is; one set otherwise may let more through.</summary>
    [Theory]
    [InlineData("dialog", false, false)]
    [InlineData("later stays", false, false)]
    [InlineData("later goes", false, false)]
    [InlineData("quiet", false, true)]
    [InlineData("dialog", true, true)]
    public async Task A_new_window_says_as_it_comes_whether_it_wants_the_keys(string asked, bool isLeft, bool wantsNone)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "An X server's desktop is Linux's");
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("there");
        await ShownAsync(app, First);
        XHands hands = (XHands)app.Hands;
        hands.Front(First);
        if (isLeft)
        {
            hands.Leave();
            await app.SaysAsync("form deactivated");
            await Waiting.ForAsync(TimeSpan.FromSeconds(2), "a program is left only once none of its windows has been in front for a second", TestContext.Current.CancellationToken);
        }
        hands.Manage(true);
        await app.AskAsync(asked);
        (nint Window, bool WantsNoKeys)? coming = null;
        await Waiting.UntilAsync(() => (coming = hands.Coming()) is not null, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Equal(wantsNone, coming!.Value.WantsNoKeys);
        hands.Manage(false);
        hands.LetCome(coming.Value.Window);
    }

    [Fact]
    public async Task A_window_goes_by_the_apps_own_name_and_icon_and_not_by_what_runs_it()
    {
        const string App = "FormsApp";
        Assert.SkipUnless(OperatingSystem.IsLinux(), "An X server's desktop is Linux's");
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("there");
        await ShownAsync(app, First);
        (string? Class, bool HasIcon) listed = default;
        await Waiting.UntilAsync(() => (listed = ((XHands)app.Hands).Listed(First)).HasIcon, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Equal((App, true), listed);
    }

    /// <summary>What a desktop makes of it is its own: GNOME, seen in a session of its own, shows a note that the window is ready and leaves the icon in its Dash as it is.</summary>
    [Fact]
    public async Task A_window_that_isnt_in_front_asks_the_desktop_for_the_persons_eye_and_takes_it_back()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "An X server's desktop is Linux's");
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("there");
        await ShownAsync(app, First);
        XHands hands = (XHands)app.Hands;
        hands.Front(First);
        hands.HearAsked();
        hands.Leave();
        await app.SaysAsync("form deactivated");
        foreach (bool does in new[] { true, false })
        {
            await app.AskAsync($"flash {(does ? "on" : "off")}");
            bool? asked = null;
            await Waiting.UntilAsync(() => (asked = hands.Asked(First)) is not null, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Equal(does, asked);
        }
        await app.AskAsync("close");
        // No window manager runs here, so nothing marks it, which is said.
        Assert.Contains(await app.ErrorsAsync(), line => line.Contains("FlashWindow", StringComparison.Ordinal));
    }

    /// <summary>A program that draws its own title bar hands the press on it to the system, which moves the window; so does one that is sized by a corner of its own. The bar hears of
    /// the press alone, as on Windows, and of the next one again.</summary>
    [Theory]
    [InlineData("None")]
    [InlineData("Sizable")]
    public async Task A_window_without_a_title_bar_is_moved_and_sized_by_what_the_program_makes_one(string frame)
    {
        const string Left = "Left";
        const int Moves = 8, SizesFootRight = 4;
        Assert.SkipUnless(OperatingSystem.IsLinux(), "An X server's desktop is Linux's");
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("there");
        await app.AskAsync($"bare {frame}");
        SKRectI at = FormsAppRun.Place(await app.SaysAsync("bare there "));
        XHands hands = (XHands)app.Hands;
        // The app says it is there before the server has it on the screen, and a press until then is the root's.
        await Waiting.UntilAsync(() => hands.Shows(at), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        hands.HearAsked();
        List<string> heard = [];
        foreach ((string? bar, int x, int y, int asked) in new[] { ("command", 50, 30, Moves), ("title", 150, 30, Moves), ("command", 50, 30, Moves), (null, at.Width - 14, at.Height - 14, SizesFootRight) })
        {
            await hands.ButtonAsync(Left, down: true, at.Left + x, at.Top + y);
            if (bar is not null)
            {
                await app.SaysAsync($"bar {bar} taken", heard);
            }
            int? along = null;
            await Waiting.UntilAsync(() => (along = hands.AskedAlong()) is not null, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Equal(asked, along);
            await hands.ButtonAsync(Left, down: false, at.Left + x, at.Top + y);
        }
        await app.AskAsync("where");
        await app.SaysAsync("form at ", heard);
        Assert.DoesNotContain(heard, line => line.StartsWith("bar ", StringComparison.Ordinal) && line.EndsWith(" up", StringComparison.Ordinal));
        await app.AskAsync("close");
    }

    /// <summary>An X session gives any program the whole screen; below a Wayland desktop the app has its own windows, black round them, which is said.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_picture_of_the_screen_has_other_programs_windows_in_an_x_session_alone(bool isWayland)
    {
        const int Before = 60, Beyond = 180, Wide = 600, High = 500;
        FormsAppRun.IsWayland.Value = isWayland;
        (FormsAppRun first, FormsAppRun second) = await TwoAsync();
        await using FormsAppRun one = first, two = second;
        await two.Hands.SizeAsync(Other, Wide, High);
        await two.SaysAsync($"form size {Wide},{High}");
        SKRectI place = (await one.Hands.WindowsAsync()).Single(each => each.Title == First).Place;
        string file = Path.Combine(PathNames.Canonical(TestFolders.Create("forms-screen-")), "screen.png");
        // A part of it lies left of the screen and above it.
        await one.AskAsync($"screen {file} -{Before} -{Before}");
        await one.SaysAsync("screen taken");
        using SKBitmap taken = SKBitmap.Decode(file);
        Assert.Equal(SKColors.Black, taken.GetPixel(Before / 2, Before / 2));
        Assert.NotEqual(SKColors.Black, taken.GetPixel(place.Left + Before + 5, place.Bottom + Before - 5));
        Assert.Equal(isWayland, taken.GetPixel(place.Right + Before + Beyond, place.Bottom + Before - 5) == SKColors.Black);
        await one.AskAsync("close");
        Assert.Equal(isWayland ? 1 : 0, (await one.ErrorsAsync()).Count);
    }

    /// <summary>A desktop puts its frame round a window in its own time. Here it takes half a second for the second one, once the first has shown how high a title bar is: that one
    /// stands where the app put it all the same, and not lower by a title bar.</summary>
    [Fact]
    public async Task A_window_whose_frame_comes_late_stands_where_the_app_put_it()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "An X server's desktop is Linux's");
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("there");
        await ShownAsync(app, First);
        XHands hands = (XHands)app.Hands;
        hands.Manage(true);
        foreach ((string place, TimeSpan wait) in new[] { ("300 200", TimeSpan.Zero), ("500 320", TimeSpan.FromSeconds(0.5)) })
        {
            await app.AskAsync($"placed {place}");
            SKRectI wanted = FormsAppRun.Place(await app.SaysAsync("placed at "));
            long begun = System.Diagnostics.Stopwatch.GetTimestamp();
            bool isThere = await Waiting.UntilAsync(() =>
            {
                hands.Frames(wait);
                // For longer than a window may still be getting its frame, as one that stands right may yet be moved.
                return System.Diagnostics.Stopwatch.GetElapsedTime(begun) > TimeSpan.FromSeconds(3) && hands.FramedAt().Contains(wanted);
            }, TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            Assert.True(isThere, $"The app has it at {wanted}, and it stands at {string.Join(" or ", hands.FramedAt())}");
        }
    }

    /// <summary>A Wayland desktop asks the person, once for all the keys the app has asked for as it starts, and what they answered holds from one start to the next: a yes is not
    /// asked again until the app wants another key, and neither is a no, until the app is put among the person's own anew.</summary>
    [Fact]
    public async Task Below_a_wayland_desktop_the_person_is_asked_once_for_all_keys_and_a_no_is_kept()
    {
        const string Letters = "K L M", Second = "ctrl-l", Id = "passenger.forms-app";
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Wayland desktops are Linux's");
        await using StandInPortal? portal = await StandInPortal.StartAsync();
        Assert.SkipWhen(portal is null, "dbus-daemon is not installed, so no bus of the test's own can be made");
        (FormsAppRun.IsWayland.Value, FormsAppRun.Bus.Value) = (true, portal.Address);
        string home = PathNames.Canonical(TestFolders.Create("forms-home-")), own = Published(Id), installed = Path.Combine(home, "data", "applications", $"{Id}.desktop");
        await using (FormsAppRun app = await StartAsync())
        {
            string[] wished = [.. Letters.Split(' ')];
            await AsksAsync(app, wished);
            await QuestionsAsync(1);
            Assert.Equal(Id, portal.App);
            Assert.Equal(["CTRL+k", "CTRL+l", "CTRL+m"], portal.Questions[0].Values.Order(StringComparer.Ordinal));
            await Waiting.UntilAsync(() => portal.Has(Second), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            portal.Press(Second);
            await app.SaysAsync("pressed 2");
            // The next is asked for as one is let go of, and the one that is gone is the desktop's again.
            await LetsGoAsync(app, 2);
            await AsksAsync(app, "N", 4);
            await Waiting.UntilAsync(() => portal.Has("ctrl-n") && !portal.Has(Second), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Equal(["CTRL+k", "CTRL+m", "CTRL+n"], portal.Questions[^1].Values.Order(StringComparer.Ordinal));
        }
        portal.Agrees = false;
        int before = portal.Questions.Count;
        // Refused the first time; the second start asks nobody, which only waiting shows, and the third asks once more, as install.sh has run.
        foreach (int questions in new[] { before + 1, before + 1, before + 2 })
        {
            if (questions > before + 1)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(installed)!);
                File.Copy(Path.Combine(Path.GetDirectoryName(own)!, Path.GetFileName(installed)), installed);
            }
            await using FormsAppRun app = await StartAsync();
            await AsksAsync(app, "O", 1);
            await QuestionsAsync(questions);
            await Waiting.ForAsync(TimeSpan.FromSeconds(3), "an app that would ask again does so within a second of asking for its keys", TestContext.Current.CancellationToken);
            Assert.Equal(questions, portal.Questions.Count);
            ((XHands)app.Hands).Front(First);
            ((XHands)app.Hands).PressTogether("Control_L", "o");
            await app.SaysAsync("pressed 1");
        }

        async Task<FormsAppRun> StartAsync()
        {
            FormsAppRun? run = await FormsAppRun.StartAsync(seen: true, home, [], app: own);
            Assert.SkipWhen(run is null, "Xvfb is not installed, so no X server draws to memory here");
            await run.SaysAsync("there");
            await ShownAsync(run, First);
            return run;
        }

        Task QuestionsAsync(int count) => Waiting.UntilAsync(() => portal.Questions.Count >= count, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }

    /// <summary>An app the person hasn't put among their own has no name for the portal: its keys come to it in front alone, and it is told by what they would come everywhere.</summary>
    [Fact]
    public async Task Below_a_wayland_desktop_an_app_that_isnt_installed_has_its_keys_in_front_and_is_told()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Wayland desktops are Linux's");
        await using StandInPortal? portal = await StandInPortal.StartAsync();
        Assert.SkipWhen(portal is null, "dbus-daemon is not installed, so no bus of the test's own can be made");
        (FormsAppRun.IsWayland.Value, FormsAppRun.Bus.Value) = (true, portal.Address);
        await using FormsAppRun? app = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("there");
        await ShownAsync(app, First);
        await AsksAsync(app, Key, 1);
        await Waiting.UntilAsync(() => portal.Refused > 0, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        ((XHands)app.Hands).Front(First);
        ((XHands)app.Hands).PressTogether(Pressed);
        await app.SaysAsync("pressed 1");
        await app.AskAsync("close");
        Assert.Contains(await app.ErrorsAsync(), line => line.Contains("install.sh", StringComparison.Ordinal));
        Assert.Null(portal.App);
        Assert.Empty(portal.Questions);
    }

    /// <summary>The app in a folder of its own with the desktop entry a publish lays beside it.</summary>
    private static string Published(string id)
    {
        string from = Path.GetDirectoryName(FormsAppRun.Built("FormsApp"))!, folder = PathNames.Canonical(TestFolders.Create("forms-own-"));
        WebLanguagesTests.CopyFolder(from, folder);
        File.WriteAllText(Path.Combine(folder, $"{id}.desktop"), "[Desktop Entry]\nType=Application\nName=Forms app\nExec=true\nStartupWMClass=FormsApp\n");
        return Path.Combine(folder, "FormsApp.dll");
    }

    private static async Task AsksAsync(FormsAppRun app, string[] keys)
    {
        for (int i = 0; i < keys.Length; i++)
        {
            await AsksAsync(app, keys[i], i + 1);
        }
    }

    private static async Task AsksAsync(FormsAppRun app, string key, int number)
    {
        await app.AskAsync($"hotkey {number} {Control} {key}");
        Assert.EndsWith(Taken, await app.SaysAsync($"hotkey {number} "), StringComparison.Ordinal);
    }

    /// <summary>There the X server hears of a key in front of its own windows alone, and holds it all the same until it is let go of.</summary>
    [Fact]
    public async Task A_key_let_go_of_below_a_wayland_desktop_is_free_for_the_next()
    {
        FormsAppRun.IsWayland.Value = true;
        (FormsAppRun first, FormsAppRun second) = await TwoAsync();
        await using FormsAppRun one = first, two = second;
        Assert.Equal(Taken, await TakesAsync(one, 1));
        Assert.Equal(None, await TakesAsync(two, 1));
        await LetsGoAsync(one, 1);
        Assert.Equal(Taken, await TakesAsync(two, 1));
    }
}
