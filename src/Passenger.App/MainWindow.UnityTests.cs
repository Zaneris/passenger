using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.EditorLinks;
using Passenger.App.Testing;
using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The Unity Test Framework's tests of the folder's Unity project run in its editor for the Tests window
/// (<see cref="UnityTestRunner"/>): asked of Passenger's package linked here, each test case's end heard as the editor tells
/// it until it tells the run's; debugged, the editor attached to first as Debug in Unity Editor attaches.</summary>
public partial class MainWindow
{
    /// <summary>The run of tests a Unity editor runs for the window now: its Unity project, what hears each test case's end,
    /// and the run's end.</summary>
    private (string Project, Action<UnityTestEnded> Ended, TaskCompletionSource Finished)? unityTests;

    /// <summary>A run of a Unity project's tests (<see cref="UnityTestRun"/>), on the window's thread whatever thread asks.</summary>
    private Task<Words?> RunUnityTestsAsync(string project, string mode, IReadOnlyList<string> names, Action<UnityTestEnded> ended, bool debug, CancellationToken cancel) =>
        UiThread.InvokeAsync(() => RunUnityTestsHereAsync(project, mode, names, ended, debug, cancel));

    private async Task<Words?> RunUnityTestsHereAsync(string project, string mode, IReadOnlyList<string> names, Action<UnityTestEnded> ended, bool debug, CancellationToken cancel)
    {
        UiThread.Check();
        // The Unity project whose editor compiles the test project, in either of Unity's ways of writing it.
        string folder = session.Workspace?.Unity is { } unity && UnityProject.Compiles(unity, project) ? unity : Path.GetDirectoryName(project)!;
        string name = Path.GetFileName(folder);
        if (session.UnityEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, folder)) is not { } linked)
        {
            return Refusals.UnityTestsNeedLinkedEditor(name);
        }
        if (unityTests is not null)
        {
            return Refusals.UnityTestsRunning(name);
        }
        if (debug)
        {
            if (await BackgroundWork.Run(() => RunningUnityEditor(folder)) is not { } editor)
            {
                return Refusals.NoUnityEditorOn(name);
            }
            (UnityEditorPeer? attached, Words? undebugged) = await DebugUnityEditorAsync(folder, editor, linked, said => Say(said), cancel);
            if (attached is null)
            {
                return undebugged;
            }
            linked = attached;
        }
        TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        unityTests = (folder, ended, finished);
        try
        {
            JsonArray named = [.. names.Select(n => (JsonNode)JsonValue.Create(n))];
            await linked.RequestAsync("runTests", new JsonObject { ["names"] = named, ["mode"] = mode }, UnityEditorLink.Answering, cancel);
            await finished.Task.WaitAsync(cancel);
            return null;
        }
        catch (Exception refused) when (refused is EditorRefused or EditorUnanswered or EditorBroke)
        {
            return ((IWordedFailure)refused).Why;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            unityTests = null;
        }
    }

    /// <summary>What an editor tells of the tests it runs for the window: each test case's end, and the run's.</summary>
    private void HearUnityTests(UnityEditorLink link, ProjectSession next)
    {
        next.Tests.UnityRun = RunUnityTestsAsync;
        link.Hear("testFinished", (peer, told) =>
        {
            if (unityTests is { } run && PathNames.Same(run.Project, peer.Project) && JsonMembers.Text(told, "name") is { Length: > 0 } test)
            {
                run.Ended(new UnityTestEnded(test, JsonMembers.Text(told, "status") ?? string.Empty, JsonMembers.Text(told, "message") ?? string.Empty,
                    JsonMembers.Text(told, "stack") ?? string.Empty, JsonMembers.Text(told, "output") ?? string.Empty,
                    JsonMembers.Value(told, "duration") is { ValueKind: JsonValueKind.Number } seconds ? seconds.GetDouble() : 0));
            }
        });
        link.Hear("runFinished", (peer, _) =>
        {
            if (unityTests is { } run && PathNames.Same(run.Project, peer.Project))
            {
                run.Finished.TrySetResult();
            }
        });
    }
}
