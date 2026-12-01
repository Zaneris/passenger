using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.AgentMode.Issues;

namespace Passenger.App.AgentMode;

/// <summary>An issue's card, a row of its column's list drawn as a card: its number muted in the code font and its title,
/// the first line of what it is for, the tag its state needs (in the warning's colour, and the card framed so, where that
/// state waits for the person), its plan's to-dos ticked of all, and what an agent does on it now. A landed card stands
/// faint, its work behind it.</summary>
public static class IssueCard
{
    /// <summary>The most lines a card gives what its issue is for.</summary>
    public const int SummaryLines = 2;

    /// <summary>A card's row, made once and handed each card its list shows.</summary>
    public static Control Row()
    {
        TextBlock number = new() { Classes = { StyleClasses.Code, StyleClasses.Muted }, Margin = new Thickness(0, 0, Gaps.Small, 0) };
        TextBlock title = new() { Classes = { StyleClasses.Strong }, TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(number, Dock.Left);
        DockPanel head = new() { Children = { number, title } };
        TextBlock summary = MutedText.CaptionWrapped("");
        summary.MaxLines = SummaryLines;
        summary.TextTrimming = TextTrimming.CharacterEllipsis;
        Border tag = Tags.Of(null, ground: TokenKeys.Selected);
        Border waits = Tags.Of(null, TokenKeys.Warning, TokenKeys.Selected);
        StackPanel tags = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Small, Children = { tag, waits } };
        TextBlock toDoWords = MutedText.Caption("");
        ProgressBar toDoBar = new() { Minimum = 0 };
        StackPanel toDos = new() { Spacing = Gaps.Tight, Children = { toDoWords, toDoBar } };
        TextBlock doing = new() { Classes = { StyleClasses.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
        doing.Bind(TextBlock.ForegroundProperty, doing.GetResourceObservable(TokenKeys.Link));
        Border card = new()
        {
            Classes = { StyleClasses.Card },
            Child = new StackPanel { Spacing = Gaps.Normal, Children = { head, summary, tags, toDos, doing } },
        };
        return card.Showing<BoardCard>(shown =>
        {
            number.Text = $"#{shown.Id}";
            title.Text = shown.Title;
            summary.Text = shown.Summary;
            summary.IsVisible = shown.Summary is not null;
            Tags.WordsOf(shown.WaitsForPerson ? waits : tag).Text = shown.Tag;
            tag.IsVisible = shown.Tag is not null && !shown.WaitsForPerson;
            waits.IsVisible = shown.Tag is not null && shown.WaitsForPerson;
            tags.IsVisible = shown.Tag is not null;
            card.Classes.Set(StyleClasses.Waits, shown.WaitsForPerson);
            toDos.IsVisible = shown.ToDos > 0 && shown.Column != BoardColumn.Landed;
            toDoWords.Text = $"To-dos: {shown.ToDosDone} of {shown.ToDos}";
            toDoBar.Maximum = Math.Max(1, shown.ToDos);
            toDoBar.Value = shown.ToDosDone;
            doing.Text = shown.Doing;
            doing.IsVisible = shown.Doing is not null;
            ListRow.Dim(card, shown.Column == BoardColumn.Landed);
        });
    }
}
