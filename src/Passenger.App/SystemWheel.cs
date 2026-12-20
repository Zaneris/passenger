using System.Runtime.InteropServices;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>What the system says a notch of the wheel moves, read in this one place and put in force for every view that
/// scrolls by its rows (<see cref="WheelSteps"/>): Windows' lines a notch, or a page at a time, and its characters a
/// sideways notch. macOS and Linux say it in each turn's own measure, which <see cref="WheelSteps"/> reads, else nothing,
/// so <see cref="WheelSteps.Default"/> stands. Read as Passenger starts and again as a window comes in front, so a change
/// made in the system's settings reaches every open view with no restart; the lines Settings gives stand in for the
/// system's (<see cref="Choose"/>).</summary>
public static partial class SystemWheel
{
    /// <summary>What a test stands in for the system, asked at each look.</summary>
    private static Func<WheelAsked>? standIn;

    /// <summary>Has <paramref name="system"/> asked in place of the system at each look until the scope ends, its answer
    /// put in force at once: for a test.</summary>
    public static IDisposable StandIn(Func<WheelAsked> system)
    {
        Func<WheelAsked>? before = standIn;
        standIn = system;
        LookAgain();
        return new Ending(() =>
        {
            standIn = before;
            LookAgain();
        });
    }

    /// <summary>What the system said a notch moves at its last look.</summary>
    public static WheelAsked System { get; private set; } = WheelSteps.Default;

    /// <summary>The lines Settings says a notch moves, in the system's place; null to follow the system.</summary>
    private static int? chosen;

    /// <summary>Reads what the system says a notch moves and puts it in force where it changed.</summary>
    public static void LookAgain()
    {
        System = standIn?.Invoke() ?? (OperatingSystem.IsWindows() ? ReadWindows() : WheelSteps.Default);
        PutInForce();
    }

    /// <summary>Has a notch move the lines Settings gives (<see cref="Settings.AppSettings.WheelLines"/>) whatever the system
    /// says, sideways as the system says; null to follow the system again.</summary>
    public static void Choose(int? lines)
    {
        chosen = lines;
        PutInForce();
    }

    private static void PutInForce()
    {
        WheelAsked asked = chosen is { } lines ? System with { Lines = lines, ByPage = false } : System;
        if (asked != WheelSteps.InForce)
        {
            IdeErrors.Write($"Wheel: {asked}{(chosen is null ? string.Empty : " (Settings')")}");
            WheelSteps.InForce = asked;
        }
    }

    private const uint GetWheelScrollLines = 0x0068;
    private const uint GetWheelScrollChars = 0x006C;

    /// <summary>The lines Windows names for a page at a time.</summary>
    private const uint PageScroll = uint.MaxValue;

    /// <summary>The most lines a notch is taken to move, past which Windows' own scroll bars move a page anyway.</summary>
    public const int Most = 100;

    private static WheelAsked ReadWindows()
    {
        uint lines = SystemParametersInfo(GetWheelScrollLines, 0, out uint down, 0) ? down : (uint)WheelSteps.Default.Lines;
        uint characters = SystemParametersInfo(GetWheelScrollChars, 0, out uint across, 0) ? across : (uint)WheelSteps.Default.Characters;
        return new WheelAsked((int)Math.Min(lines, (uint)Most), (int)Math.Min(characters, (uint)Most), ByPage: lines == PageScroll);
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint parameter, out uint value, uint update);

    private sealed class Ending(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}
