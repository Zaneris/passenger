using Passenger.Core;

namespace Passenger.App.Editors;

/// <summary>What Undo or Redo of a command of several files asks before it puts them as they were: the files whose text it
/// changes, each it renames or moves back, those it brings back and those it deletes, a copy it made said as one, every
/// one by its name as it stands now ("Undo Rename Widget to Gadget? It changes Uses.cs and Gadget.cs, and renames
/// Gadget.cs back to Widget.cs.").</summary>
public static class UndoQuestion
{
    /// <summary>The question before a command named as Undo names it: the files whose text it <paramref name="changed"/>,
    /// where each stands now; the files and folders it <paramref name="moves"/> from where each stands now to where it goes;
    /// those it <paramref name="brought"/> back and <paramref name="deleted"/>; the <paramref name="copies"/> it made, which
    /// Undo deletes and Redo brings back; and the <paramref name="parts"/> it changes besides, by name. Redo's takes nothing
    /// back.</summary>
    public static Words Of(Words command, bool redo, IReadOnlyList<string> changed, IReadOnlyList<(string Now, string Then)> moves,
        IReadOnlyList<string> brought, IReadOnlyList<string> deleted, IReadOnlyList<Words> parts, IReadOnlyList<string>? copies = null)
    {
        copies ??= [];
        Words[] edited = [.. Words.Names(changed.Where(c => !brought.Concat(deleted).Concat(copies).Contains(c, PathNames.Comparer)).Select(Name).Distinct()), .. parts];
        List<Words> said = [];
        if (edited.Length > 0)
        {
            said.Add(EditorWords.ItChanges(Plural.Listed(edited)));
        }
        foreach ((string now, string then) in moves)
        {
            said.Add(PathNames.Same(Path.GetDirectoryName(now) ?? now, Path.GetDirectoryName(then) ?? then)
                ? redo ? EditorWords.ItRenames(Name(now), Name(then)) : EditorWords.ItRenamesBack(Name(now), Name(then))
                : redo ? EditorWords.ItMoves(Name(now), Name(Path.GetDirectoryName(then) ?? then), Name(then))
                : EditorWords.ItMovesBack(Name(now), Name(Path.GetDirectoryName(then) ?? then), Name(then)));
        }
        // Told from a file of its name that it replaced.
        List<string> copied = [.. copies.Select(Name).Distinct()];
        Words[] theCopies = copied.Count == 0 ? [] : [EditorWords.TheCopies(copied.Count, Plural.Listed(Words.Names(copied)))];
        Words[] comes = [.. Words.Names(brought.Select(Name).Distinct()), .. redo ? theCopies : []];
        Words[] goes = [.. Words.Names(deleted.Select(Name).Distinct()), .. redo ? [] : theCopies];
        if (comes.Length > 0)
        {
            said.Add(EditorWords.ItBringsBack(Plural.Listed(comes)));
        }
        if (goes.Length > 0)
        {
            said.Add(EditorWords.ItDeletes(Plural.Listed(goes)));
        }
        return said.Count switch
        {
            0 => redo ? EditorWords.RedoAsks(command) : EditorWords.UndoAsks(command),
            1 => redo ? EditorWords.RedoAsksOne(command, said[0]) : EditorWords.UndoAsksOne(command, said[0]),
            _ => redo ? EditorWords.RedoAsksMany(command, Clauses(said[..^1]), said[^1]) : EditorWords.UndoAsksMany(command, Clauses(said[..^1]), said[^1]),
        };
    }

    /// <summary>What the command does but its last, one after another.</summary>
    private static Words Clauses(List<Words> said) => said.Skip(1).Aggregate(said[0], EditorWords.ClauseThen);

    /// <summary>A path's last name, a folder's too.</summary>
    private static string Name(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
}
