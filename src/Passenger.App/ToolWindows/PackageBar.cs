using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>What a package window gives the bar over its list (<see cref="PackageBar"/>).</summary>
internal interface IPackageWindow
{
    /// <summary>Whether the window is filling the bar's choice itself, which lists nothing again.</summary>
    bool Choosing { get; }

    /// <summary>The last change's words let go, so the list's own show.</summary>
    void LetGo();

    /// <summary>Lists again.</summary>
    Task RefreshAsync();

    /// <summary>Asks for one of the window's actions.</summary>
    void Request(string action);
}

/// <summary>The bar over a package window's list, one for every package window (the NuGet window's, Unity Packages'): the
/// choice of where a search asks, Prerelease, Refresh and Update All as the window's actions, and the status beside them;
/// a change of the choice or of Prerelease, or a pause in the typing of the search, lists again with the last change's
/// words let go.</summary>
internal sealed class PackageBar
{
    private readonly IPackageWindow window;

    /// <param name="window">The window the bar is over.</param>
    /// <param name="choiceName">The choice's accessible name.</param>
    /// <param name="choiceTip">The choice's tip.</param>
    /// <param name="refresh">The window's action listing again, with its title.</param>
    /// <param name="updateAll">The window's action making every update listed.</param>
    public PackageBar(IPackageWindow window, Words choiceName, Words choiceTip, (string Action, Words Title) refresh, string updateAll)
    {
        this.window = window;
        Chooser = new ToolDropDown { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Small, 0, Gaps.Normal, 0) };
        Chooser[ShownWords.NameProperty] = choiceName;
        Chooser[ShownWords.TipProperty] = choiceTip;
        Chooser.SelectionChanged += (_, _) =>
        {
            if (!window.Choosing)
            {
                ListAgain();
            }
        };
        Prerelease = new CheckBox { [ShownWords.ContentProperty] = ToolWindowWords.Prerelease, VerticalAlignment = VerticalAlignment.Center };
        Prerelease.IsCheckedChanged += (_, _) => ListAgain();
        Status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Wide, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        Status.Classes.Add(StyleClasses.Muted);
        Refresh = ToolButtons.Of(refresh.Action, IconKeys.Rerun, refresh.Title, window.Request);
        Refresh.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        UpdateAll = new Button { [ShownWords.ContentProperty] = ToolWindowWords.UpdateAll, Focusable = false, IsVisible = false, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        ToolButtons.Grey(UpdateAll, Refusals.UpdatesNotShown);
        UpdateAll.Click += (_, _) => window.Request(updateAll);
    }

    public ComboBox Chooser { get; }

    public CheckBox Prerelease { get; }

    public TextBlock Status { get; }

    public Button Refresh { get; }

    public Button UpdateAll { get; }

    /// <summary>Shows Update All where it does more than the chosen package's own buttons: with several updates listed.</summary>
    public void ShowUpdateAll(bool several) => UpdateAll.IsVisible = several;

    /// <summary>The search's typing heard: the last change's words let go at once, and <paramref name="searched"/> run once
    /// the typing pauses.</summary>
    public Debounce Typing(TextBox search, Func<Task> searched)
    {
        Debounce typing = new(TimeSpan.FromMilliseconds(300), searched);
        TypedText.Hear(search, () =>
        {
            window.LetGo();
            typing.Restart();
        });
        return typing;
    }

    /// <summary>Lists again, the last change's words let go.</summary>
    private void ListAgain()
    {
        window.LetGo();
        IdeErrors.Observe(window.RefreshAsync());
    }
}

/// <summary>The keys of a package window as a press changes a package. The button pressed goes as the change lands and the
/// rows are made again, so the keys, where they are in the window or nowhere, go to the chosen package's row and stay on it
/// through every listing after: the arrows go on from there, and Undo takes the change back, never the search's typing.</summary>
internal sealed class PackageKeys(Control window, ListBox list)
{
    /// <summary>Whether the row with the keys went with none in its place, the next rows to take them.</summary>
    private bool lost;

    /// <summary>A button of the window that changes packages pressed; an agent's press moves no keys.</summary>
    public void Pressed()
    {
        if (!AgentAsks.Beside && !AgentAsks.Inputting && (OnNothing || window.IsKeyboardFocusWithin))
        {
            Hold();
        }
    }

    /// <summary>The rows listed again by <paramref name="fill"/>, the chosen one with the keys where a row had them.</summary>
    public void Listed(Action fill)
    {
        bool had = list.IsKeyboardFocusWithin || (lost && OnNothing);
        fill();
        lost = false;
        if (had)
        {
            Hold();
        }
    }

    private bool OnNothing => TopLevel.GetTopLevel(window)?.FocusManager?.GetFocusedElement() is null or TopLevel;

    private void Hold() => lost = !ListKeys.Hold(list, chooseFirst: true);
}
