using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.History;

/// <summary>The Local History tool window: a tab for each history Show History opens (a file's, a folder's, the
/// project's), its tabs in the window's header, under a banner while Local History keeps nothing new. Show History again
/// for the same thing goes back to its tab; a tab's × closes it. The tabs are the open folder's, and go with it.</summary>
public sealed class LocalHistoryView : DockPanel
{
    private readonly List<HistoryTab> histories = [];
    private readonly ToolWindows.ToolTabs.Strip<HistoryTab> tabs = new();
    private readonly ContentControl body = new();
    private readonly EmptyState empty;

    /// <summary>Says Local History keeps nothing new, over whatever the window shows of what it kept.</summary>
    private readonly Banner off = Banner.Wrapping();

    public LocalHistoryView()
    {
        empty = new EmptyState(HistoryWords.VersionsShownHere);
        empty.Offer(AppActions.ShowProjectHistory, ActionTitles.ShowProjectHistory);
        empty.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        body.Content = empty;
        Children.Add(off);
        Children.Add(body);
        tabs.Chosen += (_, tab) => Show(tab);
        // Later than what is showing the window, which may be about to show a history in it.
        AttachedToVisualTree += (_, _) => UiThread.Post(() =>
        {
            if (Shown is null && this.IsAttachedToVisualTree())
            {
                CameEmpty?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    /// <summary>The window came by itself, with no history to show.</summary>
    public event EventHandler? CameEmpty;

    /// <summary>What the banner says while Local History keeps nothing new; null hides it.</summary>
    public void SayOff(Words? why) => off.Say(why);

    /// <summary>What the banner says, null while it is hidden.</summary>
    public string? Off => off.Said;

    /// <summary>An action its empty state's link asks the window for.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>The tabs, for the tool window's header.</summary>
    public Control Tabs => tabs;

    public IReadOnlyList<string> Titles => [.. histories.Select(TitleOf)];

    /// <summary>The tab shown, if any.</summary>
    public HistoryTab? Shown { get; private set; }

    /// <summary>A history's tab: the one open for the path, else a new one after the others, made by <paramref name="make"/>.</summary>
    public HistoryTab Show(string path, Func<HistoryTab> make)
    {
        HistoryTab tab = histories.FirstOrDefault(h => PathNames.Same(h.Path, path)) ?? Add(make());
        Show(tab);
        return tab;
    }

    /// <summary>A file or folder moved: the histories of it, and of what is under it, go on under its new name.</summary>
    public void Move(string from, string to) => histories.ForEach(history => history.Move(from, to));

    /// <summary>Closes a tab, as its × does; the one before it is shown when it was.</summary>
    public void Close(HistoryTab tab)
    {
        int at = histories.IndexOf(tab);
        if (at < 0)
        {
            return;
        }
        histories.RemoveAt(at);
        tab.Close();
        if (Shown == tab)
        {
            Show(histories.Count == 0 ? null : histories[Math.Max(0, at - 1)]);
        }
        else
        {
            DrawTabs();
        }
    }

    /// <summary>Every tab goes: the folder they were of was left.</summary>
    public void CloseAll()
    {
        foreach (HistoryTab tab in histories)
        {
            tab.Close();
        }
        histories.Clear();
        Show(null);
    }

    private HistoryTab Add(HistoryTab tab)
    {
        histories.Add(tab);
        tab.Renamed += (_, _) => DrawTabs();
        return tab;
    }

    private static string TitleOf(HistoryTab tab) => Path.GetFileName(Path.TrimEndingDirectorySeparator(tab.Path));

    private void Show(HistoryTab? tab)
    {
        Shown = tab;
        body.Content = tab ?? (Control)empty;
        DrawTabs();
    }

    private void DrawTabs()
    {
        tabs.Clear();
        foreach (HistoryTab tab in histories)
        {
            ShownWords.Set(tabs.Add(tab, Words.Verbatim(TitleOf(tab)), () => Close(tab)), ToolTip.TipProperty, Words.Verbatim(tab.Path));
        }
        if (Shown is not null)
        {
            tabs.Choice = Shown;
        }
    }
}
