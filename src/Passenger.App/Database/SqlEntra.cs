using System.Runtime.ExceptionServices;
using Microsoft.Data.SqlClient;
using Microsoft.Identity.Client;

namespace Passenger.App.Database;

/// <summary>Azure SQL signed in to by a Microsoft Entra ID token of the tenant the server names as a login begins: an
/// account's home tenant may be another, whose token the server refuses. The tenant is all it takes the server's word for:
/// the token is Azure SQL's, asked at Entra's own address.</summary>
internal static class SqlEntra
{
    /// <summary>The connection's string with nothing of a sign-in of its own.</summary>
    public static string ConnectionString(string connection)
    {
        SqlConnectionStringBuilder sql = new(connection);
        foreach (string key in (string[])["User ID", "Password", "Integrated Security", "Authentication"])
        {
            sql.Remove(key);
        }
        return sql.ConnectionString;
    }

    /// <summary>Opens the connection with a token got silently. Where the account has to sign in, the person is asked once
    /// the attempt is over, where they may be (<see cref="AzureSignIn.MayAsk"/>), and the connection opened again: no login
    /// waits at the server meanwhile, the connection's own time limit never runs out on a person signing in, and a session
    /// SqlClient connects again by itself later asks nobody.</summary>
    public static async Task OpenAsync(SqlConnection connection, CloudSignIn signIn, CancellationToken cancel)
    {
        string tenant = signIn.Tenant;
        // Why no token was got, which SqlClient gives only inside an error in its own words.
        Exception? failed = null;
        // What stops this opening stops no token asked for later, as SqlClient connects the session again.
        CancellationToken opening = cancel;
        connection.AccessTokenCallback = async (login, ended) =>
        {
            tenant = TenantOf(login.Authority) ?? signIn.Tenant;
            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(opening, ended);
            try
            {
                AuthenticationResult signed = await AzureSignIn.SilentAsync(signIn.Account, tenant, AzureSignIn.AzureSql, stop.Token);
                return new SqlAuthenticationToken(signed.AccessToken, signed.ExpiresOn);
            }
            catch (OperationCanceledException stopped)
            {
                failed = opening.IsCancellationRequested ? stopped : new TimeoutException();
                throw;
            }
            catch (IOException refused)
            {
                failed = refused;
                throw;
            }
        };
        try
        {
            for (bool asked = false; ; asked = true)
            {
                failed = null;
                try
                {
                    await connection.OpenAsync(cancel);
                    return;
                }
                catch (SqlException) when (failed is AzureSignInNeededException && AzureSignIn.MayAsk && !asked)
                {
                    await AzureSignIn.AskedAsync(signIn.Account, tenant, AzureSignIn.AzureSql, cancel);
                }
                catch (SqlException) when (failed is not null)
                {
                    ExceptionDispatchInfo.Throw(failed);
                }
            }
        }
        finally
        {
            opening = CancellationToken.None;
        }
    }

    /// <summary>The tenant an authority's address names by its id, null for any other address or name.</summary>
    internal static string? TenantOf(string? authority) =>
        Uri.TryCreate(authority, UriKind.Absolute, out Uri? address)
        && address.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries) is [var tenant, ..] && Guid.TryParseExact(tenant, "D", out _)
            ? tenant : null;
}
