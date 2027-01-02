using System.Globalization;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>How a form's window stands on its system: how small and large it is let be, its icon, large, small and alone on the screen by the system and by the app, with one it owns, and
/// beside a second thread's. Steps of the test that has the windows. Where no window manager runs (an X server alone) what the window tells one is all there is.</summary>
internal static partial class WindowStands
{
    private const string Fixed = "Fixed", Owned = "Owned";

    /// <summary>What a form says of itself: its state, where what is in it stands, and the screen without the system's bars and with them.</summary>
    private sealed record Said(string State, SKRectI Place, SKRectI Free, SKRectI Whole);

    [GeneratedRegex(@"-?\d+,-?\d+,\d+,\d+")]
    private static partial Regex Places();

    private static async Task<Said> SaysAsync(FormsAppRun app)
    {
        await app.AskAsync("stands say");
        string line = await app.SaysAsync("stands ");
        SKRectI[] places = [.. Places().Matches(line).Select(each => FormsAppRun.Place(each.Value))];
        Assert.True(places.Length == 3, $"the app says not where it stands, but: {line}");
        return new Said(line.Split(' ')[1], places[0], places[1], places[2]);
    }

    /// <summary>Waits until the form says it stands so, and the window is as large as the form then.</summary>
    private static async Task<Said> StoodAsync(FormsAppRun app, string title, string state, Func<Said, bool>? too = null)
    {
        Said said = null!;
        IReadOnlyList<SystemWindow> windows = [];
        await FormsWindowsTests.UntilAsync(async () =>
        {
            said = await SaysAsync(app);
            windows = await app.Hands.WindowsAsync();
            return said.State == state && (state == "Minimized" || windows.Any(window => window.Title == title && window.Place.Size == said.Place.Size)) && too?.Invoke(said) != false;
        }, () => $"the form is not {state} as its window is, or not where it was: it says {said}, and the windows are {string.Join(", ", windows)}");
        return said;
    }

    /// <summary>Holds each part whatever became of the one before it, the window put back between them.</summary>
    private static Task EachAsync(FormsAppRun app, IEnumerable<Func<Task>> parts) => Assert.MultipleAsync([.. parts.Select(part => (Func<Task>)(async () =>
    {
        try
        {
            await part();
        }
        catch (Exception failed) when (failed is not OperationCanceledException)
        {
            // A system may still be at what the part asked for, as a Mac is on its way into full screen, and passes over what is asked meanwhile.
            TimeSpan rest = TimeSpan.FromSeconds(3);
            await Waiting.ForAsync(rest, "the window ends what it is at", TestContext.Current.CancellationToken);
            await app.AskAsync("state Normal");
            await app.AskAsync("size 380 300");
            await app.SaysAsync("sized ");
            await app.AskAsync("stands let-go");
            await app.SaysAsync("stands let go");
            await Waiting.ForAsync(rest, "the window comes to rest", TestContext.Current.CancellationToken);
            throw;
        }
    }))]);

    public static Task HoldAsync(FormsAppRun app, string title)
    {
        List<Func<Task>> parts = [() => LimitsAsync(app, title)];
        if (app.Hands is XHands x)
        {
            parts.Add(() => Flow.StepAsync("the icon a form is given is its window's", async () =>
            {
                const uint Green = 0xFF0AC81E;
                await app.AskAsync("stands icon");
                await app.SaysAsync("stands with its icon");
                await FormsWindowsTests.UntilAsync(() => Task.FromResult(x.IconColor(title) == Green), () => $"the window's icon is of the color {x.IconColor(title):X8}");
            }));
        }
        if (app.Hands.HasManager)
        {
            parts.Add(() => StatesAsync(app, title));
        }
        parts.AddRange([() => OwnedAsync(app, title), () => AsideAsync(app)]);
        return EachAsync(app, parts);
    }

