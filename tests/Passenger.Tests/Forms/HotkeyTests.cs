namespace Passenger.Tests.Forms;

/// <summary>Keys an app hears of wherever the person is (RegisterHotKey), on an X server's own keyboard with a second app beside it. A Mac's are the real system's, which
/// no test presses.</summary>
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
        await Waiting.UntilAsync(async () => (await two.Hands.WindowsAsync()).Any(each => each.Title == Other), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        return (one, two);
    }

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
