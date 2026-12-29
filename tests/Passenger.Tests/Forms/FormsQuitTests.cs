using System.Globalization;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>A Windows Forms app off Windows that is to end, by a Mac's Quit or by the system, asks the person for what they haven't saved, as on Windows: each form hears FormClosing and may
/// refuse. By a Mac's own menu and its keys on a runner's screen alone.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class FormsQuitTests
{
    private const string ByUser = "form closing UserClosing", BySystem = "form closing WindowsShutDown", Stays = "form stays";

    private const int Terminated = 143;

    private static async Task<FormsAppRun> ThereAsync()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows ends its own apps");
        FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        return app;
    }

    private static async Task AskAsync(FormsAppRun app, string asked, string says)
    {
        await app.AskAsync(asked);
        await app.SaysAsync(says);
    }

    private static async Task QuitAsync(FormsAppRun app) => Assert.Equal("done", await ((UnseenHands)app.Hands).OfDeskAsync("quit"));

    [Fact]
    public async Task A_form_that_refuses_keeps_the_app_as_the_person_quits_and_is_asked_again_the_next_time()
    {
        await using FormsAppRun app = await ThereAsync();
        await AskAsync(app, "beside", "beside shown");
        await AskAsync(app, "keeps 1", "keeps");
        await QuitAsync(app);
        await app.SaysAsync(ByUser);
        await app.SaysAsync(Stays);
        await app.AskAsync("where");
        await app.SaysAsync("there");
        Assert.Contains(await app.Hands.WindowsAsync(), window => window.Title == "Beside");
        await QuitAsync(app);
        await app.SaysAsync(ByUser);
        await app.SaysAsync("form closed UserClosing");
        Assert.Equal(0, await app.EndsAsync());
    }

    [Fact]
    public async Task An_app_with_a_dialog_open_stays_as_the_person_quits()
    {
        await using FormsAppRun app = await ThereAsync();
        SKRectI yes = await DialogAsync(app);
        await QuitAsync(app);
        List<string> said = [];
        await app.Hands.MoveAsync(yes.MidX, yes.MidY);
        await app.SaysAsync("dialog over yes", said);
        await FormsWindowsTests.PressAsync(app.Hands, yes.MidX, yes.MidY);
        await app.SaysAsync("dialog said Yes", said);
        await app.AskAsync("where");
        await app.SaysAsync("there", said);
        Assert.DoesNotContain(ByUser, said);
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    private static async Task<SKRectI> DialogAsync(FormsAppRun app)
    {
        await app.AskAsync("dialog");
        return FormsAppRun.Place(await app.SaysAsync("dialog shown yes at "));
    }

    /// <summary>Many an app hides as its form is closed and lives on by its icon: whoever quits it wants it gone, and it lets the system end it.</summary>
    [Fact]
    public async Task An_app_that_only_hides_as_it_is_closed_ends_as_the_person_quits()
    {
        await using FormsAppRun app = await ThereAsync();
        await AskAsync(app, "hides", "hides");
        await QuitAsync(app);
        await app.SaysAsync("form hidden");
        await app.SaysAsync(BySystem);
        Assert.Equal(0, await app.EndsAsync());
    }

    [Fact]
    public async Task What_the_system_ends_asks_its_forms_first_and_ends_once_they_agree()
    {
        await using FormsAppRun app = await ThereAsync();
        await AskAsync(app, "keeps 1", "keeps");
        app.Terminate();
        await app.SaysAsync(BySystem);
        await app.SaysAsync(Stays);
        await AskAsync(app, "asks-to-close", "asks to close");
        app.Terminate();
        await FormsWindowsTests.UntilAsync(async () => (await app.Hands.WindowsAsync()).Any(window => window.Title == "Leave"), "the app's question is not there");
        await app.Hands.KeyAsync("Y", "y");
        await app.SaysAsync(BySystem);
        await app.SaysAsync("form closed WindowsShutDown");
        Assert.Equal(Terminated, await app.EndsAsync());
        // Of two forms on threads of their own each takes its time over it: the one that waits for its turn goes on meanwhile, and is told as well.
        await using FormsAppRun second = await ThereAsync();
        await AskAsync(second, "both-slow", "both slow");
        second.Terminate();
        Assert.Equal(Terminated, await second.EndsAsync());
        List<string> said = second.Said();
        Assert.Contains("form closed WindowsShutDown", said);
        Assert.Contains("slow form closed", said);
    }

    /// <summary>Many an app saves after its loop, in Main, which on Windows is always run to its end once the last form is closed.</summary>
    [Fact]
    public async Task What_an_app_does_after_its_last_form_is_done_however_it_is_ended()
    {
        foreach ((string way, Func<FormsAppRun, Task> ends, int code) in new (string, Func<FormsAppRun, Task>, int)[]
        {
            ("the person quits", QuitAsync, 0),
            ("the person quits one that only hides its form", async app =>
            {
                await AskAsync(app, "hides", "hides");
                await QuitAsync(app);
            }, 0),
            ("the system ends it", app =>
            {
                app.Terminate();
                return Task.CompletedTask;
            }, Terminated),
        })
        {
            await using FormsAppRun app = await ThereAsync();
            await AskAsync(app, "after", "something after");
            await ends(app);
            int ended = await app.EndsAsync();
            Assert.True(app.Said() is [.., "after the loop", "Main ends"], $"As {way}, the app was ended before it had done what it does after its last form: {string.Join(" | ", app.Said())}");
            Assert.Equal(code, ended);
        }
    }

    /// <summary>One whose Main has returned and that leaves a thread which never ends would stay with nothing to be seen of it.</summary>
    [Fact]
    public async Task An_app_that_leaves_a_thread_behind_ends_as_the_person_quits()
    {
        await using FormsAppRun app = await ThereAsync();
        await AskAsync(app, "leaves", "leaves a thread");
        Assert.Equal("done", await ((UnseenHands)app.Hands).OfDeskAsync("quit 2"));
        await app.SaysAsync("Main ends");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>A program whose first form asks who it is goes on to its own window, in a loop of its own: also as the person quits in the first, as after its close button; but nothing new
    /// comes up in the middle of a sign-out.</summary>
    [Fact]
    public async Task A_form_after_the_last_one_comes_as_the_person_quits_and_not_as_the_system_ends_the_app()
    {
        await using (FormsAppRun app = await ThereAsync())
        {
            await AskAsync(app, "next", "another form after");
            await QuitAsync(app);
            await app.SaysAsync("next shown");
            await FormsWindowsTests.UntilAsync(async () => (await app.Hands.WindowsAsync()).Any(window => window.Title == "Next"), "the form after the last one didn't come up");
            await QuitAsync(app);
            await app.SaysAsync("next loop over");
            Assert.Equal(0, await app.EndsAsync());
        }
        // It is on its way while Main still reads, whatever another thread waits for, and once what opens it has come to a loop that the machine lets run on late.
        foreach ((string after, string says) in new[] { ("loads", "loads after"), ("wakes-late", "wakes late after") })
        {
            await using FormsAppRun late = await ThereAsync();
            await AskAsync(late, after, says);
            await QuitAsync(late);
            List<string> said = [];
            await late.SaysAsync("next shown", said);
            Assert.DoesNotContain("loop beside over", said);
            await FormsWindowsTests.UntilAsync(async () => (await late.Hands.WindowsAsync()).Any(window => window.Title == "Next"), $"with \"{after}\" the form after the last one didn't come up");
            await QuitAsync(late);
            await late.SaysAsync("next loop over");
            Assert.Equal(0, await late.EndsAsync());
        }
        // The main form is told of the end first, and the app goes on from it while another thread's form still takes its time over that.
        await using FormsAppRun ended = await ThereAsync();
        await AskAsync(ended, "slow", "a slow form beside");
        await AskAsync(ended, "next", "another form after");
        ended.Terminate();
        await ended.SaysAsync("next shown");
        Assert.DoesNotContain(await ended.Hands.WindowsAsync(), window => window.Title == "Next");
        await ended.SaysAsync("next loop over");
        Assert.Equal(Terminated, await ended.EndsAsync());
    }

    /// <summary>A form that fails as it saves has saved nothing: it stays, and the app tells the person of its failure as of any other.</summary>
    [Fact]
    public async Task An_app_that_fails_as_it_is_asked_stays()
    {
        await using FormsAppRun app = await ThereAsync();
        await AskAsync(app, "fails-to-close", "fails to close");
        app.Terminate();
        await app.SaysAsync("failed System.IO.IOException");
        await app.AskAsync("where");
        await app.SaysAsync("there");
        Assert.DoesNotContain(app.Said(), line => line.StartsWith("form closed", StringComparison.Ordinal));
    }

    /// <summary>Command with Q is the app's own Ctrl+Q first, where it has one, and quits only where nothing of the app's took it.</summary>
    [Fact]
    public async Task Command_with_Q_is_the_apps_own_first()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Command is a Mac's");
        await using FormsAppRun app = await ThereAsync();
        await OwnFirstAsync(app, () => ((UnseenHands)app.Hands).HeldAsync("Q", "q", "Meta"));
    }

    private static async Task OwnFirstAsync(FormsAppRun app, Func<Task> press)
    {
        await AskAsync(app, "keeps 1", "keeps");
        await press();
        await app.SaysAsync(ByUser);
        await app.SaysAsync(Stays);
        await AskAsync(app, "own-quit", "own quit there");
        await press();
        List<string> said = [];
        await app.SaysAsync("own quit", said);
        await app.AskAsync("where");
        await app.SaysAsync("there", said);
        Assert.DoesNotContain(ByUser, said);
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    [Fact]
    public async Task On_a_runners_Mac_Command_with_Q_and_the_menus_Quit_ask_the_apps_forms()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "Takes the keys of a Mac's own screen, which a runner's alone is for");
        Assert.SkipUnless(MacHands.MayPress && MacHands.MaySee, "macOS lets no test press its keys and see its windows here");
        await using (FormsAppRun app = await FrontAsync())
        {
            await OwnFirstAsync(app, () => ((MacHands)app.Hands).KeyWithAsync("Q", MacHands.Command));
        }
        await using FormsAppRun other = await FrontAsync();
        await AskAsync(other, "keeps 1", "keeps");
        IReadOnlyList<string> menu = ((MacHands)other.Hands).AppMenu();
        Assert.DoesNotContain(menu, item => item.Contains("Avalonia", StringComparison.Ordinal));
        ((MacHands)other.Hands).Choose(menu[^1]);
        await other.SaysAsync(ByUser);
        await other.SaysAsync(Stays);
        await other.AskAsync("where");
        await other.SaysAsync("there");
        ((MacHands)other.Hands).Choose(menu[^1]);
        await other.SaysAsync("form closed UserClosing");
        Assert.Equal(0, await other.EndsAsync());
    }

    /// <summary>An app that didn't listen was ended by it at once, whatever its forms would have said.</summary>
    [Fact]
    public async Task On_a_runners_Mac_the_Docks_Quit_asks_the_apps_forms()
    {
        // The Dock names one that isn't published by what runs it.
        const string InDock = "dotnet";
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "Quits an app in a Mac's own Dock, which a runner's alone is for");
        Assert.SkipUnless(MacHands.MayPress && MacHands.MaySee, "macOS lets no test press its keys and see its windows here");
        await using FormsAppRun app = await FrontAsync();
        await AskAsync(app, "keeps 1", "keeps");
        await MacHands.QuitInDockAsync(InDock);
        await app.SaysAsync(ByUser);
        await app.SaysAsync(Stays);
        await MacHands.QuitInDockAsync(InDock);
        await app.SaysAsync("form closed UserClosing");
        Assert.Equal(0, await app.EndsAsync());
    }

    private static async Task<FormsAppRun> FrontAsync()
    {
        FormsAppRun app = await FormsAppRun.OnScreenAsync();
        await app.SaysAsync("there");
        await ((MacHands)app.Hands).FrontAsync();
        return app;
    }
}
