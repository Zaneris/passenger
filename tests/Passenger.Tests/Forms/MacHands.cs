using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>A person's hands on a Mac's own screen, by events as its mouse and its keys give them: on a runner alone, as they take the pointer and the keys of whoever sits there. How
/// the windows stand is macOS' own word, as an assistive program hears it.</summary>
internal sealed partial class MacHands : IHands
{
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics", Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation",
        Services = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    /// <summary>Between two steps of a hand: macOS follows a mouse that moves as one does, and passes over one that jumps.</summary>
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(40);

    /// <summary>Where each key a test presses lies on the keyboard.</summary>
    private static readonly Dictionary<string, ushort> Places = new() { ["A"] = 0, ["C"] = 8, ["N"] = 45, ["Y"] = 16, ["K"] = 40, ["Enter"] = 36, ["Return"] = 36, ["Escape"] = 53, ["Q"] = 12,
        ["F"] = 3, ["G"] = 5, ["H"] = 4, ["I"] = 34, ["M"] = 46, ["O"] = 31, ["R"] = 15, ["S"] = 1, ["Space"] = 49, ["Tab"] = 48, ["Z"] = 6, ["B"] = 11, ["1"] = 18, ["2"] = 19,
        ["Left"] = 123, ["Right"] = 124, ["Down"] = 125, ["Up"] = 126, ["Back"] = 51 };

    private readonly nint program;
    private bool isHeld;
    private (int X, int Y) at;

    /// <param name="process">The program whose windows they are on; 0 for the mouse alone.</param>
    public MacHands(int process = 0)
    {
        Assert.True(OperatingSystem.IsMacOS() && TestRun.OnRunner, "a person's own pointer is theirs");
        program = process == 0 ? 0 : AXUIElementCreateApplication(process);
    }

    public bool HasManager => true;

    /// <summary>Whether macOS lets the tests press and move its mouse: a runner's settings say so, and it may do without.</summary>
    public static bool MayPress => CGPreflightPostEventAccess();

    /// <summary>Whether macOS tells the tests of another program's windows.</summary>
    public static bool MaySee => AXIsProcessTrusted() != 0;

    /// <summary>On the way there in some steps, as a hand goes: a window that has only just come hears nothing of a single one.</summary>
    public async Task MoveAsync(int x, int y)
    {
        const uint Moved = 5, Dragged = 6;
        const int Steps = 5;
        (int fromX, int fromY) = isHeld ? (x, y) : at;
        for (int step = isHeld ? Steps : 1; step <= Steps; step++)
        {
            Send(isHeld ? Dragged : Moved, fromX + ((x - fromX) * step / Steps), fromY + ((y - fromY) * step / Steps));
            if (step < Steps)
            {
                await Rest();
            }
        }
        at = (x, y);
    }

    public async Task ButtonAsync(string button, bool down, int x, int y)
    {
        const uint LeftDown = 1, LeftUp = 2, RightDown = 3, RightUp = 4;
        bool isLeft = button == "Left";
        if (at != (x, y))
        {
            await MoveAsync(x, y);
            await Rest();
        }
        isHeld = down && isLeft;
        Send(isLeft ? down ? LeftDown : LeftUp : down ? RightDown : RightUp, x, y);
        await Rest();
    }

    /// <summary>A press with Command held, by which macOS itself brings no window forward.</summary>
    public async Task PressWithCommandAsync(int x, int y)
    {
        const uint LeftDown = 1, LeftUp = 2;
        await MoveAsync(x, y);
        await Rest();
        foreach (uint kind in new[] { LeftDown, LeftUp })
        {
            Send(kind, x, y, Command);
            await Rest();
        }
    }

    private static Task Rest() => Waiting.ForAsync(Step, "a hand rests between what it does", TestContext.Current.CancellationToken);

    private static void Send(uint kind, int x, int y, ulong held = 0)
    {
        const uint Left = 0, Right = 1, Clicks = 1, FirstOfRight = 3, LastOfRight = 4;
        nint made = CGEventCreateMouseEvent(0, kind, x, y, kind is FirstOfRight or LastOfRight ? Right : Left);
        CGEventSetIntegerValueField(made, Clicks, 1);
        // Else those of the last key made are held on.
        CGEventSetFlags(made, held);
        Post(made);
    }

    private static void Post(nint made)
    {
        const uint AsHardware = 0;
        CGEventPost(AsHardware, made);
        CFRelease(made);
    }

