using Passenger.App.Testing;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Coverage in the window: runs of tests with their coverage measured, each open file's lines marked in its gutter
/// as the run left them (<see cref="CoveredLines"/>), the Coverage window's tree of what each project, namespace, type and
/// member came to, and the coverage exported as one Cobertura report where the person names.</summary>
public partial class MainWindow
{
    private CoverageView? coverage;

    /// <summary>The Coverage tool window, built as it is first shown or asked for.</summary>
    public CoverageView CoverageWindow => coverage ?? (CoverageView)Dock[ToolWindowIds.Coverage].Content;

    /// <summary>Asks the person where to export the coverage, in the system's own panel, starting in the open folder; null
    /// where they chose nowhere.</summary>
    public Func<Task<string?>> PickCoverageExport
    {
        get => pickCoverageExport ?? PickCoverageExportAsync;
        set => pickCoverageExport = value;
    }

    private Func<Task<string?>>? pickCoverageExport;

    private void AddCoverage()
    {
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Coverage, ToolWindowTitles.Coverage, IconKeys.Coverage, () =>
        {
            CoverageView view = new();
            coverage = view;
            view.ActionRequested += (_, action) => Request(action);
            view.GoToRequested += (_, node) => IdeErrors.Observe(GoToMeasuredAsync(node));
            view.Show(session.Tests.Coverage, session.Tests.Unmeasured);
            return view;
        }, Docking.ToolAnchor.RightTop)
        {
            Purpose = ToolWindowPurposes.Coverage,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.WhenShown,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowCoverage,
            Menus = [new MenuPlace("Tests", 2, 1)],
            ExpandAll = () => CoverageWindow.ExpandAll(),
            CollapseAll = () => CoverageWindow.CollapseAll(),
        });
        Editors.Opened += (_, document) => MarkCoverage(session, document);
    }

    /// <summary>Goes to where a row's first line stands now.</summary>
    private Task GoToMeasuredAsync(CoverageNode node) =>
        node.Path is { } path && session.Tests.Coverage is { } measured && Editors.TextOf(path) is { } text && measured.LineNow(path, node.Line, TestReachState.LinesOf(text.ToString())) is { } line
            ? GoToReportedAsync(path, line) : GoToReportedAsync(node.Path, node.Line, compiled: true);

    /// <summary>A session's coverage marks the open files and fills the Coverage window while it is the window's.</summary>
    private void BindCoverage(ProjectSession next)
    {
        next.Tests.CoverageChanged += (_, _) => WhileBound(next, () => ShowCoverage(next));
        ShowCoverage(next);
    }

    private void ShowCoverage(ProjectSession of)
    {
        foreach (OpenDocument document in Editors.Documents)
        {
            MarkCoverage(of, document);
        }
        coverage?.Show(of.Tests.Coverage, of.Tests.Unmeasured);
    }

    /// <summary>A file's lines marked as the session's coverage measured them, each where it stands in the text now; none for a line
    /// changed since.</summary>
    private static void MarkCoverage(ProjectSession of, OpenDocument document) =>
        document.Coverage = document.HoldsText && of.Tests.Coverage is { } measured && measured.In(document.Path).Count > 0
            && measured.Marks(document.Path, TestReachState.LinesOf(document.Text.Snapshot.ToString())) is { Count: > 0 } lines
            ? new CoveredLines(document.Text, lines) : null;

    /// <summary>The Coverage window forward after the person's own run with coverage, once it measured some.</summary>
    private void ShowMeasured(bool asked, ProjectSession running)
    {
        if (asked && session == running && running.Tests.Coverage is { Files.Count: > 0 })
        {
            ShowToolWindow(ToolWindowIds.Coverage);
        }
    }

    /// <summary>Export Coverage as Cobertura: the coverage measured written as one Cobertura report where the person names,
    /// as one step of Undo where that is the folder's.</summary>
    private async Task ExportCoverageAsync()
    {
        if (session.Tests.Coverage is not { } measured || await PickCoverageExport() is not { } path)
        {
            return;
        }
        string text = measured.ToCobertura();
        Words? refused = await ExportAsync(TestingWords.ExportCoverageCommand, path, text);
        Say(refused is null ? Testing.TestingWords.CoverageExported(PathNames.Shown(path, Folder)) : Testing.TestingWords.CoverageNotExported(refused));
    }

    private Task<string?> PickCoverageExportAsync() => Pickers.SaveAsync(this, ActionTitles.ExportCoverage.TrimmedEnd('…'), "coverage.cobertura.xml", "xml",
        Pickers.Type(Testing.TestingWords.CoberturaReports, ["*.xml"]), Folder);
}
