using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Passenger.App.Aspire;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>The SDK's own browser refresh for a web app debugged with Hot Reload, keeping its open pages up as dotnet watch
/// does: the SDK's middleware (Microsoft.AspNetCore.Watch.BrowserRefresh) of the SDK the app builds with, loaded into the app
/// as a startup hook and hosting startup, has its browser client, the SDK's too, connect to Passenger. A stylesheet the app
/// serves changed (its own, or a referenced project's, a Razor class library's) is applied in the page with no reload (a
/// component's scoped CSS bundled again by its project first), any other static file changed reloads the page, and an update
/// applied goes to the pages' own .NET code, then refreshes them. Before .NET 11 the page connects to Passenger's own
/// WebSocket and encrypts its secret with Passenger's key; from 11 the app forwards it, and Passenger proves itself with the
/// key the app's build made. Never waited on by the program.</summary>
public sealed class BrowserRefresh : IDisposable
{
    /// <summary>The middleware's file, under the SDK's dotnet-watch tool.</summary>
    private const string Middleware = "Microsoft.AspNetCore.Watch.BrowserRefresh.dll";

    /// <summary>The private half of the key a build makes beside the browser tools it serves.</summary>
    private const string PrivateKey = "browser-tools-key.private.json";

    /// <summary>Where the app forwards the page's requests from .NET 11, and what it asks there.</summary>
    private const string Routes = "/_framework/dotnet-browser-tools";
    private const string Settings = Routes + "/hot-reload-settings.json";
    private const string ClearCache = Routes + "/clear-cache";
    private const string Connect = Routes + "/connect";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource closing = new();
    private readonly List<Page> pages = [];

    /// <summary>The updates the pages' .NET code has been sent, in order, which a page that comes later is given as it begins.</summary>
    private readonly List<SentUpdate> updates = [];

    /// <summary>An update by its number, the same from every page: the app keeps one of each number a page hands on.</summary>
    private sealed record SentUpdate(int Number, IReadOnlyList<BrowserDelta> Deltas);

    /// <summary>How many of <see cref="updates"/> every page there was has answered: before .NET 11, those the app has to give a
    /// page that comes later.</summary>
    private int handedOn;
    private readonly SemaphoreSlim telling = new(1, 1);
    private readonly ToldFiles told = new();
    private ((DateTime Written, long Length) Stamp, DevelopmentAssets? Assets)? served;
    private readonly RSA? own;
    private readonly string? keyFile;
    private readonly string project;
    private readonly WebBuild build;

    private BrowserRefresh(string project, WebBuild build, RSA? own, string? keyFile)
    {
        this.project = project;
        this.build = build;
        this.own = own;
        this.keyFile = keyFile;
        listener.Start();
        // Not held: it serves as long as the program runs, which nothing drawn waits for.
        IdeErrors.Observe(BackgroundWork.Unheld(AcceptAsync));
    }

    /// <summary>Says a line where the program's output is: what each change came to in the browser; set by the session's tab.</summary>
    public Action<Words, bool>? Says { get; set; }

    /// <summary>Whether <see cref="Says"/> was told of a page no update reaches, which it is once.</summary>
    private bool saidUnreached;

    /// <summary>A page that came could not take the updates sent before it, so it runs the code as built; raised on any thread.</summary>
    public Action? Missed { get; set; }

