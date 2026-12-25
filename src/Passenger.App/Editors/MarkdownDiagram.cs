using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Meziantou.Framework.VectorGraphics;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Editors;

/// <summary>A Mermaid block of a Markdown page, drawn in the page's look off the window's thread, one drawing at a time, at
/// the size of the page's words: shrunk to a narrower page as far as its words stay readable (<see cref="Smallest"/>) and
/// scrolled across past that. A text that is not drawn shows its code with why; one that was drawn before it changed (half
/// typed) keeps that picture, why over its foot, so the page under it stays where it is.</summary>
public sealed class MarkdownDiagram : StackPanel
{
    /// <summary>The size of the page's words, which the diagram's follow.</summary>
    public static readonly StyledProperty<double> WordsSizeProperty = AvaloniaProperty.Register<MarkdownDiagram, double>(nameof(WordsSize), MermaidTheme.WordsSize);

    /// <summary>The size a diagram's smallest words are shrunk to at the least, in its own units.</summary>
    private const double Smallest = 8;

    private readonly Func<string, MermaidTheme, Task<MermaidRender>> render;
    private readonly Image image = new() { Stretch = Stretch.Fill };
    private readonly WrappingWords whyKept = new() { Classes = { StyleClasses.Caption, StyleClasses.Error } };
    private readonly WrappingWords why = new() { Classes = { StyleClasses.Caption, StyleClasses.Error }, IsVisible = false };
    private readonly Border keptFoot;
    private readonly Panel picture;
    private Control? code;
    private Markdown.Code block;
    private (string Source, MermaidTheme Theme)? drawn;
    private MermaidTheme? pictured;
    private double smallestWords = MermaidTheme.WordsSize;
    private bool drawing;
    private bool onScreen;

    static MarkdownDiagram() => AffectsMeasure<MarkdownDiagram>(WordsSizeProperty);

    internal MarkdownDiagram(Markdown.Code block, Func<string, MermaidTheme, Task<MermaidRender>> render)
    {
        this.block = block;
        this.render = render;
        Spacing = Gaps.Small;
        // The room it is thought to take until it is drawn, so the page under it moves the least.
        MinHeight = MermaidDrawings.Estimate(block.Text);
        keptFoot = new Border { Padding = new Thickness(0, Gaps.Tight), VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false, Child = whyKept };
        keptFoot.Bind(Border.BackgroundProperty, keptFoot.GetResourceObservable(TokenKeys.Editor_Background));
        picture = new Panel
        {
            IsVisible = false,
            Children =
            {
                new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Content = image,
                },
                keptFoot,
            },
        };
        Children.Add(picture);
        Children.Add(why);
        Tokens.Follow(this, Request);
        ShownWords.Follow(this, Request);
    }

    public double WordsSize
    {
        get => GetValue(WordsSizeProperty);
        set => SetValue(WordsSizeProperty, value);
    }

    /// <summary>The picture shown, the last one drawn while the text as it stands is not; null while it shows its code.</summary>
    public SvgPicture? Picture => image.Source as SvgPicture;

    /// <summary>The size the picture is drawn at on the page.</summary>
    public Size DrawnSize => new(image.Width, image.Height);

    /// <summary>Why the text as it stands is not drawn, null while it is.</summary>
    public Words? Problem { get; private set; }

    /// <summary>The picture's words, as a screen reader is told them.</summary>
    public string Said { get; private set; } = string.Empty;

    /// <summary>Takes the block as it was changed, the picture shown kept until the new one is drawn.</summary>
    internal void Take(Markdown.Code changed)
    {
        block = changed;
        Request();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        onScreen = true;
        Request();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        onScreen = false;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Picture is { } shown)
        {
            double scale = WordsSize / MermaidTheme.WordsSize;
            double whole = shown.Size.Width * scale;
            double across = Math.Min(whole, Math.Max(availableSize.Width, whole * Math.Min(1, Smallest / smallestWords)));
            image.Width = across;
            image.Height = shown.Size.Height * across / shown.Size.Width;
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>Draws the block again where its text or its look is not what was drawn last.</summary>
    private void Request()
    {
        if (onScreen && !drawing && (VisualRoot is not IThemeVariantHost root || ActualThemeVariant == root.ActualThemeVariant)
            && drawn != (block.Text, Look()))
        {
            IdeErrors.Observe(DrawAsync());
        }
    }

    /// <summary>Draws the block until what it draws is the block as it stands: a change made meanwhile is drawn after it,
    /// never beside it.</summary>
    private async Task DrawAsync()
    {
        drawing = true;
        try
        {
            while (onScreen && (Source: block.Text, Theme: Look()) is var asked && drawn != asked)
            {
                MermaidRender result = await render(asked.Source, asked.Theme);
                drawn = asked;
                if (block.Text == asked.Source)
                {
                    Show(result, asked.Theme);
                }
            }
        }
        finally
        {
            drawing = false;
        }
    }

    /// <summary>The look the page shows now.</summary>
    private MermaidTheme Look() => MermaidTheme.Of(ActualThemeVariant != ThemeVariant.Light, TextElement.GetFontFamily(this).Name, (key, otherwise) =>
        Tokens.Find(this, key) is ISolidColorBrush { Color: var colour } brush
            ? new SceneColor(colour.R, colour.G, colour.B, (byte)Math.Round(colour.A * brush.Opacity))
            : otherwise);

    private void Show(MermaidRender result, MermaidTheme look)
    {
        MinHeight = 0;
        Problem = result.Problem;
        if (result.Picture is { } read)
        {
            image.Source = read;
            pictured = look;
            smallestWords = result.SmallestWords;
            Said = result.Said;
            ShownWords.SetName(image, Said.Length == 0 ? EditorWords.MermaidDiagramName : EditorWords.MermaidDiagramOf(Said));
        }
        else if (pictured != look)
        {
            // The last picture is in the colours of a look the page no longer shows.
            image.Source = null;
        }
        bool shown = Picture is not null;
        picture.IsVisible = shown;
        keptFoot.IsVisible = shown && result.Problem is not null;
        ShownWords.SetText(whyKept, shown ? result.Problem : null);
        ShownWords.SetText(why, shown ? null : result.Problem);
        why.IsVisible = !shown;
        if (code is not null)
        {
            Children.Remove(code);
        }
        code = shown ? null : Markdown.CodeOf(block);
        if (code is not null)
        {
            Children.Add(code);
        }
        InvalidateMeasure();
    }
}
