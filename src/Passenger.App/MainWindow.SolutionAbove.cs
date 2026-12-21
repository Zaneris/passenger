using Passenger.App.State;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A folder opened below the solution that names its projects (a project's own folder, a file's) says so in the
/// banner over the window's middle, naming the solution, as what the window counts, finds and builds is the folder's
/// alone: Open Solution opens it in the window, the files open now kept in its tabs, and the banners' one Hide hides it.</summary>
public partial class MainWindow
{
    /// <summary>The solution above the open folder that names its projects, as last read; null where none does.</summary>
    private string? solutionAbove;

    /// <summary>Counts the reads, so only the newest one's answer stands.</summary>
    private int solutionAboveReads;

    /// <summary>What the banner naming the solution above says, null while it says nothing.</summary>
    public string? SolutionAboveSaid => SolutionBanner.Said;

    private void AddSolutionAbove()
    {
        SolutionBanner.Link(WindowWords.OpenSolutionAbove, OpenSolutionAbove);
        HideLink(SolutionBanner, () => solutionAbove is { } above && session.Folder is { } folder ? SolutionAboveKey(folder, above) : null, ShowSolutionAbove);
    }

    /// <summary>The session's folder looked above for its solution as it opens and as its workspace is read again.</summary>
    private void BindSolutionAbove(ProjectSession next)
    {
        solutionAbove = null;
        ShowSolutionAbove();
        next.WorkspaceChanged += (_, _) => WhileBound(next, () => IdeErrors.Observe(ReadSolutionAboveAsync()));
        IdeErrors.Observe(ReadSolutionAboveAsync());
    }

    private async Task ReadSolutionAboveAsync()
    {
        UiThread.Check();
        int read = ++solutionAboveReads;
        ProjectSession reading = session;
        string? above = reading.Folder is { } folder ? await BackgroundWork.Run(() => WorkspaceModel.SolutionAbove(folder)) : null;
        if (read == solutionAboveReads && session == reading)
        {
            solutionAbove = above;
            ShowSolutionAbove();
        }
    }

    private void ShowSolutionAbove()
    {
        UiThread.Check();
        SolutionBanner.Say(solutionAbove is { } above && session.Folder is { } folder && !BannerHidden(SolutionAboveKey(folder, above))
            ? WindowWords.PartOfSolutionAbove(Path.GetFileName(above))
            : null);
    }

    private static string SolutionAboveKey(string folder, string solution) => HiddenBanner.Key(HiddenBanner.SolutionAbove, $"{folder}|{solution}");

    /// <summary>Open Solution: the solution above opened in the window as Open opens one, then the files open now opened
    /// again beside its own, the one in front last.</summary>
    private void OpenSolutionAbove()
    {
        if (solutionAbove is not { } solution)
        {
            return;
        }
        List<string> files = [.. Editors.Documents.Where(d => !d.OfNoFile).Select(d => d.Path)];
        string? front = Editors.ActiveFile?.Path;
        PassengerApp.OpenProject(solution, OpenTarget.ThisWindow, this, window => window.OpenAgain(files, front));
    }

    /// <summary>Files another folder of the window had open, opened behind, the one it showed in front.</summary>
    private void OpenAgain(IReadOnlyList<string> files, string? front)
    {
        foreach (string file in files.Where(f => f != front))
        {
            Editors.Open(file, focus: false);
        }
        if (front is not null)
        {
            OpenFile(front);
        }
    }
}
