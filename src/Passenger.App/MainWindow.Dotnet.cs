using Avalonia.Controls;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The machine's .NET as the window finds it, read off the UI thread as the window opens and comes in front: what
/// it or the folder lacks (<see cref="DotnetWant"/>) said in the banner over the window's middle, on the Welcome screen and
/// a folder alike, with its fix. Install .NET SDK asks, then installs the SDK wanted into the person's own folder
/// (<see cref="DotnetInstall"/>), which Passenger, its terminal and what it starts use at once, the folder's projects then
/// evaluated with it (none for a Passenger the system translates, which loads none it would install); Add .NET to the
/// Shell's PATH puts it on the PATH of shells started outside Passenger. An agent's install on a person's window is their
/// question (<see cref="AskForAgentAsync"/>); an agent's own Passenger, which nobody is at, installs nothing, no agent
/// changes the PATH, and no agent's input into the window does either or answers the person's question of it
/// (<see cref="RefusedToAgentsInput"/>).</summary>
public partial class MainWindow
{
    /// <summary>The machine's .NET as last read, null before the first read lands.</summary>
    private DotnetMachine? machine;

    /// <summary>What would put the installation found on the shell's PATH, read with it; null where it is there already.</summary>
    private ShellPath? shellPath;

    /// <summary>The installations whose off-PATH word the person hid in this window, kept in the store's dotnet.json too by
    /// the window a person uses (<see cref="State.DotnetState"/>).</summary>
    private readonly HashSet<string> offPathHidden = new(PathNames.Comparer);

    private Button? installLink;
    private Button? downloadLink;
    private Button? systemsOwnLink;
    private Button? globalJsonLink;
    private Button? pathLink;
    private Button? hideLink;

    /// <summary>What .NET the machine or the folder open lacks, as the banner says it.</summary>
    public DotnetWant DotnetWant { get; private set; } = DotnetWant.Nothing;

    /// <summary>What the banner over the window says of .NET, null while it says nothing.</summary>
    public string? DotnetSaid => DotnetBanner.Said;

