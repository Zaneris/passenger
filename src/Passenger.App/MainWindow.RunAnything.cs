using Passenger.App.Run;
using Passenger.Core;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>Run Anything, and Choose and Run or Debug: popups over what the open folder runs, each running what is chosen
/// through the window's actions, so Run's and Debug's refusals hold there as they do on the toolbar. Run Anything offers
/// the folder's run configurations (its projects', launch profiles, its own, and its packages' scripts, which are
/// configurations too), then the command lines run from it before (kept with the folder), then what is typed as a command
/// line: those run in a Terminal tab of the open folder, whose shell takes the person's own ways and the folder's own dotnet
/// first, so any of dotnet's commands, or another tool's, runs there as typed. It opens on Ctrl tapped twice, in a focused
/// Terminal too.</summary>
public partial class MainWindow
{
    private void AddRunAnything()
    {
        Add(A.RunAnything, ActionTitles.RunAnything, ActionGroups.Run, ShowRunAnything, NeedsFolder, ("Run", 0, 6), words: ["Command", "Terminal", "Run configuration"]);
        Add(A.ChooseRunConfiguration, ActionTitles.ChooseRunConfiguration, ActionGroups.Run, context => ShowConfigurationChoice(context, debug: false), NeedsFolder, ("Run", 0, 7),
            words: ["Run configuration", "Choose Run Configuration"]);
        Add(A.ChooseDebugConfiguration, ActionTitles.ChooseDebugConfiguration, ActionGroups.Run, context => ShowConfigurationChoice(context, debug: true), NeedsFolder, ("Run", 0, 8),
            words: ["Debug configuration", "Choose Debug Configuration"]);
    }

    /// <summary>Run Anything: a configuration chosen runs (Shift+Enter debugs it), a command line runs in a Terminal tab.</summary>
    private void ShowRunAnything(ActionContext context)
    {
        RunOffer[] offered = [.. ConfigurationChoices(RunWords.RunConfiguration),
            .. session.Configurations.RecentCommands.Select(c => new RunOffer(Words.Verbatim(c), RunWords.RecentInTerminal(ListKeys.RemoveKeys), Command: c) { Recent = true })];
        RunOffersPopup popup = new(TitleOf(A.RunAnything), LaunchWords.RunAnythingHint(OtherwiseKey), offered, commands: true,
            Refusals.NothingToRunYet);
        ProjectSession asked = session;
        popup.Forgot += (_, command) => asked.Configurations.Forget(command);
        popups.Show(popup, chosen => Take(chosen, popup.Otherwise, context));
    }

    /// <summary>Choose and Run, or Debug: a configuration chosen runs or is debugged (Shift+Enter the other way), and Edit
    /// Configurations is offered last.</summary>
    private void ShowConfigurationChoice(ActionContext context, bool debug)
    {
        string id = debug ? A.ChooseDebugConfiguration : A.ChooseRunConfiguration;
        RunOffer[] offered = [.. ConfigurationChoices(Words.Verbatim(string.Empty)), new RunOffer(actions![A.EditConfigurations]!.TitleWhere(context), string.Empty, Action: A.EditConfigurations)];
        RunOffersPopup popup = new(TitleOf(id), debug ? LaunchWords.DebugChoiceHint(OtherwiseKey) : LaunchWords.RunChoiceHint(OtherwiseKey), offered,
            commands: false, Refusals.NoRunConfigurationMatches);
        popups.Show(popup, chosen => Take(chosen, popup.Otherwise != debug, context));
    }

    /// <summary>The key that takes a choice the other way (<see cref="RunOffersPopup.Otherwise"/>), in words.</summary>
    private static Words OtherwiseKey => KeyWords.Of(Avalonia.Input.Key.Enter, Avalonia.Input.KeyModifiers.Shift);

    /// <summary>The configurations as every list shows them (<see cref="Listed"/>), each saying beside its name what stands
    /// there (why it cannot run, say), that it is the one chosen, on which the popup opens, or else <paramref name="detail"/>.</summary>
    private IEnumerable<RunOffer> ConfigurationChoices(Words detail) => Configurations.Select(Listed).Select(l => new RunOffer(l.Shown,
        (l.IsChosen, l.Beside) switch { (true, { } beside) => Clauses.Then(RunWords.ChosenConfiguration, beside), (true, null) => RunWords.ChosenConfiguration, _ => l.Beside ?? detail },
        l.Configuration) { IsChosen = l.IsChosen, IsRefused = l.WhyNot is not null, Tip = l.Tip });

    /// <summary>What was chosen, run: a configuration, chosen as the toolbar's is, then run or debugged by its action; a command
    /// line in a Terminal tab of its own; an action by itself.</summary>
    private void Take(RunOffer? chosen, bool debug, ActionContext context)
    {
        if (chosen?.Configuration is { } configuration)
        {
            SelectConfiguration(configuration.Name);
            Request(debug ? A.Debug : A.RunProgram, context);
        }
        else if (chosen?.Command is { } command)
        {
            IdeErrors.Observe(RunCommandAsync(command));
        }
        else if (chosen?.Action is { } action)
        {
            Request(action, context);
        }
    }

    /// <summary>A command line run in a new Terminal tab of the open folder, as if typed there, and kept with the folder's
    /// state to be offered again once written; refused, saying so, where the tab's shell ended before it could be.</summary>
    private async Task RunCommandAsync(string command)
    {
        if (Folder is not { } folder)
        {
            return;
        }
        ProjectSession asked = session;
        Terminal.TerminalSession shell = await OpenTerminalAt(folder);
        if (!shell.IsRunning)
        {
            Refuse(Refusals.ShellEndedBeforeCommand(command));
            return;
        }
        shell.Write(command + "\r");
        asked.Configurations.Ran(command);
    }
}
