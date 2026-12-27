using Passenger.App.Workspace;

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
        buildRun.BuildFinished += (_, built) => WhileBound(next, () =>
        {
            if (built.Succeeded)
            {
                next.AotReadiness.Built();
            }
        });
    }

    /// <summary>A work of the window's began or said where it is: one of those a look gives way to has it given up.</summary>
    private void GiveAotWay(WorkChange change)
    {
        if (!change.Ended && GivenWayTo.Contains(change.Work.Id))
        {
            session.AotReadiness.GiveWay();
        }
    }
}
