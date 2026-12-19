using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.CodeAnalysis;

namespace Passenger.Roslyn.Extension;

/// <summary>A question about a document that a person may be waiting on (the first parts of a list of fixes), while the
/// server answers it: what the window asks of whole projects for its own sake gives way to it, each such reader waiting
/// before a project and between its documents for the questions under way as it got there, so the question has the
/// processors the reader would take. A question begun after a reader got there never holds it, and none holds readers
/// past <see cref="Longest"/> from its start, so no stream of questions, nor one left unanswered, stops them for good.
/// The first compilation of a project a person has a file of on screen holds them the same way (<see cref="Shown"/>).
/// Nothing a question itself asks for waits here. Any thread.</summary>
internal static class AskedFirst
{
    /// <summary>How long a question holds readers from its start: past the first compilation of a large project at a load.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(30);

    private static readonly Lock Gate = new();
    private static readonly HashSet<Question> UnderWay = [];

    /// <summary>The projects of files on screen whose first compilation is still to stand, as the newest question of each
    /// had them, and since when.</summary>
    private static readonly ConcurrentDictionary<ProjectId, (Project Project, long Since)> Showing = new();

    /// <summary>The projects whose compilation has stood in this server.</summary>
    private static readonly ConcurrentDictionary<ProjectId, bool> Compiled = new();

    /// <summary>Notes a project a person has a file of on screen (its colours asked for): until its compilation has stood
    /// once, readers wait for it first, at most <see cref="Longest"/> from when it was first noted.</summary>
    public static void Shown(Project project)
    {
        if (!Stands(project))
        {
            Showing.AddOrUpdate(project.Id, static (_, project) => (project, Stopwatch.GetTimestamp()), static (_, was, project) => (project, was.Since), project);
        }
    }

    /// <summary>Whether the project's compilation stands, or has stood in this server.</summary>
    public static bool Stands(Project project)
    {
        if (project.TryGetCompilation(out _))
        {
            Answered(project);
        }
        return Compiled.ContainsKey(project.Id);
    }

    /// <summary>Notes that the project's compilation has stood, as a question answered from it shows.</summary>
    public static void Answered(Project project)
    {
        Compiled[project.Id] = true;
        Showing.TryRemove(project.Id, out _);
    }

    /// <summary>A question being answered, until disposed.</summary>
    public static IDisposable Asking()
    {
        Question asked = new();
        lock (Gate)
        {
            UnderWay.Add(asked);
        }
        return asked;
    }

    /// <summary>Done once the first compilation of each project shown (<see cref="Shown"/>) stands and each question under
    /// way now has been answered, none waited for past <see cref="Longest"/> from its start: at once where none is.</summary>
    public static async Task AnsweredAsync(CancellationToken cancel)
    {
        foreach ((Project project, long since) in Showing.Values)
        {
            TimeSpan left = Longest - Stopwatch.GetElapsedTime(since);
            Task<Compilation?> compiled = left > TimeSpan.Zero ? project.GetCompilationAsync(cancel) : Task.FromResult<Compilation?>(null);
            await ((Task)compiled).WaitAsync(left > TimeSpan.Zero ? left : TimeSpan.Zero, cancel).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            cancel.ThrowIfCancellationRequested();
            if (compiled.IsCompletedSuccessfully && await compiled.ConfigureAwait(false) is not null)
            {
                Answered(project);
            }
            else
            {
                Showing.TryRemove(project.Id, out _);
            }
        }
        Question[] before;
        lock (Gate)
        {
            if (UnderWay.Count == 0)
            {
                return;
            }
            before = [.. UnderWay];
        }
        foreach (Question question in before)
        {
            TimeSpan left = Longest - Stopwatch.GetElapsedTime(question.Since);
            if (left > TimeSpan.Zero)
            {
                await question.Answered.WaitAsync(left, cancel).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
            cancel.ThrowIfCancellationRequested();
        }
    }

    private sealed class Question : IDisposable
    {
        private readonly TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public long Since { get; } = Stopwatch.GetTimestamp();

        public Task Answered => answered.Task;

        public void Dispose()
        {
            lock (Gate)
            {
                UnderWay.Remove(this);
            }
            answered.TrySetResult();
        }
    }
}
