using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Passenger.App.Containers;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Database;

/// <summary>A window's database connections, those found in the open folder and those made by hand (kept for the folder,
/// their secrets in the system's credential store), and the reads the explorer asks of them, one at a time, each holding
/// a <see cref="Working"/>. Nothing connects until the person asks: finding connections reads only the folder's files.</summary>
public sealed partial class DatabaseController(ActionWork work, Action<Words> say, Action<Words> refuse)
{
    /// <summary>The service the system's credential store keeps each connection's secret parts under, by its id.</summary>
    public const string CredentialService = "Passenger database connection";

    private ProjectSession? session;
    private Working? running;
    private StateDocument<DatabaseState>? kept;

    /// <summary>Where the folder's connections' logins belong, kept for every folder at once; null in a window keeping no state.</summary>
    private StateDocument<LoginServersState>? logins;

    /// <summary>Where what ran, the values given consoles' parameters, the consoles last used, the host keys trusted and the
    /// servers cloud sign-ins belonged to are kept, apart from <see cref="kept"/> where the folder keeps its connections in its .passenger;
    /// <see cref="kept"/> itself elsewhere.</summary>
    private StateDocument<DatabaseState>? apart;

    /// <summary>The history and parameters of a window keeping no state, for its session alone.</summary>
    private DatabaseState unkept = new();

    private DatabaseState State => kept is null ? unkept : apart is null || apart == kept ? kept.Value : DatabaseState.Joined(kept.Value, apart.Value);

    private void SetState(DatabaseState state)
    {
        if (kept is null)
        {
            unkept = state;
        }
        else if (apart is null || apart == kept)
        {
            kept.Set(state);
        }
        else
        {
            (DatabaseState shared, DatabaseState aside) = state.Split();
            kept.Set(shared);
            apart.Set(apart.Value with
            {
                History = aside.History, Parameters = aside.Parameters, HostKeys = aside.HostKeys, SignInServers = aside.SignInServers, RecentConsoles = aside.RecentConsoles,
                ManualCommit = aside.ManualCommit,
                ConsoleDatabases = aside.ConsoleDatabases,
            });
        }
    }
    private CancellationTokenSource lifetime = new();
    private readonly List<DatabaseSource> made = [];
    private IReadOnlyList<DatabaseSource> found = [];

    /// <summary>Connections the IDE's other windows asked for that the folder's files do not name (a context's database written
    /// in its code), listed with those found until the folder's end.</summary>
    private readonly List<DatabaseSource> asked = [];
    private Task? under;
    private readonly HashSet<Guid> connected = [];

    /// <summary>The connections the person asked to open since the folder opened, each as it goes (<see cref="DatabaseSource.GoesAs"/>).</summary>
    private readonly List<DatabaseSource> persons = [];
    private string? stateFolder;

    /// <summary>The folder the open folder's consoles are kept in, beside its connections: its .passenger where it keeps its
    /// documents there, which stands once its state is read.</summary>
    private string? ConsoleFolder => session?.Folder is { } folder && stateFolder is { } root
        ? Path.Combine(session.State?.Place ?? ProjectState.FolderOf(root, folder), DatabaseState.ConsolesFolder) : null;

    private readonly Dictionary<string, SqlConsole> consoles = new(PathNames.Comparer);
    /// <summary>What each connection's database held for completion, by the connection and the string it was read through: a
    /// console that chose another database of the server reads its own (<see cref="Within"/>), none replacing another's.</summary>
    private readonly Dictionary<(Guid Id, string Through), Task<SqlCatalog?>> catalogs = [];

    /// <summary>The databases each connection's server holds, as the console's drop-down last read them (<see cref="LoadDatabasesAsync"/>),
    /// and the connections whose drop-down is reading them now.</summary>
    private readonly Dictionary<Guid, IReadOnlyList<string>> databaseLists = [];
    private readonly HashSet<Guid> databasesLoading = [];

    public event EventHandler? Changed;

    /// <summary>Every connection: those made by hand, then those found, each told apart from the others of its name.</summary>
    public IReadOnlyList<DatabaseSource> Sources
    {
        get
        {
            DatabaseSource[] listed = [.. made, .. found];
            if (told.Listed.Length != listed.Length || told.Listed.Zip(listed).Any(both => !ReferenceEquals(both.First, both.Second)))
            {
                told = (listed, ConnectionNames.ToldApart(listed));
            }
            return told.Apart;
        }
    }

    /// <summary>The connections as last listed, and each told apart (<see cref="Sources"/>).</summary>
    private (DatabaseSource[] Listed, IReadOnlyList<DatabaseSource> Apart) told = ([], []);

    public Words Said { get; private set; } = DatabaseWords.RefreshToFind;
    public bool Busy => running is not null;
    public bool Discovered { get; private set; }

    /// <summary>Whether a connection has been opened this session, its explorer read.</summary>
    public bool IsConnected(DatabaseSource source) => connected.Contains(source.Id);

    /// <summary>How long a question waits for the number of rows it says.</summary>
    private static readonly TimeSpan CountedWithin = TimeSpan.FromSeconds(1);

