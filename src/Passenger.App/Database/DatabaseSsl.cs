using System.Data.Common;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NzSslMode = JustyBase.NetezzaDriver.SslMode;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>How a connection holds its server to SSL: as its driver does, not at all, required but not verified, or
/// verified against a certificate (its authority's, or for SQL Server the server's own), with the host name too.</summary>
public enum SslChoice
{
    Driver,
    Off,
    Required,
    VerifyAuthority,
    VerifyHost,
}

/// <summary>A connection's SSL: how its server is held to it, the file it is verified by, and the client certificate and
/// key it presents (PostgreSQL's and MySQL's; SQL Server takes none).</summary>
public sealed record SslSettings(SslChoice Choice, string? Authority = null, string? Certificate = null, string? Key = null);

/// <summary>A connection's SSL as each driver's own connection-string keys write it: PostgreSQL's SSL Mode, Root
/// Certificate, SSL Certificate, SSL Key and SSL Password; MySQL's SslMode, SslCa, SslCert, SslKey and CertificatePassword
/// (a password Passenger takes itself, as the driver reads only an unencrypted key's file); SQL Server's Encrypt,
/// TrustServerCertificate and ServerCertificate (a file pinning the server's certificate); SQLite has none. A key's
/// password is a secret part, kept as a connection's password is.</summary>
public static class DatabaseSsl
{
    /// <summary>The choices' words, in <see cref="SslChoice"/>'s order.</summary>
    public static readonly Words[] Titles = [DatabaseWords.SslAsDriver, DatabaseWords.SslOff, DatabaseWords.SslRequired, DatabaseWords.SslVerifyAuthority, DatabaseWords.SslVerifyHost];

    /// <summary>Whether a kind of database takes a client certificate.</summary>
    public static bool TakesClientCertificate(DatabaseKind kind) => kind is DatabaseKind.Postgres or DatabaseKind.MySql;

    /// <summary>Whether the connection dialog offers the kind's SSL: PostgreSQL's, SQL Server's, MySQL's and Netezza's,
    /// whose drivers take it from these settings (ClickHouse's https and Snowflake's own are their connection strings').</summary>
    public static bool Offered(DatabaseKind kind) => DatabaseKinds.SpeaksPostgres(kind) || kind is DatabaseKind.SqlServer or DatabaseKind.MySql or DatabaseKind.Netezza;

    /// <summary>The choices PostgreSQL's SSL modes stand for; any other is the driver's own.</summary>
    private static readonly (SslMode Mode, SslChoice Choice)[] PostgresModes =
        [(SslMode.Disable, SslChoice.Off), (SslMode.VerifyCA, SslChoice.VerifyAuthority), (SslMode.VerifyFull, SslChoice.VerifyHost), (SslMode.Require, SslChoice.Required)];

    /// <summary>The choices MySQL's SSL modes stand for; any other is the driver's own.</summary>
    private static readonly (MySqlSslMode Mode, SslChoice Choice)[] MySqlModes =
        [(MySqlSslMode.None, SslChoice.Off), (MySqlSslMode.Required, SslChoice.Required), (MySqlSslMode.VerifyCA, SslChoice.VerifyAuthority), (MySqlSslMode.VerifyFull, SslChoice.VerifyHost)];

    /// <summary>The choices Netezza's SSL modes stand for; Prefer among them is the driver's own.</summary>
    private static readonly (NzSslMode Mode, SslChoice Choice)[] NetezzaModes =
        [(NzSslMode.Disable, SslChoice.Off), (NzSslMode.Require, SslChoice.Required), (NzSslMode.VerifyCA, SslChoice.VerifyAuthority), (NzSslMode.VerifyFull, SslChoice.VerifyHost)];

