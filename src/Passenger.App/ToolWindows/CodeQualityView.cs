using Avalonia.Controls;
using Passenger.Core;

namespace Passenger.App.ToolWindows;

/// <summary>The Code Quality window's tabs.</summary>
public enum CodeQualityTab
{
    Clones,
    Metrics,
    Map,
}

/// <summary>The Code Quality window: what is said of the code as a whole, each a tab of its header (<see cref="Tabs"/>), Clones,
/// Code Metrics and the Dependency Map, whose actions open its own. A tab's page is made as it is first shown or asked for,
/// and stays as it was left while another shows.</summary>
public sealed class CodeQualityView : Panel
{
    private readonly ToolTabs.Strip<CodeQualityTab> tabs = new();
    private readonly Func<CodeQualityTab, Control> make;
    private readonly Dictionary<CodeQualityTab, Control> pages = [];

    public CodeQualityView(Func<CodeQualityTab, Control> make)
    {
        this.make = make;
        foreach (CodeQualityTab tab in Enum.GetValues<CodeQualityTab>())
        {
            tabs.Add(tab, TitleOf(tab));
        }
        tabs.Chosen += (_, tab) => Show(tab);
        Show(CodeQualityTab.Clones);
    }

    /// <summary>The tabs' names, in their order.</summary>
    public static IReadOnlyList<Words> TabNames { get; } = [.. Enum.GetValues<CodeQualityTab>().Select(TitleOf)];

    private static Words TitleOf(CodeQualityTab tab) => tab switch
    {
        CodeQualityTab.Clones => ToolWindowTitles.Clones,
        CodeQualityTab.Metrics => ToolWindowTitles.CodeMetrics,
        _ => ToolWindowTitles.DependencyMap,
    };

    /// <summary>The tabs, for the window's header.</summary>
    public Control Tabs => tabs;

    /// <summary>The tab open.</summary>
    public CodeQualityTab Open { get; private set; }

    /// <summary>Another tab was opened.</summary>
    public event EventHandler? OpenChanged;

    /// <summary>A tab's page where it is made already; null until then.</summary>
    public Control? Made(CodeQualityTab tab) => pages.GetValueOrDefault(tab);

    /// <summary>A tab's page, made the first time it is asked for.</summary>
    public Control PageOf(CodeQualityTab tab)
    {
        if (!pages.TryGetValue(tab, out Control? page))
        {
            page = pages[tab] = make(tab);
            page.IsVisible = tab == Open;
            Children.Add(page);
        }
        return page;
    }

    public void Show(CodeQualityTab tab)
    {
        Open = tab;
        tabs.Choice = tab;
        PageOf(tab);
        foreach ((CodeQualityTab each, Control page) in pages)
        {
            page.IsVisible = each == tab;
        }
        OpenChanged?.Invoke(this, EventArgs.Empty);
    }
}
