using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.State;

/// <summary>Where a folder's .passenger is and where its documents go in it (<see cref="ProjectState.Place"/>): at the top
/// of the innermost Git work tree holding the folder, else at the folder itself, a folder opened below the top keeping its
/// documents under <c>folders/</c> at its path from the top. Made with a <c>.gitignore</c> of <c>*</c>, so Git leaves all
/// of it out until whoever wants to share some of it changes that file. Only a trusted folder, in a window on the person's
/// own state, has one; a disk's root, the home folder or one holding it, the state folder, a folder inside <c>.git</c>, one
/// read-only by where it lies or one the write is refused in keeps its documents in the state folder.</summary>
public static class PassengerFolder
{
    /// <summary>The folder's name.</summary>
    public const string Name = IgnoredFolders.PassengerState;

    /// <summary>What a folder opened below the top keeps its documents under, at its path from the top.</summary>
    public const string Below = "folders";

    /// <summary>The file that keeps it out of Git.</summary>
    public const string Ignore = ".gitignore";

    /// <summary>What it is made with as its <see cref="Ignore"/>: the whole folder left out.</summary>
    public const string Ignored = "*\n";

    /// <summary>The file a folder's place in the state folder is marked with once its documents moved in, which says what became of
    /// its consoles.</summary>
    public const string MovedFile = "moved.json";

    /// <summary>The folder beside it holding each document as it last moved in, so what changes there after (the folder opened
    /// untrusted, or by an earlier Passenger) is told from what was moved.</summary>
    public const string MovedFolder = "moved";

    /// <summary>The top a folder's .passenger is at: the innermost Git work tree's holding it, else the folder. A canonical
    /// path, on any thread.</summary>
    public static string TopOf(string folder) => WorkspaceTrust.WorkTreeOf(folder) ?? folder;

    /// <summary>Where a folder's documents go in the .passenger at <paramref name="top"/>.</summary>
    public static string DocumentsOf(string folder, string top) =>
        PathNames.Relative(folder, top) is { } below and not "." ? Path.GetFullPath(Path.Join(top, Name, Below, below)) : Path.Join(top, Name);

    /// <summary>The place a folder's documents are kept in its .passenger as a window on the store at <paramref name="root"/>
    /// keeps them, made with its <see cref="Ignore"/>, what the state folder keeps of it joined in (<see cref="MoveIn"/>);
    /// null where the folder keeps them in the state folder: the store keeps none in folders, the folder is not trusted, its
    /// top may not or cannot have one, or none is made yet and nobody sees this Passenger, which makes none. Off the window's
    /// thread.</summary>
    public static PassengerPlace? Placed(string root, string folder)
    {
        if (Possible(root, folder) is not { } place || !Directory.Exists(place.Top))
        {
            return null;
        }
        if (!StateStore.MovesIntoFoldersAt(root))
        {
            return KeptIn(root, folder);
        }
        try
        {
            Make(place.Top);
            Directory.CreateDirectory(place.Documents);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            StateFile.Log($"{Path.Join(place.Top, Name)} could not be made ({refused.Message}): the folder's documents stay in the state folder");
            return null;
        }
        return place with { ConsolesMoved = MoveIn(root, folder, place) };
    }

    /// <summary>The place a folder's documents are kept in its .passenger as a window on the store at <paramref name="root"/>
    /// would read them, made already; null where it keeps them in the state folder. On any thread, writing nothing.</summary>
    public static PassengerPlace? KeptIn(string root, string folder) =>
        Possible(root, folder) is { } place && Directory.Exists(place.Documents) ? place : null;

    /// <summary>Makes the .passenger at a top with its <see cref="Ignore"/>, or puts that file back where it went.</summary>
    public static void Make(string top)
    {
        string made = Path.Join(top, Name);
        Directory.CreateDirectory(made);
        FileText.SaveNewOnly(Path.Join(made, Ignore), Ignored);
    }

