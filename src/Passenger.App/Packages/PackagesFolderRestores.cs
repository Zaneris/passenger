using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>What is said of a project's packages.config: its packages that couldn't be restored, or a script of one of them
/// that nothing here runs.</summary>
public sealed record PackagesFolderSaid(string Project, string List, Words Said, bool Failed);

/// <summary>Keeps the packages folder of the folder's projects that have a packages.config, which the .NET SDK's restore
/// leaves alone, holding what it lists (<see cref="PackagesFolders"/>): brought as the projects are read, which are then
/// read again, as they take their build from it, and before each build. One restore at a time, none for a folder not
/// trusted, and one that failed is tried again only as a build asks or the list changes.</summary>
public sealed class PackagesFolderRestores(ProjectSession session, string scratch) : LookedAgain<PackagesFolderSaid>
{
    /// <summary>One restore at a time, each of what is lacking once the one before it is done.</summary>
    private readonly SemaphoreSlim turn = new(1, 1);

    /// <summary>What a restore as the projects are read is put off for; null for nothing.</summary>
    private static Task? until;

    /// <summary>Puts every restore made as projects are read off until <paramref name="ended"/> has, for a test of projects
    /// loaded before their packages come; none any more once disposed, however the test ends.</summary>
    public static IDisposable PutOff(Task ended)
    {
        until = ended;
        return new PuttingOff();
    }

    private sealed class PuttingOff : IDisposable
    {
        public void Dispose() => until = null;
    }

    /// <summary>Done once the lists of the projects as first read were looked at, and what they lack brought or refused.</summary>
    public Task FirstLook => firstLook.Task;

    private readonly TaskCompletionSource firstLook = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>What the last restore that failed was to bring, so projects read again don't ask the feeds for ever.</summary>
    private string? failed;

    /// <summary>Brings what is lacking before a build of these projects (the solution for none), a restore under way waited
    /// for: why it couldn't for one of them, null where all is there. The solution's other projects build whatever one lacks.</summary>
    public async Task<Words?> BringAsync(IReadOnlyList<string>? building, Action<Words> say, CancellationToken stopping)
    {
        UiThread.Check();
        failed = null;
        IReadOnlyList<PackagesFolderSaid> found = await BringAsync(say).WaitAsync(stopping);
        Take(found);
        return found.FirstOrDefault(f => f.Failed && building?.Contains(f.Project, PathNames.Comparer) == true)?.Said;
    }

    protected override Task<IReadOnlyList<PackagesFolderSaid>> FindAsync()
    {
        if (until is not { IsCompleted: false } held)
        {
            return BringAsync(null);
        }
        IdeErrors.Observe(LookOnceAsync(held));
        return Task.FromResult(Now);
    }

    private async Task LookOnceAsync(Task held)
    {
        await held.Ended();
        UiThread.Post(LookAgain);
    }

    private async Task<IReadOnlyList<PackagesFolderSaid>> BringAsync(Action<Words>? say)
    {
        await turn.WaitAsync();
        bool any = session.Projects.Any(TakesList);
        try
        {
            return await BringNowAsync(say);
        }
        finally
        {
            turn.Release();
            if (any)
            {
                firstLook.TrySetResult();
            }
        }
    }

    private async Task<IReadOnlyList<PackagesFolderSaid>> BringNowAsync(Action<Words>? say)
    {
        string[] projects = [.. session.Projects.Where(TakesList).Select(p => p.Path)];
        if (session.Folder is not { } folder || session.IsEnded || !session.Trusted || projects.Length == 0)
        {
            return [];
        }
        string? solution = session.Solution?.Path is { } file ? Path.GetDirectoryName(file) : null;
        IReadOnlyList<UnrestoredPackages> lacking = await BackgroundWork.Run(() => PackagesFolders.Lacking(projects, solution));
        string asked = Asked(lacking);
        if (lacking.Count == 0 || asked == failed)
        {
            return lacking.Count == 0 ? [.. Now.Where(s => !s.Failed)] : Now;
        }
        say?.Invoke(PackagesWords.RestoringPackagesConfig);
        string root = solution ?? folder;
        PackagesRestored done;
        try
        {
            done = await BackgroundWork.Run(() =>
            {
                Directory.CreateDirectory(Path.Combine(scratch, FileNames.Hash(root, 12)));
                return PackagesFolders.RestoreAsync(lacking, root, Path.Combine(scratch, FileNames.Hash(root, 12)));
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or TimeoutException || ChildFailures.Of(error))
        {
            done = new PackagesRestored([RefusedException.Of(error)], []);
        }
        IReadOnlyList<UnrestoredPackages> still = await BackgroundWork.Run(() => PackagesFolders.Lacking(projects, solution));
        failed = still.Count == 0 ? null : Asked(still);
        string[] brought = [.. lacking.Where(l => still.FirstOrDefault(s => PathNames.Same(s.Project, l.Project))?.Packages.Count != l.Packages.Count).Select(l => l.Project)];
        if (!session.IsEnded && brought.Length > 0)
        {
            // Each takes its build's files and its references from what came.
            session.Models.EvaluateAgain(brought);
            session.Evaluate();
            session.CSharp?.Reload(brought);
        }
        return [.. still.Select(s => new PackagesFolderSaid(s.Project, PackagesFolders.ListOf(s.Project) ?? s.Project, done.WhyFor(s), Failed: true)),
            .. done.Scripted.Select(package => (Package: package, Of: lacking.First(l => l.Packages.Any(p => p.Id == package))))
            .Select(s => new PackagesFolderSaid(s.Of.Project, PackagesFolders.ListOf(s.Of.Project) ?? s.Of.Project, NuGetWords.ScriptNotRun(s.Package), Failed: false))];
    }

    private static string Asked(IReadOnlyList<UnrestoredPackages> lacking) => string.Join('\n', lacking.SelectMany(l => l.Packages.Select(p => $"{l.Folder}|{p.Id}|{p.Version}")));

    /// <summary>Whether a project's packages may be a packages.config's: one not of the SDK, as evaluated, or not evaluated
    /// for want of what the packages bring.</summary>
    private static bool TakesList(ProjectModel project) => project.Exists && project.Evaluated is { IsClassic: true } or { Problem: not null };

    protected override bool Same(IReadOnlyList<PackagesFolderSaid> one, IReadOnlyList<PackagesFolderSaid> other) => one.SequenceEqual(other);
}
