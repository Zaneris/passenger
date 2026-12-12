using Passenger.Core;

namespace Passenger.App;

/// <summary>An action the person asked for, refused for want of what Passenger installs (a refusal <see cref="Refusals.Mended"/>
/// names its install): that install is run, its own question saying first why the action was refused and that it runs
/// again, and once its work tells it succeeded the action is asked for again where it was first asked. An agent's action
/// is only refused: an install stays the person's.</summary>
public partial class MainWindow
{
    /// <summary>Offers the install that mends <paramref name="why"/>, <paramref name="refused"/>'s refusal where the person
    /// asked for it; false where no install mends it, an agent asked, or that install cannot run here.</summary>
    private bool OfferInstall(Words why, string refused, ActionContext context)
    {
        // An action asked for again once its install was done is refused as it is: the install is not offered twice.
        if (context.ByAgent || context.Mending is not null || Refusals.MendedBy(why) is not { } install || actions![refused] is not { } action || actions[install] is not { } installing)
        {
            return false;
        }
        ActionContext mending = context.ToMend(new Mend(why, action.PlainTitle));
        if (installing.WhyNot(mending) is not null)
        {
            return false;
        }
        IdeErrors.Observe(InstallThenAsync(install, mending, refused, context));
        return true;
    }

    /// <summary>The action an install mends asked for again once it has installed and the window has taken it up (an SDK's
    /// projects read again with it): waiting until then, so it is not refused for the same want, offering the install again;
    /// forgotten as the person asks for anything else, or after <see cref="MendTakenUpLimit"/>.</summary>
    private (string Action, ActionContext Context, string Install, Deadline Until)? awaitingMend;

    /// <summary>How long an install's action waits to be taken up before it is forgotten, so it never runs long after.</summary>
    private static readonly TimeSpan MendTakenUpLimit = TimeSpan.FromMinutes(5);

    /// <summary>Runs <paramref name="install"/>, then asks for <paramref name="refused"/> again once it has installed.</summary>
    private async Task InstallThenAsync(string install, ActionContext mending, string refused, ActionContext context)
    {
        if (await InstalledAsync(install, mending))
        {
            awaitingMend = (refused, context.ToMend(mending.Mending!), install, Deadline.In(MendTakenUpLimit));
            FollowMended();
        }
    }

    /// <summary>Asks for the action an install mended again once it is no longer refused for that install's want: as the
    /// install ends and as what greys the window's actions changes (<see cref="FollowActionButtons"/>, .NET found).</summary>
    private void FollowMended()
    {
        if (awaitingMend is not { } waiting)
        {
            return;
        }
        if (waiting.Until.Passed)
        {
            awaitingMend = null;
            return;
        }
        if (actions!.WhyNot(waiting.Action, waiting.Context) is { } why && Refusals.MendedBy(why) == waiting.Install)
        {
            return;
        }
        awaitingMend = null;
        Request(waiting.Action, waiting.Context);
    }

    /// <summary>Whether an install, run and heard as an agent's ide_action is (<see cref="ActionWork.Hear"/>), told its work
    /// succeeded: heard in a flow of its own, so the action asked for after it is not.</summary>
    private async Task<bool> InstalledAsync(string install, ActionContext mending)
    {
        Hearing heard = ActionWork.Hear();
        Words? not = actions!.Run(install, mending);
        heard.Ran();
        if (not is not null)
        {
            Refuse(not);
            return false;
        }
        await heard.DoneAsync(CancellationToken.None);
        return heard.Outcome is (false, _);
    }

    /// <summary>A start of Run's or Debug's whose refusal, met partway (no Godot found as its plan is made), offers the
    /// install that mends it, as a refusal before it does (<see cref="Request"/>).</summary>
    private async Task OfferingInstallAsync(Task<Words?> start, string action, ActionContext context)
    {
        if (await start is { } why)
        {
            OfferInstall(why, action, context);
        }
    }

    /// <summary>An install's question as it asks it here: where it was asked to mend a refusal, why first and that the action
    /// refused runs again once installed.</summary>
    private static Words Mending(ActionContext context, Words question) =>
        context.Mending is { } mend ? Words.Joined("\n\n", WindowWords.InstallMends(mend.Why, mend.Again), question) : question;
}
