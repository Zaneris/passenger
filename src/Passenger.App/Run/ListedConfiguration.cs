using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>What runs of a configuration now: how many programs of it (an AppHost's configuration counts the AppHosts it
/// starts), and whether the debugger holds every one of them at a stop.</summary>
public readonly record struct ConfigurationRuns(int Running, bool Paused);

/// <summary>A run configuration as every list of them shows it (the toolbar's, Choose and Run, Choose and Debug, Run
/// Anything, Edit Configurations', an agent's workspace): what it is called with how it is now, whether it is the one
/// chosen, and why it cannot run here, or runs without its launch profile; the lists stand in one order (<see cref="Ordered"/>). The window makes it
/// (<see cref="MainWindow.Listed"/>), as it alone knows what runs.</summary>
public sealed record ListedConfiguration(RunConfiguration Configuration, bool IsChosen, ConfigurationRuns Runs, Words? WhyNot)
{
    /// <summary>Its name, with "(running)" after it while a run of it is up, how many run where several do, and "(paused)"
    /// while the debugger holds all of it.</summary>
    public Words Shown => Runs switch
    {
        { Paused: true } => LaunchWords.PausedRow(Words.Verbatim(Configuration.Name)),
        { Running: > 1 } => LaunchWords.AppsRunningRow(Words.Verbatim(Configuration.Name), Runs.Running),
        { Running: 1 } => LaunchWords.RunningRow(Words.Verbatim(Configuration.Name)),
        _ => Words.Verbatim(Configuration.Name),
    };

    /// <summary>What stands beside its name, muted: why it cannot run here, which greys its name too, or that it runs without its
    /// launch profile and why; null for one with nothing to say.</summary>
    public Words? Beside => WhyNot ?? (Configuration.WithoutProfile is { } why ? LaunchWords.RunsWithoutProfile(why) : null);

    /// <summary>Its tip, <see cref="Beside"/> whole with its name; null for one with nothing to say.</summary>
    public Words? Tip => WhyNot is { } why ? LaunchWords.CannotRunHere(Configuration.Name, why)
        : Configuration.WithoutProfile is { } without ? LaunchWords.NamedRunsWithoutProfile(Shown, without) : null;

    /// <summary>What an agent is told of it beside its name, which stays bare as a tool takes it: whether it runs or is paused,
    /// and what stands beside it; null for one with nothing to say.</summary>
    [VerbatimWords("an agent's answer, English in every language")]
    public string? State
    {
        get
        {
            string? now = Runs switch
            {
                { Paused: true } => "paused",
                { Running: > 1 } => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Runs.Running} apps running"),
                { Running: 1 } => "running",
                _ => null,
            };
            string? beside = Beside is not { } said ? null : WhyNot is null ? said.English : $"cannot run here: {said.English}";
            return now is null ? beside : beside is null ? now : $"{now}; {beside}";
        }
    }

    /// <summary>The order every list stands in: those the projects and container files make, the runs of several parts, the
    /// person's own, then the packages' scripts, which are many and seldom chosen.</summary>
    public static IReadOnlyList<T> Ordered<T>(IReadOnlyList<T> generated, IEnumerable<T> several, IEnumerable<T> own, Func<T, RunConfiguration> of) =>
        [.. generated.Where(g => !of(g).IsPackageScript), .. several, .. own, .. generated.Where(g => of(g).IsPackageScript)];
}