    /// <summary>The refresh for a web app's plan and the plan that loads the SDK's middleware into it, read off the window's
    /// thread; or, where the browser cannot be kept up, null and why (the SDK with no browser refresh, a build that made no
    /// browser tools or lost their key, an app on a .NET older than the middleware's 6); null and nothing said for any other
    /// program.</summary>
    public static async Task<(BrowserRefresh? Refresh, LaunchPlan Plan, Words? Said)> ForAsync(LaunchPlan plan)
    {
        if (plan.Web is not { } web || plan.Project is not { } project)
        {
            return (null, plan, null);
        }
        string name = Path.GetFileNameWithoutExtension(project);
        if (plan.RunsOn is { } framework && FrameworkNames.Major(framework) is < 6)
        {
            return (null, plan, DebuggingWords.BrowserUnkeptOldRuntime(name, framework));
        }
        if (!plan.TakesHooks())
        {
            return (null, plan, LaunchWords.BuiltWithoutHooks(without: "browser", program: name));
        }
        (string? middleware, bool? forwarded) = await BackgroundWork.Run(() => MiddlewareOf(web.Sdk));
        if (middleware is null || forwarded is null)
        {
            return (null, plan, middleware is null ? DebuggingWords.BrowserUnkeptNoRefresh(Path.GetFileName(web.Sdk), name)
                : DebuggingWords.BrowserUnkeptOtherRefresh(Path.GetFileName(web.Sdk), name));
        }
        string? keyFile = null;
        if (forwarded == true)
        {
            (string? tools, bool keyed) = await BackgroundWork.Run(() => BrowserToolsOf(web.Intermediate));
            if (tools is null)
            {
                return (null, plan, DebuggingWords.BrowserUnkeptNoTools(name));
            }
            keyFile = Path.Combine(tools, PrivateKey);
            if (!keyed)
            {
                return (null, plan, DebuggingWords.BrowserUnkeptKeyGone(name, PathNames.Shown(keyFile, Path.GetDirectoryName(project))));
            }
        }
        BrowserRefresh refresh = new(project, web, forwarded == true ? null : RSA.Create(2048), keyFile);
        string address = string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{((IPEndPoint)refresh.listener.LocalEndpoint).Port}");
        Dictionary<string, string> environment = new(plan.Environment)
        {
            [RuntimeVariables.StartupHooks] = StartupHooks.First(plan.Environment, middleware),
            [AspNetCoreVariables.HostingStartupAssemblies] = First(plan.Environment, AspNetCoreVariables.HostingStartupAssemblies, Path.GetFileNameWithoutExtension(Middleware), ';'),
        };
        if (refresh.own is { } key)
        {
            environment[AspNetCoreVariables.AutoReloadEndpoint] = $"ws://{address}";
            environment[AspNetCoreVariables.AutoReloadKey] = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        }
        else
        {
            environment[AspNetCoreVariables.AutoReloadProvider] = $"http://{address}/";
        }
        return (refresh, plan with { Environment = environment }, null);
    }

