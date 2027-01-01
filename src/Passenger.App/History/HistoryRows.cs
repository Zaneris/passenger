using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App.History;

/// <summary>A row of a Local History: a change set that touched what the history is of (a file or a folder), titled by
/// its name or by what it did, the newest first. A file's row carries what the file held before the set, which its diff
/// shows and Revert puts back; the row of a text typed and not saved carries that text.</summary>
public sealed record HistoryRow(long Set, DateTimeOffset Time, Words Title, string? Name, bool IsLabel, bool System)
{
    /// <summary>Whether its version is a text typed and not saved, rather than the file before a change.</summary>
    public bool IsUnsaved { get; init; }

    /// <summary>A file's content before the set, by hash: null when the file did not exist then.</summary>
    public string? Version { get; init; }

    /// <summary>Where the file was then, before a rename since.</summary>
    public string? PathThen { get; init; }

    /// <summary>The files the set touched there.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];
}

/// <summary>A file of a folder that is not now what it was before a row's change set: its content then and now by hash,
/// null where it did not exist.</summary>
public sealed record HistoryDifference(string Path, string? Then, string? Now)
{
    /// <summary>What happened to it since: made, deleted, or changed.</summary>
    public ChangeKind Kind => Then is null ? ChangeKind.Added : Now is null ? ChangeKind.Deleted : ChangeKind.Modified;

    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>What a history shows, worked out from what Local History kept: the rows of a file (followed back through its
/// renames) or of a folder, and what a folder's files were before a row. Each walks back from what is known now, undoing
/// one change at a time. Pure, and run off the UI thread.</summary>
public static class HistoryRows
{
    /// <summary>A file's rows: the sets that changed, made, deleted or moved it, under each name it had, and the labels
    /// put while its content was known, each with what the file held before it.</summary>
    public static IReadOnlyList<HistoryRow> OfFile(IReadOnlyList<HistoryEvent> events, IReadOnlyDictionary<string, string?> known, string path)
    {
        string name = path;
        string? state = known.GetValueOrDefault(path);
        bool isKnown = known.ContainsKey(path);
        List<HistoryRow> rows = [];
        List<bool> knownThen = [];
        for (int i = events.Count - 1; i >= 0; i--)
        {
            HistoryEvent kept = events[i];
            string then = name;
            if (kept.Kind == HistoryKind.Unsaved && PathNames.Same(kept.Path!, name))
            {
                // Beside the file's versions, which stay as they are.
                rows.Add(new HistoryRow(kept.Set, kept.Time, HistoryWords.Unsaved, null, IsLabel: false, System: false)
                {
                    IsUnsaved = true,
                    Version = kept.After,
                    PathThen = then,
                    Files = [kept.Path!],
                });
                knownThen.Add(true);
                continue;
            }
            switch (kept.Kind)
            {
                case HistoryKind.Label:
                    break;
                case HistoryKind.Moved when PathNames.Within(name, kept.To!):
                    name = PathNames.Moved(name, kept.To!, kept.Path!);
                    then = name;
                    break;
                case HistoryKind.Seen when PathNames.Same(kept.Path!, name):
                    // Before it was first seen nothing is known of it.
                    isKnown = false;
                    continue;
                case HistoryKind.Changed or HistoryKind.Deleted when PathNames.Same(kept.Path!, name):
                    state = kept.Before;
                    isKnown = true;
                    break;
                case HistoryKind.Created when PathNames.Same(kept.Path!, name):
                    state = null;
                    isKnown = true;
                    break;
                default:
                    continue;
            }
            HistoryRow row = new(kept.Set, kept.Time, Title(kept, [kept], single: true), kept.Name, kept.Kind == HistoryKind.Label, kept.System)
            {
                Version = state,
                PathThen = then,
                Files = kept.Path is { } file ? [file] : [],
            };
            if (rows.Count > 0 && rows[^1].Set == kept.Set)
            {
                rows[^1] = rows[^1] with { Version = state, PathThen = then, Time = kept.Time };
                knownThen[^1] = isKnown;
            }
            else
            {
                rows.Add(row);
                knownThen.Add(isKnown);
            }
        }
        return [.. rows.Where((_, i) => knownThen[i])];
    }

    /// <summary>A folder's rows: the sets that touched a file in it, under each name it had, or moved it, and every label.</summary>
    public static IReadOnlyList<HistoryRow> OfFolder(IReadOnlyList<HistoryEvent> events, string folder)
    {
        List<(long Set, List<HistoryEvent> Events)> sets = [];
        string name = folder;
        for (int i = events.Count - 1; i >= 0; i--)
        {
            HistoryEvent kept = events[i];
            bool carried = kept.Kind == HistoryKind.Moved && PathNames.Within(name, kept.To!);
            bool touches = carried || kept.Kind == HistoryKind.Label
                || kept.Kind != HistoryKind.Seen && (PathNames.Within(kept.Path!, name) || kept.To is { } to && PathNames.Within(to, name));
            name = carried ? PathNames.Moved(name, kept.To!, kept.Path!) : name;
            if (!touches)
            {
                continue;
            }
            if (sets.Count > 0 && sets[^1].Set == kept.Set)
            {
                sets[^1].Events.Add(kept);
            }
            else
            {
                sets.Add((kept.Set, [kept]));
            }
        }
        return [.. sets.Select(s =>
        {
            HistoryEvent first = s.Events[^1];
            return new HistoryRow(s.Set, first.Time, Title(first, s.Events, single: false), first.Name, first.Kind == HistoryKind.Label, first.System)
            {
                IsUnsaved = first.Kind == HistoryKind.Unsaved,
                Files = [.. s.Events.Select(e => e.To ?? e.Path).OfType<string>().Distinct(PathNames.Comparer)],
            };
        })];
    }

    /// <summary>The files of a folder that are not now what they were before a set: each with its content then and now, at its
    /// place in the folder as the folder is named now.</summary>
    public static IReadOnlyList<HistoryDifference> Since(IReadOnlyList<HistoryEvent> events, IReadOnlyDictionary<string, string?> known, long set, string folder)
    {
        int first = -1;
        for (int i = 0; i < events.Count && first < 0; i++)
        {
            first = events[i].Set == set ? i : -1;
        }
        if (first < 0)
        {
            return [];
        }
        if (events[first] is { Kind: HistoryKind.Unsaved } typed)
        {
            // A text not saved is its file's alone, whatever happened to the others since.
            string file = MovedSince(events, first, typed.Path!);
            return known.GetValueOrDefault(file) == typed.After ? [] : [new HistoryDifference(file, typed.After, known.GetValueOrDefault(file))];
        }
        StringComparer comparer = PathNames.Comparer;
        Dictionary<string, string?> then = new(known, comparer);
        string name = folder;
        for (int i = events.Count - 1; i >= first; i--)
        {
            HistoryEvent kept = events[i];
            switch (kept.Kind)
            {
                case HistoryKind.Changed or HistoryKind.Deleted:
                    then[kept.Path!] = kept.Before;
                    break;
                case HistoryKind.Created:
                    then[kept.Path!] = null;
                    break;
                case HistoryKind.Moved:
                    PathNames.MoveKeys(then, kept.To!, kept.Path!);
                    name = PathNames.Moved(name, kept.To!, kept.Path!);
                    break;
            }
        }
        then = then.Where(t => PathNames.IsUnder(t.Key, name)).ToDictionary(t => PathNames.Moved(t.Key, name, folder), t => t.Value, comparer);
        return [.. then.Keys.Union(known.Keys.Where(p => PathNames.IsUnder(p, folder)), comparer)
            .Select(p => new HistoryDifference(p, then.GetValueOrDefault(p), known.GetValueOrDefault(p)))
            .Where(d => d.Then != d.Now)
            .OrderBy(d => d.Path, comparer)];
    }

    /// <summary>Where a file or folder is now, after each move since an event, the last one read; as it is with none read, or that one
    /// let go of.</summary>
    public static string MovedSince(IReadOnlyList<HistoryEvent> events, HistoryEvent? last, string path)
    {
        int at = events.Count - 1;
        while (at >= 0 && events[at] != last)
        {
            at--;
        }
        return at < 0 ? path : MovedSince(events, at, path);
    }

    /// <summary>Where a file an event names is now, after each move since.</summary>
    private static string MovedSince(IReadOnlyList<HistoryEvent> events, int at, string path)
    {
        foreach (HistoryEvent moved in events.Skip(at + 1).Where(e => e.Kind == HistoryKind.Moved && PathNames.Within(path, e.Path!)))
        {
            path = PathNames.Moved(path, moved.Path!, moved.To!);
        }
        return path;
    }

    /// <summary>A set's title: its own name (a label, External change, a revert, a Git checkout), else what it did, in a
    /// file's history briefly ("Change") and in a folder's by file ("Modify Shop.cs", "Change Shop.cs + 2 more").</summary>
    private static Words Title(HistoryEvent first, IReadOnlyList<HistoryEvent> all, bool single)
    {
        if (first.Name is { } name)
        {
            return name == LocalHistory.ExternalChange ? HistoryWords.ExternalChange : Words.Verbatim(name);
        }
        List<HistoryEvent> changes = [.. all.Where(e => e.Kind != HistoryKind.Seen)];
        if (changes.Count > 1)
        {
            return HistoryWords.ChangedFiles(FileName(changes[^1]), changes.Count - 1);
        }
        return first.Kind switch
        {
            HistoryKind.Created => HistoryWords.Created(FileName(first)),
            HistoryKind.Unsaved => HistoryWords.UnsavedIn(FileName(first)),
            HistoryKind.Deleted => HistoryWords.Deleted(FileName(first)),
            HistoryKind.Moved when Path.GetDirectoryName(first.Path) == Path.GetDirectoryName(first.To) => HistoryWords.Renamed(FileName(first), Words.Verbatim(Path.GetFileName(first.To ?? string.Empty))),
            HistoryKind.Moved => HistoryWords.Moved(FileName(first), Words.Verbatim(Path.GetFileName(Path.GetDirectoryName(first.To)) ?? string.Empty)),
            _ when single => HistoryWords.Changed,
            _ => HistoryWords.Modified(FileName(first)),
        };
    }

    private static Words FileName(HistoryEvent kept) => Words.Verbatim(Path.GetFileName(kept.Path ?? string.Empty));
}
