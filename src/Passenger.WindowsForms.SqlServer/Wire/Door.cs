using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Passenger.WindowsForms.SqlServer.Language;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Wire;

/// <summary>Where the app's own client comes in: a socket's file, which both of Microsoft's clients open as a named pipe, in a folder only this
/// person can enter, and a word every connection brings besides. There is no port, and so nobody else to reach one.</summary>
internal sealed class Door
{
    private const string Prefix = "passenger-sql-", File = "sql", Making = "new";

    /// <summary>A connection's thread has room for a statement nested as deep as SQL Server takes one.</summary>
    private const int Stack = 16 * 1024 * 1024;

    private readonly Lock changing = new();
    private readonly Dictionary<string, (Instance Instance, string? Name, string? File)> asked = new(StringComparer.Ordinal);
    private readonly byte[] word = Encoding.Unicode.GetBytes(Convert.ToHexString(RandomNumberGenerator.GetBytes(24)));
    private readonly HashSet<string> opened = new(StringComparer.Ordinal);
    private readonly string folder;

    /// <param name="within">A folder whose path has no capitals, as the clients make every letter of a server's name small.</param>
    public Door(string within)
    {
        Sweep(within);
        folder = Path.Combine(within, Prefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)));
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }
        Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Socket listens = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        // Under its own name only once it answers, so that nobody sweeping takes it for one left behind.
        listens.Bind(new UnixDomainSocketEndPoint(Path.Combine(folder, Making)));
        listens.Listen();
        System.IO.File.Move(Path.Combine(folder, Making), Path.Combine(folder, File));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Close();
        new Thread(() => Listen(listens)) { IsBackground = true, Name = "SQL Server" }.Start();
    }

    /// <summary>The door of this process, opened as the first connection asks for it.</summary>
    public static Lazy<Door> Own { get; } = new(() => new Door(Within()));

    private static string Within()
    {
        string? own = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        return own is { Length: > 1 and < 60 } && Path.IsPathRooted(own) && own == own.ToLowerInvariant() && !own.Contains('\\', StringComparison.Ordinal) && Directory.Exists(own) ? own : "/tmp";
    }

    /// <summary>What names this door to a client as its server.</summary>
    public string Server => $@"np:\\.\pipe\{Path.Combine(folder, File).Replace('/', '\\')}";

    public string Word => Encoding.Unicode.GetString(word);

    /// <summary>The name a connection to a database goes by here: the same for the same, so that a client pools them.</summary>
    public string Ask(Instance instance, string? name, string? file)
    {
        lock (changing)
        {
            foreach ((string known, (Instance, string?, string?) wanted) in asked)
            {
                if (wanted == (instance, name, file))
                {
                    return known;
                }
            }
            string made = $"app{asked.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
            asked[made] = (instance, name, file);
            return made;
        }
    }

    /// <summary>The database a login is for; null where its word isn't this door's.</summary>
    public (Instance Instance, string? Name, string? File)? LetIn(string user, ReadOnlySpan<byte> with)
    {
        if (!CryptographicOperations.FixedTimeEquals(with, word))
        {
            return null;
        }
        lock (changing)
        {
            return asked.TryGetValue(user, out (Instance, string?, string?) wanted) ? wanted : null;
        }
    }

    /// <summary>Notes a database an app has opened, for its end.</summary>
    public void Open(Database database)
    {
        lock (changing)
        {
            opened.Add(database.File);
        }
    }

    /// <summary>The app ends, its pooled connections with it: what they saved is put into each database's own file.</summary>
    private void Close()
    {
        lock (changing)
        {
            foreach (string file in opened.Where(System.IO.File.Exists))
            {
                try
                {
                    using Sqlite store = new(file);
                    Session.Settle(store);
                }
                catch (SqliteFault)
                {
                    // It stays in the file beside it, where the next start finds it.
                }
            }
        }
        Clear(folder);
    }

    private void Listen(Socket listens)
    {
        const int HalfAnHour = 30 * 60 * 1_000_000;
        while (true)
        {
            while (!listens.Poll(HalfAnHour, SelectMode.SelectRead))
            {
                Freshen();
            }
            Socket client = listens.Accept();
            new Thread(() => new Talk(this, client).Run(), Stack) { IsBackground = true, Name = "SQL Server connection" }.Start();
        }
    }

    /// <summary>Has the door look used: the system takes out of its temporary folder what nobody has touched for some days, and an app may be
    /// open for longer.</summary>
    internal void Freshen()
    {
        try
        {
            System.IO.File.SetLastWriteTimeUtc(Path.Combine(folder, File), DateTime.UtcNow);
            Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Gone already, and nothing to keep.
        }
    }

    /// <summary>Removes what apps that were killed have left: a socket nobody answers at. Another person's folder can't be looked into, and
    /// stays.</summary>
    private static void Sweep(string within)
    {
        foreach (string left in Directory.EnumerateDirectories(within, Prefix + "*"))
        {
            string socket = Path.Combine(left, File);
            if (!System.IO.File.Exists(socket))
            {
                continue;
            }
            try
            {
                using Socket knocks = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                knocks.Connect(new UnixDomainSocketEndPoint(socket));
            }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionRefused)
            {
                Clear(left);
            }
            catch (SocketException)
            {
                // Another's, or gone just now.
            }
        }
    }

    private static void Clear(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Swept at a later start.
        }
    }
}
