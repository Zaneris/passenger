using Avalonia.Controls;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The machine's .NET as the window finds it, read off the UI thread as the window opens and comes in front: what
/// it or the folder lacks (<see cref="DotnetWant"/>) named in the banner over the window's middle, on the Welcome screen
/// and a folder alike; Passenger installs no SDK. One that comes is taken up at once, the folder's projects evaluated with
/// it; Add .NET to the Shell's PATH puts an installation no PATH names on the PATH of shells started outside Passenger,
/// which no agent does, nor its input into the window (<see cref="RefusedToAgentsInput"/>).</summary>
public partial class MainWindow
{
    /// <summary>The machine's .NET as last read, null before the first read lands.</summary>
    private DotnetMachine? machine;

    /// <summary>What would put the installation found on the shell's PATH, read with it; null where it is there already.</summary>
    private ShellPath? shellPath;

    /// <summary>The .NET found first, read with it, which the folder's projects may take another than.</summary>
    private DotnetFound? firstDotnet;

    /// <summary>Lines an earlier Passenger wrote in a startup file that stand in the way of another .NET, read with it; null for none.</summary>
    private EarlierLines? earlierLines;

    /// <summary>The folder with no .NET in it that the person's DOTNET_ROOT names, read with it; null for none.</summary>
    private string? rootGone;

    private Button? linesLink;

    private Button? systemsOwnLink;
    private Button? globalJsonLink;
    private Button? pathLink;
    private Button? hideLink;
    private Button? logLink;

    /// <summary>What the log says as the folder takes an SDK that came to rest where its global.json's paths look.</summary>
    public const string SdkSettledLog = "The folder's projects take the .NET SDK that came to rest where its global.json's paths look";

    /// <summary>How long the files where a global.json's paths look stay as they are before the folder takes what they hold:
    /// an unpacking writes its archive's files with no pause as long, and a half-written SDK loads no project.</summary>
    private static readonly TimeSpan SdkSettles = TimeSpan.FromSeconds(3);

    /// <summary>The longest an unpacking that never pauses puts that off; what it writes later is heard again while a project
    /// fails to load with what was taken (<see cref="Passenger.App.Workspace.ProjectModels.SdkPlaceChanged"/>).</summary>
    private static readonly TimeSpan SdkSettlesLongest = TimeSpan.FromMinutes(1);

    /// <summary>The folder taking an SDK once what came where its global.json's paths look has come to rest.</summary>
    private Debounce? sdkSettling;

    /// <summary>What .NET the machine or the folder open lacks, as the banner says it.</summary>
    public DotnetWant DotnetWant { get; private set; } = DotnetWant.Nothing;

    /// <summary>The folder's SDK as <see cref="DotnetWant"/> was read with: a round of evaluations finds it as it begins.</summary>
    private (MissingSdk? Missing, string? Version, GlobalJsonSdk? Asked) dotnetAsked;

    private (MissingSdk? Missing, string? Version, GlobalJsonSdk? Asked) DotnetAskedNow => (session.Models.MissingSdk, session.Models.SdkVersion, session.Models.SdkAsked);

    /// <summary>The last installation sought for the folder's projects whose SDK builds the .NET they target, where the one
    /// they took builds none of it (<see cref="SeeksBuilder"/>); null while none was since the folder opened.</summary>
    private BuilderSought? builderSought;

    /// <summary>What the banner over the window says of .NET, null while it says nothing.</summary>
    public string? DotnetSaid => DotnetBanner.Said;

