using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>What a person drags out of a Windows Forms app into another program on Linux: two apps on an X server of the test's own, which know of each other only as any two programs do.</summary>
[Collection(Beside.Name)]
public sealed class FormsDragOutTests
{
    [Fact]
    public async Task Words_and_files_are_dragged_from_one_program_to_another()
    {
        // Many that still go at once, more than do, and a name an address has to write otherwise.
        const int Letters = 400_000, InParts = 2_500_000;
        Assert.SkipUnless(OperatingSystem.IsLinux(), "An X server's windows are Linux's");
        string home = PathNames.Canonical(TestFolders.Create("forms-drag-out-")), file = Path.Combine(home, "one#1%ü.txt");
        await File.WriteAllTextAsync(file, "one", TestContext.Current.CancellationToken);
        await using FormsAppRun? below = await FormsAppRun.StartAsync(seen: true);
        await using FormsAppRun? above = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(below is null || above is null, "Xvfb is not installed, so no X server draws to memory here");
        (SKPointI words, _, SKPointI into) = await ShowsAsync(below, $"drops {file} 600 200 {InParts}");
        // Its left edge is over the panel of the one below, half of which stays free.
        into.X -= 45;
        (SKPointI own, SKPointI files, _) = await ShowsAsync(above, $"drops {file} 800 250 {Letters}");
        XHands hands = (XHands)above.Hands;
        // The apps say that they are there before the server shows them.
        Assert.True(await Waiting.UntilAsync(() => hands.Shows(FormOf(words)) && hands.Shows(FormOf(own)), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "the server doesn't show both windows");
        hands.Raise(FormOf(own));
        await Flow.StepAsync("long words, and a desktop that asks what there is before they leave the window is told", async () =>
        {
            const int OfItself = 2;
            await PressAsync(above, own);
            await AskDraggedAsync("TARGETS");
            await hands.MoveAsync(into.X, into.Y);
            await below.SaysAsync($"entered with {Letters} letters");
            int names = await DraggedAsync();
            Assert.True(names > OfItself, $"the desktop was told {names} names, which none of the words' are among, so no program there could read them");
            await above.SaysAsync("may Copy");
            await hands.ButtonAsync("Left", down: false, into.X, into.Y);
            await below.SaysAsync($"given {Letters} letters");
            await above.SaysAsync("dragged Copy");
        });
        await Flow.StepAsync("a file, by its own name", async () =>
        {
            await DragAsync(files, into, below, $"entered with files {file}");
            await hands.ButtonAsync("Left", down: false, into.X, into.Y);
            await below.SaysAsync($"given files {file}");
            await above.SaysAsync("dragged the file Copy");
        });
        await Flow.StepAsync("taken back by Escape over the other program, which hears that it is gone", async () =>
        {
            await DragAsync(own, into, below, "entered with ");
            await hands.KeyAsync("Escape", "-", control: false, shift: false);
            await above.SaysAsync("dragged None");
            await below.SaysAsync("left");
            await hands.ButtonAsync("Left", down: false, into.X, into.Y);
        });
        await Flow.StepAsync("back over its own window, it is dropped there", async () =>
        {
            await DragAsync(own, into, below, "entered with ");
            SKPointI panel = new(1000, 340);
            await hands.MoveAsync(panel.X, panel.Y);
            await below.SaysAsync("left");
            await above.SaysAsync($"entered with {Letters} letters");
            await hands.ButtonAsync("Left", down: false, panel.X, panel.Y);
            await above.SaysAsync($"given {Letters} letters");
            await above.SaysAsync("dragged Copy");
        });
        await Flow.StepAsync("dropped on another program's window it goes to nothing of the program's own that lies below that; and words too long for once come whole in parts", async () =>
        {
            // On the form above, beside its parts, and over the panel of the one below.
            SKPointI covered = new(850, 335);
            List<string> before = [];
            await PressAsync(below, words);
            await hands.MoveAsync(covered.X, covered.Y);
            await AskDraggedAsync("UTF8_STRING");
            Assert.Equal(InParts, await DraggedAsync());
            await hands.ButtonAsync("Left", down: false, covered.X, covered.Y);
            await below.SaysAsync("dragged None", before);
            Assert.DoesNotContain(before, said => said.StartsWith("entered", StringComparison.Ordinal) || said.StartsWith("given", StringComparison.Ordinal));
        });
        foreach (FormsAppRun app in new[] { above, below })
        {
            await app.AskAsync("close");
            Assert.Equal(0, await app.EndsAsync());
        }

        async Task AskDraggedAsync(string name) =>
            Assert.True(await Waiting.UntilAsync(() => hands.AskDragged(name), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "nothing says that it is dragged");

        async Task<int> DraggedAsync()
        {
            int? told = null;
            Assert.True(await Waiting.UntilAsync(() => (told = hands.Dragged()) is not null, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "who asks what is dragged is never told");
            return told!.Value;
        }

        async Task DragAsync(SKPointI from, SKPointI to, FormsAppRun other, string hears)
        {
            await PressAsync(above, from);
            await hands.MoveAsync(to.X, to.Y);
            await other.SaysAsync(hears);
            await above.SaysAsync("may Copy");
        }

        async Task PressAsync(FormsAppRun app, SKPointI from)
        {
            await hands.ButtonAsync("Left", down: true, from.X, from.Y);
            await hands.MoveAsync(from.X + 10, from.Y);
            await app.SaysAsync("drags");
        }
    }

    /// <summary>The place of a form's window by the middle of its words, which are 10 from its corner and 100 by 60 large.</summary>
    private static SKRectI FormOf(SKPointI words) => SKRectI.Create(words.X - 60, words.Y - 40, 300, 200);

    private static async Task<(SKPointI Words, SKPointI File, SKPointI Into)> ShowsAsync(FormsAppRun app, string asks)
    {
        await app.SaysAsync("there");
        await app.AskAsync(asks);
        SKRectI words = FormsAppRun.Place(await app.SaysAsync("gives at ")), file = FormsAppRun.Place(await app.SaysAsync("file at ")), into = FormsAppRun.Place(await app.SaysAsync("takes at "));
        await app.SaysAsync("drops there");
        return (new SKPointI(words.MidX, words.MidY), new SKPointI(file.MidX, file.MidY), new SKPointI(into.MidX, into.MidY));
    }
}
