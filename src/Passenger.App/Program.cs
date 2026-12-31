using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Styling;
using Velopack;
using Passenger.Core;

namespace Passenger.App;

internal static class Program
{
    /// <summary>When the start began, so a screenshot can say how long its first frame took. Set as <see cref="Start"/>'s
    /// first act, since a static initializer would run only when something first read it.</summary>
    public static long StartedAt { get; private set; }

    /// <summary>What the command line asked to open, for the first window the desktop lifetime makes. The process's, as
    /// its command line is: the windows opened after it open what the person chooses.</summary>
    public static LaunchOptions Options { get; private set; } = LaunchOptions.Empty;

    /// <summary>Velopack's obsolete hook answered, or the start handed to <see cref="Start"/>: Main names nothing outside
    /// this assembly, so the hook's run, which compiles Main whole, loads no library of Passenger's from the install's
    /// current\ folder, which Update.exe renames as soon as the hook's process has ended.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        // Velopack's Update.exe runs the version it is about to replace with this as current\ is renamed: ended first.
        if (Installation.Obsolete(args))
        {
            LeaveStartingFolder();
            return 0;
        }
        return Start(args);
    }

    /// <summary>Passenger's start, from the command line Main was given; kept from inlining, so only a start that comes
    /// this far compiles what it names and loads the libraries those are in.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Start(string[] args)
    {
        StartedAt = Stopwatch.GetTimestamp();
        ChildProcesses.TakeInterruptBack();
        Lsp.RoslynServerFolder.LendCompiler();
        // Windows writes a program of no console in its ANSI code page, which lacks most of Passenger's languages: UTF-8.
        if (OperatingSystem.IsWindows())
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        if (args is [LaunchOptions.VersionFlag])
        {
            Console.WriteLine($"Passenger {Product.Named}");
            return 0;
        }
        // Run by git as an interactive rebase's sequence editor, first, as git's other helpers share its environment.
        if (Passenger.Vcs.RebaseTodo.Write(args) is int written)
        {
            return written;
        }
        // Run by git to ask for a login: the window answers, and nothing of the IDE starts.
        if (Passenger.Vcs.GitAskPass.Answer(args) is int asked)
        {
            return asked;
        }
        // Run by git as its gpg to sign a commit, nothing of the IDE started; synchronously, as Main returns gpg's exit code.
        if (Synchronously.Run(() => Passenger.Vcs.GpgLoopback.RunAsync(args)) is int signed)
        {
            return signed;
        }
        // Run as a packaged Windows app's starter, or by Windows as its debugger: nothing of the IDE starts.
        if (OperatingSystem.IsWindows() && (Run.WindowsPackages.Start() ?? Run.WindowsPackages.Resume(args)) is int packaged)
        {
            return packaged;
        }
        // What the copy's place says, before anything reads the state folder it may be: fatal where a marker is malformed.
        try
        {
            ThisCopy.Read();
        }
        catch (FormatException error)
        {
            Console.Error.WriteLine($"passenger: {SaidAtStart(error)}");
            return 2;
        }
        // Before anything reads the state folder, or leaves the folder a relative PASSENGER_SETTINGS is read from.
        State.StateStore.NameWhole();
        // What the IDE runs of the .NET SDK keeps its temporary files in the state's own folder for this process, named as first asked.
        SdkTemporary.State = () => State.StateStore.DefaultRoot;
        // Before anything of the IDE starts, so a start that fails before its log is set up still leaves why.
        CrashFile.Watch();
        // First, as Velopack asks; an update never installs as a second Passenger starts, which would end the first.
        if (Installation.Installed)
        {
            Installation.Hooked(VelopackApp.Build().SetArgs(args).SetAutoApplyOnStartup(false)).Run();
        }
        LaunchOptions options;
        try
        {
            options = LaunchOptions.Parse(args);
            _ = Updates.ReleaseFeed.Default;
            _ = Web.JsonSchemas.Place;
            _ = Web.DockerHubTags.Named;
            _ = Database.AwsProfiles.StandIn;
            _ = Database.AzureSignIn.StandIn;
            _ = Database.CloudHosts.Localhost;
            _ = OpenVsx.Registry;
            _ = Packages.UnityRegistries.StandIn;
            _ = Mobile.AndroidLicences.Repository;
            _ = SymbolKey.StandIns;
            _ = Discord.DiscordIpc.Default;
            _ = ThemeSource.Repository.Reached;
            _ = ThemeSource.Repository.HistoryAddress;
            _ = Containers.BuildKitChecks.ByDefault;
            _ = SystemMotion.Named;
            _ = SystemLanguages.Named;
            _ = SystemContrast.Named;
            _ = SystemTheme.NamedDark;
            _ = Debugging.BrowserRun.Proxy;
            Mcp.McpProxy.CheckVariable();
            _ = Mcp.McpHost.StartsLanguageServer;
            _ = MainWindow.WatchSaysLater;
            _ = CSharp.CSharpService.SlowLoad;
            _ = CSharp.CSharpService.SolutionWideByDefault;
            _ = Lsp.RoslynServerFolder.ServerFrom;
            _ = Web.WebServerPackages.Named;
            _ = Editors.TypingPauses.Diagnostics;
            _ = History.UnsavedTexts.PauseFor(0);
            _ = Mcp.AgentCall.Every;
            _ = Mcp.WorktreeRoom.Idle;
            _ = Mcp.WorktreeRoom.Resting;
            _ = Mcp.PassengerTools.ServerLimit;
            _ = Run.Devices.DeviceLaunches.EndHold;
            _ = Dap.AdapterEnvironment.EvaluationTimeout;
            _ = Text.TextSearch.Apart;
            _ = Passenger.Profiler.SessionStarts.Limit;
            _ = Languages.TextMate.TextMateHighlighter.LineTime;
            _ = Waits.Scale;
            _ = HelperMemory.Bound;
        }
        catch (FormatException error)
        {
            Console.Error.WriteLine($"passenger: {SaidAtStart(error)}");
            return 2;
        }

        Options = options;
        // A window's start is accepted here, a --language's once its letters are known to be drawn (App).
        if (options is { Mcp: McpMode.None, Headless: false, Screenshot: null, Language: null })
        {
            LetCommandGo();
        }
        if (options.Mcp != McpMode.Attach)
        {
            LeaveStartingFolder();
        }
        // Before anything starts, so nothing started reads it; a relay keeps its own, which the updated app it becomes reads.
        Stream? input = options.Mcp == McpMode.Attach ? null : StandardInput.Take();
        // Before the shell's environment or a look for leftovers: Main's thread waits here for a running Passenger's answer.
        if (LaunchHandOff.HandsOff(options) && Synchronously.Run(() => LaunchHandOff.HandOffAsync(LaunchHandOff.Of(options), CancellationToken.None)))
        {
            input?.Dispose();
            return 0;
        }
        // A screenshot's state is a folder of its own (Apart) unless PASSENGER_SETTINGS names one, fatal where it cannot be made.
        if ((options.Screenshot is null || State.StateStore.Named is not null) && !State.StateStore.Own() && State.StateStore.Named is not null)
        {
            return 2;
        }
        // A window's display may be out of reach on Linux, where Avalonia's X11 platform would end the start on an exception.
        if (ShowsWindow(options) && XDisplay.Lack() is { } lack)
        {
            input?.Dispose();
            SayNotStarted(lack.Said);
            return 2;
        }
        Core.ShellEnvironment.Load();
        if (options.Mcp != McpMode.Attach && options.Screenshot is null)
        {
            // What a crash left goes now, not held: an engine that answers slowly or not at all delays nothing.
            IdeErrors.Observe(Containers.ContainerLabels.LookForLeftovers(Containers.ContainerEngine.Shared, State.StateStore.DefaultRoot));
        }
        switch (options.Mcp)
        {
            case McpMode.Attach:
                return Mcp.McpHost.Attach(options.AttachTo, options.Folder);
            case McpMode.Stdio:
                // Agents alone read its servers: they speak English, as Passenger's own words reach agents.
                Lsp.ServerLocales.AgentsAlone = true;
                return Mcp.McpHost.RunStdio(options, input!);
        }
        if (options.Headless)
        {
            return Mcp.McpHost.RunHeadless(options, input!);
        }
        // A test run's launch that no running Passenger took starts this build headless, never a window on the person's screen.
        if (Mcp.McpProxy.StartsHeadless && options.Screenshot is null)
        {
            return Mcp.McpHost.RunHeadless(options, input!);
        }
        input?.Dispose();
        if (options.Screenshot is { } screenshot)
        {
            return Apart(() => Screenshot.Run(options, screenshot));
        }
        if (OperatingSystem.IsMacOS())
        {
            AppKitLanguage.Follow(options.Language ?? Settings.LanguageSetting.Kept());
        }
        int code = BuildAvaloniaApp()
            .Checked()
            .AfterSetup(builder => ApplyTheme(builder.Instance!, options))
            .StartWithClassicDesktopLifetime(args);
        // What the windows ended (debuggers, Roslyn's servers) has a moment; then an update made ready installs, last of all.
        PassengerApp.End();
        return code;
    }

    /// <summary>Lets the passenger-ide command that waits in a terminal go (<see cref="Launcher.CommandWait"/>). Its output,
    /// which ends with it, is Passenger's no longer: a shell in the Terminal would write there in place of its own.</summary>
    public static void LetCommandGo()
    {
        if (OperatingSystem.IsWindows() && Launcher.CommandWait.LetGo())
        {
            Kernel32.SetStdHandle(Kernel32.StdOutputHandle, 0);
            Kernel32.SetStdHandle(Kernel32.StdErrorHandle, 0);
        }
    }

    /// <summary>Whether the start shows a person its window, as <see cref="Start"/> goes on to decide it: none for an agent
    /// (<c>--mcp</c>, <c>--mcp-attach</c>), a window nobody sees (<c>--headless</c>, a test run's launch) or a screenshot.</summary>
    private static bool ShowsWindow(LaunchOptions options) =>
        options.Mcp == McpMode.None && !options.Headless && options.Screenshot is null && !Mcp.McpProxy.StartsHeadless;

    /// <summary>Works in the person's home folder from here on, the command line's paths read whole: a program started by
    /// its bare name (Avalonia's xdg-open) is looked for in the working folder before the PATH, and the folder Passenger
    /// was started in may be a repository it opens. A relay (--mcp-attach) keeps its own, its agent's folder.</summary>
    private static void LeaveStartingFolder()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
        try
        {
            Environment.CurrentDirectory = home;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // A home that is gone or unnamed: the root of the system's disk, which only the system writes.
            Environment.CurrentDirectory = Path.GetPathRoot(Environment.SystemDirectory) is { Length: > 0 } root ? root : "/";
        }
    }

    /// <summary>A screenshot keeps nothing of the person's: unless PASSENGER_SETTINGS names a folder, its state and logs
    /// (Roslyn's server's among them) go to a temporary one, a portable copy's too, removed when it ends with the state's
    /// own folders in the user's temporary folder (<see cref="UserTemporary.LetGoOf"/>), and by the watchdog once it and
    /// its children have gone, however it ended and whatever wrote there last; its terminal's shell never reads or writes
    /// the person's history or startup files.</summary>
    private static int Apart(Func<int> run)
    {
        string? scratch = null;
        if (State.StateStore.Named is not { } root)
        {
            scratch = Directory.CreateTempSubdirectory("passenger-screenshot-").FullName;
            ChildProcesses.AtIdeEnd(nameof(Apart), $"rm -rf -- {Terminal.ShellWords.Quoted(scratch, ShellKind.Posix)}");
            root = scratch;
            Environment.SetEnvironmentVariable(State.StateStore.Variable, scratch);
        }
        // sh takes HISTFILE as given, and zsh takes its startup files, and from them its history, from ZDOTDIR.
        Environment.SetEnvironmentVariable("HISTFILE", Path.Combine(root, "history"));
        Environment.SetEnvironmentVariable("ZDOTDIR", Directory.CreateDirectory(Path.Combine(root, "zsh")).FullName);
        try
        {
            return run();
        }
        finally
        {
            if (scratch is not null)
            {
                // The log is written off a queue: what it still holds would make the folder again after it went.
                IdeLog.Flush();
                UserTemporary.LetGoOf([scratch, CSharp.CSharpService.ServerCache]);
                try
                {
                    Directory.Delete(scratch, recursive: true);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // A log the language server still holds open on Windows: the system's temporary folder is cleared in time.
                }
            }
        }
    }

    /// <summary>Ends Passenger as a malformed flag does, exit code 2 and why on standard error, where the command line's
    /// <c>--run</c> or <c>--debug</c> could not start in the window it opened (<see cref="MainWindow.StartedRun"/>).</summary>
    public static async Task EndUnlessStartedAsync(MainWindow window, Action<int> end)
    {
        if (await window.StartedRun is { } refused)
        {
            SayNotStarted(refused);
            end(2);
        }
    }

    /// <summary>Why the start was refused, said on standard error before any window in the terminal's language
    /// (<see cref="TerminalLanguage"/>): a worded failure in its words, any other as written.</summary>
    private static string SaidAtStart(FormatException refused) => SystemFailures.Of(refused).In(TerminalLanguage());

    /// <summary>The language Passenger's words on standard error are said in, as a program on a command line speaks: the
    /// command line's <c>--language</c> once it is read, where an installed face draws it, else the system's.</summary>
    private static UiLanguage TerminalLanguage()
    {
        if (Options.Language is { } asked && ScriptFonts.Lacking(asked) is null)
        {
            return asked;
        }
        try
        {
            return Settings.LanguageSetting.InForce(null);
        }
        catch (FormatException)
        {
            // The variable standing in for the system's languages is what was refused.
            return UiLanguage.English;
        }
    }

    /// <summary>Says why what the command line asked to start did not, a configuration or Passenger's own window: in the log
    /// in English, on standard error in the terminal's language.</summary>
    public static void SayNotStarted(Words why)
    {
        IdeErrors.Write($"Launch: {why.English}");
        Console.Error.WriteLine($"passenger: {why.In(TerminalLanguage())}");
    }

    /// <summary>Whether the command line is refused once Avalonia is set up, before any window, as a malformed flag is,
    /// why said on standard error: a <c>--language</c> no installed face draws, which only Avalonia's fonts can tell.</summary>
    internal static bool Refused(LaunchOptions launch)
    {
        if (launch.Language is not { } asked || ScriptFonts.Lacking(asked) is not { } why)
        {
            return false;
        }
        Console.Error.WriteLine($"passenger: {CommandLineWords.LanguageUndrawn(Words.Verbatim(asked.Tag), why).In(TerminalLanguage())}");
        return true;
    }

    /// <summary>The theme, its dark or light, the code's colours and the language the command line names, over those in
    /// force; a language no installed face draws never, which <see cref="Refused"/> refuses.</summary>
    public static void ApplyTheme(Application app, LaunchOptions options)
    {
        Wear(app, options.Theme, options.Look, options.Scheme);
        if (options.Language is { } language && ScriptFonts.Lacking(language) is null)
        {
            UiLanguage.Put(language);
        }
    }

    /// <summary>Dark or light, a theme and the code's colours put in force over those in force, as Settings' Appearance puts
    /// them, each where it is named: the command line's at a start, a screenshot's step in the window as it stands.</summary>
    public static void Wear(Application app, ThemeChoice? theme, NamedTheme? look, NamedTheme? scheme)
    {
        ApplyTheme(app, theme);
        if (look is not null || scheme is not null)
        {
            Themes.Apply(app, look is { } named ? named.Theme : Themes.Look, scheme is { } colours ? colours.Theme : Themes.Scheme);
        }
    }

    public static void ApplyTheme(Application app, ThemeChoice? theme)
    {
        if (theme is { } choice)
        {
            Themes.UseVariant(app, choice switch
            {
                ThemeChoice.Dark => ThemeVariant.Dark,
                ThemeChoice.Light => ThemeVariant.Light,
                _ => ThemeVariant.Default,
            });
        }
    }

    /// <summary>Avalonia on the headless platform (<see cref="HeadlessPlatform"/>), the command line's theme over the one in
    /// force, for a Passenger nobody sees (<c>--mcp</c>, <c>--headless</c>, a screenshot), the process first taken as
    /// headless (<see cref="PassengerApp.RunsHeadless"/>) where it was not already; false where its command line was
    /// refused once set up (<see cref="Refused"/>), which ends it with exit code 2.</summary>
    internal static bool SetUpHeadless(LaunchOptions launch)
    {
        PassengerApp.RunsHeadless();
        AppBuilder.Configure<App>()
            .UseHeadlessPlatform()
            .Checked()
            .AfterSetup(builder => ApplyTheme(builder.Instance!, launch))
            .SetupWithoutStarting();
        return !Refused(launch);
    }

    /// <summary>The XAML previewer calls this by name, so it stays public and parameterless. Avalonia's log goes to the
    /// IDE's own (<see cref="IdeErrors"/>), which the app installs.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseDesktopPlatform();
}
