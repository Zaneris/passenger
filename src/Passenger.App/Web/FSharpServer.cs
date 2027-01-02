using System.Diagnostics;
using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.App.Web;

/// <summary>F#'s language server, FsAutoComplete, carried under fsautocomplete/ beside the app (FSharpServer.targets) and run
/// on the dotnet the folder's projects take, only in a folder trusted, as it loads every project under the folder through
/// MSBuild, which runs their code. It finds and loads them itself, keeps its state in Passenger's cache rather than the
/// folder, colours nothing (the grammar does), and formats through the Fantomas the folder's tool manifest or the person
/// installed, which Passenger never installs.</summary>
internal static class FSharpServer
{
    /// <summary>The server's assembly as the app carries it.</summary>
    public static string Carried => Path.Combine(AppContext.BaseDirectory, "fsautocomplete", "fsautocomplete.dll");

    /// <summary>The folders the server's own search for projects passes over: Git's, a project's build output and the
    /// dependencies a package manager fetched (<see cref="ProjectFolders.Passed"/>), and Paket's and Fable's.</summary>
    private static readonly string[] Excluded = [".git", .. ProjectFolders.Passed.Names.Order(StringComparer.Ordinal), "packages", "paket-files", ".fable"];

    /// <summary>The server for <paramref name="folder"/>, connected and initialized; a <see cref="ServerUnavailable"/> where the
    /// folder is not <paramref name="trusted"/>, the app lacks it, or the folder's .NET has none it runs on.</summary>
    public static async Task<LanguageSession> StartAsync(string folder, bool trusted, string state, string logFolder, CancellationToken cancel)
    {
        if (!trusted)
        {
            throw new ServerUnavailable(Refusals.Untrusted, WebWords.FolderNotTrusted);
        }
        if (!File.Exists(Carried))
        {
            throw new ServerUnavailable(WebWords.ServerMissingFromApp(Carried), WebWords.ServerMissing);
        }
        string root = await BackgroundWork.Run(() => RootOf(folder), cancel);
        Directory.CreateDirectory(state);
        Directory.CreateDirectory(logFolder);
        ProcessStartInfo process = ChildProcesses.ConservingMemory(ChildProcesses.NamingDotnet(
            ChildProcesses.DotnetCommand([Carried, "--state-directory", state], folder), folder));
        // Its runtime configuration asks for the server collector, which holds several times the live heap and never gives it back.
        process.Environment.TryAdd(RuntimeVariables.GcServer, "0");
        // Set but empty, which .NET reads as not set, it has the server ask the disk for a folder of no name and end.
        if (process.Environment.TryGetValue(RuntimeVariables.Root, out string? named) && string.IsNullOrEmpty(named))
        {
            process.Environment[RuntimeVariables.Root] = root;
        }
        object settings = Settings(root);
        ServerStart start = new(process, folder, logFolder, ClientCapabilities.Web, settings)
        {
            Configuration = section => section is null or "FSharp" ? settings : null,
            // Its first push for a text may hold what it parsed alone, none of the type errors that follow.
            Pushes = new PushPace(EachText: false, TimeSpan.Zero, SaysWhenDone: true),
        };
        LanguageSession session = await LanguageSession.StartAsync(start, cancel);
        try
        {
            // Its settings section, which it reads from here once it runs, else it falls back to its defaults.
            await session.Server.NotifyAsync(LspMethods.DidChangeConfiguration, new { settings = new { FSharp = settings } });
        }
        catch
        {
            // Not held: a start that failed ends in its own time.
            IdeErrors.Observe(BackgroundWork.Unheld(() => session.DisposeAsync().AsTask()));
            throw;
        }
        return session;
    }

    /// <summary>What the server is told as it starts and again once it has: the projects under the folder found and loaded
    /// by itself, on the folder's .NET; completion with keywords, hints of inferred types and parameter names, its own
    /// analyzers of unused code and names; nothing that writes into the folder, runs third-party analyzers, or shows code
    /// lenses Passenger has no place for.</summary>
    public static object Settings(string root) => new
    {
        automaticWorkspaceInit = true,
        workspaceModePeekDeepLevel = 4,
        excludeProjectDirectories = Excluded,
        keywordsAutocomplete = true,
        externalAutocomplete = false,
        linter = false,
        unusedOpensAnalyzer = true,
        unusedDeclarationsAnalyzer = true,
        simplifyNameAnalyzer = true,
        resolveNamespaces = true,
        enableAnalyzers = false,
        recordStubGeneration = true,
        unionCaseStubGeneration = true,
        interfaceStubGeneration = true,
        generateBinlog = false,
        dotNetRoot = root,
        inlayHints = new { enabled = true, typeAnnotations = true, parameterNames = true, disableLongTooltip = true },
        lineLens = new { enabled = "never", prefix = string.Empty },
        codeLenses = new { signature = new { enabled = false }, references = new { enabled = false } },
        pipelineHints = new { enabled = false },
    };

    /// <summary>The folder's .NET installation, holding a runtime the server runs on (its own major or a later one, as it rolls
    /// forward); a <see cref="ServerUnavailable"/> where the folder takes none, or none of its runtimes serves.</summary>
    private static string RootOf(string folder)
    {
        string root;
        try
        {
            root = Dotnet.Root(folder);
        }
        catch (DotnetMissingException missing)
        {
            throw new ServerUnavailable(missing.Why, WebWords.NoDotnet);
        }
        string needs = RuntimeConfig.Read(Carried)?.VersionOf("Microsoft.NETCore.App") ?? "10.0.0";
        if (!DotnetInstallation.Read(root).Runtimes.Any(runtime => DotnetInstallation.Serves(runtime, needs, anyMajor: true)))
        {
            string major = needs.Split('.')[0];
            throw new ServerUnavailable(WebWords.FSharpNeedsDotnet(major, PathNames.Shown(root, null)), WebWords.NeedsDotnet(major));
        }
        return root;
    }
}
