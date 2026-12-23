using Passenger.App.Database;

namespace Passenger.Tests;

/// <summary>What changes where a connection's login goes, or how it is guarded on its way, by each driver's own options.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class LoginServersTests
{
    private const string Postgres = "Host=db.example.com;Username=ann;Database=shop;SSL Mode=VerifyFull;Root Certificate=/certs/shop.pem";
    private const string SqlServer = "Data Source=db.example.com;Initial Catalog=shop;User ID=ann";
    private const string MySql = "Server=db.example.com;User ID=ann;Database=shop;SSL Mode=Required";
    private const string Mongo = "Uri=\"mongodb://ann@one.example.com,two.example.com/shop?tls=true&authSource=admin\"";
    private const string Redis = "Configuration=\"cache.example.com:6380,ssl=true,user=ann\"";

    [Fact]
    public void A_login_goes_on_unasked_only_to_its_server_as_its_user_guarded_no_less() => Cases.Each(
        ((DatabaseKind Kind, string Saved, string Now, bool Unasked)[])
        [
            (DatabaseKind.Postgres, Postgres, Postgres.Replace("db.", "DB.", StringComparison.Ordinal), true),
            (DatabaseKind.Postgres, Postgres, Postgres + ";Port=5432", true),
            (DatabaseKind.Postgres, Postgres, Postgres.Replace("Database=shop", "Database=stock", StringComparison.Ordinal), true),
            (DatabaseKind.Postgres, Postgres, Postgres + ";Timeout=5;Command Timeout=9;Application Name=theirs;Maximum Pool Size=3;Keepalive=5", true),
            (DatabaseKind.Postgres, Postgres, Postgres + ";Port=5433", false),
            (DatabaseKind.Postgres, Postgres, Postgres.Replace("db.example.com", "db.example.com,evil.example.com", StringComparison.Ordinal), false),
            (DatabaseKind.Postgres, Postgres, Postgres.Replace("ann", "bob", StringComparison.Ordinal), false),
            (DatabaseKind.Postgres, Postgres, Postgres.Replace("VerifyFull", "VerifyCA", StringComparison.Ordinal), false),
            (DatabaseKind.Postgres, Postgres, Postgres.Replace("VerifyFull", "Prefer", StringComparison.Ordinal), false),
            (DatabaseKind.Postgres, Postgres, Postgres.Replace("shop.pem", "theirs.pem", StringComparison.Ordinal), false),
            (DatabaseKind.Postgres, Postgres.Replace("VerifyFull", "Require", StringComparison.Ordinal), Postgres, true),
            (DatabaseKind.Postgres, "Host=db.example.com;Username=ann", Postgres, true),
            (DatabaseKind.Postgres, Postgres, Postgres + ";Passfile=/theirs/pgpass", false),
            (DatabaseKind.Postgres, Postgres, Postgres + ";Kerberos Service Name=theirs", false),
            (DatabaseKind.SqlServer, SqlServer, SqlServer.Replace("db.example.com", "tcp:DB.example.com,1433", StringComparison.Ordinal), true),
            (DatabaseKind.SqlServer, SqlServer, SqlServer + ";Encrypt=True;Connect Timeout=5", true),
            (DatabaseKind.SqlServer, SqlServer, SqlServer + ";Encrypt=False", false),
            (DatabaseKind.SqlServer, SqlServer, SqlServer + ";Trust Server Certificate=True", false),
            (DatabaseKind.SqlServer, SqlServer, SqlServer + ";Host Name In Certificate=theirs.example.com", false),
            (DatabaseKind.SqlServer, SqlServer, SqlServer + ";Failover Partner=theirs.example.com", false),
            (DatabaseKind.SqlServer, SqlServer, "Data Source=db.example.com;Initial Catalog=shop;Integrated Security=True", false),
            (DatabaseKind.MySql, MySql, MySql + ";Connection Timeout=5", true),
            (DatabaseKind.MySql, MySql, MySql + ";Allow Public Key Retrieval=True", false),
            (DatabaseKind.MySql, MySql, MySql.Replace("Required", "Preferred", StringComparison.Ordinal), false),
            (DatabaseKind.MySql, MySql, MySql + ";SSL Cert=/theirs/client.pem", false),
            (DatabaseKind.MongoDb, Mongo, Mongo + ";Database=stock", true),
            (DatabaseKind.MongoDb, Mongo, Mongo.Replace("two.example.com", "evil.example.com", StringComparison.Ordinal), false),
            (DatabaseKind.MongoDb, Mongo, Mongo.Replace("tls=true", "tls=false", StringComparison.Ordinal), false),
            (DatabaseKind.MongoDb, Mongo, Mongo.Replace("tls=true", "tls=true&proxyHost=evil.example.com", StringComparison.Ordinal), false),
            (DatabaseKind.MongoDb, Mongo, Mongo.Replace("mongodb:", "mongodb+srv:", StringComparison.Ordinal).Replace(",two.example.com", string.Empty, StringComparison.Ordinal), false),
            (DatabaseKind.MongoDb, Mongo, Mongo.Replace("authSource=admin", "authSource=theirs", StringComparison.Ordinal), false),
            (DatabaseKind.MongoDb, Mongo, Mongo.Replace("tls=true", "tls=true&authMechanism=PLAIN", StringComparison.Ordinal), false),
            (DatabaseKind.Redis, Redis, Redis + ";Database=2", true),
            (DatabaseKind.Redis, Redis, Redis.Replace("6380,", "6380,evil.example.com:6380,", StringComparison.Ordinal), false),
            (DatabaseKind.Redis, Redis, Redis.Replace("ssl=true", "ssl=false", StringComparison.Ordinal), false),
            (DatabaseKind.Cassandra, "Contact Points=\"one,two\";Username=ann", "Contact Points=\"one,evil\";Username=ann", false),
            (DatabaseKind.ClickHouse, "Host=db;Username=ann;Protocol=https", "Host=db;Username=ann;Protocol=http", false),
            (DatabaseKind.ClickHouse, "Host=db;Username=ann", "Host=db;Server=evil;Username=ann", false),
            (DatabaseKind.Snowflake, "account=ours;user=ann;db=shop", "account=ours;user=ann;db=stock", true),
            (DatabaseKind.Snowflake, "account=ours;user=ann;db=shop", "account=ours;user=ann;db=shop;host=evil.example.com", false),
            (DatabaseKind.Snowflake, "account=ours;user=ann;db=shop", "account=ours;user=ann;db=shop;authenticator=externalbrowser", false),
            (DatabaseKind.Snowflake, "account=ours;user=ann;db=shop", "account=ours;user=ann;db=shop;token=theirs", false),
            (DatabaseKind.CosmosDb, "AccountEndpoint=https://ours.example.com/", "AccountEndpoint=https://ours.example.com/;DisableServerCertificateValidation=True", false),
        ],
        row => Assert.Equal(row.Unasked, LoginServers.Of(row.Kind, row.Saved).Holds(LoginServers.Of(row.Kind, row.Now))));

    [Fact]
    public void A_tunnel_and_the_kind_of_database_are_part_of_where_a_login_goes()
    {
        SshTunnel tunnel = new("bastion", 22, "ann");
        LoginServer saved = LoginServers.Of(DatabaseKind.Postgres, Postgres, tunnel);
        Assert.True(saved.Holds(LoginServers.Of(DatabaseKind.Postgres, Postgres, tunnel with { HostKeys = [new TrustedHostKey("bastion", 22, "SHA256:once")] })), "A host key trusted since changed where the login goes");
        Cases.Each(((string What, DatabaseKind Kind, SshTunnel? Tunnel)[])
        [
            ("no tunnel", DatabaseKind.Postgres, null),
            ("its host", DatabaseKind.Postgres, tunnel with { Host = "evil" }),
            ("its port", DatabaseKind.Postgres, tunnel with { Port = 2222 }),
            ("its user", DatabaseKind.Postgres, tunnel with { User = "bob" }),
            ("its key", DatabaseKind.Postgres, tunnel with { KeyFile = "/theirs/id" }),
            ("the kind", DatabaseKind.Redshift, tunnel),
        ],
        row => Assert.False(saved.Holds(LoginServers.Of(row.Kind, Postgres, row.Tunnel)), $"A login went on unasked with {row.What} changed"),
        row => row.What);
    }

    /// <summary>Which servers are given a login the connection keeps nothing of, in the person's name.</summary>
    [Fact]
    public void Another_machine_is_lent_the_persons_own_login_where_its_driver_or_system_gives_one() => Cases.Each(
        ((DatabaseKind Kind, string Connection, bool Lends)[])
        [
            (DatabaseKind.SqlServer, SqlServer, false),
            (DatabaseKind.SqlServer, "Data Source=db;Integrated Security=True", true),
            (DatabaseKind.SqlServer, "Data Source=db;Authentication=Active Directory Default", true),
            (DatabaseKind.Postgres, "Host=db", true),
            (DatabaseKind.MySql, "Server=db", true),
            (DatabaseKind.Postgres, "Host=localhost", false),
            (DatabaseKind.Postgres, "Host=127.0.0.1:5433,[::1]", false),
            (DatabaseKind.Postgres, "Host=/var/run/postgresql", OperatingSystem.IsWindows()),
            (DatabaseKind.MySql, "Server=LOCALHOST", false),
            (DatabaseKind.SqlServer, """Data Source=.\dev;Integrated Security=True""", false),
            (DatabaseKind.SqlServer, """Data Source=(localdb)\MSSQLLocalDB;Integrated Security=True""", false),
            (DatabaseKind.SqlServer, """Data Source=(local);Integrated Security=True;AttachDbFilename=\\evil.example.com\share\shop.mdf""", true),
            (DatabaseKind.SqlServer, """Data Source=np:\\evil.example.com\pipe\localhost;Integrated Security=True""", true),
            (DatabaseKind.SqlServer, "Data Source=localhost;Failover Partner=db;Integrated Security=True", true),
            (DatabaseKind.Postgres, "Host=localhost,db", true),
            (DatabaseKind.Postgres, "Host=localhost.example.com", true),
            (DatabaseKind.Postgres, "Host=0.0.0.0", true),
            (DatabaseKind.Postgres, $"Host={Environment.MachineName}", true),
            (DatabaseKind.Postgres, "Host=//evil.example.com/share", true),
            (DatabaseKind.MySql, "Server=localhost;Server Redirection Mode=Required", true),
            (DatabaseKind.MongoDb, "Uri=\"mongodb://localhost/?authMechanism=MONGODB-AWS&proxyHost=evil.example.com\"", true),
            (DatabaseKind.MongoDb, "Uri=\"mongodb://db/?authMechanism=MONGODB-AWS\"", true),
            (DatabaseKind.MongoDb, "Uri=mongodb://db", false),
            (DatabaseKind.DynamoDb, "ServiceURL=http://evil.example.com;Region=us-east-1", true),
            (DatabaseKind.DynamoDb, "ServiceURL=http://localhost:8000;AccessKey=local", false),
            (DatabaseKind.Snowflake, "account=ours;authenticator=externalbrowser", true),
            (DatabaseKind.Redis, "Host=db", false),
            (DatabaseKind.Sqlite, "Data Source=shop.db", false),
            (DatabaseKind.Sqlite, """Data Source=\\evil.example.com\share\shop.db""", true),
            (DatabaseKind.DuckDb, "Data Source=//evil.example.com/share/shop.db", true),
            (DatabaseKind.Redis, """Host=db;Certificate=\\evil.example.com\share\shop.pem""", true),
        ],
        row => Assert.Equal(row.Lends, LoginServers.Lends(row.Kind, row.Connection)));

    [Fact]
    public void A_tunnel_from_this_machine_lends_the_persons_own_login() =>
        Assert.True(LoginServers.Lends(DatabaseKind.Postgres, "Host=localhost", new SshTunnel("bastion", 22, "ann")));
}
