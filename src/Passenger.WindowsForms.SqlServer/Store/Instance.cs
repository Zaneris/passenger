using System.Security.Cryptography;
using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.DataFiles;
using Passenger.WindowsForms.SqlServer.Language;

namespace Passenger.WindowsForms.SqlServer.Store;

/// <summary>A database by its name and the file it is kept in.</summary>
internal sealed record Database(string Name, string File);

/// <summary>The databases of an app, as LocalDB's instance has them on Windows: those made with no place named lie in one folder, and which
/// there are, and where, stands in the file of the first, master.</summary>
/// <param name="folder">Where a database lies that names no place of its own.</param>
/// <param name="beside">Where the app itself lies: a file its author named by a folder of their own computer is looked for there too.</param>
/// <param name="at">Where a path the app gives is on this system.</param>
internal sealed class Instance(string folder, string beside, Func<string, string> at)
{
    public const string First = "master";

    private const string Aside = "script-", Extension = ".mdf", DataDirectory = "|DataDirectory|";

    public string Folder => folder;

    public string Beside => beside;

    /// <summary>For the databases a script makes: the file it names for each. They lie in the folder until the script has ended.</summary>
    private readonly Dictionary<string, string>? wanted;

    /// <summary>Called between a database's being noted and its file's being there, and before and while a newer file's data is taken in: a test's way to an app that ends just then.</summary>
    internal Action? Between { get; set; }

    /// <summary>What is done to each connection's store as it opens: a test's way to a disk that is full, or to one that ends a transaction.</summary>
    internal Action<Sqlite>? Opening { get; set; }

