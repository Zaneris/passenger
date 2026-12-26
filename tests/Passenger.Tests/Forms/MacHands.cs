using System.Runtime.InteropServices;

namespace Passenger.Tests.Forms;

/// <summary>A person's hands on a Mac's own screen, by events as its mouse gives them: on a runner alone, as they move the pointer of whoever sits there. The windows are asked of
/// the program itself.</summary>
internal sealed partial class MacHands : IHands
{
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    private bool isHeld;

    public MacHands() => Assert.True(OperatingSystem.IsMacOS() && TestRun.OnRunner, "a person's own pointer is theirs");

    public bool HasManager => true;

    /// <summary>Whether macOS lets the tests press and move its mouse: a runner's settings say so, and it may do without.</summary>
    public static bool MayPress => CGPreflightPostEventAccess();

    public Task MoveAsync(int x, int y)
    {
        const uint Moved = 5, Dragged = 6;
        Send(isHeld ? Dragged : Moved, x, y);
        return Task.CompletedTask;
    }

    public Task ButtonAsync(string button, bool down, int x, int y)
    {
        const uint Down = 1, Up = 2;
        Assert.Equal("Left", button);
        isHeld = down;
        Send(down ? Down : Up, x, y);
        return Task.CompletedTask;
    }

    private static void Send(uint kind, int x, int y)
    {
        const uint AsHardware = 0, Left = 0;
        nint made = CGEventCreateMouseEvent(0, kind, x, y, Left);
        CGEventPost(AsHardware, made);
        CFRelease(made);
    }

    private static NotSupportedException Not() => new("nothing a test does on a Mac's own screen yet");

    public Task<IReadOnlyList<SystemWindow>> WindowsAsync() => throw Not();

    public Task<string> PointerAsync() => throw Not();

    public Task TurnAsync(int notches, int x, int y) => throw Not();

    public Task KeyAsync(string key, string types, bool control, bool shift) => throw Not();

    public Task SizeAsync(string title, int width, int height) => throw Not();

    public Task StateAsync(string title, string state) => throw Not();

    public Task CloseAsync(string title) => throw Not();

    public void Dispose()
    {
    }

    [LibraryImport(Graphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool CGPreflightPostEventAccess();

    [LibraryImport(Graphics)]
    private static partial nint CGEventCreateMouseEvent(nint source, uint kind, double x, double y, uint button);

    [LibraryImport(Graphics)]
    private static partial void CGEventPost(uint where, nint made);

    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static partial void CFRelease(nint held);
}
