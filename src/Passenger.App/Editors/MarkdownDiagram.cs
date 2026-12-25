using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Meziantou.Framework.Diagrams;
using Meziantou.Framework.Mermaid;
using Meziantou.Framework.VectorGraphics;
using Passenger.Core;
using Passenger.Editor;
using SkiaSharp;

namespace Passenger.App.Editors;

/// <summary>The outcome of rendering a Mermaid block: a vector picture, or why its code is shown instead.</summary>
internal sealed record MermaidRender(SvgPicture? Picture, Words? Problem);

/// <summary>A diagram theme with value equality across its palette.</summary>
internal sealed record MermaidTheme(DiagramTheme Value)
{
    public bool Equals(MermaidTheme? other) =>
        other is not null && Value.Palette.SequenceEqual(other.Value.Palette) && (Value with { Palette = other.Value.Palette }) == other.Value;

    public override int GetHashCode() =>
        HashCode.Combine(Value.IsDark, Value.PrimaryColor, Value.TextColor, Value.LineColor);
}

/// <summary>Parses and renders Mermaid blocks into <see cref="SvgPicture"/>s in the window's theme, with no network
/// access and bounded size.</summary>
internal static class Mermaid
{
    private static readonly SkiaTextMeasurer Measurer = new();

    /// <summary>Whether a fenced code block's info string names Mermaid.</summary>
    public static bool IsMermaid(string info) =>
        info.Trim('{', '}', '.').Equals("mermaid", StringComparison.OrdinalIgnoreCase);

    /// <summary>Parses and renders <paramref name="source"/> to an <see cref="SvgPicture"/> off the UI thread.</summary>
    public static MermaidRender Render(string source, MermaidTheme theme)
    {
        if (!MermaidDocument.TryParse(source, new MermaidParseOptions { DefaultTheme = theme.Value }, out MermaidDocument? document, out MermaidParseError error))
        {
            return new MermaidRender(null, EditorWords.MermaidUnread(error.Line, error.Column, Words.Verbatim(error.Message)));
        }
        try
        {
            Scene scene = document.Content.CreateScene(Measurer);
            string svg = SvgSceneRenderer.Render(scene);
            (SvgPicture? picture, Words? problem) = SvgPicture.Read(svg, file: null);
            return picture is not null
                ? new MermaidRender(picture, null)
                : new MermaidRender(null, EditorWords.MermaidUndrawn(problem ?? Words.Verbatim(string.Empty)));
        }
        catch (Exception ex) when (ex is MermaidParseException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return new MermaidRender(null, EditorWords.MermaidUndrawn(RefusedException.Of(ex)));
        }
    }

    private sealed class SkiaTextMeasurer : ITextMeasurer
    {
        public string FontFamily => "sans-serif";

        public TextMetrics Measure(string text, SceneFont font)
        {
            using SKTypeface? typeface = font.IsBold || font.Italic
                ? SKTypeface.FromFamilyName(null, font.IsBold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, font.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright)
                : null;
            using SKFont skFont = new(typeface ?? SKTypeface.Default, (float)font.Size);
            float width = skFont.MeasureText(text);
            SKFontMetrics metrics = skFont.Metrics;
            return new TextMetrics(width, Math.Max(0, -metrics.Ascent), Math.Max(0, metrics.Descent));
        }
    }
}

/// <summary>A Mermaid diagram in a Markdown page, rendered in the theme's colours off the UI thread, falling back to its
/// source code with the reason when it cannot be read or drawn.</summary>
public sealed class MarkdownDiagram : StackPanel
{
    private readonly string source;
    private readonly Func<string, MermaidTheme, Task<MermaidRender>> render;
    private readonly Image image;
    private TextBlock? reason;
    private ColouredCode? fallbackCode;
    private MermaidTheme? renderedTheme;
    private bool onScreen;
    private int asked;

    internal MarkdownDiagram(string source, Func<string, MermaidTheme, Task<MermaidRender>> render)
    {
        this.source = source;
        this.render = render;
        Spacing = Gaps.Small;
        ShownWords.Set(this, AutomationProperties.NameProperty, EditorWords.MermaidDiagramName);
        image = new Image
        {
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsVisible = false,
        };
        Children.Add(image);
        Tokens.Follow(this, Request);
    }

    /// <summary>The rendered diagram picture, null until rendered or when it failed.</summary>
    public SvgPicture? Picture => image.Source as SvgPicture;

    /// <summary>Why the diagram fell back to its source code, null when drawn.</summary>
    public string? Problem => reason is { IsVisible: true } ? reason.Text : null;

