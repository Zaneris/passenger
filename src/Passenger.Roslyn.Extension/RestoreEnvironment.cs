namespace Passenger.Roslyn.Extension;

/// <summary>The global properties the server's own restores take, given as the server's environment, which each dotnet
/// restore it starts inherits and MSBuild reads as properties: a solution's restore then maps its projects as the solution
/// configuration named, as a build of it given that configuration does. Only the variables given here are ever taken away
/// again, so one the server started with stays.</summary>
internal static class RestoreEnvironment
{
    private static readonly Lock Gate = new();

    /// <summary>The variables given here last, by name.</summary>
    private static readonly HashSet<string> Given = new(StringComparer.Ordinal);

    /// <summary>Gives these properties from now on, taking away those given before that these leave out; where a feed can't be
    /// reached, what a restore takes then too.</summary>
    public static void Give(IReadOnlyDictionary<string, string> properties, RestoreTurn turn)
    {
        if (turn.Away)
        {
            properties = new Dictionary<string, string>(properties.Concat(RestoreTurn.Unreached(turn.Unchecked)));
        }
        lock (Gate)
        {
            foreach (string gone in Given.Where(name => !properties.ContainsKey(name)).ToList())
            {
                Environment.SetEnvironmentVariable(gone, null);
                Given.Remove(gone);
            }
            foreach ((string name, string value) in properties)
            {
                Environment.SetEnvironmentVariable(name, value);
                Given.Add(name);
            }
        }
    }
}
