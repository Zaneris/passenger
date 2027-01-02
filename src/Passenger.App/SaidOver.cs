using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Where a file sets a value a row shows: the file, and the line (from 1), or for a JSON file the
/// <paramref name="Member"/> by its path from the root ("xamlFormat.attributeStyle"), looked up as it is gone to.</summary>
public sealed record SetPlace(string Path, int Line, string? Member = null)
{
    /// <summary>The place as a link's tip names it.</summary>
    public Words Named => Words.Verbatim(Member is null ? string.Create(CultureInfo.InvariantCulture, $"{PathNames.Shown(Path, null)}:{Line}") : PathNames.Shown(Path, null));
}

/// <summary>A line said over a row's value ("./.editorconfig sets max_line_length = 120 for *.gd"), the place it leads to, null for
/// words that lead nowhere, and what it does instead of going to a place.</summary>
public sealed record SaidLine(Words Said, SetPlace? Place = null)
{
    /// <summary>What a click does where the line's way is an action rather than a place.</summary>
    public Action? Act { get; init; }
}

/// <summary>What files say over a setting, under its row in Settings and in a project's Properties: a line for each, a link
/// to the place that sets it, one under another, wrapping where the row's editor ends; hidden while nothing is said.</summary>
public sealed class SaidOver : StackPanel
{
    private readonly Action<SetPlace>? goTo;

    private IReadOnlyList<SaidLine> lines = [];

    /// <param name="goTo">Goes to a line's place; with none, the lines are words alone.</param>
    public SaidOver(Action<SetPlace>? goTo)
    {
        this.goTo = goTo;
        Spacing = Gaps.Hair;
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Left;
    }

    /// <summary>Styled as the panel it is.</summary>
    protected override Type StyleKeyOverride => typeof(StackPanel);

    /// <summary>The lines said, set anew only where they differ, so a link with the keys keeps them.</summary>
    public IReadOnlyList<SaidLine> Lines
    {
        get => lines;
        set
        {
            if (value.SequenceEqual(lines))
            {
                return;
            }
            lines = value;
            Children.Clear();
            Children.AddRange(value.Select(Line));
            IsVisible = value.Count > 0;
        }
    }

    /// <summary>The lines as a person reads them, one to a line; null while nothing is said.</summary>
    public string? Text => lines.Count == 0 ? null : string.Join('\n', lines.Select(l => l.Said.Shown));

    /// <summary>The links among the lines.</summary>
    public IEnumerable<Button> Links => Children.OfType<Button>();

    private Control Line(SaidLine line)
    {
        TextBlock words = new WrappingWords { [ShownWords.TextProperty] = line.Said, HorizontalAlignment = HorizontalAlignment.Left };
        if ((line.Place is null || goTo is null) && line.Act is null)
        {
            words.Classes.Add(StyleClasses.SaidOver);
            return words;
        }
        Button link = new() { Classes = { StyleClasses.Link }, Content = words, [ShownWords.NameProperty] = line.Said, HorizontalAlignment = HorizontalAlignment.Left };
        if (line.Act is { } act)
        {
            link.Click += (_, _) => act();
        }
        else if (line.Place is { } place)
        {
            ShownWords.Set(link, ToolTip.TipProperty, place.Named);
            link.Click += (_, _) => goTo!(place);
        }
        return link;
    }
}
