using Passenger.App.Run;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Publish of a Unity project: its Export dialog (<see cref="UnityExportDialog"/>), what the export takes read off
/// the window's thread as it opens (the editor of the project's version, what it builds of each platform, the build's
/// scenes), the export it closes with run by Unity's own build pipeline (<see cref="BuildRunController.ExportUnityAsync"/>),
/// its choices kept for the dialog's next opening while the folder is open.</summary>
public partial class MainWindow
{
    /// <summary>The Export dialog of a Unity project open over the window, or null.</summary>
    public UnityExportDialog? UnityExportDialog { get; private set; }

    /// <summary>The export the dialog closed with last, which it opens on next.</summary>
    private UnityExportRequest? lastUnityExport;

    /// <summary>The Unity project Publish exports: the folder's, where no project of another kind is chosen to publish.</summary>
    private string? UnityExportOf(ActionContext context) =>
        Folder is null || session.Workspace?.Unity is not { } unity ? null
        : PublishTarget(context).Project is not { } chosen || UnityProject.Compiles(unity, chosen) ? unity
        : null;

    /// <summary>The Unity project an agent's export is of: the folder's.</summary>
    internal string? UnityExportFolder() => Folder is null ? null : session.Workspace?.Unity;

    /// <summary>The Export dialog over a Unity project, on the choices it closed with last; Export runs the export it closes with.</summary>
    public UnityExportDialog ShowUnityExport(string project)
    {
        UiThread.Check();
        UnityExportDialog?.Close();
        UnityExportDialog dialog = new(project, lastUnityExport is { } last && PathNames.Same(last.Project, project) ? last : null, () => ReadUnityExportAsync(project));
        UnityExportDialog = dialog;
        LastPublish = null;
        dialog.Closed += (_, _) =>
        {
            if (UnityExportDialog == dialog)
            {
                UnityExportDialog = null;
            }
        };
        BuildRunController exporting = buildRun;
        ProjectSession asked = session;
        IdeErrors.Observe(ExportAfterAsync());
        return dialog;

        async Task ExportAfterAsync()
        {
            if (await dialog.ShowDialog<UnityExportRequest?>(this) is { } request && !asked.IsEnded)
            {
                lastUnityExport = request;
                await (LastPublish = exporting.ExportUnityAsync(request));
            }
        }
    }

    /// <summary>What an export of the project takes, read off the window's thread.</summary>
    private static Task<UnityExportRead> ReadUnityExportAsync(string project) => BackgroundWork.Run(() =>
    {
        string settings = Path.Combine(project, UnityProjectNames.BuildSettings);
        IReadOnlyList<UnityBuildScene> scenes;
        try
        {
            scenes = File.Exists(settings) ? UnityProjectNames.BuildScenes(File.ReadAllText(settings)) : [];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            scenes = [];
        }
        string? version = UnityProject.EditorVersion(project);
        return UnityEditors.For(project) is not { } editor
            ? new UnityExportRead(version, null, [], scenes, Refusals.NoUnityEditorInstalled(Path.GetFileName(project), version ?? "?"))
            : new UnityExportRead(editor.Version, editor.Executable, UnityPlatforms.Of(editor), scenes, null);
    });
}
