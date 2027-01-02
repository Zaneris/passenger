using Passenger.App.Xaml;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>A copy of a build's runtime configuration with switches its build turned off turned on, in a folder of its own,
/// for a program Passenger starts for what it does itself: Avalonia's previewer, a program being profiled. A program a
/// person runs or debugs starts as its build made it, never on one. Let go of once the program has started (.NET's host
/// reads it then alone) or never will.</summary>
public sealed class ConfigurationCopy : IDisposable
{
    private readonly string folder;
    private bool gone;

    private ConfigurationCopy(string folder, string path)
    {
        this.folder = folder;
        Path = path;
    }

    /// <summary>The copy, which <c>dotnet exec --runtimeconfig</c> takes.</summary>
    public string Path { get; }

    /// <summary>The copy for <paramref name="assembly"/> with <paramref name="switches"/> on, the development configuration of
    /// its build beside it, which .NET's host reads by the name of the first; null where its build turns none of them off.</summary>
    public static async Task<ConfigurationCopy?> OfAsync(string assembly, IReadOnlyList<string> switches) => await BackgroundWork.Run(() =>
    {
        if (RuntimeConfig.TurnedOn(assembly, switches) is not { } configuration)
        {
            return null;
        }
        ChildPreviewHost.SweepCopies();
        string own = RuntimeConfig.FileOf(assembly);
        string folder = ChildPreviewHost.NewCopy();
        string path = System.IO.Path.Combine(folder, System.IO.Path.GetFileName(own));
        Directory.CreateDirectory(folder);
        AtomicFile.Write(path, configuration);
        string development = RuntimeConfig.DevelopmentOf(own);
        if (File.Exists(development))
        {
            File.Copy(development, RuntimeConfig.DevelopmentOf(path));
        }
        return new ConfigurationCopy(folder, path);
    });

    public void Dispose()
    {
        if (!gone)
        {
            gone = true;
            ChildPreviewHost.Forget(folder);
        }
    }
}
