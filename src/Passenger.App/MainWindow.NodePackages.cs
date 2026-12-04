using Passenger.App.Web;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Install Node Packages: the install a file's banner offers (what its ESLint, Prettier or other tools, or the
/// project's own TypeScript, lack), an action of the window, so the banner's link, Find Action and an agent's ide_action
/// run it alike, its work saying its stage, ended by Stop and telling what it came to (<see cref="WebLanguages.InstallAsync"/>).
/// It runs the folder's code (a package's install scripts), so a folder not trusted refuses it.</summary>
public partial class MainWindow
{
    private void AddNodePackages() =>
        actions!.Add(new IdeAction(AppActions.InstallNodePackages, ActionTitles.InstallNodePackages, ActionGroups.Ide, context => IdeErrors.Observe(InstallNodePackagesAsync(context)))
        {
            WhyNot = context => Untrusted() ?? (context.File is not { } file ? Refusals.NoFile
                : session.Web?.InstallFolderOf(file) is null ? Refusals.NoInstallFor(file.Name) : null),
            TitleIn = context => context.File is { } file && session.Web is { } web && web.InstallFolderOf(file) is { } where ? WebWords.RunInstall(web.InstallOf(where)) : ActionTitles.InstallNodePackages,
            Words = ["npm install", "pnpm install", "yarn install", "bun install", "node_modules"],
            Works = AppActions.InstallNodePackages,
        });

    private async Task InstallNodePackagesAsync(ActionContext context)
    {
        if (context.File is not { } file || session.Web is not { } web || web.InstallFolderOf(file) is not { } where)
        {
            return;
        }
        using Working? work = actions!.Work.Begin(AppActions.InstallNodePackages, WebWords.RunningInstall(web.InstallOf(where), PathNames.Shown(where, Folder)));
        if (work is null)
        {
            Refuse(actions.Work.Busy(AppActions.InstallNodePackages));
            return;
        }
        await web.InstallAsync(where, work);
    }
}
