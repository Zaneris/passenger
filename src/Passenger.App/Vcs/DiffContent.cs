using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Vcs;

/// <summary>A diff to show, whichever way Settings shows it (<see cref="Settings.AppSettings.OpenDiffsIn"/>): its title,
/// what makes two the same (the versions and files compared), the file its right side is of, the open file whose text that
/// side is (null where it is a copy, read-only), and its view, made afresh for each window or group that shows it.</summary>
public sealed record DiffContent(Words Title, string Key, string Path, OpenDocument? File, Func<DiffView> Make)
{
    /// <summary>The diff asked for afresh, at the versions as they are then (the last commit's, the file's), shown where
    /// Settings opens diffs; null where its versions are fixed (a commit's), which <see cref="Make"/> shows again.</summary>
    public Func<Task<IDiffHost?>>? Again { get; init; }

    /// <summary>What is kept of it to show it again once its tab has closed (Reopen Closed Tab, Back): one asked for afresh
    /// keeps its title, key and <see cref="Again"/>, none of its texts or its file; one of fixed versions is kept whole, as
    /// only its own view shows it again.</summary>
    public DiffContent Kept => Again is null ? this : this with { File = null, Make = Unmade };

    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    private static DiffView Unmade() => throw new InvalidOperationException("A diff kept to be asked for afresh is never made from what it showed");
}

/// <summary>Where a diff is shown: a window of its own over the IDE's (<see cref="DiffWindow"/>) or a tab of the editors
/// (<see cref="DiffTab"/>), each holding open the file its right side edits.</summary>
public interface IDiffHost
{
    /// <summary>What it shows.</summary>
    DiffContent Shown { get; }

    /// <summary>Its view: the window's, or the one shown by the group worked in (else another showing it); null for a tab
    /// no group shows now.</summary>
    DiffView? View { get; }

    void Close();

    /// <summary>Its file shown by Jump to Source: a window over the editors closes so the file shows; a tab among them stays.</summary>
    void GiveWay();
}