    /// <summary>What a connection string says of its SSL.</summary>
    public static SslSettings Of(DatabaseKind kind, string connection)
    {
        switch (kind)
        {
            case DatabaseKind.Postgres or DatabaseKind.Redshift:
                NpgsqlConnectionStringBuilder pg = new(connection);
                return new SslSettings(Chosen(connection, pg.SslMode, PostgresModes), Named(pg.RootCertificate), Named(pg.SslCertificate), Named(pg.SslKey));
            case DatabaseKind.MySql:
                MySqlConnectionStringBuilder my = new(connection);
                return new SslSettings(Chosen(connection, my.SslMode, MySqlModes), Named(my.SslCa), Named(my.SslCert), Named(my.SslKey));
            case DatabaseKind.Netezza:
                JustyBase.NetezzaDriver.NzConnectionStringBuilder nz = new(connection);
                return new SslSettings(Chosen(connection, nz.SslMode, NetezzaModes), Named(nz.SslCertFilePath));
            case DatabaseKind.SqlServer:
                SqlConnectionStringBuilder sql = new(connection);
                SslChoice sqlChoice = !Has(connection, "encrypt") ? SslChoice.Driver
                    : sql.Encrypt == SqlConnectionEncryptOption.Optional ? SslChoice.Off
                    : sql.TrustServerCertificate ? SslChoice.Required
                    : sql.Encrypt == SqlConnectionEncryptOption.Strict ? SslChoice.VerifyHost : SslChoice.VerifyAuthority;
                return new SslSettings(sqlChoice, Named(sql.ServerCertificate));
            default:
                return new SslSettings(SslChoice.Driver);
        }
    }

    /// <summary>A connection string holding <paramref name="ssl"/> in its driver's keys, its key's password given where it
    /// is (else left as the string holds it); the driver's own choice leaves the mode and its file out.</summary>
    public static string With(DatabaseKind kind, string connection, SslSettings ssl, string? keyPassword = null)
    {
        string? authority = Named(ssl.Authority);
        string? certificate = ssl.Choice == SslChoice.Off ? null : Named(ssl.Certificate);
        string? key = certificate is null ? null : Named(ssl.Key);
        switch (kind)
        {
            case DatabaseKind.Postgres or DatabaseKind.Redshift:
                NpgsqlConnectionStringBuilder pg = new(connection);
                pg.Remove("SSL Mode");
                pg.Remove("Root Certificate");
                pg.Remove("SSL Certificate");
                pg.Remove("SSL Key");
                if (ssl.Choice != SslChoice.Driver)
                {
                    pg.SslMode = ssl.Choice switch
                    {
                        SslChoice.Off => SslMode.Disable,
                        SslChoice.Required => SslMode.Require,
                        SslChoice.VerifyAuthority => SslMode.VerifyCA,
                        _ => SslMode.VerifyFull,
                    };
                    pg.RootCertificate = authority;
                }
                pg.SslCertificate = certificate;
                pg.SslKey = key;
                if (certificate is null)
                {
                    pg.Remove("SSL Password");
                }
                else if (keyPassword is { Length: > 0 })
                {
                    pg.SslPassword = keyPassword;
                }
                return pg.ConnectionString;
            case DatabaseKind.MySql:
                MySqlConnectionStringBuilder my = new(connection);
                my.Remove("SslCert");
                my.Remove("SslKey");
                Mode(my, "SslCa", ssl.Choice, authority, MySqlSslMode.None, MySqlSslMode.Required, MySqlSslMode.VerifyCA, MySqlSslMode.VerifyFull,
                    static (MySqlConnectionStringBuilder builder, MySqlSslMode mode) => builder.SslMode = mode,
                    static (MySqlConnectionStringBuilder builder, string file) => builder.SslCa = file);
                if (certificate is not null)
                {
                    my.SslCert = certificate;
                    my.SslKey = key ?? string.Empty;
                }
                if (certificate is null)
                {
                    my.Remove("CertificatePassword");
                }
                else if (keyPassword is { Length: > 0 })
                {
                    my.CertificatePassword = keyPassword;
                }
                return my.ConnectionString;
            case DatabaseKind.Netezza:
                JustyBase.NetezzaDriver.NzConnectionStringBuilder nz = new(connection);
                Mode(nz, "SslCertFilePath", ssl.Choice, authority, NzSslMode.Disable, NzSslMode.Require, NzSslMode.VerifyCA, NzSslMode.VerifyFull,
                    static (JustyBase.NetezzaDriver.NzConnectionStringBuilder builder, NzSslMode mode) => builder.SslMode = mode,
                    static (JustyBase.NetezzaDriver.NzConnectionStringBuilder builder, string file) => builder.SslCertFilePath = file);
                return nz.ConnectionString;
            case DatabaseKind.SqlServer:
                SqlConnectionStringBuilder sql = new(connection);
                sql.Remove("Encrypt");
                sql.Remove("TrustServerCertificate");
                sql.Remove("ServerCertificate");
                if (ssl.Choice != SslChoice.Driver)
                {
                    sql.Encrypt = ssl.Choice switch
                    {
                        SslChoice.Off => SqlConnectionEncryptOption.Optional,
                        SslChoice.VerifyHost => SqlConnectionEncryptOption.Strict,
                        _ => SqlConnectionEncryptOption.Mandatory,
                    };
                    sql.TrustServerCertificate = ssl.Choice == SslChoice.Required;
                    if (authority is not null && ssl.Choice is SslChoice.VerifyAuthority or SslChoice.VerifyHost)
                    {
                        sql.ServerCertificate = authority;
                    }
                }
                return sql.ConnectionString;
            default:
                return connection;
        }
    }

