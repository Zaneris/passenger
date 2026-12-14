using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A button of an icon and words in a <see cref="ShrinkingRow"/> whose words give way first, before any other part
/// of the row gives a pixel, its icon then standing alone and its words said in its tip (a Settings page's Restore Defaults
/// beside a long heading on a narrow page). Its name is its words, which <see cref="ToolButtons.Grey"/> says before why it
/// is greyed.</summary>
public sealed class ShrinkingButton : Button, IGivesWayFirst
{
    private readonly IconThenWords parts;

    public ShrinkingButton(string icon, Words words)
    {
        PathIcon mark = new() { VerticalAlignment = VerticalAlignment.Center };
        mark.Bind(PathIcon.DataProperty, mark.GetResourceObservable(icon));
        TextBlock said = new() { [ShownWords.TextProperty] = words, VerticalAlignment = VerticalAlignment.Center };
        parts = new IconThenWords(mark, said);
        Content = parts;
        ShownWords.Set(this, AutomationProperties.NameProperty, words);
        ShownWords.Set(this, ToolTip.TipProperty, words);
    }

    /// <summary>Styled as the Button it is.</summary>
    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>Whether its words stand beside its icon, as laid out last.</summary>
    public bool WordsShown => parts.WordsShown;

    public double LeastWidth => Padding.Left + Padding.Right + BorderThickness.Left + BorderThickness.Right + parts.IconWidth;

    public double LeavesFree => 0;

    /// <summary>The icon, then the words where the room given holds both, else the icon alone; the words' width kept from
    /// when they last stood, measured again as they change.</summary>
    private sealed class IconThenWords : Panel
    {
        private const double Gap = Gaps.Tight;

        private readonly PathIcon icon;
        private readonly TextBlock words;
        private double wordsWidth;

        public IconThenWords(PathIcon icon, TextBlock words)
        {
            this.icon = icon;
            this.words = words;
            Children.Add(icon);
            Children.Add(words);
            words.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBlock.TextProperty)
                {
                    words.IsVisible = true;
                }
            };
        }

        public bool WordsShown => words.IsVisible;

        public double IconWidth => icon.DesiredSize.Width;

        protected override Size MeasureOverride(Size availableSize)
        {
            icon.Measure(availableSize);
            if (words.IsVisible)
            {
                words.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                wordsWidth = words.DesiredSize.Width;
            }
            double whole = icon.DesiredSize.Width + Gap + wordsWidth;
            bool fits = whole <= availableSize.Width;
            if (fits != words.IsVisible)
            {
                words.IsVisible = fits;
                words.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            }
            return new Size(fits ? whole : icon.DesiredSize.Width, Math.Max(icon.DesiredSize.Height, fits ? words.DesiredSize.Height : 0));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            icon.Arrange(new Rect(0, (finalSize.Height - icon.DesiredSize.Height) / 2, icon.DesiredSize.Width, icon.DesiredSize.Height));
            if (words.IsVisible)
            {
                words.Arrange(new Rect(icon.DesiredSize.Width + Gap, (finalSize.Height - words.DesiredSize.Height) / 2, words.DesiredSize.Width, words.DesiredSize.Height));
            }
            return finalSize;
        }
    }
}
