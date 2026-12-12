using Passenger.Core;
using Passenger.App.Godot;
using Passenger.App.Run;

namespace Passenger.App;

/// <summary>Install Godot: the .NET build of Godot's latest release for this system, asked of the person, downloaded from
/// Godot's GitHub release and held to the SHA-512 Godot lists for it, placed beside the person's programs
/// (<see cref="GodotInstall.Folder"/>) and set as Settings' Godot executable. Run and Debug offer it where they find no
/// Godot that runs the game (<see cref="GodotLaunch.PlanAsync"/>, <see cref="Refusals.Mended"/>).</summary>
public partial class MainWindow
{
    private void AddGodotInstall()
    {
        actions!.Add(new IdeAction(AppActions.InstallGodot, ActionTitles.InstallGodot, ActionGroups.Godot, context => IdeErrors.Observe(InstallGodotAsync(context)))
        {
            WhyNot = context => AskedByAgent(context) ? Refusals.AgentInstallsGodot : null,
            Menus = [new MenuPlace("Tools", 1, 6)],
            Words = ["Godot", "download", "engine", "editor"],
            Works = AppActions.InstallGodot,
        });
    }

    /// <summary>Install Godot: Godot's latest release asked which archive is this system's, the person asked, Godot installed
    /// with its stages said and set in Settings; it says what it came to.</summary>
    private async Task InstallGodotAsync(ActionContext context)
    {
        UiThread.Check();
        if (RefusedToAgentsInput(Refusals.InstallIsThePersons) || work.Begin(AppActions.InstallGodot, GodotWording.AskingWhichGodot) is not { } installing)
        {
            return;
        }
        using (installing)
        {
            GodotDownload godot;
            try
            {
                godot = await BackgroundWork.Run(() => GodotInstall.ChooseAsync(installing.Stopping));
            }
            catch (GodotInstallFailed failed)
            {
                Told(installing, false, GodotWording.NoGodotInstalledWhy(failed.Why));
                return;
            }
            catch (OperationCanceledException) when (installing.IsStopped)
            {
                Told(installing, false, GodotWording.NoGodotInstalledStopped);
                return;
            }
            string into = GodotInstall.Folder;
            installing.Say(GodotWording.AskingToInstallGodot(godot.Shown));
            Words text = GodotWording.InstallGodotSays(godot.Shown, godot.Url.Host, PathNames.Shown(into, null));
            if (!await ConfirmAsync(GodotWording.InstallGodotAsked(godot.Shown), Mending(context, text), MachineWords.Install, null, Refusals.InstallIsThePersons))
            {
                Told(installing, false, GodotWording.NoGodotInstalled);
                return;
            }
            GodotFound installed;
            try
            {
                installed = await BackgroundWork.Run(() => GodotInstall.InstallAsync(godot, into, stage => UiThread.Post(() => installing.Say(stage)), installing.Stopping));
            }
            catch (GodotInstallFailed failed)
            {
                Told(installing, false, failed.Why);
                return;
            }
            catch (OperationCanceledException) when (installing.IsStopped)
            {
                Told(installing, false, GodotWording.GodotNotInstalledStopped(godot.Shown));
                return;
            }
            ApplySettings(settings with { GodotExecutable = installed.Executable });
            Told(installing, true, GodotWording.GodotInstalled(godot.Shown, PathNames.Shown(installed.Executable, null)));
        }
    }
}
