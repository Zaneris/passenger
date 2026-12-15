using System.Text;
using System.Web;
using Microsoft.Identity.Client;
using Passenger.App.Containers;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>The person's Microsoft Entra ID sign-in to Azure, Passenger's own through MSAL, as Azure.Identity's interactive
/// sign-in makes it with its default client for developers' tools (the one every tenant already trusts): the browser
/// opened at Entra's page through the caller (the window's Browse) for the person to sign in there, a device's code
/// where that cannot finish; each account's refresh token kept in the system's credential store, never in a file, and the
/// tokens Azure Resource Manager and Azure's databases take asked silently with it, per tenant. Off the UI thread but the
/// page's opening, which the caller places.</summary>
public static class AzureSignIn
{
    /// <summary>A stand-in for Entra's sign-in and Azure Resource Manager, a test's.</summary>
    [IdentifierHome]
    public const string EndpointVariable = "PASSENGER_AZURE_ENDPOINT";

    /// <summary>The service the credential store keeps the sign-ins under.</summary>
    public const string CredentialService = "Passenger Microsoft Entra ID";

    /// <summary>What Azure Resource Manager, Azure SQL and Azure Database for PostgreSQL and MySQL take tokens for.</summary>
    public const string ResourceManager = "https://management.azure.com/.default";

    public const string AzureSql = "https://database.windows.net/.default";

    public const string OpenSourceDatabases = "https://ossrdbms-aad.database.windows.net/.default";

    /// <summary>Azure.Identity's default client for developers' tools.</summary>
    private const string Client = "04b07795-8ddb-461a-bbee-02f9e1bf7b46";

    /// <summary>The hosts a stand-in answers for.</summary>
    private static readonly string[] Hosts = ["login.microsoftonline.com", "management.azure.com"];

    private static readonly Lazy<IPublicClientApplication> App = new(Made);

    private static readonly AsyncLocal<Func<string?, string?, string, CancellationToken, Task<string>>?> interaction = new();
    private static readonly SemaphoreSlim prompting = new(1, 1);

    internal static Func<string?, string?, string, CancellationToken, Task<string>>? CurrentInteraction => interaction.Value;

    /// <summary>Allows only this operation to ask the person for a database token, through its window. Background
    /// discovery and agents keep silent acquisition; the permission follows the operation onto its worker threads.</summary>
    internal static IDisposable AllowInteraction(Func<string?, string?, string, CancellationToken, Task<string>>? ask)
    {
        Func<string?, string?, string, CancellationToken, Task<string>>? previous = interaction.Value;
        interaction.Value = ask;
        return new Interaction(previous);
    }

    private sealed class Interaction(Func<string?, string?, string, CancellationToken, Task<string>>? previous) : IDisposable
    {
        public void Dispose() => interaction.Value = previous;
    }

    /// <summary>Gets the database's token silently, asking through this operation's window only when needed. Concurrent
    /// connections wait for the current prompt and try its saved account before opening another browser.</summary>
    internal static async Task<string> ConnectionTokenAsync(string? account, string? tenant, string scope, CancellationToken cancel)
    {
        try
        {
            return await SilentAsync();
        }
        catch (AzureSignInNeededException) when (interaction.Value is not null)
        {
            await prompting.WaitAsync(cancel);
            try
            {
                try
                {
                    return await SilentAsync();
                }
                catch (AzureSignInNeededException needed)
                {
                    return await interaction.Value!(needed.Account, tenant, scope, cancel);
                }
            }
            finally
            {
                prompting.Release();
            }
        }

        async Task<string> SilentAsync() => await TokenAsync(account is { Length: > 0 } named ? named : await OnlyAccountAsync(), tenant, scope, cancel);
    }

    /// <summary>The token's actual expiry, as MSAL knows it, handed to SqlClient with the token after any interactive
    /// sign-in finished. The second acquisition reads the saved result from MSAL's cache.</summary>
    internal static async Task<(string Token, DateTimeOffset ExpiresOn)> ConnectionTokenWithExpiryAsync(string? account, string? tenant, string scope, CancellationToken cancel)
    {
        await ConnectionTokenAsync(account, tenant, scope, cancel);
        AuthenticationResult signed = await TokenResultAsync(account is { Length: > 0 } named ? named : await OnlyAccountAsync(), tenant, scope, cancel);
        return (signed.AccessToken, signed.ExpiresOn);
    }