    /// <summary>How long a statement that wants a database to itself waits for the others in it to leave, as SQL Server does: an app that closes its connection and
    /// drops the database at once is not told of itself.</summary>
    internal TimeSpan LeavesWithin { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>The connections there are in this process, and the right to end others, which one has at a time.</summary>
    private readonly List<Session> sessions = [];

    /// <summary>The databases the app has attached by their files, by name, for as long as it runs: LocalDB goes on knowing one when its last connection
    /// is closed. Never written down, as the folder is every app's, and another's database may have the name.</summary>
    private readonly Dictionary<string, Database> attached = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock changing = new(), ending = new();

    public void Add(Session session)
    {
        lock (changing)
        {
            sessions.Add(session);
        }
    }

    public void Remove(Session session)
    {
        lock (changing)
        {
            _ = sessions.Remove(session);
        }
    }

    /// <summary>The connections that have a database's file open, but for one.</summary>
    public List<Session> Inside(string file, Session but)
    {
        lock (changing)
        {
            return sessions.FindAll(each => each != but && each.IsOf(file));
        }
    }

    /// <summary>Ends other connections while no other does: two that end each other would each wait for the other.</summary>
    public void Alone(Action rests, Action ends)
    {
        while (!ending.TryEnter())
        {
            rests();
        }
        try
        {
            ends();
        }
        finally
        {
            ending.Exit();
        }
    }

    private Database Master
    {
        get
        {
            Directory.CreateDirectory(folder);
            return new Database(First, Path.Combine(folder, First + Extension));
        }
    }

    private T Known<T>(Func<Sqlite, T> ask)
    {
        using Sqlite master = new(Master.File);
        master.Run("PRAGMA journal_mode=WAL");
        master.Run("CREATE TABLE IF NOT EXISTS \"~databases\"(name TEXT COLLATE NOCASE PRIMARY KEY, file TEXT) STRICT");
        return ask(master);
    }

    /// <summary>A database the app has attached, or one made before, by its name; null for none, or one whose file is gone.</summary>
    public Database? Find(string name)
    {
        if (name.Equals(First, StringComparison.OrdinalIgnoreCase))
        {
            return Master;
        }
        lock (changing)
        {
            if (attached.TryGetValue(name, out Database? own) && File.Exists(own.File))
            {
                return own;
            }
        }
        return Known(master => master.Ask("SELECT name, file FROM \"~databases\" WHERE name=?1", name).Select(row => new Database((string)row[0]!, at((string)row[1]!))).FirstOrDefault()) is { } found && File.Exists(found.File) ? found : null;
    }

    /// <summary>The names of all there are, in the order of their numbers: the four a server has by itself come first.</summary>
    public IReadOnlyList<string> Names
    {
        get
        {
            List<string> made = Known(master => master.Ask("SELECT name, file FROM \"~databases\" ORDER BY rowid").Where(row => File.Exists((string)row[1]!)).Select(row => (string)row[0]!).ToList());
            lock (changing)
            {
                return [First, "tempdb", "model", "msdb", .. made.Union(attached.Values.Where(each => File.Exists(each.File)).Select(each => each.Name), StringComparer.OrdinalIgnoreCase)];
            }
        }
    }

    /// <summary>The database a connection asks for: by the file it attaches, by its name, or master where it names neither.</summary>
    public Database Open(string? name, string? file)
    {
        if (string.IsNullOrEmpty(file))
        {
            return Find(string.IsNullOrEmpty(name) ? First : name) ?? Scripts.Make(this, name!) ?? throw Refusals.NotMade(name!);
        }
        string there = Placed(file);
        string bare = file[(file.LastIndexOfAny(['\\', '/']) + 1)..];
        string? found = File.Exists(there) ? there : File.Exists(Path.Combine(beside, bare)) ? Path.Combine(beside, bare) : null;
        if (found is null)
        {
            throw Refusals.NoFile(file);
        }
        if (!IsOurs(found))
        {
            string made = found;
            try
            {
                found = Bringing.Over(this, made);
            }
            catch (UnreadException e)
            {
                throw Refusals.NotReadable(made, e.Message);
            }
        }
        return Attach(string.IsNullOrEmpty(name) ? Known(master => master.One("SELECT name FROM \"~databases\" WHERE file=?1", found)) as string ?? Unnamed(file, there) : name, found);
    }

    /// <summary>Has a database known by its name as one that was made is, written as it was the first time.</summary>
    private Database Attach(string name, string file)
    {
        if (Find(name) is { } known && known.File == file)
        {
            return known;
        }
        Database made = new(name, file);
        lock (changing)
        {
            attached[name] = made;
        }
        return made;
    }

    /// <summary>The name of a database attached with none: its file's whole path in capitals, and of one too long for a name its beginning and a sum of it all.</summary>
    private static string Unnamed(string file, string there)
    {
        const int Longest = 128;
        string path = (file.StartsWith(DataDirectory, StringComparison.OrdinalIgnoreCase) ? there : file).ToUpperInvariant();
        string sum = $"_{Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(path)))}";
        return path.Length <= Longest ? path : path[..(Longest - sum.Length)] + sum;
    }

    /// <summary>Where a path the app gives is, the folder .NET keeps for an app's data put in where it names that.</summary>
    private string Placed(string file)
    {
        if (file.StartsWith(DataDirectory, StringComparison.OrdinalIgnoreCase))
        {
            string data = AppDomain.CurrentDomain.GetData("DataDirectory") as string is { Length: > 0 } set ? set : beside;
            file = $"{data.TrimEnd('/', '\\')}/{file[DataDirectory.Length..].TrimStart('/', '\\')}";
        }
        return Path.GetFullPath(at(file));
    }

    /// <summary>Whether a file is one of this server's: SQLite's, whatever its name ends in, or an empty one. Asked of SQLite, as another connection may have it
    /// open: closing a file read otherwise lets go of what SQLite holds of it for the whole process, and while it is held .NET may not open it.</summary>
    private static bool IsOurs(string file)
    {
        try
        {
            using Sqlite store = new(file);
            _ = store.One("PRAGMA schema_version");
            return true;
        }
        catch (SqliteFault fault) when ((fault.Code & 0xFF) == Native.NotADatabase)
        {
            return false;
        }
    }

    /// <summary>Makes a database in the very file the app names, as an app looks there for whether it has made it already.</summary>
    public void Create(CreateDatabaseStatement create)
    {
        string name = create.DatabaseName.Value;
        if (create.CopyOf is not null || create.AttachMode != AttachMode.None || create.DatabaseSnapshot is not null || create.FileGroups.Count > 1)
        {
            throw Binder.No(create);
        }
        if (Find(name) is not null)
        {
            throw new SqlFault(1801, $"Database '{name}' already exists. Choose a different database name.") { IsRunning = true };
        }
        string? named = (create.FileGroups.FirstOrDefault()?.FileDeclarations.FirstOrDefault()?.Options.OfType<FileNameFileDeclarationOption>().FirstOrDefault()?.OSFileName as StringLiteral)?.Value;
        string file = named is null || wanted is not null ? Path.Combine(folder, name + Extension) : Placed(named);
        if (wanted is not null && named is not null)
        {
            wanted[name] = Placed(named);
        }
        if (File.Exists(file))
        {
            throw new SqlFault(5170, $"Cannot create file '{named ?? file}' because it already exists. Change the file path or the file name, and retry the operation.") { IsRunning = true };
        }
        if (!Directory.Exists(Path.GetDirectoryName(file)))
        {
            throw new SqlFault(5133, $"Directory lookup for the file \"{named ?? file}\" failed with the operating system error 3(The system cannot find the path specified.).") { IsRunning = true };
        }
        // Noted first: one whose app ends before its file is there is passed over, where a file without a note would be in the way for good.
        Note(name, file);
        Between?.Invoke();
        using Sqlite made = new(file);
        made.Run("PRAGMA journal_mode=WAL");
        _ = new Catalog(made);
    }

    private void Note(string name, string file) => _ = Known(master => master.Run("INSERT INTO \"~databases\" VALUES (?1,?2) ON CONFLICT(name) DO UPDATE SET file=excluded.file", name, file));

    /// <summary>An instance beside this one with no databases yet, for a script to run in. One is made at a time (<see cref="Scripts"/>), so that
    /// another there is what an app has left that ended meanwhile.</summary>
    public Instance Apart()
    {
        Directory.CreateDirectory(folder);
        foreach (string left in Directory.EnumerateDirectories(folder, Aside + "*"))
        {
            Directory.Delete(left, recursive: true);
        }
        return new Instance(Directory.CreateDirectory(Path.Combine(folder, $"{Aside}{Guid.NewGuid():N}")).FullName, beside, at, isOfScript: true);
    }

    private Instance(string folder, string beside, Func<string, string> at, bool isOfScript)
        : this(folder, beside, at)
    {
        wanted = isOfScript ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) : null;
        // Nothing of it is anybody's until it is whole, and is then put on the disk at once: not each statement by itself, of which a script may have thousands.
        Opening = isOfScript ? static store => store.Run("PRAGMA synchronous=OFF") : null;
    }

