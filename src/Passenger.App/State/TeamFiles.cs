using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.State;

/// <summary>The files Passenger writes for a folder's team (its runs of several parts, its layer rules), kept beside the
/// folder's documents in its .passenger (<see cref="PassengerFolder"/>) once trusted. One an earlier Passenger kept at the
/// folder's top is read there while no .passenger holds one, and written where it is read. One Git does not track moves in
/// as the folder opens, once; one Git tracks is never moved by Passenger alone, as the move would delete it from everyone's
/// checkout at the next pull, but offered (<see cref="AppActions.MoveTeamFilesIn"/>). Any thread.</summary>
public static class TeamFiles
{
    /// <summary>Every team file, by its name.</summary>
    public static IReadOnlyList<string> Names { get; } = [RunsFile.FileName, Roslyn.Extension.LayerRules.FileName];

    /// <summary>The file of a name for a folder: the .passenger's where it holds one, else the folder's top's where that holds
    /// one, else the .passenger's where the folder has one, else the folder's top's.</summary>
    public static string Of(string folder, string name) => RemoteVolume.Near(folder, () => Held(folder, name), Path.Join(folder, name));

    private static string Held(string folder, string name)
    {
        string top = Path.Join(folder, name);
        if (Placed(folder, name) is not { } placed || File.Exists(top) && !File.Exists(placed))
        {
            return top;
        }
        return placed;
    }

    /// <summary>Where a folder's team file of a name goes in its .passenger, where the folder is trusted and has one made;
    /// null where it has none.</summary>
    public static string? Placed(string folder, string name)
    {
        if (!WorkspaceTrust.Trusts(folder))
        {
            return null;
        }
        string top = PassengerFolder.TopOf(folder);
        return Directory.Exists(Path.Join(top, PassengerFolder.Name)) && !File.Exists(Path.Join(top, PassengerFolder.Name))
            ? Path.Join(PassengerFolder.DocumentsOf(folder, top), name) : null;
    }

    /// <summary>The team files kept at a folder's top that its .passenger has none of, each with where it would go.</summary>
    public static IReadOnlyList<(string From, string To)> Left(string folder) =>
        [.. Names.Select(name => (From: Path.Join(folder, name), To: Placed(folder, name))).Where(f => f.To is not null && File.Exists(f.From) && !File.Exists(f.To))
            .Select(f => (f.From, f.To!))];
}
