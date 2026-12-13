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

    /// <summary>Whether a server's certificate is signed by an authority a PEM file holds (its chain built to it alone) and,
    /// given a host, names it: for a MySQL connection through a tunnel, whose driver would check the tunnel's own address.</summary>
    public static bool Verified(X509Certificate? certificate, string authorities, string? host)
    {
        if (certificate is null)
        {
            return false;
        }
        using X509Certificate2 server = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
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
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        bool trusted = chain.Build(server);
        foreach (X509Certificate2 root in roots)
        {
            root.Dispose();
        }
        return trusted && (host is null || server.MatchesHostname(host));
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
