using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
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
    public static bool TakesClientCertificate(DatabaseKind kind) => kind.Engine.TakesClientCertificate;

    /// <summary>Whether the connection dialog offers the kind's SSL, its driver taking it from these settings.</summary>
    public static bool Offered(DatabaseKind kind) => kind.Engine.SslOffered;

    /// <summary>What a connection string says of its SSL.</summary>
    public static SslSettings Of(DatabaseKind kind, string connection) => kind.Engine.SslOf(connection);

    /// <summary>A connection string holding <paramref name="ssl"/> in its driver's keys, its key's password given where it
    /// is (else left as the string holds it); the driver's own choice leaves the mode and its file out.</summary>
    public static string With(DatabaseKind kind, string connection, SslSettings ssl, string? keyPassword = null)
    {
        string? authority = Named(ssl.Authority);
        string? certificate = ssl.Choice == SslChoice.Off ? null : Named(ssl.Certificate);
        string? key = certificate is null ? null : Named(ssl.Key);
        return kind.Engine.WithSsl(connection, ssl, authority, certificate, key, keyPassword);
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
        return kind.Engine.HeldToSsl(connection, verified, host);
    }

    /// <summary>Whether a sign-in goes encrypted to an Amazon RDS server whose certificate nothing verifies: its authority is
    /// Amazon's own, whose file the string names none of.</summary>
    public static bool Unverified(DatabaseKind kind, string connection, CloudSignInKind signIn) =>
        HostOf(kind, connection) == CloudHost.Rds && Of(kind, ForSignIn(kind, connection, signIn)).Choice < SslChoice.VerifyAuthority;

    /// <summary>The SSL a connection is made with once signed in to so; null where the sign-in holds it to none.</summary>
    public static SslChoice? HeldTo(DatabaseKind kind, string connection, CloudSignInKind signIn) =>
        Holds(HostOf(kind, connection), signIn) ? Of(kind, ForSignIn(kind, connection, signIn)).Choice : null;

    /// <summary>Whether a choice verifies a server's certificate and its host name both, as SQL Server's driver always does the name.</summary>
    public static bool Verifies(DatabaseKind kind, SslChoice choice) => choice == SslChoice.VerifyHost || choice == SslChoice.VerifyAuthority && kind.Engine.VerifiesNameAtAuthority;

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

    private static CloudHost HostOf(DatabaseKind kind, string connection) => CloudHosts.Of(kind.Engine.Endpoint(connection).Host);

    /// <summary>A driver's SSL mode and authority file from <paramref name="choice"/>, its mode and authority keys out first;
    /// the driver's own choice leaves both out. MySQL's and Netezza's builders take the same choice the same way, each in
    /// its own mode's values and authority key.</summary>
    internal static void Mode<TBuilder, TMode>(TBuilder builder, string authorityKey, SslChoice choice, string? authority,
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

    /// <summary>The host a connection asked for, as its certificate must name it: the server's own behind a tunnel
    /// (<paramref name="through"/>), whose address was dialled, else the one <paramref name="sender"/>, the handshake's stream, asked for.</summary>
    public static string Asked(object sender, string? through) => through ?? (sender as SslStream)?.TargetHostName ?? string.Empty;

    /// <summary>The authorities a file holds, PEM or a PFX.</summary>
    /// <exception cref="DatabaseClientException">The file can't be read, or holds none.</exception>
    public static X509Certificate2Collection Authorities(string file)
    {
        X509Certificate2Collection held = [];
        try
        {
            if (!Path.GetExtension(file).Equals(".pfx", StringComparison.OrdinalIgnoreCase))
            {
                held.ImportFromPemFile(file);
            }
            if (held.Count == 0)
            {
                held.Add(X509CertificateLoader.LoadPkcs12FromFile(file, null));
            }
            return held;
        }
        catch (Exception unread) when (unread is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new DatabaseClientException(DatabaseWords.SshKeyFileUnread(file: Path.GetFileName(file), why: RefusedException.Of(unread)), unread);
        }
    }

    /// <summary>Whether a server's certificate is one for a server, is signed by one of <paramref name="authorities"/> (its chain
    /// built to them alone) or by one the system knows where none is given, and names <paramref name="host"/> itself, null where
    /// the connection asks for no name. Where <paramref name="revoked"/>, one that was is refused, and, where
    /// <paramref name="told"/>, one of which that can't be told. <paramref name="sent"/> is the chain the system built of those sent.</summary>
    public static bool Verified(X509Certificate? certificate, X509Chain? sent, SslPolicyErrors errors, string? host, X509Certificate2Collection? authorities, bool revoked = false, bool told = false)
    {
        if (certificate is null)
        {
            return false;
        }
        using X509Certificate2 server = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        // The name is read from the certificate itself.
        if (host is not null && !Names(server, host))
        {
            return false;
        }
        if (authorities is null)
        {
            return (errors & ~SslPolicyErrors.RemoteCertificateNameMismatch) == SslPolicyErrors.None;
        }
        using X509Chain chain = new();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.AddRange(authorities);
        foreach (X509ChainElement between in sent?.ChainElements ?? Enumerable.Empty<X509ChainElement>())
        {
            chain.ChainPolicy.ExtraStore.Add(between.Certificate);
        }
        if (sent is not null)
        {
            chain.ChainPolicy.ExtraStore.AddRange(sent.ChainPolicy.ExtraStore);
        }
        chain.ChainPolicy.RevocationMode = revoked ? X509RevocationMode.Online : X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationFlags = told ? X509VerificationFlags.NoFlag : X509VerificationFlags.IgnoreEndRevocationUnknown
            | X509VerificationFlags.IgnoreCertificateAuthorityRevocationUnknown | X509VerificationFlags.IgnoreRootRevocationUnknown;
        // Server authentication: an authority signs its clients' certificates too, which are no server's.
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
        return chain.Build(server);
    }

    /// <summary>Whether a certificate names a host, an address also where it stands whole among the DNS names, as in many
    /// home-made ones.</summary>
    private static bool Names(X509Certificate2 server, string host)
    {
        try
        {
            return host.Length > 0 && (server.MatchesHostname(Ascii.IsValid(host) ? host : new IdnMapping().GetAscii(host))
                || IPAddress.TryParse(host, out IPAddress? asked) && server.Extensions.OfType<X509SubjectAlternativeNameExtension>().SelectMany(names => names.EnumerateDnsNames())
                    .Any(name => asked.AddressFamily == AddressFamily.InterNetwork ? name == host : IPAddress.TryParse(name, out IPAddress? held) && held.Equals(asked)));
        }
        catch (ArgumentException)
        {
            // No name a certificate could hold.
            return false;
        }
    }

    /// <summary>The choice a driver's SSL mode stands for by <paramref name="choices"/>, where the connection string sets
    /// sslmode; the driver's own (<see cref="SslChoice.Driver"/>) where it does not, or names a mode no choice stands for.</summary>
    internal static SslChoice Chosen<TMode>(string connection, TMode mode, IReadOnlyList<(TMode Mode, SslChoice Choice)> choices) where TMode : struct, Enum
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
    internal static bool Has(string connection, string key)
    {
        System.Data.Common.DbConnectionStringBuilder written = new() { ConnectionString = connection };
        return written.Keys.Cast<string>().Any(k => string.Concat(k.Where(c => c is not (' ' or '_' or '-'))).Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    internal static string? Named(string? file) => string.IsNullOrWhiteSpace(file) ? null : file;
}