    private void AddDotnet()
    {
        sdkSettling = new Debounce(SdkSettles, TakeSettledSdkAsync, longest: SdkSettlesLongest);
        actions!.Add(new IdeAction(AppActions.AddDotnetToPath, ActionTitles.AddDotnetToPath, ActionGroups.Ide, _ => IdeErrors.Observe(AddDotnetToPathAsync()))
        {
            WhyNot = context => AskedByAgent(context) ? Refusals.AgentChangesPath
                : machine?.Found is not { } found ? Refusals.DotnetNotFound
                : shellPath is null ? firstDotnet is { Place: not DotnetPlace.Installed } named && found.Place == DotnetPlace.Installed
                    ? Refusals.ShellNamesAnother(PathNames.Shown(named.Root, null)) : Refusals.OnPathAlready(found.Root)
                : null,
            Menus = [new MenuPlace("Tools", 1, 0)],
            Words = ["dotnet", RuntimeVariables.Root],
            Works = AppActions.AddDotnetToPath,
        });
        actions.Add(new IdeAction(AppActions.TakeOutDotnetLines, ActionTitles.TakeOutDotnetLines, ActionGroups.Ide, _ => IdeErrors.Observe(TakeOutLinesAsync()))
        {
            WhyNot = context => AskedByAgent(context) ? Refusals.AgentTakesOutLines : earlierLines is null ? Refusals.NoEarlierLines : null,
            Menus = [new MenuPlace("Tools", 1, 1)],
            Words = ["dotnet", RuntimeVariables.Root, "PATH"],
            Works = AppActions.TakeOutDotnetLines,
        });
        actions.Add(new IdeAction(AppActions.DotnetInUse, ActionTitles.DotnetInUse, ActionGroups.Ide, _ => status.Say(DotnetUsed()!, null))
        {
            WhyNot = _ => DotnetUsed() is null ? WithoutSdk() ?? Refusals.DotnetNotFound : null,
            Menus = [new MenuPlace("Tools", 1, 2)],
            Words = ["dotnet", RuntimeVariables.Root, "PATH", "SDK"],
        });
        systemsOwnLink = DotnetBanner.Link(OperatingSystem.IsMacOS() ? MachineWords.DownloadForAppleSilicon : MachineWords.DownloadForArm64, () => SystemsOwnPlace.Go());
        globalJsonLink = DotnetBanner.Link(MachineWords.OpenGlobalJson, OpenGlobalJson);
        pathLink = DotnetBanner.Link(actions[AppActions.AddDotnetToPath]!.Title, () => Request(AppActions.AddDotnetToPath));
        logLink = DotnetBanner.Link(ActionTitles.ShowLog(FileManager.Name), ShowLog);
        linesLink = DotnetBanner.Link(ActionTitles.TakeOutDotnetLines, () => Request(AppActions.TakeOutDotnetLines));
        hideLink = HideLink(DotnetBanner, () => linesLink.IsVisible ? LinesKey(earlierLines!) : DotnetWant.Lack != DotnetLack.OffPath && rootGone is { } gone ? RootGoneKey(gone) : machine?.Found is { } found ? OffPathKey(found) : null, ShowDotnet);
        Activated += (_, _) => ReadDotnet();
        // A C# file of no project shown or left changes what the banner says of it.
        Editors.ActiveChanged += (_, _) =>
        {
            if (machine is not null)
            {
                ShowDotnet();
            }
        };
        ReadDotnet();
    }

    /// <summary>What the off-PATH word of an installation is hidden by: the installation, as Hide on it hides it for.</summary>
    private static string OffPathKey(DotnetFound found) => HiddenBanner.Key(HiddenBanner.Dotnet, found.Root);

    /// <summary>What the word of old lines in a startup file is hidden by: the file and the installation they name.</summary>
    private static string LinesKey(EarlierLines lines) => HiddenBanner.Key(HiddenBanner.Dotnet, $"{lines.File}\n{lines.Root}");

    private static string RootGoneKey(string root) => HiddenBanner.Key(HiddenBanner.Dotnet, $"{RuntimeVariables.Root}\n{root}");

    /// <summary>Whether the person hid the off-PATH word of the installation found, here or, kept, in any window.</summary>
    private bool OffPathHidden => machine?.Found is { } found && BannerHidden(OffPathKey(found));

    /// <summary>The newest read of the machine's .NET, whose answer stands.</summary>
    private Task<bool>? readingDotnet;

    private int dotnetReads;

