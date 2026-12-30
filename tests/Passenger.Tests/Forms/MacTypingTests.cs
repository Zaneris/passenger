using System.Diagnostics;
using Passenger.Core;
using Passenger.TestTables;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>Korean, Japanese and Chinese typed in a Windows Forms app by a Mac's own input methods. They are chosen for the whole Mac, so only on a runner, and put back after. That a list of choices is
/// easy on the eye beside what is typed only a person sees.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class MacTypingTests
{
    private const string English = "com.apple.keylayout.US", Korean = "com.apple.inputmethod.Korean.2SetKorean", Japanese = "com.apple.inputmethod.Kotoeri.RomajiTyping.Japanese",
        Chinese = "com.apple.inputmethod.SCIM.ITABC";

    /// <summary>Turns an input method on and chooses it, and says which is chosen then: macOS has its functions asked on a program's main thread alone, as osascript's is.</summary>
    private const string Chooses = """
        function run(names) {
            ObjC.import('Carbon');
            ObjC.bindFunction('TISCreateInputSourceList', ['id', ['id', 'bool']]); ObjC.bindFunction('TISGetInputSourceProperty', ['id', ['id', 'id']]);
            ObjC.bindFunction('TISEnableInputSource', ['int', ['id']]); ObjC.bindFunction('TISSelectInputSource', ['int', ['id']]); ObjC.bindFunction('TISCopyCurrentKeyboardInputSource', ['id', []]);
            var all = $.TISCreateInputSourceList($(), true), said = [];
            function named(source) { return ObjC.unwrap($.TISGetInputSourceProperty(source, $('TISPropertyInputSourceID'))); }
            function each(does) { for (var i = 0; i < all.count; i++) does(all.objectAtIndex(i), named(all.objectAtIndex(i))); }
            var wanted = names[0];
            each(function (source, name) { if (wanted.indexOf(name + '.') === 0 || name === wanted) said.push(name + ' on ' + $.TISEnableInputSource(source)); });
            each(function (source, name) { if (name === wanted) said.push(name + ' chosen ' + $.TISSelectInputSource(source)); });
            delay(1);
            return named($.TISCopyCurrentKeyboardInputSource()) + '; ' + said.join(', ');
        }
        """;

    private static async Task<string> ChooseAsync(string source)
    {
        ProcessStartInfo start = ChildProcesses.Command("/usr/bin/osascript", ["-l", "JavaScript", "-e", Chooses, source]);
        (start.RedirectStandardOutput, start.RedirectStandardError) = (true, true);
        using Process asked = await ChildProcesses.StartAsync(start);
        Task<string> said = asked.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken), failed = asked.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await asked.WaitForExitAsync(TestContext.Current.CancellationToken);
        return $"{(await said).Trim()} {(await failed).Trim()}".Trim();
    }

    /// <summary>By a language's keys: what they come to in a text box, and in a grid's cell, whose field opens only as one types.</summary>
    [Theory]
    [InlineData(Korean, "G K S R M F Space Z Z Z Space G K S Space", "한글 ㅋㅋㅋ 한", "G K S", "한")]
    [InlineData(Japanese, "N I H O N G O Space Enter Enter", "日本語", "N I H O", "にほ")]
    [InlineData(Chinese, "N I H A O Space", "你好", "N I", "ni")]
    public async Task On_a_runners_Mac_a_language_is_composed_in_a_text_box_and_in_a_cell(string source, string keys, string comes, string halfKeys, string half)
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "Chooses an input method for the whole Mac, which a runner's alone is for");
        Assert.SkipUnless(MacHands.MayPress && MacHands.MaySee, "macOS lets no test press its keys and see its windows here");
        const int IntoCell = 34, IntoLine = 20, ToWord = 230, IntoForm = 30;
        await using FormsAppRun app = await FormsAppRun.OnScreenAsync();
        MacHands hands = (MacHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("texts");
        await app.SaysAsync("texts there");
        try
        {
            string chosen = await ChooseAsync(source);
            Assert.SkipUnless(chosen.StartsWith(source, StringComparison.Ordinal), $"macOS lets no program choose an input method here: {chosen}");
            // One that another program chose comes into force as the front goes from program to program, and not before.
            await hands.LeaveAsync();
            await hands.FrontAsync();
            // By macOS' own word: a window that another owns moves along as that one comes to rest.
            SKRectI texts = (await hands.WindowsAsync()).Single(window => window.Title == "Texts").Place;
            (int x, int y) = (texts.Left + IntoLine, texts.Top + IntoLine);
            await Flow.StepAsync("a text box", async () =>
            {
                await PressAsync(x, y);
                await app.SaysAsync("line pressed, with the keys");
                await TypeAsync(keys);
                await app.SaysAsync($"line holds [{comes}");
            });
            foreach (string to in (string[])["another box", "another window", "another program"])
            {
                await Flow.StepAsync($"half a word is typed once where it was begun as the keys go to {to}", async () =>
                {
                    // As the front came back, the Finder's own window stayed over the form.
                    await hands.RaiseAsync("Forms app");
                    await PressAsync(x, y);
                    await app.SaysAsync("line pressed, with the keys");
                    await hands.KeyWithAsync("A", MacHands.Command);
                    await hands.KeyWithAsync("Back", 0);
                    await app.SaysAsync("line holds [] ");
                    await TypeAsync(halfKeys);
                    if (to == "another window")
                    {
                        SKRectI form = (await hands.WindowsAsync()).Single(window => window.Title == "Forms app").Place;
                        await PressAsync(form.Left + IntoForm, form.Top + IntoForm);
                    }
                    else if (to == "another program")
                    {
                        await hands.LeaveAsync();
                        await hands.FrontAsync();
                    }
                    else
                    {
                        // The box beside it: over the one below lies the list of what the word may come to.
                        await PressAsync(x + ToWord, y);
                        await app.SaysAsync("word pressed, with the keys");
                        await hands.KeyWithAsync("Right", 0);
                        await app.SaysAsync("word stands [] ");
                    }
                    await PressAsync(x, y);
                    await app.SaysAsync("line pressed, with the keys");
                    await hands.KeyWithAsync("Right", 0);
                    Assert.StartsWith($"line stands [{half}] ", await app.SaysAsync("line stands ["), StringComparison.Ordinal);
                });
            }
            await Flow.StepAsync("a grid's cell", async () =>
            {
                await app.AskAsync("tables");
                // Its grid says which cell it is at first, and where it stands after its list.
                await app.SaysAsync("list at ");
                SKRectI grid = FormsAppRun.Place(await app.SaysAsync("grid at "));
                await app.SaysAsync("tables there");
                await PressAsync(grid.Left + IntoCell, grid.Top + IntoCell);
                await TypeAsync(keys);
                await hands.KeyWithAsync("Tab", 0);
                await app.SaysAsync($"grid 0:0 is [{comes}");
            });
        }
        finally
        {
            await ChooseAsync(English);
        }

        async Task PressAsync(int x, int y)
        {
            await hands.ButtonAsync("Left", down: true, x, y);
            await hands.ButtonAsync("Left", down: false, x, y);
        }

        async Task TypeAsync(string typed)
        {
            foreach (string key in typed.Split(' '))
            {
                await hands.KeyWithAsync(key, 0);
            }
        }
    }
}
