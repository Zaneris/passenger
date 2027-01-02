using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>The Unity editor New Project makes a Unity project with, as Settings' Unity page chooses it: the one its line
/// names, else the newest installed that makes one (<see cref="UnityNewProjects.EditorFor"/>).</summary>
public static class UnityEditorChoice
{
    /// <summary>The editor a setting's line chooses; null where none is there. It reads the disk.</summary>
    public static UnityEditor? Found(string? setting) => UnityNewProjects.EditorFor(GodotLaunch.Chosen(setting)?.Program);

    /// <summary>What a setting's line chooses, as Settings says it under the box: the editor and its version, or why it makes
    /// no project, then every editor installed where Unity Hub installs editors.</summary>
    public static async Task<Words> DescribedAsync(string? setting)
    {
        (UnityEditor? chosen, IReadOnlyList<UnityEditor> installed) = await BackgroundWork.Run(() => (Found(setting), UnityEditors.Installed()));
        Words said = chosen is null ? Refusals.NoUnityEditorMakes(SupportedVersions.Unity.Least, SettingsDialog.PlaceOf(SettingsDialog.UnityPage)).Capitalized()
            : !UnityNewProjects.Makes(chosen) ? Refusals.UnityEditorTooOld(chosen.Version, SupportedVersions.Unity.Least).Capitalized()
            : SettingsWords.UnityEditorChosen(chosen.Version.Length > 0 ? chosen.Version : "?", chosen.Executable);
        return installed.Count == 0 ? said
            : Clauses.Then(said, SettingsWords.UnityEditorsInstalled(Plural.Listed(Words.Names(installed.Select(e => $"{e.Version} ({e.Folder})")))));
    }
}