    /// <summary>Has all of a file on the disk, for one that nothing was waited for with.</summary>
    public static void Settle(string file)
    {
        using FileStream whole = new(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        whole.Flush(flushToDisk: true);
    }

    /// <summary>Takes in the databases a script has made in an instance of its own, but for those that are here by now: each to the file the
    /// script names, where there is a folder for it, as its author's own seldom is.</summary>
    public void Adopt(Instance apart)
    {
        foreach (string name in apart.Names.Where(each => apart.Find(each) is not null && !each.Equals(First, StringComparison.OrdinalIgnoreCase) && Find(each) is null))
        {
            string file = apart.wanted!.TryGetValue(name, out string? named) && Directory.Exists(Path.GetDirectoryName(named)) && !File.Exists(named) ? named : Path.Combine(folder, name + Extension);
            Note(name, file);
            Between?.Invoke();
            // As its last connection was let go of, all of it went into the one file.
            Settle(apart.Find(name)!.File);
            File.Move(apart.Find(name)!.File, file, overwrite: false);
        }
    }

    /// <summary>Whether another connection, of whichever process, has a database open, a pooled one too: SQLite changes how a file is written
    /// only for one that is alone with it. What it went on to write would be in no file any more.</summary>
    public static bool IsInUse(string file)
    {
        try
        {
            using Sqlite alone = new(file) { Patience = TimeSpan.Zero };
            return alone.One("PRAGMA journal_mode=DELETE") is not "delete";
        }
        catch (SqliteFault fault)
        {
            return (fault.Code & 0xFF) == Native.Busy;
        }
    }

    /// <param name="isLeft">Waits for whoever has a database's file open to leave it; false where somebody stays.</param>
    public void Drop(DropDatabaseStatement drop, string current, Func<string, bool> isLeft)
    {
        foreach (string name in drop.Databases.Select(each => each.Value))
        {
            if (Find(name) is not { } found || name.Equals(First, StringComparison.OrdinalIgnoreCase))
            {
                if (drop.IsIfExists)
                {
                    continue;
                }
                throw new SqlFault(3701, $"Cannot drop the database '{name}', because it does not exist or you do not have permission.", 11) { IsRunning = true };
            }
            if (name.Equals(current, StringComparison.OrdinalIgnoreCase))
            {
                throw new SqlFault(3702, $"Cannot drop database \"{name}\" because it is currently in use.") { IsRunning = true };
            }
            if (!isLeft(found.File))
            {
                throw new SqlFault(3702, $"Cannot drop database \"{name}\" because it is currently in use.") { IsRunning = true };
            }
            foreach (string part in (string[])[string.Empty, "-wal", "-shm"])
            {
                File.Delete(found.File + part);
            }
            bool isAttached;
            lock (changing)
            {
                isAttached = attached.Remove(name);
            }
            if (!isAttached)
            {
                _ = Known(master => master.Run("DELETE FROM \"~databases\" WHERE name=?1", name));
            }
        }
    }
}