    /// <summary>Reads the machine's .NET again off the UI thread, then shows what it lacks, unless a read is under way.</summary>
    private void ReadDotnet()
    {
        if (readingDotnet is { IsCompleted: false })
        {
            return;
        }
        IdeErrors.Observe(ReadDotnetAsync());
    }

    /// <summary>A read begun now, whose answer passes over any begun before it: whether an SDK came where there was none,
    /// which it has taken up (<see cref="DotnetCame"/>); one the folder's own taking of an SDK begins (<paramref name="taking"/>)
    /// takes it up no more.</summary>
    private Task<bool> ReadDotnetAsync(bool taking = false) => readingDotnet = ReadingDotnetAsync(++dotnetReads, taking);

    private async Task<bool> ReadingDotnetAsync(int mine, bool taking)
    {
        string? folder = Folder;
        (DotnetMachine read, ShellPath? change, DotnetFound? foundFirst, EarlierLines? earlier, string? gone, bool answered) = await BackgroundWork.Run(() =>
        {
            DotnetFound? first = Dotnet.Find();
            // One no PATH names is taken by what Passenger starts as one on the PATH would be.
            if (first is { Place: DotnetPlace.Installed } off)
            {
                Dotnet.Use(off.Root);
            }
            // The folder's projects may take another, which its global.json asks for and the first lacks.
            DotnetMachine found = DotnetMachine.Read(folder);
            // Only a shell that names none is offered one: the folder's own may be another than the shell's.
            return (found, first is { Place: DotnetPlace.Installed } unnamed ? ShellPath.For(unnamed.Root) : null, first, ShellPath.InTheWay(), Dotnet.RootGone(),
                folder is null || RemoteVolume.Of(folder)?.Answers() != false);
        });
        if (mine != dotnetReads)
        {
            // A read begun since saw the disk later: its answer is the one that stands.
            return await readingDotnet!;
        }
        if (!answered)
        {
            // The folder's global.json is not known: what was read stands until its share is back.
            return false;
        }
        // An x64 SDK installed beside the system's own one is an SDK come too.
        bool came = machine is { NewestSdk: null } or { SystemsOwn: not null } && read is { NewestSdk: not null, SystemsOwn: null };
        bool moved = session.Models.MissingSdk is not null && machine?.Found is { } before && read.Found is { } after && !PathNames.Same(before.Root, after.Root);
        machine = read;
        (shellPath, firstDotnet, earlierLines, rootGone) = (change, foundFirst, earlier, gone);
        ShowDotnet();
        if (came)
        {
            DotnetCame();
        }
        else if (moved && !taking)
        {
            // Another installation a folder lacking an SDK now takes may still be being written: it is taken once at rest.
            SdkComing();
        }
        return came;
    }

    /// <summary>Something came where the folder's global.json's paths look: the folder takes an SDK again once it is at rest.</summary>
    private void SdkComing() => sdkSettling?.Restart();

    /// <summary>The folder takes the SDK that came to rest where its global.json's paths look, as one come where there was
    /// none, the hosts on its installation ended first: one may have loaded the SDK half written.</summary>
    private async Task TakeSettledSdkAsync()
    {
        ProjectSession bound = session;
        IdeErrors.Write(SdkSettledLog);
        Dotnet.ForgetSdks();
        if (Folder is { } folder && await BackgroundWork.Run(() => Dotnet.Find(folder)?.Root) is { } taken)
        {
            await BackgroundWork.Run(() => Passenger.Workspace.ProjectHosts.EndUnderAsync(taken));
        }
        if (session == bound)
        {
            DotnetCame();
            await ReadDotnetAsync(taking: true);
        }
    }

    /// <summary>An SDK came where there was none: the folder's projects are evaluated with it, and the C# language server,
    /// which started without it, starts again.</summary>
    private void DotnetCame()
    {
        Dotnet.ForgetSdks();
        session.Evaluate();
        session.CSharp?.Restart();
    }