    /// <summary>Where a folder's documents would be kept in its .passenger, there or not yet; null where they are kept in the
    /// state folder.</summary>
    private static PassengerPlace? Possible(string root, string folder)
    {
        if (!StateStore.KeepsInFoldersAt(root) || !WorkspaceTrust.Trusts(folder))
        {
            return null;
        }
        string top = TopOf(folder);
        return Refused(top, root) ? null : new PassengerPlace(top, DocumentsOf(folder, top));
    }

    /// <summary>Whether a top may not have a .passenger: a disk's root, the home folder or one holding it, the state folder or
    /// a folder in it, a folder inside <c>.git</c>, one read-only by where it lies, or one whose .passenger is a file.</summary>
    private static bool Refused(string top, string root)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.GetDirectoryName(top) is null
            || (home.Length > 0 && PathNames.Within(PathNames.Canonical(home), top))
            || PathNames.Within(top, PathNames.Canonical(root))
            || InGitFolder(top)
            || Workspace.ReadOnlyFiles.Holds(top)
            || File.Exists(Path.Join(top, Name));
    }

    /// <summary>What configures the work carried from a folder's documents (<paramref name="from"/>) into the same folder's in a
    /// worktree just made (<paramref name="to"/>, at <paramref name="top"/>): run configurations, their secrets kept apart in
    /// the state folder too, <see cref="Workspace.WorkspaceState.Configuring"/>, Find in Files' scope, the Unit Tests view and
    /// the publish profiles; no editors, folds or breakpoints, which are where the person was in the other checkout. Each only
    /// where the worktree has none. Off the window's thread.</summary>
    public static void CarryOver(string from, string to, string top, string secretsFrom, string secretsTo)
    {
        Make(top);
        Directory.CreateDirectory(to);
        foreach (string file in (ReadOnlySpan<string>)[ProjectState.RunConfigurationsFile, ProjectState.FindFile, ProjectState.UnitTestsFile, ProjectState.PublishFile])
        {
            Copied(Path.Join(from, file), Path.Join(to, file));
        }
        Copied(secretsFrom, secretsTo);
        string workspace = Path.Join(from, ProjectState.WorkspaceFile);
        string carried = Path.Join(to, ProjectState.WorkspaceFile);
        if (File.Exists(workspace) && !File.Exists(carried)
            && JsonNode.Parse(StateFile.ReadHeld(workspace, File.ReadAllText, makesLock: false), documentOptions: LenientJson.Document) is JsonObject whole)
        {
            JsonObject configuring = [];
            foreach (string member in (ReadOnlySpan<string>)["version", .. Workspace.WorkspaceState.Configuring])
            {
                if (whole[member] is { } value)
                {
                    configuring[member] = value.DeepClone();
                }
            }
            AtomicFile.Write(carried, Encoding.UTF8.GetBytes(configuring.ToJsonString(StateFile.Options) + "\n"));
        }
    }

    /// <summary>A document copied where none is yet, as its file keeps it.</summary>
    private static void Copied(string from, string to)
    {
        if (File.Exists(from) && !File.Exists(to))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            AtomicFile.Write(to, Encoding.UTF8.GetBytes(StateFile.ReadHeld(from, File.ReadAllText, makesLock: false)));
        }
    }

    /// <summary>Keeps in the state folder's <paramref name="place"/>, where none are yet, the files on a share the person's tabs
    /// and breakpoints there name, before those move in beside what others write (<see cref="Workspace.ShareFilesState"/>).</summary>
    private static void KeepShares(string place)
    {
        string to = Path.Join(place, ProjectState.ShareFilesFile);
        string workspace = Path.Join(place, ProjectState.WorkspaceFile);
        Workspace.ShareFilesState shares = Workspace.ShareFilesState.Of(StateDocument<Workspace.WorkspaceState>.KeptUnwritten(File.Exists(workspace) ? workspace : place + ".json"),
            StateDocument<Debugging.BreakpointsState>.KeptUnwritten(Path.Join(place, ProjectState.BreakpointsFile)));
        if (shares.Files.Count > 0 && !File.Exists(to))
        {
            AtomicFile.Write(to, Written(shares));
        }
    }

    /// <summary>A document's value as its file keeps it.</summary>
    private static byte[] Written<T>(T value) where T : class, IStateDocument<T>, new()
    {
        JsonObject written = new() { ["version"] = T.Upgrades.Count };
        foreach ((string name, JsonNode? member) in (JsonObject)JsonSerializer.SerializeToNode(value, StateFile.Options)!)
        {
            written[name] = member?.DeepClone();
        }
        return Encoding.UTF8.GetBytes(written.ToJsonString(StateFile.Options) + "\n");
    }

    /// <summary>Whether a folder is a <c>.git</c> folder or lies inside one.</summary>
    private static bool InGitFolder(string folder)
    {
        for (string? at = folder; at is not null; at = Path.GetDirectoryName(at))
        {
            if (PathNames.Same(Path.GetFileName(at), ".git"))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Joins what the state folder keeps of a folder (an earlier Passenger's documents, or what was set while the folder
    /// was untrusted) into its .passenger, each document by its own rule (<see cref="Joining"/>) and only what changed there
    /// since it last moved in; nothing there is changed, so an earlier Passenger still opens on what it kept. The person's
    /// consent (what its requests may send) and what they last looked for stay there. What could not be joined, and a
    /// document that does not read, a window says. Where each of its consoles went; a Passenger nobody sees moves nothing.</summary>
    public static IReadOnlyDictionary<string, string> MoveIn(string root, string folder, PassengerPlace place)
    {
        string kept = ProjectState.FolderOf(root, folder);
        if (!StateStore.MovesIntoFoldersAt(root) || (!Directory.Exists(kept) && !File.Exists(kept + ".json")))
        {
            return new Dictionary<string, string>();
        }
        Move move = new(kept, place);
        move.All();
        return move.Consoles;
    }

    /// <summary>One move of a folder's documents from its place in the state folder.</summary>
    private sealed class Move(string kept, PassengerPlace place)
    {
        private readonly string moved = Path.Join(kept, MovedFolder);
        private readonly Joining joining = new();

        /// <summary>Moved by a build that kept nothing of what it moved: what is there counts as moved, as it cannot be told from
        /// what the person has changed in the .passenger since.</summary>
        private readonly bool untold = File.Exists(Path.Join(kept, MovedFile)) && !Directory.Exists(Path.Join(kept, MovedFolder));

        /// <summary>Each console's file in the state folder, and the one it is in the .passenger.</summary>
        public Dictionary<string, string> Consoles { get; } = new(PathNames.Comparer);

        /// <summary>Those that came for the first time.</summary>
        private readonly HashSet<string> came = new(PathNames.Comparer);

        public void All()
        {
            KeepShares(kept);
            // First, as a tab, a bookmark or a recent file that is one of DB Deck's consoles follows it.
            Attempt(kept, MoveConsoles);
            Document<Database.DatabaseState>(ProjectState.DatabaseFile, database => database.Split().Shared);
            Attempt(ProjectState.DatabaseFile, FollowConsoles);
            Document<Workspace.WorkspaceState>(ProjectState.WorkspaceFile);
            Document<Debugging.BreakpointsState>(ProjectState.BreakpointsFile);
            Document<Navigation.BookmarksState>(ProjectState.BookmarksFile);
            Document<Run.RunConfigurationsState>(ProjectState.RunConfigurationsFile, configurations => Run.RunSecretsState.Split(configurations).Shared);
            Join<Run.RunConfigurationsState, Run.RunSecretsState>(ProjectState.RunConfigurationsFile, ProjectState.RunSecretsFile, new(Path.Join(kept, ProjectState.RunSecretsFile)),
                configurations => Run.RunSecretsState.Split(configurations).Secrets, shared => shared.Following(joining.Renamed));
            Document<Workspace.FindScopeState>(ProjectState.FindFile, scope => scope.Split().Shared);
            Document<Testing.UnitTestsState>(ProjectState.UnitTestsFile);
            Document<Settings.FirstTimeAnswersState>(ProjectState.FirstTimeAnswersFile);
            Document<ToolWindows.GitBranchesState>(ProjectState.GitBranchesFile);
            Document<Vcs.CommitState>(ProjectState.CommitFile);
            Document<Passenger.App.Godot.GodotState>(ProjectState.GodotFile);
            Document<Endpoints.EndpointsState>(ProjectState.EndpointsFile, endpoints => endpoints with { Allowed = [] });
            Document<Run.PublishState>(ProjectState.PublishFile);
            foreach (Words said in joining.Said)
            {
                StateFile.Tell(Path.Join(place.Documents, ProjectState.WorkspaceFile), said, place.Documents);
            }
        }

        private void Document<T>(string file, Func<T, T>? arranged = null) where T : class, IStateDocument<T>, new() =>
            Join<T, T>(file, file, new(Path.Join(place.Documents, file), paths: place.Paths), arranged ?? (value => value));

        /// <summary>What <paramref name="arranged"/> takes of a file of the state folder joined into a document, where it is not as
        /// it last moved in, and kept as moved now.</summary>
        private void Join<TKept, T>(string file, string name, StateDocument<T> into, Func<TKept, T> arranged, Func<T, T>? before = null)
            where TKept : class, IStateDocument<TKept>, new()
            where T : class, IStateDocument<T>, new() => Attempt(file, () =>
        {
            string from = Path.Join(kept, file);
            if (file == ProjectState.WorkspaceFile && !File.Exists(from))
            {
                from = kept + ".json";
            }
            if (!File.Exists(from))
            {
                return;
            }
            string at = Path.Join(moved, name);
            if (StateDocument<TKept>.KeptUnwritten(from) is not { } read)
            {
                TellUnread(from);
                return;
            }
            T own = Followed(arranged(read).Clamped());
            T? last = StateDocument<T>.KeptUnwritten(at);
            if (last is not null && Joining.Same(own, last) && (before is null || joining.Renamed.Count == 0))
            {
                return;
            }
            if (!untold && !into.ChangeNow(shared => T.Joined(own, before?.Invoke(shared) ?? shared, last ?? new T().Clamped(), joining)))
            {
                StateFile.Log($"{into.Path} could not be written: {file} of {kept} is joined at the folder's next opening");
                return;
            }
            AtomicFile.Write(at, Written(own));
        });

        /// <summary>A document with each path that is one of DB Deck's consoles the one it has in the .passenger.</summary>
        private T Followed<T>(T value) where T : class, IStateDocument<T>, new() => Consoles.Count == 0 ? value
            : KeptPaths.Mapped(JsonSerializer.SerializeToNode(value, StateFile.Options), text => Consoles.GetValueOrDefault(text, text)).Deserialize<T>(StateFile.Options)!;

        /// <summary>A document of the state folder that does not read, said once for what it holds.</summary>
        private void TellUnread(string from)
        {
            byte[] held = File.ReadAllBytes(from);
            string told = Path.Join(moved, Path.GetFileName(from) + ".unread");
            if (File.Exists(told) && File.ReadAllBytes(told).AsSpan().SequenceEqual(held))
            {
                return;
            }
            StateFile.Tell(from, StateWords.NotTakenIn(Words.Verbatim(Path.GetFileName(from)), Words.Verbatim(from)), from);
            AtomicFile.Write(told, held);
        }

        /// <summary>Copies DB Deck's consoles into the .passenger: one changed since it was over its copy there, unless that one
        /// changed too; one of another's name beside it, numbered.</summary>
        private void MoveConsoles()
        {
            string from = Path.Join(kept, Database.DatabaseState.ConsolesFolder);
            string to = Path.Join(place.Documents, Database.DatabaseState.ConsolesFolder);
            string mark = Path.Join(kept, MovedFile);
            Dictionary<string, MovedConsole> known = File.Exists(mark) ? ConsolesOf(File.ReadAllText(mark)) : [];
            Dictionary<string, MovedConsole> now = [];
            foreach (string console in Directory.Exists(from) ? Directory.EnumerateFiles(from) : [])
            {
                string name = Path.GetFileName(console);
                // What a save still landing is about to put there, too.
                byte[] text = FileText.Read(console);
                string hash = Convert.ToHexStringLower(SHA256.HashData(text));
                MovedConsole? was = known.GetValueOrDefault(name) ?? (untold ? new MovedConsole(name, hash) : null);
                string put = was?.As ?? name;
                if (was is null)
                {
                    came.UnionWith([console, PathNames.Canonical(console)]);
                }
                if (was?.Hash != hash)
                {
                    put = Free(to, put, there => there.AsSpan().SequenceEqual(text) || Convert.ToHexStringLower(SHA256.HashData(there)) == was?.Hash);
                    Directory.CreateDirectory(to);
                    AtomicFile.Write(Path.Join(to, put), text);
                }
                now[name] = new MovedConsole(put, hash);
                // As the state folder names it and as an open tab does, which a link above it tells apart.
                Consoles[console] = Consoles[PathNames.Canonical(console)] = Path.Join(to, put);
            }
            JsonObject marked = new() { ["to"] = place.Documents, ["consoles"] = JsonSerializer.SerializeToNode(now, StateFile.Options) };
            Directory.CreateDirectory(moved);
            AtomicFile.Write(mark, Encoding.UTF8.GetBytes(marked.ToJsonString(StateFile.Options) + "\n"));
        }

        /// <summary>The first of a name, numbered from 2, with no file there or one <paramref name="replaced"/> lets go.</summary>
        private static string Free(string folder, string name, Func<byte[], bool> replaced)
        {
            string put = name;
            for (int number = 2; File.Exists(Path.Join(folder, put)) && !replaced(File.ReadAllBytes(Path.Join(folder, put))); number++)
            {
                put = string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileNameWithoutExtension(name)} {number}{Path.GetExtension(name)}");
            }
            return put;
        }

        private static Dictionary<string, MovedConsole> ConsolesOf(string mark) =>
            (JsonNode.Parse(mark, documentOptions: LenientJson.Document) as JsonObject)?["consoles"].Deserialize<Dictionary<string, MovedConsole>>(StateFile.Options) ?? [];

        /// <summary>What the state folder keeps for good of the consoles that came (the values given their parameters, their
        /// databases, those in manual commit) kept under their new places too.</summary>
        private void FollowConsoles()
        {
            string from = Path.Join(kept, ProjectState.DatabaseFile);
            if (came.Count == 0 || StateDocument<Database.DatabaseState>.KeptUnwritten(from) is not { } database
                || !database.Parameters.Keys.Concat(database.ManualCommit).Concat(database.ConsoleDatabases.Keys).Any(came.Contains))
            {
                return;
            }
            new StateDocument<Database.DatabaseState>(from).ChangeNow(now => now with
            {
                Parameters = Following(now.Parameters),
                ConsoleDatabases = Following(now.ConsoleDatabases),
                ManualCommit = [.. now.ManualCommit.Union(now.ManualCommit.Where(came.Contains).Select(p => Consoles[p]))],
            });

            Dictionary<string, TKept> Following<TKept>(Dictionary<string, TKept> byConsole) =>
                new(byConsole.Concat(byConsole.Where(c => came.Contains(c.Key)).Select(c => KeyValuePair.Create(Consoles[c.Key], c.Value))).DistinctBy(c => c.Key));
        }

        private void Attempt(string file, Action move)
        {
            try
            {
                move();
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException || StateFile.DoesNotRead(unread))
            {
                StateFile.Log($"{file} of {kept} was not joined into {place.Documents} ({unread.Message}): it stays where it is until the folder's next opening");
            }
        }
    }

    /// <summary>A console of the state folder as it last moved in: the file it is in the .passenger and what it held.</summary>
    private sealed record MovedConsole(string As, string Hash);
}

/// <summary>A folder's .passenger: its work tree's top, and where the folder's documents are in it. Made off the window's
/// thread, as its paths look at the top.</summary>
public sealed record PassengerPlace(string Top, string Documents)
{
    /// <summary>How the documents there write their paths, and whether the top is gone.</summary>
    public KeptPaths Paths { get; } = new(Top);

    /// <summary>Each of DB Deck's consoles the state folder keeps, and the file it is in the .passenger.</summary>
    public IReadOnlyDictionary<string, string> ConsolesMoved { get; init; } = new Dictionary<string, string>();
}
