using Passenger.Core;

namespace Passenger.App;

/// <summary>The passenger-ide command on macOS (<see cref="PassengerCommand"/>), read off the UI thread as the window opens
/// and comes in front: Add the passenger-ide Command… says what it changes and asks, then links it in ~/.local/bin and puts
/// that folder on the shell's PATH where nothing does; Remove the passenger-ide Command… asks, then removes the link. Only
/// the person does either: an agent's is refused, and no agent's input into the window does either or answers its question
/// (<see cref="RefusedToAgentsInput"/>). Windows' installer and Linux's install.sh make the command there.</summary>
public partial class MainWindow
{
    /// <summary>The command as last read, null before the first read lands.</summary>
    private MacCommand? macCommand;

    /// <summary>The newest read of the command.</summary>
    private Task? readingCommand;

    /// <summary>The reads and changes of the command begun, so a read begun before the last of them lands on nothing.</summary>
    private int commandReads;

    /// <summary>The command as the window last read it, null before the first read lands.</summary>
    public MacCommand? PassengerCommandRead => macCommand;

    /// <summary>Both actions on every system, the menu's on macOS alone: elsewhere they say what makes the command there.</summary>
    private void AddPassengerCommand()
    {
        string[] words = ["command line", "terminal", "shell", "PATH", "launcher", "CLI"];
        MenuPlace[] Tools(int order) => OperatingSystem.IsMacOS() ? [new MenuPlace("Tools", 1, order)] : [];
        actions!.Add(new IdeAction(AppActions.AddCommand, ActionTitles.AddCommand(PassengerCommand.Name), ActionGroups.Ide, _ => IdeErrors.Observe(AddCommandAsync()))
        {
            WhyNot = context => AskedByAgent(context) ? Refusals.CommandIsThePersons
                : Refusals.CommandMadeElsewhere ?? (macCommand is { } read ? NotAdded(read) : Refusals.CommandStillRead),
            Menus = Tools(4),
            Words = words,
            Works = AppActions.AddCommand,
        });
        actions.Add(new IdeAction(AppActions.RemoveCommand, ActionTitles.RemoveCommand(PassengerCommand.Name), ActionGroups.Ide, _ => IdeErrors.Observe(RemoveCommandAsync()))
        {
            WhyNot = context => AskedByAgent(context) ? Refusals.CommandIsThePersons
                : Refusals.CommandMadeElsewhere ?? (macCommand is { } read ? NotRemoved(read) : Refusals.CommandStillRead),
            Menus = Tools(5),
            Words = words,
            Works = AppActions.RemoveCommand,
        });
        if (OperatingSystem.IsMacOS())
        {
            Activated += (_, _) => ReadCommand();
            ReadCommand();
        }
    }

    /// <summary>Why the command is not added as it stands: none where adding it changes something.</summary>
    private static Words? NotAdded(MacCommand read) =>
        read.Unlinkable ?? (read.Held == CommandHeld.Others ? Refusals.CommandOthers(read.Link)
            : read is { Held: CommandHeld.This, OnPath: null } ? Refusals.CommandThere(read.Link)
            : null);

    /// <summary>Why the command is not removed as it stands: none where a link of Passenger's is there.</summary>
    private static Words? NotRemoved(MacCommand read) => read.Held switch
    {
        CommandHeld.None => Refusals.NoCommand(read.Link),
        CommandHeld.Others => Refusals.CommandOthers(read.Link),
        _ => null,
    };

    /// <summary>Reads the command again off the UI thread, unless a read is under way.</summary>
    private void ReadCommand()
    {
        if (readingCommand is { IsCompleted: false })
        {
            return;
        }
        readingCommand = ReadCommandAsync();
        IdeErrors.Observe(readingCommand);
    }

    private async Task ReadCommandAsync()
    {
        int mine = ++commandReads;
        MacCommand read = await BackgroundWork.Run(() => PassengerCommand.Read());
        if (mine == commandReads)
        {
            macCommand = read;
        }
    }