    /// <summary>A connection string as a cloud's sign-in goes over it, the one place that decides it. A token (Microsoft Entra
    /// ID's, AWS IAM's) goes encrypted to any server, and what any sign-in gives goes encrypted to a cloud's own
    /// (<see cref="CloudHosts"/>), whose certificate and host name are verified whatever the string says: Amazon RDS's against
    /// the authority's file it names, else as it says. A secret's password for another server is an ordinary one.</summary>
    public static string ForSignIn(DatabaseKind kind, string connection, CloudSignInKind signIn)
    {
        CloudHost host = HostOf(kind, connection);
        if (!Holds(host, signIn))
        {
            return connection;
        }
        bool verified = host is CloudHost.Azure or CloudHost.Aws || host == CloudHost.Rds && Of(kind, connection).Authority is not null;
        switch (kind)
        {
            case DatabaseKind.Postgres or DatabaseKind.Redshift:
                NpgsqlConnectionStringBuilder pg = new(connection);
                pg.SslMode = verified ? SslMode.VerifyFull : pg.SslMode is SslMode.VerifyCA or SslMode.VerifyFull ? pg.SslMode : SslMode.Require;
                // Kerberos' encryption, which the driver would take in SSL's place, checks no certificate.
                pg.GssEncryptionMode = GssEncryptionMode.Disable;
                return pg.ConnectionString;
            case DatabaseKind.MySql:
                MySqlConnectionStringBuilder my = new(connection);
                my.SslMode = verified ? MySqlSslMode.VerifyFull : my.SslMode is MySqlSslMode.VerifyCA or MySqlSslMode.VerifyFull ? my.SslMode : MySqlSslMode.Required;
                return my.ConnectionString;
            case DatabaseKind.SqlServer:
                SqlConnectionStringBuilder sql = new(connection);
                // No system knows RDS's authority, so encryption the string turns off is turned on with nothing verified.
                sql.TrustServerCertificate = !verified && (sql.TrustServerCertificate || host == CloudHost.Rds && sql.Encrypt == SqlConnectionEncryptOption.Optional);
                sql.Encrypt = sql.Encrypt == SqlConnectionEncryptOption.Strict ? SqlConnectionEncryptOption.Strict : SqlConnectionEncryptOption.Mandatory;
                if (verified)
                {
                    sql.Remove("Host Name In Certificate");
                }
                return sql.ConnectionString;
            default:
                return connection;
        }
    }

