using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The window's look for what native AOT can't do (<see cref="AotReadiness"/>): after each build that succeeds, out of
/// the way of all the person starts.</summary>
public partial class MainWindow
{
    /// <summary>The actions whose work a look gives way to.</summary>
    private static readonly string[] GivenWayTo = [AppActions.Build, AppActions.RunProgram, AppActions.Debug, AppActions.Profile, AppActions.RunTests];

    private void BindAotReadiness(ProjectSession next)
    {
        next.AotReadiness.Starting = () => buildRun.IsBuilding || GivenWayTo.Any(id => actions!.Work.Of(id) is not null);
        next.AotReadiness.Changed += (_, _) => WhileBound(next, () =>
        {
            next.UnstatedPackages.LookAgain();
            next.CSharp?.MarksChanged();
            ShowProjectProblems();
        });
        buildRun.BuildFinished += (_, built) => WhileBound(next, () =>
        {
            if (built.Succeeded)
            {
                next.AotReadiness.Built();
            }
        });
    }

    /// <summary>Problems' rows of the apps looked through only in part, so more may be wrong with them than is said.</summary>
    private IEnumerable<Problem> AotCutShortProblems() => session.AotReadiness.Now.Where(p => p.Partial).Select(p =>
    {
        string name = Path.GetFileNameWithoutExtension(p.Project);
        Words said = PackagesWords.AotCutShort(project: Words.Verbatim(name), size: Sizes.Words(session.AotReadiness.Bound), count: p.Findings.Count);
        return new Problem(ProblemSeverity.Warning, said.English, null, p.Project, new Text.TextPosition(0, 0), name) { Worded = said, Unplaced = true };
    });

    /// <summary>A work of the window's began or said where it is: one of those a look gives way to has it given up.</summary>
    private void GiveAotWay(WorkChange change)
    {
        if (!change.Ended && GivenWayTo.Contains(change.Work.Id))
        {
            session.AotReadiness.GiveWay();
        }
    }
}
