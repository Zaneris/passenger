using Passenger.App.Containers;

namespace Passenger.App.Endpoints;

/// <summary>What a request's window never writes to its .http file, which people commit: a secret by Passenger's one rule
/// (<see cref="ContainerSecrets"/>) typed out where a <c>{{variable}}</c> could stand.</summary>
public static class RequestSecrets
{
    /// <summary>Whether a header's or a query's value is a secret written out, by its name or by what it holds (Bearer
    /// credentials, a URL's password); one a variable stands in is the person's own way to keep it out.</summary>
    public static bool WrittenOut(string name, string value) =>
        value.Length > 0 && !value.Contains("{{", StringComparison.Ordinal) && (ContainerSecrets.Secret(name) || ContainerSecrets.InValueMasks(value));
}
