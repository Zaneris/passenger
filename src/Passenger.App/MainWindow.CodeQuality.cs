using Passenger.App.Docking;
using Passenger.App.ToolWindows;

namespace Passenger.App;

/// <summary>The Code Quality window: the clones Find Code Clones finds, the metrics Calculate Code Metrics reports and the
/// Dependency Map, each a tab its actions open.</summary>
public partial class MainWindow
{
    /// <summary>The Code Quality window's view once it is made; null until it is first shown or asked for.</summary>
    private CodeQualityView? codeQuality;

    private CodeQualityView CodeQuality => codeQuality ?? (CodeQualityView)Dock[ToolWindowIds.CodeQuality].Content;

    private void AddCodeQuality()
    {
        Dock.Add(new ToolWindow(ToolWindowIds.CodeQuality, ToolWindowTitles.CodeQuality, IconKeys.DependencyMap, () =>
        {
            CodeQualityView view = codeQuality = new CodeQualityView(tab => tab switch
            {
                CodeQualityTab.Clones => MakeClones(),
                CodeQualityTab.Metrics => MakeCodeMetrics(),
                _ => MakeDependencyMap(),
            });
            view.OpenChanged += (_, _) =>
            {
                Dock[ToolWindowIds.CodeQuality].FollowTree();
                GiveMapRoom();
            };
            return view;
        }, ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.CodeQuality,
            Serves = ToolWindowServes.EveryFolder,
            Comes = ToolWindowComes.WhenShown,
            Leaves = ToolWindowLeaves.Emptied(LetGoOfCodeQuality),
            Action = AppActions.ShowCodeQuality,
            Tools = () => codeQuality?.Tabs,
            TabNames = CodeQualityView.TabNames,
            Chosen = () => codeQuality?.Open == CodeQualityTab.Map ? dependencyMap?.Chosen : null,
            ExpandAll = () => EachRow(clones => clones.ExpandAll(), metrics => metrics.ExpandAll(), map => map.ExpandAll()),
            CollapseAll = () => EachRow(clones => clones.CollapseAll(), metrics => metrics.CollapseAll(), map => map.CollapseAll()),
            // A class diagram's rows are its file's shapes, each opened or closed as an edit of it.
            TreeShown = () => codeQuality?.Open != CodeQualityTab.Map || dependencyMap is { Diagram: null, Tree.Opens: true },
        });

        void EachRow(Action<ClonesView> clones, Action<CodeMetricsView> metrics, Action<TreeList> map)
        {
            switch (CodeQuality.Open)
            {
                case CodeQualityTab.Clones:
                    clones(ClonesWindow);
                    break;
                case CodeQualityTab.Metrics:
                    metrics(CodeMetrics);
                    break;
                case CodeQualityTab.Map when dependencyMap is { } shown:
                    map(shown.Tree);
                    break;
            }
        }
    }

    /// <summary>What each tab found in the folder left let go of, a search still under way ended.</summary>
    private void LetGoOfCodeQuality()
    {
        LetGoOfClones();
        ResetCodeMetrics();
        dependencyMap?.LetGo();
    }

    /// <summary>Opens the Code Quality window on one of its tabs.</summary>
    public void ShowCodeQuality(CodeQualityTab tab)
    {
        CodeQuality.Show(tab);
        ShowToolWindow(ToolWindowIds.CodeQuality);
        GiveMapRoom();
    }

    /// <summary>The Dependency Map is a picture, which the bottom area gives the room it wants while the window stands there.</summary>
    private void GiveMapRoom()
    {
        if (codeQuality?.Open == CodeQualityTab.Map && Dock.IsShown(ToolWindowIds.CodeQuality))
        {
            Dock.Lift(ToolWindowIds.CodeQuality);
        }
    }
}