    private static async Task OwnedAsync(FormsAppRun app, string title)
    {
        await Flow.StepAsync("a form owned by another stands over it, and goes and comes with it", async () =>
        {
            await app.AskAsync("stands owned");
            await app.SaysAsync("stands owned ");
            await FormsWindowsTests.UntilAsync(async () => (await app.Hands.WindowsAsync()).Any(window => window.Title == Owned), "the owned form has no window");
            if (app.Hands is XHands server)
            {
                Assert.Equal(title, server.Over(Owned));
                // It is a tool window, whose frame has neither button on Windows.
                Assert.Equal((true, false), (server.CanChange(title), server.CanChange(Owned)));
            }
            if (app.Hands is MacHands mac)
            {
                Assert.Equal((false, false), mac.CanPress(Owned));
                await app.Hands.StateAsync(title, "Minimized");
                await StoodAsync(app, title, "Minimized");
                await FormsWindowsTests.UntilAsync(async () => (await app.Hands.WindowsAsync()).All(window => window.Title != Owned), "the owned form stays once its owner is small");
                await app.Hands.StateAsync(title, "Normal");
                await StoodAsync(app, title, "Normal");
                await FormsWindowsTests.UntilAsync(async () => (await app.Hands.WindowsAsync()).Any(window => window is { Title: Owned, State: "Normal" }), "the owned form is not back with its owner");
                await app.Hands.StateAsync(title, "Minimized");
                await StoodAsync(app, title, "Minimized");
                await app.AskAsync("stands hide");
                await app.SaysAsync("stands hidden");
                await app.Hands.StateAsync(title, "Normal");
                await StoodAsync(app, title, "Normal");
                await Waiting.ForAsync(TimeSpan.FromSeconds(1), "one that comes back does so by now", TestContext.Current.CancellationToken);
                Assert.DoesNotContain(await app.Hands.WindowsAsync(), window => window.Title == Owned);
            }
            await LetGoAsync(app, Owned);
        });
    }

    private static async Task AsideAsync(FormsAppRun app)
    {
        await Flow.StepAsync("a second thread's form is used while the first thread's waits for its dialog", async () =>
        {
            await app.AskAsync("stands aside");
            SKRectI aside = FormsAppRun.Place(await app.SaysAsync("aside shown yes at "));
            await app.AskAsync("dialog");
            SKRectI yes = FormsAppRun.Place(await app.SaysAsync("dialog shown yes at "));
            await FrontAsync("Asking");
            // Pressed where it has nothing, it comes to the front.
            await FormsWindowsTests.PressAsync(app.Hands, aside.Left - 8, aside.Bottom + 6);
            await FrontAsync("Aside");
            if (app.Hands.HasManager)
            {
                await app.Hands.KeyAsync("Y", "y");
                await app.SaysAsync("aside yes");
            }
            else
            {
                // Nobody gives the window that is pressed the keys.
                await PressedAsync(app, aside, "aside over yes", "aside yes");
            }
            await app.SaysAsync("aside ends");
            await PressedAsync(app, yes, "dialog over yes", "dialog yes");
            await app.SaysAsync("dialog said Yes");

            async Task FrontAsync(string form)
            {
                string said = string.Empty;
                await FormsWindowsTests.UntilAsync(async () =>
                {
                    await app.AskAsync("stands front");
                    return (said = await app.SaysAsync("stands in front")).EndsWith(form, StringComparison.Ordinal);
                }, () => $"{form} is not in front: {said}");
            }
        });
    }

    private static async Task PressedAsync(FormsAppRun app, SKRectI part, string over, string pressed)
    {
        await app.Hands.MoveAsync(part.MidX, part.MidY);
        await app.SaysAsync(over);
        await FormsWindowsTests.PressAsync(app.Hands, part.MidX, part.MidY);
        await app.SaysAsync(pressed);
    }

    private static async Task LetGoAsync(FormsAppRun app, string title)
    {
        await app.AskAsync("stands let-go");
        await app.SaysAsync("stands let go");
        await FormsWindowsTests.UntilAsync(async () => (await app.Hands.WindowsAsync()).All(window => window.Title != title), $"\"{title}\" stays once its form is closed");
    }