    /// <summary>Where the browser tools the app's build made for its pages are, as the build's own map of what the app serves
    /// says (a Blazor Web App's are its WebAssembly client's), and whether the key made with them is there; no folder where
    /// the build made none, or wrote no map.</summary>
    private static (string? Folder, bool Keyed) BrowserToolsOf(string intermediate)
    {
        byte[] manifest;
        try
        {
            manifest = File.ReadAllBytes(Path.Combine(intermediate, DevelopmentAssets.FileName));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, false);
        }
        return DevelopmentAssets.Read(manifest)?.BrowserTools is { } folder ? (folder, File.Exists(Path.Combine(folder, PrivateKey))) : (null, false);
    }

    /// <summary>A list variable with <paramref name="first"/> first, the values the program's environment gives (else
    /// Passenger's) after it.</summary>
    private static string First(IReadOnlyDictionary<string, string> environment, string variable, string first, char separator)
    {
        string? others = environment.TryGetValue(variable, out string? given) ? given : Environment.GetEnvironmentVariable(variable);
        return others is { Length: > 0 } ? $"{first}{separator}{others}" : first;
    }

    /// <summary>The SDK's middleware and whether it is the one the app forwards to Passenger (.NET 11's), by the variable it
    /// reads; neither where the SDK has none, and no way where it reads neither.</summary>
    internal static (string? Path, bool? Forwarded) MiddlewareOf(string sdk)
    {
        string tools = Path.Combine(sdk, "DotnetTools", "dotnet-watch");
        string? middleware;
        byte[] read;
        try
        {
            middleware = Directory.Exists(tools) ? Directory.EnumerateFiles(tools, Middleware, SearchOption.AllDirectories).FirstOrDefault() : null;
            if (middleware is null)
            {
                return (null, null);
            }
            read = File.ReadAllBytes(middleware);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, null);
        }
        return (middleware, Reads(read, AspNetCoreVariables.AutoReloadProvider) ? true : Reads(read, AspNetCoreVariables.AutoReloadEndpoint) ? false : null);
    }

    /// <summary>Whether an assembly's strings hold a name, as its user strings keep it (UTF-16).</summary>
    internal static bool Reads(ReadOnlySpan<byte> assembly, string name) => assembly.IndexOf(Encoding.Unicode.GetBytes(name)) >= 0;

    /// <summary>Files changed on disk, told to the pages off the window's thread, one change at a time: each file the app serves,
    /// as its build's map of what it serves names it, a stylesheet applied in place and anything else reloading them, and a
    /// component's scoped CSS, written or deleted, bundled again by its project first, the app's or one it references; a file
    /// unchanged since it was told is passed over.</summary>
    public void Changed(IEnumerable<string> paths)
    {
        UiThread.Check();
        string[] changed = [.. paths];
        if (changed.Length > 0)
        {
            IdeErrors.Observe(BackgroundWork.Run(() => TellAsync(changed)));
        }
    }

    /// <summary>Whether a file is a component's or a page's scoped CSS, which its build bundles.</summary>
    internal static bool IsScopedCss(string path) =>
        path.EndsWith(".razor.css", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".cshtml.css", StringComparison.OrdinalIgnoreCase);

    /// <summary>An update applied to the app: its pages refreshed as the SDK refreshes them (a Blazor page renders again,
    /// any other reloads).</summary>
    public void Updated()
    {
        UiThread.Check();
        IdeErrors.Observe(BackgroundWork.Run(() => SendAsync(new { Type = "RefreshBrowser" })));
    }

    /// <summary>An update sent to the .NET code of every page connected, each answering what became of it: how many run it
    /// now (their agent says what it did; one that has not started its .NET code says nothing, and takes it as it starts),
    /// and why, where one could not. A page that comes later is given it too: from .NET 11 by Passenger as it begins; before,
    /// by the app, to which each page that heard it handed it on, so with none connected it is refused. Only a page that gave
    /// its secret is sent code (<see cref="Page.TakesCode"/>); the first update one of the others goes without says so.</summary>
    public async Task<BrowserTook> ApplyAsync(IReadOnlyList<BrowserDelta> deltas)
    {
        Page[] open;
        SentUpdate update;
        bool unproved, say;
        lock (pages)
        {
            update = new SentUpdate(updates.Count, deltas);
            updates.Add(update);
            open = [.. pages.Where(page => page.TakesCode)];
            unproved = pages.Count > open.Length;
            say = unproved && !saidUnreached;
            saidUnreached |= unproved;
        }
        if (say)
        {
            Say(DebuggingWords.PageTakesNoCode, true);
        }
        if (open.Length == 0 && keyFile is null)
        {
            return new BrowserTook(0, $"{(unproved ? "no page open takes code" : "no page is open to take it")}, and one opened later is served the code as built");
        }
        PageTook[] took = await Task.WhenAll(open.Select(page => page.ApplyAsync([update], closing.Token)));
        lock (pages)
        {
            handedOn++;
        }
        // Before .NET 11 only a page that answered has handed the update on to the app, for the pages after it.
        string? unheard = keyFile is null && took.All(t => t.Gone) ? "every page went before it answered, and one opened later is served the code as built" : null;
        return new BrowserTook(took.Count(t => t.Ran), took.Select(t => t.Refused).FirstOrDefault(r => r is not null) ?? unheard);
    }

    private async Task TellAsync(IReadOnlyList<string> changed)
    {
        try
        {
            await telling.WaitAsync(closing.Token);
            try
            {
                await TellEachAsync(changed);
            }
            finally
            {
                telling.Release();
            }
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested)
        {
            // The session ended: no page is left to tell.
        }
    }

    private async Task TellEachAsync(IReadOnlyList<string> changed)
    {
        DevelopmentAssets? assets = Served();
        string app = Path.GetFileNameWithoutExtension(project);
        List<string> urls = [];
        List<(string Project, string? Framework)> scoped = [];
        HashSet<string> lostSheet = new(PathNames.Comparer);
        foreach (string path in changed)
        {
            if (IsScopedCss(path))
            {
                if (ProjectOf(path) is { } owner && told.WrittenOrGone(path))
                {
                    if (!scoped.Contains(owner))
                    {
                        scoped.Add(owner);
                    }
                    if (!File.Exists(path))
                    {
                        lostSheet.Add(owner.Project);
                    }
                }
            }
            else if (UrlOf(assets, path) is { } url && told.Written(path) && !urls.Contains(url))
            {
                urls.Add(url);
            }
        }
        foreach ((string bundled, string? framework) in scoped)
        {
            string name = Path.GetFileNameWithoutExtension(bundled);
            bool own = PathNames.Same(bundled, project);
            if ((own ? $"{name}.styles.css" : assets?.BundleUrlOf(bundled)) is not { } url)
            {
                Say(DebuggingWords.ScopedCssNotTaken(name, app), true);
            }
            else if (await BundleAsync(bundled, own ? null : framework, own, lostSheet.Contains(bundled) ? assets?.BundleFileOf(bundled, own) : null) is { } failed)
            {
                Say(DebuggingWords.ScopedCssUnbundled(name, failed), true);
            }
            else
            {
                urls.Add(url);
            }
        }
        foreach (string url in urls)
        {
            int reached = await SendAsync(new { Type = "UpdateStaticFile", Path = url });
            bool css = url.EndsWith(".css", StringComparison.OrdinalIgnoreCase);
            Say(reached == 0 ? DebuggingWords.StaticFileNoPage(url, css ? "css" : "other")
                : css ? DebuggingWords.StaticCssApplied(url, reached) : DebuggingWords.StaticFileReloaded(url, reached), false);
        }
    }

    /// <summary>The app's map of what it serves as its build last wrote it, read again once a build has written it since;
    /// null where its build wrote none.</summary>
    private DevelopmentAssets? Served()
    {
        FileInfo manifest = new(Path.Combine(build.Intermediate, DevelopmentAssets.FileName));
        try
        {
            if (!manifest.Exists)
            {
                return null;
            }
            (DateTime, long) stamp = (manifest.LastWriteTimeUtc, manifest.Length);
            if (served is { } last && last.Stamp == stamp)
            {
                return last.Assets;
            }
            DevelopmentAssets? read = DevelopmentAssets.Read(File.ReadAllBytes(manifest.FullName));
            served = (stamp, read);
            return read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return served?.Assets;
        }
    }

    /// <summary>The URL the app serves a file at, as its build's map says, else a file come since in its own wwwroot by its
    /// place there; null for a file it does not serve.</summary>
    private string? UrlOf(DevelopmentAssets? assets, string path)
    {
        if (assets?.UrlOf(path) is { } url)
        {
            return url;
        }
        string root = Path.Combine(Path.GetDirectoryName(project)!, "wwwroot");
        return PathNames.IsUnder(path, root) ? PathNames.Relative(path, root) : null;
    }

    /// <summary>The project a file is one of its own of (<see cref="ProjectFolders.Holds"/>), of the app's own and those it
    /// references, the innermost; none for a file of none, or of a project's build output.</summary>
    private (string Project, string? Framework)? ProjectOf(string path)
    {
        (string Project, string? Framework)? found = null;
        foreach ((string Project, string? Framework) each in (IEnumerable<(string, string?)>)[(project, null), .. build.Referenced])
        {
            if (ProjectFolders.Holds(Path.GetDirectoryName(each.Project)!, path)
                && (found is not { } inner || each.Project.Length > inner.Project.Length))
            {
                found = each;
            }
        }
        return found;
    }

    /// <summary>A project's scoped CSS bundled again by its build's own targets, with no compile, the app's as its build is
    /// given, one it references for its own framework: null once done, else why not. Where a sheet of it went, the bundle the
    /// app serves is emptied first: those targets write it whole from what is left, and with no sheet left they write none,
    /// which would keep the rules of the last. What it held is put back unless the targets ran.</summary>
    private async Task<string?> BundleAsync(string bundled, string? framework, bool own, string? emptied)
    {
        // The app's own is built for the framework its build is given; another, for its own.
        string? chosen = framework ?? (own ? build.Properties.FirstOrDefault(p => p.Key.Equals(MSBuildNames.TargetFramework, StringComparison.OrdinalIgnoreCase)).Value : null);
        MSBuildQuestion targets = new([MSBuildNames.GenerateComputedBuildStaticWebAssets, MSBuildNames.ResolveReferencedProjectsStaticWebAssets]) { Quiet = true };
        System.Diagnostics.ProcessStartInfo start;
        try
        {
            start = MSBuildQuestions.Command(bundled, chosen, build.Properties, targets);
        }
        catch (UntrustedFolderException untrusted)
        {
            return untrusted.Message;
        }
        byte[]? held = emptied is not null ? Emptied(emptied) : null;
        bool ran = false;
        try
        {
            ChildResult made = await ChildProcesses.RunAsync(start, cancel: closing.Token);
            ran = made.Succeeded;
            return ran ? null : $"{made.Output}{made.Error}".Trim() is { Length: > 0 } said ? said : ExitCodes.Said(made.ExitCode);
        }
        finally
        {
            if (!ran && held is not null)
            {
                Filled(emptied!, held);
            }
        }
    }

    /// <summary>A bundle emptied, and what it held; null where it could not be, which leaves it as it was.</summary>
    private static byte[]? Emptied(string bundle)
    {
        try
        {
            byte[] held = File.ReadAllBytes(bundle);
            AtomicFile.Write(bundle, []);
            return held;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What a bundle held put back.</summary>
    private static void Filled(string bundle, byte[] held)
    {
        try
        {
            AtomicFile.Write(bundle, held);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The app holds it: the next bundling writes it whole.
        }
    }

    private void Say(Words line, bool error) => UiThread.Post(() => Says?.Invoke(line, error));

    /// <summary>A message sent to every page connected: how many it reached.</summary>
    private async Task<int> SendAsync<T>(T message)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(message, Json);
        Page[] open;
        lock (pages)
        {
            open = [.. pages];
        }
        int reached = 0;
        foreach (Page page in open)
        {
            reached += await page.SendAsync(bytes, closing.Token) ? 1 : 0;
        }
        return reached;
    }

    private Task AcceptAsync() =>
        Accepting.EachAsync(stop => listener.AcceptTcpClientAsync(stop), Serve, listener.Stop, "Hot Reload's browser refresh server", closing.Token);

    // Not held: a page's connection lasts as long as the page, which nothing drawn waits for.
    private void Serve(TcpClient client) => IdeErrors.Observe(BackgroundWork.Unheld(() => ServeAsync(client)));

    /// <summary>One request: from .NET 11 the app's forwarded settings, cache clearing and connection; before, the page's
    /// connection alone.</summary>
    private async Task ServeAsync(TcpClient client)
    {
        await using AspireExecutionConnection connection = new(client, closing.Token);
        try
        {
            await connection.ReadHeadAsync();
            connection.ResponseHeaders["Cache-Control"] = "no-store";
            if (connection.Method != "GET")
            {
                connection.StatusCode = 405;
            }
            else if (keyFile is null || connection.Path == Connect)
            {
                await ConnectAsync(connection);
            }
            else if (connection.Path == Settings)
            {
                connection.ResponseHeaders["Content-Type"] = "application/json";
                await connection.WriteResponseAsync("{ \"hotReload\": true }"u8.ToArray());
            }
            else if (connection.Path == ClearCache)
            {
                connection.ResponseHeaders["Clear-Site-Data"] = "\"cache\"";
                connection.StatusCode = 204;
            }
            else
            {
                connection.StatusCode = 404;
            }
            await connection.WriteResponseAsync([]);
            await connection.CloseAsync();
        }
        catch (AspireExecutionConnection.RequestException refused)
        {
            connection.StatusCode = refused.StatusCode;
            await Answered(connection.WriteResponseAsync([]));
        }
        catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException or OperationCanceledException or WebSocketException)
        {
            // The page, the app or the session went.
        }
    }

    private static async Task Answered(Task answer)
    {
        try
        {
            await answer;
        }
        catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The peer went before its refusal.
        }
    }

    /// <summary>A page's connection, from this machine's pages alone: its secret, encrypted with the key it was given, read
    /// back for it (from .NET 11 sent first, the page answering before it hears anything else), then held until it goes. One
    /// that names none, which before .NET 11 a browser without the means to encrypt does, is refreshed and sent no code: any
    /// program of this machine may connect so.</summary>
    private async Task ConnectAsync(AspireExecutionConnection connection)
    {
        if (!connection.IsWebSocketRequest())
        {
            connection.StatusCode = 400;
            return;
        }
        if (!Uri.TryCreate(connection.Header("Origin").FirstOrDefault(), UriKind.Absolute, out Uri? origin) || !WebAddress.OnThisMachine(origin))
        {
            connection.StatusCode = 403;
            return;
        }
        string[] asked = [.. connection.Header("Sec-WebSocket-Protocol").SelectMany(p => p.Split(',')).Select(p => p.Trim()).Where(p => p.Length > 0)];
        string? secret = asked is [{ } encrypted] ? Decrypted(WebUtility.UrlDecode(encrypted)) : null;
        if (secret is null && (keyFile is not null || asked.Length > 0))
        {
            connection.StatusCode = 400;
            return;
        }
        using WebSocket socket = await connection.AcceptWebSocketAsync(asked is [{ } protocol] ? protocol : null);
        Page page = new(socket, secret);
        int given = 0;
        if (keyFile is not null)
        {
            SentUpdate[] before = Since(0);
            if (await page.InitializedAsync(before, closing.Token) is not { } began)
            {
                return;
            }
            given = before.Length;
            if (began.Refused is { } why && given > 0)
            {
                Unapplied(why);
            }
        }
        else
        {
            // The app itself gives a page the updates its pages handed on.
            lock (pages)
            {
                given = handedOn;
            }
        }
        Task held = page.HeldAsync(closing.Token);
        try
        {
            // An update sent as the page began is given it next, then every one as it is sent.
            while (!Joined(page, page.TakesCode ? given : null))
            {
                SentUpdate[] more = Since(given);
                given += more.Length;
                if ((await page.ApplyAsync(more, closing.Token)).Refused is { } why)
                {
                    Unapplied(why);
                }
            }
            await held;
        }
        finally
        {
            lock (pages)
            {
                pages.Remove(page);
            }
        }
    }

    /// <summary>The updates sent from the one at <paramref name="first"/>.</summary>
    private SentUpdate[] Since(int first)
    {
        lock (pages)
        {
            return [.. updates.Skip(first)];
        }
    }

    /// <summary>A page joins those told of every change, unless an update was sent past the <paramref name="given"/> it has,
    /// null for one that takes none.</summary>
    private bool Joined(Page page, int? given)
    {
        lock (pages)
        {
            if (given < updates.Count)
            {
                return false;
            }
            pages.Add(page);
            return true;
        }
    }

    private void Unapplied(string why)
    {
        IdeLog.Write(IdeLog.Debugger, $"Hot Reload: a page opened later did not take the updates before it: {why}");
        Missed?.Invoke();
    }

    /// <summary>A page's secret, decrypted with Passenger's key, else the key the app's build made, read as each page comes
    /// (a build since may have made another): base64, as the page keeps it; null when it does not decrypt.</summary>
    private string? Decrypted(string encrypted)
    {
        try
        {
            using RSA? built = own is null ? BuiltKey() : null;
            return (own ?? built) is { } key ? Convert.ToBase64String(key.Decrypt(Convert.FromBase64String(encrypted), RSAEncryptionPadding.OaepSHA256)) : null;
        }
        catch (Exception error) when (error is FormatException or CryptographicException)
        {
            return null;
        }
    }

    /// <summary>The private half of the key the app's build made (<c>browser-tools-key.private.json</c>: its RSA parameters,
    /// base64); null where it is not there or does not read.</summary>
    private RSA? BuiltKey()
    {
        try
        {
            using JsonDocument read = Utf8Json.Read(File.ReadAllBytes(keyFile!));
            if (JsonMembers.Object(read.RootElement, "parameters") is not { } parameters)
            {
                return null;
            }
            byte[] Part(string name) => Convert.FromBase64String(JsonMembers.Text(parameters, name) ?? throw new FormatException());
            RSA key = RSA.Create();
            key.ImportParameters(new RSAParameters
            {
                Modulus = Part("modulus"), Exponent = Part("exponent"), D = Part("d"), P = Part("p"), Q = Part("q"), DP = Part("dp"), DQ = Part("dq"), InverseQ = Part("inverseQ"),
            });
            return key;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or FormatException or CryptographicException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        closing.Cancel();
        listener.Dispose();
        own?.Dispose();
    }

    /// <summary>What a page made of updates: whether its .NET code runs them now, why not where it could not take them, and
    /// whether it went before it said.</summary>
    private sealed record PageTook(bool Ran, string? Refused, bool Gone = false);

    /// <summary>A page connected, its sends one at a time, and its secret, which each update it takes proves Passenger by.</summary>
    private sealed class Page(WebSocket socket, string? secret)
    {
        /// <summary>How the SDK's agent marks an error in what it says of an update, and the level that has it say all it did.</summary>
        private const int ErrorSeverity = 2;
        private const int SaysAll = 1;

        private readonly SemaphoreSlim sending = new(1, 1);
        private readonly SemaphoreSlim asking = new(1, 1);
        private TaskCompletionSource<string?>? asked;

        /// <summary>Whether it gave its secret, without which it may be any program's connection, and is sent no code.</summary>
        public bool TakesCode => secret is not null;

        /// <summary>Updates given the page in order, and what it made of them; one gone meanwhile took none and refused none.</summary>
        public async Task<PageTook> ApplyAsync(IReadOnlyList<SentUpdate> updates, CancellationToken cancel)
        {
            bool ran = false;
            foreach (SentUpdate update in updates)
            {
                PageTook took = await ApplyAsync(update, cancel);
                if (took.Refused is not null || took.Gone)
                {
                    return took;
                }
                ran |= took.Ran;
            }
            return new PageTook(ran, null);
        }

        private async Task<PageTook> ApplyAsync(SentUpdate update, CancellationToken cancel)
        {
            await asking.WaitAsync(cancel);
            try
            {
                TaskCompletionSource<string?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Volatile.Write(ref asked, answer);
                byte[] message = JsonSerializer.SerializeToUtf8Bytes(
                    new { Type = "ApplyManagedCodeUpdates", SharedSecret = secret, UpdateId = update.Number, update.Deltas, ResponseLoggingLevel = SaysAll }, Json);
                if (!await SendAsync(message, cancel))
                {
                    return new PageTook(false, null, Gone: true);
                }
                return await answer.Task.WaitAsync(cancel) is { } said ? Read(said) : new PageTook(false, null, Gone: true);
            }
            catch (OperationCanceledException)
            {
                return new PageTook(false, null, Gone: true);
            }
            finally
            {
                Volatile.Write(ref asked, null);
                asking.Release();
            }
        }

        /// <summary>A page's answer to an update: refused where it failed or its agent logged an error; run where its agent said
        /// what it did.</summary>
        private static PageTook Read(string answer)
        {
            try
            {
                using JsonDocument read = JsonDocument.Parse(answer);
                List<(int? Severity, string? Said)> log = [.. JsonMembers.Items(read.RootElement, "log").Select(e => (JsonMembers.Number(e, "severity"), JsonMembers.Text(e, "message")))];
                bool ran = log.Any(entry => entry.Severity == 0);
                // A warning alone is the page's own, that its agent never came: one beside what the agent did is of an update handler.
                string? refused = log.Where(entry => entry.Severity >= (ran ? ErrorSeverity : 1)).Select(entry => entry.Said).FirstOrDefault();
                return refused is not null || JsonMembers.Bool(read.RootElement, "success") != true ? new PageTook(false, refused ?? "a page could not apply it")
                    : new PageTook(ran, null);
            }
            catch (JsonException)
            {
                return new PageTook(false, "a page's answer does not read");
            }
        }

        /// <summary>From .NET 11, the session begun as the SDK begins it: the page's secret given back with the updates sent
        /// before it, and the page's answer, what it made of them; null where the session did not begin.</summary>
        public async Task<PageTook?> InitializedAsync(IReadOnlyList<SentUpdate> before, CancellationToken cancel)
        {
            if (!await SendAsync(JsonSerializer.SerializeToUtf8Bytes(
                new { Type = "InitializeSession", SharedSecret = secret, Updates = before.Select(update => new { update.Deltas, ResponseLoggingLevel = SaysAll }) }, Json), cancel))
            {
                return null;
            }
            byte[] buffer = new byte[16 * 1024];
            using MemoryStream answer = new();
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer, cancel);
                if (part.MessageType == WebSocketMessageType.Close || answer.Length + part.Count > MostSaid)
                {
                    return null;
                }
                answer.Write(buffer, 0, part.Count);
            }
            while (!part.EndOfMessage);
            return Read(Encoding.UTF8.GetString(answer.ToArray()));
        }

        /// <summary>The longest a page's message is read.</summary>
        private const int MostSaid = 1024 * 1024;

        /// <summary>Whether a message reached the page.</summary>
        public async Task<bool> SendAsync(byte[] message, CancellationToken cancel)
        {
            try
            {
                await sending.WaitAsync(cancel);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            try
            {
                await socket.SendAsync(message, WebSocketMessageType.Text, true, cancel);
                return true;
            }
            catch (Exception error) when (error is WebSocketException or IOException or ObjectDisposedException or OperationCanceledException)
            {
                return false;
            }
            finally
            {
                sending.Release();
            }
        }

        /// <summary>What the page says read until it goes: the answer to the update it was last given; anything else is passed over.</summary>
        public async Task HeldAsync(CancellationToken cancel)
        {
            byte[] buffer = new byte[16 * 1024];
            using MemoryStream said = new();
            try
            {
                while (socket.State == WebSocketState.Open)
                {
                    WebSocketReceiveResult part = await socket.ReceiveAsync(buffer, cancel);
                    if (part.MessageType == WebSocketMessageType.Close || said.Length + part.Count > MostSaid)
                    {
                        return;
                    }
                    said.Write(buffer, 0, part.Count);
                    if (part.EndOfMessage)
                    {
                        Volatile.Read(ref asked)?.TrySetResult(Encoding.UTF8.GetString(said.GetBuffer(), 0, (int)said.Length));
                        said.SetLength(0);
                    }
                }
            }
            finally
            {
                // Gone: nothing answers what it was asked last.
                Volatile.Read(ref asked)?.TrySetResult(null);
            }
        }
    }
}
