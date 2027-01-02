using System.Collections.Concurrent;
using System.Diagnostics;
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
        string name = Path.GetFileName(editor.Project);
        if (await Editors.SaveAllLandedAsync(null, CancellationToken.None) is { } unsaved)
        {
            return (false, DebuggingWords.HotReloadUnsaved(unsaved));
        }
        UnityRefreshed refreshed = await RefreshedInUnityAsync(editor, UnityCompileBegins, CancellationToken.None);
        return refreshed.Why is { } why ? (false, why)
            : refreshed.Errors is [string error, ..] errors ? (false, UnityWording.ReloadFailed(name, errors.Count, error))
            : (true, refreshed.Reloaded ? UnityWording.Reloaded(name) : refreshed.Plays ? UnityWording.CompilesOncePlayEnds(name) : UnityWording.NothingToReload(name));
    }

    /// <summary>What a refresh of an editor came to: its link as it stands after, whether it compiled the project's code and loaded it again,
    /// whether it plays, its compile errors, and why it could not be asked, or didn't link again.</summary>
    private sealed record UnityRefreshed(UnityEditorPeer Editor, bool Reloaded, bool Plays, IReadOnlyList<string> Errors, Words? Why);

    /// <summary>Has the editor take in the project's files as they are on disk, and waits while it compiles changed code and loads it again,
    /// which it has <paramref name="begins"/> to begin with. What debugs it has its breakpoints bind in the code loaded.</summary>
    private async Task<UnityRefreshed> RefreshedInUnityAsync(UnityEditorPeer editor, TimeSpan begins, CancellationToken stop)
    {
        ProjectSession asking = session;
        string name = Path.GetFileName(editor.Project);
        Task<IReadOnlyList<string>> compiled = editor.NextCompiled;
        using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(stop);
        Task<UnityEditorPeer?> relinked = asking.UnityEditors.RelinkedAsync(editor.Project, editor, _ => true, UnityEditorLink.Reloading, ending.Token);
        try
        {
            JsonElement refreshed;
            try
            {
                refreshed = await editor.RequestAsync("refresh", [], UnityEditorLink.Answering);
            }
            catch (Exception refused) when (refused is EditorRefused or EditorUnanswered or EditorBroke)
            {
                return new UnityRefreshed(editor, false, editor.Playing, [], ((IWordedFailure)refused).Why);
            }
            bool plays = JsonMembers.Bool(refreshed, "playing") == true;
            if (JsonMembers.Bool(refreshed, "compiling") != true
                && await Task.WhenAny(compiled, relinked, Task.Delay(begins, ending.Token)) is { } first && first != compiled && first != relinked)
            {
                if (stop.IsCancellationRequested)
                {
                    return new UnityRefreshed(editor, false, plays, [], Run.BuildRunController.StoppedStarting(name));
                }
                if (!plays)
                {
                    editor.LoadedAt = Stopwatch.GetTimestamp();
                }
                return new UnityRefreshed(editor, false, plays, [], null);
            }
            if (await Task.WhenAny(compiled, relinked) == compiled && await compiled is { Count: > 0 } errors)
            {
                return new UnityRefreshed(editor, false, plays, errors, null);
            }
            if (await relinked is not { } again)
            {
                return new UnityRefreshed(editor, false, plays, [], stop.IsCancellationRequested ? Run.BuildRunController.StoppedStarting(name) : UnityWording.NotReloaded(name));
            }
            if (asking == session)
            {
                await asking.Debug.CodeReloadedAsync(editor.Editor);
            }
            return new UnityRefreshed(again, true, plays, [], null);
        }
        finally
        {
            await ending.CancelAsync();
            await relinked.Ended();
        }
    }

    /// <summary>When each file of code was last written from here, which an editor that loaded the project's code before has yet to compile.</summary>
    private readonly ConcurrentDictionary<string, long> codeWritten = new(PathNames.Comparer);

    /// <summary>A file written, from any thread: kept where it is code Unity compiles.</summary>
    private void WroteForUnity(string path)
    {
        if (PathNames.HasExtension(path, [".cs", ".asmdef", ".asmref", ".rsp"]))
        {
            codeWritten[path] = Stopwatch.GetTimestamp();
        }
    }

    /// <summary>What is saved here played: every file saved, then taken in by the editor, its changed code compiled and loaded first (#4259).
    /// Its link as it stands after, or why it doesn't play.</summary>
    private async Task<(UnityEditorPeer Linked, Words? Why)> SavedInUnityAsync(UnityEditorPeer linked, Working held)
    {
        if (linked.Playing)
        {
            return (linked, null);
        }
        string name = Path.GetFileName(linked.Project);
        held.Say(UnityWording.TakingInSaved(name));
        bool written = codeWritten.Any(w => w.Value > linked.LoadedAt && PathNames.IsUnder(w.Key, linked.Project));
        UnityRefreshed refreshed = await RefreshedInUnityAsync(linked, written ? UnityCompileBegins : TimeSpan.Zero, held.Stopping);
        // Errors it told before stand until it compiles without: Unity plays no project that has any.
        IReadOnlyList<string> errors = refreshed.Errors.Count > 0 ? refreshed.Errors : refreshed.Editor.CompileErrors;
        return (refreshed.Editor, refreshed.Why ?? (errors is [string error, ..] ? UnityWording.NotPlayed(name, errors.Count, error) : null));
    }
}
