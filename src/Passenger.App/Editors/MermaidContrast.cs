using Meziantou.Framework.VectorGraphics;
using SkiaSharp;

namespace Passenger.App.Editors;

/// <summary>A diagram's words held to WCAG AA on what is drawn under each: a text may fill a node with any colour, and a
/// chart's slices take the theme's strongest, whichever colour the theme's words have. A word that does not read there keeps
/// its hue and is made lighter or darker until it does.</summary>
internal static class MermaidContrast
{
    /// <summary>WCAG AA's 4.5:1, with room for a colour's rounding.</summary>
    private const double Least = 4.6;

    /// <summary>A shape filled, in the diagram's own units where it stands.</summary>
    private readonly record struct Fill(SceneShape Shape, SceneTransform From, uint Colour, SKPath? Path);

    /// <summary>Holds each text of a scene, drawn over a page's colour where the scene has no ground of its own.</summary>
    public static void Hold(Scene scene, uint page)
    {
        uint ground = scene.Background is { } own ? ThemeColours.Over(Argb(own, 1), page) : page;
        List<Fill> under = [];
        try
        {
            Walk(scene.Root, SceneTransform.Identity, 1, ground, under);
        }
        finally
        {
            foreach (Fill fill in under)
            {
                fill.Path?.Dispose();
            }
        }
    }

    /// <summary>An element and those in it, in the order drawn.</summary>
    public static IEnumerable<SceneElement> Elements(SceneElement element)
    {
        yield return element;
        if (element is SceneGroup group)
        {
            foreach (SceneElement within in group.Children.SelectMany(Elements))
            {
                yield return within;
            }
        }
    }

    private static void Walk(SceneElement element, SceneTransform outer, double opacity, uint ground, List<Fill> under)
    {
        SceneTransform at = element.Transform is { } own ? own.Then(outer) : outer;
        double shown = opacity * element.Opacity;
        if (element is SceneGroup group)
        {
            foreach (SceneElement within in group.Children)
            {
                Walk(within, at, shown, ground, under);
            }
        }
        else if (element is SceneShape { Fill: SolidPaint { Color.A: > 0 } paint } shape)
        {
            under.Add(new Fill(shape, at, Argb(paint.Color, shown), shape is ScenePath path ? SKPath.ParseSvgPathData(path.Data.ToString()) : null));
        }
        else if (element is SceneText { Fill: null or SolidPaint } text && !string.IsNullOrWhiteSpace(text.Text))
        {
            Hold(text, at, shown, ground, under);
        }
    }

    private static void Hold(SceneText text, SceneTransform at, double opacity, uint page, List<Fill> under)
    {
        (double middleX, double middleY) = Middle(text);
        (double toX, double toY) = at.Apply(middleX, middleY);
        uint ground = page;
        foreach (Fill fill in under)
        {
            if (Holds(fill, toX, toY))
            {
                ground = ThemeColours.Over(fill.Colour, ground);
            }
        }
        uint words = Argb(text.Fill is SolidPaint paint ? paint.Color : text.Color, opacity);
        if (ThemeColours.Ratio(words, ground) >= Least)
        {
            return;
        }
        uint read = ThemeColours.Legible(ThemeColours.Over(words, ground), [ground], Least, ThemeColours.IsDark(ground));
        text.Fill = new SolidPaint(new SceneColor((byte)(read >> 16), (byte)(read >> 8), (byte)read, 255));
    }

    /// <summary>The middle of a text's letters, turned about its anchor as the text is.</summary>
    private static (double X, double Y) Middle(SceneText text)
    {
        double across = double.IsFinite(text.MeasuredWidth) ? text.MeasuredWidth / 2 : 0;
        double x = text.Anchor switch
        {
            SceneTextAnchor.Start => across,
            SceneTextAnchor.End => -across,
            _ => 0,
        };
        double y = -0.35 * text.Font.Size;
        (double sin, double cos) = Math.SinCos(text.Rotation * Math.PI / 180);
        return (text.X + (x * cos) - (y * sin), text.Y + (x * sin) + (y * cos));
    }

    /// <summary>Whether a shape's fill lies under a place of the diagram.</summary>
    private static bool Holds(Fill fill, double toX, double toY)
    {
        (double a, double b, double c, double d, double e, double f) = fill.From;
        double turned = (a * d) - (b * c);
        if (turned == 0)
        {
            return false;
        }
        double x = ((d * (toX - e)) - (c * (toY - f))) / turned;
        double y = ((a * (toY - f)) - (b * (toX - e))) / turned;
        return fill.Shape switch
        {
            SceneRectangle box => x >= box.X && x <= box.X + box.Width && y >= box.Y && y <= box.Y + box.Height,
            SceneCircle circle => ((x - circle.CenterX) * (x - circle.CenterX)) + ((y - circle.CenterY) * (y - circle.CenterY)) <= circle.Radius * circle.Radius,
            ScenePath => fill.Path is { } path && path.Bounds.Contains((float)x, (float)y) && path.Contains((float)x, (float)y),
            _ => false,
        };
    }

    private static uint Argb(SceneColor colour, double opacity) =>
        ((uint)Math.Round(colour.A * Math.Clamp(opacity, 0, 1)) << 24) | ((uint)colour.R << 16) | ((uint)colour.G << 8) | colour.B;
}
