using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Navigation;

/// <summary>Find Action: every action by name, narrowed as words are typed, those that can run where it was opened before
/// those greyed, each part in its order (the recently run ones leading while nothing is typed), each with its group,
/// shortcut and mouse shortcut; Enter or a double-click runs the chosen one, Escape gives up.</summary>
public sealed class ActionPopup : SearchPopup<IdeAction>
{
    private readonly ActionRegistry actions;
    private readonly ActionContext context;
    private readonly IReadOnlyList<string> recent;

    public ActionPopup(ActionRegistry actions, ActionContext context, IReadOnlyList<string> recent, string? initialQuery = null)
        : base(NavigationWords.Actions, NavigationWords.TypeAction, PopupFrame.Wide, initialQuery)
    {
        this.actions = actions;
        this.context = context;
        this.recent = recent;
        QueryChanged();
    }

    protected override void QueryChanged()
    {
        IReadOnlyList<IdeAction> found = actions.Find(Query);
        // What can run now first, each part in the order the words found it, or by group with nothing typed.
        ILookup<bool, IdeAction> runs = found.ToLookup(action => action.CanRun(context));
        IEnumerable<IdeAction> runnable = runs[true];
        if (Query.Trim().Length == 0)
        {
            runnable = [.. recent.Select(id => runs[true].FirstOrDefault(a => a.Id == id)).OfType<IdeAction>(), .. runs[true].Where(a => !recent.Contains(a.Id))];
        }
        Show([.. runnable, .. runs[false]], NavigationWords.NoActionsMatch);
    }

    /// <summary>An action's row: its title, greyed where it cannot run with why in its tip, as a menu's item greyed says
    /// it, its group, and its shortcuts at the right.</summary>
    protected override Control Row()
    {
        TextBlock title = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock group = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Wide, 0, 0, 0) };
        group.Classes.Add(StyleClasses.Muted);
        // Its keys stay whole, a shortcut cut short naming none.
        TextBlock keys = ListRow.DetailText();
        ShrinkingRow.SetKeepsWidth(keys, true);
        // Transparent so the pointer anywhere along the row meets its tip.
        ShrinkingRow row = new() { Height = ListRow.Height, Margin = ListRow.Inset, Background = Brushes.Transparent, Children = { title, group, keys } };
        return row.Showing<IdeAction>(action =>
        {
            ShownWords.Set(title, TextBlock.TextProperty, action.Title);
            // Listed, so it can be found, but greyed: it cannot run here.
            Words? why = actions.WhyNot(action.Id, context);
            title.Classes.Set(StyleClasses.Muted, why is not null);
            ShownWords.Set(row, ToolTip.TipProperty, why);
            ShownWords.Set(group, TextBlock.TextProperty, action.Group);
            ShownWords.Set(keys, TextBlock.TextProperty, actions.ShortcutsShown(action.Id));
        });
    }
}
