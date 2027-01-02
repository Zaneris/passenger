using Avalonia.Platform;
using Meziantou.Framework.VectorGraphics;
using SkiaSharp;
using Svg.Model;
using Svg.Skia;
using Svg.Skia.TypefaceProviders;
using Shim = ShimSkiaSharp;

namespace Passenger.App.Editors;

/// <summary>The window's typeface as the SVG renderer asks for one: the Inter Passenger carries from its own files, any other
/// family as the platform finds it by its name.</summary>
internal sealed class MermaidFaces : ITypefaceProvider
{
    private static readonly Lazy<MermaidFaces> One = new(() => new MermaidFaces());

    // Never disposed: a picture drawn holds its face for as long as a frame may draw it.
    private readonly (int Weight, SKTypeface Face)[] carried =
        [(400, Read("Regular")), (500, Read("Medium")), (600, Read("SemiBold")), (700, Read("Bold"))];

    private MermaidFaces()
    {
    }

    /// <summary>The provider for a family: the carried faces' for the carried family, none for another.</summary>
    public static MermaidFaces? Of(string family) => family == WindowFonts.Carried.Name ? One.Value : null;

    public SKTypeface? FromFamilyName(string fontFamily, SKFontStyleWeight fontWeight, SKFontStyleWidth fontWidth, SKFontStyleSlant fontStyle) =>
        fontFamily == WindowFonts.Carried.Name ? carried.MinBy(face => Math.Abs(face.Weight - (int)fontWeight)).Face : null;

    private static SKTypeface Read(string file)
    {
        using Stream stream = AssetLoader.Open(new Uri($"avares://Passenger/Fonts/Inter-{file}.ttf"));
        using SKData data = SKData.Create(stream);
        return SKTypeface.FromData(data);
    }
}

/// <summary>A diagram's words measured by the renderer that draws them, so a label's box fits it in every script: the
/// window's typeface, and for what that lacks the platform's face in the language's forms. One drawing's own, it measures no
/// more than <see cref="Most"/> characters: a layout tries a word too long for its line a character at a time, which costs
/// the square of the word.</summary>
internal sealed class MermaidMeasurer(MermaidTheme theme) : ITextMeasurer
{
    /// <summary>The most characters one drawing measures, twice what the largest text Mermaid takes asks for in words of a
    /// line's length.</summary>
    private const long Most = 500_000;

    private readonly SkiaSvgAssetLoader fonts = new(new SkiaModel(SvgPicture.SettingsWith(theme.Faces)));
    private long measured;

    /// <summary>The family as CSS writes a name.</summary>
    public string FontFamily => $"'{theme.Family.Replace("'", string.Empty, StringComparison.Ordinal)}'";

    public TextMetrics Measure(string text, SceneFont font)
    {
        measured += text.Length;
        if (measured > Most)
        {
            throw new RefusedException(EditorWords.MermaidTooLarge);
        }
        Shim.SKPaint paint = new()
        {
            TextSize = (float)font.Size,
            FontLanguage = theme.Language,
            Typeface = Shim.SKTypeface.FromFamilyName(theme.Family, (Shim.SKFontStyleWeight)font.Weight, Shim.SKFontStyleWidth.Normal,
                font.Italic ? Shim.SKFontStyleSlant.Italic : Shim.SKFontStyleSlant.Upright),
        };
        double width = 0;
        if (text.Length > 0)
        {
            foreach (TypefaceSpan span in fonts.FindTypefaces(text, paint))
            {
                width += span.Advance;
            }
        }
        Shim.SKFontMetrics metrics = fonts.GetFontMetrics(paint);
        return new TextMetrics(width, Math.Max(0, -metrics.Ascent), Math.Max(0, metrics.Descent));
    }
}
