using System.Text;
using System.Xml;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Passenger.Core;
using SkiaSharp;
using Svg;
using Svg.Model;
using Svg.Skia;
using Svg.Skia.TypefaceProviders;

namespace Passenger.App.Editors;

/// <summary>An SVG document drawn by Svg.Skia as a picture of its own size, which a frame draws again at whatever size it is
/// given, so it stays sharp at every zoom. Read off the UI thread; what it draws is never let go while a frame may still
/// draw it, the collector freeing it once nothing holds it. The images and documents it names are read from its file's
/// folder and those below it alone, never from elsewhere on the disk or over the network, which it says it left out.</summary>
public sealed class SvgPicture : IImage
{
    /// <summary>The most units a side of a drawing may measure, beyond which it is no picture to show.</summary>
    internal const float Largest = 1 << 16;

    /// <summary>How deep elements are drawn inside one another, past what any drawing is made of: Svg.Skia recurses as deep as
    /// they go, and a stack that runs out ends the process.</summary>
    private const int DeepestNesting = 256;

    private readonly SKSvg svg;
    private readonly SKPicture picture;

    static SvgPicture()
    {
        Svg.SvgDocument.ResolveExternalImages = Svg.ExternalType.Local;
        Svg.SvgDocument.ResolveExternalElements = Svg.ExternalType.Local;
    }

    private SvgPicture(SKSvg svg, SKPicture picture, Words? leftOut)
    {
        this.svg = svg;
        this.picture = picture;
        LeftOut = leftOut;
        Size = new Size(picture.CullRect.Width, picture.CullRect.Height);
    }

    /// <summary>Its size in units: the SVG's own width and height, else its view box's.</summary>
    public Size Size { get; }

    /// <summary>What the picture leaves out of what its text names, and why; null where it leaves out nothing.</summary>
    public Words? LeftOut { get; }

    /// <summary>An SVG's text drawn, what it names read from <paramref name="file"/>'s folder, or why it cannot be: XML that
    /// does not read, another root than <c>&lt;svg&gt;</c>, nesting past what is drawn, or nothing of a size to draw.</summary>
    public static (SvgPicture? Picture, Words? Problem) Read(string text, string? file) => Read(text, file, null);

    /// <summary>An SVG's text drawn (<see cref="Read(string, string)"/>), its families asked of <paramref name="faces"/> before the platform.</summary>
    internal static (SvgPicture? Picture, Words? Problem) Read(string text, string? file, ITypefaceProvider? faces) =>
        DeepText.Read(text.Length, () => Reading(text, file, faces));

    /// <summary>The renderer's settings with families asked of <paramref name="faces"/> before the platform.</summary>
    internal static SKSvgSettings SettingsWith(ITypefaceProvider? faces) => With(new SKSvgSettings(), faces);

    private static SKSvgSettings With(SKSvgSettings settings, ITypefaceProvider? faces)
    {
        if (faces is not null)
        {
            settings.TypefaceProviders?.Insert(0, faces);
        }
        return settings;
    }

    private static (SvgPicture? Picture, Words? Problem) Reading(string text, string? file, ITypefaceProvider? faces)
    {
        SKSvg svg;
        try
        {
            if (RootOf(text) is not "svg" and var root)
            {
                return (null, root is null ? EditorWords.SvgNone : EditorWords.SvgRoot(root));
            }
            if (DeepText.TooDeep(text) || ElementsTooDeep(text))
            {
                return (null, EditorWords.SvgTooDeep);
            }
            svg = new SKSvg();
            With(svg.Settings, faces);
            using MemoryStream bytes = new(Encoding.UTF8.GetBytes(text));
            SvgDocumentLoadOptions under = new() { ExternalResources = SvgExternalResourcePolicy.SameOrigin };
            svg.Load(bytes, new SvgParameters(null, null, null, under), file is not null && Path.IsPathFullyQualified(file) ? new Uri(file) : null);
        }
        catch (XmlException error)
        {
            return (null, EditorWords.SvgXmlUnread(RefusedException.Of(error)));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or FormatException)
        {
            return (null, EditorWords.SvgUndrawn(RefusedException.Of(error)));
        }
        if (svg.Picture is not { } drawn || drawn.CullRect.Width <= 0 || drawn.CullRect.Height <= 0 || drawn.CullRect.Width > Largest || drawn.CullRect.Height > Largest)
        {
            return (null, EditorWords.SvgSizeless);
        }
        return (new SvgPicture(svg, drawn, svg.SourceDocument is { } document ? LeftOutOf(document) : null), null);
    }

