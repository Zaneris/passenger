using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A line of words over what it speaks of (an editor's file, a console's program), docked at its top on the
/// banner's tint with no rule under it, as tall as a control: its links at its right where its words stand whole beside
/// them, else under the words (<see cref="Line"/>). Narrower than its words, it ends them in an ellipsis and shows them
/// whole when the pointer rests on them; one that must be read whole (a previewer's error, why a tree shows nothing)
/// wraps them instead (<see cref="Wrapping"/>). Hidden until it has something to say. UiRulesTests fails a banner built
/// by hand.</summary>
public sealed class Banner : Border
{
    private TextBlock words;
    private readonly Line line;

    /// <summary>Why it says what it says, null for no more to say; and whether it is to be told aloud, null for always.</summary>
    private Words? reason;
    private Func<bool>? tells;

    /// <summary>Whether it says something no screen reader was told, as it stood in no window then.</summary>
    private bool untold;

    public Banner()
        : this(wraps: false)
    {
    }

    private Banner(bool wraps)
    {
        words = Words(wraps);
        DockPanel.SetDock(this, Dock.Top);
        // A banner grows from a control's height as its links go under its words or its words wrap, a small step in from its edges.
        this.Bind(MinHeightProperty, this.GetResourceObservable(TokenKeys.ControlHeight));
        line = new Line(words, wraps ? 0 : Gaps.Small);
        if (wraps)
        {
            Padding = new Thickness(0, Gaps.Small);
        }
        IsVisible = false;
        Child = line;
        this.Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Banner));
    }

    /// <summary>Its words, wrapping or ended in an ellipsis.</summary>
    private static TextBlock Words(bool wraps)
    {
        TextBlock made = wraps ? new WrappingWords() : new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        made.Classes.Add(StyleClasses.Caption);
        made.VerticalAlignment = VerticalAlignment.Center;
        made.Margin = new Thickness(Gaps.Wide, 0);
        return made;
    }

    /// <summary>Whether its words wrap to lines of their own, read whole, as <see cref="Wrapping"/> makes it: set where XAML
    /// declares one, before it says anything (every banner over the window's middle).</summary>
    public bool Wraps
    {
        get => words is WrappingWords;
        set
        {
            if (value == Wraps)
            {
                return;
            }
            TextBlock made = Words(value);
            line.Swap(made, value ? 0 : Gaps.Small);
            words = made;
            Padding = value ? new Thickness(0, Gaps.Small) : default;
        }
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

    /// <summary>A banner over what a past stop shows (a recorded moment, a snapshot), on a ground of its own with the
    /// history's mark at its start, so it reads as the past and as no other notice; with <paramref name="wraps"/> its words
    /// wrap to be read whole (what a step through a recording says of where it stands).</summary>
    public static Banner Past(bool wraps = false)
    {
        Banner banner = new(wraps);
        banner.Bind(BackgroundProperty, banner.GetResourceObservable(TokenKeys.Banner_Past));
        RowIcon mark = new() { DataKey = IconKeys.History };
        banner.words.Margin = new Thickness(Gaps.Wide + RowIcon.Size + Gaps.Normal, 0, Gaps.Wide, 0);
        banner.line.Mark = mark;
        return banner;
    }

    /// <summary>The warning's mark beside words that warn, at their top and a step before them.</summary>
    public static PathIcon WarningMark() => Mark(IconKeys.Problems, TokenKeys.Warning);

    /// <summary>The mark beside words that are only to be known, where <see cref="WarningMark"/> would stand beside a warning's.</summary>
    public static PathIcon InfoMark() => Mark(IconKeys.Info, TokenKeys.Editor_Info);

    private static PathIcon Mark(string icon, string brush)
    {
        PathIcon mark = new() { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        mark.Bind(PathIcon.DataProperty, mark.GetResourceObservable(icon));
        mark.Bind(PathIcon.ForegroundProperty, mark.GetResourceObservable(brush));
        return mark;
    }

    /// <summary>Styled as the Border it is.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>What it says, null while it says nothing.</summary>
    public string? Said => IsVisible ? words.Text : null;

    /// <summary>Shows the banner saying <paramref name="said"/>, or hides it for null. It comes by itself, so a screen reader
    /// is told new words once they have stood where the person can see them, and each link says them as its help. The reason
    /// (<paramref name="why"/>) is its tip and told after them; <paramref name="tells"/>, asked as it would be told, says no
    /// where another place told the same.</summary>
    public void Say(Words? said, Words? why = null, Func<bool>? tells = null)
    {
        (reason, this.tells) = (why, tells);
        string? before = Said;
        ShownWords.Set(words, TextBlock.TextProperty, said);
        ShownWords.Set(words, ToolTip.TipProperty, said is null ? null : why ?? (words is WrappingWords ? null : said));
        foreach (Control link in line.Children.OfType<Button>())
        {
            ShownWords.Set(link, AutomationProperties.HelpTextProperty, said);
        }
        IsVisible = said is not null;
        // A failure's words are told at once as every error's are (WrappingWords).
        if (Said is { } now && now != before && !words.Classes.Contains(StyleClasses.Error))
        {
            Tell();
        }
    }

    private void Tell()
    {
        Announcer? announcer = Announcer.Of(TopLevel.GetTopLevel(this));
        untold = announcer is null;
        announcer?.TellOnceStood(() => IsEffectivelyVisible && ShownWords.Of(words, TextBlock.TextProperty) is { } said && tells?.Invoke() != false
            ? reason is { } why ? SharedWords.Sentences(said.WithoutFullStop(), why) : said : null, this);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (untold && Said is not null)
        {
            Tell();
        }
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
        // After the words and before the links made earlier, so Tab and a screen reader go as they read.
        line.Children.Insert(1, link);
        return link;
    }

    /// <summary>Whether the links shown stand under the words, as laid out last: they would not stand whole beside them.</summary>
    public bool LinksUnder => line.Under;

    /// <summary>The banner's words and its links: on one line, the links at its right, where the words stand whole beside
    /// them; else the words across the whole line, wrapped or ended in an ellipsis, and the links under them from where the
    /// words start, each line of them as many as fit, a step under the words and <c>inset</c> in from the banner's top and
    /// bottom. The links stand in the order they show beside the words, the first made at the right; a mark, where there is
    /// one, before the words' first line, in their margin.</summary>
    private sealed class Line : Panel
    {
        private TextBlock words;
        private double inset;
        private Control? mark;

        // New words may stand whole beside the links where the old did not, which their measure in the room they had never tells.
        static Line() => AffectsParentMeasure<Line>(TextBlock.TextProperty);

        public Line(TextBlock words, double inset)
        {
            this.words = words;
            this.inset = inset;
            Children.Add(words);
        }

        public bool Under { get; private set; }

        /// <summary>Its words in place of those it had, <paramref name="within"/> in from the banner's top and bottom.</summary>
        public void Swap(TextBlock next, double within)
        {
            Children[Children.IndexOf(words)] = next;
            words = next;
            inset = within;
        }

        /// <summary>The mark before the words, in the margin they leave it.</summary>
        public Control? Mark
        {
            get => mark;
            set
            {
                if (mark is not null)
                {
                    Children.Remove(mark);
                }
                mark = value;
                if (value is not null)
                {
                    Children.Add(value);
                }
            }
        }

        /// <summary>The links shown, as they read from the left.</summary>
        private IEnumerable<Control> Links() => Children.Where(c => c != words && c != mark && c.IsVisible);

        protected override Size MeasureOverride(Size availableSize)
        {
            mark?.Measure(Size.Infinity);
            double room = availableSize.Width;
            double across = 0;
            double tallest = 0;
            foreach (Control link in Links())
            {
                link.Measure(Size.Infinity);
                across += link.DesiredSize.Width;
                tallest = Math.Max(tallest, link.DesiredSize.Height);
            }
            words.Measure(Size.Infinity);
            Under = across > 0 && words.DesiredSize.Width + across > room;
            if (!Under)
            {
                RoomGiven.Measure(words, Math.Max(0, room - across), availableSize.Height);
                return new Size(words.DesiredSize.Width + across, Math.Max(words.DesiredSize.Height, tallest));
            }
            RoomGiven.Measure(words, room, double.PositiveInfinity);
            foreach (Control link in Links())
            {
                RoomGiven.Measure(link, Math.Max(0, room - words.Margin.Left), double.PositiveInfinity);
            }
            return new Size(room, inset + words.DesiredSize.Height + Gaps.Tight + Rows(room, place: false) + inset);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (!Under)
            {
                double right = finalSize.Width;
                foreach (Control link in Links().Reverse())
                {
                    right -= link.DesiredSize.Width;
                    link.Arrange(new Rect(right, 0, link.DesiredSize.Width, finalSize.Height));
                }
                words.Arrange(new Rect(0, 0, Math.Max(0, right), finalSize.Height));
                PlaceMark(0, finalSize.Height);
                return finalSize;
            }
            words.Arrange(new Rect(0, inset, finalSize.Width, words.DesiredSize.Height));
            PlaceMark(inset, words.DesiredSize.Height);
            Rows(finalSize.Width, place: true);
            return finalSize;
        }

        /// <summary>The mark in the words' margin, upright in the middle of their line at <paramref name="top"/>.</summary>
        private void PlaceMark(double top, double height)
        {
            if (mark is not null)
            {
                Size size = mark.DesiredSize;
                mark.Arrange(new Rect(Gaps.Wide, top + Math.Max(0, (height - size.Height) / 2), size.Width, size.Height));
            }
        }

        /// <summary>The links' lines under the words in <paramref name="room"/>, each as many as fit from where the words
        /// start, laid there where <paramref name="place"/> asks: how tall they stand together.</summary>
        private double Rows(double room, bool place)
        {
            double start = words.Margin.Left;
            double x = start;
            double y = inset + words.DesiredSize.Height + Gaps.Tight;
            double top = y;
            double row = 0;
            foreach (Control link in Links())
            {
                double width = link.DesiredSize.Width;
                if (x > start && x + width > room)
                {
                    y += row;
                    x = start;
                    row = 0;
                }
                if (place)
                {
                    link.Arrange(new Rect(x, y, width, link.DesiredSize.Height));
                }
                x += width;
                row = Math.Max(row, link.DesiredSize.Height);
            }
            return y + row - top;
        }
    }
}
