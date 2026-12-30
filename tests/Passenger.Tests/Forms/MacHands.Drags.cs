using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>What is dragged over a Mac's screen from one program to another, and where those programs' windows and things lie.</summary>
internal sealed partial class MacHands
{
    /// <summary>Drags what lies at a point to another, in steps as a hand goes.</summary>
    /// <param name="from">Where it is pressed.</param>
    /// <param name="to">Where it is let go.</param>
    /// <param name="held">How long it is held before it is moved: a text's chosen words are taken by that and not chosen anew, once their program has heard of the press.</param>
    public async Task DragAsync(SKPointI from, SKPointI to, TimeSpan held)
    {
        const int Steps = 16;
        await ButtonAsync("Left", down: true, from.X, from.Y);
        await Waiting.ForAsync(held, "what is pressed is held before it is dragged", TestContext.Current.CancellationToken);
        for (int step = 1; step <= Steps; step++)
        {
            await MoveAsync(from.X + ((to.X - from.X) * step / Steps), from.Y + ((to.Y - from.Y) * step / Steps));
            await Rest();
        }
        await Waiting.ForAsync(TimeSpan.FromMilliseconds(500), "the program below hears of what comes", TestContext.Current.CancellationToken);
        await ButtonAsync("Left", down: false, to.X, to.Y);
    }

    /// <summary>Waits until the screen shows a color at a point, as near as a screen's own colors come to it.</summary>
    public static async Task SeesAsync(SKPointI at, SKColor color)
    {
        const int Near = 40;
        string picture = Path.Combine(TestFolders.Create("seen-"), "point.png");
        SKColor seen = default;
        Assert.True(await Waiting.UntilAsync(async () =>
        {
            await ChildProcesses.RunAsync(new ProcessStartInfo("/usr/sbin/screencapture") { ArgumentList = { "-x", "-R", string.Create(CultureInfo.InvariantCulture, $"{at.X},{at.Y},2,2"), picture } }, cancel: TestContext.Current.CancellationToken);
            using SKBitmap? taken = File.Exists(picture) ? SKBitmap.Decode(picture) : null;
            seen = taken?.GetPixel(0, 0) ?? default;
            return Math.Abs(seen.Red - color.Red) < Near && Math.Abs(seen.Green - color.Green) < Near && Math.Abs(seen.Blue - color.Blue) < Near;
        }, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"the screen shows {seen} at {at.X},{at.Y}, not {color}");
    }

    /// <summary>Puts the program's window whose title begins so at a place on the screen, once it is there.</summary>
    public async Task PutAsync(string title, SKRectI place)
    {
        const uint Point = 1, Size = 2;
        nint window = 0;
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult((window = Windows().FirstOrDefault(each => Text(Of(each, "AXTitle")).StartsWith(title, StringComparison.Ordinal))) != 0), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken),
            $"no window is titled {title}, but {string.Join(", ", Windows().Select(each => Text(Of(each, "AXTitle"))))}");
        Give("AXPosition", AXValueCreate(Point, new CGPoint(place.Left, place.Top)));
        Give("AXSize", AXValueCreate(Size, new CGPoint(place.Width, place.Height)));

        void Give(string attribute, nint value)
        {
            nint name = Written(attribute);
            _ = AXUIElementSetAttributeValue(window, name, value);
            CFRelease(name);
            CFRelease(value);
        }
    }

    /// <summary>The middle of the thing of a name in the program's windows, as a file's icon.</summary>
    public async Task<SKPointI> FindAsync(string name)
    {
        const int Deepest = 14;
        nint found = 0;
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult((found = Windows().Select(window => Within(window, Deepest)).FirstOrDefault(each => each != 0)) != 0), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"no window has {name}");
        (CGPoint corner, CGPoint size) = FrameOf(found);
        return new SKPointI((int)(corner.X + (size.X / 2)), (int)(corner.Y + (size.Y / 2)));

        nint Within(nint element, int deep) => new[] { "AXFilename", "AXTitle", "AXValue", "AXDescription" }.Any(each => Text(Of(element, each)) == name) ? element
            : deep == 0 ? 0 : Children(element).Select(each => Within(each, deep - 1)).FirstOrDefault(each => each != 0);
    }

    [LibraryImport(Services)]
    private static partial nint AXValueCreate(uint kind, in CGPoint value);
}