    /// <summary>The banner names what the machine or the folder lacks, with its links: Passenger for this computer where it
    /// loads no SDK there is, global.json where it asks, Add to PATH and Hide for an SDK no PATH names, the log where the
    /// shell's settings could not be read; nothing with nothing lacking.</summary>
    private void ShowDotnet()
    {
        UiThread.Check();
        dotnetAsked = DotnetAskedNow;
        DotnetWant want = DotnetWant.Of(machine, session.Models.MissingSdk, session.Models.SdkVersion,
            Projects.Where(p => p.IsEvaluated).Select(p => (p.Name, p.TargetFrameworks)), session.Models.SdkAsked);
        DotnetWant = SeeksBuilder(want) ? DotnetWant.Nothing with { Root = want.Root, Sdk = want.Sdk } : want;
        Words? said = DotnetWant.Lack == DotnetLack.OffPath && (OffPathHidden || shellPath is null) ? null : Refusals.Dotnet(DotnetWant, Folder);
        if (said is not null && DotnetWant.NoSdkAtAll && LooseCSharp() is { } loose)
        {
            said = SharedWords.Sentences(said, Refusals.LooseWithoutSdk(loose));
        }
        EarlierLines? inTheWay = said is null && earlierLines is { } lines && !BannerHidden(LinesKey(lines)) ? lines : null;
        if (inTheWay is not null)
        {
            said = MachineWords.EarlierLinesSaid(found: inTheWay.Other is null ? "false" : "true", file: PathNames.Shown(inTheWay.File, null),
                root: PathNames.Shown(inTheWay.Root, null), other: inTheWay.Other is { } other ? PathNames.Shown(other.Root, null) : string.Empty);
        }
        bool tellsGone = said is null && rootGone is { } named && !BannerHidden(RootGoneKey(named));
        if (tellsGone)
        {
            said = MachineWords.RootGoneSaid(PathNames.Shown(rootGone!, null));
        }
        DotnetBanner.Say(said);
        linesLink!.IsVisible = inTheWay is not null;
        if (actions![AppActions.NewSolution] is not null)
        {
            newSolutionWhyNot = actions.WhyNot(AppActions.NewSolution, actions.Context())?.Shown;
            if (welcome is { } shown)
            {
                GreyNewSolution(shown);
            }
        }
        systemsOwnLink!.IsVisible = DotnetWant.Lack == DotnetLack.OtherProcessor;
        globalJsonLink!.IsVisible = said is not null && DotnetWant.GlobalJson is not null;
        pathLink!.IsVisible = DotnetWant.Lack == DotnetLack.OffPath && shellPath is not null && inTheWay is null;
        hideLink!.IsVisible = DotnetWant.Lack == DotnetLack.OffPath || inTheWay is not null || tellsGone;
        // Why the shell's settings could not be read is in it.
        logLink!.IsVisible = ShellEnvironment.Unread && DotnetWant is { Lack: DotnetLack.NoDotnet or DotnetLack.RuntimeOnly or DotnetLack.OtherProcessor, SystemsOwn: null };
        // The status bar's word of the folder's want, said before the machine's .NET was read, in the banner's words.
        if (sdkSaid is not null && status.Text == sdkSaid && session.Models.MissingSdk is { } missing && SdkWords(missing) != sdkSaid)
        {
            ShowSdk();
        }
        // A load the C# language server speaks of is said or not by what was found (LanguageLabel).
        status.ShowLanguage(LanguageLabel());
    }

    /// <summary>Whether the folder's projects target a .NET the SDK they were evaluated with does not build, where no
    /// global.json chose it, while an installation whose SDK builds it is sought and, taken, evaluates them again: the want
    /// stands once that has ended.</summary>
    private bool SeeksBuilder(DotnetWant want)
    {
        if (want is not { Lack: DotnetLack.OlderThanProject, ChosenBy: null, Newer: { } newer } || Folder is not { } folder)
        {
            return false;
        }
        if (builderSought is { } sought && PathNames.Same(sought.Folder, folder) && sought.Framework == newer.Framework)
        {
            return !sought.Ended;
        }
        BuilderSought seeking = builderSought = new BuilderSought(folder, newer.Framework);
        IdeErrors.Observe(SeekBuilderAsync(seeking, session));
        return true;
    }

