using Passenger.App.Database;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

/// <summary>DB Deck's consoles kept in the person's state folder beside the folder's .passenger (<see cref="ConsoleCopies"/>): looked at as
/// the folder opens, as a console is saved or runs elsewhere, and as files come or go, those a cleaned repository lost put back
/// with their connections and said once.</summary>
public partial class MainWindow
{
    private Debounce? consoleCopies;

    /// <summary>Whether this Passenger looked for the copies of repositories gone for good.</summary>
    private static bool sweptConsoleCopies;

    private void AddConsoleCopies()
    {
        consoleCopies = new Debounce(TimeSpan.FromMilliseconds(500), KeepConsolesAsync);
        Editors.Opened += (_, document) => document.Saved += (_, _) =>
        {
            if (Database.IsOwnConsole(document.Path))
            {
                KeepConsolesSoon();
            }
        };
        Database.Changed += (_, _) => KeepConsolesSoon();
        Activated += (_, _) => KeepConsolesSoon();
    }

    /// <summary>Has the consoles looked at once nothing more happens to them for a moment, where their folder keeps them in its .passenger.</summary>
    private void KeepConsolesSoon()
    {
        if (session.State is { ConsoleCopies: not null, Gone: false })
        {
            consoleCopies!.Restart();
        }
    }

    /// <summary>Files came or went: those of Passenger's own doing (<paramref name="own"/>) take a console's copy along, any other has the
    /// consoles looked at.</summary>
    private void ConsolesCameOrWent(IReadOnlyCollection<string> paths, bool own)
    {
        if (session.State is not { ConsoleCopies: { } document } kept)
        {
            return;
        }
        string consoles = Path.Join(kept.Place, DatabaseState.ConsolesFolder);
        if (!paths.Any(path => PathNames.Within(path, consoles) || PathNames.IsUnder(consoles, path)))
        {
            return;
        }
        string[] gone = own ? [.. document.Value.Copies.Keys.Where(name => paths.Any(path => PathNames.Within(Path.Join(consoles, name), path)) && !File.Exists(Path.Join(consoles, name)))] : [];
        LetGoOfCopies(kept, document, gone);
        KeepConsolesSoon();
    }

    private static void LetGoOfCopies(ProjectState kept, StateDocument<ConsoleCopiesState> document, IReadOnlyCollection<string> names)
    {
        if (names.Count == 0)
        {
            return;
        }
        document.Set(document.Value with { Copies = document.Value.Copies.Where(c => !names.Contains(c.Key)).ToDictionary(PathNames.Comparer) });
        string copies = Path.Join(kept.Folder, ConsoleCopies.Folder);
        IdeErrors.Observe(BackgroundWork.Run(() =>
        {
            foreach (string name in names)
            {
                ConsoleCopies.LetGo(copies, name);
            }
        }));
    }

    private async Task KeepConsolesAsync()
    {
        ProjectSession looked = session;
        if (looked.State is not { ConsoleCopies: { } document, Top: { } top } kept || looked.Volume?.IsAway == true)
        {
            return;
        }
        string consoles = Path.Join(kept.Place, DatabaseState.ConsolesFolder);
        string copies = Path.Join(kept.Folder, ConsoleCopies.Folder);
        string root = StateFolder;
        ConsoleCopiesState known = await document.ValueAsync();
        if (!await BackgroundWork.Run(() =>
        {
            if (!sweptConsoleCopies)
            {
                sweptConsoleCopies = true;
                ConsoleCopies.SweepGone(root, DateTime.UtcNow);
            }
            return !kept.Gone && (known.Copies.Count > 0 || Directory.Exists(consoles));
        }))
        {
            return;
        }
        using FoundRepository found = await looked.RepositoryAtAsync(top);
        Passenger.Vcs.Git? git = found.Vcs?.Repository;
        bool refused = found.Refused is not null;
        ConsoleCopies.Look look = await BackgroundWork.Run(() => ConsoleCopies.LookAsync(consoles, copies, known, git, refused));
        if (session != looked)
        {
            return;
        }
        Dictionary<string, ConsoleCopy> now = new(document.Value.Copies, PathNames.Comparer);
        foreach ((string name, bool? tracked) in look.There)
        {
            ConsoleCopy? was = now.GetValueOrDefault(name);
            ConsoleCopy copy = was is null || look.Copied.Contains(name) ? new ConsoleCopy(DateTimeOffset.UtcNow, tracked ?? was?.Tracked ?? false) : was with { Tracked = tracked ?? was.Tracked };
            now[name] = Database.RunsOn(Path.Join(consoles, name), copy, was);
        }
        // One let go of since the look began was taken away in Passenger.
        string[] lost = [.. look.Lost.Where(now.ContainsKey)];
        if (now.Count != document.Value.Copies.Count || now.Any(c => document.Value.Copies.GetValueOrDefault(c.Key) != c.Value) || document.Value.Top != top)
        {
            document.Set(document.Value with { Top = top, Copies = now });
        }
        LetGoOfCopies(kept, document, look.Gits);
        if (lost.Length == 0)
        {
            return;
        }
        string[] back = await BackgroundWork.Run(() =>
        {
            // Its .gitignore first, so what is put back is ignored as it was.
            PassengerFolder.Make(top);
            return lost.Where(name => ConsoleCopies.PutBack(consoles, copies, name)).ToArray();
        });
        if (session != looked || back.Length == 0)
        {
            return;
        }
        foreach (string name in back)
        {
            Database.CameBack(Path.Join(consoles, name), now[name]);
        }
        status.Text = DatabaseWords.ConsolesCameBack(back.Length, FewNames.Of(back));
    }
}
