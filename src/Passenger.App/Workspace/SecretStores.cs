using Passenger.App.Aspire;
using Passenger.Core;

namespace Passenger.App.Workspace;

/// <summary>The stores of secrets the tools that keep them own on this machine: .NET's user secrets (<see cref="UserSecrets.Root"/>)
/// and Aspire's (<see cref="AspireSecrets.Root"/>). Each folder Passenger makes in one and each file it writes there is the
/// person's alone, as those tools make each (<see cref="Passenger.Text.FileText.Secret"/>). Safe from any thread.</summary>
public static class SecretStores
{
    /// <summary>Whether a path lies in one of them, at any depth, by its canonical path.</summary>
    public static bool Holds(string path)
    {
        string canonical = PathNames.Canonical(path);
        return PathNames.IsUnder(canonical, PathNames.Canonical(UserSecrets.Root)) || PathNames.IsUnder(canonical, PathNames.Canonical(AspireSecrets.Root));
    }
}
