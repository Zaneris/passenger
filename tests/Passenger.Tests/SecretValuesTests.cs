using Passenger.App.Containers;
using Passenger.App.Database;
using Passenger.App.Endpoints;

namespace Passenger.Tests;

/// <summary>Values shown to a person or an agent through the one mask (<see cref="ContainerSecrets"/>): what a program
/// says in its logs and failures, a variable's value, a URL and a database command's parameters, each secret in them
/// masked whole.</summary>
[Collection(Beside.Name)]
public sealed class SecretValuesTests
{
    private const string Masked = ContainerSecrets.Masked;

    /// <summary>A connection string Passenger finds has its secrets marked as it is found, whatever its form, so a password
    /// a program then says alone is masked: a URL's (postgres://, of which DB Deck opens nothing), a Redis URI's lone user
    /// part, a string of keys and values, and a Redis configuration's.</summary>
    internal void A_found_connection_strings_password_is_masked_in_any_form()
    {
        foreach ((string found, string password) in (ReadOnlySpan<(string, string)>)[("postgres://shop:Url5ecret@db/shop", "Url5ecret"),
            ("redis://Lone5ecret@cache:6379", "Lone5ecret"), ("Server=db;Database=shop;User Id=sa;Password=Kv5ecret", "Kv5ecret"), ("cache:6379,password=Cfg5ecret", "Cfg5ecret")])
        {
            DatabaseKinds.MarkFound(found);
            string said = ContainerSecrets.InSaid($"retrying the shop's database with {password} in a moment");
            Assert.True(!said.Contains(password, StringComparison.Ordinal), $"The password of {found}, found, shows in what a program says: {said}");
        }
    }

    /// <summary>A quoted password holding an escaped quote is masked to its real closing quote, as a JSON member and as a
    /// <c>NAME="value"</c>, the words after it kept; one whose quote no other closes is masked to that quote.</summary>
    internal void A_quoted_password_holding_an_escaped_quote_is_masked_whole()
    {
        Assert.Equal($$"""{"user": "ada", "password": "{{Masked}}", "host": "db"}""",
            ContainerSecrets.InSaid("""{"user": "ada", "password": "abc\"def", "host": "db"}"""));
        Assert.Equal($"""login failed: user="ada", password="{Masked}", host=db""",
            ContainerSecrets.InSaid("""login failed: user="ada", password="abc\"def", host=db"""));
        Assert.Equal($"""tool --password "{Masked}" --verbose""", ContainerSecrets.InSaid("""tool --password "abc\"def" --verbose"""));
        Assert.Equal($"""login failed: user="ada", password="{Masked}" """, ContainerSecrets.InSaid("""login failed: user="ada", password="C:\" """));
    }

    /// <summary>A signed URL's signature grants what the URL reaches, so an Azure SAS's sig and an S3 or GCS presigned URL's
    /// signature and session token are masked as a password is: dropped from a URL Passenger offers to open, and masked in a
    /// container's or Aspire resource's variable, in what a program says and in a connection string's SAS, the rest kept,
    /// a URL's path and later query parts too.</summary>
    internal void A_signed_urls_signature_is_masked_in_a_url_offered_a_variables_value_and_what_a_program_says()
    {
        const string Sas = "https://shop.blob.core.windows.net/orders/a.json?sv=2025-01-05&sp=r&se=2026-12-31T00%3A00%3A00Z&sr=b&sig=SasSig0123%2Bab%3D";
        const string S3 = "https://shop.s3.us-east-1.amazonaws.com/a.json?X-Amz-Algorithm=AWS4-HMAC-SHA256"
            + "&X-Amz-Credential=AKIAEXAMPLE%2F20261030%2Fus-east-1%2Fs3%2Faws4_request&X-Amz-Date=20261030T000000Z&X-Amz-Expires=3600"
            + "&X-Amz-SignedHeaders=host&X-Amz-Security-Token=S3Token0123&X-Amz-Signature=S3Sig0123abcdef";
        const string Gcs = "https://storage.googleapis.com/shop/a.json?X-Goog-Algorithm=GOOG4-RSA-SHA256&X-Goog-Expires=900&X-Goog-Signature=GcsSig0123";
        string[] signatures = ["SasSig0123", "S3Sig0123", "S3Token0123", "AKIAEXAMPLE", "GcsSig0123"];
        foreach (string url in (string[])[Sas, S3, Gcs])
        {
            string offered = ContainerSecrets.PublicHttpUrl(url)!;
            Assert.True(!signatures.Any(s => offered.Contains(s, StringComparison.Ordinal)), $"A URL offered to open, {offered}, holds its signature");
            Assert.True(offered.StartsWith(url[..url.IndexOf('?', StringComparison.Ordinal)], StringComparison.Ordinal),
                $"A signed URL offered to open lost its address: {offered}");
            string entry = ContainerSecrets.Entry($"BLOB_URL={url}");
            Assert.True(!signatures.Any(s => entry.Contains(s, StringComparison.Ordinal)), $"A container's variable shows its signature: {entry}");
            string said = ContainerSecrets.InSaid($"GET {url} failed: 403");
            Assert.True(!signatures.Any(s => said.Contains(s, StringComparison.Ordinal)), $"A program's log shows a signature: {said}");
        }
        Assert.Equal($"BLOB_URL={Sas[..Sas.IndexOf("&sig=", StringComparison.Ordinal)]}&sig={Masked}", ContainerSecrets.Entry($"BLOB_URL={Sas}"));
        Assert.Equal(Sas[..Sas.IndexOf("&sig=", StringComparison.Ordinal)], ContainerSecrets.PublicHttpUrl(Sas));
        Assert.Contains("&X-Amz-Expires=3600&X-Amz-SignedHeaders=host&", ContainerSecrets.Entry($"BLOB_URL={S3}"), StringComparison.Ordinal);
        Assert.Equal($"BlobEndpoint=https://shop.blob.core.windows.net/;SharedAccessSignature={Masked}",
            ContainerSecrets.InValue("BlobEndpoint=https://shop.blob.core.windows.net/;SharedAccessSignature=sv=2025-01-05&sig=SasSig0123"));
        Assert.Equal(Masked, ContainerSecrets.Shown("AZURE_STORAGE_SAS_SIGNATURE", "SasSig0123"));
        Assert.Equal($"?token={Masked}&page=1", ContainerSecrets.InValue("?token=x&page=1"));
        Assert.Equal($"https://shop.example/orders?token={Masked}&page=1", ContainerSecrets.InValue("https://shop.example/orders?token=x&page=1"));
    }