    /// <summary>The addresses a document names that its file's folder does not hold, as written, with why each is left out;
    /// null for none.</summary>
    private static Words? LeftOutOf(SvgDocument document)
    {
        List<string> outside = [];
        List<string> web = [];
        foreach (SvgElement element in document.Descendants())
        {
            if (element.TryGetEffectiveHrefString(out string href) && SvgExternalResourceResolver.TryResolveResourceUri(element, href, out Uri at)
                && !SvgExternalResourceResolver.AllowsExternalResource(element, at))
            {
                List<string> kind = at.IsAbsoluteUri && !at.IsFile ? web : outside;
                if (!kind.Contains(href.Trim(), StringComparer.Ordinal))
                {
                    kind.Add(href.Trim());
                }
            }
        }
        List<Words> said = [];
        if (outside.Count > 0)
        {
            said.Add(EditorWords.SvgOutsideFolder(Plural.Listed(Words.Names(outside))));
        }
        if (web.Count > 0)
        {
            said.Add(EditorWords.SvgOnTheWeb(Plural.Listed(Words.Names(web))));
        }
        return said.Count == 0 ? null : EditorWords.SvgNotDrawn(said.Skip(1).Aggregate(said[0], EditorWords.ThenAlso));
    }

    /// <summary>The local name of a text's first element, null for none; its document type read past, never followed.</summary>
    private static string? RootOf(string text)
    {
        using XmlReader reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        return reader.MoveToContent() == XmlNodeType.Element ? reader.LocalName : null;
    }

