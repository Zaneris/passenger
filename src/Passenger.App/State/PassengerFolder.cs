using System.Text;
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

    /// <summary>The file an earlier Passenger's place in the state folder is marked with once its documents moved in.</summary>
    public const string MovedFile = "moved.json";

    /// <summary>The top a folder's .passenger is at: the innermost Git work tree's holding it, else the folder. A canonical
    /// path, on any thread.</summary>
    public static string TopOf(string folder) => WorkspaceTrust.WorkTreeOf(folder) ?? folder;

    /// <summary>Where a folder's documents go in the .passenger at <paramref name="top"/>.</summary>
    public static string DocumentsOf(string folder, string top) =>
        PathNames.Relative(folder, top) is { } below and not "." ? Path.GetFullPath(Path.Join(top, Name, Below, below)) : Path.Join(top, Name);

    /// <summary>The place a folder's documents are kept in its .passenger as a window on the store at <paramref name="root"/>
    /// keeps them, made with its <see cref="Ignore"/>, an earlier Passenger's documents moved in once (<see cref="MoveIn"/>);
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
        MoveIn(root, folder, place);
        return place;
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

    /// <summary>The run configurations an earlier Passenger kept whole in <paramref name="from"/>, their secret values written to
    /// <paramref name="secrets"/> in the state folder (<see cref="Run.RunSecretsState"/>); null where they do not read.</summary>
    private static JsonObject? WithoutSecrets(string from, string secrets)
    {
        if (StateDocument<Run.RunConfigurationsState>.KeptUnwritten(from) is not { } configurations)
        {
            return null;
        }
        (Run.RunConfigurationsState shared, Run.RunSecretsState apart) = Run.RunSecretsState.Split(configurations);
        if (apart.Values.Count > 0 && !File.Exists(secrets))
        {
            AtomicFile.Write(secrets, Encoding.UTF8.GetBytes(Versioned(apart, Run.RunSecretsState.Upgrades.Count).ToJsonString(StateFile.Options) + "\n"));
        }
        return Versioned(shared, Run.RunConfigurationsState.Upgrades.Count);
    }

    /// <summary>DB Deck's connections, consoles, marks and diagrams an earlier Passenger kept in <paramref name="from"/>, their
    /// consoles copied from <paramref name="consoles"/> into <paramref name="moved"/>, without what stays in the state folder
    /// (what ran, the values given the consoles' parameters, those in manual commit, the person's trust), which the file
    /// there keeps, those values and that kept there under the consoles' new places too; null where they do not read.</summary>
    private static JsonObject? DatabaseMoved(string from, string consoles, string moved)
    {
        if (StateDocument<Database.DatabaseState>.KeptUnwritten(from) is not { } database)
        {
            return null;
        }
        if (Directory.Exists(consoles))
        {
            Directory.CreateDirectory(moved);
            foreach (string console in Directory.EnumerateFiles(consoles))
            {
                Copied(console, Path.Join(moved, Path.GetFileName(console)));
            }
        }
        string Placed(string console) => PathNames.Moved(console, consoles, moved);
        if (database.Parameters.Keys.Concat(database.ManualCommit).Any(k => PathNames.IsUnder(k, consoles)))
        {
            new StateDocument<Database.DatabaseState>(from).ChangeNow(kept => kept with
            {
                Parameters = new(kept.Parameters.Concat(kept.Parameters.Where(p => PathNames.IsUnder(p.Key, consoles)).Select(p => KeyValuePair.Create(Placed(p.Key), p.Value)))
                    .DistinctBy(p => p.Key)),
                ManualCommit = [.. kept.ManualCommit.Union(kept.ManualCommit.Where(p => PathNames.IsUnder(p, consoles)).Select(Placed))],
            });
        }
        Database.DatabaseState shared = database.Split().Shared;
        return Versioned(shared with
        {
            Consoles = shared.Consoles.ToDictionary(c => Placed(c.Key), c => c.Value),
        }, Database.DatabaseState.Upgrades.Count);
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
            AtomicFile.Write(to, Encoding.UTF8.GetBytes(Versioned(shares, Workspace.ShareFilesState.Upgrades.Count).ToJsonString(StateFile.Options) + "\n"));
        }
    }

    /// <summary>A document's value as its file keeps it at a version.</summary>
    private static JsonObject Versioned<T>(T value, int version)
    {
        JsonObject written = new() { ["version"] = version };
        foreach ((string name, JsonNode? member) in (JsonObject)System.Text.Json.JsonSerializer.SerializeToNode(value, StateFile.Options)!)
        {
            written[name] = member?.DeepClone();
        }
        return written;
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

    /// <summary>Copies an earlier Passenger's documents of a folder from its place in the state folder into its .passenger,
    /// once: each the place has not yet, its paths written from the top, the person's consent (what its requests may send)
    /// and what they last looked for left out, and the state folder's place then marked moved (<see cref="MovedFile"/>), nothing there deleted, so an
    /// earlier Passenger still opens on what it kept. A document that does not read is left where it is. A Passenger nobody
    /// sees moves nothing (<see cref="StateStore.MovesIntoFoldersAt"/>).</summary>
    public static void MoveIn(string root, string folder, PassengerPlace place)
    {
        if (!StateStore.MovesIntoFoldersAt(root))
        {
            return;
        }
        string kept = ProjectState.FolderOf(root, folder);
        string moved = Path.Join(kept, MovedFile);
        if (!Directory.Exists(kept) && !File.Exists(kept + ".json") || File.Exists(moved))
        {
            return;
        }
        KeepShares(kept);
        string consoles = Path.Join(kept, Database.DatabaseState.ConsolesFolder);
        string consolesMoved = Path.Join(place.Documents, Database.DatabaseState.ConsolesFolder);
        // DB Deck's first, which copies its consoles: a tab, a bookmark or a recent file that is one follows it there.
        foreach (string file in ProjectState.PlacedFiles.OrderByDescending(f => f == ProjectState.DatabaseFile))
        {
            string from = Path.Join(kept, file);
            string to = Path.Join(place.Documents, file);
            if (file == ProjectState.WorkspaceFile && !File.Exists(from))
            {
                from = kept + ".json";
            }
            if (!File.Exists(from) || File.Exists(to))
            {
                continue;
            }
            try
            {
                JsonObject? document = file == ProjectState.RunConfigurationsFile ? WithoutSecrets(from, Path.Join(kept, ProjectState.RunSecretsFile))
                    : file == ProjectState.DatabaseFile ? DatabaseMoved(from, consoles, consolesMoved)
                    : JsonNode.Parse(StateFile.ReadHeld(from, File.ReadAllText, makesLock: false), documentOptions: LenientJson.Document) as JsonObject;
                if (document is null)
                {
                    continue;
                }
                if (file == ProjectState.EndpointsFile)
                {
                    document.Remove(StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(Endpoints.EndpointsState.Allowed)));
                }
                if (file == ProjectState.FindFile)
                {
                    document.Remove(StateFile.Options.PropertyNamingPolicy!.ConvertName(nameof(Workspace.FindScopeState.Query)));
                }
                document = (JsonObject)KeptPaths.Mapped(document, FollowConsole)!;
                AtomicFile.Write(to, Encoding.UTF8.GetBytes(place.Paths.ToDisk(document).ToJsonString(StateFile.Options) + "\n"));
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException || StateFile.DoesNotRead(unread))
            {
                StateFile.Log($"{from} was not moved into {place.Documents} ({unread.Message}): it stays where it is");
            }
        }
        try
        {
            Directory.CreateDirectory(kept);
            AtomicFile.Write(moved, Encoding.UTF8.GetBytes(new JsonObject { ["to"] = place.Documents }.ToJsonString(StateFile.Options) + "\n"));
            StateFile.Log($"The documents kept for {folder} moved into {place.Documents}");
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            StateFile.Log($"{moved} could not be written ({refused.Message}): the move is tried again at the folder's next opening, taking only what is not there yet");
        }

        string FollowConsole(string text) => Path.IsPathFullyQualified(text) && PathNames.IsUnder(text, consoles)
            && PathNames.Moved(text, consoles, consolesMoved) is var followed && File.Exists(followed) ? followed : text;
    }
}

/// <summary>A folder's .passenger: its work tree's top, and where the folder's documents are in it. Made off the window's
/// thread, as its paths look at the top.</summary>
public sealed record PassengerPlace(string Top, string Documents)
{
    /// <summary>How the documents there write their paths, and whether the top is gone.</summary>
    public KeptPaths Paths { get; } = new(Top);
}