    /// <summary>A command's parameter is masked in the Requests window and an agent's answer when any column it meets is a
    /// secret's, not only the first: one compared with a name and then a password, each of an IN list's, one inside an IN's
    /// query (EF Core's Contains on SQLite) and an ANY's array (on PostgreSQL); one meeting no secret's column shows.</summary>
    internal void A_commands_parameter_meeting_a_secrets_column_anywhere_in_it_is_masked()
    {
        Assert.Equal("@p0='••••••'", Parameters("@p0='hunter22' (Size = 8)", "SELECT * FROM \"Users\" WHERE \"Name\" = @p0 OR \"Password\" = @p0"));
        Assert.Equal("@p0='••••••', @p1='••••••', @p2='Ada' (Size = 3)",
            Parameters("@p0='hunter22' (Size = 8), @p1='swordfish' (Size = 9), @p2='Ada' (Size = 3)",
                "SELECT * FROM [Users] AS [u] WHERE [u].[Password] IN (@p0, @p1) AND [u].[Name] NOT IN (@p2)"));
        Assert.Equal("@p0='••••••', @p1='Ada' (Size = 3)",
            Parameters("@p0='hunter22' (Size = 8), @p1='Ada' (Size = 3)",
                "SELECT * FROM \"Users\" AS \"u\" WHERE \"u\".\"Password\" IN (SELECT \"p\".\"value\" FROM json_each(@p0) AS \"p\") AND \"u\".\"Name\" = @p1"));
        Assert.Equal("@p0='••••••'", Parameters("@p0='[\"hunter22\"]'", "SELECT * FROM \"Users\" AS u WHERE u.\"Password\" = ANY (@p0)"));

        static string Parameters(string listed, string sql) =>
            CommandParameters.Of($"Executed DbCommand (1ms) [Parameters=[{listed}], CommandType='Text', CommandTimeout='30']\n{sql}");
    }

    /// <summary>A password written inside a connection's address is kept apart from what a file holds of it, and comes back where it was.</summary>
    internal void A_password_inside_an_address_is_kept_apart_and_put_back()
    {
        Cases.Each(
            ((DatabaseKind Kind, string Key, string Address)[])
            [
                (DatabaseKind.Redis, "Configuration", "redis://s3cret@cache:6379"),
                (DatabaseKind.Redis, "Configuration", "rediss://:s3cret@cache:6379/2"),
                (DatabaseKind.Redis, "Configuration", "redis://app:s3cret@cache"),
                (DatabaseKind.Redis, "Configuration", "cache:6379,password=s3cret"),
                (DatabaseKind.MongoDb, "Uri", "mongodb://app:s3cret@db/shop"),
            ],
            row =>
            {
                (DatabaseKind kind, string key, string address) = row;
                string whole = DatabaseKinds.With(string.Empty, key, address);
                (string kept, string secret) = KeptConnection.Split(kind, whole);
                Assert.DoesNotContain("s3cret", kept, StringComparison.Ordinal);
                Assert.Contains("s3cret", secret, StringComparison.Ordinal);
                Assert.Equal(address, DatabaseKinds.Value(KeptConnection.Joined(kind, kept, secret), key));
                Assert.True(KeptConnection.Split(kind, kept).Secret.Length == 0, "What is left without its password is taken for a password once it is kept again");
            });

        // What an earlier Passenger kept of a Redis address, its user with no colon, still takes its password.
        string before = DatabaseKinds.With(string.Empty, "Configuration", "redis://app@cache");
        Assert.Equal("redis://app:s3cret@cache", DatabaseKinds.Value(KeptConnection.Joined(DatabaseKind.Redis, before, "configuration password=s3cret"), "Configuration"));
    }
}
