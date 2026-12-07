using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>Passenger's package for Unity's editor as Passenger carries it (<c>Unity/Package</c>), read as every plugin of
/// Passenger's is (<see cref="PluginFiles.Carried"/>).</summary>
public static class UnityPackageFiles
{
    private static readonly Lazy<IReadOnlyList<(string Name, string Text)>> Read = new(() => PluginFiles.Carried(typeof(UnityPackageFiles).Assembly, "Unity/Package/"));

    /// <summary>The files, as written into a project's package folder.</summary>
    public static IReadOnlyList<(string Name, string Text)> Carried => Read.Value;
}
