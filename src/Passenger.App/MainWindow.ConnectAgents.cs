using Passenger.App.Agents;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The window's connecting of the agents installed on this computer (<see cref="AgentConnector"/>), which Settings'
/// Agents page lists; and its offer, made once as a trusted folder with projects opens: the agents installed that are not
/// connected, or whose settings name a Passenger that is gone, each named once for Passenger's whole state, unless Settings
/// turn the looking off or the person answered Don't Ask Again. Never in a window nobody sees, nor while an agent works in
/// it.</summary>
public partial class MainWindow
{
    private AgentConnector? connector;

    /// <summary>The folder the agents were last looked for with, so a folder is looked at once a window.</summary>
    private string? agentsLookedFor;

    /// <summary>The offer showing now; null with none.</summary>
    private AgentsFoundDialog? agentsOffered;

    /// <summary>The window's connecting of agents.</summary>
    public AgentConnector Connector => connector ??= new(() => Folder, () => settings, WriteAgentFileAsync);

    /// <summary>The offer to connect the agents found, while it shows.</summary>
    public AgentsFoundDialog? AgentsOffered => agentsOffered;

    /// <summary>The last look for agents to offer, done once it has offered them or found none to.</summary>
    public Task AgentsLooked { get; private set; } = Task.CompletedTask;

    /// <summary>A project's own file for an agent changed from its text as it is now, as one command of Undo.</summary>
    private Task<Words?> WriteAgentFileAsync(Words title, string file, Func<string?, (string? Text, Words? Problem)> change) =>
        ChangeFileAsync(title, [file], () =>
        {
            FileText? now = File.Exists(file) ? FileText.Load(file) : null;
            if (now is null && File.Exists(file))
            {
                return AgentWords.AgentFileUnread(PathNames.Shown(file, Folder), AgentWords.FileNotRead);
            }
            (string? text, Words? problem) = change(now?.Text);
            if (text is not null)
            {
                _ = now is null ? FileText.SaveNew(file, text) : FileText.SaveOver(file, now, text);
            }
            return problem;
        });

    /// <summary>Looks for agents to offer once the window's folder is trusted and has projects, off the window's thread,
    /// once a folder.</summary>
    private void OfferAgents()
    {
        UiThread.Check();
        if (Unseen || !settings.OfferAgents || Folder is not { } folder || agentsLookedFor == folder || !session.Trusted || Projects.Count == 0
            || AgentAsks.Beside || AgentAsks.Inputting)
        {
            return;
        }
        agentsLookedFor = folder;
        AgentsLooked = OfferAgentsAsync(folder, anew: false);
        IdeErrors.Observe(AgentsLooked);
    }

    /// <summary>Looks for agents and shows the offer whoever sees the window and whatever it named before: a screenshot's.</summary>
    public void ShowAgentsOffer()
    {
        UiThread.Check();
        AgentsLooked = OfferAgentsAsync(Folder, anew: true);
        IdeErrors.Observe(AgentsLooked);
    }

    /// <summary>Offers the agents installed and not connected that no offer has named as they are now
    /// (<see cref="AgentOffers.Asks"/>), or each of them where <paramref name="anew"/> asks whatever was named.</summary>
    private async Task OfferAgentsAsync(string? folder, bool anew)
    {
        // A window keeping no state makes the offer alone (a screenshot's), keeping nothing of what it came to.
        StateDocument<AgentOffersState>? state = keepsWorkspace ? Store().AgentOffers : null;
        AgentOffersState kept = state is null ? new() : await state.ValueAsync();
        if (kept.Never && !anew)
        {
            return;
        }
        IReadOnlyList<AgentOffer> found = await Connector.ReadAsync();
        if (state is not null && AgentOffers.Missing(kept.Offered, found.Select(offer => offer.State)) is { Count: > 0 } missing)
        {
            state.Set(state.Value with { Offered = [.. state.Value.Offered.Union(missing, StringComparer.Ordinal)] });
        }
        AgentOffer[] offers = [.. found.Where(offer => offer.Offered && (anew || AgentOffers.Asks(kept.Offered, offer.State)))];
        if (Folder != folder || UnpromptedQuestion.IsInTheWay || offers.Length == 0 || (!anew && !settings.OfferAgents))
        {
            return;
        }
        AgentsFoundDialog asking = new(offers);
        agentsOffered = asking;
        UnpromptedQuestion? shown = null;
        asking.Closed += (_, _) =>
        {
            agentsOffered = null;
            if (asking.Answered == AgentsAnswer.Never)
            {
                state?.Set(state.Value with { Never = true });
            }
            if (asking.Answered is null && shown is { WasTaken: false })
            {
                SayWhereItStays(SettingsDialog.PlaceOf(SettingsDialog.AgentsPage), SettingsDialog.AgentsPage);
            }
            if (asking.Answered == AgentsAnswer.Connect)
            {
                IdeErrors.Observe(ConnectAgentsAsync(asking.Chosen));
            }
        };
        shown = UnpromptedQuestion.Show(asking, this, () => state?.Set(state.Value with
        {
            Offered = [.. state.Value.Offered.Union(offers.Select(offer => AgentOffers.KeyOf(offer.State)), StringComparer.Ordinal)],
        }));
    }

    /// <summary>Connects each agent as its plan says, in turn, and says what it came to: those connected, or the first that
    /// failed with why.</summary>
    private async Task ConnectAgentsAsync(IReadOnlyList<AgentPlan> plans)
    {
        List<Words> connected = [];
        Words? failed = null;
        foreach (AgentPlan plan in plans)
        {
            if (await Connector.ApplyAsync(plan) is { } why)
            {
                failed ??= AgentWords.AgentNotChanged(plan.Surface.Name, why);
            }
            else
            {
                connected.Add(plan.Surface.Name);
            }
        }
        if (failed is not null)
        {
            Refuse(failed);
        }
        else if (connected.Count > 0)
        {
            Say(AgentWords.ConnectedAgents(Words.Joined(", ", connected)));
        }
    }
}