    /// <summary>Has the folder's projects take an installation found whose SDK builds what they target, off the window's
    /// thread (<see cref="Dotnet.Target"/>): taken, they are evaluated with it, the language server started again with it,
    /// and the machine read again once that round is in.</summary>
    private async Task SeekBuilderAsync(BuilderSought seeking, ProjectSession bound)
    {
        string? before = bound.Models.SdkVersion;
        Version framework = Version.Parse(seeking.Framework);
        string? taken = await BackgroundWork.Run(() => Dotnet.Target(seeking.Folder, framework));
        if (session == bound && builderSought == seeking && taken is not null)
        {
            IdeErrors.Write($"The projects of {seeking.Folder} target .NET {seeking.Framework}, which the .NET SDK {before} does not build: they take the .NET in {taken} from now on");
            bound.Evaluate();
            bound.CSharp?.Restart();
            await bound.Models.Idle;
        }
        seeking.Ended = true;
        if (session == bound && builderSought == seeking)
        {
            await ReadDotnetAsync();
        }
    }

    /// <summary>An installation sought for the open folder's projects targeting <see cref="Framework"/>: whether the
    /// search, and the evaluation with one it took, have ended.</summary>
    private sealed class BuilderSought(string folder, string framework)
    {
        public string Folder { get; } = folder;

        public string Framework { get; } = framework;

        public bool Ended { get; set; }
    }

    /// <summary>The name of the C# file shown while it is of no project of the folder's (a loose file), else null.</summary>
    private string? LooseCSharp() =>
        Editors.ActiveFile is { } shown && Path.GetExtension(shown.Path).Equals(".cs", StringComparison.OrdinalIgnoreCase)
            && ProjectModel.Owning(session.Projects, shown.Path) is null
            ? Path.GetFileName(shown.Path)
            : null;

    /// <summary>Opens the global.json the want names, at the version it asks for where it chose the SDK.</summary>
    private void OpenGlobalJson()
    {
        if (DotnetWant.GlobalJson is { } path)
        {
            NavigateTo(PathNames.Canonical(path), new Text.TextPosition(DotnetWant.ChosenBy?.Line ?? 0, 0));
        }
    }

    /// <summary>Where global.json chose an SDK that does not build a project: the banner's words of it, global.json, and the
    /// line it asks for the SDK on, as a build that failed for it says them; null otherwise.</summary>
    public SdkChosen? ChosenSdk() => DotnetWant is { Lack: DotnetLack.OlderThanProject, ChosenBy: { } asked } && Refusals.Dotnet(DotnetWant, Folder) is { } words
        ? new SdkChosen(words.Shown, PathNames.Canonical(asked.Path), new Text.TextPosition(asked.Line, 0))
        : null;

    /// <summary>Whether the folder's projects can't load for want of an SDK that takes them, as the machine's .NET or the folder's own
    /// read has it, until one is there.</summary>
    public bool LoadsNothing => DotnetWant.NoSdkAtAll || session.Models.MissingSdk is not null;

    /// <summary>What a person's action that needs a .NET SDK is refused with while the folder has none to load, build and
    /// run its projects with; null while it has one.</summary>
    private Words? WithoutSdk() => DotnetWant.NoSdkAtAll ? Refusals.Dotnet(DotnetWant, Folder) : null;

    /// <summary>What New Solution and New Project are refused with while the machine has no SDK at all; null with one.</summary>
    private Words? WithoutAnySdk() => DotnetWant.Lack is DotnetLack.NoDotnet or DotnetLack.RuntimeOnly or DotnetLack.OtherProcessor ? Refusals.Dotnet(DotnetWant, Folder) : null;

