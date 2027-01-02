using System.Diagnostics;
using Avalonia.Controls;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Vcs;

/// <summary>A diff to show, whichever way Settings shows it (<see cref="Settings.AppSettings.OpenDiffsIn"/>): its title,
/// what makes two the same (the versions and files compared), the file its right side is of, the open file whose text that
/// side is (null where it is a copy, read-only), and its view, made afresh for each window or group that shows it: a
/// <see cref="DiffView"/>, or a <see cref="DiffNotice"/> where it has no lines to show, or none yet.</summary>
public sealed record DiffContent(Words Title, string Key, string Path, OpenDocument? File, Func<Control> Make)
{
    /// <summary>What stands in the place of the diff of <paramref name="key"/> while its versions are read, titled as it
    /// will be; shown again later it is asked for <paramref name="again"/>.</summary>
    public static DiffContent Waiting(Words title, string key, string path, Func<Task<IDiffHost?>> again)
    {
        long asked = Stopwatch.GetTimestamp();
        return new DiffContent(title, key, path, null,
            () => new DiffNotice(System.IO.Path.GetFileName(path), VcsWords.WaitingForGit, DiffNotice.Moment - Stopwatch.GetElapsedTime(asked))) { Again = again };
    }

    /// <summary>What a diff waited for came to where it has no lines to show, in its place.</summary>
    public DiffContent Saying(Words said) => this with { Make = () => new DiffNotice(System.IO.Path.GetFileName(Path), said) };

    /// <summary>The diff asked for afresh, at the versions as they are then (the last commit's, the file's), shown where
    /// Settings opens diffs; null where its versions are fixed (a commit's), which <see cref="Make"/> shows again.</summary>
    public Func<Task<IDiffHost?>>? Again { get; init; }

    /// <summary>What is kept of it to show it again once its tab has closed (Reopen Closed Tab, Back): one asked for afresh
    /// keeps its title, key and <see cref="Again"/>, none of its texts or its file; one of fixed versions is kept whole, as
    /// only its own view shows it again.</summary>
    public DiffContent Kept => Again is null ? this : this with { File = null, Make = Unmade };

    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    private static Control Unmade() => throw new InvalidOperationException("A diff kept to be asked for afresh is never made from what it showed");
}

/// <summary>A diff asked for whose versions are read yet: what stands in its place meanwhile, and where it was shown once it
/// came (null where its place had gone, or was asked for another).</summary>
public sealed class ComingDiff(DiffContent waiting)
{
    private readonly TaskCompletionSource<IDiffHost?> landed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public DiffContent Waiting { get; } = waiting;

    public Task<IDiffHost?> Landed => landed.Task;

    public void Land(IDiffHost? shown) => landed.TrySetResult(shown);
}

/// <summary>Where a diff is shown: a window of its own over the IDE's (<see cref="DiffWindow"/>) or a tab of the editors
/// (<see cref="DiffTab"/>), each holding open the file its right side edits.</summary>
public interface IDiffHost
{
    /// <summary>What it shows.</summary>
    DiffContent Shown { get; }

    /// <summary>The diff its place was asked for last and waits for; null once it came, its place closed, or another was
    /// taken in it. What comes of an earlier asking lands nowhere.</summary>
    ComingDiff? Coming { get; set; }

    /// <summary>Its view: the window's, or the one shown by the group worked in (else another showing it); null for a tab
    /// no group shows now, and where it shows a <see cref="DiffNotice"/>.</summary>
    DiffView? View { get; }

    /// <summary>Shows another diff in this one's place, or what this one is now.</summary>
    void Take(DiffContent shown);

    void Close();

    /// <summary>Its file shown by Jump to Source: a window over the editors closes so the file shows; a tab among them stays.</summary>
    void GiveWay();
}
