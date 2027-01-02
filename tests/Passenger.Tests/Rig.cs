using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Xunit.v3;

[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(Passenger.Tests.TestApp))]
[assembly: Passenger.Tests.TestsLeaveNothingBehind]
[assembly: AssemblyFixture(typeof(Passenger.Tests.TestRun))]

namespace Passenger.Tests;

/// <summary>The real app on the headless platform a Passenger nobody sees draws on (<see cref="Passenger.App.HeadlessPlatform"/>):
/// drawing with Skia so text measures as it does on a desktop, with the system's hotkeys.</summary>
public static class TestApp
{
    /// <summary>The application's menu as the test's app ended its setup, where macOS's platform takes it before any
    /// window is made, showing Avalonia's own About in place of none.</summary>
    public static NativeMenu? ApplicationMenuAtSetup { get; private set; }

    public static AppBuilder BuildAvaloniaApp() => Passenger.App.HeadlessPlatform.UseHeadlessPlatform(AppBuilder.Configure<Passenger.App.App>())
        .AfterSetup(built =>
        {
            ApplicationMenuAtSetup = NativeMenu.GetMenu(built.Instance!);
            TakeWindowsMenuKeys(built.Instance!);
        });

    /// <summary>Gives the platform, on every system, the keys Avalonia opens and closes a control's menu by on Windows as they
    /// are let go: Shift+F10 beside the menu key, where the headless platform and Linux's have the menu key alone. So a key
    /// pressed in a test is let go as a person's is on Windows, which has the most of them.</summary>
    private static void TakeWindowsMenuKeys(Application app)
    {
        KeyGesture shiftF10 = new(Key.F10, KeyModifiers.Shift);
        List<KeyGesture> keys = app.PlatformSettings!.HotkeyConfiguration.OpenContextMenu;
        if (!keys.Contains(shiftF10))
        {
            keys.Add(shiftF10);
        }
    }
}

/// <summary>What the whole run shares, set before anything reads it and never changed: a folder of the run's own in the
/// system's temporary folder, holding the IDE's state (<c>PASSENGER_SETTINGS</c>: its log, the language servers' logs,
/// the profiler's snapshots; the agents' sockets go in a folder named for it), every test's folders, the shells' history,
/// Godot's and Biome's user folders, and an empty Git configuration in place of the person's and the system's, which every git
/// the tests and the IDE run inherits. So a run never writes to the person's own state, log, history, Godot (<see cref="PersonsGodot"/>) or Biome,
/// an agent of theirs never attaches to a test's window, and a person's commit signing or hooks never reach a test's commit.
/// The folder goes when the run ends; one a run that was killed left goes when the next begins.</summary>
public sealed class TestRun : IAsyncDisposable
{
    internal const string Prefix = "passenger-run-";

    /// <summary>What ends the run's folder's name: Spotlight indexes the system's temporary folder but passes over a folder
    /// so named, so it reads none of a run's thousands of files, nor the stand-in apps whose seals tests break.</summary>
    internal const string Unindexed = ".noindex";