    /// <summary>The command as a change left it, which stands over every read begun before.</summary>
    private void Took(MacCommand read)
    {
        commandReads++;
        macCommand = read;
    }

    /// <summary>Add the passenger-ide Command: read again, said and asked, then made; it says what it came to.</summary>
    private async Task AddCommandAsync()
    {
        UiThread.Check();
        if (RefusedToAgentsInput(Refusals.CommandIsThePersons)
            || work.Begin(AppActions.AddCommand, MachineWords.AskingToAddCommand(PassengerCommand.Name), stoppable: false) is not { } adding)
        {
            return;
        }
        using (adding)
        {
            MacCommand read = await BackgroundWork.Run(() => PassengerCommand.Read(shellRead: true));
            Took(read);
            if (NotAdded(read) is { } why)
            {
                Told(adding, false, why);
                return;
            }
            string link = PathNames.Shown(read.Link, null);
            string folder = PathNames.Shown(PassengerCommand.Folder, null);
            Words path = read.OnPath is { } change ? MachineWords.CommandPathThen(change.Change) : MachineWords.CommandPathAlready(folder);
            Words text = MachineWords.AddCommandSays(link, PassengerCommand.Name, read.Held == CommandHeld.Passengers ? "true" : "false", path);
            if (!await ConfirmAsync(MachineWords.AddCommandAsked(PassengerCommand.Name), text, MachineWords.AddCommand, null, Refusals.CommandIsThePersons))
            {
                Told(adding, false, MachineWords.CommandNotAdded(PassengerCommand.Name));
                return;
            }
            (MacCommand? made, Words? failed) = await BackgroundWork.Run(() => Changed(PassengerCommand.Add));
            if (made is null)
            {
                Told(adding, false, MachineWords.CommandNotAddedWhy(PassengerCommand.Name, failed!));
                return;
            }
            Took(made);
            Told(adding, true, read.OnPath?.File is { } file ? MachineWords.CommandAddedOnPath(link, PathNames.Shown(file, null), folder) : MachineWords.CommandAdded(link));
        }
    }

    /// <summary>Remove the passenger-ide Command: read again, asked, then the link removed; it says what it came to.</summary>
    private async Task RemoveCommandAsync()
    {
        UiThread.Check();
        if (RefusedToAgentsInput(Refusals.CommandIsThePersons)
            || work.Begin(AppActions.RemoveCommand, MachineWords.AskingToRemoveCommand(PassengerCommand.Name), stoppable: false) is not { } removing)
        {
            return;
        }
        using (removing)
        {
            MacCommand read = await BackgroundWork.Run(() => PassengerCommand.Read());
            Took(read);
            if (NotRemoved(read) is { } why)
            {
                Told(removing, false, why);
                return;
            }
            string link = PathNames.Shown(read.Link, null);
            Words text = MachineWords.RemoveCommandSays(link, read.Held == CommandHeld.This ? "this" : "other", PathNames.Shown(PassengerCommand.Folder, null));
            if (!await ConfirmAsync(MachineWords.RemoveCommandAsked(PassengerCommand.Name), text, MachineWords.RemoveCommand, null, Refusals.CommandIsThePersons))
            {
                Told(removing, false, MachineWords.CommandLeft(PassengerCommand.Name));
                return;
            }
            (MacCommand? left, Words? failed) = await BackgroundWork.Run(() => Changed(PassengerCommand.Remove));
            if (left is null)
            {
                Told(removing, false, MachineWords.CommandNotRemoved(PassengerCommand.Name, failed!));
                return;
            }
            Took(left);
            Told(removing, true, MachineWords.CommandRemoved(link));
        }
    }

    /// <summary>A change of the command, off the UI thread: the command after it, or why it failed.</summary>
    private static (MacCommand? After, Words? Failed) Changed(Func<MacCommand> change)
    {
        try
        {
            return (change(), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, RefusedException.Of(error));
        }
    }
}
