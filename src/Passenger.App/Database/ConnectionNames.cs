using System.Globalization;
using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Which connection a name means, as several may have it: the one place a connection is looked for by its name, and
/// where those of one name are told apart for every place that names one (<see cref="DatabaseSource.Named"/>).</summary>
public static class ConnectionNames
{
    /// <summary>Every connection <paramref name="name"/> means: the one told apart by it, else each called so, else each called
    /// so in other letters. Whoever asks goes on with one alone, never with the first of several.</summary>
    public static IReadOnlyList<DatabaseSource> By(IReadOnlyList<DatabaseSource> listed, string name)
    {
        foreach (Func<DatabaseSource, bool> means in (Func<DatabaseSource, bool>[])[s => s.Named.English == name, s => s.Name == name,
            s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || s.Named.English.Equals(name, StringComparison.OrdinalIgnoreCase)])
        {
            if (listed.Where(means).ToArray() is { Length: > 0 } meant)
            {
                return meant;
            }
        }
        return [];
    }

    /// <summary>Connections each with what tells it apart from the others of its name (<see cref="DatabaseSource.Apart"/>): where
    /// it was found or that it was made by hand; for those alike in that, their projects' folders, then what they open, then a
    /// number.</summary>
    internal static IReadOnlyList<DatabaseSource> ToldApart(IReadOnlyList<DatabaseSource> listed)
    {
        DatabaseSource[] told = [.. listed.Select(s => s.Apart is null ? s : s with { Apart = null })];
        int[][] alike = [.. Enumerable.Range(0, told.Length).GroupBy(at => told[at].Name.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => g.ToArray()).Where(g => g.Length > 1)];
        if (alike.Length == 0)
        {
            return told;
        }
        foreach (int[] of in alike)
        {
            foreach (int at in of)
            {
                told[at] = told[at] with { Apart = Where(told[at]) };
            }
            foreach (Func<DatabaseSource, Words?> closer in (Func<DatabaseSource, Words?>[])[PlaceOf, OpenedBy])
            {
                foreach (int at in of.GroupBy(at => told[at].Apart!.English, StringComparer.OrdinalIgnoreCase).Where(same => same.Count() > 1).SelectMany(same => same).ToList())
                {
                    told[at] = told[at] with { Apart = closer(told[at]) ?? told[at].Apart };
                }
            }
        }
        // One made by hand may be called what another is told apart by.
        HashSet<string> taken = new(StringComparer.OrdinalIgnoreCase);
        for (int at = 0; at < told.Length; at++)
        {
            Words apart = told[at].Apart ?? Where(told[at]);
            for (int number = 2; !taken.Add(told[at].Named.English); number++)
            {
                told[at] = told[at] with { Apart = DatabaseWords.NameNumbered(apart, number) };
            }
        }
        return told;
    }

    private static Words Where(DatabaseSource source) => source.FoundWhere ?? DatabaseWords.MadeByHand;

    private static Words? PlaceOf(DatabaseSource source) => source.Found is null || source.Place is null or "." ? null : source.Place;

    /// <summary>What a connection opens: its file, else its database at its server, with the host it is reached through.</summary>
    private static Words? OpenedBy(DatabaseSource source)
    {
        if (source.FileOpened is { } file)
        {
            return PathNames.Relative(file, source.Folder) ?? file;
        }
        try
        {
            (string host, int port) = source.Engine.Endpoint(source.ConnectionString);
            string at = port > 0 ? string.Create(CultureInfo.InvariantCulture, $"{host}:{port}") : host;
            Words opened = source.Database.Length == 0 ? Words.Verbatim(at) : DatabaseWords.NamedAt(ContainerSecrets.InSaid(source.Database), at);
            return source.Tunnel is { } tunnel ? DatabaseWords.ThroughTunnel(opened, tunnel.Host) : opened;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
