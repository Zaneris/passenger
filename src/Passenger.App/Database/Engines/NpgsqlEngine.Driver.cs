using System.Data.Common;
using Npgsql;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public abstract partial class NpgsqlEngine
{
    public override DbConnectionStringBuilder Builder(string connection) => new NpgsqlConnectionStringBuilder(connection);

    public override (string Host, int Port) Endpoint(string connection)
    {
        NpgsqlConnectionStringBuilder pg = new(connection);
        return (pg.Host ?? "localhost", pg.Port);
    }

    public override string AtLoopback(string connection, int port, string host) =>
        new NpgsqlConnectionStringBuilder(connection) { Host = "127.0.0.1", Port = port }.ConnectionString;

    /// <summary>A server may ask any client for Windows' or Kerberos' login, and one given no password is given the password file's.</summary>
    public override bool LendsLogin(string connection) => true;

    /// <summary>Npgsql's data source, tcp://host:port, or its host alone.</summary>
    public override (string Host, int? Port) EndpointOfSource(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out Uri? address) && address.Scheme == "tcp" ? (address.Host, address.Port > 0 ? address.Port : Port) : (source, Port);

    public override string DatabaseOf(string connection) => new NpgsqlConnectionStringBuilder(connection).Database ?? string.Empty;

    public override string InDatabase(string connection, string database) => new NpgsqlConnectionStringBuilder(connection) { Database = database }.ConnectionString;

    internal sealed override DbConnection Connect(SqlOpening opening)
    {
        // An array holding a NULL reads as one of a nullable type, as one holding none still reads.
        NpgsqlConnection connection = Connect(new NpgsqlConnectionStringBuilder(opening.Whole) { Pooling = false, ArrayNullabilityMode = ArrayNullabilityMode.PerInstance },
            opening.ReadOnly);
        if (opening.Through is { } through)
        {
            connection.SslClientAuthenticationOptionsCallback = options => options.TargetHost = through;
        }
        return connection;
    }

    /// <summary>A connection by Npgsql's builder, a read-only one's held read-only where the server can hold it so.</summary>
    protected abstract NpgsqlConnection Connect(NpgsqlConnectionStringBuilder connection, bool readOnly);

    public override bool SslOffered => true;

    public override SslSettings SslOf(string connection)
    {
        NpgsqlConnectionStringBuilder pg = new(connection);
        return new SslSettings(DatabaseSsl.Chosen(connection, pg.SslMode, Modes), DatabaseSsl.Named(pg.RootCertificate), DatabaseSsl.Named(pg.SslCertificate), DatabaseSsl.Named(pg.SslKey));
    }

    public override string WithSsl(string connection, SslSettings ssl, string? authority, string? certificate, string? key, string? keyPassword)
    {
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
    }

    public override string HeldToSsl(string connection, bool verified, CloudHost host)
    {
        NpgsqlConnectionStringBuilder pg = new(connection);
        pg.SslMode = verified ? SslMode.VerifyFull : pg.SslMode is SslMode.VerifyCA or SslMode.VerifyFull ? pg.SslMode : SslMode.Require;
        // Kerberos' encryption, which the driver would take in SSL's place, checks no certificate.
        pg.GssEncryptionMode = GssEncryptionMode.Disable;
        return pg.ConnectionString;
    }

    /// <summary>The choices PostgreSQL's SSL modes stand for; any other is the driver's own.</summary>
    private static readonly (SslMode Mode, SslChoice Choice)[] Modes =
        [(SslMode.Disable, SslChoice.Off), (SslMode.VerifyCA, SslChoice.VerifyAuthority), (SslMode.VerifyFull, SslChoice.VerifyHost), (SslMode.Require, SslChoice.Required)];

    public override ConnectionFields FieldsOf(string connection)
    {
        NpgsqlConnectionStringBuilder pg = new(connection);
        return new ConnectionFields(pg.Host, pg.Port, pg.Database, pg.Username, pg.Password);
    }

    public override string Written(string baseline, ConnectionFields typed, string? was) => new NpgsqlConnectionStringBuilder(baseline)
    {
        Host = typed.Host!.Trim(), Port = typed.Port ?? Port, Database = typed.Database!.Trim(), Username = typed.User ?? string.Empty, Password = typed.Password ?? string.Empty,
    }.ConnectionString;

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(new NpgsqlConnectionStringBuilder(written).Database ?? string.Empty, new NpgsqlConnectionStringBuilder(written).Host ?? string.Empty).Shown;
}
