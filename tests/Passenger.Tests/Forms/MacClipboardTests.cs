using System.Diagnostics;
using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>What a Windows Forms app copies and pastes on a Mac's own clipboard, of which there is one, the person's: on a runner alone. The other side is macOS' own programs:
/// pbcopy and pbpaste, and textutil, which reads and writes rich text and pages as TextEdit does.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class MacClipboardTests
{
    /// <summary>What is on the clipboard under a name, or a page put there with a text beside it, as a browser does.</summary>
    private const string Pasteboard = """
        function run(asked) {
            ObjC.import('AppKit');
            var board = $.NSPasteboard.generalPasteboard;
            if (asked[0] === 'read') {
                var data = board.dataForType(asked[1]);
                return data.isNil() ? 'none, but ' + ObjC.deepUnwrap(board.types).join(' ') : ObjC.unwrap($.NSString.alloc.initWithDataEncoding(data, $.NSUTF8StringEncoding));
            }
            board.clearContents;
            board.setStringForType($('beside it'), 'public.utf8-plain-text');
            return String(board.setStringForType($(asked[2]), asked[1]));
        }
        """;

    private static async Task<string> SaysAsync(string program, string? input, params string[] arguments)
    {
        ProcessStartInfo start = ChildProcesses.Command(program, arguments);
        ChildResult ran = await ChildProcesses.RunAsync(start, input, Restore.Limit, TestContext.Current.CancellationToken);
        Assert.True(ran.ExitCode == 0, $"{program} {string.Join(' ', arguments.Take(4))} ended with {ran.ExitCode}: {ran.Error}");
        return ran.Output;
    }

    private static Task<string> OnBoardAsync(params string[] asked) => SaysAsync("/usr/bin/osascript", null, ["-l", "JavaScript", "-e", Pasteboard, .. asked]);

    private static Task<string> TextutilAsync(string input, string from, string to) => SaysAsync("/usr/bin/textutil", input, "-stdin", "-stdout", "-inputencoding", "UTF-8", "-encoding", "UTF-8", "-format", from, "-convert", to);

    /// <summary>What an app put there is the Mac's a moment after the app has gone on.</summary>
    private static async Task UntilAsync(Func<Task<string>> asks, string part)
    {
        string said = string.Empty;
        await Waiting.UntilAsync(async () => (said = await asks()).Contains(part, StringComparison.Ordinal), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Contains(part, said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_a_runners_Mac_looks_and_tables_go_to_macOSs_programs_and_come_from_them_and_own_formats_to_another_app()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "A Mac has one clipboard, the person's, which a runner's alone is for");
        await using FormsAppRun one = await FormsAppRun.OnScreenAsync();
        await one.SaysAsync("there");
        await Flow.StepAsync("a bold word of a rich text box is bold to TextEdit's reader", async () =>
        {
            await FormsClipboardTests.CopiedAsync(one, "rich");
            await UntilAsync(async () => await TextutilAsync(await SaysAsync("/usr/bin/pbpaste", null, "-Prefer", "rtf"), "rtf", "html"), "<b>bold</b>");
        });
        await Flow.StepAsync("a grid's rows are a table there, its letters whole", async () =>
        {
            await FormsClipboardTests.CopiedAsync(one, "grid");
            await UntilAsync(() => OnBoardAsync("read", "public.html"), "<TABLE");
            string words = await TextutilAsync(await OnBoardAsync("read", "public.html"), "html", "txt");
            Assert.Contains("Größe", words, StringComparison.Ordinal);
            Assert.Contains("42", words, StringComparison.Ordinal);
        });
        await Flow.StepAsync("rich text as TextEdit writes it is pasted with its looks", async () =>
        {
            await SaysAsync("/usr/bin/pbcopy", await TextutilAsync("a <b>bold</b> word", "html", "rtf"));
            await FormsClipboardTests.UntilSaidAsync(one, "said", "rich with bold");
        });
        await Flow.StepAsync("a page's part is pasted as it was copied", async () =>
        {
            Assert.Equal("true", (await OnBoardAsync("put", "public.html", "<b>Maß</b> 🚀")).Trim());
            await FormsClipboardTests.UntilSaidAsync(one, "said", "text 'beside it' rich none html '<b>Maß</b> 🚀'");
        });
        await Flow.StepAsync("an app's own formats and a sound go from one app to another and back", async () =>
        {
            await using FormsAppRun two = await FormsAppRun.OnScreenAsync();
            await two.SaysAsync("there");
            await FormsClipboardTests.CopiedAsync(one, "own");
            await FormsClipboardTests.UntilSaidAsync(two, "own-said", FormsClipboardTests.OwnSaid);
            await FormsClipboardTests.CopiedAsync(two, "sound");
            await FormsClipboardTests.UntilSaidAsync(one, "own-said", "sound True");
            await two.AskAsync("close");
            Assert.Equal(0, await two.EndsAsync());
        });
        await one.AskAsync("close");
        Assert.Equal(0, await one.EndsAsync());
    }
}