    private void AddDotnet()
    {
        actions!.Add(new IdeAction(AppActions.InstallDotnetSdk, ActionTitles.InstallDotnetSdk, ActionGroups.Ide, context => IdeErrors.Observe(InstallDotnetAsync(context)))
        {
            WhyNot = context => AskedByAgent(context) && (AgentsOwn || AgentsUnattended) ? Refusals.AgentInstalls
                : DotnetWant.Installs is null ? Refusals.NothingToInstall(machine, DotnetWant)
                : null,
            Menus = [new MenuPlace("Tools", 1, 0)],
            Words = ["dotnet", "Download .NET"],
            Works = AppActions.InstallDotnetSdk,
        });
        actions.Add(new IdeAction(AppActions.AddDotnetToPath, ActionTitles.AddDotnetToPath, ActionGroups.Ide, _ => IdeErrors.Observe(AddDotnetToPathAsync()))
        {
            WhyNot = context => AskedByAgent(context) ? Refusals.AgentChangesPath
                : machine?.Found is not { } found ? Refusals.NoDotnet
                : shellPath is null ? Refusals.OnPathAlready(found.Root)
                : null,
            Menus = [new MenuPlace("Tools", 1, 1)],
            Words = ["dotnet", RuntimeVariables.Root],
            Works = AppActions.AddDotnetToPath,
        });
        installLink = DotnetBanner.Link(actions[AppActions.InstallDotnetSdk]!.Title, () => Request(AppActions.InstallDotnetSdk));
        downloadLink = DotnetBanner.Link(MachineWords.DownloadPage, () => Browse(DotnetReleases.PageOf(DotnetWant.Install?.Channel ?? Channel(DotnetWant.Install?.Version))));
        systemsOwnLink = DotnetBanner.Link(OperatingSystem.IsMacOS() ? MachineWords.DownloadForAppleSilicon : MachineWords.DownloadForArm64, () => SystemsOwnPlace.Go());
        globalJsonLink = DotnetBanner.Link(MachineWords.OpenGlobalJson, OpenGlobalJson);
        pathLink = DotnetBanner.Link(actions[AppActions.AddDotnetToPath]!.Title, () => Request(AppActions.AddDotnetToPath));
        hideLink = DotnetBanner.Link(MachineWords.Hide, HideOffPath);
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

    /// <summary>Hide on the off-PATH word: hidden for the installation found, in this window and, for the window a person
    /// uses, every window from now (the store's dotnet.json).</summary>
    private void HideOffPath()
    {
        if (machine?.Found is { } found)
        {
            offPathHidden.Add(found.Root);
            if (keepsWorkspace && state is not null && !state.Dotnet.Value.Hides(found.Root))
            {
                state.Dotnet.Set(state.Dotnet.Value with { HiddenOffPath = [.. state.Dotnet.Value.HiddenOffPath, found.Root] });
            }
        }
        ShowDotnet();
    }

    /// <summary>Whether the person hid the off-PATH word of the installation found, here or, kept, in any window.</summary>
    private bool OffPathHidden => machine?.Found is { } found
        && (offPathHidden.Contains(found.Root) || (keepsWorkspace && state?.Dotnet.Value.Hides(found.Root) == true));

    /// <summary>A version's channel ("10.0" for 10.0.100), null for none.</summary>
    private static string? Channel(string? version) => version?.Split('.') is { Length: >= 2 } parts ? $"{parts[0]}.{parts[1]}" : null;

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
    /// which it has taken up (<see cref="DotnetCame"/>).</summary>
    private Task<bool> ReadDotnetAsync() => readingDotnet = ReadingDotnetAsync(++dotnetReads);

    private async Task<bool> ReadingDotnetAsync(int mine)
    {
        string? folder = Folder;
        (DotnetMachine read, ShellPath? change) = await BackgroundWork.Run(() =>
        {
            DotnetFound? first = Dotnet.Find();
            // One no PATH names is taken by what Passenger starts as one on the PATH would be.
            if (first is { Place: DotnetPlace.Installed } off)
            {
                Dotnet.Use(off.Root);
            }
            // The folder's projects may take another, which its global.json asks for and the first lacks.
            DotnetMachine found = DotnetMachine.Read(folder);
            return (found, found.Found is { Place: DotnetPlace.Installed } there ? ShellPath.For(there.Root) : null);
        });
        if (mine != dotnetReads)
        {
            // A read begun since saw the disk later: its answer is the one that stands.
            return await readingDotnet!;
        }
        // An x64 SDK installed beside the system's own one is an SDK come too.
        bool came = machine is { NewestSdk: null } or { SystemsOwn: not null } && read is { NewestSdk: not null, SystemsOwn: null };
        machine = read;
        shellPath = change;
        ShowDotnet();
        if (came)
        {
            DotnetCame();
        }
        return came;
    }

    /// <summary>An SDK came where there was none (installed by Passenger or by hand): the folder's projects are evaluated
    /// with it, and the C# language server, which started without it, starts again.</summary>
    private void DotnetCame()
    {
        Dotnet.ForgetSdks();
        session.Evaluate();
        session.CSharp?.Restart();
    }

    /// <summary>The banner says what the machine or the folder lacks, with its links: Install and the download page for a
    /// want (the page alone where Passenger installs none, the system translating it), Passenger for this computer where it
    /// loads no SDK there is, Add to PATH and Hide for an SDK no PATH names; nothing with nothing lacking.</summary>
    private void ShowDotnet()
    {
        UiThread.Check();
        DotnetWant = DotnetWant.Of(machine, session.Models.MissingSdk, session.Models.SdkVersion,
            Projects.Where(p => p.IsEvaluated).Select(p => (p.Name, p.TargetFrameworks)), session.Models.SdkAsked);
        Words? said = DotnetWant.Lack == DotnetLack.OffPath && (OffPathHidden || shellPath is null) ? null : Refusals.Dotnet(DotnetWant, Folder);
        if (said is not null && DotnetWant.NoSdkAtAll && LooseCSharp() is { } loose)
        {
            said = SharedWords.Sentences(said, Refusals.LooseWithoutSdk(loose));
        }
        DotnetBanner.Say(said);
        if (actions![AppActions.NewSolution] is not null)
        {
            newSolutionWhyNot = actions.WhyNot(AppActions.NewSolution, actions.Context())?.Shown;
            if (welcome is { } shown)
            {
                GreyNewSolution(shown);
            }
        }
        installLink!.IsVisible = DotnetWant.Installs is not null;
        downloadLink!.IsVisible = DotnetWant.Install is not null;
        systemsOwnLink!.IsVisible = DotnetWant.Lack == DotnetLack.OtherProcessor;
        globalJsonLink!.IsVisible = said is not null && DotnetWant.GlobalJson is not null;
        pathLink!.IsVisible = DotnetWant.Lack == DotnetLack.OffPath && shellPath is not null;
        hideLink!.IsVisible = DotnetWant.Lack == DotnetLack.OffPath;
        // The status bar's word of the folder's want, said before the machine's .NET was read, in the banner's words.
        if (sdkSaid is not null && status.Text == sdkSaid && session.Models.MissingSdk is { } missing && SdkWords(missing).Shown != sdkSaid)
        {
            ShowSdk();
        }
    }

    /// <summary>The name of the C# file shown while it is of no project of the folder's (a loose file), else null.</summary>
    private string? LooseCSharp() =>
        Editors.Active is { Diff: null } shown && Path.GetExtension(shown.Path).Equals(".cs", StringComparison.OrdinalIgnoreCase)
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

    /// <summary>What a person's action that needs a .NET SDK is refused with while the folder has none to load, build and
    /// run its projects with; null while it has one.</summary>
    private Words? WithoutSdk() => DotnetWant.NoSdkAtAll ? Refusals.Dotnet(DotnetWant, Folder) : null;

    /// <summary>What New Solution and New Project are refused with while the machine has no SDK at all; null with one.</summary>
    private Words? WithoutAnySdk() => DotnetWant.Lack is DotnetLack.NoDotnet or DotnetLack.RuntimeOnly or DotnetLack.OtherProcessor ? Refusals.Dotnet(DotnetWant, Folder) : null;

    /// <summary>Install .NET SDK: Microsoft's metadata asked which SDK mends the want, the person asked, the SDK installed
    /// with its stages said, then taken up at once; it says what it came to. Refused to an agent's input.</summary>
    private async Task InstallDotnetAsync(ActionContext context)
    {
        UiThread.Check();
        if (RefusedToAgentsInput(Refusals.InstallIsThePersons) || DotnetWant.Installs is not { } wanted || work.Begin(AppActions.InstallDotnetSdk, MachineWords.AskingWhichSdk) is not { } installing)
        {
            return;
        }
        using (installing)
        {
            string into = DotnetInstall.Folder;
            SdkDownload sdk;
            try
            {
                // With no dotnet to ask, nothing names the folder's global.json but the folder.
                string? globalJson = DotnetWant.GlobalJson;
                string? folder = Folder;
                wanted = await BackgroundWork.Run(() => GlobalJsonSdk.Read(globalJson ?? (folder is null ? null : Dotnet.GlobalJsonIn(folder)?.FullName))?.Rolling(wanted) ?? wanted);
                sdk = await BackgroundWork.Run(() => DotnetReleases.ChooseAsync(wanted, DotnetReleases.ThisSystem(), installing.Stopping));
            }
            catch (DotnetInstallFailed failed)
            {
                Told(installing, false, MachineWords.NoSdkInstalledWhy(failed.Why));
                return;
            }
            catch (OperationCanceledException) when (installing.IsStopped)
            {
                Told(installing, false, MachineWords.NoSdkInstalledStopped);
                return;
            }
            ShellPath? onPath = await BackgroundWork.Run(() => ShellPath.For(into));
            long? size = await BackgroundWork.Run(() => DotnetReleases.SizeAsync(sdk, installing.Stopping));
            CheckBox? addToPath = onPath is null ? null : new CheckBox { Name = "AddDotnetToPath", IsChecked = true, [ShownWords.ContentProperty] = MachineWords.AlsoAddToPath(onPath.Change) };
            installing.Say(MachineWords.AskingToInstallSdk(sdk.Version));
            DotnetFound? replaced = machine?.Found is { } found && !PathNames.Same(found.Root, into) ? found : null;
            Words text = MachineWords.InstallSdkSays(sdk.Version, Yes(sdk.Runtime.Length > 0), sdk.Runtime, Yes(size is > 0), size is { } bytes ? Sizes.Words(bytes) : Words.Verbatim(string.Empty),
                sdk.Url.Host, PathNames.Shown(into, null), Yes(replaced is not null), replaced is null ? string.Empty : PathNames.Shown(replaced.Root, null));
            if (context.ByAgent)
            {
                if (await AskAgentInstallAsync(sdk, text, addToPath, installing) is { } refused)
                {
                    Told(installing, false, refused);
                    return;
                }
            }
            else if (!await ConfirmAsync(MachineWords.InstallSdkAsked(sdk.Version), text, MachineWords.Install, addToPath, Refusals.InstallIsThePersons))
            {
                Told(installing, false, MachineWords.NoSdkInstalled);
                return;
            }
            bool path = addToPath?.IsChecked == true;
            DotnetInstallation installed;
            try
            {
                installed = await BackgroundWork.Run(() => DotnetInstall.InstallAsync(sdk, into, stage => UiThread.Post(() => installing.Say(stage)), installing.Stopping));
            }
            catch (DotnetInstallFailed failed)
            {
                Told(installing, false, failed.Why);
                return;
            }
            catch (OperationCanceledException) when (installing.IsStopped)
            {
                Told(installing, false, MachineWords.SdkNotInstalledStopped(sdk.Version));
                return;
            }
            Dotnet.Use(installed.Root);
            Words? pathSaid = path && onPath is not null ? await MakePathAsync(onPath) : null;
            if (!await ReadDotnetAsync())
            {
                DotnetCame();
            }
            string root = PathNames.Shown(installed.Root, null);
            Told(installing, true, pathSaid is null ? MachineWords.SdkInstalled(sdk.Version, root) : MachineWords.SdkInstalledOnPath(sdk.Version, root, pathSaid));
        }
    }

    /// <summary>An agent's install put to the person at the window as the agent's question, the call waiting on it: null once
    /// they let it install, else why not, which the agent is told in English.</summary>
    private async Task<Words?> AskAgentInstallAsync(SdkDownload sdk, Words text, CheckBox? addToPath, Working installing)
    {
        string? known = Mcp.AgentCall.Current?.Agent;
        Words agent = known is null ? MachineWords.AnAgent : Words.Verbatim(known);
        ConfirmDialog dialog = new(MachineWords.AgentInstallAsked(agent, sdk.Version), MachineWords.AgentInstallSays(agent.Capitalized(), text),
            MachineWords.Install, MachineWords.DontInstall, addToPath)
        {
            EnterAgrees = false,
        };
        installing.Say(MachineWords.WaitingToAllowInstall(sdk.Version));
        IdeErrors.Write($"Agents: {agent.English} asks to install the .NET SDK {sdk.Version} in the window on {Folder ?? "no folder"}");
        Mcp.Admission said = await AskForAgentAsync(dialog, () => Answered(dialog.Answered), MachineWords.WaitsToInstall(agent, sdk.Version), installing.Stopping);
        IdeErrors.Write($"Agents: {agent.English} {said} to install the .NET SDK {sdk.Version}");
        return said switch
        {
            Mcp.Admission.Allowed => null,
            Mcp.Admission.NotAllowed => MachineWords.InstallNotAllowed(sdk.Version),
            Mcp.Admission.FolderChanged => Refusals.FolderChanged(Folder),
            _ => MachineWords.InstallUnanswered(Durations.Words(AgentAnswerLimit), sdk.Version),
        };
    }

    /// <summary>A select's value in words a sentence takes or leaves out.</summary>
    private static string Yes(bool taken) => taken ? "true" : "false";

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
            if (!await ConfirmAsync(MachineWords.AddToPathAsked, MachineWords.AddToPathSays(change.Change), MachineWords.AddToPath, null, Refusals.AgentChangesPath))
            {
                Told(adding, false, MachineWords.PathLeft);
                return;
            }
            Words? said = await MakePathAsync(change);
            await ReadDotnetAsync();
            Told(adding, said is not null && shellPath is null, said is not null ? MachineWords.OnPath(PathNames.Shown(change.Root, null), said) : MachineWords.PathLeft);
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
            status.Say(MachineWords.PathUnchanged(failed).Shown, ProblemSeverity.Error, null);
            return null;
        }
        return change.File is { } file ? MachineWords.PathByFile(PathNames.Shown(file, null)) : MachineWords.PathByUser;
    }
}
