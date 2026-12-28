using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>What a button that starts, ends or holds a program shows and says (#3792): the action a press runs, whose keys
/// its tip names, its icon, and its words, a screen reader's too, which name the program it is for. The one place each is
/// said, so the Run window's, the Debug window's and the toolbar's never tell one thing two ways; the actions' own titles,
/// which say the window, are Find Action's and Settings'.</summary>
public sealed record ProgramButton(string Action, string Icon, Words Said)
{
    /// <summary>The word beside its icon where the button has one (<see cref="ToolButtons.Word"/>), else its words.</summary>
    public Words? Word { get; init; }

    /// <summary>The toolbar's Run, Debug or Profile (<paramref name="action"/>): starts the configuration chosen, or, while a
    /// program that action started of it runs (<paramref name="running"/>, its name), ends that and starts it again.</summary>
    public static ProgramButton Start(string action, Words? running) => (action, running) switch
    {
        (AppActions.Debug, null) => new(action, IconKeys.Debug, ActionTitles.Debug),
        (AppActions.Profile, null) => new(action, IconKeys.Profile, ActionTitles.Profile),
        (_, null) => new(action, IconKeys.Run, ActionTitles.RunProgram) { Word = ActionTitles.RunProgram },
        (AppActions.Debug, { } debugged) => new(action, IconKeys.Rerun, LaunchWords.RerunInDebugger(debugged)),
        (AppActions.Profile, { } profiled) => new(action, IconKeys.Rerun, LaunchWords.RerunInProfiler(profiled)),
        (_, { } ran) => Rerun(action, ran) with { Word = ActionTitles.Rerun },
    };

    /// <summary>Starts <paramref name="program"/> again, ended first where it runs.</summary>
    public static ProgramButton Rerun(string action, Words? program) => new(action, IconKeys.Rerun, program is null ? ActionTitles.Rerun : LaunchWords.RerunNamed(program));

    /// <summary>Pauses <paramref name="program"/>, which the debugger has, as it runs.</summary>
    public static ProgramButton Pause(Words? program) => new(AppActions.Pause, IconKeys.Pause, program is null ? ActionTitles.Pause : LaunchWords.PauseNamed(program));

    /// <summary>Lets <paramref name="program"/>, paused in the debugger, go on.</summary>
    public static ProgramButton Resume(Words? program) => new(AppActions.Resume, IconKeys.Resume, program is null ? ActionTitles.Resume : LaunchWords.ResumeNamed(program));

    /// <summary>Ends <paramref name="program"/>.</summary>
    public static ProgramButton Stop(string action, Words? program) => new(action, IconKeys.Stop, program is null ? ActionTitles.Stop : LaunchWords.StopNamed(program));
}