    /// <summary>The run's folder, named for the test process.</summary>
    public static string Root { get; } = Path.Combine(Path.GetTempPath(), Prefix + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) + Unindexed);

    /// <summary>The temporary folder the run started with: the person's own.</summary>
    public static string PersonsTemporary => RunTemporary.Persons;

    /// <summary>The temporary folder (TMPDIR) the run's programs are given on macOS and Linux: each .NET program's runtime
    /// makes its diagnostic socket and its debugger's pipes there, which one killed leaves, so the run's go with the run and
    /// never stay in <see cref="PersonsTemporary"/>. Named short (<see cref="RunTemporary"/>); the person's own where no
    /// folder is short enough, and on Windows, whose pipes go with their process.</summary>
    public static string Temporary { get; } = OperatingSystem.IsWindows() ? PersonsTemporary : RunTemporary.Own() ?? PersonsTemporary;

    /// <summary>MSBuild's switch for the C# compiler server, off for the run's builds on macOS: a server locks its name in
    /// TMPDIR and listens in /tmp, so one started under the run's own <see cref="Temporary"/> takes over the socket of every
    /// other build's on the machine, whose compilations wait 5 s for it once it has ended, and a server of theirs that
    /// answers nothing holds the run's builds for good (#3420).</summary>
    [IdentifierHome]
    public const string SharedCompilationVariable = "UseSharedCompilation";

    /// <summary>Whether the run is a CI runner's (GitHub's): the one kind of machine whose settings a test may change, and
    /// one set up with what the tests need of .NET, so a lack of it fails there where a person's machine skips.</summary>
    public static bool OnRunner => Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

    /// <summary>Why the daemon of Biome's <paramref name="version"/> cannot listen in the run's Biome home, or null where it
    /// can: on macOS its socket lies under that home's Library/Caches, whose path may pass the 103 bytes a socket's path
    /// holds; Linux's cache folder is shorter, and Windows' daemon listens on a pipe.</summary>
    public static string? BiomeSocketUnfit(string version)
    {
        string socket = Path.Combine(Environment.GetEnvironmentVariable(Passenger.App.Web.WebTool.BiomeHomeVariable) ?? string.Empty,
            "Library", "Caches", "dev.biomejs.biome", "biome-daemon", $"biome-socket-{version}");
        return OperatingSystem.IsMacOS() && socket.Length > 103 ? $"Biome's daemon socket in the run's folder, {socket}, is longer than the 103 bytes a socket's path holds" : null;
    }

    /// <summary>The IDE's state folder for the whole run.</summary>
    public static string Settings => Path.Combine(Root, "settings");

    /// <summary>Where the run's IDE finds user secrets in place of the person's own: a project's folder there, by its id, is
    /// what a container run mounts. Laid out as .NET keeps them under APPDATA, so <c>dotnet user-secrets</c> given the run's
    /// (<see cref="AppData"/>) keeps them there too, on every system.</summary>
    public static string UserSecrets => Path.Combine(AppData, "Microsoft", "UserSecrets");

    /// <summary>On macOS and Linux, a secrets file only the person may read and write, as the tools that keep them make each,
    /// and its folder, where asked, only theirs to enter.</summary>
    public static void OnlyThePersons(string file, bool folderToo)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        Assert.True(File.GetUnixFileMode(file) == (UnixFileMode.UserRead | UnixFileMode.UserWrite), $"The secrets file {file} is {File.GetUnixFileMode(file)}, not the person's alone");
        string folder = Path.GetDirectoryName(file)!;
        Assert.True(!folderToo || File.GetUnixFileMode(folder) == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute),
            $"The secrets folder {folder} is {File.GetUnixFileMode(folder)}, not the person's alone to enter");
    }

    /// <summary>The APPDATA a program of the test's own is given for it to keep user secrets where the run's IDE finds them.</summary>
    public static string AppData => Path.Combine(Root, "appdata");

    /// <summary>A user secret kept by <c>dotnet user-secrets set</c> in a terminal, in the run's own folder, as a person keeps one
    /// outside Passenger: once it has ended.</summary>
    public static void SetUserSecret(string id, string key, string value)
    {
        System.Diagnostics.ProcessStartInfo start = ChildProcesses.DotnetCommand(["user-secrets", "set", key, value, "--id", id], Root);
        start.Environment["APPDATA"] = AppData;
        ChildResult set = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(start, limit: TimeSpan.FromMinutes(1).Scaled())), $"dotnet user-secrets to set {key}");
        Assert.True(set.Succeeded, $"dotnet user-secrets set {key} failed: {set.Output}{set.Error}");
    }

    /// <summary>Where the run's IDE finds Aspire's secrets of each environment (what <c>aspire secret set</c> writes) in place
    /// of the person's own, an AppHost's folder there by its UserSecretsId.</summary>
    public static string AspireSecrets => Path.Combine(Root, "aspire-secrets");

    /// <summary>What every wall-clock limit of a test is multiplied by (<see cref="Limits.Scaled"/>): <c>PASSENGER_TEST_TIME_SCALE</c>,
    /// read once, 1 when unset, as on a developer's machine, for whose times each limit is written; CI sets it for each
    /// system from how much slower its runners are. A value that is no number above 0 fails every test of the run, saying
    /// so (<see cref="TestRun()"/>), the run's own clean-up beforehand taking 1.</summary>
    public static double TimeScale => ReadTimeScale.Value.Scale;

    [IdentifierHome]

    public const string TimeScaleVariable = "PASSENGER_TEST_TIME_SCALE";

    /// <summary>A folder the run's test processes share for what each would otherwise make again (a feed, a template hive,
    /// a build of a test's program), named by <c>tools/test-run.py</c> in <see cref="SharedCacheVariable"/>; null where none
    /// is named, each process then making its own.</summary>
    public static string? SharedCache => Environment.GetEnvironmentVariable(SharedCacheVariable) is { Length: > 0 } shared ? shared : null;

    [IdentifierHome]
    public const string SharedCacheVariable = "PASSENGER_TEST_RESTORE_CACHE";

    private static readonly Lazy<(double Scale, string? Problem)> ReadTimeScale = new(() =>
    {
        string? given = Environment.GetEnvironmentVariable(TimeScaleVariable);
        if (string.IsNullOrEmpty(given))
        {
            return (1, null);
        }
        return double.TryParse(given, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out double scale)
            && scale > 0 && double.IsFinite(scale)
            ? (scale, null)
            : (1, $"{TimeScaleVariable} is \"{given}\": it must be a number above 0, such as 1.5, by which every test's time limits are multiplied");
    });

    /// <summary>The run's fixture, made before its first test: a malformed time scale fails each test with why (a module
    /// initializer's exception reaches dotnet test only as "did not return valid JSON").</summary>
    public TestRun()
    {
        if (ReadTimeScale.Value.Problem is { } problem)
        {
            throw new InvalidOperationException(problem);
        }
        MachineNeeds.Tell();
    }

    /// <summary>Where the run's windows look for Discord (<c>PASSENGER_DISCORD_IPC</c>): a place nothing listens.</summary>
    public static string DiscordNowhere => OperatingSystem.IsWindows()
        ? $"{Prefix}{Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)}-discord-ipc"
        : Path.Combine(Root, "discord-ipc");

    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Begin()
    {
        // Before anything is started, which inherits it.
        Nice.Normal();
        MachineNeeds.Begin();
        // No window reads the person's own startup files, for lines an earlier Passenger wrote there.
        ShellPath.HomeStandIn = Path.Combine(Root, "shell-home");
        // What the IDE has in flight is recorded from the first window on, for the quiet wait (Ui.Settle) to wait out.
        Passenger.Core.InFlight.Watched = true;
        // The programs the run starts, by which a failure names one that left its runtime files.
        LeftRuntimeFiles.Watch();
        // Every folder a test opens is trusted, but one it holds to the person's answer (WorkspaceTrust.Ask).
        Passenger.Core.WorkspaceTrust.TrustEverything();
        List<string> ended = [];
        foreach (string left in RunTemporary.Bases().Select(Path.TrimEndingDirectorySeparator).Distinct(StringComparer.Ordinal).SelectMany(under => Directory.EnumerateDirectories(under, "p*")))
        {
            // A run still going has its process; one killed has none, and only an id reused since keeps its folder.
            string name = Path.GetFileName(left);
            string? number = name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..].Replace(Unindexed, string.Empty, StringComparison.Ordinal)
                : name.StartsWith(RunTemporary.Prefix, StringComparison.Ordinal) ? name[RunTemporary.Prefix.Length..]
                : null;
            if (int.TryParse(number, out int id) && (id == Environment.ProcessId || !Processes.IsRunning(id)))
            {
                ended.Add(left);
            }
        }
        // A run killed before its end left its states' own folders in the user's temporary folder too.
        UserTemporary.LetGoOf(ended.SelectMany(StatesUnder));
        foreach (string left in ended)
        {
            TestFolders.Delete(left);
        }
        Directory.CreateDirectory(Settings);
        if (Temporary != PersonsTemporary)
        {
            UserTemporary.Own(Temporary);
            // This process's own socket and pipes, which its runtime made in the person's folder as it started, are reached from the run's.
            foreach (string own in RuntimeFiles.Of(Environment.ProcessId)?.Paths ?? [])
            {
                if (File.Exists(own))
                {
                    File.CreateSymbolicLink(Path.Combine(Temporary, Path.GetFileName(own)), own);
                }
            }
            Environment.SetEnvironmentVariable("TMPDIR", Temporary);
            if (OperatingSystem.IsMacOS())
            {
                Environment.SetEnvironmentVariable(SharedCompilationVariable, "false");
            }
        }
        // Nor the person's Godot user folders: every Godot a window starts keeps its settings, logs and user:// in the run's.
        PersonsFolders.BeginAll();
        Environment.SetEnvironmentVariable(Passenger.App.Godot.GodotUserFolders.HomeVariable, Path.Combine(Root, "godot"));
        // Nor the person's Unity preferences and caches: the editor New Project starts keeps them in the run's (its licence still the person's licensing client's).
        Environment.SetEnvironmentVariable(Passenger.Workspace.UnityUserFolders.HomeVariable, Path.Combine(Root, "unity"));
        // Nor the person's Biome: its daemon's socket, cache and logs, under the run's shortest folder, as its socket's path is long.
        Environment.SetEnvironmentVariable(Passenger.App.Web.WebTool.BiomeHomeVariable, Temporary != PersonsTemporary ? Temporary : Path.Combine(Root, "biome"));
        // A repository with no author of its own refuses a commit on every system, where a Mac's git would guess one from the account.
        string gitConfig = Path.Combine(Root, "gitconfig");
        File.WriteAllText(gitConfig, "[user]\n\tuseConfigOnly = true\n");
        Environment.SetEnvironmentVariable(StateStore.Variable, Settings);
        // As Passenger's Main has it, which no test's window runs.
        SdkTemporary.State = () => StateStore.DefaultRoot;
        Environment.SetEnvironmentVariable(GitVariables.ConfigGlobal, gitConfig);
        Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
        // Configuration git takes from the environment, over the files' or (git config's) in place of them.
        OwnEnvironment.Set(GitVariables.ConfigParameters, null);
        OwnEnvironment.Set(GitVariables.Config, null);
        OwnEnvironment.Set(GitVariables.ConfigCount, null);
        // Nor the person's ssh-agent, which ssh-keygen asks first for the key a commit is signed with.
        OwnEnvironment.Set("SSH_AUTH_SOCK", null);
        // Nor the person's ssh configuration, keys and known hosts: a database's tunnel reads the run's empty SSH home.
        Environment.SetEnvironmentVariable(Passenger.App.Database.SshFiles.HomeVariable, Directory.CreateDirectory(Path.Combine(Root, "ssh-home")).FullName);
        // Nor the person's agents: what a window finds installed and connected is read from the run's empty home.
        Environment.SetEnvironmentVariable(Passenger.App.Agents.AgentMachine.HomeVariable, Directory.CreateDirectory(Path.Combine(Root, "agents-home")).FullName);
        // AWS's files and keys are the run's own: none of the person's profiles, keys or sign-ins is read.
        Environment.SetEnvironmentVariable(Passenger.App.Database.AwsProfiles.HomeVariable, Directory.CreateDirectory(Path.Combine(Root, "aws-home")).FullName);
        foreach (string aws in (string[])["AWS_CONFIG_FILE", "AWS_SHARED_CREDENTIALS_FILE", "AWS_PROFILE", "AWS_DEFAULT_PROFILE", "AWS_ACCESS_KEY_ID", "AWS_SECRET_ACCESS_KEY",
            "AWS_SESSION_TOKEN", "AWS_REGION", "AWS_DEFAULT_REGION"])
        {
            OwnEnvironment.Set(aws, null);
        }
        // Nor the person's GnuPG keyring and agent: gpg keeps a signing test's keys in the run's.
        string gnupg = Path.Combine(Root, "gnupg");
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(gnupg);
        }
        else
        {
            Directory.CreateDirectory(gnupg, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Environment.SetEnvironmentVariable("GNUPGHOME", gnupg);
        // The terminals' shells keep their history in the run's: sh takes HISTFILE, zsh its startup files from ZDOTDIR.
        Environment.SetEnvironmentVariable("HISTFILE", Path.Combine(Root, "history"));
        Environment.SetEnvironmentVariable("ZDOTDIR", Directory.CreateDirectory(Path.Combine(Root, "zsh")).FullName);
        File.WriteAllText(Path.Combine(Root, "zsh", ".zshrc"), string.Empty);
        NuGetHome();
        RunFiles.Begin();
        // No test reaches GitHub: a Passenger that checks for updates without a stand-in asks where nothing listens.
        Environment.SetEnvironmentVariable(Passenger.App.Updates.ReleaseFeed.Variable, "http://127.0.0.1:9/repos/Zaneris/passenger/releases");
        // Nor any host a browser Passenger starts asks of its own accord (its updates, its services): they go where nothing listens.
        Environment.SetEnvironmentVariable(Passenger.App.Debugging.BrowserRun.ProxyVariable, "127.0.0.1:9");
        // Nor a symbol server: a theme's sources and a debugged library's symbols are asked of none but a test's own stand-in, so no time is spent on one.
        Environment.SetEnvironmentVariable(Passenger.Core.SymbolKey.Variable, Passenger.Core.SymbolKey.None);
        // Nor the web for a JSON schema a file names: those Passenger does not carry are asked of where nothing listens.
        Environment.SetEnvironmentVariable(Passenger.App.Web.JsonSchemas.Variable, "http://127.0.0.1:9/");
        // Nor the person's Keychain, Credential Manager or Secret Service: the run keeps every secret in memory.
        Environment.SetEnvironmentVariable(Passenger.Core.SystemCredentials.Variable, "memory");
        // Nor Microsoft Entra ID or Azure Resource Manager: a sign-in or a server listing without a stand-in of the test's asks where nothing listens.
        Environment.SetEnvironmentVariable(Passenger.App.Database.AzureSignIn.EndpointVariable, "http://127.0.0.1:9/");
        // Nor Open VSX for VS Code themes: the explorer and a theme's base without a stand-in of the test's ask where nothing listens.
        Environment.SetEnvironmentVariable(Passenger.App.OpenVsx.Variable, "http://127.0.0.1:9/");
        // Nor Unity's registry: a Unity project's packages are looked up only at a stand-in of the test's, else where nothing listens.
        Environment.SetEnvironmentVariable(Passenger.App.Packages.UnityRegistries.Variable, "http://127.0.0.1:9/");
        // Nor GitHub for Passenger's themes repository: it is read from the copy the tests carry.
        Environment.SetEnvironmentVariable(Passenger.App.ThemeSource.Variable, Path.Combine(AppContext.BaseDirectory, "Themes"));
        // Nor Docker Hub for an image's tags: a Dockerfile server without a stand-in asks where nothing listens.
        Environment.SetEnvironmentVariable(Passenger.App.Web.DockerHubTags.Variable, "http://127.0.0.1:9/");
        // The web language servers unpacked once for the run, every Passenger it starts with a state of its own sharing them.
        Environment.SetEnvironmentVariable(Passenger.App.Web.WebServerPackages.CacheVariable, Path.Combine(Root, "web-servers"));
        // Nor a registry for a Dockerfile's base images: BuildKit's checks are off but in the one test that turns them on.
        Environment.SetEnvironmentVariable(Passenger.App.Containers.BuildKitChecks.Variable, "off");
        // Solution-wide analysis is off at first, so a window that never looks at the solution's problems analyses nothing.
        Environment.SetEnvironmentVariable(Passenger.App.CSharp.CSharpService.SolutionWideVariable, "off");
        // Nor the person's motion and caret settings: carets blink at Passenger's own rate but where a test stands in.
        Environment.SetEnvironmentVariable(Passenger.App.SystemMotion.Variable, "full,blink=530");
        // English whatever the machine's languages, so every test reads the words as written.
        Environment.SetEnvironmentVariable(Passenger.Core.SystemLanguages.Variable, "en-US");
        // Nor the person's high contrast: a window shows the theme its test chooses but where a test stands in.
        Environment.SetEnvironmentVariable(Passenger.App.SystemContrast.Variable, "none");
        // Nor the person's dark or light: a window that follows the system is light but where a test stands in.
        Environment.SetEnvironmentVariable(Passenger.App.SystemTheme.Variable, "light");
        // Nor the person's own Windows Path: a program a test's PATH lacks stays missing but where a test stands in.
        Environment.SetEnvironmentVariable(UserEnvironment.PathNowVariable, ";");
        // Nor the person's user secrets: a container run mounts a project's from the run's own folder, which a test writes.
        Environment.SetEnvironmentVariable(Passenger.App.Containers.ContainerPlans.UserSecretsVariable, UserSecrets);
        Environment.SetEnvironmentVariable(Passenger.App.Aspire.AspireSecrets.Variable, AspireSecrets);
        // Nor the person's Passenger: an agent's call with no window to join starts this build headless, in the run's state.
        Environment.SetEnvironmentVariable(Passenger.App.Mcp.McpProxy.StartVariable, "headless");
        // Nor the person's Discord: a window without a stand-in of its own looks where nothing listens.
        Environment.SetEnvironmentVariable(Passenger.App.Discord.DiscordIpc.Variable, DiscordNowhere);
        // Nor npm's registry: an npm install the IDE runs takes only what the run's own empty cache has.
        string npmConfig = Path.Combine(Root, "npmrc");
        string npmGlobalConfig = Path.Combine(Root, "npmrc-global");
        File.WriteAllText(npmConfig, string.Empty);
        // A file of its own, as npm 11 ends at once on one file read as both.
        File.WriteAllText(npmGlobalConfig, string.Empty);
        Environment.SetEnvironmentVariable("npm_config_userconfig", npmConfig);
        Environment.SetEnvironmentVariable("npm_config_globalconfig", npmGlobalConfig);
        Environment.SetEnvironmentVariable("npm_config_cache", Path.Combine(Root, "npm-cache"));
        Environment.SetEnvironmentVariable("npm_config_offline", "true");
        Environment.SetEnvironmentVariable("npm_config_update_notifier", "false");
        Environment.SetEnvironmentVariable("npm_config_audit", "false");
        Environment.SetEnvironmentVariable("npm_config_fund", "false");
        // Nor the person's colour choices: what a test runs writes in colour on a terminal alone, as with none of them set.
        foreach (string colour in (string[])["NO_COLOR", "FORCE_COLOR", "CLICOLOR_FORCE", RuntimeVariables.AnsiColorRedirection])
        {
            OwnEnvironment.Set(colour, null);
        }
        // Nor the person's application data, where a Testing Platform app writes its first-run sentinel unless opted out.
        Environment.SetEnvironmentVariable(TelemetryOptOuts.TestingPlatform, TelemetryOptOuts.On);
        // Nor Avalonia's build telemetry, whose collector a build starts lingers in the project's folder for half a minute.
        Environment.SetEnvironmentVariable(TelemetryOptOuts.Avalonia, TelemetryOptOuts.On);
        // Nor Aspire's: an aspire CLI or AppHost the run starts keeps its settings and first-run sentinel in the run's home.
        Environment.SetEnvironmentVariable("ASPIRE_HOME", Path.Combine(Root, "aspire-home"));
        Environment.SetEnvironmentVariable(AspireVariables.TelemetryOptOut, "1");
        Environment.SetEnvironmentVariable("features__updateNotificationsEnabled", "false");
        Environment.SetEnvironmentVariable("ASPIRE_VERSION_CHECK_DISABLED", "true");
        // Nor the person's aspire CLI: the run's own is the only one on its PATH (AspireCli), and makes no certificate.
        Environment.SetEnvironmentVariable("ASPIRE_CLI_GENERATE_HTTPS_CERTIFICATE", "false");
        AspireCli.Begin(Root);
        // Waits a person never notices, which a test holding the IDE to them would wait out in full, made short.
        Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EvaluationTimeoutVariable, "3000");
        Environment.SetEnvironmentVariable(Passenger.App.MainWindow.WatchSaysLaterVariable, "3000");
        Environment.SetEnvironmentVariable(Passenger.App.Mcp.AgentCall.EveryVariable, "1000");
        Environment.SetEnvironmentVariable(Passenger.Text.TextSearch.ApartVariable, "1000");
        // The pauses every settle after a key waits out, still longer than keys a test types together take.
        Environment.SetEnvironmentVariable(Passenger.App.Editors.TypingPauses.Variable, "100");
        // A headless test host with no TERM would otherwise run a login shell on every Passenger process it starts.
        if (Environment.GetEnvironmentVariable("TERM") is null)
        {
            Environment.SetEnvironmentVariable("TERM", "dumb");
        }
        // The IDE's own waits on what it started (an Aspire service's start, a restart's wait for it) as long as the run's.
        Environment.SetEnvironmentVariable(Passenger.Core.Waits.ScaleVariable, TimeScale.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // A run stopped before its end (Ctrl+C) leaves nothing either, but what is held, which the next run's start removes.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => End(waiting: false);
    }

    /// <summary>NuGet's settings for the run: a nuget.config in its folder, above every test's (<see cref="Feedless"/>), so a
    /// test folder's restore takes only the feeds its own names, never nuget.org nor the person's (Windows' user nuget.config
    /// is theirs), into the run's package folder unless it names its own, which the environment no longer names over it
    /// (<see cref="PackagesVariable"/>); on macOS and Linux NuGet's home too (DOTNET_CLI_HOME), with the same nuget.config
    /// for a restore outside the run's folder, and whose credential providers and HTTP cache are the run's.</summary>
    private static void NuGetHome()
    {
        string personal = Environment.GetEnvironmentVariable("DOTNET_CLI_HOME") is { Length: > 0 } given ? given : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Packages = Environment.GetEnvironmentVariable(PackagesVariable) is { Length: > 0 } named ? Path.GetFullPath(named) : Path.Combine(personal, ".nuget", "packages") + Path.DirectorySeparatorChar;
        Replace(PackagesVariable, null);
        File.WriteAllText(Path.Combine(Root, "nuget.config"), Feedless);
        if (OperatingSystem.IsWindows())
        {
            // dotnet new's templates get the run's hive.
            Passenger.App.Templates.ProjectTemplates.Hive = Directory.CreateDirectory(Path.Combine(Root, "dotnet-new")).FullName;
            return;
        }
        string home = Directory.CreateDirectory(Path.Combine(Root, "home")).FullName;
        string settings = Directory.CreateDirectory(Path.Combine(home, ".nuget", "NuGet")).FullName;
        File.WriteAllText(Path.Combine(settings, "NuGet.Config"), Feedless);
        Replace("DOTNET_CLI_HOME", home);
        Replace("NUGET_COMMON_APPLICATION_DATA", Directory.CreateDirectory(Path.Combine(Root, "machine")).FullName);
        Replace("NUGET_NETCORE_PLUGIN_PATHS", null);
        Replace("NUGET_PLUGIN_PATHS", null);
        Environment.SetEnvironmentVariable("DOTNET_GENERATE_ASPNET_CERTIFICATE", "false");
        Environment.SetEnvironmentVariable("DOTNET_ADD_GLOBAL_TOOLS_TO_PATH", "false");
        Environment.SetEnvironmentVariable("DOTNET_NOLOGO", "1");
    }

    /// <summary>The variable NuGet takes a package folder from over every nuget.config's globalPackagesFolder. The run takes
    /// the one it was given as its own package folder (<see cref="Packages"/>) and carries the variable no further, so a
    /// test folder whose nuget.config names a package folder of its own restores into that one, never the run's.</summary>
    public const string PackagesVariable = "NUGET_PACKAGES";

    /// <summary>The package folder the run's restores share, spelled as NuGet names it and every restore writes it
    /// (NuGetPackageRoot): <see cref="PackagesVariable"/>'s where the run was given one, as the build that made the tests
    /// was, else the person's home's, which ends in a separator. Worked out here, never asked of NuGet in this process,
    /// which would keep the person's home as its own for good, read before the run names another.</summary>
    public static string Packages { get; private set; } = string.Empty;

    /// <summary>The run's folder's nuget.config: no package source, audit source or package source mapping of a file NuGet
    /// reads after it (the user's and the machine's), so a folder below names its own or has none, and the run's package
    /// folder (<see cref="Packages"/>), a folder's below too unless it names its own.</summary>
    public static string Feedless => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
          </packageSources>
          <auditSources>
            <clear />
          </auditSources>
          <packageSourceMapping>
            <clear />
          </packageSourceMapping>
          <config>
            <add key="globalPackagesFolder" value="{XmlEntities.Encode(Packages, '"')}" />
          </config>
        </configuration>

        """;

    /// <summary>A test folder's nuget.config naming nuget.org alone, for a test whose restore takes packages no restore of
    /// the solution's downloads (.NET's packs for a Linux container's platform), which is never one of the gate's.</summary>
    public const string FromNuGetOrg = """
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
          </packageSources>
        </configuration>

        """;

    /// <summary>The person's own NuGet variables, which the run replaces with its own (null where they had none set).</summary>
    private static readonly Dictionary<string, string?> PersonsNuGetVariables = [];

    private static void Replace(string variable, string? value)
    {
        PersonsNuGetVariables[variable] = Environment.GetEnvironmentVariable(variable);
        // The process's own environment too, which a terminal's shell is forked with.
        OwnEnvironment.Set(variable, value);
    }

    /// <summary>Until disposed, what the IDE starts has the person's NuGet settings back, as their own builds of their
    /// checkout have, in MSBuild nodes of its own, since a node keeps the NuGet home it started with. A build of their
    /// checkout then finds the restore their builds wrote current and writes none of it.</summary>
    public static IDisposable PersonsNuGet()
    {
        Dictionary<string, string?> run = PersonsNuGetVariables.Keys.Append("MSBUILDDISABLENODEREUSE").ToDictionary(v => v, Environment.GetEnvironmentVariable);
        foreach ((string variable, string? value) in PersonsNuGetVariables)
        {
            Environment.SetEnvironmentVariable(variable, value);
        }
        Environment.SetEnvironmentVariable("MSBUILDDISABLENODEREUSE", "1");
        return new Restored(run);
    }

    /// <summary>Until disposed, what the IDE starts runs the analyzers or skips them as the build that made the tests did
    /// (Passenger.Tests.csproj's RunAnalyzers), so a build of the checkout finds that build's compiles current, where one
    /// running them after a build that skipped them compiles every project again.</summary>
    public static IDisposable AnalyzersAsBuilt()
    {
        const string RunAnalyzers = "RunAnalyzers";
        Dictionary<string, string?> run = new() { [RunAnalyzers] = Environment.GetEnvironmentVariable(RunAnalyzers) };
        if (AvaloniaApp.MetadataOrNone(RunAnalyzers) is { } built)
        {
            Environment.SetEnvironmentVariable(RunAnalyzers, built);
        }
        return new Restored(run);
    }

    /// <summary>A command run on the person's checkout given their NuGet settings back, as <see cref="PersonsNuGet"/> gives
    /// them, but to it alone, so its restore of their projects is the one their builds wrote.</summary>
    public static System.Diagnostics.ProcessStartInfo WithPersonsNuGet(System.Diagnostics.ProcessStartInfo start)
    {
        foreach ((string variable, string? value) in PersonsNuGetVariables)
        {
            if (value is null)
            {
                start.Environment.Remove(variable);
            }
            else
            {
                start.Environment[variable] = value;
            }
        }
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        return start;
    }

    private sealed class Restored(Dictionary<string, string?> variables) : IDisposable
    {
        public void Dispose()
        {
            foreach ((string variable, string? value) in variables)
            {
                Environment.SetEnvironmentVariable(variable, value);
            }
        }
    }

    /// <summary>The run's end, once every test is done (xunit disposes the assembly's fixture then): it fails where the
    /// person's Godot user folders were written after the last test's end.</summary>
    public async ValueTask DisposeAsync()
    {
        // No child holds a container: what the run's tests made, and what they had the IDE make, goes by its labels.
        await Docker.RemoveEverythingAsync();
        End(waiting: true);
        // Once more after the log's own last flush, which it hooked after the run began, and so runs before this.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => End(waiting: false);
        if (PersonsFolders.AnyWritten("after the run's last test") is { } written)
        {
            throw new InvalidOperationException(written);
        }
    }

    /// <summary>The run's folders removed, a held one waited for only as the assembly's fixture ends: xunit fails a process
    /// still running 10 s after its run ended as one whose foreground threads were left running, so the process's exit
    /// tries each once.</summary>
    private static void End(bool waiting)
    {
        // The windows' agent sockets and the language servers' and the SDK's temporary folders are named for each state, outside the run's folder.
        UserTemporary.LetGoOf(states ??= StatesUnder(Root));
        foreach (string folder in (string[])[Root, .. Temporary == PersonsTemporary ? (string[])[] : [Temporary], AspireCli.Home])
        {
            try
            {
                TestFolders.Delete(folder, waiting);
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"The tests' folder {folder} could not be removed: {held.Message}");
            }
        }
    }

    /// <summary>The state folders the run's Passengers kept, read as its end first comes, before its folder goes.</summary>
    private static string[]? states;

    /// <summary>Every folder a Passenger of a run may have kept its state in, each a state's own folders in the user's
    /// temporary folder are named for (<see cref="UserTemporary.Of"/>): the run's folder and those under it as deep as a
    /// test's state lies, with each one's cache (<see cref="Passenger.App.CSharp.CSharpService.ServerCache"/>), which
    /// names the language servers' folders whether or not it was ever made.</summary>
    private static string[] StatesUnder(string root)
    {
        EnumerationOptions deep = new() { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        string[] folders = [root, .. TestFolders.WhileThere(() => Directory.EnumerateDirectories(root, "*", deep))];
        return [.. folders, .. folders.Select(folder => Path.Combine(folder, "cache"))];
    }
}

/// <summary>A test's wall-clock limits, each written as the time on a developer's machine and given as that times the run's
/// <see cref="TestRun.TimeScale"/>: Ui's waits scale what they are given, and every other limit a test sets goes through
/// <see cref="Scaled"/>.</summary>
public static partial class Limits
{
    public static TimeSpan Scaled(this TimeSpan limit) => limit == Timeout.InfiniteTimeSpan ? limit : limit * TestRun.TimeScale;

    /// <summary>The run's limit on one test, which no time scale lengthens, read from test-shards.py's HANG: CI's and just
    /// test's <c>--blame-hang-timeout</c>, past which the test host is ended with nothing said of where the test stood.</summary>
    public static readonly TimeSpan Hang = HangOfTheRun();

    /// <summary>When the running test's waits held to <see cref="WithinHang"/> give up, from <see cref="BeginHang"/>.</summary>
    private static readonly AsyncLocal<Deadline?> HangEnd = new();

    /// <summary>Starts the running test's time within <see cref="Hang"/>, less the time to tell a failure in (<see cref="Telling"/>),
    /// until the scope ends: a test of minutes begins with it, so a wait that stalls fails naming itself before the run ends the test.</summary>
    public static IDisposable BeginHang()
    {
        HangEnd.Value = Deadline.In(TestsTime);
        return new HangScope();
    }

    /// <summary>A test's time from <see cref="BeginHang"/> on this system (<see cref="TestsTimeOn"/>).</summary>
    private static TimeSpan TestsTime => TestsTimeOn(OperatingSystem.IsMacOS());

    /// <summary>A test's time from <see cref="BeginHang"/>: <see cref="Telling"/> short of its test host's end as hung,
    /// blame's or, on macOS, its own once its report is written (<see cref="HangReportsAttribute.HostEnds"/>).</summary>
    public static TimeSpan TestsTimeOn(bool onMacOS) => HangReportsAttribute.HostEnds(onMacOS) - Telling;

    /// <summary>How long a test that ran out of its own time takes to tell its failure once its wait gives up: its windows
    /// closed and what they started ended, a simulator a window booted shut down and a device's start under way ended among
    /// them, which on a loaded Mac of three processors takes more than half a minute.</summary>
    public static readonly TimeSpan Telling = TimeSpan.FromSeconds(90);

    /// <summary>A wait's limit as Ui's waits take one, before their scaling: <paramref name="limit"/>, or what is left of
    /// the running test's time within <see cref="Hang"/> where that is less; <paramref name="limit"/> outside such a time.</summary>
    public static TimeSpan WithinHang(TimeSpan limit)
    {
        if (HangEnd.Value is not { } end)
        {
            return limit;
        }
        TimeSpan left = end.Left / TestRun.TimeScale;
        return left < limit ? left : limit;
    }

    /// <summary>What a wait that gives up once the running test's time is spent (<see cref="BeginHang"/>) says of how long
    /// it waited; nothing otherwise.</summary>
    internal static string SpentSaid() => HangEnd.Value is { Passed: true }
        ? $", all the test had left of its {Durations.Said(TestsTime)} within the run's limit on a test," : string.Empty;

    /// <summary>What a wait that gives up within the running test's time ends its words with: the IDE's log's end, which
    /// says how long each program the steps ran took, so a step left no time says where it went; nothing outside one.</summary>
    internal static string WhereTheTimeWent() => HangEnd.Value is null ? string.Empty : Ui.IdeLogTail();

    private sealed class HangScope : IDisposable
    {
        public void Dispose() => HangEnd.Value = null;
    }

    /// <summary>tools/test-shards.py's HANG, which it writes in minutes; written otherwise, the tests fail, rather than hold
    /// their waits to another limit than the run's.</summary>
    private static TimeSpan HangOfTheRun()
    {
        string script = Path.Combine(Debugging.Helpers.Debuggees.Root, "tools", "test-shards.py");
        System.Text.RegularExpressions.Match hang = HangWritten().Match(File.ReadAllText(script));
        return hang.Success ? TimeSpan.FromMinutes(int.Parse(hang.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
            : throw new InvalidOperationException($"{script} gives no HANG in minutes (HANG = \"<minutes>m\"), the run's limit on a test, which the tests' long waits end within");
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^HANG = ""(\d+)m""$", System.Text.RegularExpressions.RegexOptions.Multiline)]
    private static partial System.Text.RegularExpressions.Regex HangWritten();
}

/// <summary>A while as the IDE says one (<see cref="Durations.Said"/>), as a regular expression: its number to a tenth and its
/// unit, for words that say how long something took.</summary>
public static class SaidWhile
{
    public const string Pattern = @"[\d,]+(\.\d)? (ms|s|minutes?|hours?)";
}

/// <summary>The run's nice value on macOS and Linux. MSBuild keeps no idle node for the next build at any nice value but 0,
/// and GitHub's macOS runner starts everything at -10: the run is brought to 0 as it begins, which lowers its priority and
/// so needs no privilege, and what it starts inherits that. A run started above 0 (by zsh's &amp;, at 5) could come down
/// only with privilege, so a test that needs a node kept skips there, saying why.</summary>
public static partial class Nice
{
    private const int PrioProcess = 0;

    /// <summary>The run's nice value now; 0 on Windows, which has none.</summary>
    public static int Value
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return 0;
            }
            // -1 is a nice value as well as the failure: only errno tells them apart.
            System.Runtime.InteropServices.Marshal.SetLastPInvokeError(0);
            int nice = GetPriority(PrioProcess, 0);
            return nice == -1 && System.Runtime.InteropServices.Marshal.GetLastPInvokeError() != 0 ? 0 : nice;
        }
    }

    /// <summary>Brings the run up to 0 from below. On Linux a nice value is each thread's, so each thread there is now.</summary>
    internal static void Normal()
    {
        if (OperatingSystem.IsWindows() || Value >= 0)
        {
            return;
        }
        IEnumerable<int> threads = OperatingSystem.IsLinux() && Directory.Exists("/proc/self/task")
            ? Directory.EnumerateDirectories("/proc/self/task").Select(task => int.Parse(Path.GetFileName(task), System.Globalization.CultureInfo.InvariantCulture))
            : [0];
        foreach (int thread in threads)
        {
            SetPriority(PrioProcess, thread, 0);
        }
    }

    /// <summary>Skips a test that needs MSBuild to keep a node for the next build, when the run is at a nice value at which
    /// it keeps none.</summary>
    public static void SkipUnlessMSBuildKeepsNodes() => Assert.SkipWhen(Value != 0,
        $"The tests run at nice {Value}, at which MSBuild keeps no idle node for the next build, and only a privileged process could bring them to 0");

    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "getpriority", SetLastError = true)]
    private static partial int GetPriority(int which, int who);

    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "setpriority", SetLastError = true)]
    private static partial int SetPriority(int which, int who, int priority);
}

/// <summary>A test leaves nothing behind for the next, however it ends. A window test starts with no background work held,
/// its dispatcher the one work from other threads goes to: each test has its own, and work a test left running (one that
/// failed before its window settled, or closed it mid-parse) ends on that dispatcher, which never runs again, and held for
/// ever would fail every window test after it on <see cref="Ui.Settle"/>'s limit. After a window test, every window it left
/// open is closed and what its windows started (a language server, a build, a debugger, a program) is waited out, those it
/// closed itself too, then the folders it made as it ran are removed, and the process's settings are the run's again (<see
/// cref="ProcessSettings"/>). Any test fails where the person's Godot user folders were written as it ran (<see
/// cref="PersonsGodot"/>), or left a game running of a Godot editor it ended (<see cref="TestGodotEditors"/>), a container of
/// the run's running (<see cref="Docker.LeftBy"/>) or a gone program's runtime files (<see cref="LeftRuntimeFiles"/>), each
/// ended or removed.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class TestsLeaveNothingBehindAttribute : BeforeAfterTestAttribute
{
    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (IsWindowTest(methodUnderTest))
        {
            // Else a test that opens no window posts its work from other threads to the last window's dispatcher, shut down.
            Passenger.App.UiThread.Own();
            BackgroundWork.Forget();
            Passenger.Core.InFlight.Forget();
            OpenWindows.Following = SameOnEverySystemAttribute.Marks(methodUnderTest);
            OpenWindows.Watch();
            ProcessSettings.Begin();
        }
        TestFolders.Begin(test.UniqueID);
        Docker.Begin(test);
        TestGodotEditors.BeginTest(test.UniqueID);
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        try
        {
            // Read before the windows close, said once they have.
            string? unlike = IsWindowTest(methodUnderTest) ? SameOnEverySystemAttribute.Unlike(methodUnderTest, OpenWindows.RanUnlike) : null;
            IReadOnlyList<string> containers;
            try
            {
                if (IsWindowTest(methodUnderTest) && !OpenWindows.CloseAll())
                {
                    TestContext.Current.SendDiagnosticMessage($"{test.TestDisplayName} left {BackgroundWork.Pending} pieces of background work held after its windows closed");
                }
            }
            finally
            {
                TestFolders.End(test.UniqueID);
                // Removed whatever else the test failed on: one left running slows every test after it.
                containers = Docker.LeftBy(test);
            }
            if (IsWindowTest(methodUnderTest) && OpenWindows.Unclosed() is { } unclosed)
            {
                throw new InvalidOperationException($"{test.TestDisplayName} left windows that did not close: {unclosed}");
            }
            if (containers.Count > 0)
            {
                throw new InvalidOperationException($"{test.TestDisplayName} left the run's containers running, removed now: {string.Join("; ", containers)}");
            }
            if (unlike is not null)
            {
                throw new InvalidOperationException(unlike);
            }
            if (PersonsFolders.AnyWritten($"as {test.TestDisplayName} ran") is { } written)
            {
                throw new InvalidOperationException(written);
            }
            if (TestGodotEditors.LeftGames(test.UniqueID) is [_, ..] leftGames)
            {
                throw new InvalidOperationException($"{test.TestDisplayName} left games of a Godot editor it ended running, ended now: {string.Join("; ", leftGames)}");
            }
            if (LeftRuntimeFiles.LeftBy(test.TestDisplayName) is { } runtimeFiles)
            {
                throw new InvalidOperationException(runtimeFiles);
            }
        }
        finally
        {
            TestGodotEditors.EndTest(test.UniqueID);
            if (IsWindowTest(methodUnderTest))
            {
                ProcessSettings.PutBack();
            }
        }
    }

    public static bool IsWindowTest(MethodInfo method) =>
        method.GetCustomAttribute<AvaloniaFactAttribute>() is not null || method.GetCustomAttribute<AvaloniaTheoryAttribute>() is not null;
}

/// <summary>The windows open now, as a test leaves them, for <see cref="TestsLeaveNothingBehindAttribute"/> to close, and the
/// IDE's windows the test closed itself, whose ends it waits out as it does those it closes.</summary>
public static class OpenWindows
{
    private static readonly List<Window> Open = [];

    /// <summary>What the IDE's windows closed since the test began started, perhaps still ending: their ends, never the
    /// windows, so a test may see a window it closed let go.</summary>
    private static readonly List<Task> Ending = [];
    private static bool watching;

    /// <summary>The longest the work of windows closed after a test may take to land, past the end their own limit gives
    /// what they started.</summary>
    private static readonly TimeSpan Landing = TimeSpan.FromSeconds(30);

    private static readonly List<string> ranUnlike = [];

    /// <summary>The IDE's windows followed since the test began, by whose folders the programs it starts are told apart
    /// from those of the classes beside it.</summary>
    private static readonly List<Passenger.App.MainWindow> followed = [];

    /// <summary>Whether the IDE's windows the test opens are followed for what another system could do otherwise, as a
    /// test of a class marked [SameOnEverySystem]'s are (<see cref="SameOnEverySystemAttribute.Follow"/>).</summary>
    public static bool Following { get; set; }

    /// <summary>What the IDE's windows followed since the test began ran that another system could do otherwise, those
    /// open now as they stand.</summary>
    public static IReadOnlyList<string> RanUnlike
    {
        get
        {
            lock (followed)
            {
                return [.. ranUnlike, .. Following ? Open.OfType<Passenger.App.MainWindow>().SelectMany(SameOnEverySystemAttribute.Standing) : []];
            }
        }
    }

    /// <summary>A program the IDE started, on whatever thread started it: what another system could do otherwise where it
    /// runs in a followed window's folder.</summary>
    private static void Heard(object? sender, ChildStart start)
    {
        lock (followed)
        {
            if (followed.Any(window => window.Session.Folder is { } folder && start.Folder.Length > 0 && (PathNames.Same(start.Folder, folder) || PathNames.IsUnder(start.Folder, folder)))
                && SameOnEverySystemAttribute.Started(start) is { } ran)
            {
                ranUnlike.Add(ran);
            }
        }
    }

    public static void Watch()
    {
        if (!watching)
        {
            watching = true;
            ChildProcesses.Started += Heard;
            Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                // Once, though it was hidden and is shown again: its close takes one away.
                Open.Remove(window);
                Open.Add(window);
                if (window is Passenger.App.MainWindow ide && Following)
                {
                    lock (followed)
                    {
                        followed.Add(ide);
                    }
                    SameOnEverySystemAttribute.Follow(ide, ran =>
                    {
                        lock (followed)
                        {
                            ranUnlike.Add(ran);
                        }
                    });
                }
            });
            Window.WindowClosedEvent.AddClassHandler<Window>((window, _) =>
            {
                Open.Remove(window);
                if (window is Passenger.App.MainWindow closed)
                {
                    ProcessSettings.WindowClosed(closed.Settings);
                    KeepEnd(closed);
                }
            });
        }
        Open.Clear();
        Ending.Clear();
        unclosed.Clear();
        lock (followed)
        {
            ranUnlike.Clear();
            followed.Clear();
        }
    }

    /// <summary>Keeps what a closed window started ending, which its own Closed sets, if it has not yet.</summary>
    private static void KeepEnd(Passenger.App.MainWindow closed)
    {
        if (closed.Ended is { } ended)
        {
            Ending.Add(ended);
            return;
        }
        closed.Closed += (_, _) =>
        {
            if (closed.Ended is { } now)
            {
                Ending.Add(now);
            }
        };
    }

    /// <summary>What went wrong closing the test's windows, for <see cref="Unclosed"/>.</summary>
    private static readonly List<string> unclosed = [];

    /// <summary>The windows of the test that did not close as they should, and why, told once; null for none. Apart from
    /// <see cref="CloseAll"/>, which a test calls as it unwinds a failure of its own, whose place no other may take.</summary>
    public static string? Unclosed()
    {
        string? said = unclosed.Count == 0 ? null : string.Join("\n", unclosed);
        unclosed.Clear();
        return said;
    }

    /// <summary>Runs steps in an app of their own, whose loop is gone once they are done, for a test that is no window test
    /// and looks at what is left after it: the windows they leave open are closed, though they failed, and what every window
    /// started is waited out there only where one was left or <paramref name="waitForEnds"/> says. Their failure is thrown
    /// off the window's thread, where a test ending holds the session in the runner's wait for the next.</summary>
    public static async Task InAppApartAsync(Action steps, bool waitForEnds = false)
    {
        (Exception? failed, string? left) = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(OpenWindows).Assembly).Dispatch(() =>
        {
            BackgroundWork.Forget();
            Watch();
            Exception? thrown = null;
            try
            {
                steps();
            }
            catch (Exception error)
            {
                thrown = error;
            }
            if (waitForEnds || thrown is not null || Open.Count > 0)
            {
                CloseAll();
            }
            return (thrown, Unclosed());
        }, TestContext.Current.CancellationToken);
        await Task.Yield();
        if (failed is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(left is null ? failed : new AggregateException(failed, new InvalidOperationException(left)));
        }
        Assert.True(left is null, left);
    }

    /// <summary>Closes every window still open, the last opened first, unsaved (a failed step may have taken its folder), one
    /// that refuses, asking about a program it holds or a change, once what it asks has gone, so none stands on in the next
    /// test's app; then waits for what each, and each the test closed itself, started to end (its own limit kills what will
    /// not; no warm server is left) and for their background work. Whether that all landed.</summary>
    public static bool CloseAll()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            throw new InvalidOperationException("Windows left open can only be closed on their own thread");
        }
        List<Task> ending = [.. Ending.Where(ended => !ended.IsCompleted)];
        HashSet<Window> refused = [];
        while (Open.Count > 0)
        {
            Window last = Open[^1];
            bool again = !refused.Add(last);
            try
            {
                if (last is Passenger.App.MainWindow left)
                {
                    left.Autosaves = false;
                }
                if (again)
                {
                    // A save still landing holds its window open, and closes it once it has.
                    Ui.Pumped(() => !Open.Contains(last) || BackgroundWork.Pending == 0, Passenger.App.MainWindow.EndLimit);
                    Ui.CloseWhateverItAsks(last);
                }
                else
                {
                    last.Close();
                }
            }
            catch (Exception error)
            {
                unclosed.Add($"Closing the test's {last.GetType().Name} \"{last.Title}\" failed: {error}");
            }
            if (!again && Open.Contains(last))
            {
                // What it asks instead stands over it now, and goes first.
                continue;
            }
            if (Open.Remove(last))
            {
                unclosed.Add($"The test's {last.GetType().Name} \"{last.Title}\" stayed open though closed as the system's shutdown closes it, so it goes on in the next test's app");
            }
            if (last is Passenger.App.MainWindow { Ended: { } ended } closed)
            {
                ending.Add(closed.WarmServer is { } warm ? ended.ContinueWith(_ => warm.Drop(), TaskScheduler.Default).Unwrap() : ended);
            }
        }
        Ending.Clear();
        if (ending.Count > 0 || BackgroundWork.Pending > 0)
        {
            Task? endingAll = ending.Count == 1 ? ending[0] : ending.Count > 1 ? Task.WhenAll(ending) : null;
            Ui.Pumped(() => ending.All(e => e.IsCompleted) && BackgroundWork.Pending == 0, Passenger.App.MainWindow.EndLimit + Landing.Scaled(), scaled: false, wakeOn: endingAll);
        }
        return BackgroundWork.Pending == 0;
    }
}

/// <summary>A code editor alone in a window, driven the way a person drives it: keys by Rider's
/// macOS keymap (so a test reads the same on every platform), typed text, and clicks.</summary>
public sealed class EditorRig
{
    public EditorRig(string text, double width = 900, double height = 700)
    {
        // The one document a test makes: the editor's, which the test then drives as a person does.
#pragma warning disable RS0030
        Document = new TextDocument(text);
#pragma warning restore RS0030
        Editor = new CodeEditor { Keymap = DefaultKeymaps.VisualStudioMac(), Document = Document };
        Window = new Window { Width = width, Height = height, Content = Editor };
        Window.Show();
        Editor.Focus();
        Ui.Settle();
    }

    public Window Window { get; }
    public CodeEditor Editor { get; }
    public TextDocument Document { get; }
    public string Text => Document.Snapshot.ToString();
    public int Caret => Editor.Selections.Primary.Caret;

    /// <summary>Where the document's text first differs from <paramref name="expected"/>, or -1 where it is that text,
    /// every character, read piece by piece from the rope as the editor reads it: <see cref="Text"/> would copy the whole
    /// text twice, on the large object heap, for every key a long session checks.</summary>
    public int DifferenceFrom(string expected)
    {
        TextSnapshot text = Document.Snapshot;
        int at = 0;
        int differs = -1;
        text.VisitChunks(0, text.Length, chunk =>
        {
            if (differs < 0)
            {
                ReadOnlySpan<char> mine = chunk.Span;
                int common = mine.CommonPrefixLength(expected.AsSpan(at, Math.Min(mine.Length, expected.Length - at)));
                differs = common < mine.Length ? at + common : -1;
                at += mine.Length;
            }
        });
        return differs >= 0 ? differs : at == expected.Length ? -1 : at;
    }

    /// <summary>"meta shift L", "alt shift PERIOD", "ENTER": Rider's own keymap notation.</summary>
    public void Press(string keys)
    {
        Ui.Press(Window, keys);
    }

    /// <summary>Types one character at a time, as a keyboard does, so the editor's typing help
    /// (closing brackets, stepping over them) sees each one.</summary>
    public void Type(string text)
    {
        foreach (char c in text)
        {
            Ui.RawTextInput(Window, c.ToString());
        }
        Ui.Settle();
    }

    /// <summary>Puts the caret where a click on that offset would.</summary>
    public void PlaceCaret(int offset) => Editor.Selections = SelectionSet.Single(offset);

    /// <summary>What a letter typed and a step of the caret allocate on the UI thread, the least of four, in the middle of a file of so many lines, which <paramref name="heard"/>
    /// has a screen reader's bridge follow first.</summary>
    public static long KeyBytes(int lines, Action<EditorRig> heard)
    {
        EditorRig rig = new(string.Concat(Enumerable.Range(0, lines).Select(i => $"    int value{i} = {i};\n")));
        heard(rig);
        rig.PlaceCaret(rig.Text.Length / 2);
        Ui.Settle();
        long least = long.MaxValue;
        for (int i = 0; i < 4; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            rig.Type(i % 2 == 0 ? "x" : "y");
            rig.Press("LEFT");
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        rig.Window.Close();
        return least;
    }

    /// <summary>Adds a caret where an alt+shift click on that offset would, there being none there, as the primary.</summary>
    public void AddCaret(int offset) => Editor.Selections = Editor.Selections.Add(Selection.At(offset));
}

/// <summary>A reusable headless window hosting a brand-new <see cref="CodeEditor"/> and <see cref="TextDocument"/> for
/// each fresh-editor comparison without creating and closing a new window every check.</summary>
public sealed class FreshEditor : IDisposable
{
    public FreshEditor(double width = 900, double height = 700)
    {
        Editor = new CodeEditor { Keymap = DefaultKeymaps.VisualStudioMac() };
        Window = new Window { Width = width, Height = height, Content = Editor, ShowActivated = false };
        Window.Show();
    }

    public Window Window { get; }
    public CodeEditor Editor { get; private set; }

    /// <summary>Replaces the window's content with a fresh editor and document holding <paramref name="text"/>.</summary>
    public CodeEditor Load(string text, bool softWrap = false)
    {
#pragma warning disable RS0030
        TextDocument document = new(text);
#pragma warning restore RS0030
        Editor = new CodeEditor { Keymap = DefaultKeymaps.VisualStudioMac(), Document = document, SoftWrap = softWrap };
        Window.Content = Editor;
        return Editor;
    }

    public void Dispose() => Window.Close();
}

/// <summary>The folders the .NET SDK keeps a file-based program's own records in (its build's and run's, the compiler's
/// command line), each named for the program's C# file, in the user's local data folder (the temporary folder on Windows)
/// whatever the program's ArtifactsPath says: a test folder's go with it (<see cref="TestFolders.Delete(string, bool)"/>), so
/// a run leaves the person's as it found them.</summary>
public static class RunFiles
{
    /// <summary>Where the SDK the run's programs are built by keeps them.</summary>
    private static string Folder => Path.Combine(OperatingSystem.IsWindows() ? Path.GetTempPath() : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "dotnet", "runfile");

    /// <summary>Those there as the run began, which it leaves.</summary>
    private static HashSet<string> before = [];

    public static void Begin() => before = Listed();

    /// <summary>Removes the SDK's folders of the C# files under a folder about to go, those the run made: each named for its
    /// file, its name then the SHA-256 of its full path in capitals.</summary>
    public static void Forget(string folder)
    {
        HashSet<string> made = Listed();
        made.ExceptWith(before);
        if (made.Count == 0 || !Directory.Exists(folder))
        {
            return;
        }
        // Links passed over: one to a folder above (a test of a walk going round the tree) has the walk go round for good.
        EnumerationOptions under = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        foreach (string program in TestFolders.WhileThere(() => Directory.EnumerateFiles(folder, "*.cs", under)))
        {
            string name = $"{Path.GetFileNameWithoutExtension(program)}-{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(program.ToUpperInvariant())))}";
            if (made.Contains(name))
            {
                try
                {
                    Directory.Delete(Path.Combine(Folder, name), recursive: true);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"The .NET SDK's records of {program} could not be removed from {Folder}: {error.Message}");
                }
            }
        }
    }

    private static HashSet<string> Listed()
    {
        try
        {
            return Directory.Exists(Folder) ? [.. Directory.EnumerateDirectories(Folder).Select(Path.GetFileName).OfType<string>()] : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

/// <summary>A test's temporary folders, in the run's own (<see cref="TestRun.Root"/>), deleted as Windows lets them be: git
/// writes its objects read-only, which Windows refuses to delete, and a folder a process still runs in (a git status the
/// closed window started, a debugged program being killed) cannot go until it has ended, so both are waited out for a
/// while. One already gone is no error.</summary>
public static class TestFolders
{
    /// <summary>The folders each test running now made as it ran, by the test's id, from its start (its class's are made
    /// before then, and go with its class's Dispose).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<string>> Made = new(StringComparer.Ordinal);

    /// <summary>A new, empty folder of the test's own, its name starting with <paramref name="name"/>: one made as a test
    /// runs is removed when it ends, however it ends, after its windows (<see cref="TestsLeaveNothingBehindAttribute"/>).</summary>
    public static string Create(string name)
    {
        string path = Unowned(name);
        if (TestContext.Current.Test?.UniqueID is { } test && Made.TryGetValue(test, out List<string>? made))
        {
            lock (made)
            {
                made.Add(path);
            }
        }
        return path;
    }

    /// <summary>A new, empty folder that is no test's own, however late in a test it is made: one a class's fixture makes
    /// for its tests to take (<see cref="RestoredFolders"/>), which whoever takes it removes.</summary>
    public static string Unowned(string name)
    {
        string path;
        do
        {
            path = Path.Combine(TestRun.Root, name + Guid.NewGuid().ToString("N")[..8]);
        }
        while (Directory.Exists(path));
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>What a wait for a program the tests run adds to the program's own limit, so the program's own timeout,
    /// which names it, fires first.</summary>
    public static readonly TimeSpan Spare = TimeSpan.FromSeconds(30);

    /// <summary>Gets a test class's folders ready (a restore, a repository), removing them if that fails: a class whose
    /// constructor throws is never disposed.</summary>
    public static void Prepare(Action prepare, params string[] paths)
    {
        try
        {
            prepare();
        }
        catch
        {
            foreach (string path in paths)
            {
                Delete(path);
            }
            throw;
        }
    }

    /// <summary><see cref="Prepare"/> for work that is awaited (a fixture's InitializeAsync).</summary>
    public static async Task PrepareAsync(Func<Task> prepare, params string[] paths)
    {
        try
        {
            await prepare();
        }
        catch
        {
            foreach (string path in paths)
            {
                Delete(path);
            }
            throw;
        }
    }

    /// <summary>A symlink to a file, as a dotfiles folder keeps a configuration; the test is skipped where the system lets
    /// this user make none (Windows without Developer Mode).</summary>
    public static void Link(string path, string target)
    {
        try
        {
            File.CreateSymbolicLink(path, target);
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Windows lets this user make no symlink: {refused.Message}");
        }
    }

    /// <summary>A symlink to a folder; where Windows lets this user make none (no Developer Mode), a junction, which any
    /// user may make and which a walk of the folders goes through as it goes through a symlink: made by mklink, waited
    /// for on the UI thread with the window's loop running (<see cref="Ui.AwaitPumped{T}"/>).</summary>
    public static void LinkFolder(string path, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(path, target);
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            TimeSpan limit = TimeSpan.FromMinutes(1);
            Passenger.Core.ChildResult made = Ui.AwaitPumped(Waiting.Apart(() => Passenger.Core.ChildProcesses.RunAsync(
                Passenger.Core.ChildProcesses.Command("cmd.exe", ["/c", "mklink", "/J", path, target]), limit: limit.Scaled())), $"mklink to make a junction at {path}", limit + Spare);
            Assert.True(made.Succeeded, $"Windows made neither a symlink ({refused.Message}) nor a junction at {path}: {made.Output}{made.Error}");
        }
    }

    /// <summary>A file of a test's folder written, the folders it is in made first; its full path, its separators the
    /// system's, as the IDE's own paths are.</summary>
    public static string Write(string folder, string relative, string text)
    {
        string path = Path.GetFullPath(Path.Combine(folder, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A stand-in program in a test's folder running one command, <paramref name="cmd"/> as a Windows .cmd (as npm
    /// writes a package's command), else <paramref name="sh"/> as a shell script; its path.</summary>
    public static string StandIn(string folder, string name, string cmd, string sh)
    {
        if (OperatingSystem.IsWindows())
        {
            return Write(folder, $"{name}.cmd", $"@echo off\r\n{cmd}\r\n");
        }
        return StandInProgram.Write(Path.GetFullPath(Path.Combine(folder, name)), $"#!/bin/sh\n{sh}\n");
    }

    /// <summary>The lines of a stand-in's .cmd that write one line at the end of <paramref name="record"/>, the record of its
    /// calls: <paramref name="said"/> in cmd's words, the call's arguments where none is given, nothing for an empty line.
    /// cmd's append refuses a file another call holds open and goes on without the line, so it is written until it lands,
    /// its refusals unsaid, the redirection first so an argument ending in a digit is never read as a handle. A second
    /// record of one script takes a <paramref name="label"/> of its own.</summary>
    public static string RecordsCmd(string record, string said = "%*", string label = "record") =>
        $":{label}\r\n(>>\"{record}\" echo{(said.Length == 0 ? "." : $" {said}")}) 2>nul || goto {label}";

    /// <summary>The line of a stand-in's shell script that writes one line at the end of <paramref name="record"/> (as the
    /// shell names it between double quotes), the record of its calls: <paramref name="said"/> in the shell's words, the
    /// call's arguments where none is given, in one write, which no call beside it splits or loses.</summary>
    public static string RecordsSh(string record, string said = "\"$*\"") => $"printf '%s\\n' {said} >> \"{record}\"";

    /// <summary>Many files of a test's folder written as <see cref="Write"/> writes each, several at once: Windows scans a
    /// file as it is made, which a test of a thousand files written one after another waits out a thousand times.</summary>
    public static void WriteAll(string folder, IEnumerable<(string Relative, string Text)> files) =>
        ApartScheduler.ForEach("test writer", [.. files], 0, TestContext.Current.CancellationToken, file => Write(folder, file.Relative, file.Text));

    public static void Begin(string test) => Made[test] = [];

    public static void End(string test)
    {
        if (!Made.TryRemove(test, out List<string>? made))
        {
            return;
        }
        List<Exception> held = [];
        foreach (string path in made)
        {
            try
            {
                Delete(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                held.Add(error);
            }
        }
        if (held.Count > 0)
        {
            throw new IOException($"The test's folders could not all be removed, so the next run finds them: {string.Join("; ", held.Select(e => e.Message))}", held[0]);
        }
    }

    /// <summary>What a walk of a folder reads while it is there, none of a folder that is not: test processes starting at one
    /// moment each take an ended run's folder, so one goes under another's walk of it.</summary>
    internal static List<string> WhileThere(Func<IEnumerable<string>> walk)
    {
        List<string> read = [];
        try
        {
            read.AddRange(walk());
        }
        catch (DirectoryNotFoundException)
        {
            // Gone: what was read of it stands.
        }
        return read;
    }

    /// <summary>A folder removed, waiting up to 30 s for what holds it to let go, the window's thread going on with its work meanwhile
    /// where it is the one that waits: a program working in the folder may wait for it (a git for its input). One still held is
    /// named on Windows with the programs that may hold it.</summary>
    public static void Delete(string path) => Delete(path, waiting: true);

    /// <summary><see cref="Delete(string)"/>, or where <paramref name="waiting"/> is false tried at once, naming nothing
    /// that holds it.</summary>
    public static void Delete(string path, bool waiting)
    {
        // A settings folder's log lines still queued would make its logs folder again once it was gone.
        if (PathNames.SameFile(path, TestRun.Root) || PathNames.IsUnder(Passenger.App.IdeErrors.LogFolder, path) || Directory.Exists(Path.Combine(path, "logs")))
        {
            Passenger.App.IdeErrors.Flush();
        }
        RunFiles.Forget(path);
        bool deleted = Waiting.Until(() =>
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (Writable(path))
                {
                    try
                    {
                        if (Directory.Exists(path))
                        {
                            Directory.Delete(path, recursive: true);
                        }
                        return true;
                    }
                    catch (Exception held) when (held is IOException or UnauthorizedAccessException)
                    {
                    }
                }
                if (waiting && Avalonia.Application.Current is not null && Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                }
                return false;
            }
        }, waiting ? TimeSpan.FromSeconds(30) : TimeSpan.Zero, every: TimeSpan.FromMilliseconds(100));
        if (!deleted && Directory.Exists(path))
        {
            try
            {
                Directory.Delete(path, recursive: true);
            }
            catch (IOException error) when (OperatingSystem.IsWindows() && waiting)
            {
                throw new IOException($"{error.Message} Processes {Running(path)}", error);
            }
        }
    }

    /// <summary>The programs that may hold a folder on Windows: first those working in it, then those the run started (its
    /// children's children, by their parents), and any naming the folder or run by dotnet.</summary>
    private static string Running(string path)
    {
        try
        {
            System.Diagnostics.ProcessStartInfo start = new("powershell", ["-NoProfile", "-Command",
                "Get-CimInstance Win32_Process | ForEach-Object { \"$($_.ProcessId)`t$($_.ParentProcessId)`t$($_.Name)`t$($_.CommandLine)\" }"])
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using System.Diagnostics.Process listing = System.Diagnostics.Process.Start(start)!;
            string listed = listing.StandardOutput.ReadToEnd();
            listing.WaitForExit(30_000);
            Dictionary<int, (int Parent, string Row)> processes = [];
            foreach (string row in listed.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] fields = row.Split('\t');
                if (fields.Length >= 3 && int.TryParse(fields[0], out int id) && int.TryParse(fields[1], out int parent))
                {
                    processes[id] = (parent, row);
                }
            }
            bool Ours(int id)
            {
                for (int depth = 0; depth < 64 && processes.TryGetValue(id, out (int Parent, string Row) process); depth++)
                {
                    if (process.Parent == Environment.ProcessId)
                    {
                        return true;
                    }
                    id = process.Parent;
                }
                return false;
            }
            string[] working = [.. processes.Where(p => Processes.WindowsWorkingFolder(p.Key) is { } folder && PathNames.Within(Path.TrimEndingDirectorySeparator(folder), path))
                .Select(p => $"{p.Value.Row.Replace('\t', ' ')} ({Standing(p.Key)})")];
            string[] holding = [.. processes.Where(p => Ours(p.Key) || p.Value.Row.Contains(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)
                || p.Value.Row.Split('\t')[2].Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)).Select(p => p.Value.Row.Replace('\t', ' '))];
            return $"working in it: {(working.Length == 0 ? "none" : string.Join("; ", working))}. Still running: {(holding.Length == 0 ? "nothing of the run's" : string.Join("; ", holding))}";
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return $"(the processes could not be listed: {error.Message})";
        }
    }

    /// <summary>How long a Windows process has run and how its threads stand (each waiting, and for what, or suspended): a
    /// program holding a folder long after it began is told from one started there again and again.</summary>
    private static string Standing(int id)
    {
        try
        {
            using System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById(id);
            IEnumerable<string> threads = process.Threads.Cast<ProcessThread>()
                .CountBy(thread => thread.ThreadState == System.Diagnostics.ThreadState.Wait ? $"waiting for {thread.WaitReason}" : thread.ThreadState.ToString())
                .Select(counted => $"{counted.Value} {counted.Key}");
            return $"running {Durations.Said(DateTime.Now - process.StartTime)}, threads: {string.Join(", ", threads)}";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return $"not read: {error.Message}";
        }
    }

    private static bool Writable(string path)
    {
        bool cleared = false;
        try
        {
            foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                FileAttributes attributes = File.GetAttributes(file);
                if (attributes.HasFlag(FileAttributes.ReadOnly))
                {
                    File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
                    cleared = true;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        return cleared;
    }
}

public static class Ui
{
    /// <summary>A key, or a chord ("control M , control S"), pressed as a person presses it, then what it ran let land
    /// unless <paramref name="settle"/> is false: a chord's second key comes right after its first, as a person's does
    /// within the two seconds the window waits for it, never after background work that may take longer.</summary>
    public static void Press(TopLevel window, string keys, bool settle = true)
    {
        Shortcut shortcut = Passenger.Editor.Shortcut.Parse(keys.Replace('+', ' '));
        Stroke(window, shortcut.First);
        if (shortcut.Second is { } second)
        {
            Stroke(window, second);
        }
        if (settle)
        {
            Settle();
        }
    }

    /// <summary>A key pressed as the system gives it, in its turn among the window's work, the loop run until it is taken: for a
    /// window whose work never runs out (a program's output pouring into the terminal), where <see cref="Press"/>, as every
    /// headless key, first waits for all of it.</summary>
    public static void PressInTurn(TopLevel window, string keys)
    {
        Keystroke stroke = Keystroke.Parse(keys);
        object impl = RawHeadless.TryImpl(window) ?? throw new InvalidOperationException("The window is on no headless platform");
        bool taken = false;
        Dispatcher.UIThread.Post(() =>
        {
            RawHeadless.KeyPress!(impl, stroke.Key, Raw(stroke.Modifiers), PhysicalKey.None, null);
            RawHeadless.KeyRelease!(impl, stroke.Key, Raw(stroke.Modifiers), PhysicalKey.None, null);
            taken = true;
        }, DispatcherPriority.Input);
        Assert.True(LoopUntil(() => taken, TimeSpan.FromSeconds(30)), $"The window took no {keys} in 30 s, its work never letting a key in");
    }

    /// <summary>Whether something became true within the limit (scaled), the dispatcher's loop run as in the app, which takes keys
    /// and timers between its work, never until that work runs out as <see cref="Pumped"/> does at each frame.</summary>
    public static bool LoopUntil(Func<bool> condition, TimeSpan limit)
    {
        Deadline until = Deadline.In(limit.Scaled());
        DispatcherFrame frame = new();
        DispatcherTimer look = new(TimeSpan.FromMilliseconds(10), DispatcherPriority.Send, (_, _) => frame.Continue = !condition() && !until.Passed);
        look.Start();
        try
        {
            Dispatcher.UIThread.PushFrame(frame);
        }
        finally
        {
            look.Stop();
        }
        return condition();
    }

    /// <summary>A key held with the system's command key (<see cref="Keystroke.Command"/>: Cmd on a Mac, Ctrl elsewhere), as
    /// <see cref="Press"/> takes it: a text box's Select All is <c>Command("A")</c>, on the headless platform as on the screen.</summary>
    public static string Command(string key) => new Keystroke(Keystroke.Parse(key).Key, Keystroke.Command).Notation();

    /// <summary>A key held down: pressed again as often as given, as the system repeats it, and let go of at the end alone.</summary>
    public static void HoldKey(TopLevel window, string keys, int times)
    {
        Keystroke stroke = Keystroke.Parse(keys);
        for (int i = 0; i < times; i++)
        {
            RawKeyPress(window, stroke.Key, Raw(stroke.Modifiers), PhysicalKey.None, null);
        }
        RawKeyRelease(window, stroke.Key, Raw(stroke.Modifiers), PhysicalKey.None, null);
    }

    private static void Stroke(TopLevel window, Keystroke stroke)
    {
        RawInputModifiers modifiers = Raw(stroke.Modifiers);
        bool shown = window.IsVisible;
        RawKeyPress(window, stroke.Key, modifiers, PhysicalKey.None, null);
        // A press that closed its window (a dialog's Enter, done at once) leaves the release nowhere to go.
        if (!shown || window.IsVisible)
        {
            RawKeyRelease(window, stroke.Key, modifiers, PhysicalKey.None, null);
        }
    }

    /// <summary>A key that types, pressed as a keyboard presses it: the key, carrying the character the layout gives it
    /// ("ł" for a Polish AltGr+L, which Windows sends as Ctrl+Alt+L), then that character as text unless the key was taken
    /// as a shortcut, which keeps the platform from typing it; what it ran let land unless <paramref name="settle"/> is
    /// false, as for a key typed right after it.</summary>
    public static void Type(TopLevel window, string keys, string text, bool settle = true)
    {
        Keystroke stroke = Keystroke.Parse(keys.Replace('+', ' '));
        RawInputModifiers modifiers = Raw(stroke.Modifiers);
        bool taken = false;
        EventHandler<KeyEventArgs> watch = (_, e) => taken = e.Handled;
        window.AddHandler(InputElement.KeyDownEvent, watch, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        RawKeyPress(window, stroke.Key, modifiers, PhysicalKey.None, text);
        window.RemoveHandler(InputElement.KeyDownEvent, watch);
        if (!taken)
        {
            RawTextInput(window, text);
        }
        RawKeyRelease(window, stroke.Key, modifiers, PhysicalKey.None, text);
        if (settle)
        {
            Settle();
        }
    }

    /// <summary>A key that types pressed on Windows as <see cref="Type"/> presses it, its press carrying which Ctrl and Alt
    /// keys Windows says hold it, as Avalonia's Win32 key info gives them (console flags: <paramref name="held"/> 0x1 the
    /// right Alt, 0x2 the left, 0x4 the right Ctrl, 0x8 the left): AltGr is the right Alt with the left Ctrl Windows adds to
    /// it, so on a Polish layout both AltGr+L and Ctrl+Alt+L come as Ctrl+Alt+L carrying "ł".</summary>
    public static void TypeHeld(TopLevel window, string keys, string text, ulong held)
    {
        Keystroke stroke = Keystroke.Parse(keys.Replace('+', ' '));
        // The focused element is where Avalonia's keyboard raises a key, the window when nothing has the focus.
        Avalonia.Interactivity.Interactive target = window.FocusManager?.GetFocusedElement() as Avalonia.Interactivity.Interactive ?? window;
        KeyEventArgs press = new()
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = stroke.Key,
            KeyModifiers = stroke.Modifiers,
            KeySymbol = text,
            KeyText = text,
            PlatformKeyInfo = new PlatformKeyInfo(KnownPlatformKeyInfoFormats.Win32) { Modifiers = held },
        };
        target.RaiseEvent(press);
        if (!press.Handled)
        {
            RawTextInput(window, text);
        }
        RawKeyRelease(window, stroke.Key, Raw(stroke.Modifiers), PhysicalKey.None, text);
        Settle();
    }

    internal static void RawKeyPress(TopLevel top, Key key, RawInputModifiers modifiers, PhysicalKey physicalKey, string? keySymbol)
    {
        if (RawHeadless.TryImpl(top) is { } impl && RawHeadless.KeyPress is { } send)
        {
            Dispatcher.UIThread.RunJobs();
            send(impl, key, modifiers, physicalKey, keySymbol);
            Dispatcher.UIThread.RunJobs();
            return;
        }
        top.KeyPress(key, modifiers, physicalKey, keySymbol);
    }

    internal static void RawKeyRelease(TopLevel top, Key key, RawInputModifiers modifiers, PhysicalKey physicalKey, string? keySymbol)
    {
        if (RawHeadless.TryImpl(top) is { } impl && RawHeadless.KeyRelease is { } send)
        {
            Dispatcher.UIThread.RunJobs();
            send(impl, key, modifiers, physicalKey, keySymbol);
            Dispatcher.UIThread.RunJobs();
            return;
        }
        top.KeyRelease(key, modifiers, physicalKey, keySymbol);
    }

    internal static void RawTextInput(TopLevel top, string text)
    {
        if (RawHeadless.TryImpl(top) is { } impl && RawHeadless.TextInput is { } send)
        {
            Dispatcher.UIThread.RunJobs();
            send(impl, text);
            Dispatcher.UIThread.RunJobs();
            return;
        }
        top.KeyTextInput(text);
    }

    internal static void RawMouseDown(TopLevel top, Point point, MouseButton button, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        if (RawHeadless.TryImpl(top) is { } impl && RawHeadless.MouseDown is { } send)
        {
            Dispatcher.UIThread.RunJobs();
            send(impl, point, button, modifiers);
            Dispatcher.UIThread.RunJobs();
            return;
        }
        top.MouseDown(point, button, modifiers);
    }

    internal static void RawMouseMove(TopLevel top, Point point, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        if (RawHeadless.TryImpl(top) is { } impl && RawHeadless.MouseMove is { } send)
        {
            Dispatcher.UIThread.RunJobs();
            send(impl, point, modifiers);
            Dispatcher.UIThread.RunJobs();
            return;
        }
        top.MouseMove(point, modifiers);
    }

    internal static void RawMouseUp(TopLevel top, Point point, MouseButton button, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        if (RawHeadless.TryImpl(top) is { } impl && RawHeadless.MouseUp is { } send)
        {
            Dispatcher.UIThread.RunJobs();
            send(impl, point, button, modifiers);
            Dispatcher.UIThread.RunJobs();
            return;
        }
        top.MouseUp(point, button, modifiers);
    }

    /// <summary>Cached delegates to Avalonia's internal headless window input methods so input helpers run jobs without
    /// forcing two Skia renders per raw event before the caller settles.</summary>
    private static class RawHeadless
    {
        private static readonly Type? InterfaceType = typeof(AvaloniaHeadlessPlatform).Assembly.GetType("Avalonia.Headless.IHeadlessWindow");

        public static readonly Action<object, Key, RawInputModifiers, PhysicalKey, string?>? KeyPress =
            Compile<Action<object, Key, RawInputModifiers, PhysicalKey, string?>>("KeyPress",
                typeof(Key), typeof(RawInputModifiers), typeof(PhysicalKey), typeof(string));

        public static readonly Action<object, Key, RawInputModifiers, PhysicalKey, string?>? KeyRelease =
            Compile<Action<object, Key, RawInputModifiers, PhysicalKey, string?>>("KeyRelease",
                typeof(Key), typeof(RawInputModifiers), typeof(PhysicalKey), typeof(string));

        public static readonly Action<object, string>? TextInput =
            Compile<Action<object, string>>("TextInput", typeof(string));

        public static readonly Action<object, Point, MouseButton, RawInputModifiers>? MouseDown =
            Compile<Action<object, Point, MouseButton, RawInputModifiers>>("MouseDown",
                typeof(Point), typeof(MouseButton), typeof(RawInputModifiers));

        public static readonly Action<object, Point, RawInputModifiers>? MouseMove =
            Compile<Action<object, Point, RawInputModifiers>>("MouseMove",
                typeof(Point), typeof(RawInputModifiers));

        public static readonly Action<object, Point, MouseButton, RawInputModifiers>? MouseUp =
            Compile<Action<object, Point, MouseButton, RawInputModifiers>>("MouseUp",
                typeof(Point), typeof(MouseButton), typeof(RawInputModifiers));

        public static object? TryImpl(TopLevel top) =>
            top.PlatformImpl is { } impl && InterfaceType?.IsInstanceOfType(impl) == true ? impl : null;

        private static TDelegate? Compile<TDelegate>(string name, params Type[] parameterTypes) where TDelegate : Delegate
        {
            if (InterfaceType?.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, parameterTypes) is not { } method)
            {
                return null;
            }
            System.Linq.Expressions.ParameterExpression target = System.Linq.Expressions.Expression.Parameter(typeof(object), "target");
            System.Linq.Expressions.ParameterExpression[] parameters = [.. parameterTypes.Select((t, i) => System.Linq.Expressions.Expression.Parameter(t, $"p{i}"))];
            System.Linq.Expressions.MethodCallExpression call = System.Linq.Expressions.Expression.Call(
                System.Linq.Expressions.Expression.Convert(target, InterfaceType), method, parameters);
            return System.Linq.Expressions.Expression.Lambda<TDelegate>(call, [target, .. parameters]).Compile();
        }
    }

    /// <summary>Long enough for the language server to start and load a small project, on a developer's machine.</summary>
    private static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(90);

    /// <summary>The dispatcher's own promotion of the timers that have come due to queued ticks, which a running frame
    /// does as its platform timer fires and which jobs run outside a frame never do.</summary>
    private static readonly Action<Dispatcher> PromoteTimers = typeof(Dispatcher).GetMethod("PromoteTimers", BindingFlags.Instance | BindingFlags.NonPublic) is { } promote
        ? promote.CreateDelegate<Action<Dispatcher>>()
        : throw new MissingMethodException("Avalonia's Dispatcher no longer has PromoteTimers, by which a settle fires the timers come due");

    /// <summary>Avalonia's own record of a top level's tooltip service, the control it last chose and its tip's delay, and
    /// where the pointer last stood on the screen, read for a wait's words alone (<see cref="TipsAround"/>), which say
    /// "unknown" where a version of Avalonia keeps them otherwise.</summary>
    private static readonly FieldInfo? TooltipService = typeof(TopLevel).GetField("_tooltipService", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo? TipControl = typeof(ToolTip).Assembly.GetType("Avalonia.Controls.ToolTipService")?.GetField("_tipControl", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo? ShowTimer = TipControl?.DeclaringType?.GetField("_timer", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly PropertyInfo? LastPointer = typeof(TopLevel).GetProperty("LastPointerPosition", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>The announcers a test hears (<see cref="Hears"/>), each with its window, whose gathering of words told a
    /// settle waits out while the window shows, as it draws nothing and so holds no background work.</summary>
    private static readonly ConditionalWeakTable<Passenger.App.Announcer, TopLevel> Heard = [];

    /// <summary>Has every settle from now on wait until the window's announcer has said what it gathered, for a test of what
    /// a screen reader hears.</summary>
    public static void Hears(TopLevel window, Passenger.App.Announcer announcer) => Heard.AddOrUpdate(announcer, window);

    private static bool Hearing() => Heard.Any(heard => heard.Value.IsVisible && heard.Key.IsGathering);

    /// <summary>Runs queued UI work and waits until the IDE is quiet: its background work landed (<see cref="BackgroundWork"/>),
    /// nothing in flight that no frame waits for (<see cref="Passenger.Core.InFlight"/>: a language server's request
    /// unanswered), every dispatcher timer that has come due fired, and the frame its last work laid out drawn
    /// (<see cref="Drawn"/>), so a look at bounds or a click finds what that work showed. Fails naming what was still busy,
    /// and since when.</summary>
    public static void Settle()
    {
        TimeSpan limit = SettleLimit.Scaled();
        if (!Settled(Deadline.In(limit)))
        {
            throw new TimeoutException($"The IDE was not quiet within {limit.TotalSeconds} s. Still busy:\n{Busy()}{ServerConversations()}{BuildsUnderWay()}{ProgramsRunning()}{IdeLogTail()}{ServerLogTail()}");
        }
    }

    /// <summary>Whether the IDE went quiet within the limit (scaled), as <see cref="Settle"/> waits for it, for a test that
    /// holds back work the IDE is never to wait for.</summary>
    public static bool Quiet(TimeSpan limit) => Settled(Deadline.In(limit.Scaled()));

    /// <summary>Waits until nothing holds what <paramref name="weak"/> names, collecting fully at each of the window's
    /// frames, so work its close left on the window's loop ends first; fails saying what then stays alive and why it
    /// matters, past <paramref name="limit"/> (scaled) where one is given. Takes no strong reference itself: the caller makes
    /// the object in a method of its own, not inlined.</summary>
    public static void Collected<T>(WeakReference<T> weak, string what, TimeSpan? limit = null) where T : class => WaitFor(() =>
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        Dispatcher.UIThread.RunJobs();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return !weak.TryGetTarget(out _);
    }, what, limit);

    /// <summary>What a blink of the caret allocates on the UI thread with the IDE at rest, the least of three: its frame of
    /// the editor, about 25 KB, which a wait draws whatever the IDE did whenever it outlasts the blink's 530 ms, so a measure
    /// of what a key costs takes out the blinks its wait drew (a slower server's longer wait draws more of them).</summary>
    public static long BlinkBytes(CodeEditor editor)
    {
        Settle();
        TimeSpan limit = SettleLimit.Scaled();
        long least = long.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            long blinks = editor.Blinks;
            long before = GC.GetAllocatedBytesForCurrentThread();
            if (!Settled(Deadline.In(limit), () => editor.Blinks > blinks))
            {
                throw new TimeoutException($"The caret did not blink with the IDE at rest within {limit.TotalSeconds} s (it blinks only in a focused editor). Still busy:\n{Busy()}");
            }
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return least;
    }

    private static bool Settled(Deadline limit, Func<bool>? also = null)
    {
        bool quietTicked = false;
        bool initialChecked = false;
        long lastBusyTick = 0;
        return Waiting.Until(() =>
        {
            Dispatcher.UIThread.RunJobs();
            PromoteTimers(Dispatcher.UIThread);
            Dispatcher.UIThread.RunJobs();
            if (BackgroundWork.Pending != 0 || Passenger.Core.InFlight.Count != 0)
            {
                quietTicked = false;
                long now = Stopwatch.GetTimestamp();
                if ((!initialChecked && !Drawn()) || (lastBusyTick != 0 && Stopwatch.GetElapsedTime(lastBusyTick, now) >= TimeSpan.FromMilliseconds(500)))
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    PromoteTimers(Dispatcher.UIThread);
                    Dispatcher.UIThread.RunJobs();
                    lastBusyTick = now;
                }
                else if (lastBusyTick == 0)
                {
                    lastBusyTick = now;
                }
                initialChecked = true;
                return false;
            }
            initialChecked = true;
            if (!quietTicked)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                PromoteTimers(Dispatcher.UIThread);
                Dispatcher.UIThread.RunJobs();
                quietTicked = true;
                if (BackgroundWork.Pending != 0 || Passenger.Core.InFlight.Count != 0)
                {
                    quietTicked = false;
                    return false;
                }
            }
            Draw();
            return BackgroundWork.Pending == 0 && Passenger.Core.InFlight.Count == 0 && !Hearing() && (also is null || also());
        }, limit.Left, every: TimeSpan.FromMilliseconds(2), scaled: false);
    }

    /// <summary>Runs what the window has queued (its layout among it) and draws until what that laid out is drawn
    /// (<see cref="Drawn"/>): at most three frames, since an animation always has a next one, and three always do.</summary>
    public static void Draw()
    {
        Dispatcher.UIThread.RunJobs();
        for (int frame = 0; frame < 3 && !Drawn(); frame++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>Whether Avalonia has laid out and drawn every window as its last work left it: no render or layout pass
    /// queued, no frame held back until the one before it was drawn, and none handed to the compositor but not yet drawn.
    /// Hit testing reads the last frame drawn, so until then a click lands on what the window showed before.</summary>
    private static bool Drawn()
    {
        object media = Passenger.Inspector.AvaloniaHooks.MediaContext();
        return NextRender.GetValue(media) is null
            && ((IReadOnlyCollection<Avalonia.Rendering.Composition.Compositor>)RequestedCommits.GetValue(media)!).Count == 0
            && ((System.Collections.ICollection)PendingBatches.GetValue(media)!).Count == 0;
    }

    private static readonly FieldInfo NextRender = Passenger.Inspector.AvaloniaHooks.MediaContextField("_nextRenderOp");

    private static readonly FieldInfo RequestedCommits = Passenger.Inspector.AvaloniaHooks.MediaContextField("_requestedCommits");

    private static readonly FieldInfo PendingBatches = Passenger.Inspector.AvaloniaHooks.MediaContextField("_pendingCompositionBatches");

    /// <summary>What the IDE was busy with as a wait gave up: each hold of background work by where it was taken, and each
    /// piece of work in flight, with how long it had been under way.</summary>
    public static string Busy()
    {
        long now = Stopwatch.GetTimestamp();
        IReadOnlyList<(string What, long Since)> held = BackgroundWork.Held();
        IReadOnlyList<(string What, long Since)> flying = Passenger.Core.InFlight.Now();
        int unnamed = BackgroundWork.Pending - held.Count;
        string busy = Passenger.Core.InFlight.Describe(held.Concat(flying).OrderBy(b => b.Since), now);
        return (busy.Length == 0 && unnamed <= 0 ? "  nothing named" : busy)
            + (unnamed > 0 ? $"\n  {unnamed} hold{(unnamed == 1 ? "" : "s")} of background work with no name" : string.Empty);
    }

    /// <summary>Where each language server's conversation stands while requests wait on it: what it was asked, whether it
    /// answers Passenger's check, what Passenger owes it, what has not yet reached it, and its last messages (#1233).</summary>
    private static string ServerConversations()
    {
        string conversations = Passenger.Lsp.LanguageServer.Conversations();
        return conversations.Length == 0 ? string.Empty : $"\nThe language servers' conversations:\n{conversations}";
    }

    /// <summary>What the project hosts were asked and have not answered, and whether their gate is held: no host's request is
    /// work a quiet wait waits for, so a wait that gave up with the IDE quiet may have stood on one.</summary>
    private static string HostsAsked()
    {
        string asked = Passenger.Workspace.ProjectHosts.Unanswered();
        return asked.Length == 0 ? string.Empty : $"\nThe project hosts had not answered:\n{asked}";
    }

    /// <summary>Where each open window's build stands as a wait gives up: the end of its Build window's output, and its dotnet
    /// command's tree and the compiler servers every build shares, each process with its state, and where the managed
    /// threads of the first few stood, which say where a build that never ended stopped (#3420). Read on the window's
    /// thread.</summary>
    internal static string BuildsUnderWay()
    {
        const int read = 6;
        List<string> said = [];
        List<int> running = [];
        foreach (Passenger.App.MainWindow window in Passenger.App.PassengerApp.Windows.Where(w => w.IsBuilding || w.Builder.IsRunning))
        {
            string[] output = window.BottomPanel.Build.Document.Snapshot.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            said.Add($"  {window.Folder}'s build, its Build window ending:");
            said.AddRange(output.TakeLast(15).Select(line => $"    {Cut(line)}"));
            if (window.Builder.ProcessId is { } build)
            {
                int[] tree = [build, .. Processes.Descendants(build)];
                running.AddRange(tree);
                said.Add("  its processes:");
                said.AddRange(Processes.States(tree).Select(line => $"    {Cut(line)}"));
            }
        }
        if (said.Count == 0)
        {
            return string.Empty;
        }
        IReadOnlyList<int> servers = Processes.CompilerServers();
        said.Add("  the compiler servers:");
        said.AddRange(Processes.States(servers).Select(line => $"    {Cut(line)}"));
        return $"\nThe builds under way:\n{string.Join('\n', said)}{string.Concat(running.Concat(servers).Distinct().Take(read).Select(id => ManagedStacks.Describe(Cut(Processes.Describe(id)), id)))}";

        static string Cut(string line) => line.Length <= 300 ? line : $"{line[..300]}…";
    }

    /// <summary>The programs still running under the tests' process, with their command lines, which say where work waiting
    /// on a program stopped: a git, a helper it started, or a stand-in's server.</summary>
    private static string ProgramsRunning()
    {
        IReadOnlyList<int> running = Processes.Descendants(Environment.ProcessId);
        return running.Count == 0
            ? string.Empty
            : $"\nPrograms running under the tests:\n{string.Join('\n', running.Take(40).Select(id => $"  {Cut(Processes.Describe(id))}"))}";

        static string Cut(string line) => line.Length <= 300 ? line : $"{line[..300]}…";
    }

    /// <summary>What the IDE stood on as a wait that gives up says it, a part at a time for a hang's report to write each as
    /// it reads it (<see cref="HangReportsAttribute"/>), those that read files before those that read the IDE's state.</summary>
    internal static IEnumerable<Func<string>> StoodParts() =>
        [ProgramsRunning, IdeLogTail, ServerLogTail, () => $"\nStill busy:\n{Busy()}", HostsAsked, ServerConversations];

    /// <summary>The end of the IDE's own log, which names an exception that left background work waiting for good.</summary>
    internal static string IdeLogTail()
    {
        string[] lines = IdeLog().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? string.Empty : $"\nThe IDE's log ends:\n{string.Join('\n', lines.TakeLast(25))}";
    }

    /// <summary>The end of the newest language server's log, which says where a project load that never ended stopped. The
    /// server writes it line by line, so unlike the IDE's own log there is no queue to flush first. Newest by when it was
    /// begun: a Windows directory listing dates a file still open by its last close, so a server still running looks older
    /// than the one shut down for it.</summary>
    internal static string ServerLogTail()
    {
        DirectoryInfo logs = new(Passenger.App.CSharp.CSharpService.LogFolder);
        if (!logs.Exists || logs.EnumerateFiles("server-*.log").OrderByDescending(f => f.CreationTimeUtc).FirstOrDefault() is not { } newest)
        {
            return string.Empty;
        }
        string[] lines = Shared(newest.FullName).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        string begun = newest.CreationTime.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        return $"\nThe newest language server's log ({newest.Name}, begun {begun}) {(lines.Length == 0 ? "is empty" : "ends:")}\n{string.Join('\n', lines.TakeLast(25))}";
    }

    /// <summary>Waits for something to become true, running the dispatcher's loop (and so its timers)
    /// meanwhile, and ends with the window laid out and drawn as it then stands; fails naming what never happened. What it waits for may hold background work all along (a build, a test
    /// run), which it then waits out for as long as it waits, not for <see cref="Settle"/>'s own limit alone.</summary>
    public static void WaitFor(Func<bool> condition, string what, TimeSpan? limit = null) => WaitFor(condition, () => what, limit);

    /// <summary><see cref="WaitFor(Func{bool}, string, TimeSpan?)"/> whose words are made as it gives up, so what it says
    /// of the window (its status, a model's state) is what stood then, not how the wait began.</summary>
    public static void WaitFor(Func<bool> condition, Func<string> what, TimeSpan? limit = null) =>
        WaitFor(condition, what, limit, wakeOn: null);

    private static void WaitFor(Func<bool> condition, Func<string> what, TimeSpan? limit, Task? wakeOn)
    {
        TimeSpan within = (limit ?? SettleLimit).Scaled();
        Deadline until = Deadline.In(within);
        using WakeSignal? signal = wakeOn is { IsCompleted: false } ? new WakeSignal(wakeOn) : null;
        while (!condition())
        {
            if (until.Passed)
            {
                throw new TimeoutException($"Waited {within.TotalSeconds} s{Limits.SpentSaid()} for {what()}{HostsAsked()}{BuildsUnderWay()}{Limits.WhereTheTimeWent()}");
            }
            Frame(signal);
            if (wakeOn is not null && !wakeOn.IsCompleted)
            {
                continue;
            }
            if (!Settled(Deadline.Later(Deadline.In(SettleLimit.Scaled()), until)))
            {
                throw new TimeoutException($"The IDE was not quiet while waiting {within.TotalSeconds} s for {what()}. Still busy:\n{Busy()}{ServerConversations()}{HostsAsked()}{BuildsUnderWay()}{ProgramsRunning()}{IdeLogTail()}{ServerLogTail()}");
            }
        }
        // What it waited for may have landed with none of the window's jobs run since (a read that ended at once).
        Draw();
    }

    /// <summary>Waits on the UI thread for a task (a run the window started, an agent's call, a program of the test's
    /// own) as <see cref="WaitFor"/> waits, the window's loop running its continuations meanwhile, and gives its answer,
    /// read only once it has ended, so the thread is never held on it.</summary>
    public static T Await<T>(Task<T> task, string what, TimeSpan? limit = null)
    {
        WaitFor(() => task.IsCompleted, () => what, limit, wakeOn: task);
        return task.IsCompleted ? task.GetAwaiter().GetResult() : throw NotEnded(what);
    }

    /// <inheritdoc cref="Await{T}(Task{T}, string, TimeSpan?)"/>
    public static void Await(Task task, string what, TimeSpan? limit = null)
    {
        WaitFor(() => task.IsCompleted, () => what, limit, wakeOn: task);
        if (!task.IsCompleted)
        {
            throw NotEnded(what);
        }
        task.GetAwaiter().GetResult();
    }

    /// <summary><see cref="Await{T}(Task{T}, string, TimeSpan?)"/> while background work is still under way (a held
    /// start, a git made slow), the loop run as <see cref="PumpUntil"/> runs it, never waiting for that work to land.</summary>
    public static T AwaitPumped<T>(Task<T> task, string what, TimeSpan? limit = null)
    {
        PumpUntil(() => task.IsCompleted, what, limit, wakeOn: task);
        return task.IsCompleted ? task.GetAwaiter().GetResult() : throw NotEnded(what);
    }

    /// <inheritdoc cref="AwaitPumped{T}(Task{T}, string, TimeSpan?)"/>
    public static void AwaitPumped(Task task, string what, TimeSpan? limit = null)
    {
        PumpUntil(() => task.IsCompleted, what, limit, wakeOn: task);
        if (!task.IsCompleted)
        {
            throw NotEnded(what);
        }
        task.GetAwaiter().GetResult();
    }

    /// <summary>Another program writes a file of the window's folder: done once the folder's watcher has heard of it and all that
    /// began has landed.</summary>
    public static void WrittenElsewhere(Passenger.App.MainWindow window, string path, string text)
    {
        bool heard = false;
        void Heard(object? sender, Passenger.App.Workspace.FolderChanges changes) => heard |= changes.Paths.Contains(path);
        window.FolderWatcher!.Changed += Heard;
        try
        {
            File.WriteAllText(path, text);
            WaitFor(() => heard, $"the folder's watcher to hear of {Path.GetFileName(path)} written elsewhere");
            Settle();
        }
        finally
        {
            window.FolderWatcher!.Changed -= Heard;
        }
    }

    /// <summary>The system takes a window's activation away, as the person going to another window or program does: headless
    /// windows are otherwise all active at once.</summary>
    public static void Leave(Window window)
    {
        PlatformTells<Action>(window, "Deactivated")?.Invoke();
        Settle();
    }

    /// <summary>The window's platform tells it its state, as X11's does only once the window manager has taken it: the
    /// headless platform tells none of its own, a state set on the window standing as set.</summary>
    public static void TellState(Window window, WindowState state) => PlatformTells<Action<WindowState>>(window, "WindowStateChanged")?.Invoke(state);

    /// <summary>The way a window's platform tells it news (its Deactivated, its WindowStateChanged), taken from Avalonia's
    /// headless window, whose interface keeps it from callers outside Avalonia.</summary>
    private static T? PlatformTells<T>(Window window, string news) where T : Delegate
    {
        object shown = window.PlatformImpl ?? throw new InvalidOperationException($"{window.Title} has no window of the platform's to tell its {news}");
        PropertyInfo told = shown.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(p => p.Name.EndsWith(news, StringComparison.Ordinal) && p.PropertyType == typeof(T))
            ?? throw new InvalidOperationException($"Avalonia's headless window no longer tells its window news through {news} ({shown.GetType().Name})");
        return (T?)told.GetValue(shown);
    }

    /// <summary>A finger's fling: put down on the window at <paramref name="from"/>, drawn to <paramref name="to"/> in
    /// <paramref name="moves"/> moves and let go there, given through the window's own way in as its platform gives touch,
    /// each stamped a frame after the last with no frame drawn between, as Avalonia's velocity tracker takes a finger at
    /// rest from a move stamped over 40 ms after the last or a release over 40 ms after it, which a slow machine's frames
    /// between headless moves make of every fling.</summary>
    public static void Fling(Window window, Point from, Point to, int moves)
    {
        object shown = window.PlatformImpl ?? throw new InvalidOperationException($"{window.Title} has no window of the platform's to touch");
        Assembly avalonia = typeof(RawInputModifiers).Assembly;
        Type touch = avalonia.GetType("Avalonia.Input.Raw.RawTouchEventArgs") ?? throw Unreachable("RawTouchEventArgs");
        Type finger = avalonia.GetType("Avalonia.Input.TouchDevice") ?? throw Unreachable("TouchDevice");
        object root = shown.GetType().GetProperty("InputRoot")?.GetValue(shown) ?? throw Unreachable("its window's InputRoot");
        Delegate input = shown.GetType().GetProperty("Input")?.GetValue(shown) as Delegate ?? throw Unreachable("its window's Input");
        using IDisposable device = (IDisposable)(Activator.CreateInstance(finger) ?? throw Unreachable("a TouchDevice made"));
        ulong stamp = 0;
        void Give(RawPointerEventType type, Point at)
        {
            stamp += 16;
            input.DynamicInvoke(Activator.CreateInstance(touch, device, stamp, root, type, at, RawInputModifiers.None, 1L));
        }
        Give(RawPointerEventType.TouchBegin, from);
        for (int move = 1; move <= moves; move++)
        {
            Give(RawPointerEventType.TouchUpdate, from + (to - from) * move / moves);
        }
        Give(RawPointerEventType.TouchEnd, to);
        Draw();

        static InvalidOperationException Unreachable(string what) =>
            new($"Avalonia's touch input is no longer reachable as a platform gives it: {what} is gone");
    }

    /// <summary>Closes a window as the application's shutdown does (the application menu's Quit on macOS): its owned windows
    /// asked first, each with the same reason.</summary>
    public static void CloseAsQuit(Window window) => CloseAsShutdown(window, signsOut: false);

    /// <summary>Closes a window as Windows does as its person signs out or shuts it down, which Avalonia tells as the application's shutdown.</summary>
    public static void CloseAsSignOut(Window window) => CloseAsShutdown(window, signsOut: true);

    private static void CloseAsShutdown(Window window, bool signsOut)
    {
        bool was = Passenger.App.SystemEnd.SignsOutAsQuit;
        Passenger.App.SystemEnd.SignsOutAsQuit = signsOut;
        try
        {
            Close(window, WindowCloseReason.ApplicationShutdown, whateverItAsks: false);
        }
        finally
        {
            Passenger.App.SystemEnd.SignsOutAsQuit = was;
        }
    }

    /// <summary>Closes a window as the system does as its session ends, which it may refuse.</summary>
    public static void CloseAsSessionEnds(Window window) => Close(window, WindowCloseReason.OSShutdown, whateverItAsks: false);

    /// <summary>Closes a window as the system's shutdown does, which asks nothing, and though it refuses that too.</summary>
    public static void CloseWhateverItAsks(Window window) => Close(window, WindowCloseReason.OSShutdown, whateverItAsks: true);

    private static void Close(Window window, WindowCloseReason reason, bool whateverItAsks)
    {
        MethodInfo close = typeof(Window).GetMethod("CloseCore", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Avalonia no longer closes a window for the system's shutdown through Window.CloseCore");
        close.Invoke(window, [reason, false, whateverItAsks]);
    }

    /// <summary>Has the system end Passenger, as its signal does once it reaches the window's thread (<see
    /// cref="Passenger.App.SystemEnd"/>), but for the process, which is every test's; <paramref name="then"/> is done before the
    /// request is forgotten, as what the process does last.</summary>
    public static void EndedBySystem(Action? then = null)
    {
        try
        {
            Passenger.App.SystemEnd.CloseWindows();
            Settle();
            then?.Invoke();
        }
        finally
        {
            Passenger.App.SystemEnd.Forget();
        }
    }

    /// <summary>Whether what a closed window started ended within its limit and a moment more, as the IDE's process waits for
    /// it before it goes (<see cref="Passenger.App.MainWindow.EndLimit"/>), the loop running meanwhile; its fault thrown.</summary>
    public static bool Ended(Passenger.App.MainWindow window)
    {
        if (window.Ended is not { } ended)
        {
            return false;
        }
        Pumped(() => ended.IsCompleted, Passenger.App.MainWindow.EndLimit + TimeSpan.FromSeconds(5), scaled: false, wakeOn: ended);
        if (!ended.IsCompleted)
        {
            return false;
        }
        ended.GetAwaiter().GetResult();
        return true;
    }

    /// <summary>What a wait that came back with its task not ended throws, which its own limit makes it never do.</summary>
    private static InvalidOperationException NotEnded(string what) => new($"The wait for {what} came back before it ended");

    /// <summary>Waits for a launch the window started (Run, Debug, Profile, a test run) as <see cref="Await"/> does, and
    /// fails unless it started, with its refusal, the build's own errors (<see cref="BuildErrors"/>) and, in a test of
    /// minutes, where its time went (<see cref="Limits.WhereTheTimeWent"/>).</summary>
    public static void Launched(Passenger.App.MainWindow window, Task<string?> launch, string what, TimeSpan? limit = null)
    {
        if (Started(window, launch, what, limit) is { } refused)
        {
            throw new Xunit.Sdk.XunitException($"Waiting for {what}, the window refused: {refused}{BuildErrors(window)}{Limits.WhereTheTimeWent()}");
        }
    }

    /// <summary>Waits for a launch whose refusal is words (Run's, Debug's, Profile's), as the other does, failing with them
    /// in English.</summary>
    public static void Launched(Passenger.App.MainWindow window, Task<Passenger.Core.Words?> launch, string what, TimeSpan? limit = null)
    {
        if (Started(window, launch, what, limit) is { } refused)
        {
            throw new Xunit.Sdk.XunitException($"Waiting for {what}, the window refused: {refused.English}{BuildErrors(window)}{Limits.WhereTheTimeWent()}");
        }
    }

    /// <summary>A launch's answer once it ended, as <see cref="Await{T}"/> gives it; a wait that gives up says the stage the
    /// window last said of it, where it stood.</summary>
    private static T Started<T>(Passenger.App.MainWindow window, Task<T> launch, string what, TimeSpan? limit)
    {
        WaitFor(() => launch.IsCompleted, () => $"{what}, the window last saying \"{window.Status}\"", limit, wakeOn: launch);
        return launch.IsCompleted ? launch.GetAwaiter().GetResult() : throw NotEnded(what);
    }

    /// <summary>The status bar's words and the last build's own errors after them, for a failure message: of a build that
    /// failed the status bar says only how many errors it had, and CI's runs keep only what the message says.</summary>
    public static string Said(Passenger.App.MainWindow window) => $"{window.Status}{BuildErrors(window)}";

    /// <summary>The last build's errors as MSBuild wrote them (place, code, text, a long one's first lines), each on a line
    /// of its own after a line break; when the build failed with none read, the Build window's last lines; empty when it
    /// had none.</summary>
    public static string BuildErrors(Passenger.App.MainWindow window)
    {
        Passenger.App.Run.Problem[] errors = [.. window.BottomPanel.Problems.Problems.Where(p => p.Severity == Passenger.App.Run.ProblemSeverity.Error)];
        if (errors.Length > 0)
        {
            return "\nThe build's errors:\n" + string.Join('\n', errors.Select(p =>
                $"{p.Path ?? p.Project}({p.Position.Line + 1},{p.Position.Column + 1}): error {p.Code}: {string.Join("\n    ", p.Message.Split('\n').Take(4))}"));
        }
        if (window.Status?.Contains("failed", StringComparison.OrdinalIgnoreCase) != true)
        {
            return string.Empty;
        }
        string[] lines = window.BottomPanel.Build.Document.Snapshot.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? string.Empty : $"\nThe Build window ends:\n{string.Join('\n', lines.TakeLast(30))}";
    }

    /// <summary>Lets the window's background work land, as a screenshot does, then finds what it shows, with no wait of
    /// the test's own: what that work brings (Git's answers, a search's) must be work the window counts.</summary>
    public static void Landed(Func<bool> shown, string what) => Landed(shown, () => what);

    /// <summary><see cref="Landed(Func{bool}, string)"/>, what the window lacks said as it stands once the work has landed.</summary>
    public static void Landed(Func<bool> shown, Func<string> what)
    {
        Settle();
        if (!shown())
        {
            Assert.Fail($"Once its background work had landed the window still lacked {what()}");
        }
    }

    /// <summary><see cref="Landed(Func{bool}, string)"/> for a task that work ends (a diff opening, a commit), failing
    /// unless it has ended once the work has landed, and its answer.</summary>
    public static T Landed<T>(Task<T> task, string what)
    {
        Settle();
        if (!task.IsCompleted)
        {
            throw new Xunit.Sdk.XunitException($"Once its background work had landed the window still lacked {what}");
        }
        return task.GetAwaiter().GetResult();
    }

    /// <summary>Waits for the parse of a C# file's text as it stands to land, its folds with it, and for the frame that
    /// landing laid out to be drawn: what a key costs its parse, without the work held off until typing pauses (the
    /// breadcrumbs' outline), which the next key puts off again as a person's does.</summary>
    public static void Parsed(Passenger.Languages.CSharp.CSharpHighlighter syntax)
    {
        PumpUntil(() => syntax.Newest is not null, "the parse of the text as it stands");
        Draw();
    }

    /// <summary>Waits for something to become true while background work is still under way (a git made slow, an answer
    /// held back), running the dispatcher's loop but never waiting for that work to land as <see cref="WaitFor"/> does.</summary>
    public static void PumpUntil(Func<bool> condition, string what, TimeSpan? limit = null) =>
        PumpUntil(condition, what, limit, wakeOn: null);

    private static void PumpUntil(Func<bool> condition, string what, TimeSpan? limit, Task? wakeOn)
    {
        TimeSpan within = (limit ?? TimeSpan.FromSeconds(90)).Scaled();
        if (!Pumped(condition, within, scaled: false, wakeOn: wakeOn))
        {
            throw new TimeoutException($"Waited {within.TotalSeconds} s for {what}{BuildsUnderWay()}");
        }
    }

    /// <summary>Whether something became true within the limit (scaled unless said), the dispatcher's loop running as
    /// <see cref="PumpUntil"/> runs it, for a caller that goes on either way.</summary>
    public static bool Pumped(Func<bool> condition, TimeSpan limit, bool scaled = true, Task? wakeOn = null)
    {
        Deadline until = Deadline.In(scaled ? limit.Scaled() : limit);
        using WakeSignal? signal = wakeOn is { IsCompleted: false } ? new WakeSignal(wakeOn) : null;
        while (!condition())
        {
            if (until.Passed)
            {
                return false;
            }
            Frame(signal);
        }
        return true;
    }

    private static long lastPumpTick;

    /// <summary>One frame of the dispatcher's loop, its timers firing, waking early when <paramref name="signal"/> ends.</summary>
    private static void Frame(WakeSignal? signal = null)
    {
        if (signal is not null && signal.TryPump(TimeSpan.FromMilliseconds(20)))
        {
            return;
        }
        PumpFrame(TimeSpan.FromMilliseconds(20));
    }

    /// <summary>Pumps Avalonia's dispatcher for <paramref name="span"/> without forcing full Skia renders while background work is busy.</summary>
    private static void PumpFrame(TimeSpan span)
    {
        DispatcherFrame frame = new();
        DispatcherTimer timer = new(span, DispatcherPriority.Send, (_, _) => frame.Continue = false);
        timer.Start();
        try
        {
            Dispatcher.UIThread.PushFrame(frame);
        }
        finally
        {
            timer.Stop();
        }
        Dispatcher.UIThread.RunJobs();
        if (Drawn())
        {
            return;
        }
        bool busy = BackgroundWork.Pending != 0 || Passenger.Core.InFlight.Count != 0;
        long now = Stopwatch.GetTimestamp();
        if (!busy || lastPumpTick == 0 || Stopwatch.GetElapsedTime(lastPumpTick, now) >= TimeSpan.FromMilliseconds(250))
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Dispatcher.UIThread.RunJobs();
            lastPumpTick = now;
        }
    }

    /// <summary>Registers one continuation per wait so a completing task wakes the active dispatcher frame without leaking callbacks.</summary>
    private sealed class WakeSignal : IDisposable
    {
        private readonly Dispatcher dispatcher = Dispatcher.UIThread;
        private readonly Lock gate = new();
        private readonly Task task;
        private DispatcherFrame? active;
        private bool disposed;

        public WakeSignal(Task task)
        {
            this.task = task;
            task.ConfigureAwait(false).GetAwaiter().UnsafeOnCompleted(OnCompleted);
        }

        public bool TryPump(TimeSpan span)
        {
            if (task.IsCompleted)
            {
                return false;
            }
            DispatcherFrame frame = new();
            DispatcherTimer timer = new(span, DispatcherPriority.Send, (_, _) => frame.Continue = false);
            timer.Start();
            lock (gate)
            {
                if (disposed || task.IsCompleted)
                {
                    timer.Stop();
                    return false;
                }
                active = frame;
            }
            try
            {
                Dispatcher.UIThread.PushFrame(frame);
            }
            finally
            {
                lock (gate)
                {
                    active = null;
                }
                timer.Stop();
            }
            Dispatcher.UIThread.RunJobs();
            return true;
        }

        private void OnCompleted()
        {
            lock (gate)
            {
                if (disposed || active is not { } frame)
                {
                    return;
                }
                dispatcher.Post(() => frame.Continue = false, DispatcherPriority.Send);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                active = null;
            }
        }
    }

    /// <summary>Time that must pass for what a test checks, the window running all along as on a desktop: a debounce it
    /// measures, a moment in which nothing is to happen. Never a wait for something to happen, which is
    /// <see cref="WaitFor"/>'s or <see cref="PumpUntil"/>'s; nor scaled, being no limit. <paramref name="why"/> says what
    /// the time is for, as the test's reader needs to know.</summary>
    public static void Hold(TimeSpan time, string why)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(why);
#pragma warning disable RS0030 // Time a test needs the window to run for, named.
        Passenger.App.Screenshot.Pump(time);
#pragma warning restore RS0030
    }

    /// <summary>The window's thread kept busy for a while, running nothing, as a heavy frame keeps it: for a test of what
    /// the IDE does while its window falls behind.</summary>
    public static void Stall(TimeSpan time, string why) => Waiting.For(time, why);

    /// <summary>A task of the test's own on the thread pool waited for with the window's thread running nothing, as
    /// <see cref="Stall"/> keeps it: for a measure of what the task alone allocates, which the window's own frames would
    /// add to. Its answer, read once it has ended; fails naming it once the limit (scaled) has passed.</summary>
    public static T Idle<T>(Task<T> task, string what, TimeSpan? limit = null)
    {
        TimeSpan within = (limit ?? SettleLimit).Scaled();
        Waiting.Until(() => task.IsCompleted, within, scaled: false);
        if (!task.IsCompleted)
        {
            throw new TimeoutException($"Waited {within.TotalSeconds} s for {what}, the window's thread idle");
        }
        return task.GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="Idle{T}(Task{T}, string, TimeSpan?)"/>
    public static void Idle(Task task, string what, TimeSpan? limit = null)
    {
        TimeSpan within = (limit ?? SettleLimit).Scaled();
        Waiting.Until(() => task.IsCompleted, within, scaled: false);
        if (!task.IsCompleted)
        {
            throw new TimeoutException($"Waited {within.TotalSeconds} s for {what}, the window's thread idle");
        }
        task.GetAwaiter().GetResult();
    }

    /// <summary>A click as a person's mouse makes it, pressed and let go at the control's centre (or a point in it) in the
    /// window or popup showing it, once that is drawn; fails unless the control is shown, enabled and what the pointer finds
    /// there, since a click it would miss does nothing for a person. Then lets what it ran land, unless told not to (a
    /// click during work that holds background work, which the test pumps through itself).</summary>
    public static void Click(Control control, Point? at = null, RawInputModifiers modifiers = RawInputModifiers.None, bool settle = true) =>
        Click(control, at, MouseButton.Left, modifiers, settle);

    /// <summary>Opens a tab as a person does: a click on it where it stands in its row, else on the row's Hidden Tabs and its
    /// item there, as a tab with no room has gone behind them.</summary>
    public static void OpenTab(Avalonia.Controls.Primitives.ToggleButton tab)
    {
        if (!Passenger.App.ShrinkingRow.HasGone(tab))
        {
            Click(tab);
            return;
        }
        Control hidden = (tab.GetVisualParent() as Passenger.App.ShrinkingRow)?.Lister ?? throw new Xunit.Sdk.XunitException($"{Named(tab)} went whole from a row with no Hidden Tabs");
        Click(hidden);
        ContextMenu menu = TopLevel.GetTopLevel(tab)!.GetVisualDescendants().OfType<ContextMenu>().FirstOrDefault(m => m.IsOpen)
            ?? throw new Xunit.Sdk.XunitException($"Hidden Tabs opened no menu to choose {Named(tab)} from");
        Choose(menu, tab.Content as string ?? throw new Xunit.Sdk.XunitException($"{Named(tab)} has no words for Hidden Tabs to list"));
    }

    /// <summary>A click as <see cref="Click(Control, Point?, RawInputModifiers, bool)"/> makes one, its button held down while
    /// <paramref name="meanwhile"/> runs (work landing between a person's press and release), then let go where it went down.</summary>
    public static void ClickAcross(Control control, Action meanwhile)
    {
        (TopLevel top, Point point) = Aim(control, null);
        (top, point) = Apart(control, null, top, point);
        RawMouseDown(top, point, MouseButton.Left);
        meanwhile();
        RawMouseUp(top, point, MouseButton.Left);
        Clicked(top, point);
        Settle();
    }

    /// <summary>The middle of the swatch an editor draws before the colour <paramref name="written"/> writes, at its
    /// <paramref name="nth"/> place in the text from the first, waited for until it is drawn.</summary>
    public static Point Swatch(CodeEditor editor, string written, int nth = 0)
    {
        string text = editor.Document.Snapshot.ToString();
        int offset = -1;
        for (int i = 0; i <= nth; i++)
        {
            offset = text.IndexOf(written, offset + 1, StringComparison.Ordinal);
        }
        Assert.True(offset >= 0, $"The editor's text holds {written} fewer than {nth + 1} times");
        WaitFor(() => editor.SwatchBox(offset) is not null, () => $"the swatch before {written}, at {offset}; the swatches stand at "
            + string.Join(", ", editor.InlayHints.Where(h => h.Kind == InlayHintKind.Swatch).Select(h => h.Offset)));
        return editor.SwatchBox(offset)!.Value.Center;
    }

    /// <summary>The pointer brought to rest over a control (its centre, or a point in it) as a person's mouse brings it, with
    /// modifiers held when given, once the control is drawn and is what the pointer finds there, as
    /// <see cref="Click(Control, Point?, RawInputModifiers, bool)"/> aims; then lets what it ran land.</summary>
    public static void Hover(Control control, Point? at = null, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        (TopLevel top, Point point) = Aim(control, at);
        RawMouseMove(top, point, modifiers);
        Settle();
    }

    /// <summary>The pointer brought to rest on a character of an editor's text, the one way a test points at text: the
    /// text scrolled into view first where it lies past the editor's edge, as a person scrolls to what they point at, and
    /// aimed as <see cref="Hover"/> aims, so the rest lands on the text and not on what covers it or lies past it. It waits
    /// for nothing after, the caller waiting for what it checks (a card, a link, the window's loop run); where it rests,
    /// in its window.</summary>
    public static Point RestOn(CodeEditor editor, int offset)
    {
        double at = editor.PointOf(offset).Y;
        if (at < 0 || at + editor.LineHeight > editor.Bounds.Height)
        {
            editor.ScrollTo(new Vector(editor.ScrollOffset.X, editor.ScrollOffset.Y + at - (editor.Bounds.Height / 3)));
        }
        (TopLevel top, Point point) = Aim(editor, editor.PointOf(offset) + new Point(1, editor.LineHeight / 2));
        RawMouseMove(top, point, RawInputModifiers.None);
        return point;
    }

    /// <summary>Chooses a drop-down's choice given words (<see cref="DropDown.Choices"/>) by its English.</summary>
    public static void Choose(ComboBox list, string choice) => list.SelectedItem = list.Items.OfType<ComboBoxItem>().Single(item => WordsOf(item) == choice);

    /// <summary>The words a control shows in English, the one way a test reads them: of <paramref name="property"/>, else its
    /// own (a button's Content, a menu item's or tab's Header, a text block's Text, a window's Title), the English of the words given
    /// it through ShownWords while it still shows them, else the text it was given; fails where it shows no words.</summary>
    public static string WordsOf(AvaloniaObject control, AvaloniaProperty? property = null)
    {
        AvaloniaProperty of = property ?? control switch
        {
            Window => Window.TitleProperty,
            Avalonia.Controls.Primitives.HeaderedContentControl => Avalonia.Controls.Primitives.HeaderedContentControl.HeaderProperty,
            ContentControl => ContentControl.ContentProperty,
            Avalonia.Controls.Primitives.HeaderedSelectingItemsControl => Avalonia.Controls.Primitives.HeaderedSelectingItemsControl.HeaderProperty,
            Avalonia.Controls.Primitives.HeaderedItemsControl => Avalonia.Controls.Primitives.HeaderedItemsControl.HeaderProperty,
            TextBox => TextBox.TextProperty,
            TextBlock => TextBlock.TextProperty,
            _ => throw new Xunit.Sdk.XunitException($"A {control.GetType().Name} has no words of its own: name the property to read"),
        };
        // A break between a name's parts draws nothing.
        object? shown = control.GetValue(of) is string drawn ? drawn.Replace(Passenger.App.TrimmedTip.PartBreak.ToString(), string.Empty, StringComparison.Ordinal) : control.GetValue(of);
        return ShownWords.Of(control, of) is { } words && Equals(shown, words.Shown) ? words.English
            : shown as string ?? throw new Xunit.Sdk.XunitException($"A {control.GetType().Name}'s {of.Name} shows no words but {shown?.GetType().Name ?? "nothing"}");
    }

    /// <summary>The words a control's open tip shows, as the tip lays them out; fails where none of its is open.</summary>
    public static TextBlock TipWords(Control control)
    {
        TopLevel top = TopLevel.GetTopLevel(control) ?? throw new Xunit.Sdk.XunitException($"{Named(control)} is in no window, so it shows no tip");
        ToolTip tip = top.GetVisualDescendants().OfType<ToolTip>().FirstOrDefault(t => t.Parent is Avalonia.Controls.Primitives.Popup { PlacementTarget: { } owner } && owner == control)
            ?? throw new Xunit.Sdk.XunitException($"{Named(control)} shows no tip");
        return tip.Content as TextBlock ?? tip.GetVisualDescendants().OfType<TextBlock>().Single();
    }

    /// <summary>What a wait for a control's tip finds instead, for its words: whether the control is shown (a label, cut
    /// short), the control the tooltip service last chose, and in the control's window and each under it, whether the
    /// pointer is over it, what it finds where the pointer last stood, and whose tips are open there.</summary>
    public static string TipsAround(Control control)
    {
        List<string> said = [$"{Named(control)} {(control.IsEffectivelyVisible ? "shown" : "hidden")}"
            + (control is TextBlock label ? Passenger.App.TrimmedTip.IsCutShort(label) ? " cut short" : " whole" : string.Empty)
            + (ToolTip.GetTip(control) is null ? " with no tip" : string.Empty)];
        TopLevel? top = TopLevel.GetTopLevel(control);
        object? service = top is null ? null : TooltipService?.GetValue(top);
        said.Add(service is null || TipControl is null ? "the tooltip service's choice unknown"
            : TipControl.GetValue(service) is Control chosen ? $"the tooltip service on {Named(chosen)}" + (ShowTimer?.GetValue(service) is null ? string.Empty : ", its tip's delay running")
            : "the tooltip service on nothing");
        for (TopLevel? window = top; window is not null; window = (window as Avalonia.Controls.Primitives.PopupRoot)?.ParentTopLevel)
        {
            string[] open = [.. window.GetVisualDescendants().OfType<Control>().Where(ToolTip.GetIsOpen).Select(Named)];
            string pointer = !window.IsPointerOver ? "not over it"
                : LastPointer?.GetValue(window) is PixelPoint last && window.InputHitTest(window.PointToClient(last), enabledElementsOnly: false) is Control found
                ? $"over it, on {Covering(found)}" : "over it, on nothing known";
            said.Add($"{Named(window)}: the pointer {pointer}; tips open: {(open.Length == 0 ? "none" : string.Join(", ", open))}");
        }
        return string.Join("; ", said);
    }

    /// <summary>A right click as <see cref="Click(Control, Point?, RawInputModifiers, bool)"/> makes a click, which opens
    /// the menu of what is there.</summary>
    public static void RightClick(Control control, Point? at = null) => Click(control, at, MouseButton.Right, RawInputModifiers.None, settle: true);

    /// <summary>A middle click as <see cref="Click(Control, Point?, RawInputModifiers, bool)"/> makes a click, with modifiers
    /// held when given: which closes a tab, and in the editor does what the keymap gives its gesture.</summary>
    public static void MiddleClick(Control control, Point? at = null, RawInputModifiers modifiers = RawInputModifiers.None) =>
        Click(control, at, MouseButton.Middle, modifiers, settle: true);

    /// <summary>A press of one of the mouse's side buttons over a control, as <see cref="Click(Control, Point?, RawInputModifiers, bool)"/>
    /// makes a click: <see cref="MouseButton.XButton1"/> is Back's, as every platform reports it, XButton2 Forward's. More
    /// presses (<paramref name="times"/>), or one right after a left click there (<paramref name="afterClick"/>), go with no
    /// pause between, as a quick hand makes them, and fail unless the platform counted the side button's presses as one run
    /// of clicks, the left click a run of its own, since a press of another button starts a new run.</summary>
    public static void SideClick(Control control, MouseButton side, Point? at = null, int times = 1, bool afterClick = false)
    {
        Assert.True(side is MouseButton.XButton1 or MouseButton.XButton2, $"{side} is not a side button");
        if (times == 1 && !afterClick)
        {
            Click(control, at, side, RawInputModifiers.None, settle: true);
            return;
        }
        (TopLevel top, Point point) = Aim(control, at);
        (top, point) = Apart(control, at, top, point);
        List<int> counts = [];
        EventHandler<PointerPressedEventArgs> pressed = (_, e) => counts.Add(e.ClickCount);
        top.AddHandler(InputElement.PointerPressedEvent, pressed, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        try
        {
            if (afterClick)
            {
                RawMouseDown(top, point, MouseButton.Left);
                RawMouseUp(top, point, MouseButton.Left);
            }
            for (int i = 0; i < times; i++)
            {
                RawMouseDown(top, point, side);
                RawMouseUp(top, point, side);
            }
        }
        finally
        {
            top.RemoveHandler(InputElement.PointerPressedEvent, pressed);
        }
        Clicked(top, point);
        int[] run = afterClick ? [1, .. Enumerable.Range(1, times)] : [.. Enumerable.Range(1, times)];
        Assert.True(counts.SequenceEqual(run),
            $"Presses with no pause between were counted as clicks {string.Join(", ", counts)}, not {string.Join(", ", run)}, so a quick hand's presses were not what ran");
        Settle();
    }

    /// <summary>Two clicks in quick succession at the same place, as a person opens what a row holds, apart from a click or
    /// a drag's press there before them, so neither is counted a third.</summary>
    public static void DoubleClick(Control control, Point? at = null)
    {
        DoubleClickUnsettled(control, at);
        Settle();
    }

    /// <summary><see cref="DoubleClick"/> with none of what it began waited for, for a check of what shows at once.</summary>
    public static void DoubleClickUnsettled(Control control, Point? at = null)
    {
        (TopLevel top, Point point) = Aim(control, at);
        (top, point) = Apart(control, at, top, point);
        for (int i = 0; i < 2; i++)
        {
            RawMouseDown(top, point, MouseButton.Left);
            RawMouseUp(top, point, MouseButton.Left);
        }
        Clicked(top, point);
    }

    /// <summary>A drag with the left button from one point of a window to another (its units), through ten moves between,
    /// as a person's hand goes, apart from a click there before it, as a click is (so never the second press of a double
    /// click).</summary>
    public static void Drag(TopLevel window, Point from, Point to) => Drag(window, from, to, MouseButton.Left, RawInputModifiers.None);

    /// <summary>A drag as <see cref="Drag(TopLevel, Point, Point)"/> makes one, with another button or modifiers held.</summary>
    public static void Drag(TopLevel window, Point from, Point to, MouseButton button, RawInputModifiers modifiers)
    {
        Apart(window, from);
        Dragged(window, from, to, button, modifiers);
    }

    /// <summary>A drag with the left button as <see cref="Drag(TopLevel, Point, Point)"/> makes one, a frame drawn after the
    /// press and after each move, as the screen follows a person's hand: each frame draws what the moves so far changed
    /// over what the frame before it drew.</summary>
    public static void DragDrawn(TopLevel window, Point from, Point to)
    {
        Apart(window, from);
        Dragged(window, from, to, MouseButton.Left, RawInputModifiers.None, drawn: true);
    }

    /// <summary>A drag with the left button as <see cref="Drag(TopLevel, Point, Point)"/> makes one, <paramref name="held"/>
    /// run once the hand holds what it carries over the place, before it lets go there.</summary>
    public static void DragHeld(TopLevel window, Point from, Point to, Action held)
    {
        Apart(window, from);
        Dragged(window, from, to, MouseButton.Left, RawInputModifiers.None, over: held);
    }

    private static void Dragged(TopLevel window, Point from, Point to, MouseButton button, RawInputModifiers modifiers, bool drawn = false, Action? over = null)
    {
        RawInputModifiers held = modifiers | button switch
        {
            MouseButton.Left => RawInputModifiers.LeftMouseButton,
            MouseButton.Middle => RawInputModifiers.MiddleMouseButton,
            MouseButton.Right => RawInputModifiers.RightMouseButton,
            _ => throw new ArgumentOutOfRangeException(nameof(button), button, "a drag is made with the left, middle or right button"),
        };
        Draw();
        string? doubled = Pressed(window, from, button, modifiers) is > 1 and int count ? Doubled(window, from, count, "A drag's press") : null;
        for (int step = 1; step <= 10; step++)
        {
            if (drawn)
            {
                Draw();
            }
            RawMouseMove(window, from + ((to - from) * (step / 10.0)), held);
        }
        if (drawn)
        {
            Draw();
        }
        if (over is not null)
        {
            Settle();
            over();
        }
        RawMouseUp(window, to, button, modifiers);
        Clicked(window, from);
        if (doubled is not null)
        {
            throw new InvalidOperationException(doubled);
        }
        Settle();
    }

    private static void Click(Control control, Point? at, MouseButton button, RawInputModifiers modifiers, bool settle)
    {
        (TopLevel top, Point point) = Aim(control, at);
        if (at is null && control is Button)
        {
            point = Beside(top, control, point);
        }
        (top, point) = Apart(control, at, top, point);
        string? doubled = Pressed(top, point, button, modifiers) is > 1 and int count ? Doubled(top, point, count, "A click") : null;
        RawMouseUp(top, point, button, modifiers);
        Clicked(top, point);
        if (doubled is not null)
        {
            throw new InvalidOperationException(doubled);
        }
        if (settle)
        {
            Settle();
        }
    }

    /// <summary>Presses a mouse button at a point of a window, saying which click of a run the platform counted the press.</summary>
    private static int Pressed(TopLevel top, Point point, MouseButton button, RawInputModifiers modifiers)
    {
        int count = 0;
        EventHandler<PointerPressedEventArgs> pressed = (_, e) => count = e.ClickCount;
        top.AddHandler(InputElement.PointerPressedEvent, pressed, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        try
        {
            RawMouseDown(top, point, button, modifiers);
        }
        finally
        {
            top.RemoveHandler(InputElement.PointerPressedEvent, pressed);
        }
        return count;
    }

    /// <summary>What a press (<paramref name="what"/>: a click, a drag's) the platform took as the second of a double click
    /// (or later) says: where it and the window's click before it went, how far apart in time, and the double-tap time and
    /// size the test waited by.</summary>
    private static string Doubled(TopLevel top, Point point, int count, string what)
    {
        Avalonia.Platform.IPlatformSettings? platform = Application.Current?.PlatformSettings;
        string before = LastClicks.TryGetValue(top, out StrongBox<(Point Point, DateTime At)>? last)
            ? $"at {last.Value.Point}, {(DateTime.UtcNow - last.Value.At).TotalMilliseconds:0} ms before"
            : "none Ui made";
        return $"{what} at {point} in {top.GetType().Name} was taken as click {count} of a run, not a click of its own; the window's click before it was {before}. "
            + $"The double-tap time and size waited by: {platform?.GetDoubleTapTime(PointerType.Mouse).TotalMilliseconds.ToString() ?? "none (500)"} ms, {platform?.GetDoubleTapSize(PointerType.Mouse).ToString() ?? "none (4, 4)"}";
    }

    /// <summary>Where and when each window's last click went down, the window held weakly, so a window closed is let go.</summary>
    private static readonly ConditionalWeakTable<TopLevel, StrongBox<(Point Point, DateTime At)>> LastClicks = new();

    private static void Clicked(TopLevel top, Point point) => LastClicks.AddOrUpdate(top, new StrongBox<(Point Point, DateTime At)>((point, DateTime.UtcNow)));

    /// <summary>Waits out twice the double-click time after the window's last click at the same place, so a second click
    /// there is a click of its own, as two a person makes apart are, never the second of a double click
    /// (<see cref="DoubleClick"/> makes one): the platform counts each window's clicks apart from another's, and over a
    /// time longer than the double-click time it says. Whether it waited.</summary>
    private static bool Apart(TopLevel top, Point point)
    {
        Avalonia.Platform.IPlatformSettings? platform = Application.Current?.PlatformSettings;
        TimeSpan between = 2 * (platform?.GetDoubleTapTime(PointerType.Mouse) ?? TimeSpan.FromMilliseconds(500));
        Size near = platform?.GetDoubleTapSize(PointerType.Mouse) ?? new Size(4, 4);
        if (LastClicks.TryGetValue(top, out StrongBox<(Point Point, DateTime At)>? last)
            && Math.Abs(last.Value.Point.X - point.X) <= near.Width / 2 && Math.Abs(last.Value.Point.Y - point.Y) <= near.Height / 2
            && DateTime.UtcNow - last.Value.At is { } since && since < between)
        {
            Hold(between - since, "a second click at the same place to be a click of its own, not a double click");
            return true;
        }
        return false;
    }

    /// <summary>A click's aim at a control kept apart from the window's last click there (<see cref="Apart(TopLevel, Point)"/>),
    /// aimed again once it waited, as a person looks again after a pause: the wait let the window go on (a tooltip opening
    /// under the pointer resting there), so what was aimed at may stand covered.</summary>
    private static (TopLevel Top, Point Point) Apart(Control control, Point? at, TopLevel top, Point point) =>
        Apart(top, point) ? Aim(control, at) : (top, point);

    /// <summary>Where on a button a click goes that the platform counts as a click of its own: its centre, or, where the
    /// window's last click went there a moment ago, a point of the button just beyond the double-click size from it, which
    /// the pointer finds the button at; a button does the same wherever it is clicked, so <see cref="Apart(TopLevel, Point)"/> need not wait
    /// out the double-click time. A button too small for such a point is clicked at its centre, once that time has passed.</summary>
    private static Point Beside(TopLevel top, Control button, Point centre)
    {
        if (!LastClicks.TryGetValue(top, out StrongBox<(Point Point, DateTime At)>? last))
        {
            return centre;
        }
        Size near = Application.Current?.PlatformSettings?.GetDoubleTapSize(PointerType.Mouse) ?? new Size(4, 4);
        bool Near(Point point) => Math.Abs(last.Value.Point.X - point.X) <= near.Width / 2 && Math.Abs(last.Value.Point.Y - point.Y) <= near.Height / 2;
        if (!Near(centre))
        {
            return centre;
        }
        Rect bounds = new(button.TranslatePoint(default, top) ?? centre, button.Bounds.Size);
        double across = Math.Floor(near.Width / 2) + 1;
        double down = Math.Floor(near.Height / 2) + 1;
        foreach (Vector step in (Vector[])[new(across, 0), new(-across, 0), new(0, down), new(0, -down)])
        {
            Point point = last.Value.Point + step;
            if (bounds.Deflate(1).Contains(point) && !Near(point)
                && top.InputHitTest(point, v => v.GetType().Name != "LightDismissOverlayLayer") is Visual found && (found == button || button.IsVisualAncestorOf(found)))
            {
                return point;
            }
        }
        return centre;
    }

    /// <summary>Where a click on a control lands, in the window or popup showing it, scrolled into view, the tooltips the pointer
    /// leaves shut, and drawn (hit testing reads the last frame drawn); fails unless the control is shown, enabled and inside
    /// it, and the pointer finds it there.</summary>
    private static (TopLevel Top, Point Point) Aim(Control control, Point? at)
    {
        // A person scrolls to what they click; one already in view stays where it is.
        control.BringIntoView();
        string name = Named(control);
        TopLevel top = TopLevel.GetTopLevel(control) ?? throw new Xunit.Sdk.XunitException($"{name} is in no window, so a click cannot reach it");
        ShutToolTipsLeft(top, control);
        Draw();
        Assert.True(control.IsEffectivelyVisible, $"{name} is hidden, so a click cannot reach it");
        Assert.True(control.IsEffectivelyEnabled, $"{name} is disabled, so a click on it does nothing");
        Point point = control.TranslatePoint(at ?? new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top)
            ?? throw new Xunit.Sdk.XunitException($"{name} is not laid out in its window");
        Assert.True(new Rect(top.ClientSize).Contains(point), $"{name} is outside its window ({point} in {top.ClientSize}), so a click cannot reach it");
        IInputElement? found = top.InputHitTest(point);
        if (found is null)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Draw();
            found = top.InputHitTest(point);
        }
        if (found?.GetType().Name == "LightDismissOverlayLayer")
        {
            // An open menu's layer takes the click to close it, then passes it on to what is under it.
            found = top.InputHitTest(point, v => v.GetType().Name != "LightDismissOverlayLayer");
        }
        Assert.True(found is Visual visual && (visual == control || control.IsVisualAncestorOf(visual)),
            $"A click on {name} lands on {(found is Control other ? Covering(other) : found?.ToString() ?? "nothing")} instead, which covers it there ({point} in {top.ClientSize})");
        return (top, point);
    }

    /// <summary>Shuts each tooltip of what the pointer leaves for a click elsewhere, as a person's pointer moving there does:
    /// the rig's pointer jumps to a click without moving, so a tooltip the window opened under it as it redrew could cover
    /// what is clicked next.</summary>
    private static void ShutToolTipsLeft(TopLevel top, Control control)
    {
        foreach (ToolTip tip in top.GetVisualDescendants().OfType<ToolTip>().ToList())
        {
            if (tip.Parent is Avalonia.Controls.Primitives.Popup { PlacementTarget: Control owner } && owner != control && !owner.IsVisualAncestorOf(control))
            {
                ToolTip.SetIsOpen(owner, false);
            }
        }
    }

    /// <summary>What a control is, whose template part it is when it is one and what holds it, so a cover is known by what
    /// drew it.</summary>
    private static string Covering(Control control) => control.TemplatedParent is Control owner ? $"{Named(control)} of {Covering(owner)}"
        : string.Join(" in ", control.GetVisualAncestors().OfType<Control>().Take(6).Prepend(control).Select(Named));

    /// <summary>Every tool window serving the window's folder whatever it holds, for a test of the dock or of a window's own
    /// parts, whose subject is not which windows a folder's projects bring (ToolWindowServesTests is).</summary>
    public static void ServeEveryWindow(Passenger.App.MainWindow window)
    {
        window.DockHost.WhyUnserved = _ => null;
        window.DockHost.Serve();
        GiveEveryIcon(window);
    }

    /// <summary>Has every tool window on its stripe, or in its place's tabs, those waiting for their first use too.</summary>
    public static void GiveEveryIcon(Passenger.App.MainWindow window)
    {
        foreach (Passenger.App.Docking.ToolWindow waiting in window.DockHost.Windows.Where(w => w.IsClosed).ToList())
        {
            window.DockHost.SetOnStripe(waiting.Id, true);
        }
        Settle();
    }

    /// <summary>A person's window shown on a folder, once the folder's opening work has landed; without the C# language
    /// server for a test that asks nothing of C# (<see cref="Passenger.App.MainWindow.StartsLanguageServer"/>), which then
    /// waits for no server's start, load or restore; saving only when asked for a test that reads what it left unsaved; on
    /// <paramref name="engine"/> in place of the machine's container engine where given; <paramref name="shown"/> done with
    /// the window shown before the folder opens in it (a screen reader's listening from its open).</summary>
    public static Passenger.App.MainWindow OpenFolder(string folder, double width = 1200, double height = 800, bool languageServer = true, bool autosaves = true,
        Passenger.App.Containers.ContainerEngine? engine = null, Action<Passenger.App.MainWindow>? shown = null)
    {
        Passenger.App.MainWindow window = new()
        {
            Width = width, Height = height, StartsLanguageServer = languageServer, Autosaves = autosaves,
            Engine = engine ?? Passenger.App.Containers.ContainerEngine.Shared,
        };
        window.Show();
        shown?.Invoke(window);
        window.OpenFolder(folder);
        Settle();
        return window;
    }

    /// <summary>Puts back a window's default confirm, file-picker and conflict handlers after a step replaced them.</summary>
    public static void ResetPrompts(Passenger.App.MainWindow window)
    {
        window.Confirm = null!;
        window.PickFiles = null!;
        window.AskConflict = null!;
    }

    /// <summary>Opens <paramref name="folder"/> (or a solution or project file in it) in an already-shown window and waits
    /// until its opening work has landed.</summary>
    public static void SwitchFolder(Passenger.App.MainWindow window, string folder, string what = "the next folder to open")
    {
        string named = PathNames.Canonical(folder);
        string expected = File.Exists(named) && Passenger.Workspace.WorkspaceModel.Opens(named) ? Path.GetDirectoryName(named)! : named;
        Await(window.OpenFolder(folder), what);
        WaitFor(() => window.Folder is { } open && PathNames.SameFile(open, expected), what);
        Settle();
    }

    /// <summary>A person's window keeping its state in <paramref name="settings"/>, as each window on a folder keeps it there,
    /// shown on a folder once its opening work has landed, without the C# language server.</summary>
    public static Passenger.App.MainWindow Keeping(string folder, string settings)
    {
        Passenger.App.MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Settle();
        return window;
    }

    /// <summary>The row an offset is drawn on, counted from the file's first: its line's, below the rows above lines
    /// (signposts) and past the wraps and folds before it.</summary>
    public static int RowOf(CodeEditor editor, int offset) =>
        (int)Math.Round((editor.PointOf(offset).Y + editor.ScrollOffset.Y) / editor.LineHeight);

    /// <summary>Show Fixes and Refactorings at the caret once the light bulb stands lit beside its line, as it does wherever
    /// the list has a fix for a problem there.</summary>
    public static void ShowFixes(Passenger.App.MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        WaitFor(() => window.Assist.FixMark is { Lit: true } mark && mark.Line == editor.CaretPosition.Line,
            () => $"the light bulb lit beside line {editor.CaretPosition.Line + 1}, whose problem has a fix, not {window.Assist.FixMark}");
        Run(window, Passenger.App.AppActions.QuickFix);
    }

    /// <summary>The caret put just after the first place some text is in an editor, failing when the text is not there.</summary>
    public static void PlaceAfter(CodeEditor editor, string text)
    {
        int at = editor.Document.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{text}' is not in the file");
        editor.Selections = SelectionSet.Single(at + text.Length);
    }

    /// <summary>The completion list just opened and the card beside it, waited for while its first item is the one chosen,
    /// no key having moved the choice: the first item's label and what its card says.</summary>
    public static (string First, string Card) FirstItemsCard(Passenger.App.MainWindow window)
    {
        WaitFor(() => window.Assist.CompletionLabels is [{ } first, ..] && window.Assist.CompletionChosen == first && window.Assist.ItemDocumentation is { Length: > 0 },
            () => $"the card of the list's first item as the list opened, that item still chosen: the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(5))}, "
                + $"{window.Assist.CompletionChosen ?? "none"} chosen, the card says {window.Assist.ItemDocumentation ?? "nothing"}");
        return (window.Assist.CompletionChosen!, window.Assist.ItemDocumentation!);
    }

    /// <summary>A line typed into a console (Run's, Debug's) as a person types it there, a click in it first taking the keys:
    /// the console sends it to its program's input.</summary>
    public static void TypeLine(Passenger.App.ToolWindows.OutputView console, string line)
    {
        Click(console.Editor, settle: false);
        TopLevel top = TopLevel.GetTopLevel(console)!;
        RawTextInput(top, line);
        Press(top, "ENTER");
    }

    /// <summary>Clicks the button (or toggle) showing these words among a control's descendants, failing naming the words
    /// the buttons there show when none shows them.</summary>
    public static void ClickButton(Visual within, string words)
    {
        Button[] buttons = [.. within.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible)];
        Click(buttons.FirstOrDefault(b => b.Content as string == words)
            ?? throw new Xunit.Sdk.XunitException($"No button says {words}: [{string.Join(", ", buttons.Select(b => b.Content).OfType<string>())}]"));
    }

    /// <summary>A line's links as a console or the terminal draws them once the disk has answered for every path they name,
    /// which it is asked off the window's thread.</summary>
    public static Passenger.App.ToolWindows.FoundLink[] LinksIn(Passenger.App.ToolWindows.ConsoleLinks links, string line)
    {
        links.In(line);
        WaitFor(() => !links.Looking, () => $"the disk's answers for the paths in: {line}");
        return links.In(line);
    }

    /// <summary>A click on a console line's link to a file, at its first character, as a person clicks it: the pointer
    /// rested there first, failing unless that underlines the link.</summary>
    public static void ClickLink(Passenger.App.ToolWindows.OutputView console, string line) =>
        ClickLink(console, line, link => link.Target is Passenger.App.ToolWindows.FileLink);

    /// <summary>A click on a console line's link the given one names (a file's place, the folder a publish landed in), at
    /// its first character, as a person clicks it: the pointer rested there first, failing unless that underlines the
    /// link.</summary>
    public static void ClickLink(Passenger.App.ToolWindows.OutputView console, string line, Func<Passenger.App.ToolWindows.FoundLink, bool> which)
    {
        CodeEditor editor = console.Editor;
        Passenger.App.ToolWindows.FoundLink link = LinksIn(console.Links, line).Single(which);
        int offset = editor.Document.Snapshot.ToString().IndexOf(line, StringComparison.Ordinal) + link.Start;
        editor.GoTo(editor.Document.Snapshot.GetPosition(offset));
        Settle();
        Point within = editor.PointOf(offset) + new Vector(2, editor.LineHeight / 2);
        TopLevel top = TopLevel.GetTopLevel(editor)!;
        RawMouseMove(top, editor.TranslatePoint(within, top)!.Value);
        Settle();
        Assert.True(editor.HoveredLink is { } hovered && Equals(hovered.Target, link.Target), $"The pointer rests on the line's place but nothing is underlined:\n{line}");
        Click(editor, within);
    }

    /// <summary>A line of the program Run started, typed into the Run window's console.</summary>
    public static void TypeToRun(Passenger.App.MainWindow window, string line)
    {
        window.ShowToolWindow(Passenger.App.ToolWindowIds.Run);
        Settle();
        TypeLine(window.BottomPanel.Run, line);
    }

    /// <summary>A line of the debugged program's input, typed into the Debug window's console.</summary>
    public static void TypeToDebugged(Passenger.App.MainWindow window, string line)
    {
        window.ShowToolWindow(Passenger.App.ToolWindowIds.Debug);
        window.BottomPanel.Debug.ShowTab(console: true);
        Settle();
        TypeLine(window.BottomPanel.Debug.Console, line);
    }

    /// <summary>Find in Files searching for some text now, waited for until its matches are shown, failing saying what the
    /// popup says. The box tells of its new text after the frame, which puts a search begun before it off until a pause
    /// and drops its matches, even those shown: told first.</summary>
    public static void Search(Passenger.App.Navigation.FindInFilesPopup popup, string text)
    {
        popup.Text = text;
        Dispatcher.UIThread.RunJobs();
        Task searching = popup.SearchAsync();
        WaitFor(() => searching.IsCompleted && popup.Searching.IsCompleted && popup.Status != "Searching…",
            () => $"the search for {text}; the popup says '{popup.Status}'");
    }

    /// <summary>A control as a failure message names it: by its name, words or tip.</summary>
    public static string Named(Control control) => control switch
    {
        { Name.Length: > 0 } => $"{control.GetType().Name} {control.Name}",
        Avalonia.Controls.Primitives.HeaderedSelectingItemsControl { Header: string header } => $"{control.GetType().Name} '{header}'",
        ContentControl { Content: string words } => $"{control.GetType().Name} '{words}'",
        _ when ToolTip.GetTip(control) is string tip => $"{control.GetType().Name} '{tip}'",
        _ => control.GetType().Name,
    };

    /// <summary>Opens a control's right-click menu for what it has chosen, as the menu key does, and chooses an item as
    /// <see cref="Choose"/> does.</summary>
    public static void ChooseFromMenu(Control owner, params string[] path) => ChooseFromMenu(owner, true, path);

    /// <summary>As <see cref="ChooseFromMenu(Control, string[])"/>, settled after the choice only when <paramref name="settle"/>
    /// says: a test that holds what the choice waits for goes on while it waits.</summary>
    public static void ChooseFromMenu(Control owner, bool settle, params string[] path)
    {
        ContextMenu menu = owner.ContextMenu ?? throw new InvalidOperationException($"{owner.GetType().Name} has no menu");
        owner.RaiseEvent(new ContextRequestedEventArgs());
        Settle();
        ChooseIn(menu.Items, path, settle);
        menu.Close();
        if (settle)
        {
            Settle();
        }
    }

    /// <summary>The items of the menu a list opens on its chosen row, as the menu key opens it, closed again; none where it opens
    /// no menu.</summary>
    public static MenuItem[] MenuOf(ListBox list)
    {
        list.RaiseEvent(new ContextRequestedEventArgs());
        Settle();
        if (list.ContextMenu is not { IsOpen: true } menu)
        {
            return [];
        }
        MenuItem[] items = [.. menu.Items.OfType<MenuItem>()];
        menu.Close();
        Settle();
        return items;
    }

    /// <summary>Opens the shown editor's menu at its caret, as the menu key does, and chooses an item as
    /// <see cref="Choose"/> does.</summary>
    public static void ChooseFromEditorMenu(Passenger.App.MainWindow window, params string[] path)
    {
        window.EditorArea.CodeEditor.RequestContextMenu();
        Settle();
        Choose(window.OpenContextMenu ?? throw new Xunit.Sdk.XunitException("The editor's menu did not open"), path);
    }

    /// <summary>Right-clicks a row of the Explorer and chooses an item of the menu it opens as <see cref="Choose"/> does,
    /// failing unless the right click chose that row, so the menu is the row's own.</summary>
    public static void ChooseFromRowMenu(Passenger.App.MainWindow window, Passenger.App.Explorer.ExplorerNode row, params string[] path)
    {
        RightClick(Row(window.ExplorerView, row));
        Assert.True(window.ExplorerView.SelectedNodes.Any(n => SameRow(n, row)),
            $"A right-click on {row.Name} left [{string.Join(", ", window.ExplorerView.SelectedNodes.Select(n => n.Name))}] chosen, so its menu is another row's");
        Choose(window.ExplorerView.OpenMenu ?? throw new Xunit.Sdk.XunitException($"A right-click on {row.Name} opened no menu"), path);
    }

    /// <summary>Right-clicks a row of a list and chooses an item of the list's menu, which is its chosen row's, as
    /// <see cref="Choose"/> does.</summary>
    public static void ChooseFromRowMenu(ListBox list, Control row, params string[] path)
    {
        RightClick(row);
        Assert.True(list.ContextMenu is { IsOpen: true }, $"A right-click on a row of {Named(list)} opened no menu");
        Choose(list.ContextMenu, path);
    }

    /// <summary>What Problems' File tab is called now: the file it lists the problems of, and how many.</summary>
    public static string? ProblemsFileTab(Passenger.App.MainWindow window) =>
        ((Passenger.App.ToolWindows.ToolTabs.Strip<Passenger.App.ToolWindows.ProblemsTab>)window.ProblemsWindow.Tabs)[Passenger.App.ToolWindows.ProblemsTab.File].Content as string;

    /// <summary>Clicks a row of the Explorer, as a person chooses one before pressing a key or dragging it, failing unless
    /// that row alone is then chosen.</summary>
    public static void ClickRow(Passenger.App.MainWindow window, Passenger.App.Explorer.ExplorerNode row)
    {
        Click(Row(window.ExplorerView, row));
        Assert.True(window.ExplorerView.SelectedNodes is [{ } chosen] && SameRow(chosen, row),
            $"A click on {row.Name} left [{string.Join(", ", window.ExplorerView.SelectedNodes.Select(n => n.Name))}] chosen");
    }

    /// <summary>Whether two Explorer rows are one row as a person sees it, the same node or the one a refresh made in its
    /// place (a file change read while the click waited).</summary>
    private static bool SameRow(Passenger.App.Explorer.ExplorerNode a, Passenger.App.Explorer.ExplorerNode b) =>
        a == b || (a.Kind == b.Kind && a.Name == b.Name && a.Depth == b.Depth && a.Path == b.Path && a.Owner == b.Owner);

    /// <summary>The centre of a control, in another's coordinates (its window's, for a drag's points).</summary>
    public static Point Centre(Control control, Visual within) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), within)
        ?? throw new Xunit.Sdk.XunitException($"{Named(control)} is not laid out in {within.GetType().Name}");

    /// <summary>A row of the Explorer as it shows it, scrolled into view.</summary>
    public static Control Row(Passenger.App.Explorer.ExplorerView explorer, Passenger.App.Explorer.ExplorerNode row)
    {
        ListBox rows = explorer.Rows();
        rows.ScrollIntoView(row);
        Settle();
        return rows.ContainerFromItem(row) ?? throw new Xunit.Sdk.XunitException($"The Explorer does not show {row.Name}");
    }

    /// <summary>A row of a list as it shows it, scrolled into view.</summary>
    public static Control Row(ListBox list, object row)
    {
        list.ScrollIntoView(row);
        Settle();
        return list.ContainerFromItem(row) ?? throw new Xunit.Sdk.XunitException($"The list does not show {row}: row {list.Items.IndexOf(row)} of {list.ItemCount}, "
            + $"the list {list.Bounds.Height} high and {(list.IsEffectivelyVisible ? "shown" : "hidden")}, its view at {list.Scroll?.Offset} over {list.Scroll?.Viewport} of {list.Scroll?.Extent}");
    }

    /// <summary>Chooses an item of an open menu, through the submenus named before it ("Add", "Docker Support"), refusing
    /// (InvalidOperationException) naming what the menu has when it lacks one or has it disabled. The item is clicked as a person's is; then the menu
    /// is closed, should the item have left it open, and what it ran is let land.</summary>
    public static void Choose(ContextMenu? menu, params string[] path)
    {
        ChooseIn(menu?.Items, path);
        menu!.Close();
        Settle();
    }

    /// <summary>Chooses the Explorer's other view, the solution's or the files', from the list its header's name opens.</summary>
    public static void SwitchExplorerView(Passenger.App.MainWindow window)
    {
        Click(window.ExplorerView.ViewSwitchButton);
        MenuItem[] views = [.. window.OpenContextMenu?.Items.OfType<MenuItem>() ?? []];
        Assert.True(views.Length == 2 && views.Count(v => v.IsChecked) == 1, $"The Explorer's view opened a list of [{string.Join(", ", views.Select(v => $"{WordsOf(v)} {v.IsChecked}"))}], where it has two, the one shown marked");
        Choose(window.OpenContextMenu, WordsOf(views.Single(v => !v.IsChecked)));
    }

    /// <inheritdoc cref="Choose(ContextMenu?, string[])"/>
    public static void Choose(MenuFlyout? menu, params string[] path)
    {
        ChooseIn(menu?.Items, path);
        menu!.Hide();
        Settle();
    }

    private static void ChooseIn(System.Collections.IEnumerable? shown, string[] path, bool settle = true)
    {
        ArgumentOutOfRangeException.ThrowIfZero(path.Length);
        if (shown is null)
        {
            throw new Xunit.Sdk.XunitException($"No menu is open to choose {string.Join(" > ", path)} from");
        }
        IEnumerable<MenuItem> items = shown.OfType<MenuItem>();
        string where = "The menu";
        for (int i = 0; i < path.Length; i++)
        {
            GreyedSayWhy(items, where);
            string step = path[i];
            MenuItem item = items.FirstOrDefault(m => m.Header as string == step || Passenger.App.MenuChoice.NameOf(m) == step)
                ?? throw new InvalidOperationException($"{where} has no {step}: [{string.Join(", ", items.Select(m => $"{Passenger.App.MenuChoice.NameOf(m)}{(m.IsEnabled ? "" : " (disabled)")}"))}]");
            if (!item.IsEffectivelyEnabled)
            {
                throw new InvalidOperationException($"{where} has {step} disabled: {ToolTip.GetTip(item)}");
            }
            if (i == path.Length - 1)
            {
                // A menu longer than the window scrolls to its rows.
                item.BringIntoView();
                Settle();
                Click(item, settle: settle);
                break;
            }
            if (!item.IsSubMenuOpen)
            {
                Click(item);
            }
            Assert.True(item.IsSubMenuOpen, $"A click on {step} left its submenu closed");
            items = item.Items.OfType<MenuItem>();
            where = step;
        }
    }

    /// <summary>Holds a menu's items to its one rule (ListMenus): each greyed says why in its tip, but a heading over a
    /// group of items or a notice in place of them, which are words, never a command.</summary>
    public static void GreyedSayWhy(IEnumerable<MenuItem> items, string where)
    {
        string[] unsaid = [.. items.Where(m => !m.IsEnabled && ToolTip.GetTip(m) is null
            && !m.Classes.Contains(Passenger.StyleClasses.MenuHeading) && !m.Classes.Contains(Passenger.StyleClasses.MenuNotice)).Select(m => $"{m.Header}")];
        Assert.True(unsaid.Length == 0, $"{where} greys [{string.Join(", ", unsaid)}] saying nothing of why, so a person reads a command that cannot run "
            + "with no way to learn what it waits for: grey each through ListMenus (its whyNot, or ListMenus.Grey), or make words that are no command a Heading or Notice");
    }

    /// <summary>The words a text block draws, as it laid them out (an access key's mark taken out, where it took one).</summary>
    public static string Drawn(TextBlock block) =>
        string.Concat(block.TextLayout.TextLines.SelectMany(l => l.TextRuns).Select(r => r.Text.ToString()));

    /// <summary>A native menu item's words as the platform's menu shows them, which takes a lone underscore for an access
    /// key's mark and draws a doubled one as one.</summary>
    public static string ShownByPlatform(string header)
    {
        System.Text.StringBuilder shown = new();
        bool marked = false;
        for (int i = 0; i < header.Length; i++)
        {
            if (header[i] == '_' && i + 1 < header.Length && header[i + 1] == '_')
            {
                shown.Append('_');
                i++;
            }
            else if (header[i] != '_' || marked)
            {
                shown.Append(header[i]);
            }
            else
            {
                marked = true;
            }
        }
        return shown.ToString();
    }

    /// <summary>A submenu of the menu bar as the platform opens it: asked to bring its items up to date first.</summary>
    public static NativeMenu Submenu(NativeMenu parent, string title) => Opened(parent.Items.OfType<NativeMenuItem>().First(i => i.Header == title).Menu!);

    /// <summary>A native menu as the platform opens it: asked to bring its items up to date first.</summary>
    public static NativeMenu Opened(NativeMenu menu)
    {
        Type bridge = menu.GetType().GetInterfaces().First(i => i.GetMethod("RaiseNeedsUpdate") is not null);
        bridge.GetMethod("RaiseNeedsUpdate")!.Invoke(menu, null);
        return menu;
    }

    /// <summary>The clipboard's text, read as a paste would read it.</summary>
    public static string? Clipboard(TopLevel window) =>
        Await(Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(window.Clipboard!), "the clipboard's text");

    /// <summary>Files dragged from the system's file manager onto the middle of a control and dropped there, as the
    /// platform delivers such a drag (an enter, a move, the drop).</summary>
    public static void Drop(TopLevel window, Control onto, params string[] paths)
    {
        DataTransfer data = new();
        foreach (string path in paths)
        {
            // The items a platform's drag carries, made by the window's own storage provider.
            Avalonia.Platform.Storage.IStorageItem? item = Directory.Exists(path)
                ? Await(window.StorageProvider.TryGetFolderFromPathAsync(new Uri(path)), $"the folder {path}")
                : Await(window.StorageProvider.TryGetFileFromPathAsync(new Uri(path)), $"the file {path}");
            data.Add(DataTransferItem.CreateFile(item ?? throw new InvalidOperationException($"The window's storage has no {path}")));
        }
        Point at = onto.TranslatePoint(new Point(onto.Bounds.Width / 2, onto.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("The control is not in the window.");
        window.DragDrop(at, Avalonia.Input.Raw.RawDragEventType.DragEnter, data, DragDropEffects.Copy, RawInputModifiers.None);
        window.DragDrop(at, Avalonia.Input.Raw.RawDragEventType.DragOver, data, DragDropEffects.Copy, RawInputModifiers.None);
        window.DragDrop(at, Avalonia.Input.Raw.RawDragEventType.Drop, data, DragDropEffects.Copy, RawInputModifiers.None);
        Settle();
    }

    /// <summary>Every text the status bar's words show from now on, as a person reading them throughout saw them.</summary>
    public static IDisposable FollowStatus(Passenger.App.MainWindow window, List<string> said) =>
        AvaloniaObjectExtensions.GetObservable(window.FindControl<TextBlock>("StatusText")!, TextBlock.TextProperty)
            .Subscribe(new Avalonia.Reactive.AnonymousObserver<string?>(text => said.Add(text ?? string.Empty)));

    /// <summary>The IDE's log as a person opening it would find it: what was queued for it written first, and read sharing
    /// the file with the log's own thread, which may be writing to it (Windows refuses a reader that does not share).</summary>
    public static string IdeLog()
    {
        Passenger.App.IdeErrors.Flush();
        return Shared(Passenger.App.IdeErrors.LogPath);
    }

    /// <summary>A file's text read alongside a writer that has it open, or nothing when there is no such file (yet, or
    /// any longer: a log is moved aside as it rotates).</summary>
    public static string Shared(string path)
    {
        try
        {
            using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(file);
            return reader.ReadToEnd();
        }
        catch (Exception missing) when (missing is FileNotFoundException or DirectoryNotFoundException)
        {
            return string.Empty;
        }
    }

    /// <summary>A pixel of the window as the compositor last drew it, at a point in its coordinates: what a person sees,
    /// which a fresh render of every control would not show if one of them was never asked to draw again.</summary>
    public static Avalonia.Media.Color Pixel(TopLevel window, Point at) => Pixels(window, [at])[0];

    /// <summary>The window's pixels at several points of its coordinates, all read from the one frame the compositor last
    /// drew, as <see cref="Pixel"/> reads one.</summary>
    public static Avalonia.Media.Color[] Pixels(TopLevel window, IReadOnlyList<Point> at)
    {
        using Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The window has drawn no frame.");
        byte[] pixel = new byte[4];
        Avalonia.Media.Color[] colours = new Avalonia.Media.Color[at.Count];
        System.Runtime.InteropServices.GCHandle pinned = System.Runtime.InteropServices.GCHandle.Alloc(pixel, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            for (int i = 0; i < at.Count; i++)
            {
                PixelPoint point = PixelPoint.FromPoint(at[i], window.RenderScaling);
                frame.CopyPixels(new PixelRect(point.X, point.Y, 1, 1), pinned.AddrOfPinnedObject(), 4, 4);
                colours[i] = frame.Format == Avalonia.Platform.PixelFormat.Rgba8888
                    ? Avalonia.Media.Color.FromRgb(pixel[0], pixel[1], pixel[2])
                    : Avalonia.Media.Color.FromRgb(pixel[2], pixel[1], pixel[0]);
            }
        }
        finally
        {
            pinned.Free();
        }
        return colours;
    }

    /// <summary>Fails unless an editor's gutter and text, as the compositor last drew them, each show more than a ground: an
    /// editor drawing no rows leaves both a colour or two, where line numbers and code bring the shades of their glyphs.</summary>
    public static void DrawsText(TopLevel window, CodeEditor editor, string after)
    {
        Settle();
        using Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The window has drawn no frame.");
        double textLeft = editor.PointOf(0).X + editor.ScrollOffset.X;
        int gutter = Colours(new Rect(0, 0, textLeft - 2, editor.Bounds.Height));
        // Short of the scroll bar's error stripe and the problem counts over it.
        int text = Colours(new Rect(textLeft, 0, Math.Max(1, editor.Bounds.Width - textLeft - 80), editor.Bounds.Height));
        Assert.True(gutter > 4 && text > 4,
            $"After {after} the editor drew no rows ({gutter} colours in its gutter, {text} in its text), scrolled {editor.ScrollOffset.Y / editor.LineHeight:0.#} rows down a text of {editor.RowsShown}");

        int Colours(Rect area)
        {
            Point from = editor.TranslatePoint(area.TopLeft, window)!.Value;
            PixelRect pixels = new(PixelPoint.FromPoint(from, window.RenderScaling), PixelSize.FromSize(area.Size, window.RenderScaling));
            byte[] bytes = new byte[pixels.Width * pixels.Height * 4];
            System.Runtime.InteropServices.GCHandle pinned = System.Runtime.InteropServices.GCHandle.Alloc(bytes, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                frame.CopyPixels(pixels, pinned.AddrOfPinnedObject(), bytes.Length, pixels.Width * 4);
            }
            finally
            {
                pinned.Free();
            }
            HashSet<int> seen = [];
            for (int i = 0; i < bytes.Length; i += 4)
            {
                seen.Add(bytes[i] | (bytes[i + 1] << 8) | (bytes[i + 2] << 16));
            }
            return seen.Count;
        }
    }

    /// <summary>Presses the platform's first shortcut for an IDE action, both keystrokes of a chord, then lets what it ran
    /// land unless <paramref name="settle"/> is false.</summary>
    public static void Run(TopLevel window, string action, bool settle = true)
    {
        Shortcut shortcut = Passenger.App.AppActions.Keymap().ShortcutsFor(action)[0];
        Press(window, shortcut.Notation(), settle);
    }

    /// <summary>Find Usages at the code's caret by its keys, the code given the keys first, as the click that puts a caret there
    /// gives them: in a list found before, they ask for its symbol again.</summary>
    public static void FindUsagesAtCaret(Passenger.App.MainWindow window)
    {
        window.EditorArea.CodeEditor.Focus();
        Run(window, Passenger.App.AppActions.FindUsages);
    }

    /// <summary>A layout's button on a group's tab strip for the file it shows, by the action it runs: Editor Only, Editor
    /// and Preview or Preview Only for a file with a preview, a form's View Code, Code and Design or View Designer.</summary>
    public static Avalonia.Controls.Primitives.ToggleButton Layout(Passenger.App.Editors.EditorGroup group, string action) =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(group.TabStrip).OfType<Avalonia.Controls.Primitives.ToggleButton>()
            .Single(b => Passenger.App.ActionTips.ActionOf(b) == action);

    /// <summary>The first shortcut the platform's keymap gives an IDE action, in keymap notation: its first keystroke, or a
    /// double tap whole.</summary>
    public static string Shortcut(string action) => Passenger.App.AppActions.Keymap().ShortcutsFor(action)[0] is { IsDoubleTap: true } tap
        ? tap.Notation() : Passenger.App.AppActions.Keymap().ShortcutsFor(action)[0].First.Notation();

    /// <summary>Asks an IDE action that greys where the keys are as a person and an agent ask it: its item in the menu bar
    /// under <paramref name="menu"/>, greyed as it opens, its keys, and ide_action, each refused with <paramref name="why"/>
    /// and the keys left in <paramref name="keys"/>.</summary>
    public static void AskRefused(Passenger.App.MainWindow window, string action, Words why, Control keys, params string[] menu) =>
        AskRefused(window, action, why, keys, pressed: true, menu);

    /// <summary>As <see cref="AskRefused(Passenger.App.MainWindow, string, Words, Control, string[])"/>, its keys pressed only
    /// where <paramref name="pressed"/>: never where <paramref name="keys"/> hands them to a program of its own (the Terminal's
    /// shell off the Mac, whose Ctrl keys they are).</summary>
    public static void AskRefused(Passenger.App.MainWindow window, string action, Words why, Control keys, bool pressed, params string[] menu)
    {
        Assert.Equal(why.English, window.Actions.WhyNot(action, window.Actions.Context())?.English);
        NativeMenu place = menu.Aggregate(window.MenuBar, Submenu);
        NativeMenuItem item = place.Items.OfType<NativeMenuItem>().Single(i => Equals(i.CommandParameter, action));
        Assert.False(item.IsEnabled, $"{item.Header} in {string.Join(" › ", menu)} is not greyed where it cannot run");
        if (pressed)
        {
            Press(window, Shortcut(action));
        }
        Assert.Equal(why.English, window.Actions.RunForAgent(action)?.English);
        Settle();
        Assert.True(keys.IsKeyboardFocusWithin, $"{item.Header} asked through its keys and by an agent took the keys away to {window.FocusManager?.GetFocusedElement()}");
    }

    public static RawInputModifiers Raw(KeyModifiers modifiers)
    {
        RawInputModifiers raw = RawInputModifiers.None;
        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            raw |= RawInputModifiers.Shift;
        }
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            raw |= RawInputModifiers.Control;
        }
        if (modifiers.HasFlag(KeyModifiers.Alt))
        {
            raw |= RawInputModifiers.Alt;
        }
        if (modifiers.HasFlag(KeyModifiers.Meta))
        {
            raw |= RawInputModifiers.Meta;
        }
        return raw;
    }
}

/// <summary>A window's diffs wherever Settings' Open diffs in shows them, in a tab of the editors
/// (<see cref="Passenger.App.Vcs.DiffTab"/>) or in a window of their own (<see cref="Passenger.App.Vcs.DiffWindow"/>): a test
/// finds, reads and works a diff through these, never taking it to be either, so what it checks holds of both.</summary>
public static class OpenDiffs
{
    /// <summary>The diffs open: the editors' tabs, then the windows over the IDE's.</summary>
    public static IReadOnlyList<Passenger.App.Vcs.IDiffHost> In(Passenger.App.MainWindow window) =>
        [.. window.EditorArea.Diffs.Select(d => d.Diff!), .. window.OwnedWindows.OfType<Passenger.App.Vcs.DiffWindow>().Where(w => w.IsVisible)];

    /// <summary>The diff the person sees: the diff window over the others, else the diff tab the editors show; null for none.</summary>
    public static Passenger.App.Vcs.IDiffHost? Shown(Passenger.App.MainWindow window) =>
        window.OwnedWindows.OfType<Passenger.App.Vcs.DiffWindow>().LastOrDefault(w => w.IsVisible) ?? (Passenger.App.Vcs.IDiffHost?)window.EditorArea.Active?.Diff;

    /// <summary>The diff an action opened (a key, a double click, a menu's choice), once the window's work has landed;
    /// fails saying <paramref name="what"/> never showed.</summary>
    public static Passenger.App.Vcs.IDiffHost Landed(Passenger.App.MainWindow window, string what)
    {
        Ui.Settle();
        Passenger.App.Vcs.IDiffHost? shown = Shown(window);
        Assert.True(shown is { View: not null },
            $"Once its background work had landed the window still lacked {what}, where its place says \"{(shown is null ? null : NoticeOf(window, shown)?.Said.Shown)}\" and the status bar \"{window.Status}\"");
        return shown!;
    }

    /// <summary>What a diff's place shows in place of a diff, in the group showing its tab or in its window; null for a diff.</summary>
    public static Passenger.App.Vcs.DiffNotice? NoticeOf(Passenger.App.MainWindow window, Passenger.App.Vcs.IDiffHost diff)
    {
        Visual? place = diff is Passenger.App.Vcs.DiffTab tab ? window.EditorArea.Groups.FirstOrDefault(g => g.Active == tab.Document) : (Visual)diff;
        return place is null ? null : Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(place).OfType<Passenger.App.Vcs.DiffNotice>().FirstOrDefault();
    }

    /// <summary>Waits for the diff shown to say <paramref name="words"/> in its place, having no lines to show, and gives it.</summary>
    public static Passenger.App.Vcs.IDiffHost Saying(Passenger.App.MainWindow window, Passenger.Core.Words words, string what)
    {
        Ui.Settle();
        Passenger.App.Vcs.IDiffHost? shown = Shown(window);
        Passenger.App.Vcs.DiffNotice? notice = shown is null ? null : NoticeOf(window, shown);
        Assert.True(notice is { Says: true } && notice.Said.Shown == words.Shown,
            $"{what} does not say \"{words.Shown}\" in the diff's place, but \"{notice?.Said.Shown}\", the status bar \"{window.Status}\"");
        return shown!;
    }

    /// <summary>Its view, as its window or the group showing its tab has it; fails where none shows it.</summary>
    public static Passenger.App.Vcs.DiffView ViewOf(Passenger.App.Vcs.IDiffHost diff) => diff.View
        ?? throw new Xunit.Sdk.XunitException($"The diff \"{diff.Shown.Title}\" is in a tab no group shows in front, so nothing in it can be seen or worked");

    /// <summary>Where its keys go: its own window, or the window whose editors show its tab.</summary>
    public static TopLevel KeysOf(Passenger.App.Vcs.IDiffHost diff) => TopLevel.GetTopLevel(ViewOf(diff))
        ?? throw new Xunit.Sdk.XunitException($"The diff \"{diff.Shown.Title}\" is in no window, so no key can reach it");

    /// <summary>Fails unless the strips between a diff's or a merge's panes have their buttons where the first
    /// <paramref name="changes"/> changes' lines stand now: each button placed beside a change, and each change whose icon
    /// is whole in its strip with its button, so a strip left as it was <paramref name="when"/> the rows moved is caught;
    /// unless each icon stands whole inside its band as drawn wherever some height would hold it so; and unless
    /// <paramref name="inSight"/>, a change whose lines stand in sight, has its icon whole in some strip.</summary>
    public static void Banded(Control view, int changes, string when, int inSight = -1)
    {
        foreach (Passenger.App.Vcs.DiffStrip strip in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Passenger.App.Vcs.DiffStrip>())
        {
            for (int i = 0; i < changes; i++)
            {
                foreach (bool ignore in new[] { false, true })
                {
                    if (strip.Icon(i, ignore) is not { } icon || strip.BandOf(i) is not { } band)
                    {
                        continue;
                    }
                    Avalonia.Media.Geometry shape = Passenger.App.Vcs.DiffStrip.Shape(band, strip.Bounds.Width);
                    bool Whole(Rect at, double inset) => at.Deflate(inset) is var inside
                        && new[] { inside.TopLeft, inside.TopRight, inside.BottomLeft, inside.BottomRight }.All(shape.FillContains);
                    double from = Math.Min(band.LeftTop, band.RightTop);
                    double to = Math.Max(band.LeftBottom, band.RightBottom);
                    bool held = Enumerable.Range(0, (int)Math.Max(0, (to - from) * 2)).Any(k => Whole(new Rect(icon.X, from + (k / 2.0), icon.Width, icon.Height), -1.5));
                    Assert.True(!held || Whole(icon, 0.5),
                        $"{when}, change {i + 1}'s {(ignore ? "second" : "first")} icon stands at {icon} where its band curves through it, though the band holds it whole lower or higher, so the band cuts its button");
                }
            }
        }
        Passenger.App.Vcs.DiffStrip[] strips = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Passenger.App.Vcs.DiffStrip>()];
        Assert.True(inSight < 0 || strips.Any(s => s.Icon(inSight, false) is { } icon && icon.Top >= 0 && icon.Bottom <= s.Bounds.Height),
            $"{when}, change {inSight + 1} stands in sight with no icon in any strip, so the strips passed over a change in view");
        foreach (Passenger.App.Vcs.DiffStrip strip in strips)
        {
            double[] placed = [.. Avalonia.VisualTree.VisualExtensions.GetVisualChildren(strip).OfType<Button>().Where(b => b.IsVisible).Select(b => b.Bounds.Center.Y)];
            Rect[] icons = [.. Enumerable.Range(0, changes).SelectMany(i => new[] { strip.Icon(i, false), strip.Icon(i, true) }).OfType<Rect>()];
            string Said(IEnumerable<double> heights) => string.Join(", ", heights.Order().Select(y => y.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
            Assert.True(placed.All(y => icons.Any(i => Math.Abs(i.Center.Y - y) < 1))
                && icons.Where(i => i.Top >= 0 && i.Bottom <= strip.Bounds.Height).All(i => placed.Any(y => Math.Abs(i.Center.Y - y) < 1)),
                $"{when}, a strip {strip.Bounds.Height:0.#} high has its buttons {Said(placed)} down it where its changes' lines now stand {Said(icons.Select(i => i.Center.Y))} down, so its bands and buttons were left where the lines were");
        }
    }

    /// <summary>Its title as the person reads it: its window's, or its tab's.</summary>
    public static string TitleOf(Passenger.App.Vcs.IDiffHost diff) => diff switch
    {
        Passenger.App.Vcs.DiffWindow shown => shown.Title ?? string.Empty,
        Passenger.App.Vcs.DiffTab tab => tab.Document.Title,
        _ => throw new ArgumentException($"A diff is shown in a window or a tab, not in a {diff.GetType().Name}", nameof(diff)),
    };

    /// <summary>Fails unless the diff shows a file one side's version has none of (<paramref name="noFile"/>: the left for a
    /// new file, the right for one deleted): that side shows nothing and takes no room, the other stands alone across the
    /// diff's whole width under a title tagged new (or deleted), and every line of it is marked added (or deleted), so the
    /// person reads at a glance what became of the file.</summary>
    public static void ShowsNoFile(Passenger.App.Vcs.DiffView view, Passenger.Vcs.MergeSide noFile)
    {
        bool made = noFile == Passenger.Vcs.MergeSide.Left;
        (CodeEditor none, CodeEditor whole, string which) = made ? (view.Left, view.Right, "new") : (view.Right, view.Left, "deleted");
        string[] tags = [Passenger.App.Vcs.VcsWords.NewFile.Shown, Passenger.App.Vcs.VcsWords.DeletedFile.Shown];
        string[] said = [.. view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && tags.Contains(t.Text)).Select(t => t.Text ?? string.Empty)];
        Assert.True(!none.IsEffectivelyVisible && said.SequenceEqual([made ? tags[0] : tags[1]]),
            $"The {which} file's diff shows the side with no file {(none.IsEffectivelyVisible ? $"as {none.Document.Snapshot.LineCount} line(s) of text" : "hidden")}, tagged [{string.Join("; ", said)}], so nothing tells the file is {which}");
        Assert.True(whole.Bounds.Width >= view.Bounds.Width - 1 && !view.GetVisualDescendants().OfType<Passenger.App.ToolWindows.EmptyState>().Any(e => e.IsEffectivelyVisible),
            $"The {which} file's diff gives its one side {whole.Bounds.Width:0} of its {view.Bounds.Width:0} wide, the rest to a side with no file");
        TextSnapshot text = whole.Document.Snapshot;
        int lines = text.LineCount - (text.Length > 0 && text.GetLine(text.LineCount - 1).Length == 0 ? 1 : 0);
        ChangeMark every = new(0, lines, made ? ChangeMarkKind.Added : ChangeMarkKind.Deleted);
        Assert.True(whole.ChangeMarks.SequenceEqual([every]),
            $"The {which} file's diff marks [{string.Join(", ", whole.ChangeMarks)}] on its other side, not every one of its {lines} lines as {every.Kind}");
    }

    /// <summary>Whether it is still open.</summary>
    public static bool IsOpen(Passenger.App.MainWindow window, Passenger.App.Vcs.IDiffHost diff) => In(window).Contains(diff);

    /// <summary>Fails where a diff is open, naming each, as <paramref name="why"/> says it should not be.</summary>
    public static void None(Passenger.App.MainWindow window, string why)
    {
        IReadOnlyList<Passenger.App.Vcs.IDiffHost> open = In(window);
        Assert.True(open.Count == 0, $"{why}: {string.Join(", ", open.Select(TitleOf))} open");
    }
}

/// <summary>The project files tests write, as short as dotnet new's: each targets <see cref="Framework"/>, so moving the tests
/// to the next .NET changes one line.</summary>
public static class TestProjects
{
    /// <summary>The framework every project a test writes targets, the newest SDK's runtime that the tests' machines have.</summary>
    public const string Framework = "net10.0";

    /// <summary>Why a project of <see cref="Framework"/> can't restore in a test folder whose nuget.config names a feed and a
    /// package folder of its own, else null: the reference packs and the apphost this SDK takes for it come from the
    /// installation's packs, where that .NET's SDK of their version puts them, or else from a feed, and that folder's
    /// feed holds none of them, so its restore fails NU1101.</summary>
    public static string? OwnFeedWhyNot => ownFeedWhyNot.Value;

    /// <summary>Skips the test, saying why, where <see cref="OwnFeedWhyNot"/> says such a folder can't restore: called
    /// first in each test or step whose folder restores from its own feed alone. A CI runner fails saying the same, as
    /// it did at the restore: it is set up with that SDK, and a skip there would pass for these tests having run.</summary>
    public static void NeedsOwnFeedPacks()
    {
        Assert.True(OwnFeedWhyNot is null || !TestRun.OnRunner,
            $"{OwnFeedWhyNot}. A CI runner is set up with that SDK beside its own (.github/actions/dotnet), so this fails here where a person's machine skips");
        Assert.SkipWhen(OwnFeedWhyNot is not null, OwnFeedWhyNot ?? string.Empty);
    }

    private static readonly Lazy<string?> ownFeedWhyNot = new(() =>
    {
        Assert.True(AvaloniaApp.Metadata("TestProjectsFramework") == Framework,
            $"The test project's TestProjectsFramework is {AvaloniaApp.Metadata("TestProjectsFramework")}, where TestProjects.Framework is {Framework}: move both");
        string packs = Path.Combine(Dotnet.Root(), "packs");
        string[] missing = [.. AvaloniaApp.Metadata("TestProjectsPacks").Replace("**RID**", AvaloniaApp.Metadata("TestProjectsRid"), StringComparison.Ordinal)
            .Split(';', StringSplitOptions.RemoveEmptyEntries).Where(pack => !Directory.Exists(Path.Combine(packs, pack))).Select(pack => pack.Replace('/', ' '))];
        return missing.Length == 0 ? null
            : $"This machine's .NET has no {Plural.Listed(missing)} in {packs}, which a restore for {Framework} takes and a test folder restoring from "
            + $"its own feed alone can't download: the .NET {FrameworkNames.Major(Framework)} SDK whose runtime is of that version installs them";
    });

    /// <summary>A class library, with the properties given ("&lt;Nullable&gt;enable&lt;/Nullable&gt;") after its framework.</summary>
    public static string Library(params string[] properties) => Project("Microsoft.NET.Sdk", exe: false, properties);

    /// <summary>A console app, with the properties given after its framework.</summary>
    public static string Console(params string[] properties) => Project("Microsoft.NET.Sdk", exe: true, properties);

    /// <summary>An ASP.NET Core app, with the properties given after its framework.</summary>
    public static string Web(params string[] properties) => Project("Microsoft.NET.Sdk.Web", exe: false, properties);

    /// <summary>A project file with more after its properties (item groups, targets), before its end.</summary>
    public static string With(this string project, string after) => project[..project.LastIndexOf("</Project>", StringComparison.Ordinal)] + after + "</Project>\n";

    /// <summary>A project's own source generator, compiled into <paramref name="path"/> to be given as an Analyzer: it makes a
    /// static class <paramref name="type"/> (its namespace and name) of the keys of the .resx files it is given, as Passenger's
    /// words classes are made of theirs: each read from a ResourceManager of its own name, a property, or a method given the
    /// thing its value names in braces. Compiled against the Roslyn the IDE carries, which is no newer than the SDK's compiler
    /// or Roslyn's server that load it.</summary>
    public static void WordsGenerator(string path, string type)
    {
        int dot = type.LastIndexOf('.');
        string code = $$"""
            using System.Text;
            using Microsoft.CodeAnalysis;

            [Generator]
            public sealed class Words : IIncrementalGenerator
            {
                public void Initialize(IncrementalGeneratorInitializationContext context) =>
                    context.RegisterSourceOutput(context.AdditionalTextsProvider.Where(f => f.Path.EndsWith(".resx")).Collect(), (output, files) =>
                    {
                        StringBuilder keys = new();
                        foreach (AdditionalText file in files)
                        {
                            string text = file.GetText()?.ToString() ?? "";
                            for (int at = text.IndexOf("<data name=\""); at >= 0; at = text.IndexOf("<data name=\"", at + 1))
                            {
                                string key = text.Substring(at + 12, text.IndexOf('"', at + 12) - at - 12);
                                int value = text.IndexOf("<value>", at) + 7;
                                keys.Append(text.Substring(value, text.IndexOf("</value>", value) - value).Contains("{thing}")
                                    ? "    public static string " + key + "(string thing) => Text(WordsResources, \"" + key + "\").Replace(\"{thing}\", thing);\n"
                                    : "    public static string " + key + " => Text(WordsResources, \"" + key + "\");\n");
                            }
                        }
                        output.AddSource("{{type[(dot + 1)..]}}.g.cs", "namespace {{type[..dot]}};\n\npublic static class {{type[(dot + 1)..]}}\n{\n"
                            + "    private static global::System.Resources.ResourceManager WordsResources { get; } = new(\"{{type}}\", typeof({{type[(dot + 1)..]}}).Assembly);\n\n"
                            + "    private static string Text(global::System.Resources.ResourceManager words, string key)\n    {\n        try\n        {\n"
                            + "            return words.GetString(key) ?? key;\n        }\n        catch (global::System.Resources.MissingManifestResourceException)\n"
                            + "        {\n            return key;\n        }\n    }\n\n" + keys + "}\n");
                    });
            }
            """;
        CompileLibrary(path, code, "the project's generator", AnalyzersCompiler);
    }

    /// <summary>Roslyn's compiler as a project's own analyzer or generator is compiled against, at the version Passenger's
    /// own analyzers take, which every compiler a test's build runs loads: the debugger's copy, held at that version by its
    /// expression compiler, where this process runs the server's newer one, which those compilers refuse.</summary>
    public static string AnalyzersCompiler => Path.Combine(AppContext.BaseDirectory, "debugger", "Microsoft.CodeAnalysis.dll");

    /// <summary>C# compiled into a library at <paramref name="path"/>, against the runtime's own assemblies and the
    /// <paramref name="references"/> given; <paramref name="what"/> names it where it does not compile.</summary>
    public static void CompileLibrary(string path, string code, string what, params string[] references) =>
        Compile(path, code, what, references, Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary);

    /// <summary>C# compiled into a program at <paramref name="path"/> (a .dll) that the tests' own .NET runs (dotnet exec),
    /// with the <paramref name="references"/> given beside it.</summary>
    public static void CompileProgram(string path, string code, string what, params string[] references)
    {
        Compile(path, code, what, references, Microsoft.CodeAnalysis.OutputKind.ConsoleApplication);
        foreach (string reference in references)
        {
            File.Copy(reference, Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(reference)));
        }
        File.WriteAllText(Path.ChangeExtension(path, ".runtimeconfig.json"),
            $$"""{"runtimeOptions": {"tfm": "net{{Environment.Version.Major}}.0", "framework": {"name": "Microsoft.NETCore.App", "version": "{{Environment.Version}}"} } }""");
    }

    /// <summary>C# compiled into a library a project can be compiled against: it names .NET's types where the SDK's reference
    /// assemblies have them, not where this process's do.</summary>
    public static void CompileReferenced(string path, string code, string what)
    {
        string pack = Path.Combine(Dotnet.Root(), "packs", "Microsoft.NETCore.App.Ref"), framework = $"net{Environment.Version.Major}.0";
        string version = Directory.EnumerateDirectories(pack).First(v => Directory.Exists(Path.Combine(v, "ref", framework)));
        Compile(path, code, what, Directory.EnumerateFiles(Path.Combine(version, "ref", framework), "*.dll"), Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary);
    }

    /// <summary>C# compiled into a library of .NET Framework's, against its reference assemblies the tests' graph restored.</summary>
    public static void CompileNetFramework(string path, string code, string what) =>
        Compile(path, code, what, ((string[])["mscorlib.dll", "System.dll", "System.Web.dll"]).Select(a => Path.Combine(WebFormsFrameworkTests.ReferenceAssemblies(), a)), Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary);

    private static void Compile(string path, string code, string what, string[] references, Microsoft.CodeAnalysis.OutputKind kind) =>
        Compile(path, code, what, ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is { } name && (name.StartsWith("System.", StringComparison.Ordinal) || name is "netstandard.dll" or "mscorlib.dll")).Concat(references), kind);

    private static void Compile(string path, string code, string what, IEnumerable<string> assemblies, Microsoft.CodeAnalysis.OutputKind kind)
    {
        IEnumerable<Microsoft.CodeAnalysis.MetadataReference> referenced = assemblies.Select(p => Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(p));
        Microsoft.CodeAnalysis.CSharp.CSharpCompilation compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(Path.GetFileNameWithoutExtension(path),
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(code)], referenced, new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(kind));
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = Microsoft.CodeAnalysis.FileSystemExtensions.Emit(compilation, path);
        Assert.True(emitted.Success, $"{what} does not compile: {string.Join("; ", emitted.Diagnostics)}");
    }

    private static string Project(string sdk, bool exe, string[] properties) =>
        $"<Project Sdk=\"{sdk}\">\n  <PropertyGroup>\n{(exe ? "    <OutputType>Exe</OutputType>\n" : "")}    <TargetFramework>{Framework}</TargetFramework>\n"
        + string.Concat(properties.Select(p => $"    {p}\n")) + "  </PropertyGroup>\n</Project>\n";
}

/// <summary>The versions of the test frameworks a test's own test project takes, whose packages the solution's restore puts
/// in the package cache (VSTest's SDK as the tests' own, the rest through tests/UnitTestGraphs), so its restore, which
/// names no feed, finds them there.</summary>
public static class TestPackages
{
    /// <summary>Microsoft.NET.Test.Sdk, at the tests' own version.</summary>
    public static string TestSdk { get; } = AvaloniaApp.Metadata("TestSdkVersion");

    /// <summary>xunit v2.</summary>
    public static string XunitTwo { get; } = AvaloniaApp.Metadata("XunitTwoVersion");

    /// <summary>xunit.runner.visualstudio, which runs xunit v2 on VSTest.</summary>
    public static string XunitTwoRunner { get; } = AvaloniaApp.Metadata("XunitTwoRunnerVersion");

    /// <summary>MSTest's framework and adapter on VSTest.</summary>
    public static string MSTestOnVSTest { get; } = AvaloniaApp.Metadata("MSTestOnVSTestVersion");

    /// <summary>NUnit and its adapter, on VSTest or on NUnit's own runner.</summary>
    public static string NUnit { get; } = AvaloniaApp.Metadata("NUnitVersion");

    public static string NUnitAdapter { get; } = AvaloniaApp.Metadata("NUnitAdapterVersion");

    /// <summary>NUnit 4 and the adapter of its day, on VSTest.</summary>
    public static string NUnitFour { get; } = AvaloniaApp.Metadata("NUnitFourVersion");

    public static string NUnitFourAdapter { get; } = AvaloniaApp.Metadata("NUnitFourAdapterVersion");

    /// <summary>xunit 1 (xunit and xunit.extensions) and an adapter that runs it.</summary>
    public static string XunitOne { get; } = AvaloniaApp.Metadata("XunitOneVersion");

    public static string XunitOneRunner { get; } = AvaloniaApp.Metadata("XunitOneRunnerVersion");

    /// <summary>NUnit 2 and its own adapter.</summary>
    public static string NUnitTwo { get; } = AvaloniaApp.Metadata("NUnitTwoVersion");

    public static string NUnitTwoAdapter { get; } = AvaloniaApp.Metadata("NUnitTwoAdapterVersion");

    /// <summary>NUnit 3 and the adapter of its day.</summary>
    public static string NUnitThree { get; } = AvaloniaApp.Metadata("NUnitThreeVersion");

    public static string NUnitThreeAdapter { get; } = AvaloniaApp.Metadata("NUnitThreeAdapterVersion");

    /// <summary>MSTest's framework and adapter on its own runner.</summary>
    public static string MSTestRunner { get; } = AvaloniaApp.Metadata("MSTestRunnerVersion");

    /// <summary>xunit v3's newest line, on the Testing Platform's second line alone (xunit.v3, xunit.v3.mtp-v2) or on VSTest
    /// (xunit.v3.mtp-off beside <see cref="TestSdk"/> and <see cref="XunitRunner"/>); the tests' own xunit v3 is on 3.</summary>
    public static string XunitApp { get; } = AvaloniaApp.Metadata("XunitAppVersion");

    /// <summary>xunit.runner.visualstudio at the tests' own version, which runs xunit v3 on VSTest, 3 and 4 alike.</summary>
    public static string XunitRunner { get; } = AvaloniaApp.Metadata("XunitRunnerVersion");

    /// <summary>Reqnroll on xunit v3 (Reqnroll.xunit.v3), beside the tests' own xunit v3, adapter and test SDK.</summary>
    public static string Reqnroll { get; } = AvaloniaApp.Metadata("ReqnrollVersion");

    /// <summary>Fantomas, the dotnet tool an F# folder's tool manifest names (tests/FSharpGraphs).</summary>
    public static string Fantomas { get; } = AvaloniaApp.Metadata("FantomasVersion");

    /// <summary>Fixie and its VSTest adapter, which find a test project's tests by convention.</summary>
    public static string Fixie { get; } = AvaloniaApp.Metadata("FixieVersion");
}

public static class ExplorerRows
{
    /// <summary>The Explorer's list of rows.</summary>
    public static ListBox Rows(this Passenger.App.Explorer.ExplorerView explorer) =>
        explorer.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, explorer.Tree.Rows));
}

/// <summary>A change of files the IDE makes itself held to following only what it changed: every Explorer row but those of
/// the files and folders it made, moved or deleted (and of what is under them) stays the row it was, Go to File's folder is
/// never walked again, and a change of texts alone has the projects checked no more. What the folder watcher does once it
/// hears of the change is waited for and held to the same.</summary>
public static class FilesFollowed
{
    public static void Check(Passenger.App.MainWindow window, string what, IReadOnlyCollection<string> changed, Action change, bool textsAlone = false)
    {
        List<string> paths = [.. changed.Select(PathNames.Canonical)];
        bool Touched(Passenger.App.Explorer.ExplorerNode row) => row.Path is { } path && paths.Any(p => PathNames.Within(path, p));
        List<Passenger.App.Explorer.ExplorerNode> before = [.. window.ExplorerView.Tree.Rows];
        int rounds = window.Session.Models.Rounds;
        int walks = 0;
        bool heard = false;
        void Walked(object? sender, EventArgs e) => walks++;
        void Hear(object? sender, Passenger.App.Workspace.FolderChanges changes) =>
            heard |= changes.Paths.Any(p => paths.Any(c => PathNames.Within(p, c) || PathNames.Within(c, p)));
        window.FileIndex.Walked += Walked;
        window.FolderWatcher!.Changed += Hear;
        try
        {
            change();
            Ui.WaitFor(() => heard, $"the folder watcher to hear of what {what} changed");
            Ui.Settle();
        }
        finally
        {
            window.FileIndex.Walked -= Walked;
            window.FolderWatcher!.Changed -= Hear;
        }
        List<Passenger.App.Explorer.ExplorerNode> now = [.. window.ExplorerView.Tree.Rows];
        Assert.True(now.Where(r => !Touched(r)).SequenceEqual(before.Where(r => !Touched(r)), ReferenceEqualityComparer.Instance),
            $"{what} made again rows other than those of what it changed: [{string.Join(", ", now.Where(r => !Touched(r) && !before.Contains(r, ReferenceEqualityComparer.Instance)).Select(r => r.Name))}] are new");
        Assert.True(walks == 0, $"{what} had the whole folder walked again for Go to File {walks} times");
        Assert.True(!textsAlone || window.Session.Models.Rounds == rounds,
            $"{what}, which changed texts alone, had the projects checked again {window.Session.Models.Rounds - rounds} times");
    }
}

/// <summary>The one place a test lets time pass (Thread.Sleep and Task.Delay are banned elsewhere, BannedSymbols.txt): a wait
/// for a condition, looked at again every few milliseconds until it holds or its limit (scaled by the run's
/// <see cref="TestRun.TimeScale"/>) is out, and time that a test needs to pass, named. A limit is a <see cref="Deadline"/>,
/// on a clock that stops while the machine sleeps, so a sleep pauses a wait rather than ending it. It never runs the
/// window's loop: <see cref="Ui"/>'s waits do, through it.</summary>
public static class Waiting
{
    private static readonly TimeSpan Often = TimeSpan.FromMilliseconds(10);

    /// <summary>Whether the condition held within the limit, on this thread.</summary>
    public static bool Until(Func<bool> condition, TimeSpan limit, TimeSpan? every = null, bool scaled = true)
    {
        Deadline until = Deadline.In(scaled ? limit.Scaled() : limit);
        while (!condition())
        {
            if (until.Passed)
            {
                return false;
            }
#pragma warning disable RS0030 // The one wait between looks at a condition.
            Thread.Sleep(every ?? Often);
#pragma warning restore RS0030
        }
        return true;
    }

    /// <inheritdoc cref="Until"/>
    public static Task<bool> UntilAsync(Func<bool> condition, TimeSpan limit, CancellationToken cancel = default, TimeSpan? every = null) =>
        UntilAsync(() => Task.FromResult(condition()), limit, cancel, every);

    /// <summary>Whether a condition that is itself asked for (an agent's call) held within the limit.</summary>
    public static async Task<bool> UntilAsync(Func<Task<bool>> condition, TimeSpan limit, CancellationToken cancel = default, TimeSpan? every = null)
    {
        Deadline until = Deadline.In(limit.Scaled());
        while (!await condition())
        {
            if (until.Passed)
            {
                return false;
            }
#pragma warning disable RS0030 // The one wait between looks at a condition.
            await Task.Delay(every ?? Often, cancel);
#pragma warning restore RS0030
        }
        return true;
    }

    /// <summary>Whether a task ended within the limit (scaled unless said: a time in which it must not end is no limit),
    /// however it ended; the caller's cancellation ends the wait.</summary>
    public static async Task<bool> Within(Task task, TimeSpan limit, CancellationToken cancel = default, bool scaled = true)
    {
        try
        {
            await task.WaitAsync(scaled ? limit.Scaled() : limit, cancel);
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (Exception) when (task.IsCompleted)
        {
            // Ended, by failing or being cancelled: the caller looks at how.
        }
        return true;
    }

    /// <summary>Time that must pass, this thread doing nothing meanwhile: for what a test checks over it, never for
    /// something to happen. Not scaled, being no limit.</summary>
    public static void For(TimeSpan time, string why)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(why);
#pragma warning disable RS0030 // Time a test needs to pass, named.
        Thread.Sleep(time);
#pragma warning restore RS0030
    }

    /// <inheritdoc cref="For"/>
    public static Task ForAsync(TimeSpan time, string why, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(why);
#pragma warning disable RS0030 // Time a test needs to pass, named.
        return Task.Delay(time, cancel);
#pragma warning restore RS0030
    }

    /// <summary>Work of the test's own on the thread pool (an agent and its calls, a stand-in's server, a program the test
    /// runs beside the window), held by nothing a wait for the IDE to be quiet waits on: it is no work of the IDE's, and
    /// the window often answers it only as the test goes on (a question clicked, a held start let go), so a quiet wait
    /// holding it would wait on itself. The test waits for it by name (<see cref="Ui.Await{T}"/>, an await).</summary>
    public static Task<T> Apart<T>(Func<Task<T>> work, CancellationToken cancel = default) => BackgroundWork.Unheld(work, cancel);

    /// <inheritdoc cref="Apart{T}(Func{Task{T}}, CancellationToken)"/>
    public static Task<T> Apart<T>(Func<T> work, CancellationToken cancel = default) => BackgroundWork.Unheld(work, cancel);

    /// <inheritdoc cref="Apart{T}(Func{Task{T}}, CancellationToken)"/>
    public static Task Apart(Func<Task> work, CancellationToken cancel = default) => BackgroundWork.Unheld(work, cancel);

    /// <inheritdoc cref="Apart{T}(Func{Task{T}}, CancellationToken)"/>
    public static Task Apart(Action work, CancellationToken cancel = default) => BackgroundWork.Unheld(work, cancel);
}

/// <summary>Looks at the window's thread as keys come: work posted at input's priority, as the platform's keys wait for the
/// thread between jobs, each posted as soon as the last is answered, from a thread of its own, until <see cref="Stop"/>;
/// how many it answered says it went on taking keys.</summary>
public sealed class InputWait : IDisposable
{
    private readonly SemaphoreSlim answered = new(0);
    private volatile bool stopped;
    private int posted;

    public InputWait()
    {
        Thread poster = new(() =>
        {
            while (!stopped)
            {
                Interlocked.Increment(ref posted);
                Dispatcher.UIThread.Post(Answer, DispatcherPriority.Input);
                while (!stopped && !answered.Wait(100))
                {
                }
            }
        })
        { IsBackground = true, Name = "Input wait" };
        poster.Start();
    }

    public int Answered { get; private set; }

    public int Posted => Volatile.Read(ref posted);

    /// <summary>Stops looking, on the window's thread, so a look while it is not running never counts.</summary>
    public void Stop() => stopped = true;

    public void Dispose() => Stop();

    private void Answer()
    {
        if (!stopped)
        {
            Answered++;
        }
        answered.Release();
    }
}

/// <summary>A test's restore, run as the IDE runs the .NET command line (<see cref="Passenger.Core.ChildProcesses.DotnetCommand"/>):
/// what MSBuild leaves of it is the tests' own and ends with them, and no variable of dotnet test's holds its output open.</summary>
public static class Restore
{
    /// <summary>The longest a restore may take, on a slow and busy machine.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    /// <summary>The restore, which fails the test at once naming what it means and quoting what dotnet said: a project
    /// not restored (a package the cache lacks, which no feed of the run's gives) would show up later as C# unavailable, far
    /// from the cause.</summary>
    public static Task<Passenger.Core.ChildResult> RunAsync(string target) => RunAsync(target, null);

    /// <summary>The restore (<see cref="RunAsync(string)"/>) run from <paramref name="from"/> where given, so that
    /// folder's global.json chooses the SDK rather than the test run's.</summary>
    public static async Task<Passenger.Core.ChildResult> RunAsync(string target, string? from)
    {
        Passenger.Core.ChildResult restored;
        try
        {
            restored = await Passenger.Core.ChildProcesses.RunAsync(Passenger.Core.ChildProcesses.DotnetCommand(["restore", target], from), limit: Limit.Scaled());
        }
        catch (TimeoutException hung)
        {
            throw new TimeoutException($"The test's project did not restore, so C# cannot load it: {hung.Message}", hung);
        }
        Assert.True(restored.Succeeded,
            $"The test's project did not restore, so C# cannot load it: dotnet restore {target} exited with code {restored.ExitCode}:\n{restored.Output}{restored.Error}");
        return restored;
    }

    /// <summary>The restore from the UI thread (a window test's constructor or body), run on the thread pool and waited
    /// for with the window's loop running (<see cref="Ui.AwaitPumped{T}"/>), never for its work to land; elsewhere a
    /// test awaits <see cref="RunAsync"/>.</summary>
    public static Passenger.Core.ChildResult Run(string target, string? from = null) =>
        Ui.AwaitPumped(Waiting.Apart(() => RunAsync(target, from)), $"dotnet restore {target}", Limit + TestFolders.Spare);
}

/// <summary>A test class's folders, each made as its constructor would make it and restored at its own path, a few at a
/// time: the first test of a few waits for their restores together rather than each test for its own. Every test that
/// takes one has a fresh folder of its own, which its class removes; those no test took go with the class (a class
/// fixture).</summary>
public sealed class RestoredFolders : IDisposable
{
    /// <summary>The most made and restored at once.</summary>
    private const int Batch = 4;

    private readonly SemaphoreSlim gate = new(1, 1);

    /// <summary>Folders restored ahead and not yet handed out, keyed by their name prefix.</summary>
    private readonly Dictionary<string, Queue<string>> ready = new(StringComparer.Ordinal);

    /// <summary>The tests that have taken a folder of each name prefix, by id.</summary>
    private readonly Dictionary<string, HashSet<string>> takers = new(StringComparer.Ordinal);

    /// <summary>Remaining folders a multi-step flow told the fixture it will take, so batches stay parallel.</summary>
    private int expected;

    /// <summary>Tells the fixture how many folders the current flow expects to take so they restore in parallel batches.</summary>
    public void Expect(int count)
    {
        gate.Wait();
        try
        {
            expected = Math.Max(expected, count);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary><see cref="TakeAsync"/> from the UI thread (a window test's constructor or body), waited for with the
    /// window's loop running (<see cref="Ui.AwaitPumped{T}"/>), never for its work to land.</summary>
    public string Take(string name, Func<string, string> write) =>
        Ui.AwaitPumped(TakeAsync(name, write), $"the restore of the folders starting {name}", Restore.Limit + TestFolders.Spare);

    /// <summary>A folder whose name starts with <paramref name="name"/>, written by <paramref name="write"/> (which gives what
    /// to restore in it) on the caller's thread and restored on the thread pool; from a test class's constructor or its
    /// test, since those made with it for later tests are none of this test's own (<see cref="TestFolders.Unowned"/>). A
    /// batch is as many as the class has tests yet to take one (<see cref="StillToTake"/>), four at most, so a class of
    /// three tests restores three.</summary>
    public async Task<string> TakeAsync(string name, Func<string, string> write)
    {
        await gate.WaitAsync();
        try
        {
            if (!takers.TryGetValue(name, out HashSet<string>? kindTakers))
            {
                kindTakers = new HashSet<string>(StringComparer.Ordinal);
                takers[name] = kindTakers;
            }
            if (!ready.TryGetValue(name, out Queue<string>? queue))
            {
                queue = new Queue<string>();
                ready[name] = queue;
            }
            string? test = TestContext.Current.Test?.UniqueID;
            bool repeated = test is not null && kindTakers.Contains(test);
            int left = StillToTake(repeated, kindTakers);
            if (test is not null)
            {
                kindTakers.Add(test);
            }
            if (expected > 0)
            {
                expected--;
            }
            if (queue.Count == 0)
            {
                List<string> made = [];
                try
                {
                    List<string> targets = [];
                    for (int i = 0; i < Math.Min(Batch, left); i++)
                    {
                        string folder = TestFolders.Unowned(name);
                        made.Add(folder);
                        targets.Add(write(folder));
                    }
                    await Waiting.Apart(() => Task.WhenAll(targets.Select(Restore.RunAsync)));
                }
                catch
                {
                    foreach (string folder in made)
                    {
                        TestFolders.Delete(folder);
                    }
                    throw;
                }
                made.ForEach(queue.Enqueue);
            }
            return queue.Dequeue();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>How many folders of a kind the class has yet to take, this one among them: the count promised by
    /// <see cref="Expect"/>, a full batch when the same test takes the same kind again, or the class's tests (each inline
    /// row one, other data a batch) less those that already took that kind. At least one.</summary>
    private int StillToTake(bool repeated, HashSet<string> kindTakers)
    {
        if (expected > 0)
        {
            return expected;
        }
        if (repeated)
        {
            return Batch;
        }
        if (TestContext.Current.TestClass is not Xunit.v3.IXunitTestClass { Class: { } type })
        {
            return Batch;
        }
        int tests = type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(method => method.GetCustomAttributes().Any(attribute => attribute is Xunit.v3.IFactAttribute))
            .Sum(method => method.GetCustomAttributes().OfType<Xunit.v3.IDataAttribute>().Sum(data => data is InlineDataAttribute ? 1 : Batch) is var rows and > 0 ? rows : 1);
        string? test = TestContext.Current.Test?.UniqueID;
        return Math.Max(1, tests - kindTakers.Count(taker => taker != test));
    }

    public void Dispose()
    {
        gate.Wait();
        try
        {
            foreach (Queue<string> queue in ready.Values)
            {
                while (queue.TryDequeue(out string? folder))
                {
                    TestFolders.Delete(folder);
                }
            }
        }
        finally
        {
            gate.Release();
            gate.Dispose();
        }
    }
}

/// <summary>A test class's apps, each made by the first of its tests to take it and handed to the others in its one folder,
/// so a test after the first builds again only what changed since: its files outside bin and obj are written back as made
/// first, as the IDE saves what a window changed in them. One that could not be made skips each test taking it, saying why.
/// Removed with the class (a class fixture).</summary>
public sealed class MadeApps : IDisposable
{
    private readonly Dictionary<string, Made> made = new(StringComparer.Ordinal);

    /// <summary>The app called <paramref name="name"/>: its folder and project, made the first time in a folder of its own by
    /// <paramref name="make"/>, which gives its project and why it could not be made, or null; a skip, saying why, where it
    /// could not be.</summary>
    public (string Folder, string Project) Take(string name, Func<string, (string Project, string? Unmade)> make)
    {
        if (made.TryGetValue(name, out Made? app))
        {
            app.WriteBack();
        }
        else
        {
            string folder = PathNames.Canonical(TestFolders.Unowned(name));
            (string Project, string? Unmade) result = (string.Empty, null);
            TestFolders.Prepare(() => result = make(folder), folder);
            if (result.Unmade is not null)
            {
                TestFolders.Delete(folder);
            }
            made[name] = app = new Made(folder, result.Project, result.Unmade, result.Unmade is null ? Made.FilesOf(folder) : []);
        }
        if (app.Unmade is { } why)
        {
            Assert.Skip(why);
        }
        return (app.Folder, app.Project);
    }

    public void Dispose()
    {
        foreach (Made app in made.Values.Where(app => app.Unmade is null))
        {
            TestFolders.Delete(app.Folder);
        }
    }

    /// <summary>An app as it was made: its files outside bin and obj, by their paths.</summary>
    private sealed record Made(string Folder, string Project, string? Unmade, Dictionary<string, byte[]> Files)
    {
        public static Dictionary<string, byte[]> FilesOf(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => PathNames.Relative(file, folder)!.Split('/').SkipLast(1).All(part => part is not ("bin" or "obj")))
            .ToDictionary(file => file, File.ReadAllBytes, PathNames.Comparer);

        public void WriteBack()
        {
            foreach ((string file, byte[] bytes) in Files)
            {
                if (!File.Exists(file) || !File.ReadAllBytes(file).AsSpan().SequenceEqual(bytes))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllBytes(file, bytes);
                }
            }
        }
    }
}

/// <summary>Git as the tests' fixtures run it: as the IDE runs it (<see cref="Passenger.Core.ChildProcesses"/>, so none of a
/// hook's variables points it at another repository, and with the run's empty configuration), its output read, within a
/// limit, failing the test naming the command and what git said when it fails.</summary>
public static class TestGit
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    /// <summary><see cref="RunAsync"/> from the UI thread (a window test's constructor or body), run on the thread pool and
    /// waited for with the window's loop running (<see cref="Ui.AwaitPumped{T}"/>), never for its work to land.</summary>
    public static string Run(string folder, params string[] arguments) =>
        Ui.AwaitPumped(Waiting.Apart(() => RunAsync(folder, arguments)), $"git {string.Join(' ', arguments)} in {folder}", Limit + TestFolders.Spare);

    /// <summary><see cref="Run"/> with what git reads given it (fast-import's stream).</summary>
    public static string Feed(string folder, string input, params string[] arguments) =>
        Ui.AwaitPumped(Waiting.Apart(() => RunAsync(folder, arguments, input)), $"git {string.Join(' ', arguments)} in {folder}", Limit + TestFolders.Spare);

    public static Task<string> RunAsync(string folder, params string[] arguments) => RunAsync(folder, arguments, null);

    /// <summary><see cref="RunAsync(string, string[])"/> with what git reads given it, off the UI thread.</summary>
    public static Task<string> FeedAsync(string folder, string input, params string[] arguments) => RunAsync(folder, arguments, input);

    private static async Task<string> RunAsync(string folder, string[] arguments, string? input)
    {
        Passenger.Core.ChildResult result;
        try
        {
            System.Diagnostics.ProcessStartInfo start = Passenger.Core.ChildProcesses.Command("git", arguments, folder);
            // Git for Windows' own gpg, which a signing test's commits are verified with, reads the run's keyring only as /c/….
            Passenger.Vcs.MsysGpg.FitGit(start);
            result = await Passenger.Core.ChildProcesses.RunAsync(start, input, limit: Limit.Scaled());
        }
        catch (TimeoutException hung)
        {
            throw new TimeoutException($"The test's repository is not as it was to be made: {hung.Message}", hung);
        }
        Assert.True(result.Succeeded,
            $"The test's repository is not as it was to be made: git {string.Join(' ', arguments)} in {folder} exited with code {result.ExitCode}:\n{result.Error}{result.Output}");
        return result.Output;
    }

    /// <summary><see cref="InitAsync"/> from the UI thread, as <see cref="Run"/> runs git there.</summary>
    public static void Init(string folder) =>
        Ui.AwaitPumped(Waiting.Apart(() => InitAsync(folder)), $"a repository made in {folder}", (Limit * 6) + TestFolders.Spare);

    /// <summary>A new repository on main, with an author of its own, its files kept as written (not as Git for Windows'
    /// autocrlf would convert them) and its first commit of what the folder holds.</summary>
    public static async Task InitAsync(string folder)
    {
        await RunAsync(folder, "init", "-q", "-b", "main");
        // Write author and autocrlf into the fresh repo's config directly rather than spawning three git processes.
        File.AppendAllText(Path.Combine(folder, ".git", "config"), "[user]\n\temail = tests@passenger.invalid\n\tname = Passenger Tests\n[core]\n\tautocrlf = false\n");
        await RunAsync(folder, "add", "-A");
        await RunAsync(folder, "commit", "-q", "-m", "First");
    }

    /// <summary><see cref="AuthorAsync"/> from the UI thread, as <see cref="Run"/> runs git there.</summary>
    public static void Author(string folder) =>
        Ui.AwaitPumped(Waiting.Apart(() => AuthorAsync(folder)), $"the tests' author given to {folder}", (Limit * 2) + TestFolders.Spare);

    /// <summary>The tests' author given to a repository not made by <see cref="InitAsync"/> (one fast-import fills, a clone),
    /// whose commits git refuses without one.</summary>
    public static async Task AuthorAsync(string folder)
    {
        string config = Path.Combine(folder, ".git", "config");
        if (File.Exists(config))
        {
            File.AppendAllText(config, "[user]\n\temail = tests@passenger.invalid\n\tname = Passenger Tests\n");
            return;
        }
        await RunAsync(folder, "config", Passenger.Vcs.GitConfigKeys.UserEmail, "tests@passenger.invalid");
        await RunAsync(folder, "config", "user.name", "Passenger Tests");
    }
}

/// <summary>SSH keys a test signs its commits with, each made by ssh-keygen for that test alone in a folder of its own,
/// never the person's: no agent holds them, and one with no passphrase signs without asking. Every ssh-keygen here runs
/// with its input closed and asks only through the test's askpass (<see cref="SshKeygenQuestions"/>), so none reads a
/// console or terminal, and one asking what the test does not answer is ended at once, saying what it asked.</summary>
public static class TestSshKeys
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    /// <summary>Why a test that signs cannot run here, or null: ssh-keygen is not on the PATH.</summary>
    public static string? WhyNot => Passenger.Core.Programs.OnPath(OperatingSystem.IsWindows() ? "ssh-keygen.exe" : "ssh-keygen") is null
        ? "ssh-keygen is not on the PATH, so no commit can be signed with an SSH key here"
        : null;

    /// <summary>A new ed25519 key with no passphrase (-N ""), at <c>folder/name</c> and its public half beside it (.pub).</summary>
    public static async Task<string> MakeAsync(string folder, string name)
    {
        string key = Path.Combine(folder, name);
        (await RunAsync(folder, ["-q", "-t", "ed25519", "-N", string.Empty, "-C", name, "-f", key], [])).Succeeded($"made no key {name} to sign with");
        return key;
    }

    /// <summary>A new ed25519 key guarded by <paramref name="passphrase"/>, which ssh-keygen asks for twice and is given as
    /// git's askpass helper gives it (Passenger's own executable answering from a socket the test serves), never on its
    /// command line.</summary>
    public static async Task<string> MakeAsync(string folder, string name, string passphrase)
    {
        string key = Path.Combine(folder, name);
        SshKeygenRun made = await RunAsync(folder, ["-q", "-t", "ed25519", "-C", name, "-f", key], [passphrase, passphrase]);
        made.Succeeded($"made no key {name} guarded by a passphrase");
        Assert.True(made.Asked.Count == 2 && File.Exists(key), $"ssh-keygen asked for key {name}'s passphrase {made.Asked.Count} times, not twice, so it may not guard the key: {made}");
        return key;
    }

    /// <summary>ssh-keygen with <paramref name="arguments"/> in <paramref name="folder"/>, its input closed, each question it
    /// asks given the next of <paramref name="answers"/>: one past them, or an exchange with its helper that fails, ends it
    /// at once (<see cref="SshKeygenRun.Unanswered"/>), where it would ask again or wait for good.</summary>
    public static async Task<SshKeygenRun> RunAsync(string folder, IReadOnlyList<string> arguments, IReadOnlyList<string> answers)
    {
        await using SshKeygenQuestions questions = SshKeygenQuestions.Open(answers);
        System.Diagnostics.ProcessStartInfo start = Passenger.Core.ChildProcesses.Command("ssh-keygen", arguments, folder);
        questions.Give(start);
        try
        {
            Passenger.Core.ChildResult result = await Passenger.Core.ChildProcesses.RunAsync(start, limit: Limit.Scaled(), cancel: questions.Unanswering);
            return new SshKeygenRun(result, questions.Asked, questions.Unanswered);
        }
        catch (OperationCanceledException) when (questions.Unanswering.IsCancellationRequested)
        {
            return new SshKeygenRun(null, questions.Asked, questions.Unanswered);
        }
        catch (TimeoutException late)
        {
            throw new TimeoutException($"{late.Message}, {questions.Said}", late);
        }
    }

    /// <summary>A key's public half as an allowed signers file lists it after the signer's name.</summary>
    public static string Public(string key) => File.ReadAllText(key + ".pub").Trim();

    /// <summary>A repository made in <paramref name="root"/> (<see cref="TestGit.InitAsync"/>) whose own config signs every
    /// commit with SSH key <paramref name="key"/>, listed for tests@passenger.invalid in an allowed signers file beside it.</summary>
    public static async Task SigningRepositoryAsync(string root, string key)
    {
        File.WriteAllText(Path.Combine(root, "Shop.cs"), "class Shop\n{\n}\n");
        await TestGit.InitAsync(root);
        string allowed = Path.Combine(Path.GetDirectoryName(key)!, "allowed_signers");
        File.WriteAllText(allowed, $"tests@passenger.invalid {Public(key)}\n");
        await TestGit.RunAsync(root, "config", Passenger.Vcs.GitConfigKeys.GpgFormat, "ssh");
        await TestGit.RunAsync(root, "config", Passenger.Vcs.GitConfigKeys.GpgSshAllowedSignersFile, allowed);
        await TestGit.RunAsync(root, "config", Passenger.Vcs.GitConfigKeys.UserSigningKey, key + ".pub");
        await TestGit.RunAsync(root, "config", Passenger.Vcs.GitConfigKeys.CommitGpgSign, "true");
    }

    /// <summary>A key's fingerprint as git names a signature's key (%GK).</summary>
    public static async Task<string> FingerprintAsync(string key) =>
        (await RunAsync(Path.GetDirectoryName(key)!, ["-l", "-E", "sha256", "-f", key + ".pub"], [])).Succeeded($"gave no fingerprint of {key}").Output.Split(' ')[1];

    /// <summary>A repository made in <paramref name="root"/> (<see cref="TestGit.InitAsync"/>) of an unsigned first commit,
    /// one signed by a key the allowed signers file in <paramref name="keys"/> lists for tests@passenger.invalid, and one
    /// signed by a key it does not list, each set in the repository's own config; the two keys.</summary>
    public static async Task<(string Known, string Unknown)> SignedRepositoryAsync(string root, string keys)
    {
        File.WriteAllText(Path.Combine(root, "Shop.cs"), "class Shop\n{\n}\n");
        await TestGit.InitAsync(root);
        string known = await MakeAsync(keys, "known");
        string unknown = await MakeAsync(keys, "unknown");
        string allowed = Path.Combine(keys, "allowed_signers");
        File.WriteAllText(allowed, $"tests@passenger.invalid {Public(known)}\n");
        await TestGit.RunAsync(root, "config", Passenger.Vcs.GitConfigKeys.GpgFormat, "ssh");
        await TestGit.RunAsync(root, "config", Passenger.Vcs.GitConfigKeys.GpgSshAllowedSignersFile, allowed);
        await TestGit.RunAsync(root, "config", Passenger.Vcs.GitConfigKeys.UserSigningKey, known + ".pub");
        File.WriteAllText(Path.Combine(root, "Shop.cs"), "class Shop\n{\n    int count;\n}\n");
        await TestGit.RunAsync(root, "commit", "-q", "-S", "-a", "-m", "Signed by a known signer");
        File.WriteAllText(Path.Combine(root, "Shop.cs"), "class Shop\n{\n    long count;\n}\n");
        await TestGit.RunAsync(root, "-c", $"user.signingkey={unknown}.pub", "commit", "-q", "-S", "-a", "-m", "Signed by an unknown signer");
        return (known, unknown);
    }
}

/// <summary>GPG keys a test signs its commits with, put in the run's own keyring (GNUPGHOME), never the person's. Each is
/// carried in SigningKeys/, by its passphrase, as gpg-agent stored it, never made in a run: GnuPG 2.5.24's agent writes a
/// salt or nonce of printable random bytes inside quotes, dropping a space that follows "(", ")" or another space there,
/// so about one key in twenty thousand it makes reads back a byte short, its first use failing with "Corrupted
/// protection". A carried key's salt and nonce are written in hex, which the agent keeps whole.</summary>
public static class TestGpgKeys
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    /// <summary>The gpg a commit is signed with, or null where it is not on the PATH.</summary>
    public static string? Gpg => Passenger.Core.Programs.OnPath(OperatingSystem.IsWindows() ? "gpg.exe" : "gpg");

    /// <summary>Why a test that signs with GPG cannot run here, or null.</summary>
    public static string? WhyNot => Gpg is null ? "gpg is not on the PATH, so no commit can be signed with a GPG key here" : null;

    /// <summary>The carried key of <paramref name="user"/> (tests@passenger.invalid's where none is given) guarded by
    /// <paramref name="passphrase"/>, put in the run's keyring and trusted there as gpg trusts a key it makes; its id, the
    /// agent ended after, so the passphrase is asked for as a person's first signature asks it.</summary>
    public static async Task<string> PutAsync(string passphrase, string? gpg = null, string user = "Passenger Tests <tests@passenger.invalid>")
    {
        gpg ??= Gpg!;
        string log = AgentLogged(gpg);
        string carried = Carried(passphrase);
        Passenger.Core.ChildResult imported = await Passenger.Core.ChildProcesses.RunAsync(Of(gpg, ["--batch", "--import"]),
            await File.ReadAllTextAsync(Path.Combine(carried, "public.asc")), Limit.Scaled());
        Assert.True(imported.Succeeded, $"gpg did not import the test's key, exiting {imported.ExitCode}: {imported.Error}{AgentSaid(log)}");
        Passenger.Core.ChildResult listed = await Passenger.Core.ChildProcesses.RunAsync(Of(gpg, ["--list-secret-keys", "--with-colons", $"={user}"]),
            limit: Limit.Scaled());
        string[][] lines = [.. listed.Output.Split('\n').Select(l => l.Split(':'))];
        Assert.True(lines.Any(f => f[0] == "sec") && lines.Any(f => f[0] == "fpr"), $"gpg lists no secret key of {user} once given the carried key:\n{listed.Output}{listed.Error}{AgentSaid(log)}");
        Passenger.Core.ChildResult trusted = await Passenger.Core.ChildProcesses.RunAsync(Of(gpg, ["--batch", "--import-ownertrust"]),
            $"{lines.First(f => f[0] == "fpr")[9]}:6:\n", Limit.Scaled());
        Assert.True(trusted.Succeeded, $"gpg did not trust the test's key, exiting {trusted.ExitCode}: {trusted.Error}");
        await EndAgentAsync(gpg);
        return lines.First(f => f[0] == "sec")[4];
    }

    /// <summary>The folder of the key carried for <paramref name="passphrase"/>, its key files put in the run's
    /// private-keys-v1.d as they are, where gpg-agent finds a key by its keygrip.</summary>
    internal static string Carried(string passphrase)
    {
        string carried = Path.Combine(AppContext.BaseDirectory, "SigningKeys", passphrase);
        string keys = Path.Combine(Environment.GetEnvironmentVariable("GNUPGHOME")!, "private-keys-v1.d");
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(keys);
        }
        else
        {
            Directory.CreateDirectory(keys, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        foreach (string key in Directory.EnumerateFiles(carried, "*.key"))
        {
            File.Copy(key, Path.Combine(keys, Path.GetFileName(key)), overwrite: true);
        }
        return carried;
    }

    /// <summary>Git for Windows' own gpg, where git's is the only one: on Windows with no gpg on the PATH; else null.</summary>
    public static string? Bundled => OperatingSystem.IsWindows() && Gpg is null && Passenger.Core.Programs.OnPath("git.exe") is { } git
        ? Passenger.Vcs.GpgPrograms.Bundled(git, "gpg.exe", File.Exists) : null;

    /// <summary>The run's gpg-agent ended, its passphrases forgotten: by the gpgconf beside <paramref name="gpg"/> where one
    /// is given (Git for Windows' own), else the PATH's.</summary>
    public static async Task EndAgentAsync(string? gpg = null)
    {
        string beside = gpg is null ? string.Empty : Path.Combine(Path.GetDirectoryName(gpg)!, OperatingSystem.IsWindows() ? "gpgconf.exe" : "gpgconf");
        if ((File.Exists(beside) ? beside : Passenger.Core.Programs.OnPath(OperatingSystem.IsWindows() ? "gpgconf.exe" : "gpgconf")) is { } gpgconf)
        {
            await Passenger.Core.ChildProcesses.RunAsync(Of(gpgconf, ["--kill", "gpg-agent"]), limit: Limit.Scaled());
        }
    }

    /// <summary>The run's gpg-agent, as <paramref name="program"/> starts it next, logging what it does to a file in the run's
    /// GnuPG home, named in the form the program reads a path; that file, which a key's failure quotes with the keys stored
    /// there.</summary>
    internal static string AgentLogged(string program)
    {
        string home = Environment.GetEnvironmentVariable("GNUPGHOME")!;
        string log = Path.Combine(home, "gpg-agent.log");
        string named = Passenger.Vcs.MsysGpg.Is(program, File.Exists) ? Passenger.Vcs.MsysGpg.Posix(log) : log;
        File.WriteAllText(Path.Combine(home, "gpg-agent.conf"), $"log-file {named}\nverbose\n");
        return log;
    }

    /// <summary>What the run's gpg-agent logged and the keys it stored, to follow a failure's words: its log says only that
    /// a protection is corrupted, where the key's file shows how the agent wrote its salt and nonce.</summary>
    internal static string AgentSaid(string log)
    {
        string keys = Path.Combine(Path.GetDirectoryName(log)!, "private-keys-v1.d");
        try
        {
            string stored = Directory.Exists(keys)
                ? string.Concat(Directory.EnumerateFiles(keys, "*.key").Select(key => $"\n{Path.GetFileName(key)}:\n{KeyText(File.ReadAllBytes(key))}"))
                : " no key";
            return $"\nThe run's gpg-agent logged:\n{File.ReadAllText(log)}\nIt stored:{stored}";
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return $"\nThe run's gpg-agent's log or keys were not read: {unread.Message}";
        }
    }

    /// <summary>A key file's bytes as text, each byte but printable ASCII and a line break as \xHH: the agent writes a salt or
    /// nonce of printable bytes raw, inside quotes.</summary>
    private static string KeyText(byte[] file) =>
        string.Concat(file.Select(b => b is (>= 0x20 and < 0x7f) or (byte)'\n' ? ((char)b).ToString() : $"\\x{b:X2}"));

    /// <summary>A GnuPG program's start, its home the run's in the form the program reads it (Git for Windows' own MSYS one
    /// takes only /c/…).</summary>
    internal static System.Diagnostics.ProcessStartInfo Of(string program, IReadOnlyList<string> arguments)
    {
        System.Diagnostics.ProcessStartInfo start = Passenger.Core.ChildProcesses.Command(program, arguments);
        Passenger.Vcs.MsysGpg.Fit(start, program);
        return start;
    }
}

/// <summary>X.509 keys a test signs its commits with, put in the run's own keyring (GNUPGHOME), never the person's: a
/// self-signed certificate, carried with its key as <see cref="TestGpgKeys"/> carries its keys, trusted there as a root,
/// CRLs left unchecked, as no authority issues it.</summary>
public static class TestX509Keys
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    /// <summary>The gpgsm a commit is signed with, or null where it is not on the PATH.</summary>
    public static string? Gpgsm => Passenger.Core.Programs.OnPath(OperatingSystem.IsWindows() ? "gpgsm.exe" : "gpgsm");

    /// <summary>Why a test that signs with X.509 cannot run here, or null.</summary>
    public static string? WhyNot => Gpgsm is null ? "gpgsm is not on the PATH, so no commit can be signed with an X.509 certificate here" : null;

    /// <summary>The carried certificate for tests@passenger.invalid, its key guarded by <paramref name="passphrase"/>,
    /// imported and trusted in the run's keyring; its fingerprint (0x…), the agent ended after, so the passphrase is asked
    /// for as a person's first signature asks it.</summary>
    public static async Task<string> PutAsync(string passphrase)
    {
        string home = Environment.GetEnvironmentVariable("GNUPGHOME")!;
        await File.AppendAllTextAsync(Path.Combine(home, "gpgsm.conf"), "disable-crl-checks\ndisable-policy-checks\n");
        string log = TestGpgKeys.AgentLogged(Gpgsm!);
        string carried = TestGpgKeys.Carried(passphrase);
        Passenger.Core.ChildResult imported = await Passenger.Core.ChildProcesses.RunAsync(TestGpgKeys.Of(Gpgsm!, ["--batch", "--import"]),
            await File.ReadAllTextAsync(Path.Combine(carried, "certificate.pem")), Limit.Scaled());
        Assert.True(imported.Succeeded, $"gpgsm did not import the test's certificate, exiting {imported.ExitCode}: {imported.Error}{TestGpgKeys.AgentSaid(log)}");
        Passenger.Core.ChildResult listed = await Passenger.Core.ChildProcesses.RunAsync(TestGpgKeys.Of(Gpgsm!,
            ["--with-colons", "--list-secret-keys", "tests@passenger.invalid"]), limit: Limit.Scaled());
        string[][] lines = [.. listed.Output.Split('\n').Select(l => l.Split(':'))];
        Assert.True(lines.Any(f => f[0] == "fpr"), $"gpgsm lists no secret key of tests@passenger.invalid once given the carried key:\n{listed.Output}{listed.Error}{TestGpgKeys.AgentSaid(log)}");
        string fingerprint = lines.First(f => f[0] == "fpr")[9];
        await File.AppendAllTextAsync(Path.Combine(home, "trustlist.txt"), $"{fingerprint} S relax\n");
        await TestGpgKeys.EndAgentAsync(Gpgsm);
        return $"0x{fingerprint}";
    }
}

/// <summary>Ends each of the next language servers whose command line names <c>server</c> as its process starts, before it
/// can answer anything, a number of <c>times</c> at most, until disposed; <see cref="Ended"/> lists the processes it ended.</summary>
public sealed class EndingAsTheyStart : IDisposable
{
    private readonly List<int> ended = [];
    private readonly EventHandler<ChildStart> started;

    public EndingAsTheyStart(string server, int times = int.MaxValue)
    {
        started = (_, child) =>
        {
            if (!child.Command.Contains(server, StringComparison.Ordinal))
            {
                return;
            }
            lock (ended)
            {
                if (ended.Count >= times)
                {
                    return;
                }
                ended.Add(child.ProcessId);
            }
            OwnProcess.Of(child.ProcessId).Kill(alone: true, waited: true);
        };
        ChildProcesses.Started += started;
    }

    public IReadOnlyList<int> Ended
    {
        get
        {
            lock (ended)
            {
                return [.. ended];
            }
        }
    }

    public void Dispose() => ChildProcesses.Started -= started;
}

/// <summary>Programs the IDE started for a test, by id, as a process list would show them.</summary>
public static partial class Processes
{
    /// <summary>The id a program wrote to a file once it was running, the window's loop running meanwhile (not settling,
    /// which a build under way would not let it do).</summary>
    public static int WrittenId(string file, string what) => WrittenId([file], what);

    /// <summary>The id the first of several programs to run wrote to its file.</summary>
    public static int WrittenId(IReadOnlyList<string> files, string what)
    {
        int id = 0;
        Ui.PumpUntil(() => (id = files.Select(ReadId).FirstOrDefault(i => i > 0)) > 0, what, TimeSpan.FromMinutes(2));
        return id;
    }

    /// <summary>The id a program wrote to a file once it was running, for a test with no window of its own.</summary>
    public static async Task<int> WrittenIdAsync(string file, string what)
    {
        int id = 0;
        TimeSpan limit = TimeSpan.FromMinutes(2);
        return await Waiting.UntilAsync(() => (id = ReadId(file)) > 0, limit, every: TimeSpan.FromMilliseconds(100))
            ? id
            : throw new TimeoutException($"Waited {limit.Scaled().TotalSeconds} s for {what}");
    }

    /// <summary>Every process a process started, and every one those started, as the system lists them now.</summary>
    public static IReadOnlyList<int> Descendants(int id)
    {
        ILookup<int, int> children = ParentsOfAll().ToLookup(p => p.Parent, p => p.Child);
        List<int> found = [];
        Queue<int> next = new([id]);
        while (next.TryDequeue(out int parent))
        {
            foreach (int child in children[parent].Where(c => c != parent && c != id && !found.Contains(c) && StartedAfter(c, parent)))
            {
                found.Add(child);
                next.Enqueue(child);
            }
        }
        return found;

        // Windows keeps a gone parent's id in its children and gives the id to new processes: not their children.
        static bool StartedAfter(int child, int parent)
        {
            try
            {
                using System.Diagnostics.Process later = System.Diagnostics.Process.GetProcessById(child);
                using System.Diagnostics.Process earlier = System.Diagnostics.Process.GetProcessById(parent);
                return later.StartTime >= earlier.StartTime;
            }
            catch (Exception gone) when (gone is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }
    }

    /// <summary>Each of these processes as ps lists it, its state (R running, S sleeping, T stopped, Z ended unreaped), how
    /// long it has run and the processor time it took among the rest, for a failure to say where work stood; on Windows,
    /// which has no ps, each as <see cref="Describe(int)"/> names it.</summary>
    public static IEnumerable<string> States(IReadOnlyList<int> ids)
    {
        if (OperatingSystem.IsWindows())
        {
            return ids.Select(Describe);
        }
        Dictionary<int, string> listed = ById(Ps("-A", "-o", "pid=,ppid=,pgid=,stat=,etime=,time=,command="));
        return ids.Select(id => listed.GetValueOrDefault(id) ?? $"{id} (gone)");
    }

    /// <summary>The C# compiler servers running now (VBCSCompiler), which every build of the machine's user and SDK shares.</summary>
    public static IReadOnlyList<int> CompilerServers()
    {
        if (OperatingSystem.IsWindows())
        {
            System.Diagnostics.Process[] servers = System.Diagnostics.Process.GetProcessesByName("VBCSCompiler");
            int[] ids = [.. servers.Select(server => server.Id)];
            foreach (System.Diagnostics.Process server in servers)
            {
                server.Dispose();
            }
            return ids;
        }
        return [.. ById(Ps("-A", "-o", "pid=,command=")).Where(each => each.Value.Contains("VBCSCompiler", StringComparison.Ordinal)).Select(each => each.Key)];
    }

    /// <summary>A process as a failure names it: its id and its command line (its name where the system gives none), as
    /// Core reads them.</summary>
    public static string Describe(int id) => Passenger.Core.DotnetProcesses.Describe(id) is { } process
        ? $"{id} {(process.CommandLine.Length > 0 ? process.CommandLine : process.Name)}"
        : $"{id} (gone)";

    /// <summary>Each process now by id, as ps lists it on macOS and Linux: its id, parent, nice value and command line, for a
    /// failure to say what ran and at what priority. Empty on Windows, which has no ps.</summary>
    public static IReadOnlyDictionary<int, string> Listed() =>
        OperatingSystem.IsWindows() ? new Dictionary<int, string>() : ById(Ps("-A", "-o", "pid=,ppid=,nice=,command="));

    /// <summary>Each MSBuild worker node now by id, with the MSBuild variables of its environment (its handshake's salt among
    /// them): ps shows a process's environment to its user on macOS, /proc on Linux. Empty on Windows.</summary>
    public static IReadOnlyDictionary<int, string> MSBuildNodes()
    {
        Dictionary<int, string> nodes = [];
        if (OperatingSystem.IsWindows())
        {
            return nodes;
        }
        foreach ((int id, string line) in ById(Ps(OperatingSystem.IsMacOS() ? ["-A", "-E", "-o", "pid=,command="] : ["-A", "-o", "pid=,command="])))
        {
            if (line.Contains("/nodemode:1", StringComparison.Ordinal))
            {
                nodes[id] = string.Join(' ', MSBuildVariable().Matches(OperatingSystem.IsMacOS() ? line : Environ(id)).Select(m => m.Value));
            }
        }
        return nodes;

        static string Environ(int id)
        {
            try
            {
                return File.ReadAllText($"/proc/{id}/environ").Replace('\0', ' ');
            }
            catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }
    }

    /// <summary>The MSBuild worker nodes and servers, and the compiler and Razor servers their builds started, running now
    /// under a handshake salt that names <paramref name="salt"/> (a Passenger's, passenger-ID: a person's salt before it, a
    /// language server's after), by id, each with its command line and salt. Each takes its environment from what started it.</summary>
    public static IReadOnlyDictionary<int, string> SaltedBuilds(string salt)
    {
        Dictionary<int, string> found = [];
        foreach ((int id, string command, string environment) in BuildProcesses())
        {
            System.Text.RegularExpressions.Match given = SaltVariable().Match(environment);
            if (given.Success && Names(given.Groups[1].Value, salt))
            {
                found[id] = $"{command.Trim()} (salt {given.Groups[1].Value})";
            }
        }
        return found;

        static bool Names(string given, string salt)
        {
            for (int at = given.IndexOf(salt, StringComparison.Ordinal); at >= 0; at = given.IndexOf(salt, at + 1, StringComparison.Ordinal))
            {
                if (at + salt.Length == given.Length || given[at + salt.Length] == '-')
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>Each MSBuild node or server, compiler server or Razor server now, with its command line and environment:
    /// ps shows a process's environment to its user on macOS, /proc on Linux, and on Windows its parameters in its memory.</summary>
    private static List<(int Id, string Command, string Environment)> BuildProcesses()
    {
        List<(int, string, string)> found = [];
        if (OperatingSystem.IsWindows())
        {
            foreach (System.Diagnostics.Process process in ((string[])["dotnet", "MSBuild", "VBCSCompiler"]).SelectMany(System.Diagnostics.Process.GetProcessesByName))
            {
                using (process)
                {
                    try
                    {
                        if (WindowsParameters(process) is ({ } commandLine, { } environment) && IsBuild(commandLine))
                        {
                            found.Add((process.Id, commandLine, environment.Replace('\0', ' ')));
                        }
                    }
                    catch (Exception gone) when (gone is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        // It ended as it was read.
                    }
                }
            }
            return found;
        }
        foreach ((int id, string line) in ById(Ps(OperatingSystem.IsMacOS() ? ["-A", "-E", "-o", "pid=,command="] : ["-A", "-o", "pid=,command="])))
        {
            if (IsBuild(line))
            {
                found.Add((id, line, OperatingSystem.IsMacOS() ? line : ProcEnvironment(id)));
            }
        }
        return found;

        static bool IsBuild(string command) => command.Contains("/nodemode:", StringComparison.Ordinal) || command.Contains("VBCSCompiler", StringComparison.Ordinal)
            || command.Contains("rzc.dll", StringComparison.Ordinal);
    }

    /// <summary>A process's environment on Linux, its variables apart by spaces; empty once it has gone.</summary>
    private static string ProcEnvironment(int id)
    {
        try
        {
            return File.ReadAllText($"/proc/{id}/environ").Replace('\0', ' ');
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\bMSBUILDNODEHANDSHAKESALT=(\S*)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex SaltVariable();

    /// <summary>Each MSBuild worker node now by id on Windows, with its handshake's salt, read with its command line from
    /// its process's parameters in its memory, as no tool there shows another process's environment. Empty elsewhere.</summary>
    public static IReadOnlyDictionary<int, string> WindowsMSBuildNodes()
    {
        Dictionary<int, string> nodes = [];
        if (!OperatingSystem.IsWindows())
        {
            return nodes;
        }
        foreach (System.Diagnostics.Process process in System.Diagnostics.Process.GetProcessesByName("dotnet"))
        {
            using (process)
            {
                try
                {
                    if (WindowsParameters(process) is ({ } commandLine, { } environment) && commandLine.Contains("/nodemode:1", StringComparison.Ordinal))
                    {
                        nodes[process.Id] = environment.Split('\0').FirstOrDefault(v => v.StartsWith("MSBUILDNODEHANDSHAKESALT=", StringComparison.OrdinalIgnoreCase))?["MSBUILDNODEHANDSHAKESALT=".Length..] ?? string.Empty;
                    }
                }
                catch (Exception gone) when (gone is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // It ended as it was read.
                }
            }
        }
        return nodes;
    }

    /// <summary>The folder a process works in on Windows, which Windows lets nobody delete while it does, read from its
    /// parameters in its memory (CurrentDirectory at 0x38), a 32-bit program's from its own 32-bit ones (at 0x24, as adb's
    /// is); null elsewhere, or where its memory does not read.</summary>
    public static string? WindowsWorkingFolder(int id)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        try
        {
            using System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById(id);
            IntPtr handle = process.Handle;
            long[] wow64 = new long[1];
            if (NtQueryInformationProcess(handle, 26, wow64, sizeof(long), out _) == 0 && wow64[0] != 0)
            {
                return ReadMemory(handle, wow64[0] + 0x10, 4) is { } at32 && ReadMemory(handle, BitConverter.ToUInt32(at32) + 0x24, 8) is { } folder32
                    && ReadMemory(handle, BitConverter.ToUInt32(folder32, 4), BitConverter.ToUInt16(folder32, 0)) is { } name32 ? System.Text.Encoding.Unicode.GetString(name32) : null;
            }
            long[] basic = new long[6];
            if (NtQueryInformationProcess(handle, 0, basic, basic.Length * sizeof(long), out _) != 0 || ReadMemory(handle, basic[1] + 0x20, 8) is not { } at
                || ReadMemory(handle, BitConverter.ToInt64(at) + 0x38, 16) is not { } folder)
            {
                return null;
            }
            return ReadMemory(handle, BitConverter.ToInt64(folder, 8), BitConverter.ToUInt16(folder, 0)) is { } name ? System.Text.Encoding.Unicode.GetString(name) : null;
        }
        catch (Exception unread) when (unread is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Gone, or not the user's to read.
            return null;
        }
    }

    /// <summary>A 64-bit process's command line and environment block, from its PEB's RTL_USER_PROCESS_PARAMETERS
    /// (CommandLine at 0x70, Environment at 0x80, EnvironmentSize at 0x3F0), or nulls where its memory does not read.</summary>
    private static (string? CommandLine, string? Environment) WindowsParameters(System.Diagnostics.Process process)
    {
        IntPtr handle = process.Handle;
        long[] basic = new long[6];
        if (NtQueryInformationProcess(handle, 0, basic, basic.Length * sizeof(long), out _) != 0
            || ReadMemory(handle, basic[1] + 0x20, 8) is not { } at)
        {
            return (null, null);
        }
        long parameters = BitConverter.ToInt64(at);
        if (ReadMemory(handle, parameters + 0x70, 16) is not { } line || ReadMemory(handle, parameters + 0x80, 8) is not { } environment
            || ReadMemory(handle, parameters + 0x3F0, 8) is not { } size)
        {
            return (null, null);
        }
        byte[]? command = ReadMemory(handle, BitConverter.ToInt64(line, 8), BitConverter.ToUInt16(line, 0));
        byte[]? block = ReadMemory(handle, BitConverter.ToInt64(environment), (int)Math.Min(BitConverter.ToInt64(size), 1 << 20));
        return (command is null ? null : System.Text.Encoding.Unicode.GetString(command), block is null ? null : System.Text.Encoding.Unicode.GetString(block));
    }

    private static byte[]? ReadMemory(IntPtr process, long address, int length)
    {
        byte[] read = new byte[length];
        return ReadProcessMemory(process, new IntPtr(address), read, new IntPtr(length), out IntPtr got) && got.ToInt64() == length ? read : null;
    }

    [System.Runtime.InteropServices.DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int informationClass, long[] information, int length, out int returned);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr read);

    /// <summary>The worker nodes MSBuild counts now as a build ends, and the most it keeps for the next build, one and a half
    /// a processor: the MSBuild executable's (those of MSBuild's server, which a terminal's dotnet build uses), not the
    /// .NET host's that a build Passenger starts runs in. While it counts more, a build ending keeps none of its nodes.
    /// None counted on Windows, which has no ps.</summary>
    public static (int Counted, int Most) MSBuildNodesCounted()
    {
        int counted = Listed().Values.Count(line => line.Split(' ', 5, StringSplitOptions.RemoveEmptyEntries) is [_, _, _, string program, string rest]
            && program.EndsWith("/MSBuild", StringComparison.Ordinal) && rest.Contains("/nodemode:1", StringComparison.Ordinal));
        return (counted, Math.Max(1, Environment.ProcessorCount * 3 / 2));
    }

    /// <summary>Waits, before a build whose nodes are to stay for the next, until MSBuild would keep them: while it counts
    /// more nodes than it keeps (<see cref="MSBuildNodesCounted"/>), for other builds' to end. One that stays over skips
    /// the test, saying why: no build could leave a node to see.</summary>
    public static async Task UntilMSBuildKeepsNodesAsync()
    {
        (int counted, int most) = (0, 0);
        await Waiting.UntilAsync(() => ((counted, most) = MSBuildNodesCounted()).counted <= most, TimeSpan.FromMinutes(2), every: TimeSpan.FromMilliseconds(500));
        Assert.SkipWhen(counted > most,
            $"MSBuild keeps no node for the next build while it counts more than {most} nodes (the MSBuild executable's, which its server starts), and {counted} still ran after two minutes");
    }

    /// <summary>The lines ps lists for these arguments, each trimmed (macOS and Linux).</summary>
    public static string[] Ps(params string[] arguments)
    {
        using System.Diagnostics.Process ps = System.Diagnostics.Process.Start(new ProcessStartInfo("ps", arguments) { RedirectStandardOutput = true })!;
        string text = ps.StandardOutput.ReadToEnd();
        ps.WaitForExit();
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static Dictionary<int, string> ById(IEnumerable<string> lines)
    {
        Dictionary<int, string> found = [];
        foreach (string line in lines)
        {
            if (line.Split(' ', 2) is [string first, _] && int.TryParse(first, out int id))
            {
                found[id] = line;
            }
        }
        return found;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\bMSBUILD[A-Z_]*=\S*")]
    private static partial System.Text.RegularExpressions.Regex MSBuildVariable();

    /// <summary>Each process and its parent: ps's columns on macOS and Linux, Win32_Process's on Windows, which has no ps.</summary>
    private static IEnumerable<(int Child, int Parent)> ParentsOfAll()
    {
        string[] lines;
        if (OperatingSystem.IsWindows())
        {
            System.Diagnostics.ProcessStartInfo list = new("powershell", ["-NoProfile", "-Command", "Get-CimInstance Win32_Process | ForEach-Object { \"$($_.ProcessId) $($_.ParentProcessId)\" }"])
            {
                RedirectStandardOutput = true,
            };
            using System.Diagnostics.Process listing = System.Diagnostics.Process.Start(list)!;
            lines = listing.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            listing.WaitForExit();
        }
        else
        {
            lines = Ps("-A", "-o", "pid=,ppid=");
        }
        foreach (string line in lines)
        {
            string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 2 && int.TryParse(words[0], out int child) && int.TryParse(words[1], out int parent))
            {
                yield return (child, parent);
            }
        }
    }

    /// <summary>The id in a file, or 0 before there is one. Read sharing writes, as on Windows a reader that shares none
    /// refuses the program writing it again meanwhile, which then ends on its own write.</summary>
    public static int ReadId(string file)
    {
        try
        {
            return int.TryParse(Ui.Shared(file).Trim(), out int id) ? id : 0;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    public static bool IsRunning(int id) => id > 0 && DotnetProcesses.Runs(id);

    /// <summary>Whether a process has gone within a few seconds, the time a killed one may take to leave the list, or within
    /// the time given.</summary>
    public static bool Gone(int id, TimeSpan? within = null) =>
        Waiting.Until(() => !IsRunning(id), within ?? TimeSpan.FromSeconds(15), every: TimeSpan.FromMilliseconds(100));
}

/// <summary>A process as a test came to know it for its own (one it started, one whose id a program it ran wrote as it ran,
/// one a session of the IDE's names while it runs): its id and when it began. Once it has ended the system may give its id to
/// any program, which begins later, so it is ended, stopped or signalled only while it is still the process the test knew:
/// every end of a process found by its id goes through here (BannedSymbols.txt). Nothing for an id of 0, or one none had.</summary>
public readonly struct OwnProcess
{
    /// <summary>When it began, as <see cref="BeganNow"/> reads it; 0 for none.</summary>
    private readonly long began;

    private OwnProcess(int id, long began)
    {
        Id = id;
        this.began = began;
    }

    public int Id { get; }

    /// <summary>The process with this id now, which the test knows for its own at this moment.</summary>
    public static OwnProcess Of(int id) => id > 0 ? new(id, BeganNow(id)) : default;

    /// <summary>A process the test holds, as it began.</summary>
    public static OwnProcess Of(Process process)
    {
        try
        {
            return DotnetProcesses.Runs(process) ? Of(process.Id) : default;
        }
        catch (InvalidOperationException)
        {
            // No process was ever associated with it.
            return default;
        }
    }

    /// <summary>Ends it and what it started, their runtime files taken, or it alone as a crash ends it, while it is still the
    /// process the test knew, passing over one that has ended; <paramref name="waited"/>, once it has gone (what it started
    /// is not waited for).</summary>
    public void Kill(bool alone = false, bool waited = false)
    {
        if (OperatingSystem.IsWindows())
        {
            using Process? held = Held();
            if (held is not null)
            {
                End(held, alone);
                if (waited)
                {
                    held.WaitForExit();
                }
            }
            return;
        }
        if (!Runs())
        {
            return;
        }
        if (alone)
        {
            Libc.Signal(Id, SigKill);
        }
        else
        {
            RuntimeFiles[] files = LeftRuntimeFiles.Of(Id);
            try
            {
                using Process found = Process.GetProcessById(Id);
                End(found, alone: false);
            }
            catch (ArgumentException)
            {
                // Gone meanwhile.
            }
            LeftRuntimeFiles.TakeOnceGone(files);
        }
        if (waited)
        {
            OwnProcess ended = this;
            Waiting.Until(() => !ended.Runs(), TimeSpan.FromMinutes(1), every: TimeSpan.FromMilliseconds(50));
        }
    }

    /// <summary>Stops it where it stands, answering nothing, as a deadlocked one would: SIGSTOP on macOS and Linux, and on
    /// Windows every thread suspended (NtSuspendProcess), which a kill ends as surely. Signalled, not by running kill: on
    /// macOS a child ending while another is stopped sets .NET reaping in a spin that holds Process's lock.</summary>
    public void Suspend(string what)
    {
        if (OperatingSystem.IsWindows())
        {
            Process? held = Held();
            Assert.True(held is not null, $"{what} (process {Id}) had ended before it could be suspended");
            using Process process = held;
            int status = NtSuspendProcess(process.Handle);
            Assert.True(status == 0, $"{what} could not be suspended (NTSTATUS 0x{status:X8})");
            return;
        }
        Assert.True(Runs(), $"{what} (process {Id}) had ended before it could be stopped");
        Assert.True(Libc.Signal(Id, OperatingSystem.IsMacOS() ? 17 : 19) == 0, $"{what} could not be stopped (errno {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()})");
    }

    /// <summary>Lets it run on from where <see cref="Suspend"/> stopped it: SIGCONT on macOS and Linux, and on Windows every
    /// thread resumed (NtResumeProcess).</summary>
    public void Resume(string what)
    {
        if (OperatingSystem.IsWindows())
        {
            Process? held = Held();
            Assert.True(held is not null, $"{what} (process {Id}) had ended before it could be resumed");
            using Process process = held;
            int status = NtResumeProcess(process.Handle);
            Assert.True(status == 0, $"{what} could not be resumed (NTSTATUS 0x{status:X8})");
            return;
        }
        Assert.True(Runs(), $"{what} (process {Id}) had ended before it could be let run on");
        Assert.True(Libc.Signal(Id, OperatingSystem.IsMacOS() ? 19 : 18) == 0, $"{what} could not be let run on (errno {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()})");
    }

    /// <summary>Asks it to end (SIGTERM), as the system asks a program, while it is still the process the test knew: on
    /// macOS and Linux, which have the signal. One that ends meanwhile is as good.</summary>
    public void Terminate()
    {
        if (Runs() && Libc.Signal(Id, SigTerm) != 0)
        {
            int error = System.Runtime.InteropServices.Marshal.GetLastPInvokeError();
            Assert.True(error == NoSuchProcess, $"Process {Id} could not be asked to end (errno {error})");
        }
    }

    /// <summary>Whether it still runs as the process the test knew: a process now given its id began later.</summary>
    private bool Runs() => began != 0 && BeganNow(Id) == began;

    /// <summary>Its process on Windows, held by its handle (its id then its own until let go), while it still runs as the
    /// process the test knew; null once it has ended.</summary>
    private Process? Held()
    {
        if (began == 0)
        {
            return null;
        }
        Process? found = null;
        try
        {
            found = Process.GetProcessById(Id);
            _ = found.SafeHandle;
            if (!DotnetProcesses.Runs(found) || found.StartTime.ToUniversalTime().Ticks != began)
            {
                return null;
            }
            Process held = found;
            found = null;
            return held;
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
        finally
        {
            found?.Dispose();
        }
    }

    private static void End(Process process, bool alone)
    {
        try
        {
#pragma warning disable RS0030 // The one end of a process found by its id, once it is shown to be the one the test knew.
            if (alone)
            {
                process.Kill();
            }
            else
            {
                process.Kill(entireProcessTree: true);
            }
#pragma warning restore RS0030
        }
        catch (Exception ending) when (ending is InvalidOperationException or AggregateException or System.ComponentModel.Win32Exception)
        {
            // Ending already: Windows refuses to end a process of the tree that is.
        }
    }

    /// <summary>When the process with this id began, as the system marks it (Windows' creation time in ticks, macOS's start
    /// in microseconds, Linux's in clock ticks from boot); 0 when none runs by it. Read on macOS and Linux without .NET's
    /// Process, whose calls there wait on the lock its reaping holds while a child of the test's process is stopped.</summary>
    private static unsafe long BeganNow(int id)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using Process process = Process.GetProcessById(id);
                return DotnetProcesses.Runs(process) ? process.StartTime.ToUniversalTime().Ticks : 0;
            }
            catch (Exception gone) when (gone is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return 0;
            }
        }
        if (OperatingSystem.IsMacOS())
        {
            byte* info = stackalloc byte[BsdInfoSize];
            return ProcPidInfo(id, ProcPidTbsdInfo, 0, info, BsdInfoSize) == BsdInfoSize && *(uint*)(info + BsdStatusOffset) != ZombieStatus
                ? *(long*)(info + BsdStartOffset) * 1_000_000 + *(long*)(info + BsdStartOffset + 8)
                : 0;
        }
        try
        {
            // The fields after the name, which may hold spaces and parentheses itself: the state is the 3rd, the start the 22nd.
            string stat = File.ReadAllText($"/proc/{id}/stat");
            string[] fields = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
            return fields.Length > 19 && fields[0] is not ("Z" or "X")
                && long.TryParse(fields[19], System.Globalization.CultureInfo.InvariantCulture, out long ticks) ? ticks : 0;
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private const int SigKill = 9;
    private const int SigTerm = 15;

    /// <summary>ESRCH, on macOS and Linux alike.</summary>
    private const int NoSuchProcess = 3;

    // macOS: proc_pidinfo's BSD side (struct proc_bsdinfo), its status and its start's seconds and microseconds.
    private const int ProcPidTbsdInfo = 3;
    private const int BsdInfoSize = 136;
    private const int BsdStatusOffset = 4;
    private const int BsdStartOffset = 120;

    /// <summary>The names of a process's threads on macOS, as proc_pidinfo lists them (PROC_PIDLISTTHREADS, then each's
    /// PROC_PIDTHREADINFO), read without holding the process still as sample does; none elsewhere.</summary>
    public static unsafe string[] ThreadNames(int id)
    {
        const int ListThreads = 6;
        const int ThreadInfo = 5;
        const int InfoSize = 112;
        const int NameOffset = 48;
        const int Most = 512;
        if (!OperatingSystem.IsMacOS())
        {
            return [];
        }
        ulong* threads = stackalloc ulong[Most];
        byte* info = stackalloc byte[InfoSize];
        int count = ProcPidInfo(id, ListThreads, 0, (byte*)threads, Most * sizeof(ulong)) / sizeof(ulong);
        List<string> names = [];
        for (int i = 0; i < count; i++)
        {
            if (ProcPidInfo(id, ThreadInfo, threads[i], info, InfoSize) == InfoSize)
            {
                names.Add(System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)(info + NameOffset)) ?? string.Empty);
            }
        }
        return [.. names];
    }

    /// <summary>The BSD side's status of a process that has ended and waits for its parent (SZOMB).</summary>
    private const uint ZombieStatus = 5;

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "proc_pidinfo")]
    private static extern unsafe int ProcPidInfo(int pid, int flavor, ulong argument, byte* buffer, int size);

    [System.Runtime.InteropServices.DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr process);

    [System.Runtime.InteropServices.DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr process);
}

/// <summary>Where a process's threads wait, as macOS's sample sees them (it may read any of the user's processes): each
/// thread with a frame naming one of the markers, from the first such frame to its last. On CI, where no one can attach
/// a debugger to what hangs, this names the call that never returned. Empty on other systems.</summary>
public static partial class NativeStacks
{
    public static string Describe(string what, int processId, params string[] markers)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return string.Empty;
        }
        string file = Path.Combine(TestRun.Root, $"sample-{Guid.NewGuid():N}.txt");
        try
        {
            using System.Diagnostics.Process sample = new()
            {
                StartInfo = new ProcessStartInfo("/usr/bin/sample", [processId.ToString(System.Globalization.CultureInfo.InvariantCulture), "1", "-file", file])
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                },
            };
            System.Text.StringBuilder said = new();
            sample.Start();
            Task heard = ChildProcesses.Hear(sample, line => Heard(said, line), line => Heard(said, line));
            Passenger.App.IdeErrors.Observe(heard);
            if (!sample.WaitForExit(TimeSpan.FromMinutes(1)))
            {
                ChildProcesses.Kill(sample);
                return $"\n{what}: sample did not finish in a minute";
            }
            // Once it has ended, until the last of what it wrote has been heard.
            Waiting.Until(() => heard.IsCompleted, TimeSpan.FromSeconds(10));
            if (!File.Exists(file))
            {
                lock (said)
                {
                    return $"\n{what}: sample could not look ({said.ToString().Trim()})";
                }
            }
            List<string> threads = [];
            string? thread = null;
            List<string> frames = [];
            foreach (string line in File.ReadLines(file).SkipWhile(l => !l.StartsWith("Call graph:", StringComparison.Ordinal)).Skip(1).TakeWhile(l => l.Trim().Length > 0))
            {
                if (ThreadLine().Match(line) is { Success: true } header)
                {
                    Keep();
                    thread = header.Groups[1].Value.Trim();
                }
                else if (FrameLine().Match(line) is { Success: true } frame)
                {
                    // A C++ frame's parameter list says nothing its name does not.
                    string name = frame.Groups[1].Value;
                    frames.Add($"{(name.IndexOf('(') is > 0 and int open ? name[..open] : name)} ({frame.Groups[2].Value})");
                }
            }
            Keep();
            return threads.Count == 0 ? $"\n{what}: no thread had a frame in {string.Join(" or ", markers)}" : $"\n{what}:\n{string.Join('\n', threads)}";

            void Keep()
            {
                int first = frames.FindIndex(f => markers.Any(m => f.Contains(m, StringComparison.Ordinal)));
                if (thread is not null && first >= 0)
                {
                    threads.Add($"  {thread}\n{string.Join('\n', frames.Skip(first).TakeLast(24).Select(f => $"    {f}"))}");
                }
                frames.Clear();
            }
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return $"\n{what}: sample failed: {error.Message}";
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
        }
    }

    private static void Heard(System.Text.StringBuilder said, string line)
    {
        lock (said)
        {
            said.Append(line).Append(' ');
        }
    }

    // "    881 Thread_57752918   DispatchQueue_1: com.apple.main-thread  (serial)"
    [System.Text.RegularExpressions.GeneratedRegex(@"^\s+\d+\s+(Thread_\d+.*)$")]
    private static partial System.Text.RegularExpressions.Regex ThreadLine();

    // "    +   881 main  (in ReadsInputConsoleApp) + 184  [0x1024fa124]"
    [System.Text.RegularExpressions.GeneratedRegex(@"^[\s+!:|]*\d+\s+(.+?)\s+\(in ([^)]+)\)")]
    private static partial System.Text.RegularExpressions.Regex FrameLine();
}

/// <summary>Where a .NET process's managed threads stand: each thread's top frames, those with none of its own left out.
/// On CI, where no one can attach a debugger to a program that stopped answering, this tells a thread blocked (and where)
/// from one idle while a task waits. Read through ClrMD with the process held still a moment, but on macOS, where only a
/// debugger the system entitles may read another process, as its own runtime samples them for one.</summary>
public static class ManagedStacks
{
    /// <summary>The longest a program's runtime on macOS is given to sample its threads: one past it is stopped, or stuck.</summary>
    private static readonly TimeSpan Sampling = TimeSpan.FromSeconds(15);

    public static string Describe(string what, int processId, int frames = 24)
    {
        if (OperatingSystem.IsMacOS())
        {
            Task<string> sampled = Waiting.Apart(() => SampledAsync(what, processId, frames));
            Passenger.App.IdeErrors.Observe(sampled);
            return Waiting.Until(() => sampled.IsCompleted, Sampling) && sampled.IsCompletedSuccessfully ? sampled.GetAwaiter().GetResult()
                : $"\n{what}: its runtime did not sample its threads within {Durations.Said(Sampling.Scaled())}";
        }
        try
        {
            using Microsoft.Diagnostics.Runtime.DataTarget target = Microsoft.Diagnostics.Runtime.DataTarget.AttachToProcess(processId, suspend: true,
                new Microsoft.Diagnostics.Runtime.DataTargetOptions { FileLocator = NothingFound.Locator });
            if (target.ClrVersions is [])
            {
                return $"\n{what}: no .NET runtime in it";
            }
            using Microsoft.Diagnostics.Runtime.ClrRuntime runtime = Passenger.Profiler.ProgramRuntimes.Open(target.ClrVersions[0]);
            List<string> threads = [];
            foreach (Microsoft.Diagnostics.Runtime.ClrThread thread in runtime.Threads.Where(t => t.IsAlive))
            {
                string[] stack = [.. thread.EnumerateStackTrace().Select(f => f.Method?.Signature ?? (f.FrameName is { } name ? $"[{name}]" : null))
                    .OfType<string>().Take(frames)];
                if (stack.Any(f => !f.StartsWith('[')))
                {
                    threads.Add($"  thread {thread.ManagedThreadId} (system {thread.OSThreadId}){(thread.IsFinalizer ? ", the finalizer" : string.Empty)}\n"
                        + string.Join('\n', stack.Select(f => $"    {f}")));
                }
            }
            return threads.Count == 0 ? $"\n{what}: no thread had a managed frame" : $"\n{what}:\n{string.Join('\n', threads)}";
        }
        catch (Exception failed) when (failed is Microsoft.Diagnostics.Runtime.ClrDiagnosticsException or InvalidOperationException or IOException
            or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return $"\n{what}: its threads could not be read ({failed.GetType().Name}: {failed.Message})";
        }
    }

    /// <summary>The stack each thread of a program stood at most while its runtime sampled them, those running nothing but
    /// the runtime's own (a thread pool's worker, a timer) left out.</summary>
    private static async Task<string> SampledAsync(string what, int processId, int frames)
    {
        string folder = Directory.CreateDirectory(Path.Combine(TestRun.Root, $"stacks-{Guid.NewGuid():N}")).FullName;
        try
        {
            using CancellationTokenSource answering = new(Sampling.Scaled());
            await using Passenger.Profiler.ProfilingSession session = await Passenger.Profiler.ProfilingSession.AttachAsync(processId, "stacks", folder, answering.Token);
            await Waiting.ForAsync(TimeSpan.FromMilliseconds(200), "the program's runtime samples its threads meanwhile", answering.Token);
            Passenger.Profiler.Snapshot taken = await session.StopAsync();
            List<string> threads = [];
            foreach (Passenger.Profiler.CallNode thread in taken.Threads)
            {
                List<string> stack = [];
                for (Passenger.Profiler.CallNode? at = thread.Ordered.FirstOrDefault(); at is not null; at = at.Ordered.FirstOrDefault())
                {
                    stack.Add(at.NameSaid);
                }
                if (stack.Any(f => !f.StartsWith("System.", StringComparison.Ordinal)))
                {
                    threads.Add($"  {thread.Name}\n{string.Join('\n', Enumerable.Reverse(stack).Take(frames).Select(f => $"    {f}"))}");
                }
            }
            return threads.Count == 0 ? $"\n{what}: no thread ran anything but the runtime's own" : $"\n{what}:\n{string.Join('\n', threads)}";
        }
        catch (Exception failed) when (failed is Passenger.Profiler.ProfilingException or OperationCanceledException or TimeoutException or IOException or InvalidDataException)
        {
            return $"\n{what}: its threads could not be sampled ({failed.GetType().Name}: {failed.Message})";
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Finds no file it was not given: nothing is downloaded from a symbol server.</summary>
    private sealed class NothingFound : Microsoft.Diagnostics.Runtime.IFileLocator
    {
        public static readonly NothingFound Locator = new();

        public string? FindPEImage(string fileName, int buildTimeStamp, int imageSize, bool checkProperties) => null;

        public string? FindPEImage(string fileName, Microsoft.Diagnostics.Runtime.SymbolProperties archivedUnder, System.Collections.Immutable.ImmutableArray<byte> buildIdOrUUID,
            System.Runtime.InteropServices.OSPlatform originalPlatform, bool checkProperties) => null;
    }
}

/// <summary>A port of the system's choosing, kept from every other program until a program of the test's own is about to
/// listen there: bound but not listening, so a connection to it is refused as to a port nothing holds. The program waits
/// at a gate file before it binds, which <see cref="LetGo"/> opens just after freeing the port; <see cref="Hold"/> takes
/// the port back for a next run once that program has ended.</summary>
public sealed class HeldPort : IDisposable
{
    private System.Net.Sockets.Socket? held;

    public HeldPort()
    {
        held = Bound(0);
        Port = ((System.Net.IPEndPoint)held.LocalEndPoint!).Port;
    }

    public int Port { get; }

    /// <summary>The environment variable naming the gate file a program of <see cref="WaitsAtGate"/> waits at.</summary>
    public const string GateVariable = "PORT_GATE";

    /// <summary>What a program of <see cref="WaitsAtGate"/> says as it comes to its gate.</summary>
    public const string AtGate = "Waiting at its gate to listen";

    /// <summary>Top-level C# a test's program runs before it listens: it says <see cref="AtGate"/> and waits while the file its
    /// <see cref="GateVariable"/> names is not there, and goes straight on where none is named.</summary>
    public const string WaitsAtGate = $$"""
        if (System.Environment.GetEnvironmentVariable("{{GateVariable}}") is { Length: > 0 } portGate)
        {
            System.Console.WriteLine("{{AtGate}}");
            while (!System.IO.File.Exists(portGate))
            {
                System.Threading.Thread.Sleep(50);
            }
        }

        """;

    /// <summary>The gate file of a test's folder, which <see cref="LetGo"/> opens.</summary>
    public static string GateIn(string folder) => Path.Combine(folder, "gate");

    /// <summary>A program's text with <see cref="WaitsAtGate"/> before its <c>app.Run();</c>.</summary>
    public static string Gated(string program)
    {
        Assert.Contains("app.Run();", program, StringComparison.Ordinal);
        return program.Replace("app.Run();", WaitsAtGate + "app.Run();", StringComparison.Ordinal);
    }

    /// <summary>A launch profile's <c>environmentVariables</c> member, as JSON, naming <paramref name="gate"/> to its program.</summary>
    public static string GateMember(string gate) => $"\"{GateVariable}\": {System.Text.Json.JsonSerializer.Serialize(gate)}";

    /// <summary>Frees the port and opens the gate the program that listens there waits at.</summary>
    public void LetGo(string gate)
    {
        LetGo();
        File.WriteAllText(gate, string.Empty);
    }

    /// <summary>Frees the port for a program that has no gate to wait at, just before it is started.</summary>
    public void LetGo()
    {
        held?.Dispose();
        held = null;
    }

    /// <summary>Closes the gate and takes the port back, the program that listened there having ended.</summary>
    public void Hold(string gate)
    {
        File.Delete(gate);
        held ??= Bound(Port);
    }

    public void Dispose()
    {
        held?.Dispose();
        held = null;
    }

    private static System.Net.Sockets.Socket Bound(int port)
    {
        System.Net.Sockets.Socket socket = new(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
        if (port != 0 && !OperatingSystem.IsWindows())
        {
            // Taken back: a connection the last program there closed may linger on it (TIME_WAIT), which holds no one's port.
            socket.SetSocketOption(System.Net.Sockets.SocketOptionLevel.Socket, System.Net.Sockets.SocketOptionName.ReuseAddress, true);
        }
        socket.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, port));
        return socket;
    }
}

/// <summary>Where a program given port 0 listens, the port of the system's choosing it took as it bound: the last address
/// .NET's host said it listens on ("Now listening on: http://127.0.0.1:52341") in the program's output.</summary>
public static class HeardPorts
{
    /// <summary>The port <paramref name="program"/> last said it listens on, once its <paramref name="output"/> says one.</summary>
    public static int Of(Func<string> output, string program, TimeSpan? limit = null)
    {
        int port = 0;
        Ui.WaitFor(() => (port = Last(output())) > 0, () => $"{program} to say where it listens; its output has:\n{output()}", limit ?? TimeSpan.FromMinutes(2));
        return port;
    }

    /// <summary>The port the output last says its program listens on, or 0 where it says none.</summary>
    public static int Last(string output) =>
        System.Text.RegularExpressions.Regex.Matches(output, @"Now listening on: https?://(?:\[[^\]]+\]|[^\s:/\[]+):(\d+)") is { Count: > 0 } heard
            ? int.Parse(heard[^1].Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture)
            : 0;
}