    /// <summary>Add .NET to the Shell's PATH: the change said and asked, then made; it says what it came to. Refused to an
    /// agent's input.</summary>
    private async Task AddDotnetToPathAsync()
    {
        UiThread.Check();
        if (RefusedToAgentsInput(Refusals.AgentChangesPath) || shellPath is not { } change || work.Begin(AppActions.AddDotnetToPath, MachineWords.AskingToAddToPath, stoppable: false) is not { } adding)
        {
            return;
        }
        using (adding)
        {
            if (!await ConfirmAsync(MachineWords.AddToPathAsked, MachineWords.AddToPathSays(change.Change), MachineWords.AddToPath, null, lasting: false, Refusals.AgentChangesPath))
            {
                Told(adding, false, MachineWords.PathLeft);
                return;
            }
            Words? said = await MakePathAsync(change);
            await ReadDotnetAsync();
            Told(adding, said is not null && shellPath is null, said is not null ? MachineWords.OnPath(PathNames.Shown(change.Root, null), said) : MachineWords.PathLeft);
        }
    }

    /// <summary>Which .NET the open folder's projects are loaded, built and run with, and why that one; null with none.</summary>
    private Words? DotnetUsed()
    {
        if (machine is not { Found: { } found, NewestSdk: { } newest } || firstDotnet is not { } first)
        {
            return null;
        }
        string why = found.Place == DotnetPlace.GlobalJson ? "paths"
            : !PathNames.Same(found.Root, first.Root) ? session.Models.SdkAsked is { Version: not null } ? "asked" : "target"
            : found.Place switch
            {
                DotnetPlace.Root => "root",
                DotnetPlace.Path => "path",
                DotnetPlace.Runtime => "runtime",
                DotnetPlace.Translated => "translated",
                _ => "installed",
            };
        return MachineWords.DotnetUsed(sdk: session.Models.SdkVersion ?? newest, root: PathNames.Shown(found.Root, null), why: why, first: PathNames.Shown(first.Root, null));
    }

    /// <summary>Take Old .NET Lines out of the Shell's Startup File: the lines shown as they stand there and asked of, then taken
    /// out, and the .NET they named let go of here too, so the one they outweighed is used at once. Refused to an agent's input.</summary>
    private async Task TakeOutLinesAsync()
    {
        UiThread.Check();
        if (RefusedToAgentsInput(Refusals.AgentTakesOutLines) || earlierLines is not { } lines
            || work.Begin(AppActions.TakeOutDotnetLines, MachineWords.AskingToTakeOutLines(PathNames.Shown(lines.File, null)), stoppable: false) is not { } taking)
        {
            return;
        }
        using (taking)
        {
            string file = PathNames.Shown(lines.File, null);
            ColouredCode shown = ColouredCode.Of(lines.Lines.TrimEnd('\n'), Languages.Language.Shell);
            if (!await ConfirmAsync(MachineWords.TakeOutLinesAsked(file), MachineWords.TakeOutLinesSays, MachineWords.TakeOutLines, shown, lasting: true, Refusals.AgentTakesOutLines))
            {
                Told(taking, false, MachineWords.PathLeft);
                return;
            }
            Words? failed = await BackgroundWork.Run(() =>
            {
                try
                {
                    lines.TakeOut();
                    Dotnet.LetGo(lines.Root);
                    return null;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or RefusedOperationException)
                {
                    return RefusedException.Of(error);
                }
            });
            if (failed is not null)
            {
                status.Say(MachineWords.PathUnchanged(failed), ProblemSeverity.Error, null);
            }
            else
            {
                DotnetCame();
            }
            await ReadDotnetAsync();
            Told(taking, failed is null, failed is null ? MachineWords.LinesTakenOut(file) : MachineWords.PathLeft);
        }
    }

    /// <summary>Makes a change of the shell's PATH off the UI thread: what it did (null when it failed, which the status bar
    /// says).</summary>
    private async Task<Words?> MakePathAsync(ShellPath change)
    {
        string? failed = await BackgroundWork.Run(() =>
        {
            try
            {
                change.Make();
                return null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return error.Message;
            }
        });
        if (failed is not null)
        {
            status.Say(MachineWords.PathUnchanged(failed), ProblemSeverity.Error, null);
            return null;
        }
        return change.File is { } file ? MachineWords.PathByFile(PathNames.Shown(file, null)) : MachineWords.PathByUser;
    }
}
