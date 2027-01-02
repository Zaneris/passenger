using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Syntax;
using SkiaSharp;

namespace Passenger.App.Showing;

/// <summary>A file that is a drawing already, on a ground of its own as it may have none: an SVG, its shapes with their
/// places and lines, and an image, a small one enlarged so each of its pixels is seen. Off the window's thread.</summary>
internal static class ShownDrawing
{
    /// <summary>The most shapes of a drawing that are told.</summary>
    private const int MostShapes = 3000;

    /// <summary>The longest side an image is enlarged to, in pixels.</summary>
    private const double Enlarged = 800;

    private static readonly SKColor Light = SKColors.White;
    private static readonly SKColor Dark = new(0xFF1E1E1E);

    [VerbatimWords(ShownViews.AgentsWords)]
    public static ShownPicture OfSvg(string file, string text, ShownAs how)
    {
        ShownPicture shown = new(file);
        (SvgPicture? picture, Words? problem) = SvgPicture.Read(text, file);
        if (picture is null)
        {
            return shown with { Mistakes = [problem!.English] };
        }
        (double width, double height) = (picture.Size.Width, picture.Size.Height);
        double scale = ShownPixels.Fitting(width, height, how.Scale);
        SKBitmap drawn = Ground(width, height, scale, how.Dark);
        using (SKCanvas canvas = new(drawn))
        {
            canvas.Scale((float)scale);
            picture.Onto(canvas);
        }
        return shown with
        {
            Pixels = new ShownPixels(drawn, scale),
            Width = width,
            Height = height,
            Checked = true,
            Parts = Parts(text, picture.Shapes(MostShapes), new LookBox(0, 0, width, height)),
            Mistakes = picture.LeftOut is { } left ? [left.English] : [],
            Notes = [Grounded(how.Dark)],
        };
    }

    /// <summary>A drawing's shapes under the drawing itself, each by its element: its tag, id and line.</summary>
    private static IReadOnlyList<ShownPart> Parts(string text, IReadOnlyList<SvgShape> shapes, LookBox whole)
    {
        XmlTree tree = XmlTree.Parse(text);
        XmlElement? root = tree.Root;
        LineStarts lines = new(text);
        List<ShownPart> parts = [new ShownPart(root?.LocalName ?? "svg", whole) { Line = root is null ? null : lines.LineOf(root.Start) + 1 }];
        LookHolder[] edge = [new LookHolder(whole, Clips: true)];
        foreach (SvgShape shape in shapes)
        {
            XmlElement? written = root is null ? null : ElementAt(root, shape.Address);
            (LookBox? seen, LookBox? inView) = LookRoom.Of(shape.Box, edge);
            string? words = shape.Text is { Length: > 0 } said ? said : null;
            parts.Add(new ShownPart(written?.LocalName ?? "shape", shape.Box)
            {
                Name = shape.Id is { Length: > 0 } id ? id : null,
                Line = written is null ? null : lines.LineOf(written.Start) + 1,
                Text = words,
                Holder = shape.Holder is { } holder ? holder + 1 : 0,
                Look = new ElementLook { Seen = seen, InView = inView, Words = words is null ? null : [new LookWords(words, shape.Box, shape.Box.Height)] },
            });
        }
        return parts;
    }

    /// <summary>The element an address leads to, each step the place of a child; null where the text has none there.</summary>
    private static XmlElement? ElementAt(XmlElement root, string address)
    {
        XmlElement at = root;
        foreach (Range step in address.AsSpan().Split('/'))
        {
            if (!int.TryParse(address.AsSpan()[step], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int child) || child >= at.Children.Count)
            {
                return null;
            }
            at = at.Children[child];
        }
        return at;
    }

    [VerbatimWords(ShownViews.AgentsWords)]
    public static ShownPicture OfImage(string file, ShownAs how)
    {
        using AssetPreview asset = AssetPreview.Load(file);
        Avalonia.PixelSize size = asset.Bitmap!.PixelSize;
        // Whole steps, so every pixel is a square of its own color.
        double scale = Math.Max(1, Math.Floor(Math.Min(Enlarged / Math.Max(size.Width, size.Height), 16)));
        SKBitmap drawn = Ground(size.Width, size.Height, scale, how.Dark);
        using (ShownPixels read = ShownPixels.Of(asset.Bitmap, 1))
        using (SKCanvas canvas = new(drawn))
        {
            read.Onto(canvas, new SKRect(0, 0, drawn.Width, drawn.Height));
        }
        List<string> notes = [Grounded(how.Dark)];
        if (asset.Frames > 1)
        {
            notes.Add($"It has {Numbers.Said(asset.Frames)} frames, of which this is the first");
        }
        return new ShownPicture(file) { Pixels = new ShownPixels(drawn, scale), Width = size.Width, Height = size.Height, Notes = notes };
    }

    private static SKBitmap Ground(double width, double height, double scale, bool? dark)
    {
        SKBitmap ground = new(new SKImageInfo(Math.Max(1, (int)Math.Ceiling(width * scale)), Math.Max(1, (int)Math.Ceiling(height * scale)), SKColorType.Bgra8888, SKAlphaType.Premul));
        ground.Erase(dark == true ? Dark : Light);
        return ground;
    }

    [VerbatimWords(ShownViews.AgentsWords)]
    private static string Grounded(bool? dark) => dark == true ? "What it leaves clear is dark here" : "What it leaves clear is white here; theme dark puts it on a dark ground";
}
