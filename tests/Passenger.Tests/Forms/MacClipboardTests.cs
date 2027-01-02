using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>What a Windows Forms app copies and pastes on a Mac's own clipboard, of which there is one, the person's: on a runner alone. The other side is macOS' own programs, and
/// textutil, which reads and writes rich text and pages as TextEdit does. Each part is held whatever became of the one before it, and says what lay on the clipboard then.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class MacClipboardTests
{
    /// <summary>What is on the clipboard under a name; a page put there with a text beside it, as a browser does; a picture put there as macOS' own is, or the size and the last pixel
    /// of the one there; or how it stands: its count of changes, whether macOS lets this program read it unasked (0 as macOS has it, 1 asks, 2 always, 3 never), and each type with its bytes.</summary>
    private const string Pasteboard = """
        function run(asked) {
            ObjC.import('AppKit');
            var board = $.NSPasteboard.generalPasteboard;
            if (asked[0] === 'stands') {
                var types = board.types.isNil() ? [] : ObjC.deepUnwrap(board.types), may = 'unknown';
                try { may = String(board.accessBehavior); } catch (e) { }
                return 'change ' + board.changeCount + ', reading ' + may + ': ' + types.map(function (type) {
                    var data = board.dataForType(type);
                    return type + ' ' + (data.isNil() ? 'without data' : data.length);
                }).join(', ');
            }
            if (asked[0] === 'read') {
                var held = board.dataForType(asked[1]);
                return held.isNil() ? 'nothing by ' + asked[1] : ObjC.unwrap($.NSString.alloc.initWithDataEncoding(held, $.NSUTF8StringEncoding));
            }
            if (asked[0] === 'picture') {
                var there = $.NSBitmapImageRep.imageRepWithData(board.dataForType(asked[1]));
                if (there.isNil()) { return 'no picture by ' + asked[1]; }
                var last = there.colorAtXY(there.pixelsWide - 1, there.pixelsHigh - 1);
                return there.pixelsWide + 'x' + there.pixelsHigh + ' ' + [last.redComponent, last.greenComponent, last.blueComponent].map(function (part) { return Math.round(part * 255); }).join(',');
            }
            board.clearContents;
            if (asked[0] === 'draw') {
                return String(board.writeObjects($([$.NSImage.alloc.initWithData($.NSData.alloc.initWithBase64EncodedStringOptions($(asked[1]), 0))])));
            }
            board.setStringForType($('beside it'), 'public.utf8-plain-text');
            return String(board.setStringForType($(asked[2]), asked[1]));
        }
        """;

    private const string RichText = "public.rtf", Page = "public.html";

    private readonly List<string> stood = [];

    private static async Task<string> SaysAsync(string program, string? input, params string[] arguments)
    {
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command(program, arguments), input, Restore.Limit, TestContext.Current.CancellationToken);
        Assert.True(ran.ExitCode == 0, $"{program} {string.Join(' ', arguments.Take(4))} ended with {ran.ExitCode}: {ran.Error}");
        // textutil says no more of an input it can't read than this, and ends as if it had.
        return ran.Output.Length > 0 || ran.Error.Length == 0 ? ran.Output : $"{Path.GetFileName(program)} said: {ran.Error.Trim()}";
    }

    private static Task<string> OnBoardAsync(params string[] asked) => SaysAsync("/usr/bin/osascript", null, ["-l", "JavaScript", "-e", Pasteboard, .. asked]);

    private static Task<string> TextutilAsync(string input, string from, string to) => SaysAsync("/usr/bin/textutil", input, "-stdin", "-stdout", "-inputencoding", "UTF-8", "-encoding", "UTF-8", "-format", from, "-convert", to);

    private async Task NoteAsync(string when) => stood.Add($"{when}: {(await OnBoardAsync("stands")).Trim()}");

    /// <summary>What an app put there is the Mac's a moment after the app has gone on.</summary>
    private static async Task UntilAsync(Func<Task<string>> asks, string part)
    {
        string said = string.Empty;
        await Waiting.UntilAsync(async () => (said = await asks()).Contains(part, StringComparison.Ordinal), TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.True(said.Contains(part, StringComparison.Ordinal), $"no {part} in: {said}");
    }

    /// <summary>A part of its own: what the clipboard has after it is noted whether it held or not.</summary>
    private Func<Task> Part(string name, Func<Task> holds) => async () =>
    {
        try
        {
            await holds();
        }
        catch (Exception failed) when (failed is not OperationCanceledException)
        {
            throw new InvalidOperationException($"{name}: {failed.Message}", failed);
        }
        finally
        {
            await NoteAsync($"after \"{name}\"");
        }
    };

    [Fact]
    public async Task On_a_runners_Mac_looks_and_tables_go_to_macOSs_programs_and_come_from_them_and_own_formats_to_another_app()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "A Mac has one clipboard, the person's, which a runner's alone is for");
        await NoteAsync("before");
        await using FormsAppRun one = await FormsAppRun.OnScreenAsync();
        await using FormsAppRun two = await FormsAppRun.OnScreenAsync();
        await one.SaysAsync("there");
        await two.SaysAsync("there");
        try
        {
            await Assert.MultipleAsync(
                Part("rich text as TextEdit writes it is pasted with its looks", async () =>
                {
                    await SaysAsync("/usr/bin/pbcopy", await TextutilAsync("a <b>bold</b> word", "html", "rtf"));
                    await FormsClipboardTests.UntilSaidAsync(one, "said", "rich with bold");
                }),
                Part("a page's part is pasted as it was copied", async () =>
                {
                    Assert.Equal("true", (await OnBoardAsync("put", Page, "<b>Maß</b> 🚀")).Trim());
                    await FormsClipboardTests.UntilSaidAsync(one, "said", "text 'beside it' rich none html '<b>Maß</b> 🚀'");
                }),
                Part("plain text is there as it was copied", async () =>
                {
                    await one.AskAsync("copy-lines");
                    await one.SaysAsync("copied");
                    await UntilAsync(() => OnBoardAsync("read", "public.utf8-plain-text"), "one\ntwo");
                    await UntilAsync(() => SaysAsync("/usr/bin/pbpaste", null), "one\ntwo");
                }),
                Part("a bold word of a rich text box is bold to TextEdit's reader, and plain to one that takes only text", async () =>
                {
                    await FormsClipboardTests.CopiedAsync(one, "rich");
                    await UntilAsync(async () => await TextutilAsync(await OnBoardAsync("read", RichText), "rtf", "html"), "<b>bold</b>");
                    await UntilAsync(() => OnBoardAsync("read", "public.utf8-plain-text"), "a bold word");
                }),
                Part("a grid's rows are a table there, its letters whole", async () =>
                {
                    await FormsClipboardTests.CopiedAsync(one, "grid");
                    await UntilAsync(() => OnBoardAsync("read", Page), "<TABLE");
                    string words = await TextutilAsync(await OnBoardAsync("read", Page), "html", "txt");
                    Assert.Contains("Größe", words, StringComparison.Ordinal);
                    Assert.Contains("42", words, StringComparison.Ordinal);
                }),
                Part("a picture goes to macOS' programs in both the ways they look for one, and comes from them", async () =>
                {
                    await one.AskAsync("copy-picture");
                    await one.SaysAsync("copied");
                    await UntilAsync(() => OnBoardAsync("picture", "public.png"), "3x2 10,200,30");
                    await UntilAsync(() => OnBoardAsync("picture", "public.tiff"), "3x2 10,200,30");
                    using SKBitmap drawn = new(4, 3);
                    drawn.Erase(SKColors.White);
                    drawn.SetPixel(3, 2, new SKColor(200, 10, 30));
                    using SKData png = drawn.Encode(SKEncodedImageFormat.Png, 100);
                    Assert.Equal("true", (await OnBoardAsync("draw", Convert.ToBase64String(png.ToArray()))).Trim());
                    await UntilAsync(async () =>
                    {
                        await two.AskAsync("clipped");
                        return await two.SaysAsync("clipped");
                    }, "picture 4x3 FFC80A1E");
                }),
                Part("an app's own formats and a sound go from one app to another and back", async () =>
                {
                    await FormsClipboardTests.CopiedAsync(one, "own");
                    await FormsClipboardTests.UntilSaidAsync(two, "own-said", FormsClipboardTests.OwnSaid);
                    await FormsClipboardTests.CopiedAsync(two, "sound");
                    await FormsClipboardTests.UntilSaidAsync(one, "own-said", "sound True");
                }),
                Part("what an app copies for itself alone is its own, and nothing to another program, until that puts something there", async () =>
                {
                    await FormsClipboardTests.CopiedAsync(one, "rows");
                    await UntilAsync(() => OnBoardAsync("stands"), "windows-forms-own");
                    Assert.Equal(string.Empty, await SaysAsync("/usr/bin/pbpaste", null));
                    await FormsClipboardTests.UntilSaidAsync(two, "rows-said", "rows none text ''");
                    await FormsClipboardTests.UntilSaidAsync(one, "rows-said", "rows 3");
                    await SaysAsync("/usr/bin/pbcopy", "from elsewhere");
                    await FormsClipboardTests.UntilSaidAsync(one, "rows-said", "rows none text 'from elsewhere'");
                }));
        }
        finally
        {
            stood.Add($"macOS {(await SaysAsync("/usr/bin/sw_vers", null, "-productVersion")).Trim()}");
            foreach (FormsAppRun each in new[] { one, two })
            {
                await each.AskAsync("close");
                stood.AddRange((await each.ErrorsAsync()).Select(line => $"an app's error: {line}"));
            }
            TestContext.Current.TestOutputHelper?.WriteLine(string.Join('\n', stood));
        }
        Assert.Equal((0, 0), (await one.EndsAsync(FormsClipboardTests.ForItselfAlone), await two.EndsAsync()));
    }
}
