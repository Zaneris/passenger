using Microsoft.Data.SqlClient;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Azure SQL's token acquired after the server reports its tenant and resource during federated authentication.
/// An account's home tenant can differ from the database's, so a token acquired before that exchange may be rejected.</summary>
internal static class SqlEntra
{
    public static string ConnectionString(string connection)
    {
        SqlConnectionStringBuilder sql = new(connection);
        foreach (string key in (string[])["User ID", "Password", "Integrated Security", "Authentication"])
        {
            sql.Remove(key);
        }
        return sql.ConnectionString;
    }

    public static void Apply(SqlConnection connection, CloudSignIn signIn, CancellationToken opening)
    {
        SqlConnectionStringBuilder sql = new(ConnectionString(connection.ConnectionString));
        // Browser sign-in and MFA need longer than SQL's default fifteen seconds; an explicit timeout stays the person's.
        if (!sql.ShouldSerialize("Connect Timeout"))
        {
            sql.ConnectTimeout = 120;
        }
        connection.ConnectionString = sql.ConnectionString;
        Func<string?, string?, string, CancellationToken, Task<string>>? ask = AzureSignIn.CurrentInteraction;
        connection.AccessTokenCallback = async (parameters, cancel) =>
        {
            using IDisposable interaction = AzureSignIn.AllowInteraction(ask);
            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(opening, cancel);
            return await TokenAsync(parameters.Authority, parameters.Resource, signIn, stop.Token);
        };
    }

    internal static async Task<SqlAuthenticationToken> TokenAsync(string authority, string resource, CloudSignIn signIn, CancellationToken cancel)
    {
        string tenant = TenantOf(authority) ?? signIn.Tenant;
        string scope = resource.EndsWith("/.default", StringComparison.Ordinal) ? resource : resource.TrimEnd('/') + "/.default";
        IdeLog.Write(IdeLog.Ide, $"Azure SQL authentication: tenant {tenant}, resource {resource}");
        (string token, DateTimeOffset expires) = await AzureSignIn.ConnectionTokenWithExpiryAsync(signIn.Account, tenant, scope, cancel);
        return new SqlAuthenticationToken(token, expires);
    }

    internal static string? TenantOf(string authority) =>
        Uri.TryCreate(authority, UriKind.Absolute, out Uri? uri)
        && uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() is { } tenant && Guid.TryParse(tenant, out _)
            ? tenant : null;
}
