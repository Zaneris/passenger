using Passenger.Core;

namespace Passenger.App.Aspire;

/// <summary>What deploy steps lack here (<see cref="DeployMissing"/>) in the person's language, the steps named first and
/// agreeing with how many they are: kept apart from <see cref="DeployLogins"/>, which the unit tests compile without the
/// App's words.</summary>
public static class DeployLoginWords
{
    /// <summary>The steps named, each lacking the same.</summary>
    public static Words Of(IReadOnlyList<string> steps, DeployMissing missing)
    {
        Words named = Plural.Listed(Words.Names(steps));
        return missing.Lack switch
        {
            DeployLack.AzureCli => AspireWords.NeedsAzureCli(named, steps.Count),
            DeployLack.AzureLogin => AspireWords.NeedsAzureLogin(named, steps.Count, missing.Detail),
            DeployLack.Helm => AspireWords.NeedsHelm(named, steps.Count),
            DeployLack.KubernetesContext => AspireWords.NeedsKubernetesContext(named, steps.Count, Plural.Listed(Words.Names(missing.Detail.Split('\n')))),
            _ => AspireWords.NeedsEngine(named, steps.Count, missing.Problem ?? missing.Detail),
        };
    }
}
