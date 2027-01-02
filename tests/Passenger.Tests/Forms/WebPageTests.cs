using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Passenger.Core;
using Passenger.TestTables;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>A Windows Forms app's WebBrowser off Windows: Microsoft's own control over Passenger's answers for Internet Explorer's objects, its page shown by a web view
/// nobody sees (tests/FormsUnseen).</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class WebPageTests
{
    private static UnseenHands Hands(FormsAppRun app) => (UnseenHands)app.Hands;

    /// <summary>Most forms give their page in the constructor, long before there is a window for it to lie in.</summary>
    [Fact]
    public async Task A_page_given_before_its_form_is_shown_lies_in_the_forms_window_and_is_told_of()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows it by Internet Explorer's own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, "pages", "stays"))!;
        await app.SaysAsync("there about:blank 'Words' Complete");
        Assert.Equal("about:blank;20,30,300,200;True", await Hands(app).OfDeskAsync("page"));
    }

    [Fact]
    public async Task A_page_is_shown_where_its_control_is_and_leaves_for_nowhere_the_app_refuses()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows it by Internet Explorer's own");
        string home = PathNames.Canonical(TestFolders.Create("forms-web-")), page = Path.Combine(home, "next.html");
        File.WriteAllText(page, "<title>Next</title>Further");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home, ["pages", "stays"]))!;
        List<string> before = [];
        Assert.Equal("there about:blank 'Words' Complete back False text <title>Words</title>Hello", await app.SaysAsync("there ", before));
        // As on Windows a text goes on the empty page, which the control goes to first.
        Assert.Equal(["leaving for about:blank", "at about:blank", "at about:blank"], before);
        Assert.Equal("about:blank;20,30,300,200;True", await Hands(app).OfDeskAsync("page"));

        await Hands(app).OfDeskAsync("page go https://example.org/");
        Assert.Contains("refused", await app.SaysAsync("leaving for https://example.org/"), StringComparison.Ordinal);
        await Hands(app).OfDeskAsync("page new https://example.org/");
        await app.SaysAsync("a window asked for");
        Assert.StartsWith("about:blank;", await Hands(app).OfDeskAsync("page"), StringComparison.Ordinal);

        await Hands(app).OfDeskAsync($"page go {new Uri(page)}");
        Assert.Equal("there next.html 'Next' Complete back False text <title>Next</title>Further", await app.SaysAsync("there "));
    }

    /// <summary>The app's thread waits for the page's answer while the page asks the app whether it may go: neither waits for ever.</summary>
    [Fact]
    public async Task A_page_that_asks_the_app_while_the_app_waits_for_the_page_is_answered()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows it by Internet Explorer's own");
        string home = PathNames.Canonical(TestFolders.Create("forms-web-")), page = Path.Combine(home, "next.html");
        File.WriteAllText(page, "Further");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home, ["pages", "stays"]))!;
        await app.SaysAsync("there ");
        await Hands(app).OfDeskAsync($"page go {new Uri(page)}");
        await app.SaysAsync("there next.html");
        await Hands(app).OfDeskAsync("page asks https://example.org/");
        SystemWindow form = (await Hands(app).WindowsAsync()).Single(window => window.Title == "Web");
        (int x, int y) = (form.Place.Left + 40, form.Place.Top + 260);
        await Hands(app).MoveAsync(x, y);
        await Hands(app).ButtonAsync("Left", down: true, x, y);
        await Hands(app).ButtonAsync("Left", down: false, x, y);
        List<string> before = [];
        await app.SaysAsync("leaving for https://example.org/, refused", before);
        // Answered only once its own question had run out of time, what the page said would come first.
        Assert.Empty(before);
        await app.SaysAsync("the page is of ");
    }

    /// <summary>A page waits for what it calls. A method that looks into that same page before it returns is answered too, by a page that waits for it.</summary>
    [Fact]
    public async Task A_page_calls_the_apps_object_which_may_look_into_the_page_meanwhile_and_no_other_may()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows it by Internet Explorer's own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, "pages", "called"))!;
        await app.SaysAsync("there ");
        foreach ((string asked, string told) in new[]
        {
            ("{\"call\":\"greet\",\"with\":[\"Ada\",2]}", "{\"value\":\"Hello Ada Hello Ada\"}"),
            ("{\"call\":\"title\"}", "{\"value\":\"Words\"}"),
            ("{\"get\":\"till\"}", "{\"value\":3}"),
            ("{\"set\":\"Till\",\"with\":[4]}", "{\"value\":null}"),
            ("{\"get\":\"till\"}", "{\"value\":4}"),
            ("{\"call\":\"fails\"}", "{\"failed\":\"no till is open\"}"),
        })
        {
            Assert.Equal(told, await Hands(app).OfDeskAsync($"page calls {asked}"));
        }
        foreach (string none in new[] { "secret", "gettype" })
        {
            Assert.StartsWith("{\"failed\"", await Hands(app).OfDeskAsync($"page calls {{\"call\":\"{none}\"}}"), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_page_of_an_app_that_gives_it_no_object_calls_nothing()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows it by Internet Explorer's own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, "pages", "stays"))!;
        await app.SaysAsync("there ");
        Assert.StartsWith("{\"failed\"", await Hands(app).OfDeskAsync("page calls {\"call\":\"greet\"}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_goes_on_where_the_system_has_nothing_to_show_a_page_with_and_what_is_missing_is_named()
    {
        const string Package = "WebKitGTK 4.1";
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows it by Internet Explorer's own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        await Hands(app).OfDeskAsync($"page lacks {Package}");
        await app.AskAsync("web <title>Words</title>Hello");
        await app.SaysAsync("there about:blank '' Complete");
        await app.AskAsync("web-go about:blank");
        await app.SaysAsync("there about:blank '' Complete");
        await app.AskAsync("close");
        Assert.Contains(await app.ErrorsAsync(), line => line.Contains(Package, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_form_closed_as_its_page_is_there_ends_the_app()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows it by Internet Explorer's own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, "pages", "closes"))!;
        await app.SaysAsync("form ends");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>In a real web view, WebKitGTK's on an X server or a runner Mac's: a page finds nothing in its window that a frame made this moment hasn't, and neither of the two
    /// things Avalonia puts in every page for a program to be called by.</summary>
    [Fact]
    public async Task A_page_sees_nothing_of_ours_nor_of_what_shows_it()
    {
        const string Nothing = "none, undefined, undefined";
        string page = Path.Combine(PathNames.Canonical(TestFolders.Create("forms-web-")), "looks.html");
        await File.WriteAllTextAsync(page, """
            <title>-</title><body><script>(function(){
            var frame = document.createElement('iframe'); document.body.appendChild(frame);
            var plain = new Set(Object.getOwnPropertyNames(frame.contentWindow)), more = Object.getOwnPropertyNames(window).filter(function (name) { return !plain.has(name) && isNaN(name); });
            document.title = [more.join(' ') || 'none', typeof window.invokeCSharpAction, typeof (window.webkit && window.webkit.messageHandlers && window.webkit.messageHandlers.postAvWebViewMessage || undefined)].join(', ');
            })();</script></body>
            """, TestContext.Current.CancellationToken);
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync($"web-do go {new Uri(page)}");
        Assert.Contains($"'{Nothing}'", await app.SaysAsync("there file:"), StringComparison.Ordinal);
    }

    /// <summary>A page no window shows is there all the same, in a real web view: on the control's own thread, gone to from a thread of the pool, which takes no messages, and put on a form later, where it goes on as it
    /// is and isn't loaded again (#4342). An event the app raises in it is heard before the call comes back, as in Internet Explorer,
    /// and its markup is in the ways the app is set to (#4006).</summary>
    [Fact]
    public async Task A_page_that_no_window_shows_is_there_all_the_same()
    {
        bool isMac = SkipWithoutView();
        string page = Path.Combine(PathNames.Canonical(TestFolders.Create("forms-web-")), "unseen.html");
        await File.WriteAllTextAsync(page, "<html><body>test</body></html>", TestContext.Current.CancellationToken);
        await Cases.EachAsync<(string Name, string Way, string[] Says)>([("on its own thread", "own", ["there 1, reads test, as wide as its control True", "its tags in capitals", "ends"]), ("from a thread of the pool", "pool", ["there 1, reads test, as wide as its control True", "its tags in capitals", "ends"]),
            ("on a form later", "later", ["there 1, reads test, as wide as its control True", "its tags in capitals", "on its form reads changed, there 1, as wide as its control True", "ends"]),
            ("raising events itself", "raises", ["raised, heard a click", "called, heard a click", "raised below it, heard one of the document's", "busy, held for a while, heard 0", "heard late 1", "ends"]),
            ("set to later ways in the registry", "version-11", ["there 1, reads test, as wide as its control True", "its tags in small letters", "ends"])], async row =>
        {
            string[] arguments = ["unseen-page", page, row.Way];
            await using FormsAppRun? app = isMac ? await FormsAppRun.OnScreenAsync(arguments) : await FormsAppRun.StartAsync(seen: true, arguments);
            Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
            List<string> before = [];
            foreach (string says in row.Says)
            {
                Assert.Equal(says, await app.SaysAsync(says, before));
            }
            Assert.DoesNotContain("given up", before);
        }, row => row.Name);
    }

    private static bool SkipWithoutView()
    {
        bool isMac = OperatingSystem.IsMacOS() && TestRun.OnRunner;
        Assert.SkipUnless(isMac || (OperatingSystem.IsLinux() && NativeLibrary.TryLoad("libwebkit2gtk-4.1.so.0", out _)), "Needs a web view of the system's, on a runner's screen or an X server of the test's");
        return isMac;
    }

    /// <summary>An app with a page in a web view of the system's, WebKitGTK's on an X server or a runner Mac's.</summary>
    private static async Task<FormsAppRun> InAViewAsync()
    {
        bool isMac = SkipWithoutView();
        FormsAppRun? app = isMac ? await FormsAppRun.OnScreenAsync() : await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(app is null, "Xvfb is not installed, so no X server draws to memory here");
        await app.SaysAsync("there");
        await app.AskAsync("web-tries");
        await app.SaysAsync("there about:blank");
        return app;
    }

    /// <summary>A page for signing in tells its app what came of it by its title, long after it is there.</summary>
    [Fact]
    public async Task A_page_that_gives_itself_another_title_is_heard()
    {
        string page = Path.Combine(PathNames.Canonical(TestFolders.Create("forms-web-")), "signs.html");
        await File.WriteAllTextAsync(page, """
            <title>Sign in</title><script>addEventListener('load', function () { setTimeout(function () { document.title = 'Success code=4711'; }, 500); });</script>
            """, TestContext.Current.CancellationToken);
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync("web-do titles");
        await app.SaysAsync("did titles");
        await app.AskAsync($"web-do go {new Uri(page)}");
        Assert.Contains("'Sign in'", await app.SaysAsync("there file:"), StringComparison.Ordinal);
        await app.SaysAsync("titled 'Success code=4711' and 'Success code=4711'");
    }

    /// <summary>Two pages that give themselves another title five times a second, each in a view of its own, one of which goes in the middle of it, as the app does with the other still there.</summary>
    [Fact]
    public async Task The_titles_of_two_pages_are_heard_each_by_its_own_and_one_may_go_as_it_is_heard()
    {
        string page = Path.Combine(PathNames.Canonical(TestFolders.Create("forms-web-")), "ticks.html");
        await File.WriteAllTextAsync(page, """
            <title>still</title><script>var at = 0; setInterval(function () { document.title = location.hash.slice(1) + ' ' + ++at; }, 200);</script>
            """, TestContext.Current.CancellationToken);
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync("web-do titles");
        await app.AskAsync($"web-do go {new Uri(page)}#first");
        await app.SaysAsync("titled 'first ");
        for (int round = 0; round < 2; round++)
        {
            await app.AskAsync($"web-do second {new Uri(page)}#other");
            await app.SaysAsync("second titled 'other ");
            List<string> beside = [];
            await app.SaysAsync("titled 'first ", beside);
            await app.SaysAsync("second titled 'other ", beside);
            Assert.DoesNotContain(beside, line => line.StartsWith("titled 'other", StringComparison.Ordinal) || line.StartsWith("second titled 'first", StringComparison.Ordinal));
            await app.AskAsync("web-do second-off");
            await app.SaysAsync("did second-off");
            List<string> after = [];
            await app.SaysAsync("titled 'first ", after);
            await app.SaysAsync("titled 'first ", after);
            Assert.DoesNotContain(after, line => line.StartsWith("second titled", StringComparison.Ordinal));
        }
        await app.AskAsync($"web-do second {new Uri(page)}#other");
        await app.SaysAsync("second titled 'other ");
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>Each element was asked for with all of them, twice, so a page of a few thousand held its app for minutes.</summary>
    [Fact]
    public async Task An_app_goes_through_the_elements_of_a_large_page()
    {
        const int Links = 5_000;
        string page = Path.Combine(PathNames.Canonical(TestFolders.Create("forms-web-")), "links.html");
        string links = string.Concat(Enumerable.Range(0, Links).Select(i => $"<a href=\"#{i}\">{i}</a> "));
        await File.WriteAllTextAsync(page, $$"""
            <title>links</title><body>{{links}}<p id="last"></p><script>
            var through = 0;
            for (const name of ['map', 'slice']) { const does = Array.prototype[name]; Array.prototype[name] = function () { const gives = Reflect.apply(does, this, arguments); through += gives.length; return gives; }; }
            function asked() { return through; }
            function more() { var a = document.createElement('a'); a.href = '#'; a.id = 'new'; document.body.appendChild(a); }</script></body>
            """, TestContext.Current.CancellationToken);
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync($"web-do go {new Uri(page)}");
        await app.SaysAsync("there file:");
        await app.AskAsync("web-do elements");
        string[] told = (await app.SaysAsync("elements ")).Split(" through ");
        Assert.Equal($"elements {Links} 1 {Links + 1} new", told[0]);
        // The page counts the elements it gave: each a few times over, where all of them for every one asked for are some ten thousand times as many.
        Assert.InRange(long.Parse(told[1], CultureInfo.InvariantCulture), 1, Links * 20);
    }

    /// <summary>A site's own pages say what they may load and from where, and one that may ask nothing of anybody still has the object its app gives it.</summary>
    [Fact]
    public async Task A_page_that_may_ask_nothing_of_anybody_calls_the_app()
    {
        string page = Path.Combine(PathNames.Canonical(TestFolders.Create("forms-web-")), "strict.html");
        await File.WriteAllTextAsync(page, """
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline' 'unsafe-eval'"><title>asks</title><script>
            var seen = window.external.Title(); document.title = [window.external.Greet('Ada', 2), seen, window.external.Till].join('|');
            </script>
            """, TestContext.Current.CancellationToken);
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync("web-do object");
        await app.SaysAsync("did object");
        await app.AskAsync($"web-do go {new Uri(page)}");
        Assert.Contains("'Hello Ada Hello Ada|asks|3'", await app.SaysAsync("there file:"), StringComparison.Ordinal);
    }

    /// <summary>Apps hand whole documents and pictures over so, with whatever letters are in them.</summary>
    [Fact]
    public async Task A_page_hands_its_app_a_long_text_and_has_one_as_long_back()
    {
        const int Long = 1 << 20;
        const string Ends = "\"\r\n\\\0\U0001F600'";
        string page = Path.Combine(PathNames.Canonical(TestFolders.Create("forms-web-")), "long.html");
        await File.WriteAllTextAsync(page, $$"""
            <title>asks</title><script>
            var ends = {{JsonSerializer.Serialize(Ends)}}, text = ends + 'x'.repeat({{Long}}) + ends, back = window.external.Back(text);
            document.title = [back.length, back === text].join('|');
            </script>
            """, TestContext.Current.CancellationToken);
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync("web-do object");
        await app.SaysAsync("did object");
        await app.AskAsync($"web-do go {new Uri(page)}");
        string codes = string.Join('.', Ends.Select(letter => (int)letter));
        Assert.Equal($"came {Long + (2 * Ends.Length)} {codes} {codes}", await app.SaysAsync("came "));
        Assert.Contains($"'{Long + (2 * Ends.Length)}|true'", await app.SaysAsync("there file:"), StringComparison.Ordinal);
    }

    /// <summary>The web view is the system's own and lies over all the app draws, so it is told what of it shows: none of it where a control is in front, as a word that the page
    /// is on its way.</summary>
    [Fact]
    public async Task A_page_shows_beside_the_controls_in_front_of_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows it by Internet Explorer's own");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        await app.SaysAsync("there");
        await app.AskAsync("web-tries");
        await app.SaysAsync("there about:blank");
        Assert.Equal("whole", await Hands(app).OfDeskAsync("page parts"));
        await app.AskAsync("web-do over");
        int[] page = [.. (await app.SaysAsync("did over: page ")).Split(' ')[3].Split('x').Select(each => int.Parse(each, CultureInfo.InvariantCulture))];
        await WaitForAsync($"0,0,{page[0]},60 0,60,50,40 150,60,{page[0] - 150},40 0,100,{page[0]},{page[1] - 100}");
        await app.AskAsync("web-do over-off");
        await WaitForAsync("whole");

        async Task WaitForAsync(string parts)
        {
            string told = string.Empty;
            Assert.True(await Waiting.UntilAsync(async () => (told = await Hands(app).OfDeskAsync("page parts")) == parts, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"of the page shows {told}, not {parts}");
        }
    }

    /// <summary>As the page is seen again once the control has gone: what looks at the screen is an X server's own picture.</summary>
    [Fact]
    public async Task A_control_in_front_of_a_page_is_seen_and_takes_its_presses()
    {
        const uint Lime = 0x00FF00;
        Assert.SkipWhen(OperatingSystem.IsMacOS() && TestRun.OnRunner && !MacHands.MayPress, "macOS lets no test press its mouse here");
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync("web-do over-off");
        SKRectI bare = FormsAppRun.Place(await app.SaysAsync("over at "));
        uint before = 0;
        // Of the page's own colors, none has as much red as blue there, as all the grounds have it lies on.
        await SeesAsync(color => (before = color) >> 16 != (color & 0xFF), "the page isn't drawn", bare);
        await app.AskAsync("web-do over");
        SKRectI over = FormsAppRun.Place(await app.SaysAsync("over at "));
        await app.SaysAsync("did over");
        // The view is cut once it has been laid out, a moment after the control is there: a press before that is the page's.
        Assert.True(await Waiting.UntilAsync(async () =>
        {
            await app.Hands.ButtonAsync("Left", down: true, over.MidX, over.MidY);
            await app.Hands.ButtonAsync("Left", down: false, over.MidX, over.MidY);
            return app.Said().Contains("over pressed");
        }, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "the page takes the presses on what lies in front of it");
        await SeesAsync(color => color == Lime, "the control in front of the page isn't seen", over);
        await app.AskAsync("web-do over-off");
        await SeesAsync(color => color == before, "the page isn't drawn again where the control was", over);

        async Task SeesAsync(Func<uint, bool> holds, string consequence, SKRectI place)
        {
            if (app.Hands is XHands hands)
            {
                uint seen = 0;
                Assert.True(await Waiting.UntilAsync(() => holds(seen = hands.ColorAt(place.MidX, place.Bottom - 3)), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"{consequence}: {seen:X6}");
            }
        }
    }

    /// <summary>A field docked below a page, which Avalonia's web view took the presses of, seen though it was.</summary>
    [Fact]
    public async Task A_field_below_a_page_takes_its_presses()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS() && TestRun.OnRunner && !MacHands.MayPress, "macOS lets no test press its mouse here");
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync("web-do field");
        await PressFieldAsync(app, FormsAppRun.Place(await app.SaysAsync("field at ")));
    }

    /// <summary>Presses the field until it hears it: the page is cut a moment after the field is there, and a press before that is the page's.</summary>
    private static async Task PressFieldAsync(FormsAppRun app, SKRectI field)
    {
        int pressed = Pressed();
        Assert.True(await Waiting.UntilAsync(async () =>
        {
            await app.Hands.ButtonAsync("Left", down: true, field.MidX, field.MidY);
            await app.Hands.ButtonAsync("Left", down: false, field.MidX, field.MidY);
            // Longer than a double click takes.
            return await Waiting.UntilAsync(() => Pressed() > pressed, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        }, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "the field below the page is never pressed");

        int Pressed() => app.Said().Count(said => said == "field pressed");
    }

    /// <summary>X11 gives a key to the window under the pointer, a page's among them, so what was typed in a field went to the page the pointer had come to rest on (#4325).</summary>
    [Fact]
    public async Task What_is_typed_in_a_field_goes_there_with_the_pointer_over_the_page()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS() && TestRun.OnRunner && !MacHands.MayPress, "macOS lets no test press its mouse here");
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync("web-do over-off");
        SKRectI page = FormsAppRun.Place(await app.SaysAsync("over at "));
        await app.AskAsync("web-do field");
        SKRectI field = FormsAppRun.Place(await app.SaysAsync("field at "));
        // With no window manager a press brings no form in front, and one that comes there only as a key does gives the keys to what had them last.
        (app.Hands as XHands)?.Front("Tries");
        await PressFieldAsync(app, field);
        await app.Hands.KeyAsync("A", "a");
        await app.SaysAsync("field 'a'");
        await app.Hands.MoveAsync(page.MidX, page.MidY);
        await app.Hands.KeyAsync("B", "b");
        await app.SaysAsync("field 'ab'");
        // Nor once the page had the keys.
        await app.Hands.ButtonAsync("Left", down: true, page.MidX, page.MidY);
        await app.Hands.ButtonAsync("Left", down: false, page.MidX, page.MidY);
        // At another place than before, or the two are a double click, which chooses the word there for the next letter to replace.
        await PressFieldAsync(app, new SKRectI(field.MidX, field.Top, field.Right, field.Bottom));
        await app.Hands.MoveAsync(page.MidX, page.MidY);
        await app.Hands.KeyAsync("C", "c");
        await app.SaysAsync("field 'abc'");
    }

    /// <summary>A right press on a page asks the app whether the page's menu may come, each time: who hears of it looks into the page and calls it off, and a control set to allow none of it shows its own, on the
    /// page that is there already.</summary>
    [Fact]
    public async Task A_right_press_on_a_page_asks_the_app_for_its_menu()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS() && TestRun.OnRunner && !MacHands.MayPress, "macOS lets no test press its mouse here");
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync("web-do over-off");
        SKRectI page = FormsAppRun.Place(await app.SaysAsync("over at "));
        if (app.Hands is XHands server)
        {
            const int Beside = 12;
            uint ground = server.ColorAt(page.MidX + Beside, page.MidY + Beside);
            await PressAsync();
            Assert.True(await IsThereAsync(true), "the page's own menu didn't come where the app has nothing against it");
            await app.Hands.KeyAsync("Escape", "-");
            Assert.True(await IsThereAsync(false), "the page's menu didn't go");

            Task<bool> IsThereAsync(bool there) =>
                Waiting.UntilAsync(() => Task.FromResult(server.ColorAt(page.MidX + Beside, page.MidY + Beside) != ground == there), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        }
        await app.AskAsync("web-do menu-heard");
        await app.SaysAsync("did menu-heard");
        await PressAsync();
        List<string> before = [];
        await app.SaysAsync("menu asked for on ", before);
        await app.AskAsync("web-do menu-own");
        await app.SaysAsync("did menu-own", before);
        Assert.DoesNotContain("own menu", before);
        await PressAsync();
        await app.SaysAsync("menu asked for on ");
        await app.SaysAsync("own menu");

        async Task PressAsync()
        {
            await app.Hands.MoveAsync(page.MidX, page.MidY);
            await app.Hands.ButtonAsync("Right", down: true, page.MidX, page.MidY);
            await app.Hands.ButtonAsync("Right", down: false, page.MidX, page.MidY);
        }
    }

    /// <summary>A page control made while other pages are about to start: the thread that shows the windows asks something of the system's web view then, which asks something of it.</summary>
    [Fact]
    public async Task Page_after_page_control_comes_while_others_go_from_page_to_page()
    {
        const int Times = 5;
        await using FormsAppRun app = await InAViewAsync();
        for (int i = 0; i < Times; i++)
        {
            await app.AskAsync($"web-many {PathNames.Canonical(TestFolders.Create("forms-many-"))}");
            await app.SaysAsync("all there");
        }
        await app.AskAsync("where");
        await app.SaysAsync("there");
    }

    /// <summary>What a page says and asks by itself (alert, confirm) comes up in the app's own box over it, and the page has the answer: a Mac's web view shows nothing by itself.</summary>
    [Fact]
    public async Task What_a_page_says_and_asks_comes_up_in_the_apps_own_box()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS() && TestRun.OnRunner && !(MacHands.MayPress && MacHands.MaySee), "macOS lets no test press its keys and see its windows here");
        string folder = PathNames.Canonical(TestFolders.Create("forms-web-"));
        await using FormsAppRun app = await InAViewAsync();
        await app.AskAsync("web-do object");
        await app.SaysAsync("did object");
        int before = (await app.Hands.WindowsAsync()).Count;
        await ((app.Hands as MacHands)?.FrontAsync() ?? Task.CompletedTask);
        await AnswerAsync("(alert('Words'), 'went on after it')", "Return", "went on after it");
        await AnswerAsync("'agrees: ' + confirm('Sure?')", "Return", "agrees: true");
        await AnswerAsync("'agrees: ' + confirm('Sure?')", "Escape", "agrees: false");

        // Each box by a page of its own, once the one before is gone: all have the same title.
        async Task AnswerAsync(string asks, string key, string says)
        {
            string page = Path.Combine(folder, $"{Guid.NewGuid():N}.html");
            await File.WriteAllTextAsync(page, $$"""<title>says</title><script>setTimeout(function () { window.external.Back({{asks}}); }, 0);</script>""", TestContext.Current.CancellationToken);
            await app.AskAsync($"web-do go {new Uri(page)}");
            Assert.True(await Waiting.UntilAsync(async () => (await app.Hands.WindowsAsync()).Count > before, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "no box came up for what the page says");
            string box = (await app.Hands.WindowsAsync()).Select(each => each.Title).First(title => title is not ("Forms app" or "Tries")), keys = string.Empty;
            Assert.True(app.Hands is not MacHands mac || await Waiting.UntilAsync(() => (keys = mac.KeysAt()) == box, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"the box comes up without the keys, which are at \"{keys}\"");
            // An X server without a window manager gives the keys to nobody by itself.
            (app.Hands as XHands)?.Front(box);
            await app.Hands.KeyAsync(key, string.Empty);
            Assert.StartsWith($"came {says.Length} ", await app.SaysAsync("came "), StringComparison.Ordinal);
            Assert.True(await Waiting.UntilAsync(async () => (await app.Hands.WindowsAsync()).Count == before, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "the box stays up once it is answered");
        }
    }
}
