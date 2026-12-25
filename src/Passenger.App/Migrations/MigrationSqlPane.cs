using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Migrations;

/// <summary>The SQL the chosen migration runs, beside the list; else why there is none to show, with Refresh offered where a
/// build brings it.</summary>
public sealed class MigrationSqlPane : Panel
{
    private readonly ScrollViewer code = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsVisible = false };
    private readonly EmptyState placeholder = new();
    private EfSqlShown? shown;

    public MigrationSqlPane()
    {
        Name = "MigrationSql";
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        Children.AddRange([code, placeholder]);
        Show(null);
    }

    /// <summary>A link asked for one of the window's actions.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>The SQL shown; null while words stand in its place.</summary>
    public string? Sql => code.IsVisible ? shown?.Sql : null;

    /// <summary>Shows a migration's SQL or what is said for it; with null, that none is chosen.</summary>
    public void Show(EfSqlShown? next)
    {
        next ??= new EfSqlShown(null, MigrationsWords.ChooseForSql);
        if (next == shown)
        {
            return;
        }
        if (next.Sql is { } sql && sql != shown?.Sql)
        {
            ColouredCode shownCode = ColouredCode.Of(sql, Languages.Language.Sql);
            shownCode.Margin = new Thickness(Gaps.Small);
            shownCode.VerticalAlignment = VerticalAlignment.Top;
            code.Content = shownCode;
            code.Offset = default;
        }
        shown = next;
        code.IsVisible = next.Sql is not null;
        placeholder.IsVisible = next.Sql is null;
        placeholder.Say(next.Said);
        placeholder.Offer(next.Refreshes ? AppActions.MigrationsRefresh : null, ActionTitles.MigrationsRefresh);
    }
}
