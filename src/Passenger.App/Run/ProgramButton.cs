using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>What a button that starts, ends or holds a program shows and says (#3792): the action a press runs, whose keys
/// its tip names, its icon, and its words, a screen reader's too, which name the program it is for. The one place each is
/// said, so the Run window's, the Debug window's and the toolbar's never tell one thing two ways; the actions' own titles,
/// which say the window, are Find Action's and Settings'.</summary>
public sealed record ProgramButton(string Action, string Icon, Words Said)
{
    /// <summary>Starts <paramref name="program"/> again, ended first where it runs.</summary>
    public static ProgramButton Rerun(string action, Words? program) => new(action, IconKeys.Rerun, program is null ? ActionTitles.Rerun : LaunchWords.RerunNamed(program));

    /// <summary>Ends <paramref name="program"/>.</summary>
    public static ProgramButton Stop(string action, Words? program) => new(action, IconKeys.Stop, program is null ? ActionTitles.Stop : LaunchWords.StopNamed(program));
}
