using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;

namespace Passenger.App.ToolWindows;

/// <summary>A nuget.config file's feeds in the NuGet window's Sources tab, edited in place as every such table is
/// (<see cref="EditableTable"/>): each a row of whether it is enabled, its name and its source, a lock where the file holds
/// credentials for it, and Edit and Delete Feed; one the file names that a restore does not use greyed, saying why; and
/// where the file names none, a muted line saying so in place of rows. The feeds a restore uses stand under the same
/// titles (<see cref="Summary"/>).</summary>
public sealed class FeedsTable : EditableTable
{
    public FeedsTable()
        : base("32,2*,3*,28,32,32", [Words.Verbatim(string.Empty), ToolWindowWords.FeedNameColumn, ToolWindowWords.FeedSourceColumn])
    {
    }

    /// <summary>The file's feeds, each with whether a restore uses it and reads it enabled, and what its box and buttons do.</summary>
    /// <param name="refused">Why the file's feeds are never changed here (a machine-wide file); null where they may be.</param>
    public void Set(IReadOnlyList<(ConfigFeed Feed, bool Used, bool Enabled)> feeds, Words? refused, Action<ConfigFeed, bool> enable, Action<ConfigFeed> edit,
        Action<ConfigFeed> delete) => Setting(() =>
    {
        Table.Children.Clear();
        SayInstead(feeds.Count == 0 ? ToolWindowWords.NoFeedsInFile : null);
        foreach ((ConfigFeed feed, bool used, bool enabled) in feeds)
        {
            Table.Children.Add(Row(feed, used, enabled, refused, enable, edit, delete));
        }
    });

    private Border Row(ConfigFeed feed, bool used, bool enabled, Words? refused, Action<ConfigFeed, bool> enable, Action<ConfigFeed> edit, Action<ConfigFeed> delete)
    {
        CheckBox toggle = CheckRows.Box();
        toggle.IsChecked = enabled;
        toggle.HorizontalAlignment = HorizontalAlignment.Center;
        // A box with no words of its own: named, so its tip says what it is before why it is greyed.
        ToolButtons.Grey(ToolButtons.Tip(toggle, ToolWindowWords.FeedEnabledBox), refused);
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (!IsSetting)
            {
                enable(feed, toggle.IsChecked == true);
            }
        };
        TextBlock name = new() { Classes = { StyleClasses.Strong }, Text = feed.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(Gaps.Normal, 0) };
        TextBlock source = new() { Classes = { StyleClasses.Muted }, Text = feed.Value, VerticalAlignment = VerticalAlignment.Center, TextTrimming = PathTrimming.LastNames, Margin = new Thickness(Gaps.Normal, 0) };
        Control locked = new Panel();
        if (feed.Username is not null || feed.HasPassword)
        {
            PathIcon held = new() { Classes = { StyleClasses.Small }, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            held.Bind(PathIcon.DataProperty, held.GetResourceObservable(IconKeys.Lock));
            ShownWords.Set(held, ToolTip.TipProperty, feed.Username is { } user ? ToolWindowWords.CredentialsFor(Words.Verbatim(user)) : ToolWindowWords.CredentialsHere);
            locked = held;
        }
        Button change = ToolButtons.Of(IconKeys.Edit, ToolWindowWords.EditFeed, () => edit(feed));
        Button remove = ToolButtons.Of(IconKeys.Clear, ToolWindowWords.DeleteFeed, () => delete(feed));
        ToolButtons.Grey(change, refused);
        ToolButtons.Grey(remove, refused);
        Border row = Ruled(toggle, name, source, locked, change, remove);
        // As tall as every row a person checks, its buttons centred in it.
        ((Grid)row.Child!).Height = ListRow.Height;
        ((Grid)row.Child!).Tag = feed.Name;
        if (!used)
        {
            ListRow.Dim(row.Child!, true);
            ShownWords.Set(row, ToolTip.TipProperty, ToolWindowWords.FeedNotUsed);
        }
        return row;
    }

    /// <summary>The feeds a restore uses, in its order, under their titles: each its name, its source and, where it is
    /// disabled, that it is, the file naming it in its tip; a feed disabled dimmed.</summary>
    public static Border Summary(IEnumerable<FeedSource> feeds)
    {
        ColumnTitles titles = ColumnTitles.Of("2*,3*,100", [ToolWindowWords.FeedNameColumn, ToolWindowWords.FeedSourceColumn]);
        StackPanel rows = new();
        foreach (FeedSource feed in feeds)
        {
            Words from = feed.DefinedIn is { } file ? Words.Verbatim(RecentRow.Home(file)) : ToolWindowWords.FromEnvironment;
            Border line = titles.Ruled(
                new TextBlock { Text = feed.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0) },
                new TextBlock { Classes = { StyleClasses.Muted }, Text = feed.Source, TextTrimming = PathTrimming.LastNames, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0) },
                new TextBlock { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = feed.Enabled ? null : ToolWindowWords.FeedDisabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            ListRow.Dim(line.Child!, !feed.Enabled);
            string enabled = feed.Enabled ? "true" : "false";
            Words said = feed.Credentials is { } held ? ToolWindowWords.FeedFromWith(enabled, from, Words.Verbatim(held.Username)) : ToolWindowWords.FeedFrom(enabled, from);
            ShownWords.Set(line, ToolTip.TipProperty, feed.Withheld is { } withheld ? ToolWindowWords.FeedWithheld(said, withheld) : said);
            rows.Children.Add(line);
        }
        return new Border { Classes = { StyleClasses.Framed }, ClipToBounds = true, Child = new DockPanel { Children = { titles, rows } } };
    }
}
