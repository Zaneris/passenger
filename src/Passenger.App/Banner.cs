using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A line of words over what it speaks of (an editor's file, a console's program), docked at its top on the
/// banner's tint with no rule under it, its links at its right, as tall as a control. Narrower than its words, it ends
/// them in an ellipsis and shows them whole when the pointer rests on them; one that must be read whole (a previewer's
/// error, why a tree shows nothing) wraps them instead (<see cref="Wrapping"/>). Hidden until it has something to say.
/// UiRulesTests fails a banner built by hand.</summary>
public sealed class Banner : Border
{
    private readonly TextBlock words = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Wide, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DockPanel line = new();

    public Banner()
        : this(wraps: false)
    {
    }

    private Banner(bool wraps)
    {
        DockPanel.SetDock(this, Dock.Top);
        // A wrapping banner grows a line at a time from a control's height, its lines a small step in from its edges.
        this.Bind(wraps ? MinHeightProperty : HeightProperty, this.GetResourceObservable(TokenKeys.ControlHeight));
        if (wraps)
        {
            Padding = new Thickness(0, Gaps.Small);
            words.TextWrapping = TextWrapping.Wrap;
            words.TextTrimming = TextTrimming.None;
        }
        IsVisible = false;
        line.Children.Add(words);
        Child = line;
        this.Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Banner));
    }

    /// <summary>A banner whose words wrap to lines of their own, in the error's colour where they say a failure.</summary>
    public static Banner Wrapping(bool error = false)
    {
        Banner banner = new(wraps: true);
        if (error)
        {
            banner.words.Classes.Add(StyleClasses.Error);
        }
        return banner;
    }

    /// <summary>The warning's mark beside words that warn, at their top and a step before them.</summary>
    public static PathIcon WarningMark()
    {
        PathIcon warning = new() { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        warning.Bind(PathIcon.DataProperty, warning.GetResourceObservable(IconKeys.Problems));
        warning.Bind(PathIcon.ForegroundProperty, warning.GetResourceObservable(TokenKeys.Warning));
        return warning;
    }

    /// <summary>Styled as the Border it is.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>What it says, null while it says nothing.</summary>
    public string? Said => IsVisible ? words.Text : null;

    /// <summary>Shows the banner saying <paramref name="said"/>, or hides it for null.</summary>
    public void Say(Words? said)
    {
        ShownWords.Set(words, TextBlock.TextProperty, said);
        ShownWords.Set(words, ToolTip.TipProperty, words.TextWrapping == TextWrapping.Wrap ? null : said);
        IsVisible = said is not null;
    }

    /// <summary>A link at the banner's right, left of those before it, running <paramref name="run"/> when clicked.</summary>
    public Button Link(Words? text, Action run)
    {
        Button link = Placed(new Button { [ShownWords.ContentProperty] = text });
        link.Click += (_, e) =>
        {
            e.Handled = true;
            run();
        };
        return link;
    }

    /// <summary>A link at the banner's right, left of those before it, that copies what it is given (a code the person
    /// types elsewhere), saying Copied once it has.</summary>
    public CopyButton Copy(Words label) => Placed(new CopyButton(label));

    private T Placed<T>(T link)
        where T : Button
    {
        link.Classes.Add(StyleClasses.Link);
        link.Classes.Add(StyleClasses.Caption);
        link.VerticalAlignment = VerticalAlignment.Center;
        link.Margin = new Thickness(0, 0, Gaps.Wide, 0);
        DockPanel.SetDock(link, Dock.Right);
        line.Children.Insert(line.Children.Count - 1, link);
        return link;
    }
}
