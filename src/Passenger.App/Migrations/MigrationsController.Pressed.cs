using Passenger.Core;

namespace Passenger.App.Migrations;

/// <summary>What was chosen in the Migrations window as a command was asked for (the project, startup project, context, environment and
/// configuration), which the command runs on or not at all.</summary>
public sealed class EfPressed
{
    /// <summary>The choices made by then, and those the lists made by themselves as the folder was read.</summary>
    internal int Chosen { get; set; }

    internal int Found { get; set; }

    /// <summary>Whether the migrations are listed, so that the choices were shown with them.</summary>
    internal bool Listed { get; set; }

    /// <summary>The startup project, and the run configuration whose variables its dotnet ef has; null for none.</summary>
    internal string? Startup { get; set; }

    internal string? Runs { get; set; }

    /// <summary>Whether the command began to change something, and so goes on with what it was asked for, whatever is chosen since.</summary>
    internal bool Acts { get; set; }
}

/// <summary>A command held to what it was pressed for: looked at before anything of it is started, once a question is answered, and before
/// what it read is taken as the window's. Where that is other by then, it stops and says so.</summary>
public sealed partial class MigrationsController
{
    /// <summary>How often something was chosen, and how often the lists had another project chosen by themselves.</summary>
    private int timesChosen;

    private int timesFound;

    /// <summary>What the command under way was asked for; null with none.</summary>
    private EfPressed? held;

    /// <summary>What a command that stopped said, for the listing the window then begins by itself to end with, and that one's while it is
    /// asked for; null for none.</summary>
    private Words? stoppedSaid;

    private Words? saysInstead;

    /// <summary>Stops a command whose choices are others than it was asked for.</summary>
    private sealed class OthersChosen : Exception;

    /// <summary>What is chosen now, for a command that asks something of the person before it begins.</summary>
    public EfPressed Pressed() => Retaken(new EfPressed { Listed = Listed });

    /// <summary>A command's choices taken as they are now, where it made them others itself.</summary>
    private EfPressed Retaken(EfPressed pressed)
    {
        (pressed.Chosen, pressed.Found) = (timesChosen, timesFound);
        (pressed.Startup, pressed.Runs) = (Startup?.Path, Startup is { } startup ? RunsOf(startup)?.Name : null);
        return pressed;
    }

    /// <summary>Whether what a command was asked for is what is chosen now.</summary>
    private bool Stands(EfPressed pressed) => pressed.Chosen == timesChosen && pressed.Found == timesFound
        && (pressed.Runs is null || Startup is not { } startup || startup.Path != pressed.Startup || RunsOf(startup)?.Name == pressed.Runs);

    /// <summary>Whether the window still shows what the command under way was asked for, so what it did is taken into its lists.</summary>
    private bool StillShown => held is not { } pressed || Stands(pressed);

    /// <summary>Stops the command under way where something else is chosen by now, and nothing of it is changed yet.</summary>
    private void HoldToPressed()
    {
        if (held is { Acts: false } && !StillShown)
        {
            throw new OthersChosen();
        }
    }

    /// <summary>The command under way begins to change something: held to what it was asked for a last time.</summary>
    private void Act()
    {
        HoldToPressed();
        if (held is { } pressed)
        {
            pressed.Acts = true;
        }
    }

    /// <summary>The migrations read again after a command changed something: whether that is what the window shows now.</summary>
    private async Task<bool> ReadAfterAsync(Func<Task> read)
    {
        if (held is { } pressed)
        {
            pressed.Acts = false;
        }
        try
        {
            HoldToPressed();
            await read();
            return StillShown;
        }
        catch (OthersChosen)
        {
            return false;
        }
    }
}