    public Task TurnAsync(int notches, int x, int y)
    {
        const uint Lines = 1;
        Post(CGEventCreateScrollWheelEvent2(0, Lines, 1, notches, 0, 0));
        return Rest();
    }

    /// <summary>Two fingers stroked over a trackpad, up above zero, which macOS tells in points.</summary>
    public async Task StrokeAsync(int pixels, int times)
    {
        const uint Points = 0;
        for (int i = 0; i < times; i++)
        {
            Post(CGEventCreateScrollWheelEvent2(0, Points, 1, pixels, 0, 0));
            await Rest();
        }
    }

    /// <summary>A key with what it types; with Control the system's own key for it, Command.</summary>
    public async Task KeyAsync(string key, string types, bool control, bool shift)
    {
        const ulong Shift = 0x20000;
        await KeyWithAsync(key, control ? Command : shift ? Shift : 0);
    }

    /// <summary>What a Mac's keys that are held are to an event (kCGEventFlagMask…).</summary>
    public const ulong Control = 0x40000, Command = 0x100000;

    /// <summary>A key with others held, as an event has them.</summary>
    public async Task KeyWithAsync(string key, ulong held)
    {
        foreach (bool down in new[] { true, false })
        {
            nint made = CGEventCreateKeyboardEvent(0, Places[key], down ? (byte)1 : (byte)0);
            CGEventSetFlags(made, held);
            Post(made);
            await Rest();
        }
    }

    public Task<string> PointerAsync()
    {
        nint asked = CGEventCreate(0);
        CGPoint stands = CGEventGetLocation(asked);
        CFRelease(asked);
        return Task.FromResult(string.Create(CultureInfo.InvariantCulture, $"the pointer was last put at {at.X},{at.Y}; it is at {stands.X},{stands.Y}"));
    }

    /// <summary>The program's windows, what is in each below its title bar, in whose middle its close button stands.</summary>
    public Task<IReadOnlyList<SystemWindow>> WindowsAsync() => Task.FromResult<IReadOnlyList<SystemWindow>>([.. Windows().Select(window =>
    {
        (CGPoint corner, CGPoint size) = FrameOf(window);
        int bar = 0;
        // Alone on the screen it has no title bar in sight, wherever its buttons are said to be.
        bool isAlone = Is(window, FullScreen);
        if (!isAlone && Of(window, "AXCloseButton") is not 0 and nint close)
        {
            (CGPoint closeAt, CGPoint closeSize) = FrameOf(close);
            bar = (int)Math.Round((closeAt.Y - corner.Y + (closeSize.Y / 2)) * 2);
        }
        return new SystemWindow(Text(Of(window, "AXTitle")), SKRectI.Create((int)corner.X, (int)corner.Y + bar, (int)size.X, (int)size.Y - bar), Is(window, InDock) ? "Minimized" : isAlone ? "FullScreen" : "Normal", string.Empty);
    })]);

    private IEnumerable<nint> Windows()
    {
        nint all = Of(program, "AXWindows");
        for (nint i = 0, count = all == 0 ? 0 : CFArrayGetCount(all); i < count; i++)
        {
            yield return CFArrayGetValueAtIndex(all, i);
        }
    }

    private nint Named(string title) => Windows().First(window => Text(Of(window, "AXTitle")) == title);

    /// <summary>By the window's corner, dragged as a person does it.</summary>
    public async Task SizeAsync(string title, int width, int height)
    {
        const int Steps = 8, Inside = 2;
        SKRectI place = (await WindowsAsync()).First(window => window.Title == title).Place;
        (int x, int y) = (place.Right - Inside, place.Bottom - Inside);
        await ButtonAsync("Left", down: true, x, y);
        for (int step = 1; step <= Steps; step++)
        {
            await MoveAsync(x + ((width - place.Width) * step / Steps), y + ((height - place.Height) * step / Steps));
            await Rest();
        }
        await ButtonAsync("Left", down: false, at.X, at.Y);
    }

    public Task StateAsync(string title, string state) => state == "Minimized" ? PressAsync(title, Minimizes) : StandAsync(title, state);