    private static readonly Lock gate = new();
    private static bool read;
    private static readonly AzureTokenCache cache = new(
        account => SystemCredentials.Read(CredentialService, account),
        (account, secret) => SystemCredentials.Store(CredentialService, account, secret),
        account => SystemCredentials.Forget(CredentialService, account), OperatingSystem.IsWindows());

    /// <summary>The address <see cref="EndpointVariable"/> names, or null for Entra's and Azure's own.</summary>
    public static Uri? StandIn => EnvironmentValues.Address(EndpointVariable, "Entra's sign-in and Azure Resource Manager are asked at instead");

    /// <summary>The client Azure Resource Manager is asked through, the stand-in's where one is named.</summary>
    internal static HttpClient Http { get; } = OutboundHttp.Client(TimeSpan.FromSeconds(60), 16 * 1024 * 1024, to: Routed);

    /// <summary>The accounts signed in, by their names (ann@contoso.com).</summary>
    public static async Task<IReadOnlyList<string>> AccountsAsync() =>
        [.. (await App.Value.GetAccountsAsync()).Select(a => a.Username).Where(n => n is { Length: > 0 }).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Forgets the sign-in kept for <paramref name="account"/>, or for every account where it names none: its refresh
    /// token taken out of the credential store, so a connection signing in by it asks the person again. The accounts
    /// forgotten, by their names.</summary>
    public static async Task<IReadOnlyList<string>> SignOutAsync(string? account)
    {
        List<string> forgot = [];
        foreach (IAccount signedIn in await App.Value.GetAccountsAsync())
        {
            if (account is not { Length: > 0 } || string.Equals(signedIn.Username, account, StringComparison.OrdinalIgnoreCase))
            {
                await App.Value.RemoveAsync(signedIn);
                forgot.Add(signedIn.Username);
            }
        }
        return forgot;
    }

    /// <summary>The one account signed in: refused where none is, or several are and the connection chose none.</summary>
    public static async Task<string> OnlyAccountAsync()
    {
        IReadOnlyList<string> accounts = await AccountsAsync();
        return accounts.Count switch
        {
            0 => throw new AzureSignInNeededException(null),
            1 => accounts[0],
            _ => throw new DatabaseClientException(Refusals.AzureAccountUnchosen),
        };
    }

    /// <summary>Signs an account in: Entra's page opened through <paramref name="browse"/> for the person there, where its
    /// answer comes back to this machine; else a device's code, said through <paramref name="told"/>, its page opened too.
    /// The account's name once signed in.</summary>
    public static Task<string> SignInAsync(Action<Uri> browse, Action<string> told, CancellationToken cancel) =>
        SignInAsync(null, null, ResourceManager, browse, told, cancel);

    /// <summary>The account chosen on the sign-in page for this service and tenant.</summary>
    public static async Task<string> SignInAsync(string? account, string? tenant, string scope, Action<Uri> browse, Action<string> told, CancellationToken cancel) =>
        (await SignedInAsync(account, tenant, scope, browse, told, cancel)).Account.Username;

    /// <summary>Signs in directly for the database's scope and tenant, so SQL consent and tenant policies can finish
    /// interactively without requiring permission to list Azure resources.</summary>
    public static async Task<string> SignInTokenAsync(string? account, string? tenant, string scope, Action<Uri> browse, Action<string> told, CancellationToken cancel) =>
        (await SignedInAsync(account, tenant, scope, browse, told, cancel)).AccessToken;

    private static async Task<AuthenticationResult> SignedInAsync(string? account, string? tenant, string scope, Action<Uri> browse, Action<string> told, CancellationToken cancel)
    {
        try
        {
            AuthenticationResult signed = await InteractiveAsync(account, tenant, scope, browse, told, cancel);
            if (account is { Length: > 0 } && !string.Equals(account, signed.Account.Username, StringComparison.OrdinalIgnoreCase))
            {
                throw new AzureSignInNeededException(account);
            }
            ContainerSecrets.Mark(signed.AccessToken);
            return signed;
        }
        catch (MsalClientException canceled) when (canceled.ErrorCode == MsalError.AuthenticationCanceledError)
        {
            throw new OperationCanceledException(cancel);
        }
        catch (MsalException refused)
        {
            throw new DatabaseClientException(Refusals.AzureRefused(DatabaseWords.AzureTheSignIn, RefusedException.Of(refused)), refused);
        }
        catch (HttpRequestException unreached)
        {
            throw new DatabaseClientException(Refusals.AzureRefused(DatabaseWords.AzureTheSignIn, RefusedException.Of(unreached)), unreached);
        }
    }

    private static async Task<AuthenticationResult> InteractiveAsync(string? account, string? tenant, string scope, Action<Uri> browse, Action<string> told, CancellationToken cancel)
    {
        try
        {
            return await OnPageAsync(account, tenant, scope, browse, cancel);
        }
        catch (MsalClientException unfinished) when (unfinished.ErrorCode is not (MsalError.AuthenticationCanceledError or MsalError.AccessDenied))
        {
            AcquireTokenWithDeviceCodeParameterBuilder asked = App.Value.AcquireTokenWithDeviceCode([scope], device =>
            {
                told(device.UserCode);
                browse(new Uri(device.VerificationUrl));
                return Task.CompletedTask;
            });
            return await (tenant is { Length: > 0 } ? asked.WithTenantId(tenant) : asked).ExecuteAsync(cancel);
        }
    }

    /// <summary>An account signed in on Entra's page, which opens only once the address its answer comes back to takes
    /// connections: MSAL listens there only after it has asked for the page, and a browser answering first is refused.
    /// A page whose sign-in ended before then opens nothing.</summary>
    private static async Task<AuthenticationResult> OnPageAsync(string? account, string? tenant, string scope, Action<Uri> browse, CancellationToken cancel)
    {
        using CancellationTokenSource asking = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        CancellationToken ended = asking.Token;
        try
        {
            AcquireTokenInteractiveParameterBuilder asked = App.Value.AcquireTokenInteractive([scope])
                .WithUseEmbeddedWebView(false)
                .WithPrompt(Prompt.SelectAccount)
                .WithSystemWebViewOptions(new SystemWebViewOptions
                {
                    OpenBrowserAsync = page =>
                    {
                        IdeErrors.Observe(BackgroundWork.Run(() => OpenOnceListenedAsync(page, browse, ended)));
                        return Task.CompletedTask;
                    },
                    HtmlMessageSuccess = DatabaseWords.AzureSignedInPage.Shown,
                });
            if (account is { Length: > 0 })
            {
                asked = asked.WithLoginHint(account);
            }
            return await (tenant is { Length: > 0 } ? asked.WithTenantId(tenant) : asked).ExecuteAsync(cancel);
        }
        finally
        {
            await asking.CancelAsync();
        }
    }

    /// <summary>Opens Entra's page once something listens at the address it sends its answer back to (its redirect_uri),
    /// at once where it names none; never once <paramref name="ended"/>.</summary>
    private static async Task OpenOnceListenedAsync(Uri page, Action<Uri> browse, CancellationToken ended)
    {
        if (HttpUtility.ParseQueryString(page.Query)["redirect_uri"] is { } back && Uri.TryCreate(back, UriKind.Absolute, out Uri? answered)
            && await BrowserLaunch.ListeningAsync(answered, ended) != true)
        {
            return;
        }
        if (!ended.IsCancellationRequested)
        {
            browse(page);
        }
    }

    /// <summary>A token for a scope, asked silently for the account named in a tenant (empty for the account's own): an
    /// <see cref="AzureSignInNeededException"/> where no sign-in of it holds.</summary>
    public static async Task<string> TokenAsync(string account, string? tenant, string scope, CancellationToken cancel) =>
        (await TokenResultAsync(account, tenant, scope, cancel)).AccessToken;

    private static async Task<AuthenticationResult> TokenResultAsync(string account, string? tenant, string scope, CancellationToken cancel)
    {
        IAccount chosen = (await App.Value.GetAccountsAsync()).FirstOrDefault(a => string.Equals(a.Username, account, StringComparison.OrdinalIgnoreCase))
            ?? throw new AzureSignInNeededException(account);
        try
        {
            AcquireTokenSilentParameterBuilder asked = App.Value.AcquireTokenSilent([scope], chosen);
            AuthenticationResult given = await (tenant is { Length: > 0 } ? asked.WithTenantId(tenant) : asked).ExecuteAsync(cancel);
            ContainerSecrets.Mark(given.AccessToken);
            return given;
        }
        catch (MsalUiRequiredException)
        {
            throw new AzureSignInNeededException(chosen.Username);
        }
        catch (MsalException refused)
        {
            throw new DatabaseClientException(Refusals.AzureRefused(DatabaseWords.AzureTokenFor(account), RefusedException.Of(refused)), refused);
        }
        catch (HttpRequestException unreached)
        {
            throw new DatabaseClientException(Refusals.AzureRefused(DatabaseWords.AzureTokenFor(account), RefusedException.Of(unreached)), unreached);
        }
    }

    private static IPublicClientApplication Made()
    {
        PublicClientApplicationBuilder building = PublicClientApplicationBuilder.Create(Client)
            .WithAuthority("https://login.microsoftonline.com/organizations")
            .WithRedirectUri("http://localhost")
            .WithClientName("Passenger")
            .WithClientVersion(Product.Version)
            .WithHttpClientFactory(new Clients(OutboundHttp.Client(TimeSpan.FromSeconds(60), 4 * 1024 * 1024, to: Routed)))
            // Its errors only, which name no person (MSAL's own PII logging off).
            .WithLogging((_, message, _) => IdeLog.Write(IdeLog.Ide, $"Microsoft Entra ID sign-in: {ContainerSecrets.InSaid(message)}"), LogLevel.Error, enablePiiLogging: false,
                enableDefaultPlatformLogging: false);
        IPublicClientApplication app = building.Build();
        app.UserTokenCache.SetBeforeAccess(Load);
        app.UserTokenCache.SetAfterAccess(Keep);
        return app;
    }

    /// <summary>Reads the kept sign-ins into MSAL's cache once, as the first token is asked.</summary>
    private static void Load(TokenCacheNotificationArgs args)
    {
        lock (gate)
        {
            if (read)
            {
                return;
            }
            read = true;
            if (cache.Read() is { } kept)
            {
                args.TokenCache.DeserializeMsalV3(Encoding.UTF8.GetBytes(kept));
            }
        }
    }

    /// <summary>Keeps the sign-ins as they change, their accounts and refresh tokens alone (access tokens last an hour, and are
    /// asked again). Windows needs pieces to fit Credential Manager; macOS and Linux keep one item.</summary>
    private static void Keep(TokenCacheNotificationArgs args)
    {
        if (!args.HasStateChanged)
        {
            return;
        }
        lock (gate)
        {
            cache.Keep(Encoding.UTF8.GetString(args.TokenCache.SerializeMsalV3()));
        }
    }

    /// <summary>A request to Entra or Azure Resource Manager sent to the stand-in, at the same path.</summary>
    private static Uri Routed(Uri asked) =>
        StandIn is { } standIn && Hosts.Contains(asked.Host, StringComparer.OrdinalIgnoreCase) ? new Uri(standIn, asked.PathAndQuery) : asked;

    /// <summary>MSAL's requests through Passenger's own client.</summary>
    private sealed class Clients(HttpClient client) : IMsalHttpClientFactory
    {
        public HttpClient GetHttpClient() => client;
    }
}

/// <summary>An Entra ID account with no sign-in that holds, or none signed in: the person signs in.</summary>
public sealed class AzureSignInNeededException(string? account) : IOException(Refusals.AzureSignInNeeded(account).English), IWordedFailure
{
    public string? Account { get; } = account;

    public Words Why => Refusals.AzureSignInNeeded(Account);
}