    /// <summary>Whether a text's elements go past those drawn, read as far as its XML reads.</summary>
    private static bool ElementsTooDeep(string text)
    {
        using XmlReader reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        while (reader.Read())
        {
            if (reader.Depth > DeepestNesting)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Draws the whole picture, its top left where the canvas begins.</summary>
    internal void Onto(SKCanvas canvas)
    {
        canvas.Translate(-picture.CullRect.Left, -picture.CullRect.Top);
        canvas.DrawPicture(picture);
        GC.KeepAlive(svg);
    }

    /// <summary>What it draws, a holder before what it holds, at most <paramref name="most"/>: nothing hidden and nothing of
    /// no size, as what only defines another is.</summary>
    internal IReadOnlyList<SvgShape> Shapes(int most)
    {
        if (!svg.TryEnsureRetainedSceneGraph(out SvgSceneDocument? scene) || scene?.Root is not { } root)
        {
            return [];
        }
        List<SvgShape> shapes = [];
        Stack<(SvgSceneNode Node, int? Holder)> left = new(root.Children.Reverse().Select(node => (node, (int?)null)));
        while (shapes.Count < most && left.TryPop(out (SvgSceneNode Node, int? Holder) at))
        {
            (SvgSceneNode node, int? holder) = at;
            (float width, float height) = (node.TransformedBounds.Width, node.TransformedBounds.Height);
            if (!node.IsVisible || node.IsDisplayNone || node.OpacityValue <= 0 || (width <= 0 && height <= 0))
            {
                continue;
            }
            SKRect cull = picture.CullRect;
            LookBox box = new(node.TransformedBounds.Left - cull.Left, node.TransformedBounds.Top - cull.Top, width, height);
            shapes.Add(new SvgShape(node.ElementAddressKey ?? string.Empty, node.ElementId, (node.Element as SvgTextBase)?.Content?.Trim(), box, holder));
            foreach (SvgSceneNode child in node.Children.Reverse())
            {
                left.Push((child, shapes.Count - 1));
            }
        }
        return shapes;
    }

    /// <inheritdoc/>
    public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) => context.Custom(new Drawing(this, sourceRect, destRect));

    /// <summary>The whole picture drawn into a frame's place as an icon is: every colour of it as a look draws it, at an
    /// opacity.</summary>
    public void Draw(DrawingContext context, Rect destRect, IconLook look, double opacity) =>
        context.Custom(new Drawing(this, new Rect(Size), destRect) { Look = look, Opacity = opacity });

    /// <summary>The picture drawn into a frame's place, the part of it asked for scaled to fill it.</summary>
    private sealed class Drawing(SvgPicture owner, Rect source, Rect dest) : ICustomDrawOperation
    {
        public Rect Bounds => dest;

        public bool HitTest(Point p) => dest.Contains(p);

        public bool Equals(ICustomDrawOperation? other) =>
            other is Drawing drawn && drawn.Owner == owner && drawn.Source == source && drawn.Dest == dest && drawn.Look == Look && drawn.Opacity == Opacity;

        /// <summary>How its colours are drawn.</summary>
        public IconLook Look { get; init; } = IconLook.AsDrawn;

        /// <summary>How much of it shows.</summary>
        public double Opacity { get; init; } = 1;

        private SvgPicture Owner => owner;

        private Rect Source => source;

        private Rect Dest => dest;

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature || source.Width <= 0 || source.Height <= 0)
            {
                return;
            }
            using ISkiaSharpApiLease lease = feature.Lease();
            SKCanvas canvas = lease.SkCanvas;
            SKRect cull = owner.picture.CullRect;
            SKRect place = new((float)dest.Left, (float)dest.Top, (float)dest.Right, (float)dest.Bottom);
            using SKColorFilter? filter = Filter(Look);
            using SKPaint? washed = Look.Changes || Opacity < 1 ? new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(Math.Clamp(Opacity, 0, 1) * 255)), ColorFilter = filter } : null;
            if (washed is not null)
            {
                canvas.SaveLayer(place, washed);
            }
            canvas.Save();
            canvas.ClipRect(place);
            canvas.Translate((float)dest.X, (float)dest.Y);
            canvas.Scale((float)(dest.Width / source.Width), (float)(dest.Height / source.Height));
            canvas.Translate((float)-source.X - cull.Left, (float)-source.Y - cull.Top);
            canvas.DrawPicture(owner.picture);
            canvas.Restore();
            if (washed is not null)
            {
                canvas.Restore();
            }
            GC.KeepAlive(owner.svg);
        }

        /// <summary>A look's steps as one filter, each after the one before it; null where it changes nothing.</summary>
        private static SKColorFilter? Filter(IconLook look)
        {
            if (!look.Changes)
            {
                return null;
            }
            SKColorFilter? filter = null;
            foreach (float[] step in look.Steps)
            {
                SKColorFilter next = SKColorFilter.CreateColorMatrix(step);
                if (filter is null)
                {
                    filter = next;
                    continue;
                }
                SKColorFilter both = SKColorFilter.CreateCompose(next, filter);
                filter.Dispose();
                next.Dispose();
                filter = both;
            }
            return filter;
        }

        public void Dispose()
        {
        }
    }
}

/// <summary>A shape, text or group an SVG draws: which element of its document it is, each step the place of a child element
/// from zero (<c>2/0/1</c>), its id and words, and where it is drawn in the picture's units; its holder by its place among
/// the shapes.</summary>
internal sealed record SvgShape(string Address, string? Id, string? Text, LookBox Box, int? Holder);