    protected override Type StyleKeyOverride => typeof(StackPanel);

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
        asked++;
        renderedTheme = null;
    }

    private void Request()
    {
        if (!onScreen || (VisualRoot is IThemeVariantHost root && ActualThemeVariant != root.ActualThemeVariant))
        {
            return;
        }
        MermaidTheme theme = ThemeOf(ActualThemeVariant != ThemeVariant.Light);
        if (theme == renderedTheme)
        {
            return;
        }
        renderedTheme = theme;
        int current = ++asked;
        IdeErrors.Observe(ShowAsync(current, render(source, theme)));
    }

    private MermaidTheme ThemeOf(bool isDark)
    {
        DiagramTheme baseTheme = isDark ? DiagramTheme.Dark : DiagramTheme.Default;
        SceneColor surface = ColorOf(TokenKeys.Button, baseTheme.NodeBackground);
        SceneColor border = ColorOf(TokenKeys.FieldBorder, baseTheme.NodeBorderColor);
        SceneColor text = ColorOf(TokenKeys.Text, baseTheme.TextColor);
        SceneColor muted = ColorOf(TokenKeys.TextMuted, baseTheme.TertiaryTextColor);
        SceneColor icon = ColorOf(TokenKeys.Icon, baseTheme.LineColor);
        SceneColor field = ColorOf(TokenKeys.Field, baseTheme.ClusterBackground);
        SceneColor list = ColorOf(TokenKeys.List, baseTheme.SecondaryColor);
        SceneColor separator = ColorOf(TokenKeys.Separator, baseTheme.SecondaryBorderColor);
        SceneColor ground = ColorOf(TokenKeys.Editor_Background, baseTheme.EdgeLabelBackground);
        return new(baseTheme with
        {
            IsDark = isDark,
            Background = null,
            FontSize = TypeRamp.Body,
            TitleFontSize = TypeRamp.Page,
            PrimaryColor = surface,
            PrimaryBorderColor = border,
            PrimaryTextColor = text,
            SecondaryColor = list,
            SecondaryBorderColor = separator,
            SecondaryTextColor = text,
            TertiaryColor = field,
            TertiaryBorderColor = separator,
            TertiaryTextColor = muted,
            NodeBackground = surface,
            NodeBorderColor = border,
            NodeTextColor = text,
            LineColor = icon,
            ArrowheadColor = icon,
            TextColor = text,
            TitleColor = text,
            EdgeLabelBackground = ground,
            ClusterBackground = field,
            ClusterBorderColor = border,
            NoteBackground = ColorOf(TokenKeys.Banner, baseTheme.NoteBackground),
            NoteBorderColor = ColorOf(TokenKeys.Accent, baseTheme.NoteBorderColor),
            NoteTextColor = text,
            RowOddBackground = field,
            RowEvenBackground = list,
            SpecialStateColor = text,
            InnerEndBackground = ground,
            CompositeBackground = field,
            CompositeTitleBackground = surface,
            AlternateBackground = list,
            Palette =
            [
                ColorOf(TokenKeys.Graph_0, baseTheme.Palette[0]),
                ColorOf(TokenKeys.Graph_1, baseTheme.Palette[1]),
                ColorOf(TokenKeys.Graph_2, baseTheme.Palette[2]),
                ColorOf(TokenKeys.Graph_3, baseTheme.Palette[3]),
                ColorOf(TokenKeys.Graph_4, baseTheme.Palette[4]),
                ColorOf(TokenKeys.Graph_5, baseTheme.Palette[5]),
            ],
        });
    }

    private SceneColor ColorOf(string key, SceneColor fallback) =>
        Tokens.Find(this, key) is ISolidColorBrush brush
            ? new SceneColor(brush.Color.R, brush.Color.G, brush.Color.B, (byte)Math.Round(brush.Color.A * brush.Opacity))
            : fallback;

    private async Task ShowAsync(int current, Task<MermaidRender> loading)
    {
        MermaidRender result = await loading;
        if (!onScreen || current != asked)
        {
            return;
        }
        if (result.Picture is { } picture)
        {
            image.Source = picture;
            image.IsVisible = true;
            if (reason is not null)
            {
                reason.IsVisible = false;
                fallbackCode!.IsVisible = false;
            }
            return;
        }
        image.Source = null;
        image.IsVisible = false;
        if (reason is null)
        {
            reason = new WrappingWords { Classes = { StyleClasses.Caption, StyleClasses.Error } };
            fallbackCode = ColouredCode.Plain(source);
            Children.Add(reason);
            Children.Add(fallbackCode);
        }
        ShownWords.Set(reason, TextBlock.TextProperty, result.Problem!);
        reason.IsVisible = true;
        fallbackCode!.IsVisible = true;
    }
}
