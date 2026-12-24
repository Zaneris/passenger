using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.Core;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>Run, Debug and Profile of the program at hand: the configuration a gutter icon's menu names, else the program
/// of the Explorer's row, else the open file's. Each chooses that configuration in the toolbar and launches it as Run,
/// Debug and Profile do, under their work, so a program is started one way wherever it is asked for.</summary>
public partial class MainWindow
{
    private void AddRunHere()
    {
        Here(A.RunHere, "Run", ActionTitles.RunHere, ActionTitles.RunHereNamed, A.RunProgram);
        Here(A.DebugHere, "Debug", ActionTitles.DebugHere, ActionTitles.DebugHereNamed, A.Debug);
        Here(A.ProfileHere, "Profile", ActionTitles.ProfileHere, ActionTitles.ProfileHereNamed, A.Profile);

        void Here(string id, string verb, Words title, Func<Words, Words> named, string launch) => actions!.Add(new IdeAction(id, title, ActionGroups.Run, c => LaunchHere(c, launch))
        {
            // Untrusted, the folder's projects are never evaluated, so which program a file is in is not known.
            WhyNot = c => Untrusted() ?? (launch == A.RunProgram ? null : session.ComposeDotnet.WhyNothing(ConfigurationHere(c), launch == A.Debug ? "debug" : "profile")) ?? (ConfigurationHere(c) is { } here
                ? here.IsScript && launch != A.RunProgram ? Refusals.ScriptOnlyRuns(here.Name)
                : (launch == A.Debug ? here.NotDebugged(session.Projects) : launch == A.Profile ? here.OnlyDebugged(session.Projects) : null) is { } untaken ? untaken
                : WhyNotHere(here) is { } why ? LaunchWords.CannotDoHere(verb.ToLowerInvariant(), here.Name, why) : null
                : WhyNoProgram(c)),
            TitleIn = c => ConfigurationHere(c) is { } here ? named(here.Name) : title,
            Works = launch,
        });
    }

    /// <summary>Chooses the configuration at hand and launches it by the toolbar's own action; what stopped it, if anything,
    /// is in the status bar.</summary>
    private void LaunchHere(ActionContext context, string launch)
    {
        if (ConfigurationHere(context) is not { } here || !SelectConfiguration(here.Name))
        {
            return;
        }
        if (actions!.Run(launch, context) is { } why)
        {
            status.Text = why;
        }
    }

    /// <summary>The configuration Run, Debug and Profile of the program at hand launch: a gutter icon's, else that of the
    /// project of the Explorer's row (its own menu's, or the one chosen while the Explorer has the keys), else, the
    /// Explorer not having the keys, that of the open file's project.</summary>
    private RunConfiguration? ConfigurationHere(ActionContext context)
    {
        if (context.Configuration is { } named)
        {
            return named;
        }
        if (RowOf(context) is { } row)
        {
            return row is { Kind: NodeKind.Project, Path: { } project } ? ProgramConfiguration(project) : null;
        }
        if (ExplorerHasKeys(context))
        {
            return null;
        }
        return context.File is { } file && session.ProjectOf(file.Path) is { } owner ? ProgramConfiguration(owner.Path) : null;
    }

    /// <summary>The configuration that runs a project: the toolbar's when it does, else the first of the project's that can
    /// run here, else its first; null for a project nothing runs.</summary>
    private RunConfiguration? ProgramConfiguration(string project)
    {
        RunConfiguration? first = null;
        foreach (RunConfiguration configuration in Configurations.Where(c => PathNames.Same(c.Project, project)))
        {
            if (ReferenceEquals(configuration, Configuration))
            {
                return configuration;
            }
            if (first is null || WhyNotHere(first) is not null && WhyNotHere(configuration) is null)
            {
                first = configuration;
            }
        }
        return first;
    }

    private Words WhyNoProgram(ActionContext context) => RowOf(context) is { } row ? LaunchWords.NoProgram(row.Name)
        : ExplorerHasKeys(context) ? NoRow
        : context.File is { } file ? LaunchWords.InNoProgram(file.Name)
        : Refusals.NoFile;
}
