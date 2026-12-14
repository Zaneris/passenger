using Passenger.Core;

namespace Passenger.App.Settings;

/// <summary>A proxy's password, kept in the system's store under <see cref="Service"/> and the proxy's host, never in
/// settings.json or the log: read as the proxy in force is built, so a change made in the store (by another Passenger,
/// or the person) is the one used.</summary>
public static class NetworkProxy
{
    /// <summary>The store's service, as the person's Keychain, Credential Manager or Secret Service lists it.</summary>
    public const string Service = "Passenger proxy";

    /// <summary>The password kept for the proxy at <paramref name="host"/>, or null where none is.</summary>
    public static string? Password(string? host) => host is { Length: > 0 } ? SystemCredentials.Read(Service, host) : null;

    /// <summary>Keeps the proxy at <paramref name="host"/>'s password, in place of any kept; in this process's memory
    /// alone where the system has no store or it refused it.</summary>
    public static bool Keep(string host, string password) => SystemCredentials.Store(Service, host, password);

    /// <summary>Forgets the password kept for the proxy at <paramref name="host"/>, where one is.</summary>
    public static void Forget(string host) => SystemCredentials.Forget(Service, host);
}
