using Passenger.App.Agents;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A person's rules in their agents that blocked tools of Passenger's by names those no longer have (#4296): they block
/// nothing, and no agent says so, so a bar over the editors names them as the window opens a folder, until they are written
/// anew or the person hides it, in every window; Settings' Agents page goes on saying it beside the agent. Only the person has
/// them written, shown the change first. Never in a window nobody sees, or an agent's own, nor where Settings have Passenger not
/// look at the agents.</summary>
public partial class MainWindow
{
    /// <summary>The agents found with such rules, as last read.</summary>
    private IReadOnlyList<AgentOffer> agentsUnblocked = [];

    /// <summary>The session the agents' rules were last read for.</summary>
    private ProjectSession? rulesRead;

    /// <summary>The last look at the agents' rules, done once the bar says what it found.</summary>
    public Task AgentRulesRead { get; private set; } = Task.CompletedTask;

    private void AddAgentRules()
    {
        AgentRulesBanner.Link(AgentWords.WriteRulesAnew, () =>
        {
            if (!RefusedToAgentsInput(AgentConnector.PersonsAlone))
            {
                IdeErrors.Observe(WriteAgentRulesAsync());
            }
        });
        HideLink(AgentRulesBanner, () => [.. agentsUnblocked.Select(RulesKey)], ShowAgentRules);
    }

    /// <summary>What the bar is hidden by: the agent and the rules it has, so another rule brings it back.</summary>
    private static string RulesKey(AgentOffer offer) =>
        HiddenBanner.Key(HiddenBanner.AgentRules, string.Join('|', (string[])[offer.State.Surface.Id, .. offer.State.Rules.SelectMany(found => found.Rules.Where(rule => rule.Blocks).Select(rule => $"{found.Path}:{rule.Written}"))]));

    /// <summary>Reads the agents' rules for the folder open now, once.</summary>
    private void ReadAgentRules()
    {
        if (Unseen || AgentsOwn || !settings.OfferAgents || rulesRead == session)
        {
            return;
        }
        rulesRead = session;
        AgentRulesRead = ReadAgentRulesAsync();
        IdeErrors.Observe(AgentRulesRead);
    }

    private async Task ReadAgentRulesAsync()
    {
        ProjectSession asked = session;
        IReadOnlyList<AgentOffer> found = [.. (await Connector.ReadAsync()).Where(offer => offer.Unblocked)];
        if (session == asked)
        {
            agentsUnblocked = found;
            ShowAgentRules();
        }
    }

    private void ShowAgentRules()
    {
        AgentOffer[] said = [.. agentsUnblocked.Where(offer => !BannerHidden(RulesKey(offer)))];
        string[] names = [.. said.SelectMany(offer => offer.State.Rules).SelectMany(found => found.Rules).Where(rule => rule.Blocks).Select(rule => rule.Written).Distinct(StringComparer.Ordinal)];
        AgentRulesBanner.Say(said.Length == 0 ? null
            : AgentWords.RulesBlockNothing(agents: Plural.Listed([.. said.Select(offer => offer.State.Surface.Name)]), rules: FewNames.Of(names)));
    }

    private async Task WriteAgentRulesAsync()
    {
        if (await Connector.WriteRulesAsync(agentsUnblocked, this) is { } failed)
        {
            Refuse(failed);
        }
        await ReadAgentRulesAsync();
    }
}
