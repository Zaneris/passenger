using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>The folder's own analyzer and generator projects built older than their sources, or not built (<see
/// cref="AnalyzerBuilds"/>), looked at again off the window's thread a moment after what may change that: projects
/// evaluated, files written, a build ended, the window in front. What Problems' Toolset, the banner over a file of a project
/// using one and an agent's diagnostics say; Passenger never builds one by itself. A window's-thread object.</summary>
public sealed class StaleAnalyzers
{
    /// <summary>How long a look waits for more of what set it off (a checkout's many writes) before it reads the disk.</summary>
    private static readonly TimeSpan Settling = TimeSpan.FromMilliseconds(250);

    private readonly Func<IReadOnlyList<ProjectModel>> projects;
    private readonly Debounce looking;

    /// <summary>Done once the look asked for last has landed; null while none is asked for.</summary>
    private TaskCompletionSource? asked;

    public StaleAnalyzers(Func<IReadOnlyList<ProjectModel>> projects)
    {
        this.projects = projects;
        looking = new Debounce(Settling, LookAsync);
    }

    /// <summary>The analyzer projects built older than their sources, or not built, as last looked at.</summary>
    public IReadOnlyList<StaleAnalyzer> Now { get; private set; } = [];

    /// <summary><see cref="Now"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Looks again a moment from now, at what the folder's projects and the disk say then.</summary>
    public void LookAgain()
    {
        UiThread.Check();
        asked ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        looking.Restart();
    }

    /// <summary>Done once the look last asked for has landed in <see cref="Now"/>, for an answer that reads it.</summary>
    public Task Looked => asked?.Task ?? Task.CompletedTask;

    /// <summary>The stale analyzer project a project's compiler loads, the first where it loads several; null where none.</summary>
    public StaleAnalyzer? LoadedBy(ProjectModel? project) =>
        project is null ? null : Now.FirstOrDefault(stale => stale.Users.Any(user => PathNames.Same(user.Path, project.Path)));

    /// <summary>What a person or an agent is told of a stale analyzer project: its build is older than its source, or it has
    /// none, and building it brings what it generates.</summary>
    public static Words Said(StaleAnalyzer stale) =>
        stale.Unbuilt ? WorkspaceWords.AnalyzerUnbuilt(Words.Verbatim(stale.Project.Name)) : WorkspaceWords.AnalyzerBuiltOlder(Words.Verbatim(stale.Project.Name));

    private async Task LookAsync()
    {
        IReadOnlyList<ProjectModel> now = projects();
        IReadOnlyList<StaleAnalyzer> found = now.Count == 0 ? [] : await BackgroundWork.Run(() => AnalyzerBuilds.Stale(now, path => FileStamp.Of(path)?.Written));
        if (!Same(found, Now))
        {
            Now = found;
            Changed?.Invoke(this, EventArgs.Empty);
        }
        // A look asked for meanwhile lands later.
        if (!looking.IsWaiting)
        {
            asked?.TrySetResult();
            asked = null;
        }
    }

    /// <summary>Whether two looks found the same projects stale, alike, used by the same projects.</summary>
    private static bool Same(IReadOnlyList<StaleAnalyzer> one, IReadOnlyList<StaleAnalyzer> other) =>
        one.Count == other.Count && one.Zip(other).All(pair => PathNames.Same(pair.First.Project.Path, pair.Second.Project.Path)
            && pair.First.Unbuilt == pair.Second.Unbuilt && pair.First.Users.Select(u => u.Path).SequenceEqual(pair.Second.Users.Select(u => u.Path), PathNames.Comparer));
}