    /// <summary>Whether a sign-in goes encrypted to an Amazon RDS server whose certificate nothing verifies: its authority is
    /// Amazon's own, whose file the string names none of.</summary>
    public static bool Unverified(DatabaseKind kind, string connection, CloudSignInKind signIn) =>
        HostOf(kind, connection) == CloudHost.Rds && Of(kind, ForSignIn(kind, connection, signIn)).Choice < SslChoice.VerifyAuthority;

    /// <summary>The SSL a connection is made with once signed in to so; null where the sign-in holds it to none.</summary>
    public static SslChoice? HeldTo(DatabaseKind kind, string connection, CloudSignInKind signIn) =>
        Holds(HostOf(kind, connection), signIn) ? Of(kind, ForSignIn(kind, connection, signIn)).Choice : null;

    /// <summary>Whether a choice verifies a server's certificate and its host name both, as SQL Server's driver always does the name.</summary>
    public static bool Verifies(DatabaseKind kind, SslChoice choice) => choice == SslChoice.VerifyHost || choice == SslChoice.VerifyAuthority && kind == DatabaseKind.SqlServer;

    /// <summary>Why a server a sign-in is held to SSL with was not given it, by its driver's failure, and what to do; null where
    /// the failure is another.</summary>
    public static Words? WhyNotSent(DbException failed, string host)
    {
        bool plain = failed switch
        {
            SqlException sql => sql.Number == 20,
            MySqlException => failed.Message.Contains("does not support SSL", StringComparison.Ordinal),
            _ => failed.Message.Contains("No SSL enabled connection", StringComparison.Ordinal),
        };
        return plain ? Refusals.ServerNotEncrypted(host)
            : failed.InnerException is AuthenticationException handshake && OfCertificate(handshake) || failed is SqlException { Number: var number } && Unproven(number) ? Refusals.ServerNotVerified(host)
            : null;
    }

    /// <summary>Whether a handshake failed for the server's certificate, by the runtime's own words (in English alone) for it or
    /// for a cause within it, rather than for another reason.</summary>
    private static bool OfCertificate(Exception? failure) =>
        failure is not null && (failure.Message.Contains("certificate", StringComparison.OrdinalIgnoreCase) || OfCertificate(failure.InnerException));

    /// <summary>Whether a failure's number is Windows' SSL's for a certificate it did not verify: of an authority it does not
    /// know, for another host, past its time, or any its certificate checks give.</summary>
    private static bool Unproven(int number) => unchecked((uint)number) is 0x80090325 or 0x80090322 or 0x80090328 or (>= 0x800B0000 and <= 0x800BFFFF);

    /// <summary>Whether a sign-in is one held to SSL on its way to a connection's server (<see cref="ForSignIn"/>).</summary>
    public static bool Holds(DatabaseKind kind, string connection, CloudSignInKind signIn) => Holds(HostOf(kind, connection), signIn);

    private static bool Holds(CloudHost host, CloudSignInKind signIn) => signIn != CloudSignInKind.AwsSecret || host is CloudHost.Aws or CloudHost.Rds;

    private static CloudHost HostOf(DatabaseKind kind, string connection) => CloudHosts.Of(DatabaseKinds.Endpoint(kind, connection).Host);

    /// <summary>A driver's SSL mode and authority file from <paramref name="choice"/>, its mode and authority keys out first;
    /// the driver's own choice leaves both out. MySQL's and Netezza's builders take the same choice the same way, each in
    /// its own mode's values and authority key.</summary>
    private static void Mode<TBuilder, TMode>(TBuilder builder, string authorityKey, SslChoice choice, string? authority,
        TMode off, TMode required, TMode verifyAuthority, TMode verifyFull,
        Action<TBuilder, TMode> setMode, Action<TBuilder, string> setAuthority)
        where TBuilder : System.Data.Common.DbConnectionStringBuilder where TMode : struct, Enum
    {
        builder.Remove("SslMode");
        builder.Remove(authorityKey);
        if (choice == SslChoice.Driver)
        {
            return;
        }
        setMode(builder, choice switch
        {
            SslChoice.Off => off,
            SslChoice.Required => required,
            SslChoice.VerifyAuthority => verifyAuthority,
            _ => verifyFull,
        });
        if (authority is not null)
        {
            setAuthority(builder, authority);
        }
    }