    /// <summary>How many rows a table holds, named as a statement names it, counted on a connection of its own to the
    /// server the statement goes to, under Run Statement's work; null where that isn't known at once (<see cref="CountedWithin"/>),
    /// Stop ended it or the connection isn't open yet.</summary>
    public async Task<long?> RowsAtOnceAsync(DatabaseSource source, string table)
    {
        if (!IsConnected(source) || work.Begin(AppActions.DatabaseRun, DatabaseWords.CountingRows(ContainerSecrets.InSaid(table))) is not { } started)
        {
            return null;
        }
        using Working working = started;
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, working.Stopping);
        // SQL Server may send who says to only read to a copy of the database, which lags behind it.
        DatabaseSource reads = source.Engine.TransactSql ? source : source with { Mark = DatabaseMark.ReadOnly };
        Task<long> counting = BackgroundWork.Run(() => DatabaseClient.CountAsync(reads, table, stop.Token), stop.Token);
        try
        {
            return await counting.WaitAsync(Waits.Of(CountedWithin), stop.Token);
        }
        catch (Exception uncounted) when (uncounted is DbException or IOException or InvalidOperationException or OperationCanceledException or TimeoutException
            or System.Net.Sockets.SocketException or UnauthorizedAccessException)
        {
            stop.Cancel();
            UnawaitedWork.Dismiss(counting);
            return null;
        }
    }

    /// <summary>Whether the work in this flow is an agent's (its tool, its action, its input into the window), whose opening of
    /// a connection is no person's (<see cref="PersonConnected"/>); none by default.</summary>
    public Func<bool> ByAgent { get; init; } = () => false;

    /// <summary>The window's browser sign-in for a database token. Only a person's explicit operation grants it;
    /// discovery and catalog completion never ask the person to authenticate.</summary>
    public Func<Working, string?, string?, string, CancellationToken, Task<string>>? SignInToEntra { get; init; }

    private IDisposable AllowEntra(Working working) => AzureSignIn.AllowInteraction(!ByAgent() && SignInToEntra is { } ask
        ? (account, tenant, scope, cancel) => ask(working, account, tenant, scope, cancel) : null);

    /// <summary>Whether the person asked to open a connection going where <paramref name="source"/> goes, signed in as it is,
    /// since the folder opened: their explorer's read, console or comparison, whether or not it answered.</summary>
    public bool PersonConnected(DatabaseSource source) => persons.Any(source.GoesAs);

    /// <summary>Holds what a connection keeps open between pieces of work (its tunnels, its Cassandra cluster) for this window,
    /// from its work's start until the window lets the connection go (<see cref="HeldConnections"/>), so another window letting
    /// go of it leaves this window's work its tunnel and cluster.</summary>
    public void Hold(DatabaseSource source) => HeldConnections.Hold(this, source.Id);

    /// <summary>Asks the person whether a connection's login goes where it names now; answers no by default.</summary>
    public Func<LoginElsewhere, Task<bool>> AskServer { get; init; } = _ => Task.FromResult(false);

    /// <summary>Why each connection waits for the person, by its id: its login would go elsewhere than where it belongs.</summary>
    private readonly Dictionary<Guid, Words> waiting = [];

    /// <summary>Why a connection waits for the person to connect it, which its row says; null where it does not.</summary>
    public Words? WhyWaits(DatabaseSource source) => waiting.GetValueOrDefault(source.Id);

    /// <summary>Holds a connection the work in this flow opens, once the person agreed to where its login goes, and takes it
    /// as the person's own where it is no agent's.</summary>
    private async Task OpeningAsync(DatabaseSource source)
    {
        if (await HoldAsync(source) && !ByAgent() && !PersonConnected(source))
        {
            persons.Add(source);
        }
    }

    /// <summary>Holds a connection the work in this flow opens (<see cref="Hold"/>); where its login belongs elsewhere the
    /// person is asked first, never in an agent's flow, and where nothing of it is kept their first connect says where it
    /// belongs. False where it stays unsent, as opening it then says (<see cref="LoginServers.Check"/>).</summary>
    public async Task<bool> HoldAsync(DatabaseSource source)
    {
        UiThread.Check();
        Hold(source);
        TakeServers();
        if (LoginServers.Belongs(source))
        {
            return true;
        }
        ProjectSession? asking = session;
        LoginElsewhere? elsewhere = await BackgroundWork.Run(() => LoginServers.Elsewhere(source));
        if (ByAgent())
        {
            return elsewhere is null;
        }
        if (elsewhere is { FirstOfItsOwn: false } && !await AskServer(elsewhere) || session != asking)
        {
            return false;
        }
        KeepServer(source, LoginServers.RecordOf(source));
        waiting.Remove(source.Id);
        return true;
    }

    /// <summary>Keeps where a connection's login belongs, null forgetting it.</summary>
    private void KeepServer(DatabaseSource source, LoginServer? server)
    {
        LoginServers.Keep(source.SettingsAccount, server);
        if (logins is { } document)
        {
            Dictionary<string, LoginServer> all = new(document.Value.Servers);
            all.Remove(source.SettingsAccount);
            if (server is not null)
            {
                all[source.SettingsAccount] = server;
            }
            document.Set((document.Value with { Servers = all }).Clamped());
        }
    }

    /// <summary>Takes where each login kept with no word of it belongs, as an earlier Passenger kept them, from the person's
    /// own state folder (<see cref="OwnServer"/>); a cloud sign-in's kept from then on, as its cloud has servers of others too.</summary>
    private void TakeServers()
    {
        if (logins is not { } document)
        {
            return;
        }
        foreach (DatabaseSource source in Sources.Where(s => !document.Value.Servers.ContainsKey(s.SettingsAccount)).ToList())
        {
            LoginServer? server = OwnServer(source);
            if (server is null || source.SignIn is null || ByAgent())
            {
                LoginServers.Keep(source.SettingsAccount, server);
            }
            else
            {
                KeepServer(source, server);
            }
        }
    }

    /// <summary>Where a connection's login belongs by what the person's own state folder keeps of it: there an earlier Passenger
    /// kept the connection itself, whatever the folder's .passenger, which others write, says by now. A cloud sign-in's is the
    /// server chosen for it then, else its cloud's own alone, which an agent's flow never takes. Null where nothing says.</summary>
    private LoginServer? OwnServer(DatabaseSource source)
    {
        if (kept is null)
        {
            return null;
        }
        bool together = apart is null || apart == kept;
        DatabaseState own = (apart ?? kept).Value;
        DatabaseSource? then = together ? source
            : source.Found is not null ? (own.FoundSettings.GetValueOrDefault(source.FoundKey) is { } laid ? source with { Over = laid.Over, Tunnel = laid.Tunnel, SignIn = laid.SignIn } : null)
            : own.Connections.FirstOrDefault(c => c.Id == source.Id) is { } made
                ? source with { Kind = made.Kind, ConnectionString = made.ConnectionString, Tunnel = made.Tunnel, SignIn = made.SignIn } : null;
        if (then is null || !LoginServers.Reads(then))
        {
            return null;
        }
        if (then.SignIn is null)
        {
            return LoginServers.RecordOf(then);
        }
        return own.SignInServers.GetValueOrDefault(source.SettingsAccount) is { } chosen
                ? chosen.IsNobodys ? chosen : LoginServers.Of(then) with { Server = chosen.Server, Through = chosen.Through }
            : together && !ByAgent() && LoginServers.IsClouds(then) ? LoginServers.Of(then) : null;
    }

    /// <summary>Works out which connections wait for the person (<see cref="WhyWaits"/>), off the window's thread, as the
    /// system's store is asked whether it keeps a login for those whose file changed.</summary>
    private async Task JudgeAsync()
    {
        ProjectSession? judged = session;
        TakeServers();
        DatabaseSource[] unsure = [.. Sources.Where(s => LoginServers.Reads(s) && !LoginServers.Belongs(s))];
        List<LoginElsewhere> elsewhere = unsure.Length == 0 ? []
            : await BackgroundWork.Run(() => unsure.Select(LoginServers.Elsewhere).OfType<LoginElsewhere>().Where(e => !e.FirstOfItsOwn).ToList());
        if (session != judged)
        {
            return;
        }
        Dictionary<Guid, Words> now = elsewhere.Where(e => !LoginServers.Belongs(e.Source)).ToDictionary(e => e.Source.Id, e => e.Why);
        if (now.Count == waiting.Count && now.All(w => waiting.TryGetValue(w.Key, out Words? was) && was == w.Value))
        {
            return;
        }
        waiting.Clear();
        foreach ((Guid id, Words why) in now)
        {
            waiting[id] = why;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Takes where a connection's login goes as it is kept anew: a sign-in's where the person changed it or its server
    /// (<see cref="LoginServers.TakenFor"/>), any other's as given, changed or <paramref name="agreed"/> to. What an agent gave
    /// waits for the person, but for a password it typed itself (<paramref name="typed"/>).</summary>
    private void ChooseServer(DatabaseSource? original, DatabaseSource given, bool typed, bool agreed)
    {
        if (given.SignIn is not null)
        {
            if (!ByAgent() && LoginServers.Chooses(original, given))
            {
                KeepServer(given, LoginServers.TakenFor(original, given));
            }
            else if (original?.SignIn != given.SignIn)
            {
                KeepServer(given, LoginServer.Nobodys);
            }
        }
        else if (given is { Found: not null, Over.Length: 0, Tunnel: null })
        {
            KeepServer(given, null);
        }
        else if (LoginServers.Reads(given) && (original is null || original.SignIn is not null || agreed || !LoginServers.Reads(original) || LoginServers.Moves(original, given)))
        {
            KeepServer(given, ByAgent() && !typed ? LoginServer.Nobodys : LoginServers.RecordOf(given));
        }
        IdeErrors.Observe(JudgeAsync());
    }

    public DatabaseSource? Find(Guid id) => Sources.FirstOrDefault(s => s.Id == id);

    /// <summary>The first connection listed that opens a database file (a canonical path); null where none does.</summary>
    public DatabaseSource? Opening(string file) => Sources.FirstOrDefault(s => s.FileOpened is { } opened && PathNames.Same(opened, file));

    /// <summary>The connections found, a database file of the folder (<see cref="DatabaseSource.IsFolderFile"/>) left out
    /// where another listed connection opens it (a configuration naming it, one made by hand, another window's ask), so
    /// each file is one connection, listed as what names it.</summary>
    private IReadOnlyList<DatabaseSource> GiveWay(IReadOnlyList<DatabaseSource> listed)
    {
        HashSet<string> named = new(made.Concat(listed).Where(s => !s.IsFolderFile).Select(s => s.FileOpened).OfType<string>(), PathNames.Comparer);
        return named.Count == 0 ? listed : [.. listed.Where(s => !s.IsFolderFile || !named.Contains(s.FileOpened!))];
    }

    /// <summary>The files the found connections were read from, canonical.</summary>
    public IReadOnlyCollection<string> FoundFiles => [.. found.SelectMany(s => s.FoundAs?.Files ?? []).Distinct(PathNames.Comparer)];

    /// <summary>Whether a found connection was read from a file (a canonical path).</summary>
    public bool ReadFrom(string path) => found.Any(s => s.FoundAs?.Files.Any(f => PathNames.Same(f, path)) == true);

    public void Stop()
    {
        UiThread.Check();
        lifetime.Cancel();
        HeldConnections.LetGo(this, Sources.Select(s => s.Id), every: true);
        foreach (SqlConsole console in consoles.Values)
        {
            LetGo(console, "the window closed");
        }
    }

    /// <summary>Lets go of what connections keep open between pieces of work for this window, as each is closed, changed or
    /// forgotten: their tunnels and Cassandra clusters, once no other window holds them (<see cref="HeldConnections"/>).</summary>
    private void LetGoOf(IReadOnlyCollection<Guid> connections) => HeldConnections.LetGo(this, connections);

    /// <summary>Closes a console's held connection, an open transaction rolled back as it closes, the log told
    /// <paramref name="why"/>.</summary>
    private static void LetGo(SqlConsole console, string why)
    {
        if (console.Session is { } session)
        {
            IdeLog.Write(IdeLog.Ide, $"Database: the console {Path.GetFileName(console.Path)} lets go of its connection, {(session.InTransaction ? "a transaction open" : "none open")}: {why}");
            console.Session = null;
            UnawaitedWork.Dismiss(BackgroundWork.Run(async () => await session.DisposeAsync()));
        }
    }

    public void Bind(ProjectSession next, string stateFolder)
    {
        UiThread.Check();
        lifetime.Cancel();
        HeldConnections.LetGo(this, Sources.Select(s => s.Id), every: true);
        lifetime = new CancellationTokenSource();
        session = next;
        this.stateFolder = stateFolder;
        kept = null;
        apart = null;
        logins = null;
        waiting.Clear();
        FollowFile(null);
        unkept = new DatabaseState();
        made.Clear();
        found = [];
        asked.Clear();
        connected.Clear();
        persons.Clear();
        finding = false;
        followAgain = false;
        foundSaid = null;
        foreach (SqlConsole console in consoles.Values)
        {
            console.Stop();
            LetGo(console, "another folder opened");
        }
        consoles.Clear();
        Discovered = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Takes in the connections kept for the folder, with what ran on them and the person's trust for them kept
    /// apart (<paramref name="aside"/>, the same document where they are kept together), and where every connection's login
    /// belongs (<paramref name="servers"/>); their secrets stay in the system's store until one is opened. What others change
    /// in their file from then on is taken in too, where it is <paramref name="followed"/>.</summary>
    public void Keep(StateDocument<DatabaseState> state, StateDocument<DatabaseState> aside, StateDocument<LoginServersState> servers, FollowedDocument<DatabaseState>? followed)
    {
        UiThread.Check();
        FollowFile(followed);
        kept = state;
        apart = aside;
        logins = servers;
        if (session?.Folder is not { } folder)
        {
            return;
        }
        made.Clear();
        made.AddRange(State.Connections.Select(connection => AsMade(connection, folder)));
        foreach ((string path, Guid id) in State.Consoles)
        {
            consoles.TryAdd(path, new SqlConsole(path) { Connection = id });
        }
        foreach (string path in State.ManualCommit)
        {
            SqlConsole kept = ConsoleAt(path);
            if (!kept.Manual)
            {
                IdeLog.Write(IdeLog.Ide, $"Database: the console {Path.GetFileName(path)} goes to manual commit, as the folder's state has it");
                kept.Manual = true;
            }
        }
        foreach ((string path, string chosen) in State.ConsoleDatabases)
        {
            if (consoles.TryGetValue(path, out SqlConsole? console))
            {
                console.Database ??= chosen;
            }
        }
        found = [.. found.Select(Marked)];
        RestoreConsoles();
        foreach ((string account, LoginServer server) in servers.Value.Servers)
        {
            LoginServers.Keep(account, server);
        }
        SeeMarks();
        IdeErrors.Observe(JudgeAsync());
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A connection made by hand as the folder keeps it, its secrets left in the system's store.</summary>
    private static DatabaseSource AsMade(KeptConnection connection, string folder) => new(connection.Name, connection.Kind, folder)
    {
        Id = connection.Id,
        ConnectionString = connection.ConnectionString,
        SecretKept = true,
        Mark = connection.Mark,
        Tunnel = connection.Tunnel,
        SignIn = connection.SignIn,
    };

    /// <summary>A definition lookup can use completion's catalog for the same database without starting a catalog read.</summary>
    internal SqlCatalog? KnownCatalog(DatabaseSource source, string database)
    {
        UiThread.Check();
        foreach (((Guid Id, string Through) of, Task<SqlCatalog?> read) in catalogs)
        {
            if (of.Id == source.Id && read is { IsCompletedSuccessfully: true } ended && ended.Result is { } catalog && catalog.Database == database)
            {
                return catalog;
            }
        }
        return null;
    }

    /// <summary>What a connection's database holds, for a console's completion: read once the connection was opened this
    /// session (completion never opens one), kept until a run or a refresh may have changed it; null where it is not.</summary>
    public Task<SqlCatalog?> CatalogOf(DatabaseSource source)
    {
        UiThread.Check();
        if (!connected.Contains(source.Id))
        {
            return Task.FromResult<SqlCatalog?>(null);
        }
        if (!catalogs.TryGetValue((source.Id, source.ConnectionString), out Task<SqlCatalog?>? read))
        {
            using IDisposable signingIn = AzureSignIn.AllowInteraction(null);
            Hold(source);
            CancellationToken cancel = lifetime.Token;
            read = catalogs[(source.Id, source.ConnectionString)] = BackgroundWork.Run(async () =>
            {
                try
                {
                    return await DatabaseClient.CatalogAsync(source, cancel);
                }
                catch (Exception failed) when (failed is DbException or IOException or InvalidOperationException or OperationCanceledException or TimeoutException
                    or System.Net.Sockets.SocketException)
                {
                    IdeErrors.Write($"Database: {source.Named.English}'s tables were not read for completion: {ContainerSecrets.InSaid(RefusedException.Of(failed).English, known: [source.ConnectionString])}");
                    return null;
                }
            });
        }
        return read;
    }

    /// <summary>Lets go of what a connection's databases held for completion, for each database it was read in.</summary>
    private void ForgetCatalogs(Guid id)
    {
        foreach ((Guid Id, string Through) key in catalogs.Keys.Where(k => k.Id == id).ToList())
        {
            catalogs.Remove(key);
        }
    }

    /// <summary>Forgets that a connection was opened and all it was read of for a console: its catalogs and its databases.</summary>
    private void ForgetOf(Guid id)
    {
        connected.Remove(id);
        databaseLists.Remove(id);
        ForgetCatalogs(id);
    }

    /// <summary>What the database a console runs in holds, for its completion (<see cref="CatalogOf(DatabaseSource)"/>).</summary>
    public Task<SqlCatalog?> CatalogOf(SqlConsole console, DatabaseSource source) => CatalogOf(Within(console, source));

    /// <summary>The connection as a console runs on it: opening the database it chose, where it chose one, else as it is.</summary>
    public static DatabaseSource Within(SqlConsole console, DatabaseSource source) => Within(console.Database, source);

    /// <summary>The connection opening a database a console chose, where it chose one.</summary>
    public static DatabaseSource Within(string? database, DatabaseSource source) =>
        database is { Length: > 0 } chosen && source.Engine.PicksDatabase ? source.In(chosen) with { Chosen = chosen } : source;

    /// <summary>The databases of a connection's server a console may choose from, as the drop-down last read them; empty
    /// before it was opened (<see cref="LoadDatabasesAsync"/>).</summary>
    public IReadOnlyList<string> DatabasesOf(DatabaseSource source) => databaseLists.GetValueOrDefault(source.Id) ?? [];

    /// <summary>Reads the databases of a connection's server again, as a console's drop-down is opened: where the connection
    /// was opened this session quietly, else as the person's own opening of it, through the explorer's reading. One read at a
    /// time for a connection; <see cref="Changed"/> says when the list is read. Nothing for a server that holds none to choose.</summary>
    public async Task LoadDatabasesAsync(DatabaseSource source)
    {
        UiThread.Check();
        if (!source.Engine.PicksDatabase || !databasesLoading.Add(source.Id))
        {
            return;
        }
        try
        {
            IReadOnlyList<string>? read = connected.Contains(source.Id) ? await ReadDatabasesQuietlyAsync(source)
                : await ReadAsync(source, DatabaseWords.Opening(source.Named), cancel => DatabaseClient.DatabasesAsync(source, cancel));
            if (read is not null)
            {
                databaseLists[source.Id] = read;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            databasesLoading.Remove(source.Id);
        }
    }

    /// <summary>The databases of a connection already opened, read without a stage of their own; null where the read failed,
    /// said in the IDE's errors.</summary>
    private async Task<IReadOnlyList<string>?> ReadDatabasesQuietlyAsync(DatabaseSource source)
    {
        Hold(source);
        CancellationToken cancel = lifetime.Token;
        try
        {
            return await BackgroundWork.Run(() => DatabaseClient.DatabasesAsync(source, cancel));
        }
        catch (Exception failed) when (failed is DbException or IOException or InvalidOperationException or OperationCanceledException or TimeoutException
            or System.Net.Sockets.SocketException)
        {
            IdeErrors.Write($"Database: {source.Named.English}'s databases were not read for a console: {ContainerSecrets.InSaid(RefusedException.Of(failed).English, known: [source.ConnectionString])}");
            return null;
        }
    }

    /// <summary>Has a console run in another database of its connection's server, or in the one the connection opens where
    /// <paramref name="database"/> is null; refused while it runs or holds a transaction open, which stay in the one they began in.</summary>
    public Words? SetDatabase(SqlConsole console, string? database)
    {
        UiThread.Check();
        string? next = string.IsNullOrEmpty(database) ? null : database;
        if (console.Database == next)
        {
            return null;
        }
        if (console.InTransaction || console.Running)
        {
            console.Raise();
            return console.Running ? Refusals.SqlRunning : Refusals.TransactionOpen;
        }
        console.Database = next;
        // What the person agreed to was said of the database it ran against.
        console.ReachesEveryRow = false;
        Keep();
        console.Raise();
        Changed?.Invoke(this, EventArgs.Empty);
        return null;
    }

    /// <summary>The console a .sql file is, where a connection was chosen for it.</summary>
    public SqlConsole? ConsoleOf(string path) => consoles.GetValueOrDefault(path);

    /// <summary>The consoles whose files are others now, each <paramref name="moved"/> to one: what each ran, its connection and
    /// its transaction stay with it.</summary>
    public void Follow(IReadOnlyDictionary<string, string> moved)
    {
        UiThread.Check();
        Carry(path => moved.GetValueOrDefault(path, path));
    }

    /// <summary>A file or folder moved with the consoles that are it or under it, open or not: each keeps its connection, commit mode, database,
    /// parameters and open transaction under its new path, and its place among the consoles last used while it stays in their folder; whether any moved.</summary>
    public bool Follow(Editors.FileMove move)
    {
        UiThread.Check();
        if (session is null)
        {
            return false;
        }
        if (ConsoleFolder is { } folder && Now(folder) == folder)
        {
            ConsoleUse[] uses = [.. State.RecentConsoles.Select(use => (Use: use, Was: Path.Combine(folder, use.File)))
                .Where(u => Now(u.Was) == u.Was ? !PathNames.Same(u.Was, move.To) : PathNames.Same(Path.GetDirectoryName(Now(u.Was)) ?? string.Empty, folder))
                .Select(u => u.Use with { File = Path.GetFileName(Now(u.Was)) })];
            if (!uses.SequenceEqual(State.RecentConsoles))
            {
                SetState(State with { RecentConsoles = [.. uses] });
            }
        }
        if (State.Parameters.Keys.Any(path => Now(path) != path))
        {
            SetState(State with { Parameters = Carried(State.Parameters, Now) });
        }
        bool carried = Carry(Now);
        if (carried)
        {
            Keep();
            Changed?.Invoke(this, EventArgs.Empty);
        }
        return carried;

        string Now(string path) => PathNames.Moved(path, move.From, move.To);
    }

    /// <summary>Carries the consoles to where their files are <paramref name="now"/>, with the databases they chose; whether any moved.</summary>
    private bool Carry(Func<string, string> now)
    {
        SqlConsole[] moving = [.. consoles.Values.Where(c => now(c.Path) != c.Path)];
        foreach (SqlConsole console in moving)
        {
            consoles.Remove(console.Path);
        }
        foreach (SqlConsole console in moving)
        {
            console.Path = now(console.Path);
            if (consoles.Remove(console.Path, out SqlConsole? gone))
            {
                LetGo(gone, "another console's file took the place of its own");
            }
            consoles[console.Path] = console;
        }
        if (State.ConsoleDatabases.Keys.Any(path => now(path) != path))
        {
            SetState(State with { ConsoleDatabases = Carried(State.ConsoleDatabases, now) });
        }
        return moving.Length > 0;
    }

    /// <summary>What is kept by consoles' paths, by where they are now: a moved one's in place of what its new path had before.</summary>
    private static Dictionary<string, T> Carried<T>(Dictionary<string, T> kept, Func<string, string> now) =>
        kept.OrderByDescending(c => now(c.Key) != c.Key).DistinctBy(c => now(c.Key), PathNames.Comparer).ToDictionary(c => now(c.Key), c => c.Value, PathNames.Comparer);

    /// <summary>Whether the console of a file gone from disk keeps its tab, saying so: a transaction is open in it, which nothing else could end, or
    /// the statement it runs in manual commit may open one.</summary>
    public bool StaysWithoutFile(string path)
    {
        UiThread.Check();
        if (ConsoleOf(path) is not { } console || !console.InTransaction && !(console.Manual && console.Running))
        {
            return false;
        }
        console.FileGone = true;
        console.Raise();
        return true;
    }

    /// <summary>A console's file is there, written again or come back.</summary>
    public void FileBack(string path)
    {
        UiThread.Check();
        if (ConsoleOf(path) is { FileGone: true } console)
        {
            console.FileGone = false;
            console.Raise();
        }
    }

    private SqlConsole ConsoleAt(string path) => ConsoleOf(path) ?? (consoles[path] = new SqlConsole(path));

    /// <summary>Gives the consoles of connections found again their new ids. A file in the project itself is never
    /// bound this way.</summary>
    private void RestoreConsoles()
    {
        if (ConsoleFolder is not { } folder || State.RecentConsoles.Count == 0)
        {
            return;
        }
        ILookup<string, DatabaseSource> byKey = found.ToLookup(s => s.HistoryKey);
        ILookup<string, DatabaseSource> before = found.ToLookup(s => s.SharedKey);
        foreach (ConsoleUse use in State.RecentConsoles)
        {
            // One whose key several have now asks which as it runs, never taking the first of them.
            if ((byKey.Contains(use.Connection) ? byKey : before)[use.Connection].ToArray() is not [var source] || Path.GetExtension(use.File) != SqlConsole.ExtensionOf(source.Kind))
            {
                continue;
            }
            SqlConsole console = ConsoleAt(Path.Combine(folder, use.File));
            if (console.Connection is null)
            {
                console.Connection = source.Id;
                console.Database ??= State.ConsoleDatabases.GetValueOrDefault(console.Path);
            }
        }
    }

    /// <summary>Whether a console's file is another connection's than <paramref name="source"/>: one listed, or the one it was
    /// last used on, listed or while the folder's are still to be found.</summary>
    private bool IsAnothers(string path, DatabaseSource source)
    {
        if (ConsoleOf(path)?.Connection is { } id && (id == source.Id || Find(id) is not null))
        {
            return id != source.Id;
        }
        return State.RecentConsoles.FirstOrDefault(c => PathNames.Same(c.File, Path.GetFileName(path))) is { Connection: var key }
            && key != source.HistoryKey && key != source.SharedKey && (!Discovered || Sources.Any(s => s.HistoryKey == key || s.SharedKey == key));
    }

    /// <summary>A console's copy with what the console runs on, as the folder's file keeps it, no secret in it; as the copy before
    /// (<paramref name="was"/>) has it while its connection is still to be found.</summary>
    internal ConsoleCopy RunsOn(string path, ConsoleCopy copy, ConsoleCopy? was)
    {
        if (ConsoleOf(path) is not { Connection: { } id } console || Find(id) is not { } source)
        {
            return copy with { Connection = was?.Connection, Found = was?.Found, Database = was?.Database };
        }
        KeptConnection? made = State.Connections.FirstOrDefault(c => c.Id == id);
        return copy with
        {
            Connection = made?.Tunnel is { } tunnel ? made with { Tunnel = tunnel with { HostKeys = [] } } : made,
            Found = made is null ? source.HistoryKey : null,
            Database = console.Database,
        };
    }

    /// <summary>A console put back from its copy runs on the connection it ran on, one made by hand and gone with the folder's file
    /// added again, its secrets still in the system's store.</summary>
    internal void CameBack(string path, ConsoleCopy copy)
    {
        UiThread.Check();
        if (session?.Folder is not { } folder)
        {
            return;
        }
        if (copy.Connection is { } connection)
        {
            if (Find(connection.Id) is null)
            {
                made.Add(AsMade(connection, folder));
            }
            ConsoleAt(path).Connection ??= connection.Id;
        }
        else if (copy.Found is { } key && State.RecentConsoles.All(c => !PathNames.Same(c.File, Path.GetFileName(path))))
        {
            SetState(State with { RecentConsoles = [.. State.RecentConsoles, new ConsoleUse(Path.GetFileName(path), key)] });
        }
        RestoreConsoles();
        if (ConsoleOf(path) is { Connection: not null } console)
        {
            console.Database ??= copy.Database;
        }
        Keep();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether a file lies where the folder's consoles are made, named for their connections.</summary>
    public bool IsOwnConsole(string path) => ConsoleFolder is { } folder && PathNames.Same(Path.GetDirectoryName(path) ?? string.Empty, folder);

    /// <summary>Remembers a console when its tab comes to the front, leaving the person's own scripts out of Open Query Console.</summary>
    public void UsedConsole(string path)
    {
        UiThread.Check();
        if (ConsoleFolder is not { } folder || ConsoleOf(path)?.Connection is not { } id || Find(id) is not { } source || !IsOwnConsole(path))
        {
            return;
        }
        ConsoleUse use = new(Path.GetFileName(path), source.HistoryKey);
        if (State.RecentConsoles.FirstOrDefault() != use)
        {
            SetState(State with { RecentConsoles = [use, .. State.RecentConsoles.Where(c => !PathNames.Same(c.File, use.File)).Take(DatabaseState.MostConsoles - 1)] });
        }
    }

    /// <summary>The most recently used console still bound to this connection, falling back to the single binding
    /// kept before Passenger remembered the order.</summary>
    private string? LastConsoleOf(DatabaseSource source, string folder)
    {
        return State.RecentConsoles.Where(c => c.Connection == source.HistoryKey || c.Connection == source.SharedKey).Select(c => Path.Combine(folder, c.File))
            .FirstOrDefault(p => ConsoleOf(p)?.Connection == source.Id)
            ?? consoles.Values.FirstOrDefault(c => c.Connection == source.Id && PathNames.Same(Path.GetDirectoryName(c.Path) ?? string.Empty, folder))?.Path;
    }

    /// <summary>Opens the connection's last console, or makes a fresh one alongside it. The first keeps the name a
    /// single console had, including where two connections of one name were told apart by a hash.</summary>
    public async Task<SqlConsole?> OpenConsoleAsync(DatabaseSource source, bool fresh)
    {
        UiThread.Check();
        if (ConsoleFolder is not { } folder || session is not { } current)
        {
            return null;
        }
        string extension = SqlConsole.ExtensionOf(source.Kind);
        string stem = FileNames.Safe(source.Name);
        string named = Path.Combine(folder, stem + extension);
        if (IsAnothers(named, source))
        {
            stem += "-" + FileNames.Hash(source.HistoryKey, 8);
            named = Path.Combine(folder, stem + extension);
        }
        string path = fresh ? named : LastConsoleOf(source, folder) ?? named;
        if (fresh || !File.Exists(path))
        {
            HashSet<string> held = new(consoles.Keys, PathNames.Comparer);
            ProjectState? state = current.State;
            string? made = await BackgroundWork.Run(() =>
            {
                if (state?.Gone == true)
                {
                    return null;
                }
                OwnFiles.Made(folder);
                if (!fresh)
                {
                    FileText.SaveNewOnly(path, string.Empty);
                    return path;
                }
                for (int number = 1; ; number++)
                {
                    string next = number == 1 ? named : Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{stem} {number}{extension}"));
                    if (!held.Contains(next) && !Directory.Exists(next) && FileText.SaveNewOnly(next, string.Empty) is not null)
                    {
                        return next;
                    }
                }
            });
            if (made is null)
            {
                // Its folder went from disk: a console made there would make it again.
                return null;
            }
            path = made;
        }
        return session == current && Find(source.Id) is not null ? Bind(path, source) : null;
    }

    /// <summary>Makes a .sql file a console of <paramref name="source"/>, kept for the folder; null where it holds a transaction
    /// open on another connection, which its Commit would end there (refused, said).</summary>
    public SqlConsole? Bind(string path, DatabaseSource source)
    {
        UiThread.Check();
        SqlConsole console = ConsoleAt(path);
        if (console.InTransaction && console.Connection != source.Id)
        {
            Refuse(Refusals.TransactionOpen);
            console.Raise();
            return null;
        }
        // What the person agreed to was said of the database it ran against.
        console.ReachesEveryRow &= console.Connection == source.Id;
        if (console.Connection != source.Id)
        {
            console.Database = null;
        }
        console.Connection = source.Id;
        UsedConsole(path);
        console.Raise();
        Keep();
        Changed?.Invoke(this, EventArgs.Empty);
        return console;
    }

    /// <summary>What ran on a connection, newest first, as kept for the folder.</summary>
    public IReadOnlyList<SqlRan> HistoryOf(DatabaseSource source) => DatabaseState.KeptOf(State.History, source) ?? [];

    /// <summary>The values a console's parameters were last given, by name.</summary>
    public IReadOnlyDictionary<string, string> ParametersOf(SqlConsole console) => State.Parameters.GetValueOrDefault(console.Path) ?? [];

    /// <summary>Keeps the values a console's parameters were given, for the next time it asks.</summary>
    public void KeepParameters(SqlConsole console, IReadOnlyDictionary<string, string> values)
    {
        UiThread.Check();
        Dictionary<string, Dictionary<string, string>> all = new(State.Parameters);
        all[console.Path] = new Dictionary<string, string>(all.GetValueOrDefault(console.Path) ?? []).Concat(values)
            .GroupBy(v => v.Key).ToDictionary(g => g.Key, g => g.Last().Value);
        SetState((State with { Parameters = all }).Clamped());
    }

    /// <summary>Keeps what a run came to in its connection's history, each statement newest first, one run again taking
    /// its earlier place's.</summary>
    private void Remember(DatabaseSource source, IReadOnlyList<SqlResult> results)
    {
        if (results.Count == 0)
        {
            return;
        }
        List<SqlRan> history = [.. HistoryOf(source)];
        foreach (SqlResult result in results)
        {
            string statement = TextCuts.To(result.Statement, DatabaseState.LongestRun);
            history.RemoveAll(r => r.Statement == statement);
            Words outcome = SqlConsole.Outcome(result);
            history.Insert(0, new SqlRan(statement, DateTime.UtcNow, outcome.English, result.Error is not null, outcome.Keep()));
        }
        Dictionary<string, List<SqlRan>> all = new(State.History) { [source.HistoryKey] = history };
        SetState((State with { History = all }).Clamped());
    }

    /// <summary>Runs each of <paramref name="runs"/> in a console against its connection, one after another on one
    /// connection, under a <see cref="Working"/> of its own beside the explorer's reads, its parameters given the
    /// <paramref name="values"/> asked; false where one runs there already.</summary>
    public async Task<bool> RunAsync(SqlConsole console, DatabaseSource source, IReadOnlyList<string> runs, IReadOnlyDictionary<string, string>? values = null)
    {
        UiThread.Check();
        DatabaseSource opening = source;
        source = Within(console, source);
        if (console.Manual && runs is [string alone] && SqlText.TransactionOf(alone, source.Kind) is { } transaction)
        {
            // Manual commit's transaction is the console's own: its COMMIT and ROLLBACK end it, and its BEGIN has nothing to open.
            if (transaction == SqlTransaction.Begin || !console.InTransaction)
            {
                Words why = console.InTransaction ? DatabaseWords.TransactionOpenAlready : Refusals.NoTransaction;
                console.Ran(console.Results, why);
                refuse(why);
                return true;
            }
            await EndTransactionAsync(console, transaction == SqlTransaction.Commit);
            return true;
        }
        List<SqlResult> results = [];
        string? moved = null;
        string? wentTo = null;
        return await InConsoleAsync(console, source, AppActions.DatabaseRun, DatabaseWords.RunningOn(source.Named), "Database console failed",
            static error => error is DbException or IOException or UnauthorizedAccessException or ArgumentException
                or InvalidOperationException or FormatException or TimeoutException or System.Net.Sockets.SocketException,
            async stop =>
            {
                ForgetCatalogs(source.Id);
                long began = System.Diagnostics.Stopwatch.GetTimestamp();
                Action<SqlResult> told = result =>
                {
                    lock (results)
                    {
                        results.Add(result);
                    }
                };
                if (console.Manual)
                {
                    // A session held reached its connection as it was: once its transaction ends, one edited since is opened anew.
                    if (console.Session is { } held && (held.Source.Id != source.Id || !held.InTransaction && (held.Moved || !held.Source.OpensAs(source))))
                    {
                        LetGo(console, "its connection was edited or changed");
                    }
                    SqlSession session = console.Session ??= await BackgroundWork.Run(() => SqlSession.OpenAsync(source, stop), stop);
                    string stood = session.Standing;
                    try
                    {
                        await BackgroundWork.Run(() => session.RunAsync(runs, SqlConsole.RowLimit, told, stop, values), stop);
                    }
                    finally
                    {
                        moved = session.Standing is { Length: > 0 } now && now != stood ? now : null;
                    }
                }
                else
                {
                    await BackgroundWork.Run(() => DatabaseClient.RunAsync(source, runs, SqlConsole.RowLimit, told, stop, values, at => wentTo = at), stop);
                }
                Words said = SqlConsole.Summary(results, System.Diagnostics.Stopwatch.GetElapsedTime(began));
                said = console.Session?.Said(said) ?? said;
                // A connection of the run's own may have gone to another too, where nothing runs after it.
                if ((moved ?? (source.Chosen is not null && wentTo is { Length: > 0 } ? wentTo : source.Chosen)) is { } within)
                {
                    said = DatabaseWords.RanWithin(said, within);
                }
                return (results is not [.., { Error: not null }], said);
            },
            said =>
            {
                List<SqlResult> ran;
                lock (results)
                {
                    ran = [.. results];
                }
                Remember(source, ran);
                console.RanOn = moved is null ? source : Within(moved, opening);
                string? stands = moved == Find(source.Id)?.Database ? null : moved;
                if (moved is not null && source.Engine.PicksDatabase && console.Database != stands)
                {
                    // A USE took the session held there, so the drop-down says where the next statement runs.
                    console.Database = stands;
                    console.ReachesEveryRow = false;
                    Keep();
                }
                console.Ran(ran, said);
            },
            changes: runs.Any(run => SqlText.EffectOf(run, source.Kind) >= SqlEffect.ChangesData), stopped: said => console.Session?.SaidEnded(said) ?? said);
    }

    /// <summary>Explains a console's statement against its connection, under a <see cref="Working"/> of its own, never
    /// running it; false where one runs there already.</summary>
    public async Task<bool> ExplainAsync(SqlConsole console, DatabaseSource source, string statement, IReadOnlyDictionary<string, string>? values)
    {
        UiThread.Check();
        source = Within(console, source);
        PlanStep? plan = null;
        return await InConsoleAsync(console, source, AppActions.DatabaseExplain, DatabaseWords.ExplainingOn(source.Named), "Database explain failed",
            static error => error is DbException or IOException or InvalidOperationException or FormatException or TimeoutException or JsonException
                or System.Xml.XmlException or System.Net.Sockets.SocketException or KeyNotFoundException,
            async stop =>
            {
                plan = await BackgroundWork.Run(() => DatabaseClient.ExplainAsync(source, statement, values, stop), stop);
                PlanStep? costliest = SqlPlans.Costliest(plan);
                int steps = SqlPlans.Each(plan).Count() - 1;
                return (true, costliest is null ? DatabaseWords.PlanNoCosts(steps) : DatabaseWords.PlanCostliest(steps, costliest.Operation));
            },
            said => console.Explained(statement, plan, said));
    }

    /// <summary>A console's work against its connection (<paramref name="run"/>: what it came to), under a <see cref="Working"/>
    /// of its own (<paramref name="id"/>) beside the explorer's reads, which Stop and the window's end stop; a failure
    /// <paramref name="fails"/> takes said in its place, written to the IDE's errors after <paramref name="failed"/>. What it
    /// came to is told to the console (<paramref name="ended"/>) and the status bar; false where one runs there already.</summary>
    /// <param name="changes">Whether it may change data, which closing the console asks about; <c>stopped</c> says what a stop came to.</param>
    private async Task<bool> InConsoleAsync(SqlConsole console, DatabaseSource source, string id, Words stage, string failed, Func<Exception, bool> fails,
        Func<CancellationToken, Task<(bool Succeeded, Words Said)>> run, Action<Words> ended, bool changes = false, Func<Words, Words>? stopped = null)
    {
        if (console.Running)
        {
            return false;
        }
        if (console.Connection != source.Id || Find(source.Id) is not { } now || !Within(console, now).OpensAs(source))
        {
            // What the person agreed to was said of the connection as it was.
            Words moved = Refusals.ConnectionMoved(source.Named);
            console.Ran(console.Results, moved);
            refuse(moved);
            return true;
        }
        if (work.Begin(id, stage) is not { } started)
        {
            return false;
        }
        using Working working = started;
        using IDisposable signingIn = AllowEntra(working);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(working.Stopping, lifetime.Token);
        console.Run(working, changes);
        Words said;
        try
        {
            await OpeningAsync(source);
            (bool succeeded, said) = await run(stop.Token);
            said = connected.Add(source.Id) && CloudSignIns.Unverified(source) ? SharedWords.Sentences(said, DatabaseWords.ServerUnverified) : said;
            working.Tell(succeeded, said);
        }
        catch (Exception ends) when (ends is OperationCanceledException || ends is DbException && stop.IsCancellationRequested)
        {
            said = stopped?.Invoke(DatabaseWords.Stopped) ?? DatabaseWords.Stopped;
            working.Tell(false, said);
        }
        catch (Exception error) when (fails(error))
        {
            said = Failure(error, source);
            IdeErrors.Write($"{failed}: {said.English}");
            working.Tell(false, said);
        }
        ended(said);
        say(said);
        Changed?.Invoke(this, EventArgs.Empty);
        TakeFile();
        return true;
    }

    /// <summary>The next export held by a test (<see cref="HoldExport"/>): after how many rows, what it waits for, and told
    /// of the export once it waits.</summary>
    private (long At, Task Until, TaskCompletionSource<RowExport> Holding)? exportHeld;

    /// <summary>Holds the next export once it has written <paramref name="rows"/> rows until <paramref name="until"/> ends,
    /// for a test of what it holds meanwhile; done with the export once it is held.</summary>
    public Task<RowExport> HoldExport(long rows, Task until)
    {
        TaskCompletionSource<RowExport> holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
        exportHeld = (rows, until, holding);
        return holding.Task;
    }

    /// <summary>Writes rows to a file as <paramref name="choice"/> says, read from the server as they come, through the
    /// window's export of a file (<paramref name="write"/>, given how its bytes are written: null once written, else why not),
    /// under a <see cref="Working"/> that says how many it has written and that Stop ends, the file left as it was then; what
    /// it came to is said. Null once written, else why not.</summary>
    public async Task<Words?> ExportAsync(ExportSource source, ExportChoice choice, Func<Func<Stream, Task>, Task<Words?>> write)
    {
        UiThread.Check();
        if (work.Begin(AppActions.DatabaseExport, DatabaseWords.Exporting(source.Title)) is not { } started)
        {
            return work.Busy(AppActions.DatabaseExport);
        }
        using Working working = started;
        using IDisposable signingIn = AllowEntra(working);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(working.Stopping, lifetime.Token);
        using IDisposable used = Using(source.Connection);
        await HoldAsync(source.Connection);
        string file = Path.GetFileName(choice.Path);
        bool ended = false;
        (long At, Func<RowExport, Task> Hold)? hold = null;
        if (exportHeld is { } held)
        {
            exportHeld = null;
            hold = (held.At, export =>
            {
                held.Holding.TrySetResult(export);
                return held.Until;
            });
        }
        Words said;
        bool done = false;
        try
        {
            long? rows = null;
            Words? refused = await write(async stream => rows = await RowExport.RunAsync(source, choice, stream, written => UiThread.Post(() =>
            {
                if (!ended)
                {
                    working.Say(DatabaseWords.ExportingWritten(source.Title, written));
                }
            }), stop.Token, hold));
            if (rows is not null && source.Held is null)
            {
                connected.Add(source.Connection.Id);
            }
            if (refused is not null)
            {
                said = DatabaseWords.ExportFailed(file, refused);
            }
            else
            {
                long size = await BackgroundWork.Run(() => new FileInfo(choice.Path).Length);
                said = DatabaseWords.Exported(rows ?? 0, source.Title, file, Sizes.Words(size));
                done = true;
            }
        }
        catch (Exception stopped) when (stopped is OperationCanceledException || stopped is DbException && stop.IsCancellationRequested)
        {
            said = DatabaseWords.ExportStopped(file);
        }
        catch (Exception error) when (error is DbException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException
            or InvalidCastException or NotSupportedException or TimeoutException or System.Net.Sockets.SocketException)
        {
            said = DatabaseWords.ExportFailed(file, Failure(error, source.Connection));
            IdeErrors.Write($"Database export failed: {said.English}");
        }
        ended = true;
        working.Tell(done, said);
        say(said);
        return done ? null : said;
    }

    /// <summary>Why a file's rows may not be imported into a connection's database: one not read in SQL, one whose statements
    /// each stand alone (ClickHouse's, where a row refused could not leave those before it unwritten), one read-only.</summary>
    public static Words? WhyNotImport(DatabaseSource source) => !source.Engine.SpeaksSql ? Refusals.NotSql(source.Engine.Title)
        : !source.Engine.HasTransactions ? Refusals.NoImport(source.Engine.Title)
        : source.Mark == DatabaseMark.ReadOnly ? Refusals.ReadOnlyConnection(source.Named) : null;

    /// <summary>Writes a file's rows into a table as <paramref name="choice"/> maps them, in one transaction, under a
    /// <see cref="Working"/> that says how many it has written and that Stop ends, nothing written then; what it came to is
    /// said, a row refused by its number. Null once written, else why not.</summary>
    public async Task<Words?> ImportAsync(DatabaseSource source, ImportChoice choice)
    {
        UiThread.Check();
        string file = Path.GetFileName(choice.File.Path);
        if (work.Begin(AppActions.DatabaseImport, DatabaseWords.Importing(file, choice.Table.ToString())) is not { } started)
        {
            return work.Busy(AppActions.DatabaseImport);
        }
        using Working working = started;
        using IDisposable signingIn = AllowEntra(working);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(working.Stopping, lifetime.Token);
        using IDisposable used = Using(source);
        await HoldAsync(source);
        bool ended = false;
        Words said;
        bool done = false;
        try
        {
            ImportedRows rows = await BackgroundWork.Run(() => RowImport.RunAsync(source, choice, written => UiThread.Post(() =>
            {
                if (!ended)
                {
                    working.Say(DatabaseWords.ImportingWritten(file, choice.Table.ToString(), written));
                }
            }), stop.Token), stop.Token);
            said = (choice.Made ? (Func<double, Words, Words, Words>)DatabaseWords.ImportedNew : DatabaseWords.Imported)(rows.Written, file, choice.Table.ToString());
            if (rows.LeftOut > 0)
            {
                said = DatabaseWords.ImportedLeavingOut(said, rows.LeftOut);
            }
            if (choice.MixedDates.Count > 0 && rows.Written > 0)
            {
                said = DatabaseWords.ImportedMixedDates(said: said, columns: FewNames.Of([.. choice.MixedDates.Select(name => ContainerSecrets.InSaid(name))]), database: source.Engine.Title);
            }
            done = true;
        }
        catch (ImportRefused refused)
        {
            said = Refusals.RowRefused(refused.Row, file, Failure(refused, source));
        }
        catch (Exception stopped) when (stopped is OperationCanceledException || stopped is DbException && stop.IsCancellationRequested)
        {
            said = DatabaseWords.ImportStopped(file);
        }
        catch (WriteUnknown unknown)
        {
            said = unknown.Why;
            IdeErrors.Write($"Database import's commit was not answered: {said.English}");
        }
        catch (Exception error) when (error is DbException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException
            or JsonException or TimeoutException or System.Net.Sockets.SocketException)
        {
            said = DatabaseWords.ImportFailed(file, Failure(error, source));
            IdeErrors.Write($"Database import failed: {said.English}");
        }
        ended = true;
        connected.Add(source.Id);
        ForgetCatalogs(source.Id);
        working.Tell(done, said);
        say(said);
        Changed?.Invoke(this, EventArgs.Empty);
        return done ? null : said;
    }

    /// <summary>The connections kept for the folder, written as they change, one whose change in the file waits as the file has
    /// it; a window keeping no state keeps them for its session alone, so a found connection's settings stand through a
    /// refresh there too.</summary>
    private void Keep()
    {
        IReadOnlyList<DatabaseSource> settled = [.. found.Where(f => !waitingFound.Contains(f.FoundKey))];
        SetState((State with
        {
            Connections = [.. made.Select(source => waitingMade.TryGetValue(source.Id, out KeptConnection? written) ? written
                : new KeptConnection(source.Id, source.Name, source.Kind, source.ConnectionString, source.Mark, source.Tunnel, source.SignIn)).OfType<KeptConnection>()],
            Consoles = consoles.Values.Where(c => c.Connection is { } id && made.Any(m => m.Id == id)).ToDictionary(c => c.Path, c => c.Connection!.Value),
            ManualCommit = [.. consoles.Values.Where(c => c.Manual).Select(c => c.Path)],
            // A console whose connection is still to be found has the one it was left in.
            ConsoleDatabases = State.ConsoleDatabases.Where(c => ConsoleOf(c.Key)?.Connection is null).Take(DatabaseState.MostConsoles)
                .Concat(consoles.Values.Where(c => c is { Connection: not null, Database.Length: > 0 }).Select(c => KeyValuePair.Create(c.Path, c.Database!))).ToDictionary(PathNames.Comparer),
            FoundMarks = MarksOf(settled),
            // What an earlier Passenger kept for several of one name is each one's own from here on.
            FoundSettings = new Dictionary<string, FoundSetting>(State.FoundSettings.Where(m => !settled.Any(f => f.FoundKey == m.Key || f.SharedKey == m.Key))
                .Concat(settled.Where(f => f.Over.Length > 0 || f.Tunnel is not null || f.SignIn is not null || f.NameThere is not null).DistinctBy(f => f.FoundKey)
                    .Select(f => KeyValuePair.Create(f.FoundKey, new FoundSetting(f.Over, f.Tunnel, f.SignIn, f.NameThere is null ? null : f.Name))))),
        }).Clamped());
    }

    /// <summary>The marks of found connections as they stand, those of others kept: none said of one too, where it would take
    /// the mark of another found by its name (<see cref="DatabaseState.MarkOf"/>).</summary>
    private Dictionary<string, DatabaseMark> MarksOf(IReadOnlyList<DatabaseSource> settled)
    {
        Dictionary<string, DatabaseMark> marks = new(State.FoundMarks.Where(m => !settled.Any(f => f.FoundKey == m.Key))
            .Concat(settled.Where(f => f.Mark != DatabaseMark.None).OrderByDescending(f => f.Mark).DistinctBy(f => f.FoundKey).Select(f => KeyValuePair.Create(f.FoundKey, f.Mark))));
        foreach (DatabaseSource unmarked in settled.Where(f => !marks.ContainsKey(f.FoundKey)).ToList())
        {
            if (marks.Any(m => m.Value != DatabaseMark.None && DatabaseState.Shares(m.Key, unmarked)))
            {
                marks[unmarked.FoundKey] = DatabaseMark.None;
            }
        }
        return marks;
    }

    /// <summary>A found connection with its project's folder as its key says it, from the top the folder's state is kept at.</summary>
    private DatabaseSource Placed(DatabaseSource source) =>
        source with { Place = (session?.State?.Top ?? session?.Folder) is { } top ? PathNames.Route(source.Folder, top) : null };

    /// <summary>A found connection with the mark, SSL, tunnel and name kept for it.</summary>
    private DatabaseSource Marked(DatabaseSource unplaced)
    {
        DatabaseSource source = Placed(unplaced);
        FoundSetting? laid = DatabaseState.KeptOf(State.FoundSettings, source);
        return Called(source, laid?.Name) with
        {
            Mark = State.MarkOf(source),
            Over = laid?.Over ?? string.Empty,
            Tunnel = laid?.Tunnel,
            SignIn = laid?.SignIn,
        };
    }

    /// <summary>A found connection by the person's own name for it, or by its files' where that is none or the same.</summary>
    private static DatabaseSource Called(DatabaseSource source, string? name) =>
        name is null || name == source.NameFound ? source with { Name = source.NameFound, NameThere = null } : source with { Name = name, NameThere = source.NameFound };

    /// <summary>Whether the folder's documents are the window's, its connections and the person's marks among them; false for
    /// one keeping none (an agent's own Passenger).</summary>
    public bool KeepsState => kept is not null;

    /// <summary>What the folder keeps of its connections, as the window holds it.</summary>
    internal DatabaseState Holding => State;

    /// <summary>The connections listed and those <paramref name="keeping"/> holds that were made by hand, each with the mark
    /// kept there.</summary>
    internal IReadOnlyList<DatabaseSource> MarkedBy(DatabaseState keeping) => ReferenceEquals(keeping, State) ? Sources
        : [.. keeping.Connections.Select(c => AsMade(c, session?.Folder ?? string.Empty)), .. found.Select(s => s with { Mark = keeping.MarkOf(s) })];

    /// <summary>Marks a connection read-only, production or neither, kept for the folder, found or made by hand.</summary>
    public void SetMark(DatabaseSource source, DatabaseMark mark)
    {
        UiThread.Check();
        if (waitingMade.GetValueOrDefault(source.Id) is { } written)
        {
            waitingMade[source.Id] = written with { Mark = mark };
        }
        int at = made.FindIndex(s => s.Id == source.Id);
        if (at >= 0)
        {
            made[at] = made[at] with { Mark = mark };
        }
        else
        {
            found = [.. found.Select(s => s.Id == source.Id ? s with { Mark = mark } : s)];
        }
        SeeMark(source, mark);
        Keep();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The consoles holding a transaction open.</summary>
    public IReadOnlyList<SqlConsole> OpenTransactions => [.. consoles.Values.Where(c => c.InTransaction)];

    /// <summary>The consoles something runs in whose stop could lose something.</summary>
    public IReadOnlyList<SqlConsole> StopsLosing => [.. consoles.Values.Where(c => c.StopLoses is not null)];

    /// <summary>Whether a connection's consoles hold a transaction open.</summary>
    public bool InTransaction(DatabaseSource source) => consoles.Values.Any(c => c.Connection == source.Id && c.InTransaction);

    /// <summary>Has a console run in manual commit, its statements in a transaction until Commit or Rollback, or commit
    /// each as it runs; refused while its transaction is open.</summary>
    public Words? SetManual(SqlConsole console, bool manual)
    {
        UiThread.Check();
        if (console.Manual == manual)
        {
            return null;
        }
        if (console.InTransaction || console.Running)
        {
            console.Raise();
            return console.Running ? Refusals.SqlRunning : Refusals.TransactionOpen;
        }
        if (manual && console.Connection is { } id && Find(id) is { } source && !source.Engine.HasTransactions)
        {
            console.Raise();
            return Refusals.NoTransactions(source.Engine.Title);
        }
        // Its caller's names say what moved the drop-down, a person's choice or not.
        IdeLog.Write(IdeLog.Ide, $"Database: the console {Path.GetFileName(console.Path)} goes to {(manual ? "manual" : "automatic")} commit, by its drop-down: "
            + string.Join(" < ", new System.Diagnostics.StackTrace(1).GetFrames().Select(f => f.GetMethod()?.Name).Take(24)));
        console.Manual = manual;
        if (!manual)
        {
            LetGo(console, "it went to automatic commit");
        }
        Keep();
        console.Raise();
        return null;
    }

    /// <summary>Commits a console's open transaction, or rolls it back, under a <see cref="Working"/> of its own: true once it
    /// ended as asked (or none was open), false where it failed (its connection let go, the failure said) or could not begin, said.</summary>
    public async Task<bool> EndTransactionAsync(SqlConsole console, bool commit)
    {
        UiThread.Check();
        string action = commit ? AppActions.DatabaseCommit : AppActions.DatabaseRollback;
        if (console.Session is not { InTransaction: true } session)
        {
            return true;
        }
        if (console.Running || work.Begin(action, commit ? DatabaseWords.Committing : DatabaseWords.RollingBack, stoppable: false) is not { } started)
        {
            refuse(console.Running ? Refusals.SqlRunning : work.Busy(action));
            return false;
        }
        using Working working = started;
        console.Run(working);
        Words said;
        bool ended = false;
        try
        {
            int statements = session.Statements;
            int changed = session.Changed;
            await BackgroundWork.Run(() => session.EndAsync(commit, lifetime.Token), lifetime.Token);
            said = (commit ? (Func<double, double, Words>)DatabaseWords.Committed : DatabaseWords.RolledBack)(statements, changed);
            working.Tell(true, said);
            ended = true;
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or IOException or OperationCanceledException or TimeoutException
            or System.Net.Sockets.SocketException)
        {
            said = Failure(error, session.Source);
            IdeErrors.Write($"Database {(commit ? "commit" : "rollback")} failed: {said.English}");
            working.Tell(false, said);
            LetGo(console, "its transaction could not end as asked");
        }
        ForgetCatalogs(session.Source.Id);
        console.Ran(console.Results, said);
        say(said);
        Changed?.Invoke(this, EventArgs.Empty);
        TakeFile();
        return ended;
    }

    /// <summary>Lets go of a console as its tab closes: its connection closed, a transaction left open rolled back.</summary>
    public void Close(SqlConsole console)
    {
        UiThread.Check();
        console.Stop();
        console.ReachesEveryRow = false;
        LetGo(console, "its tab closed");
        console.Raise();
        TakeFile();
    }

    /// <summary>Adds a connection made by hand, kept for the folder, its secrets in the system's store (said where they are
    /// kept for this session alone).</summary>
    public void Add(DatabaseSource source)
    {
        UiThread.Check();
        (DatabaseSource kept, bool lasting) = Kept(source with { FoundWhere = null }, keepsOld: false);
        made.Add(kept);
        found = GiveWay(found);
        SeeMark(kept, kept.Mark);
        Keep();
        ChooseServer(null, kept, GivesSecret(source), agreed: false);
        TellWhereSecretsLast(kept, lasting);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether a connection as given holds a secret typed anew.</summary>
    private static bool GivesSecret(DatabaseSource given) => KeptConnection.Split(given.Kind, given.ConnectionString).Secret.Length > 0;

    /// <summary>Says that a connection's secrets are kept for this session alone, where the system's store refused them or
    /// there is none: after Passenger restarts the connection has none.</summary>
    private void TellWhereSecretsLast(DatabaseSource source, bool lasting)
    {
        if (!lasting)
        {
            Tell((SystemCredentials.Kept ? (Func<Words, Words>)DatabaseWords.SecretsRefused : DatabaseWords.SecretsNoStore)(source.Named));
        }
    }

    /// <summary>Puts <paramref name="replacement"/> in a connection's place; a found one keeps what its files say and takes
    /// only its mark, SSL and tunnel, kept for the folder.</summary>
    public void Replace(DatabaseSource original, DatabaseSource replacement)
    {
        UiThread.Check();
        // The person's own edit stands over what the file changed meanwhile.
        waitingMade.Remove(original.Id);
        waitingFound.Remove(original.FoundKey);
        if (MarkGone(original) != DatabaseMark.None && replacement.Mark != original.Mark && Agents())
        {
            replacement = replacement with { Mark = original.Mark };
        }
        SeeMark(original, replacement.Mark);
        if (original.Found is not null && replacement == original with { Name = replacement.Name })
        {
            // Named anew alone, it opens as it did: what it has open and what was read of it stand.
            found = [.. found.Select(s => s.Id == original.Id ? Called(s, replacement.Name) : s)];
            Keep();
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (original.Found is not null)
        {
            (DatabaseSource given, bool overLasting) = KeptOver(Called(original, replacement.Name) with
            {
                Mark = replacement.Mark, Over = replacement.Over, Tunnel = replacement.Tunnel, TunnelSecret = replacement.TunnelSecret, SignIn = replacement.SignIn,
            });
            found = [.. found.Select(s => s.Id == original.Id ? given : s)];
            ForgetOf(original.Id);
            LetGoOf([original.Id]);
            Keep();
            ChooseServer(original, given, typed: false, replacement.AgreedAnew);
            TellWhereSecretsLast(given, overLasting);
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }
        (DatabaseSource changed, bool lasting) = Kept(replacement with { Id = original.Id, FoundWhere = null }, keepsOld: original.SecretKept);
        int at = made.FindIndex(s => s.Id == original.Id);
        if (at >= 0)
        {
            made[at] = changed;
        }
        else
        {
            found = [.. found.Where(s => s.Id != original.Id)];
            made.Add(changed);
        }
        found = GiveWay(found);
        if (original.ConnectionString != changed.ConnectionString || original.Kind != changed.Kind || original.Tunnel != changed.Tunnel || original.SignIn != changed.SignIn)
        {
            ForgetOf(original.Id);
            LetGoOf([original.Id]);
        }
        Keep();
        ChooseServer(original, changed, GivesSecret(replacement), replacement.AgreedAnew);
        TellWhereSecretsLast(changed, lasting);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Forgets a connection made by hand and its secrets; a found one comes back at the next refresh.</summary>
    public void Remove(DatabaseSource source)
    {
        UiThread.Check();
        waitingMade.Remove(source.Id);
        made.RemoveAll(s => s.Id == source.Id);
        found = [.. found.Where(s => s.Id != source.Id)];
        asked.RemoveAll(s => s.Id == source.Id);
        ForgetOf(source.Id);
        if (source.Found is null)
        {
            SystemCredentials.Forget(CredentialService, source.Account);
            SystemCredentials.Forget(CredentialService, source.TunnelAccount);
            KeepServer(source, null);
        }
        LetGoOf([source.Id]);
        Keep();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A connection as kept: its secret parts, and its tunnel's password or passphrase, put in the system's store
    /// and taken out of it, and whether those given will last past this session. Where <paramref name="keepsOld"/> (an edit),
    /// a part not given again keeps the one stored.</summary>
    private static (DatabaseSource Kept, bool Lasting) Kept(DatabaseSource source, bool keepsOld)
    {
        (string rest, string secret) = KeptConnection.Split(source.Kind, source.ConnectionString);
        bool lasting = KeepSecret(source.Account, secret, keepsOld) & KeepTunnelSecret(source, keepsOld);
        return (source with { ConnectionString = rest, SecretKept = true, TunnelSecret = null, AgreedAnew = false, Place = null, Apart = null }, lasting);
    }

    /// <summary>A found connection's own settings as kept: the secret parts of its SSL and its tunnel's password or
    /// passphrase put in the system's store, each not given again keeping the one stored, and whether those given last.</summary>
    private static (DatabaseSource Kept, bool Lasting) KeptOver(DatabaseSource source)
    {
        (string rest, string secret) = source.Over.Length > 0 ? KeptConnection.Split(source.Kind, source.Over) : (string.Empty, string.Empty);
        bool lasting = KeepSecret(source.OverAccount, rest.Length > 0 ? secret : null, keepsOld: rest.Length > 0) & KeepTunnelSecret(source, keepsOld: true);
        return (source with { Over = rest, TunnelSecret = null, Apart = null }, lasting);
    }

    /// <summary>Stores secret parts under an account, laid over those stored where <paramref name="keepsOld"/>; none given
    /// and none kept forgets them. False where those given are kept for this session alone.</summary>
    private static bool KeepSecret(string account, string? secret, bool keepsOld)
    {
        string? old = keepsOld ? SystemCredentials.Read(CredentialService, account) : null;
        if (secret is { Length: > 0 })
        {
            return SystemCredentials.Store(CredentialService, account, Over(old, secret)) && SystemCredentials.Kept;
        }
        if (!keepsOld)
        {
            SystemCredentials.Forget(CredentialService, account);
        }
        return true;
    }

    /// <summary>Secret parts laid over those stored.</summary>
    private static string Over(string? stored, string given)
    {
        DbConnectionStringBuilder merged = new() { ConnectionString = stored ?? string.Empty };
        DbConnectionStringBuilder laid = new() { ConnectionString = given };
        foreach (string key in laid.Keys)
        {
            merged[key] = laid[key];
        }
        return merged.ConnectionString;
    }

    /// <summary>A connection as its dialog gives it, whole for one check before it is kept: each secret given again in place
    /// of the one stored, the rest as stored, and an id of its own, so the check opens nothing another's work holds.</summary>
    internal static DatabaseSource AsGiven(DatabaseSource source) => source with
    {
        Id = Guid.NewGuid(),
        ConnectionString = DatabaseKinds.LaidOver(source.Kind, source.SecretKept ? WithStored(source.Kind, source.ConnectionString, source.Account) : source.ConnectionString,
            source.Over.Length > 0 ? WithStored(source.Kind, source.Over, source.OverAccount) : string.Empty),
        SecretKept = false,
        Over = string.Empty,
        FoundWhere = source.SignIn is null ? source.FoundWhere : null,
        TunnelSecret = source.Tunnel is null ? null : source.TunnelSecret ?? SystemCredentials.Read(CredentialService, source.TunnelAccount),
    };

    /// <summary>A connection's string with the secrets stored under an account put back, those it gives itself standing.</summary>
    private static string WithStored(DatabaseKind kind, string given, string account)
    {
        (string rest, string secret) = KeptConnection.Split(kind, given);
        string all = Over(SystemCredentials.Read(CredentialService, account), secret);
        DatabaseClient.MarkSecrets(all);
        return KeptConnection.Joined(kind, rest, all);
    }

    /// <summary>Stores a tunnel's password or passphrase given, or forgets it; false where it is kept for this session alone.</summary>
    private static bool KeepTunnelSecret(DatabaseSource source, bool keepsOld)
    {
        if (source is { Tunnel: not null, TunnelSecret.Length: > 0 })
        {
            return SystemCredentials.Store(CredentialService, source.TunnelAccount, source.TunnelSecret) && SystemCredentials.Kept;
        }
        if (source.Tunnel is null || !keepsOld)
        {
            SystemCredentials.Forget(CredentialService, source.TunnelAccount);
        }
        return true;
    }

    /// <summary>Forgets that a connection was opened, so its explorer reads it again when next opened.</summary>
    public void Disconnect(DatabaseSource source)
    {
        UiThread.Check();
        ForgetOf(source.Id);
        LetGoOf([source.Id]);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether a failure is one a database's opening or reading gives, said to the person in its place.</summary>
    internal static bool Fails(Exception error) => error is DbException or IOException or UnauthorizedAccessException or JsonException or ArgumentException
        or InvalidOperationException or FormatException or OverflowException or TimeoutException or System.Net.Sockets.SocketException;

    /// <summary>What a failure says to the person: its words where it carries them (a refusal) or where an in-process
    /// database's lock refused it (<see cref="DatabaseReach.Refused"/>), else the database's or the system's own message, the
    /// connection's secrets masked.</summary>
    internal static Words Failure(Exception error, DatabaseSource? source) => RefusedException.Of(error) is { IsVerbatim: false } worded ? worded
        : DatabaseReach.Refused(error, source) ?? Words.Verbatim(ContainerSecrets.InSaid(error.Message, known: source is null ? [] : [source.ConnectionString]));

    /// <summary>Says what an action the person asked came to.</summary>
    public void Tell(Words said)
    {
        UiThread.Check();
        Said = said;
        say(said);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Says why what the person asked was refused.</summary>
    public void Refuse(Words why)
    {
        UiThread.Check();
        Said = why;
        refuse(why);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The import and the export under way, each a work of its own beside the explorer's reads.</summary>
    private IEnumerable<Working> Moving => new[] { work.Of(AppActions.DatabaseImport), work.Of(AppActions.DatabaseExport) }.OfType<Working>();

    /// <summary>Whether there is a database operation for Stop Database Operation to end.</summary>
    public bool CanCancel => Busy || Moving.Any();

    /// <summary>Stop Database Operation: the explorer's read, an import and an export ended.</summary>
    public void CancelOperation()
    {
        UiThread.Check();
        running?.Cancel();
        foreach (Working moving in Moving.ToList())
        {
            moving.Cancel();
        }
    }

    /// <summary>Finds the folder's connections again, in its settings, run environments and running services, opening none.</summary>
    public Task RefreshAsync() => RunAsync(AppActions.DatabaseRefresh, DatabaseWords.FindingConnections, async cancel =>
    {
        if (session is not null)
        {
            await FindAsync(session, quiet: false, cancel);
        }
        return true;
    }) ?? Task.CompletedTask;

    /// <summary>The quiet finding under way (<see cref="Follow"/>); whether a finding reads the folder's files now, and whether
    /// they changed again while it read.</summary>
    private Task following = Task.CompletedTask;
    private bool finding;
    private bool followAgain;

    /// <summary>What the explorer last said of the connections found, which a quiet finding says anew only while it shows.</summary>
    private Words? foundSaid;

    /// <summary>Finds the folder's connections again quietly as files they are read from changed: under no <see cref="Working"/>,
    /// so nothing the person asks meanwhile is refused; a change while a finding reads finds them once more after it. False
    /// where they were never found and no finding reads, which the first finding reads anyway.</summary>
    public bool Follow()
    {
        UiThread.Check();
        if (finding)
        {
            followAgain = true;
            return true;
        }
        if (session is not { } reading || !Discovered)
        {
            return false;
        }
        following = FollowAsync(reading, lifetime.Token);
        IdeErrors.Observe(following);
        return true;
    }

    private async Task FollowAsync(ProjectSession reading, CancellationToken cancel)
    {
        try
        {
            await FindAsync(reading, quiet: true, cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // The folder closed or another took its place, which finds its own.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException
            or FormatException or DbException or TimeoutException)
        {
            IdeErrors.Write($"Database: the folder's connections were not found again as its files changed: {ContainerSecrets.InSaid(error.Message)}");
        }
    }

    /// <summary>Reads the folder's connections and takes them in: one listed before keeps its id, by its name, kind and string,
    /// else by where it was found (<see cref="DatabaseSource.FoundKey"/>), so its consoles and tabs follow it written anew, as
    /// opened anew, one something works on as it was until that ends. A <paramref name="quiet"/> finding leaves what was read
    /// of each connection it kept as it was (<see cref="CatalogOf"/>) and says only what a finding said before.</summary>
    private async Task FindAsync(ProjectSession reading, bool quiet, CancellationToken cancel)
    {
        finding = true;
        followAgain = false;
        // The folder's database files listed now keep their kinds while their engines hold them unread.
        Dictionary<string, DatabaseKind> known = new(PathNames.Comparer);
        foreach (DatabaseSource file in found.Where(s => s.IsFolderFile))
        {
            known.TryAdd(file.FileOpened!, file.Kind);
        }
        IReadOnlyList<DatabaseSource> read;
        try
        {
            read = await DatabaseDiscovery.ReadAsync(reading, known, cancel);
        }
        finally
        {
            finding = false;
        }
        cancel.ThrowIfCancellationRequested();
        if (session != reading)
        {
            return;
        }
        IReadOnlyList<DatabaseSource> listed = found;
        List<DatabaseSource> before = [.. found];
        DatabaseSource[] fresh = [.. read.Where(s => !made.Any(m => m.Opens(s))).Select(Placed)];
        Guid?[] kept = new Guid?[fresh.Length];
        for (int at = 0; at < fresh.Length; at++)
        {
            if (before.Where(old => old.NameFound == fresh[at].NameFound && old.Kind == fresh[at].Kind && old.ConnectionString == fresh[at].ConnectionString)
                .MaxBy(old => old.FoundKey == fresh[at].FoundKey) is { } same)
            {
                kept[at] = same.Id;
                before.Remove(same);
            }
        }
        HashSet<Guid> moved = [];
        heldBack.Clear();
        for (int at = 0; at < fresh.Length; at++)
        {
            if (kept[at] is null && fresh[at].Found is not null && before.FirstOrDefault(old => old.FoundKey == fresh[at].FoundKey) is { } written)
            {
                kept[at] = written.Id;
                (Holds(written) ? heldBack : moved).Add(written.Id);
                before.Remove(written);
            }
        }
        DatabaseSource[] unlisted = [.. before.Where(old => Holds(old) && !asked.Any(a => a.Id == old.Id))];
        heldBack.UnionWith(unlisted.Select(u => u.Id));
        DatabaseSource[] taken = [.. fresh.Select((s, at) => kept[at] is { } id ? s with { Id = id } : s).Select(s =>
            heldBack.Contains(s.Id) || waitingFound.Contains(s.FoundKey) ? listed.FirstOrDefault(old => old.Id == s.Id) ?? Marked(s) : Marked(s)), .. unlisted];
        // A database file of the folder found again gives way to the connection asked for it, never the other way.
        found = GiveWay([.. taken, .. asked.Select(Marked).Where(a => !made.Concat(taken.Where(t => !t.IsFolderFile)).Any(s => s.Opens(a)))]);
        RestoreConsoles();
        SeeMarks();
        IdeErrors.Observe(JudgeAsync());
        connected.RemoveWhere(id => moved.Contains(id) || Find(id) is null);
        LetGoOf([.. moved, .. listed.Select(old => old.Id).Where(id => Find(id) is null)]);
        if (quiet)
        {
            foreach ((Guid Id, string Through) gone in catalogs.Keys.Where(k => moved.Contains(k.Id) || Find(k.Id) is null).ToList())
            {
                catalogs.Remove(gone);
            }
            foreach (Guid gone in databaseLists.Keys.Where(id => moved.Contains(id) || Find(id) is null).ToList())
            {
                databaseLists.Remove(gone);
            }
        }
        else
        {
            catalogs.Clear();
            databaseLists.Clear();
        }
        Discovered = true;
        Words now = Sources.Count == 0 ? DatabaseWords.NoConnectionsFound : DatabaseWords.ConnectionsFound(Sources.Count);
        if (!quiet || running is null && Said == foundSaid)
        {
            Said = now;
        }
        foundSaid = now;
        if (quiet)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        if (followAgain)
        {
            Follow();
        }
    }

    /// <summary>The connection reaching a database: one listed with its kind and connection string, else <paramref name="wanted"/>
    /// listed with those found, kept until the folder's end where <paramref name="lasting"/> (a running service's goes with
    /// its run at the next refresh), the folder's own connection to its file giving way (<see cref="GiveWay"/>), even one
    /// listed with the same connection string. One a tunnel leads elsewhere is another database (<see cref="DatabaseSource.Opens"/>).</summary>
    public DatabaseSource Use(DatabaseSource wanted, bool lasting)
    {
        UiThread.Check();
        DatabaseSource added = Marked(wanted);
        if (Sources.FirstOrDefault(s => (s.Opens(wanted) || s.Opens(added) && s.FoundKey == added.FoundKey) && (wanted.IsFolderFile || !s.IsFolderFile)) is { } listed)
        {
            return listed;
        }
        if (lasting)
        {
            asked.Add(wanted);
        }
        found = GiveWay([.. found, added]);
        Changed?.Invoke(this, EventArgs.Empty);
        return Find(added.Id) ?? added;
    }

    /// <summary>The connection reaching the database a running program's command ran on, as its connection told it: one at
    /// its host and port (SQLite's at its file), else the one found for the program's project <paramref name="folder"/> that
    /// opens a database of that name (a container's program names its server as only the containers reach it); null with none.
    /// A database file of the folder is none, giving way to one named for the program (<see cref="GiveWay"/>), nor is one its
    /// tunnel leads to another machine than the program ran on.</summary>
    public DatabaseSource? Reaching(DatabaseKind kind, string source, string database, string? folder)
    {
        UiThread.Check();
        DatabaseSource[] kin = [.. Sources.Where(s => s.Kind == kind && !s.IsFolderFile && !s.LedAway)];
        if (kind.Engine.IsFile)
        {
            return kin.FirstOrDefault(s => PathNames.Same(kind.Engine.FileOf(s.ConnectionString), source));
        }
        DatabaseSource[] there = [.. kin.Where(s => kind.Engine.IsAt(s.ConnectionString, source))];
        return there.FirstOrDefault(s => s.Database.Length == 0 || s.Database.Equals(database, StringComparison.OrdinalIgnoreCase))
            ?? there.FirstOrDefault()
            ?? (folder is null ? null : kin.Where(s => s.Found is not null && PathNames.Same(s.Folder, folder) && s.Database.Equals(database, StringComparison.OrdinalIgnoreCase))
                .ToArray() is [var only] ? only : null);
    }

    /// <summary>Ends once the operation under way has, and a quiet finding of the connections (<see cref="Follow"/>), at once with none.</summary>
    public Task Idle => (under is { IsCompleted: false } pending ? pending : null, following.IsCompleted ? null : following) switch
    {
        (null, null) => Task.CompletedTask,
        ({ } operation, null) => operation,
        (null, { } quietly) => quietly,
        ({ } operation, { } quietly) => Task.WhenAll(operation, quietly),
    };

    /// <summary>Reads what the explorer shows under a connection, a database or a table, opening the connection as the person
    /// asked; null where it failed or was stopped, said in <see cref="Said"/>.</summary>
    public async Task<T?> ReadAsync<T>(DatabaseSource source, Words stage, Func<CancellationToken, Task<T>> read)
        where T : class
    {
        T? result = null;
        await (RunAsync(AppActions.DatabaseConnect, stage, async cancel =>
        {
            await OpeningAsync(source);
            result = await BackgroundWork.Run(() => read(cancel), cancel);
            cancel.ThrowIfCancellationRequested();
            Said = connected.Add(source.Id) && CloudSignIns.Unverified(source) ? Words.Joined(" ", DatabaseWords.ConnectionRead(source.Named), DatabaseWords.ServerUnverified)
                : DatabaseWords.ConnectionRead(source.Named);
            return true;
        }, source) ?? Task.CompletedTask);
        return result;
    }

    /// <summary>What a diagram's places are kept by: its connection's history key, its database and its schema.</summary>
    public static string DiagramKey(DatabaseSource source, string database, string schema) => $"{source.HistoryKey}|{database}|{schema}";

    /// <summary>Where the person left a diagram's boxes, by table.</summary>
    public IReadOnlyDictionary<string, (double X, double Y)> DiagramPlaces(DatabaseSource source, string database, string schema) =>
        DatabaseState.KeptOf(State.Diagrams, source, $"|{database}|{schema}") is { } spots ? spots.ToDictionary(s => s.Key, s => (s.Value.X, s.Value.Y)) : new Dictionary<string, (double X, double Y)>();

    /// <summary>Keeps where the person left a diagram's boxes, none forgetting the diagram's.</summary>
    public void KeepDiagramPlaces(string key, IReadOnlyDictionary<string, (double X, double Y)> places)
    {
        UiThread.Check();
        Dictionary<string, Dictionary<string, DiagramSpot>> diagrams = new(State.Diagrams);
        if (places.Count == 0)
        {
            diagrams.Remove(key);
        }
        else
        {
            diagrams[key] = places.ToDictionary(p => p.Key, p => new DiagramSpot(p.Value.X, p.Value.Y));
        }
        SetState((State with { Diagrams = diagrams }).Clamped());
    }

    /// <summary>Reads two schemas, the source's and the target's, and what makes the target as the source is: none where
    /// they hold the same; null where a read failed or was stopped, said in <see cref="Said"/>.</summary>
    public async Task<IReadOnlyList<SchemaDifference>?> CompareAsync(DatabaseSource source, string sourceSchema, DatabaseSource target, string targetSchema)
    {
        IReadOnlyList<SchemaDifference>? found = null;
        await (RunAsync(AppActions.DatabaseCompare, DatabaseWords.Comparing(source.Named, target.Named), async cancel =>
        {
            await OpeningAsync(source);
            await OpeningAsync(target);
            SchemaShape from = await BackgroundWork.Run(() => SchemaReads.ReadAsync(source, sourceSchema, cancel), cancel);
            SchemaShape to = await BackgroundWork.Run(() => SchemaReads.ReadAsync(target, targetSchema, cancel), cancel);
            cancel.ThrowIfCancellationRequested();
            connected.Add(source.Id);
            connected.Add(target.Id);
            found = SchemaCompare.Differences(from, to);
            Said = found.Count == 0 ? DatabaseWords.SchemasSame(Named(target, targetSchema), Named(source, sourceSchema))
                : DatabaseWords.SchemaDifferences(found.Count, Named(source, sourceSchema), target.Named, Named(target, targetSchema));
            return true;
        }, source) ?? Task.CompletedTask);
        return found;

        static Words Named(DatabaseSource connection, string schema) => schema.Length > 0 && schema != connection.Database
            ? DatabaseWords.SchemaNamedOf(ContainerSecrets.InSaid(connection.Database), schema, connection.Named) : DatabaseWords.SchemaOf(ContainerSecrets.InSaid(connection.Database), connection.Named);
    }

    /// <summary>Runs one read at a time under a <see cref="Working"/>, saying what it came to; null where another runs.</summary>
    private Task? RunAsync(string action, Words stage, Func<CancellationToken, Task<bool>> run, DatabaseSource? source = null)
    {
        UiThread.Check();
        if (Busy || work.Begin(action, stage) is not { } started)
        {
            return null;
        }
        return under = RunAsync(started, run, source);
    }

    private async Task RunAsync(Working started, Func<CancellationToken, Task<bool>> run, DatabaseSource? source)
    {
        running = started;
        using Working working = started;
        using IDisposable signingIn = AllowEntra(working);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(working.Stopping, lifetime.Token);
        // A DuckDB connection's first open may download its engine, whose stages the work says.
        using IDisposable telling = DuckDbNative.Tell(stage => UiThread.Post(() =>
        {
            if (running == working)
            {
                working.Say(stage);
            }
        }));
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            await run(stop.Token);
            working.Tell(true, Said);
        }
        catch (OperationCanceledException)
        {
            Said = DatabaseWords.OperationStopped;
            working.Tell(false, Said);
        }
        catch (DbException) when (stop.IsCancellationRequested)
        {
            Said = DatabaseWords.OperationStopped;
            working.Tell(false, Said);
        }
        catch (Exception error) when (Fails(error))
        {
            Said = Failure(error, source);
            IdeErrors.Write($"Database operation failed: {Said.English}");
            working.Tell(false, Said);
        }
        finally
        {
            running = null;
            say(Said);
            Changed?.Invoke(this, EventArgs.Empty);
            TakeFile();
        }
    }
}