    /// <summary>Goes to the program as by its icon in the Dock: the keys are another program's until then, whoever started it.</summary>
    public async Task FrontAsync()
    {
        nint name = Written("AXFrontmost");
        _ = AXUIElementSetAttributeValue(program, name, CFBooleanTrue);
        CFRelease(name);
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult(IsFront()), TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), "macOS doesn't bring the program to the front");
    }

    /// <summary>Goes to the Finder, as by its icon in the Dock. The program loses the front a moment before the Finder has it, which would take it again from whoever comes between.</summary>
    public async Task LeaveAsync()
    {
        using Process opens = await ChildProcesses.StartAsync(ChildProcesses.Command("/usr/bin/open", ["-a", "Finder"]));
        await opens.WaitForExitAsync(TestContext.Current.CancellationToken);
        using MacHands finder = new(Process.GetProcessesByName("Finder")[0].Id);
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult(!IsFront() && finder.IsFront()), TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), "macOS leaves the program in front as another is gone to");
    }

    private bool IsFront() => Of(program, "AXFrontmost") is not 0 and nint front && CFBooleanGetValue(front) != 0;

    /// <summary>What stands in the program's own menu, beside the apple; the last quits it.</summary>
    public IReadOnlyList<string> AppMenu() => [.. Items().Select(item => Text(Of(item, "AXTitle"))).Where(title => title.Length > 0)];

    /// <summary>Has an item of it chosen, as an assistive program does.</summary>
    public void Choose(string title)
    {
        nint press = Written("AXPress");
        _ = AXUIElementPerformAction(Items().First(item => Text(Of(item, "AXTitle")) == title), press);
        CFRelease(press);
    }

    /// <summary>Quits the program by its icon in the Dock: macOS asks the program then, as it does where the person signs out. Behind Quit the Dock's menu has Force Quit, unseen until
    /// Option is held, which asks nobody.</summary>
    public static async Task QuitInDockAsync(string title)
    {
        using Process dock = Process.GetProcessesByName("Dock")[0];
        nint all = AXUIElementCreateApplication(dock.Id), shows = Written("AXShowMenu"), press = Written("AXPress");
        nint icon = 0;
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult((icon = Children(Children(all).FirstOrDefault()).FirstOrDefault(each => Text(Of(each, "AXTitle")) == title)) != 0), TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), $"the Dock has no \"{title}\", but {string.Join(", ", Children(Children(all).FirstOrDefault()).Select(each => Text(Of(each, "AXTitle"))))}");
        _ = AXUIElementPerformAction(icon, shows);
        nint quits = 0;
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult((quits = Children(Children(icon).FirstOrDefault()).FirstOrDefault(each => Text(Of(each, "AXTitle")) == "Quit")) != 0), TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken),
            $"the Dock's menu has no Quit, but {string.Join(", ", Children(Children(icon).FirstOrDefault()).Select(each => Text(Of(each, "AXTitle"))))}");
        _ = AXUIElementPerformAction(quits, press);
        CFRelease(shows);
        CFRelease(press);
    }

    private IEnumerable<nint> Items() => Children(Children(Children(Of(program, "AXMenuBar")).ElementAt(1)).First());

    private static IEnumerable<nint> Children(nint element)
    {
        nint all = element == 0 ? 0 : Of(element, "AXChildren");
        for (nint i = 0, count = all == 0 ? 0 : CFArrayGetCount(all); i < count; i++)
        {
            yield return CFArrayGetValueAtIndex(all, i);
        }
    }

    /// <summary>Which of the program's windows has the keys, by its title.</summary>
    public string KeysAt() => Of(program, "AXFocusedWindow") is not 0 and nint window ? Text(Of(window, "AXTitle")) : string.Empty;

    /// <summary>What Core Foundation has for yes.</summary>
    private static nint CFBooleanTrue => Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(Foundation), "kCFBooleanTrue"));

    private static nint CFBooleanFalse => Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(Foundation), "kCFBooleanFalse"));

    /// <summary>Brings a window of the program forward with the keys, as from the menu of its windows: another program's may lie over it.</summary>
    public async Task RaiseAsync(string title)
    {
        nint raise = Written("AXRaise");
        _ = AXUIElementPerformAction(Named(title), raise);
        CFRelease(raise);
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult(KeysAt() == title), TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), $"macOS doesn't bring \"{title}\" forward");
    }

    public async Task CloseAsync(string title)
    {
        await RaiseAsync(title);
        await PressAsync(title, "AXCloseButton");
    }

    /// <summary>A button of the window's own bar, by the mouse.</summary>
    private async Task PressAsync(string title, string button)
    {
        (CGPoint corner, CGPoint size) = FrameOf(Of(Named(title), button));
        (int x, int y) = ((int)(corner.X + (size.X / 2)), (int)(corner.Y + (size.Y / 2)));
        await ButtonAsync("Left", down: true, x, y);
        await ButtonAsync("Left", down: false, x, y);
    }

    private static (CGPoint Corner, CGPoint Size) FrameOf(nint element)
    {
        const uint Point = 1, Size = 2;
        CGPoint corner = default, size = default;
        _ = AXValueGetValue(Of(element, "AXPosition"), Point, ref corner);
        _ = AXValueGetValue(Of(element, "AXSize"), Size, ref size);
        return (corner, size);
    }

    /// <summary>What an element says of itself; 0 for nothing. It is held for as long as the test runs.</summary>
    private static nint Of(nint element, string attribute)
    {
        nint name = Written(attribute);
        int failed = AXUIElementCopyAttributeValue(element, name, out nint value);
        CFRelease(name);
        return failed == 0 ? value : 0;
    }

    private static nint Written(string text)
    {
        const uint Utf8 = 0x08000100;
        return CFStringCreateWithCString(0, text, Utf8);
    }

    /// <summary>A word an element says of itself; none for a number or anything else, for which macOS would end the program that asks for it as one.</summary>
    private static string Text(nint text)
    {
        const uint Utf8 = 0x08000100;
        byte[] into = new byte[512];
        return text != 0 && CFGetTypeID(text) == CFStringGetTypeID() && CFStringGetCString(text, into, into.Length, Utf8) != 0 ? System.Text.Encoding.UTF8.GetString(into, 0, Array.IndexOf(into, (byte)0)) : string.Empty;
    }

    public void Dispose()
    {
        if (program != 0)
        {
            CFRelease(program);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct CGPoint(double X, double Y);

    [LibraryImport(Graphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool CGPreflightPostEventAccess();

    [LibraryImport(Graphics)]
    private static partial nint CGEventCreateMouseEvent(nint source, uint kind, double x, double y, uint button);

    [LibraryImport(Graphics)]
    private static partial nint CGEventCreateScrollWheelEvent2(nint source, uint units, uint wheels, int first, int second, int third);

    [LibraryImport(Graphics)]
    private static partial nint CGEventCreateKeyboardEvent(nint source, ushort key, byte down);

    [LibraryImport(Graphics)]
    private static partial nint CGEventCreate(nint source);

    [LibraryImport(Graphics)]
    private static partial CGPoint CGEventGetLocation(nint made);

    [LibraryImport(Graphics)]
    private static partial void CGEventSetFlags(nint made, ulong flags);

    [LibraryImport(Graphics)]
    private static partial void CGEventSetIntegerValueField(nint made, uint field, long value);

    [LibraryImport(Graphics)]
    private static partial void CGEventPost(uint where, nint made);

    [LibraryImport(Services)]
    private static partial byte AXIsProcessTrusted();

    [LibraryImport(Services)]
    private static partial nint AXUIElementCreateApplication(int process);

    [LibraryImport(Services)]
    private static partial int AXUIElementCopyAttributeValue(nint element, nint name, out nint value);

    [LibraryImport(Services)]
    private static partial int AXUIElementPerformAction(nint element, nint name);

    [LibraryImport(Services)]
    private static partial int AXUIElementSetAttributeValue(nint element, nint name, nint value);

    [LibraryImport(Services)]
    private static partial byte AXValueGetValue(nint value, uint kind, ref CGPoint into);

    [LibraryImport(Foundation)]
    private static partial void CFRelease(nint held);

    [LibraryImport(Foundation, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [LibraryImport(Foundation)]
    private static partial nuint CFGetTypeID(nint value);

    [LibraryImport(Foundation)]
    private static partial nuint CFStringGetTypeID();

    [LibraryImport(Foundation)]
    private static partial byte CFStringGetCString(nint text, byte[] into, nint room, uint encoding);

    [LibraryImport(Foundation)]
    private static partial nint CFArrayGetCount(nint all);

    [LibraryImport(Foundation)]
    private static partial nint CFArrayGetValueAtIndex(nint all, nint at);

    [LibraryImport(Foundation)]
    private static partial byte CFBooleanGetValue(nint value);
}
