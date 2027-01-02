using System.Diagnostics;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>Words and files a person drags between a Windows Forms app and macOS' own programs, TextEdit and the Finder, by the mouse on a runner's own screen. Each part is held whatever
/// became of the one before it.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class MacDragTests
{
    private static readonly TimeSpan AMoment = TimeSpan.FromMilliseconds(300);

    /// <summary>The programs that weren't there before the test asked for them.</summary>
    private readonly List<Process> started = [];

    private const string FromTheApp = "from the app", FromTextEdit = "from TextEdit";

    [Fact]
    public async Task On_a_runners_Mac_words_and_files_are_dragged_to_macOSs_programs_and_from_them()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && TestRun.OnRunner, "Drags over the screen of whoever sits there, which a runner's alone is for");
        Assert.SkipUnless(MacHands.MayPress && MacHands.MaySee, "macOS lets no test press its mouse and see its windows here");
        string folder = PathNames.Canonical(TestFolders.Create("dragged-")), given = Path.Combine(folder, "given"), taken = Path.Combine(folder, "taken");
        Directory.CreateDirectory(given);
        Directory.CreateDirectory(taken);
        (string written, string own, string one, string two) = (Path.Combine(folder, "written.txt"), Path.Combine(folder, "own.txt"), Path.Combine(given, "one.txt"), Path.Combine(folder, "two.txt"));
        foreach (string each in new[] { written, own, one, two })
        {
            await File.WriteAllTextAsync(each, each == own ? FromTextEdit : string.Empty, TestContext.Current.CancellationToken);
        }
        await using FormsAppRun app = await FormsAppRun.OnScreenAsync();
        await app.SaysAsync("there");
        await app.AskAsync($"drops {two}");
        SKRectI gives = FormsAppRun.Place(await app.SaysAsync("gives at ")), file = FormsAppRun.Place(await app.SaysAsync("file at ")), takes = FormsAppRun.Place(await app.SaysAsync("takes at "));
        await app.SaysAsync("drops there");
        MacHands mouse = (MacHands)app.Hands;
        // A window's first picture comes long after the app has it shown on a machine without a graphics card, and what is pressed until then is whatever lies below.
        await MacHands.SeesAsync(Middle(takes), new SKColor(0x90, 0xEE, 0x90));
        // Below the app's own windows, the menu bar's and the Dock's.
        SKRectI beside = SKRectI.Create(20, 450, 520, 240);
        SKPointI into = new(beside.MidX, beside.MidY + 20);
        try
        {
            await Assert.MultipleAsync(
                Part("words of the app's are dropped into TextEdit", async () =>
                {
                    using MacHands editor = await OpenAsync("TextEdit", written, Path.GetFileNameWithoutExtension(written), beside);
                    await mouse.DragAsync(Middle(gives), into, AMoment);
                    await app.SaysAsync("dragged Copy");
                    await editor.FrontAsync();
                    await editor.KeyWithAsync("S", MacHands.Command);
                    string holds = string.Empty;
                    Assert.True(await Waiting.UntilAsync(async () => (holds = await File.ReadAllTextAsync(written, TestContext.Current.CancellationToken)) == FromTheApp, TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken), $"TextEdit was given '{holds}'");
                }),
                Part("words of TextEdit's are dropped into the app", async () =>
                {
                    using MacHands editor = await OpenAsync("TextEdit", own, Path.GetFileNameWithoutExtension(own), beside);
                    await editor.KeyWithAsync("A", MacHands.Command);
                    await mouse.DragAsync(await FirstWordAsync(editor, Path.GetFileNameWithoutExtension(own)), Middle(takes), held: TimeSpan.FromSeconds(2));
                    await app.SaysAsync($"given words '{FromTextEdit}'");
                }),
                Part("a file of the Finder's is dropped into the app", () => InFinderAsync(given, async finder =>
                {
                    await mouse.DragAsync(await finder.FindAsync(Path.GetFileName(one)), Middle(takes), AMoment);
                    await app.SaysAsync($"given files {one}");
                })),
                Part("a file of the app's is dropped into the Finder", () => InFinderAsync(taken, async finder =>
                {
                    await mouse.DragAsync(Middle(file), into, AMoment);
                    Assert.True(await Waiting.UntilAsync(() => Task.FromResult(File.Exists(Path.Combine(taken, Path.GetFileName(two)))), TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken), "the Finder was given no file");
                    Assert.True(File.Exists(two), "a file that is copied is gone from where it was");
                })));
        }
        finally
        {
            foreach (Process each in started)
            {
                OwnProcess.Of(each).Kill(waited: true);
            }
        }
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());

        static SKPointI Middle(SKRectI part) => new(part.MidX, part.MidY);

        // The Finder is there whoever asks; its window is closed again.
        async Task InFinderAsync(string shown, Func<MacHands, Task> does)
        {
            using MacHands finder = await OpenAsync("Finder", shown, Path.GetFileName(shown), beside);
            try
            {
                await does(finder);
            }
            finally
            {
                await finder.CloseAsync(Path.GetFileName(shown));
            }
        }
    }

    /// <summary>A part that says what came of it as it ends, whatever becomes of the rest.</summary>
    private static Func<Task> Part(string name, Func<Task> holds) => async () =>
    {
        string came = "failed";
        try
        {
            await holds();
            came = "holds";
        }
        finally
        {
            TestContext.Current.SendDiagnosticMessage($"{name}: {came}");
        }
    };

    /// <summary>Opens a file or a folder in one of macOS' programs, its window at a place.</summary>
    private async Task<MacHands> OpenAsync(string program, string path, string title, SKRectI place)
    {
        bool wasThere = Process.GetProcessesByName(program).Length > 0;
        await ChildProcesses.RunAsync(ChildProcesses.Command("/usr/bin/open", ["-a", program, path]), null, Restore.Limit, TestContext.Current.CancellationToken);
        Process[] there = [];
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult((there = Process.GetProcessesByName(program)).Length > 0), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"{program} doesn't start");
        if (!wasThere)
        {
            started.Add(there[0]);
        }
        MacHands hands = new(there[0].Id);
        await hands.PutAsync(title, place);
        await hands.FrontAsync();
        return hands;
    }

    /// <summary>Where the first word of a text editor's window stands: a little in from the corner of what is below its title bar.</summary>
    private static async Task<SKPointI> FirstWordAsync(MacHands editor, string title)
    {
        const int In = 22, Down = 7;
        SKRectI place = (await editor.WindowsAsync()).First(window => window.Title.StartsWith(title, StringComparison.Ordinal)).Place;
        return new SKPointI(place.Left + In, place.Top + Down);
    }
}
