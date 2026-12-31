using Passenger.Core;

namespace Passenger.App.Run.Devices;

/// <summary>A platform an app runs on, every fact of it its entry's alone (<see cref="DevicePlatforms.All"/>): the name
/// a target framework gives it after its dash, the name people know it by, the words a launch profile's name may say it
/// in, and where its apps run: only through a target of it (a device, an emulator, a simulator), on this machine, or
/// both. Its targets are listed by its own workload's code (<c>AndroidDevices</c>, <c>AppleSimulators</c>).</summary>
public sealed record DevicePlatform(TargetPlatform Platform, [VerbatimWords("a platform's name")] string Name)
{
    /// <summary>The platform a target framework names after its dash (<see cref="FrameworkNames"/>); null for a head of
    /// no platform.</summary>
    public string? Framework { get; init; }

    /// <summary>Whether a framework is its only where it names the platform's version too, as a Windows app's head of
    /// several does (<c>net11.0-windows10.0.19041.0</c>), a Windows desktop app's (<c>net11.0-windows</c>) running here as
    /// it is.</summary>
    public bool NamedWithVersion { get; init; }

    /// <summary>The words a launch profile's name says it in beside its framework's name, each a run of words.</summary>
    public IReadOnlyList<IReadOnlyList<string>> ProfileWords { get; init; } = [];

    /// <summary>Whether what its framework builds runs only through a target of it, never as a program .NET starts here.</summary>
    public bool RunsElsewhere { get; init; }

    /// <summary>Whether a run needs one of its targets chosen, there being none on this machine.</summary>
    public bool NeedsTarget { get; init; }

    /// <summary>Whether this machine runs its apps, as Windows' on Windows and Mac Catalyst's on a Mac.</summary>
    public Func<bool> RunsHere { get; init; } = () => false;
}

/// <summary>The platforms an app runs on, one entry each, which DeviceTargets, the chooser and the launch read rather
/// than naming a platform (RegistrationRulesTests refuses a platform's arm written elsewhere).</summary>
public static class DevicePlatforms
{
    /// <summary>Every platform, one entry each, in <see cref="TargetPlatform"/>'s order.</summary>
    public static IReadOnlyList<DevicePlatform> All { get; } =
    [
        new(TargetPlatform.Android, "Android") { Framework = FrameworkNames.Android, RunsElsewhere = true, NeedsTarget = true },
        new(TargetPlatform.Ios, "iOS") { Framework = FrameworkNames.Ios, RunsElsewhere = true, NeedsTarget = true },
        new(TargetPlatform.MacCatalyst, "Mac Catalyst")
        {
            Framework = FrameworkNames.MacCatalyst,
            ProfileWords = [["mac", "catalyst"]],
            RunsElsewhere = true,
            RunsHere = OperatingSystem.IsMacOS,
        },
        new(TargetPlatform.Windows, "Windows") { Framework = FrameworkNames.Windows, NamedWithVersion = true, RunsHere = OperatingSystem.IsWindows },
        // A head of no platform is named by what it runs on.
        new(TargetPlatform.Desktop, ".NET"),
    ];

    /// <summary>A platform's entry.</summary>
    public static DevicePlatform Of(TargetPlatform platform) => All[(int)platform];
}