    /// <summary>A MySQL connection's client certificate with its encrypted key, which Passenger reads itself, as the driver
    /// reads only an unencrypted key's file.</summary>
    public static X509Certificate2 ClientCertificate(string certificate, string key, string password)
    {
        X509Certificate2 read = X509Certificate2.CreateFromEncryptedPemFile(certificate, password, key);
        if (!OperatingSystem.IsWindows())
        {
            return read;
        }
        // Windows' TLS takes a client certificate's key only from a store or a PKCS #12 file, not one held in memory.
        using (read)
        {
            return X509CertificateLoader.LoadPkcs12(read.Export(X509ContentType.Pkcs12), null);
        }
    }

    /// <summary>Whether a server's certificate is signed by an authority a PEM file holds (its chain built to it alone), or
    /// by one the system knows where no file is named, and, where <paramref name="named"/>, names its host: the one reached
    /// <paramref name="through"/> a tunnel, whose own address the driver would check, else the one the driver asked for.
    /// <paramref name="sent"/> is the chain the system built of the certificates sent, <paramref name="errors"/> what it found wrong.</summary>
    public static bool Verified(X509Certificate? certificate, X509Chain? sent, SslPolicyErrors errors, string? authorities, bool named, string? through)
    {
        if (certificate is null)
        {
            return false;
        }
        using X509Certificate2 server = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        if (named && !(through is null ? !errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch) : server.MatchesHostname(through)))
        {
            return false;
        }
        if (string.IsNullOrEmpty(authorities))
        {
            return (errors & ~SslPolicyErrors.RemoteCertificateNameMismatch) == SslPolicyErrors.None;
        }
        X509Certificate2Collection roots = [];
        try
        {
            roots.ImportFromPemFile(authorities);
        }
        catch (Exception unread) when (unread is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        using X509Chain chain = new();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.AddRange(roots);
        foreach (X509ChainElement between in sent?.ChainElements ?? Enumerable.Empty<X509ChainElement>())
        {
            chain.ChainPolicy.ExtraStore.Add(between.Certificate);
        }
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        bool trusted = chain.Build(server);
        foreach (X509Certificate2 root in roots)
        {
            root.Dispose();
        }
        return trusted;
    }

    /// <summary>The choice a driver's SSL mode stands for by <paramref name="choices"/>, where the connection string sets
    /// sslmode; the driver's own (<see cref="SslChoice.Driver"/>) where it does not, or names a mode no choice stands for.</summary>
    private static SslChoice Chosen<TMode>(string connection, TMode mode, IReadOnlyList<(TMode Mode, SslChoice Choice)> choices) where TMode : struct, Enum
    {
        if (Has(connection, "sslmode"))
        {
            foreach ((TMode named, SslChoice choice) in choices)
            {
                if (named.Equals(mode))
                {
                    return choice;
                }
            }
        }
        return SslChoice.Driver;
    }

    /// <summary>Whether a connection string sets a key, written with any case, spaces, hyphens or underscores.</summary>
    private static bool Has(string connection, string key)
    {
        System.Data.Common.DbConnectionStringBuilder written = new() { ConnectionString = connection };
        return written.Keys.Cast<string>().Any(k => string.Concat(k.Where(c => c is not (' ' or '_' or '-'))).Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    private static string? Named(string? file) => string.IsNullOrWhiteSpace(file) ? null : file;
}
