using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>The messages waiting for the design's windows handed to them, as Application.DoEvents hands them, but only for so long and so often: a window that throws before it says that it is painted is
/// asked to paint again at once, for good, and the designer would answer nothing more.</summary>
internal sealed partial class Pump
{
    /// <summary>How often windows may fail until the rest waits, and how long it may all take.</summary>
    private const int MostFailures = 50;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(20);

    private nint window;
    private int failures;

    public void Run()
    {
        const uint Takes = 1, Quit = 0x12;
        long began = Stopwatch.GetTimestamp();
        failures = 0;
        while (PeekMessageW(out Message message, 0, 0, 0, Takes) && message.Number != Quit)
        {
            window = message.Window;
            TranslateMessage(in message);
            DispatchMessageW(in message);
            window = 0;
            if (failures >= MostFailures || Stopwatch.GetElapsedTime(began) > Longest)
            {
                StandardOutput.Log.WriteLine($"The design's windows are left with what waits for them: {failures} failed in {Stopwatch.GetElapsedTime(began).TotalSeconds:0.0} s");
                break;
            }
        }
    }

    /// <summary>A failure came out of a window: the control whose message it was where that made the rest wait, so that it can be stopped; one that fails now and then is drawn all the same.</summary>
    public Control? Failed() => ++failures < MostFailures || window == 0 ? null : Control.FromChildHandle(window);

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Number;
        public nint W;
        public nint L;
        public uint Time;
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out Message message, nint window, uint first, uint last, uint how);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TranslateMessage(in Message message);

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(in Message message);
}