    private static async Task LimitsAsync(FormsAppRun app, string title)
    {
        IHands hands = app.Hands;
        await Flow.StepAsync("a window is made no smaller and no larger than its form allows, and one of one size not at all", async () =>
        {
            await app.AskAsync("stands limits");
            await app.SaysAsync("stands limited ");
            await app.AskAsync("stands fixed");
            SKRectI one = FormsAppRun.Place(await app.SaysAsync("stands fixed "));
            await FormsWindowsTests.UntilAsync(async () => (await hands.WindowsAsync()).Any(window => window.Title == Fixed && window.Place.Size == one.Size), "the form of one size has no window of that size");
            if (hands is XHands x)
            {
                // A form is asked for its limits as its window is sized.
                await hands.SizeAsync(title, 390, 310);
                await FormsWindowsTests.UntilAsync(() => Task.FromResult(x.Limits(title) == (260, 210, 440, 350)), () => $"the window says of its limits {x.Limits(title)}");
                await FormsWindowsTests.UntilAsync(() => Task.FromResult(x.Limits(Fixed) == (one.Width, one.Height, one.Width, one.Height)), () => $"the window of one size says of its limits {x.Limits(Fixed)}, and is {one.Size}");
            }
            if (hands is MacHands mac)
            {
                Assert.Equal((false, false), mac.CanPress(Fixed));
                await hands.SizeAsync(Fixed, one.Width + 100, one.Height + 80);
                Assert.Equal(one.Size, (await hands.WindowsAsync()).Single(window => window.Title == Fixed).Place.Size);
            }
            Func<bool>? closes = hands switch { MacHands ofMac => () => ofMac.CanClose(Fixed), XHands ofX => () => ofX.CanClose(Fixed), _ => null };
            foreach (bool box in closes is null ? [] : (bool[])[false, true])
            {
                await app.AskAsync($"stands box-{(box ? "on" : "off")}");
                await app.SaysAsync("stands with a control box ");
                await FormsWindowsTests.UntilAsync(() => Task.FromResult(closes!() == box), $"a form {(box ? "with" : "without")} a control box has a window whose frame {(box ? "doesn't close" : "closes")} it");
            }
            await LetGoAsync(app, Fixed);
            if (hands is MacHands)
            {
                await hands.SizeAsync(title, 700, 600);
                await StoodAsync(app, title, "Normal", said => said.Place.Size == new SKSizeI(440, 350));
                await hands.SizeAsync(title, 100, 100);
                await StoodAsync(app, title, "Normal", said => said.Place.Size == new SKSizeI(260, 210));
            }
            await app.AskAsync("stands free");
            await app.SaysAsync("stands free");
            await app.AskAsync("size 380 300");
            await app.SaysAsync("sized 380,300");
            await StoodAsync(app, title, "Normal", said => said.Place.Size == new SKSizeI(380, 300));
        });
    }

    /// <summary>Each state by the system and by the app, with the form where it was after each.</summary>
    private static async Task StatesAsync(FormsAppRun app, string title)
    {
        IHands hands = app.Hands;
        await Flow.StepAsync("a window goes small, large and alone on the screen by the system's hand and by the app's, and is itself again after each", async () =>
        {
            await app.AskAsync("stands follow");
            await app.SaysAsync("stands followed");
            await EachAsync(app,
            [
                .. new[] { ("Minimized", "Minimized"), ("FullScreen", "Maximized"), ("Maximized", "Maximized"), ("FullScreen", "Maximized") }.Select(each => (Func<Task>)(() => BySystemAsync(each.Item1, each.Item2))),
                .. new[] { "Minimized", "Maximized" }.Select(state => (Func<Task>)(() => ByAppAsync(state))),
            ]);

            async Task BySystemAsync(string state, string tells)
            {
                Said before = await StoodAsync(app, title, "Normal");
                string kept = await KeptAsync();
                // Told of no move while it settles, a window at rest is what a person makes large.
                await Waiting.ForAsync(TimeSpan.FromSeconds(1.2), "the window comes to rest", TestContext.Current.CancellationToken);
                await hands.StateAsync(title, state);
                Said large = await StoodAsync(app, title, tells);
                Assert.Equal((state, kept), (state, await KeptAsync()));
                if (state == "FullScreen")
                {
                    // Windows knows of no such state by the system's hand: it is large to the form, and has all of the screen.
                    Assert.True(large.Place.Size == large.Whole.Size, string.Create(CultureInfo.InvariantCulture, $"alone on the screen the form is {large.Place}, of {large.Whole}"));
                }
                await AgainAsync(before, $"{state} by the system", byApp: state == "Minimized");
            }

            async Task ByAppAsync(string state)
            {
                Said before = await StoodAsync(app, title, "Normal");
                await app.AskAsync($"state {state}");
                Said large = await StoodAsync(app, title, state);
                if (state == "Maximized")
                {
                    // macOS' own large goes some points below what it says is free.
                    Assert.True(large.Place.Width == large.Free.Width && large.Place.Bottom >= large.Free.Bottom && large.Place.Bottom <= large.Whole.Bottom, $"made large the form is {large.Place}, of {large.Free}");
                }
                await AgainAsync(before, $"{state} by the app", byApp: state == "Maximized");
            }

            async Task AgainAsync(Said before, string from, bool byApp)
            {
                await WentAsync();
                await (byApp ? app.AskAsync("state Normal") : hands.StateAsync(title, "Normal"));
                await StoodAsync(app, title, "Normal", said => said.Place == before.Place);
                string went = await WentAsync(), place = string.Create(CultureInfo.InvariantCulture, $"{before.Place.Left},{before.Place.Top},{before.Place.Width},{before.Place.Height}");
                Assert.True(went.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(each => each == place), $"on its way back to {place} from {from} the form is told of {went}, which an app that remembers its place would keep");
            }

            async Task<string> KeptAsync()
            {
                await app.AskAsync("stands keeps");
                return await app.SaysAsync("stands kept at ");
            }

            async Task<string> WentAsync()
            {
                const string Says = "stands went:";
                await app.AskAsync("stands went");
                return (await app.SaysAsync(Says))[Says.Length..];
            }
        });
    }
}
