using System.Text.Json;
using Passenger.App.Debugging;
using Passenger.App.EditorLinks;
using Passenger.App.Unity;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Apply Hot Reload Changes for the Unity Editor linked here that Passenger debugs or played: the edits saved, then
/// Unity's own reload asked through Passenger's package (refresh), which compiles the project's changed code and loads it
/// again, the debugger staying attached so each breakpoint binds in the code loaded; what it came to (compiled and loaded
/// again, its first compile error, nothing changed, or held while it plays) told.</summary>
public partial class MainWindow
{
    /// <summary>How long the editor has to begin compiling after a refresh that found it idle.</summary>
    private static readonly TimeSpan UnityCompileBegins = TimeSpan.FromSeconds(5);

    /// <summary>The Unity Editor linked here whose code Apply Hot Reload Changes reloads: one Passenger debugs, or played;
    /// null for none.</summary>
    private UnityEditorPeer? UnityEditorReloaded() =>
        session.UnityEditors.Editors.FirstOrDefault(e => unityPlays.Contains(e.Project) || session.Debug.SessionOfProcess(e.Editor) is not null);

    /// <summary>Saves the edits and has the editor compile and load the project's code again, saying what came of it.</summary>
    private async Task<(bool Succeeded, Words Said)> ReloadInUnityAsync(UnityEditorPeer editor)
    {
        string project = editor.Project;
        string name = Path.GetFileName(project);
        if (await Editors.SaveAllLandedAsync(null, CancellationToken.None) is { } unsaved)
        {
            return (false, DebuggingWords.HotReloadUnsaved(unsaved));
        }
        ProjectSession asking = session;
        Task<IReadOnlyList<string>> compiled = editor.NextCompiled;
        using CancellationTokenSource ending = new();
        Task<UnityEditorPeer?> relinked = asking.UnityEditors.RelinkedAsync(project, editor, _ => true, UnityEditorLink.Reloading, ending.Token);
        try
        {
            JsonElement refreshed;
            try
            {
                refreshed = await editor.RequestAsync("refresh", [], UnityEditorLink.Answering);
            }
            catch (Exception refused) when (refused is EditorRefused or EditorUnanswered or EditorBroke)
            {
                return (false, ((IWordedFailure)refused).Why);
            }
            if (JsonMembers.Bool(refreshed, "compiling") != true
                && await Task.WhenAny(compiled, relinked, Task.Delay(UnityCompileBegins, ending.Token)) is { } first && first != compiled && first != relinked)
            {
                return (true, JsonMembers.Bool(refreshed, "playing") == true ? UnityWording.CompilesOncePlayEnds(name) : UnityWording.NothingToReload(name));
            }
            if (await Task.WhenAny(compiled, relinked) == compiled && await compiled is [string error, ..] errors)
            {
                return (false, UnityWording.ReloadFailed(name, errors.Count, error));
            }
            if (await relinked is null)
            {
                return (false, UnityWording.NotReloaded(name));
            }
            if (asking == session)
            {
                await asking.Debug.CodeReloadedAsync(editor.Editor);
            }
            return (true, UnityWording.Reloaded(name));
        }
        finally
        {
            await ending.CancelAsync();
            await relinked.Ended();
        }
    }
}
