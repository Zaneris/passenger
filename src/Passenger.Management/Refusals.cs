namespace System.Management;

/// <summary>Why something asked of Windows' management isn't answered here, by its name: never an answer made up, nor an empty one a program could take for one.</summary>
internal static class Refusals
{
    /// <summary>A call of these classes nothing here does.</summary>
    public static ManagementException Of(string member) => new(ManagementStatus.NotSupported, $"{member} is Windows Management's and isn't answered on this system.");

    /// <summary>A question of a kind nothing here answers.</summary>
    public static ManagementException OfClass(string name) => new(ManagementStatus.InvalidClass, $"{name} isn't answered on this system.");

    /// <summary>What the system tells no normal user, or not at all: a program that goes by it has to know that it has none.</summary>
    public static ManagementException OfSecret(string name) => new(ManagementStatus.AccessDenied, $"This system doesn't tell a program {name}.");
}
