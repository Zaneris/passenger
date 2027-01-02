using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Win32Asks;

/// <summary>GDI+, asked through System.Drawing as a program asks it: its matrices, paths, regions, pens, brushes, text and images
/// in numbers, and what it draws in pictures.</summary>
internal static class Drawing
{
    private static string At(PointF point) => $"({point.X:0.###},{point.Y:0.###})";

    private static string At(IEnumerable<PointF> points) => string.Concat(points.Select(At));

    private static string At(RectangleF area) => $"[{area.X:0.###},{area.Y:0.###} {area.Width:0.###}x{area.Height:0.###}]";

    private static string At(Matrix matrix) => string.Join(",", matrix.Elements.Select(element => element.ToString("0.####")));

    private static void Try(string asked, Func<object?> ask)
    {
        try { Program.Tell(asked, ask()); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or OutOfMemoryException or NotImplementedException or NotSupportedException or System.Runtime.InteropServices.ExternalException) { Program.Tell(asked, e.GetType().Name); }
    }

    public static void Ask()
    {
        Matrices();
        Paths();
        Regions();
        PensAndBrushes();
        States();
        Fonts();
        Text();
        Images();
    }

    private static void Matrices()
    {
        using Matrix one = new(1, 2, 3, 4, 5, 6);
        Try("matrix", () => $"{At(one)} {one.IsInvertible} {one.IsIdentity} {At(one.OffsetX is var x ? new PointF(x, one.OffsetY) : default)}");
        foreach (MatrixOrder order in Enum.GetValues<MatrixOrder>())
        {
            Try($"matrix turned {order}", () => { using Matrix m = one.Clone(); m.Rotate(30, order); return At(m); });
            Try($"matrix turned about {order}", () => { using Matrix m = one.Clone(); m.RotateAt(30, new PointF(5, 7), order); return At(m); });
            Try($"matrix scaled {order}", () => { using Matrix m = one.Clone(); m.Scale(2, 0.5f, order); return At(m); });
            Try($"matrix moved {order}", () => { using Matrix m = one.Clone(); m.Translate(10, 20, order); return At(m); });
            Try($"matrix sheared {order}", () => { using Matrix m = one.Clone(); m.Shear(0.5f, 0.25f, order); return At(m); });
            Try($"matrix multiplied {order}", () => { using Matrix m = one.Clone(); using Matrix by = new(2, 0, 1, 3, 4, 5); m.Multiply(by, order); return At(m); });
        }
        Try("matrix inverted", () => { using Matrix m = one.Clone(); m.Invert(); return At(m); });
        Try("matrix that has no inverse", () => { using Matrix m = new(1, 2, 2, 4, 0, 0); m.Invert(); return At(m); });
        Try("matrix from a rectangle", () => { using Matrix m = new(new RectangleF(1, 2, 3, 4), [new PointF(10, 10), new PointF(40, 20), new PointF(5, 50)]); return At(m); });
        Try("points through a matrix", () => { PointF[] points = [new(1, 1), new(2, 3)]; one.TransformPoints(points); return At(points); });
        Try("vectors through a matrix", () => { PointF[] points = [new(1, 1), new(2, 3)]; one.TransformVectors(points); return At(points); });
        Try("equal matrices", () => { using Matrix other = new(1, 2, 3, 4, 5, 6); return one.Equals(other); });
    }

    private static string Told(GraphicsPath path) => path.PointCount == 0 ? "empty" : $"{At(path.PathPoints)} {Convert.ToHexString(path.PathTypes)} {path.FillMode} {At(path.GetBounds())}";

    private static void Paths()
    {
        void Path(string asked, Action<GraphicsPath> make)
        {
            Try("path " + asked, () => { using GraphicsPath path = new(); make(path); return Told(path); });
            Try("path " + asked + " flattened", () => { using GraphicsPath path = new(); make(path); path.Flatten(null, 1f); return $"{path.PointCount > 0} {(path.PointCount > 0 ? At(path.GetBounds()) : "")}"; });
            Try("path " + asked + " within", () => { using GraphicsPath path = new(); make(path); using Pen wide = new(Color.Black, 4); return $"{path.IsVisible(20, 15)} {path.IsVisible(0, 0)} {path.IsOutlineVisible(10, 10, wide)} {path.IsOutlineVisible(25, 14, wide)} {(path.PointCount > 0 ? At(path.GetBounds(new Matrix(), wide)) : "")}"; });
        }
        Path("line", p => p.AddLine(10, 10, 40, 25));
        Path("lines", p => p.AddLines([new Point(10, 10), new Point(40, 25), new Point(20, 40)]));
        Path("two lines", p => { p.AddLine(10, 10, 40, 25); p.AddLine(40, 30, 10, 40); });
        Path("rectangle", p => p.AddRectangle(new Rectangle(10, 10, 30, 20)));
        Path("rectangles", p => p.AddRectangles([new Rectangle(10, 10, 30, 20), new Rectangle(15, 15, 5, 5)]));
        Path("empty rectangle", p => p.AddRectangle(new Rectangle(10, 10, 0, 20)));
        Path("ellipse", p => p.AddEllipse(10, 10, 30, 20));
        Path("arc", p => p.AddArc(10, 10, 30, 20, 30, 100));
        Path("arc round", p => p.AddArc(10, 10, 30, 20, 0, 360));
        Path("arc back", p => p.AddArc(10, 10, 30, 20, 90, -200));
        Path("pie", p => p.AddPie(10, 10, 30, 20, 30, 100));
        Path("bezier", p => p.AddBezier(10, 10, 20, 40, 30, 0, 40, 30));
        Path("beziers", p => p.AddBeziers(new Point(10, 10), new Point(20, 40), new Point(30, 0), new Point(40, 30), new Point(50, 60), new Point(60, 20), new Point(70, 30)));
        Path("curve", p => p.AddCurve([new Point(10, 10), new Point(30, 40), new Point(50, 10), new Point(70, 30)]));
        Path("tight curve", p => p.AddCurve([new Point(10, 10), new Point(30, 40), new Point(50, 10)], 0.2f));
        Path("part of a curve", p => p.AddCurve([new Point(10, 10), new Point(30, 40), new Point(50, 10), new Point(70, 30)], 1, 1, 0.5f));
        Path("closed curve", p => p.AddClosedCurve([new Point(10, 10), new Point(30, 40), new Point(50, 10)]));
        Path("polygon", p => p.AddPolygon([new Point(10, 10), new Point(40, 25), new Point(20, 40)]));
        Path("rounded", p => { p.AddArc(10, 10, 8, 8, 180, 90); p.AddArc(32, 10, 8, 8, 270, 90); p.AddArc(32, 22, 8, 8, 0, 90); p.AddArc(10, 22, 8, 8, 90, 90); p.CloseFigure(); });
        Path("figures", p => { p.AddLine(10, 10, 40, 25); p.StartFigure(); p.AddLine(40, 30, 10, 40); p.CloseAllFigures(); });
        Path("a path joined", p => { p.AddLine(10, 10, 40, 25); using GraphicsPath other = new(); other.AddLine(1, 2, 3, 4); p.AddPath(other, true); });
        Path("a path apart", p => { p.AddLine(10, 10, 40, 25); using GraphicsPath other = new(); other.AddLine(1, 2, 3, 4); p.AddPath(other, false); });
        Path("moved", p => { p.AddRectangle(new Rectangle(10, 10, 30, 20)); using Matrix m = new(2, 0, 0, 1, 5, 5); p.Transform(m); });
        Path("reversed", p => { p.AddLines([new Point(10, 10), new Point(40, 25), new Point(20, 40)]); p.AddEllipse(10, 10, 4, 4); p.Reverse(); });
        Path("nothing", _ => { });
        Try("path's last point", () => { using GraphicsPath p = new(); p.AddLine(1, 2, 3, 4); return At(p.GetLastPoint()); });
        Try("path's last point of none", () => { using GraphicsPath p = new(); return At(p.GetLastPoint()); });
        Try("path of points", () => { using GraphicsPath p = new([new Point(1, 2), new Point(3, 4), new Point(5, 6)], [0, 1, 0x81], FillMode.Winding); return Told(p); });
        Try("path widened", () => { using GraphicsPath p = new(); p.AddLine(10, 10, 40, 10); using Pen wide = new(Color.Black, 4); p.Widen(wide); return At(p.GetBounds()); });
        Try("path reset", () => { using GraphicsPath p = new(FillMode.Winding); p.AddLine(1, 2, 3, 4); p.Reset(); return $"{p.PointCount} {p.FillMode}"; });
    }

    private static string Told(Region region, Graphics g)
    {
        using Matrix still = new();
        RectangleF[] scans = region.GetRegionScans(still);
        return $"{region.IsEmpty(g)} {region.IsInfinite(g)} {At(region.GetBounds(g))} {scans.Length} {string.Concat(scans.Take(6).Select(At))}";
    }

    private static void Regions()
    {
        using Bitmap on = new(100, 100);
        using Graphics g = Graphics.FromImage(on);
        Try("region of all", () => { using Region r = new(); return Told(r, g); });
        Try("region of a rectangle", () => { using Region r = new(new Rectangle(10, 10, 30, 20)); return Told(r, g); });
        Try("region of a fractional rectangle", () => { using Region r = new(new RectangleF(10.4f, 10.6f, 30.3f, 20.2f)); return Told(r, g); });
        foreach ((string name, Action<Region, Rectangle> act) in new (string, Action<Region, Rectangle>)[] { ("intersect", (r, a) => r.Intersect(a)), ("union", (r, a) => r.Union(a)), ("xor", (r, a) => r.Xor(a)), ("exclude", (r, a) => r.Exclude(a)), ("complement", (r, a) => r.Complement(a)) })
        {
            Try($"region {name}", () => { using Region r = new(new Rectangle(10, 10, 30, 20)); act(r, new Rectangle(20, 5, 10, 15)); return Told(r, g); });
            Try($"region of all {name}", () => { using Region r = new(); act(r, new Rectangle(20, 5, 10, 15)); return $"{r.IsEmpty(g)} {r.IsInfinite(g)} {At(r.GetBounds(g))}"; });
            Try($"region of nothing {name}", () => { using Region r = new(); r.MakeEmpty(); act(r, new Rectangle(20, 5, 10, 15)); return Told(r, g); });
        }
        Try("region of a path", () => { using GraphicsPath p = new(); p.AddEllipse(10, 10, 30, 20); using Region r = new(p); return $"{At(r.GetBounds(g))} {r.IsVisible(25, 20)} {r.IsVisible(11, 11)}"; });
        Try("region moved", () => { using Region r = new(new Rectangle(10, 10, 30, 20)); r.Translate(5, -3); return Told(r, g); });
        Try("region turned", () => { using Region r = new(new Rectangle(10, 10, 30, 20)); using Matrix m = new(2, 0, 0, 2, 1, 1); r.Transform(m); return Told(r, g); });
        Try("region's points", () => { using Region r = new(new Rectangle(10, 10, 30, 20)); return $"{r.IsVisible(10, 10)} {r.IsVisible(40, 30)} {r.IsVisible(39, 29)} {r.IsVisible(new Rectangle(0, 0, 11, 11))} {r.IsVisible(new Rectangle(0, 0, 10, 10))}"; });
        foreach ((string name, int mode, Rectangle other) in new[]
        {
            ("a corner more", 2, new Rectangle(40, 30, 50, 60)), ("a hole", 4, new Rectangle(20, 20, 10, 10)), ("another beside it", 2, new Rectangle(70, 10, 10, 40)),
            ("the same below", 2, new Rectangle(10, 50, 50, 20)), ("nothing", 1, new Rectangle(100, 100, 5, 5)),
        })
        {
            Try($"region's numbers with {name}", () => Numbers(mode, other));
        }
        Try("equal regions", () => { using Region a = new(new Rectangle(1, 2, 3, 4)); using Region b = new(new Rectangle(1, 2, 3, 4)); return a.Equals(b, g); });
    }

    /// <summary>A region as its parts, with what stands before them, and what is answered for a byte too little.</summary>
    private static unsafe string Numbers(int mode, Rectangle other)
    {
        nint region = Native.CreateRectRgn(10, 10, 60, 50), second = Native.CreateRectRgn(other.Left, other.Top, other.Right, other.Bottom);
        Native.CombineRgn(region, region, second, mode);
        uint room = Native.GetRegionData(region, 0, null);
        byte[] into = new byte[room];
        uint less, given;
        fixed (byte* first = into)
        {
            less = Native.GetRegionData(region, room - 1, first);
            given = Native.GetRegionData(region, room, first);
        }
        Native.DeleteObject(second);
        Native.DeleteObject(region);
        return $"{room} {given} {less}: {string.Join(' ', System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(into).ToArray())}";
    }

    private static void PensAndBrushes()
    {
        Try("pen", () => { using Pen p = new(Color.Red); return $"{p.Width} {p.Alignment} {p.DashStyle} {p.DashCap} {p.DashOffset} {p.StartCap} {p.EndCap} {p.LineJoin} {p.MiterLimit} {p.PenType} {p.Color.ToArgb():X} {At(p.Transform)} {p.CompoundArray.Length}"; });
        foreach (DashStyle dash in Enum.GetValues<DashStyle>().Where(each => each != DashStyle.Custom))
        {
            Try($"pen {dash}", () => { using Pen p = new(Color.Red, 3) { DashStyle = dash }; return dash == DashStyle.Solid ? "solid" : string.Join(",", p.DashPattern); });
        }
        Try("pen's own dashes", () => { using Pen p = new(Color.Red, 3) { DashPattern = [1, 2, 3] }; return $"{p.DashStyle} {string.Join(",", p.DashPattern)}"; });
        Try("pen's ends", () => { using Pen p = new(Color.Red, 3); p.SetLineCap(LineCap.ArrowAnchor, LineCap.RoundAnchor, DashCap.Triangle); return $"{p.StartCap} {p.EndCap} {p.DashCap}"; });
        Try("pen of a brush", () => { using SolidBrush b = new(Color.Blue); using Pen p = new(b, 2); return $"{p.PenType} {p.Brush.GetType().Name} {p.Color.ToArgb():X}"; });
        Try("pen's transform", () => { using Pen p = new(Color.Red, 3); p.ScaleTransform(2, 3); p.RotateTransform(90); return At(p.Transform); });
        Try("gradient", () => { using LinearGradientBrush b = new(new Rectangle(10, 20, 30, 40), Color.Red, Color.Blue, LinearGradientMode.Vertical); return $"{At(b.Rectangle)} {At(b.Transform)} {b.WrapMode} {b.GammaCorrection} {b.LinearColors[0].ToArgb():X} {b.LinearColors[1].ToArgb():X} {b.Blend?.Factors.Length}"; });
        foreach (float angle in (float[])[0, 30, 45, 90, 135, 200])
        {
            Try($"gradient at {angle}", () => { using LinearGradientBrush b = new(new Rectangle(10, 20, 30, 40), Color.Red, Color.Blue, angle); return $"{At(b.Rectangle)} {At(b.Transform)}"; });
            Try($"gradient at {angle} scaled", () => { using LinearGradientBrush b = new(new Rectangle(10, 20, 30, 40), Color.Red, Color.Blue, angle, true); return $"{At(b.Rectangle)} {At(b.Transform)}"; });
        }
        Try("gradient between points", () => { using LinearGradientBrush b = new(new Point(10, 20), new Point(40, 60), Color.Red, Color.Blue); return $"{At(b.Rectangle)} {At(b.Transform)}"; });
        Try("gradient of colors", () => { using LinearGradientBrush b = new(new Point(0, 0), new Point(40, 0), Color.Red, Color.Blue) { InterpolationColors = new ColorBlend { Colors = [Color.Red, Color.Green, Color.Blue], Positions = [0, 0.3f, 1] } }; return $"{b.InterpolationColors.Colors.Length} {string.Join(",", b.InterpolationColors.Positions)}"; });
        Try("gradient of no width", () => { using LinearGradientBrush b = new(new Rectangle(10, 20, 0, 40), Color.Red, Color.Blue, 0f); return At(b.Rectangle); });
        Try("path gradient", () => { using GraphicsPath p = new(); p.AddEllipse(10, 10, 30, 20); using PathGradientBrush b = new(p); return $"{At(b.Rectangle)} {At(b.CenterPoint)} {b.CenterColor.ToArgb():X} {b.SurroundColors.Length} {At(b.FocusScales)} {b.WrapMode}"; });
        Try("path gradient of points", () => { using PathGradientBrush b = new([new Point(0, 0), new Point(40, 0), new Point(20, 30)]); return $"{At(b.Rectangle)} {At(b.CenterPoint)}"; });
        Try("hatch", () => { using HatchBrush b = new(HatchStyle.DiagonalCross, Color.Red); return $"{b.HatchStyle} {b.ForegroundColor.ToArgb():X} {b.BackgroundColor.ToArgb():X}"; });
        Try("texture", () => { using Bitmap t = new(8, 4); using TextureBrush b = new(t, WrapMode.TileFlipX); b.TranslateTransform(3, 4); return $"{b.WrapMode} {At(b.Transform)} {b.Image.Size}"; });
    }

    private static void States()
    {
        using Bitmap on = new(100, 80);
        using Graphics g = Graphics.FromImage(on);
        Try("graphics", () => $"{At(g.ClipBounds)} {At(g.VisibleClipBounds)} {g.CompositingMode} {g.CompositingQuality} {g.InterpolationMode} {g.PageScale} {g.PageUnit} {g.PixelOffsetMode} {g.RenderingOrigin} {g.SmoothingMode} {g.TextContrast} {g.TextRenderingHint} {At(g.Transform)} {g.DpiX} {g.DpiY} {g.IsClipEmpty} {g.IsVisibleClipEmpty}");
        Try("graphics moved", () => { g.TranslateTransform(10, 5); g.ScaleTransform(2, 2); g.RotateTransform(0); string told = $"{At(g.Transform)} {At(g.VisibleClipBounds)}"; g.ResetTransform(); return told; });
        Try("graphics clipped", () => { g.SetClip(new Rectangle(10, 10, 50, 40)); g.ExcludeClip(new Rectangle(20, 20, 5, 5)); g.TranslateClip(1, 1); string told = $"{At(g.ClipBounds)} {g.IsVisible(22, 22)} {g.IsVisible(12, 12)}"; g.ResetClip(); return told; });
        Try("graphics clipped twice", () => { g.SetClip(new Rectangle(10, 10, 50, 40)); g.IntersectClip(new Rectangle(0, 0, 20, 100)); string told = At(g.ClipBounds); g.ResetClip(); return told; });
        Try("graphics kept", () => { g.SetClip(new Rectangle(10, 10, 50, 40)); GraphicsState state = g.Save(); g.TranslateTransform(3, 3); g.ResetClip(); g.SmoothingMode = SmoothingMode.AntiAlias; g.Restore(state); string told = $"{At(g.ClipBounds)} {At(g.Transform)} {g.SmoothingMode}"; g.ResetClip(); return told; });
        Try("graphics contained", () => { GraphicsContainer c = g.BeginContainer(); g.TranslateTransform(3, 3); g.EndContainer(c); return At(g.Transform); });
        Try("graphics contained in a rectangle", () => { GraphicsContainer c = g.BeginContainer(new Rectangle(10, 10, 50, 40), new Rectangle(0, 0, 100, 80), GraphicsUnit.Pixel); string told = At(g.VisibleClipBounds); g.EndContainer(c); return told; });
        foreach (GraphicsUnit unit in (GraphicsUnit[])[GraphicsUnit.Pixel, GraphicsUnit.Point, GraphicsUnit.Inch, GraphicsUnit.Millimeter, GraphicsUnit.Document])
        {
            Try($"graphics in {unit}", () => { g.PageUnit = unit; PointF[] points = [new(1, 2)]; g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, points); string told = $"{At(points)} {At(g.VisibleClipBounds)}"; g.PageUnit = GraphicsUnit.Display; return told; });
        }
        Try("points between spaces", () => { g.TranslateTransform(10, 5); PointF[] points = [new(1, 2)]; g.TransformPoints(CoordinateSpace.World, CoordinateSpace.Device, points); g.ResetTransform(); return At(points); });
        Try("nearest color", () => g.GetNearestColor(Color.FromArgb(128, 10, 20, 30)).ToArgb().ToString("X"));
    }

    private static readonly (string Name, float Size, FontStyle Style)[] Faces =
        [("Segoe UI", 9, FontStyle.Regular), ("Segoe UI", 9, FontStyle.Bold), ("Segoe UI", 12, FontStyle.Regular), ("Segoe UI", 8.25f, FontStyle.Italic), ("Segoe UI", 20, FontStyle.Regular), ("Microsoft Sans Serif", 8.25f, FontStyle.Regular), ("Tahoma", 8.25f, FontStyle.Regular)];

    private static void Fonts()
    {
        using Bitmap on = new(100, 80);
        using Graphics g = Graphics.FromImage(on);
        foreach ((string name, float size, FontStyle style) in Faces)
        {
            Try($"font {name} {size} {style}", () => { using Font f = new(name, size, style); FontFamily family = f.FontFamily; return $"{f.Name} {f.Height} {f.GetHeight(g):0.###} {f.SizeInPoints} {f.Unit} {family.GetEmHeight(style)} {family.GetCellAscent(style)} {family.GetCellDescent(style)} {family.GetLineSpacing(style)} {f.GdiCharSet}"; });
        }
        foreach (GraphicsUnit unit in (GraphicsUnit[])[GraphicsUnit.Pixel, GraphicsUnit.Inch, GraphicsUnit.Millimeter, GraphicsUnit.Document])
        {
            Try($"font in {unit}", () => { using Font f = new("Segoe UI", unit == GraphicsUnit.Inch ? 0.2f : 12, unit); return $"{f.Size} {f.SizeInPoints:0.####} {f.Height} {f.GetHeight(96):0.###}"; });
        }
        Try("font that is none", () => { using Font f = new("No Such Font", 9); return $"{f.Name} {f.OriginalFontName}"; });
        Try("family that is none", () => { using FontFamily f = new("No Such Font"); return f.Name; });
        Try("generic families", () => $"{FontFamily.GenericSansSerif.Name} {FontFamily.GenericSerif.Name} {FontFamily.GenericMonospace.Name}");
        Try("family's styles", () => { using FontFamily f = new("Segoe UI"); return string.Join(" ", Enum.GetValues<FontStyle>().Select(f.IsStyleAvailable)); });
        Try("font's own description", () => { using Font f = new("Segoe UI", 9, FontStyle.Bold | FontStyle.Underline); using Font back = Font.FromHfont(f.ToHfont()); return $"{back.Name} {back.SizeInPoints} {back.Style}"; });
    }

    private static void Text()
    {
        using Bitmap on = new(400, 200);
        using Graphics g = Graphics.FromImage(on);
        string[] texts = ["", "A", "Hello, world", "Some words\nand a line", "  spaced  ", "The quick brown fox jumps over the lazy dog", "&File\tEdit"];
        foreach ((string name, float size, FontStyle style) in Faces.Take(5))
        {
            using Font f = new(name, size, style);
            foreach (string text in texts)
            {
                string told = $"{name} {size} {style} '{text.Replace("\n", "|").Replace("\t", ">")}'";
                Try($"measured {told}", () => At(new RectangleF(default, g.MeasureString(text, f))));
                Try($"measured in 100 {told}", () => At(new RectangleF(default, g.MeasureString(text, f, 100))));
                Try($"measured close {told}", () => At(new RectangleF(default, g.MeasureString(text, f, 1000, StringFormat.GenericTypographic))));
                Try($"measured as a label {told}", () => TextRenderer.MeasureText(g, text, f));
                Try($"measured as a label in 100 {told}", () => TextRenderer.MeasureText(g, text, f, new Size(100, 1000), TextFormatFlags.WordBreak));
                Try($"measured as a label with no room {told}", () => TextRenderer.MeasureText(g, text, f, new Size(1000, 1000), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix));
            }
        }
        using Font body = new("Segoe UI", 9);
        Try("string format", () => { using StringFormat s = new(); return $"{s.Alignment} {s.LineAlignment} {s.FormatFlags} {s.Trimming} {s.HotkeyPrefix} {s.DigitSubstitutionMethod} {s.GetTabStops(out float first).Length} {first}"; });
        Try("string format of types", () => { StringFormat s = StringFormat.GenericTypographic; return $"{s.FormatFlags} {s.Trimming}"; });
        Try("string's characters and lines", () => { g.MeasureString("The quick brown fox jumps over the lazy dog", body, new SizeF(100, 40), null, out int characters, out int lines); return $"{characters} {lines}"; });
        Try("string's ranges", () => { using StringFormat s = new(); s.SetMeasurableCharacterRanges([new CharacterRange(0, 4), new CharacterRange(5, 3)]); return string.Concat(g.MeasureCharacterRanges("Some text in a row", body, new RectangleF(10, 10, 200, 50), s).Select(r => At(r.GetBounds(g)))); });
        // Ten of a space between two letters less the letters alone, those a language writes in its numbers and times among them.
        foreach ((string name, int pixels) in new[] { ("Segoe UI", 12), ("Segoe UI", 16), ("Segoe UI", 100), ("Arial", 100), ("Microsoft Sans Serif", 11), ("Tahoma", 100) })
        {
            using Font f = new(name, pixels, GraphicsUnit.Pixel);
            foreach (int space in new[] { 0x20, 0xA0, 0x2002, 0x2003, 0x2007, 0x2008, 0x2009, 0x200A, 0x200B, 0x202F, 0x3000 })
            {
                const int Many = 10;
                string text = $"n{new string((char)space, Many)}n";
                Try($"space {space:X4} of {name} {pixels}", () => $"{TextRenderer.MeasureText(g, text, f, Size.Empty, TextFormatFlags.NoPadding).Width - TextRenderer.MeasureText(g, "nn", f, Size.Empty, TextFormatFlags.NoPadding).Width} drawn {(g.MeasureString(text, f, 5000, StringFormat.GenericTypographic).Width - g.MeasureString("nn", f, 5000, StringFormat.GenericTypographic).Width) / Many:0.##}");
            }
        }
    }

    private static void Images()
    {
        foreach (PixelFormat format in (PixelFormat[])[PixelFormat.Format32bppArgb, PixelFormat.Format32bppPArgb, PixelFormat.Format32bppRgb, PixelFormat.Format24bppRgb])
        {
            Try($"image {format}", () =>
            {
                using Bitmap b = new(5, 3, format);
                b.SetPixel(1, 1, Color.FromArgb(128, 200, 100, 50));
                BitmapData data = b.LockBits(new Rectangle(0, 0, 5, 3), ImageLockMode.ReadOnly, format);
                byte[] bytes = new byte[data.Stride * 3];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                b.UnlockBits(data);
                return $"{b.GetPixel(1, 1).ToArgb():X} {data.Stride} {Convert.ToHexString(bytes)} {b.HorizontalResolution} {b.RawFormat.Guid} {(ImageFlags)b.Flags} {Image.GetPixelFormatSize(format)}";
            });
        }
        Try("image turned", () => { using Bitmap b = new(3, 2); b.SetPixel(0, 0, Color.Red); b.RotateFlip(RotateFlipType.Rotate90FlipNone); return $"{b.Size} {b.GetPixel(1, 0).ToArgb():X}"; });
        Try("image written and read", () => { using Bitmap b = new(3, 2); b.SetPixel(0, 0, Color.Red); b.SetResolution(144, 72); using MemoryStream s = new(); b.Save(s, ImageFormat.Png); s.Position = 0; using Image back = Image.FromStream(s); return $"{back.Size} {back.HorizontalResolution} {back.VerticalResolution} {back.PixelFormat} {back.RawFormat.Guid}"; });
        Try("image's frames", () => { using Bitmap b = new(3, 2); return $"{b.FrameDimensionsList.Length} {b.FrameDimensionsList[0]} {b.GetFrameCount(FrameDimension.Page)}"; });
        Try("image that is none", () => { using MemoryStream s = new([1, 2, 3]); using Image i = Image.FromStream(s); return i.Size; });
        Try("image made clear", () => { using Bitmap b = new(2, 1); b.SetPixel(0, 0, Color.Magenta); b.SetPixel(1, 0, Color.Blue); b.MakeTransparent(Color.Magenta); return $"{b.GetPixel(0, 0).ToArgb():X} {b.GetPixel(1, 0).ToArgb():X}"; });
        Try("image through GDI", () => { using Bitmap b = new(2, 1); b.SetPixel(0, 0, Color.FromArgb(128, 255, 0, 0)); using Bitmap back = Image.FromHbitmap(b.GetHbitmap(Color.White)); return $"{back.PixelFormat} {back.GetPixel(0, 0).ToArgb():X} {back.GetPixel(1, 0).ToArgb():X}"; });
        Try("icon", () => { using Icon i = SystemIcons.Application; return $"{i.Size}"; });
        Try("encoders", () => string.Join(" ", ImageCodecInfo.GetImageEncoders().Select(each => each.MimeType)));
        Try("decoders", () => string.Join(" ", ImageCodecInfo.GetImageDecoders().Select(each => each.MimeType)));
    }

    /// <summary>What it draws, a picture each.</summary>
    public static void Pictures(string into)
    {
        Directory.CreateDirectory(into);
        foreach ((string name, Action<Graphics> draw) in Shapes)
        {
            using Bitmap picture = new(240, 160, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(picture)) { g.Clear(Color.White); draw(g); }
            picture.Save(Path.Combine(into, $"drawn-{name}.png"), ImageFormat.Png);
        }
    }

    private static void Figures(Graphics g, Pen pen, Brush brush)
    {
        g.FillRectangle(brush, 5, 5, 40, 30);
        g.DrawRectangle(pen, 5, 5, 40, 30);
        g.FillEllipse(brush, 55, 5, 40, 30);
        g.DrawEllipse(pen, 55, 5, 40, 30);
        g.DrawLine(pen, 105, 5, 145, 35);
        g.DrawLine(pen, 105, 35, 145, 35);
        g.DrawArc(pen, 155, 5, 40, 30, 20, 200);
        g.FillPie(brush, 5, 50, 40, 40, 30, 250);
        g.DrawPie(pen, 5, 50, 40, 40, 30, 250);
        Point[] star = [new(75, 50), new(90, 90), new(55, 65), new(95, 65), new(60, 90)];
        g.FillPolygon(brush, star);
        g.DrawPolygon(pen, star);
        g.DrawBezier(pen, 105, 50, 120, 100, 130, 20, 145, 90);
        g.DrawCurve(pen, [new Point(155, 60), new Point(170, 90), new Point(185, 50), new Point(200, 80)]);
        using GraphicsPath rounded = new();
        rounded.AddArc(5, 100, 16, 16, 180, 90);
        rounded.AddArc(59, 100, 16, 16, 270, 90);
        rounded.AddArc(59, 134, 16, 16, 0, 90);
        rounded.AddArc(5, 134, 16, 16, 90, 90);
        rounded.CloseFigure();
        g.FillPath(brush, rounded);
        g.DrawPath(pen, rounded);
    }

    private static readonly (string Name, Action<Graphics> Draw)[] Shapes =
    [
        ("plain", g => { using Pen pen = new(Color.Navy); Figures(g, pen, Brushes.Gold); }),
        ("smooth", g => { g.SmoothingMode = SmoothingMode.AntiAlias; using Pen pen = new(Color.Navy); Figures(g, pen, Brushes.Gold); }),
        ("wide", g => { g.SmoothingMode = SmoothingMode.AntiAlias; using Pen pen = new(Color.FromArgb(160, Color.Navy), 5); Figures(g, pen, Brushes.Gold); }),
        ("wide-plain", g => { using Pen pen = new(Color.Navy, 3); Figures(g, pen, Brushes.Gold); }),
        ("offset", g => { g.SmoothingMode = SmoothingMode.HighQuality; g.PixelOffsetMode = PixelOffsetMode.HighQuality; using Pen pen = new(Color.Navy); Figures(g, pen, Brushes.Gold); }),
        ("dashed", g => { float y = 8; foreach (DashStyle dash in (DashStyle[])[DashStyle.Dash, DashStyle.Dot, DashStyle.DashDot, DashStyle.DashDotDot]) { foreach (float width in (float[])[1, 2, 4]) { using Pen pen = new(Color.Black, width) { DashStyle = dash }; g.DrawLine(pen, 5, y, 115, y); g.DrawRectangle(pen, 130, y - 3, 100, 6); y += 12; } } }),
        ("caps", g => { g.SmoothingMode = SmoothingMode.AntiAlias; int y = 12; foreach (LineCap cap in (LineCap[])[LineCap.Flat, LineCap.Square, LineCap.Round, LineCap.Triangle, LineCap.SquareAnchor, LineCap.RoundAnchor, LineCap.DiamondAnchor, LineCap.ArrowAnchor]) { using Pen pen = new(Color.Black, 6) { StartCap = cap, EndCap = cap }; g.DrawLine(pen, 20, y, 100, y); y += 18; } using Pen arrow = new(Color.Red, 3) { CustomEndCap = new AdjustableArrowCap(4, 5) }; g.DrawLine(arrow, 130, 20, 220, 60); }),
        ("joins", g => { g.SmoothingMode = SmoothingMode.AntiAlias; int x = 10; foreach (LineJoin join in Enum.GetValues<LineJoin>()) { using Pen pen = new(Color.Black, 8) { LineJoin = join }; g.DrawLines(pen, [new Point(x, 60), new Point(x + 20, 15), new Point(x + 40, 60)]); x += 58; } using Pen inset = new(Color.Red, 6) { Alignment = PenAlignment.Inset }; g.DrawRectangle(inset, 10, 80, 60, 50); }),
        ("gradients", g => { int x = 5; foreach (float angle in (float[])[0, 45, 90, 135]) { Rectangle at = new(x, 5, 50, 60); using LinearGradientBrush b = new(at, Color.Red, Color.Blue, angle); g.FillRectangle(b, at); x += 57; } x = 5; foreach (Action<LinearGradientBrush> set in (Action<LinearGradientBrush>[])[b => b.SetSigmaBellShape(0.5f), b => b.SetBlendTriangularShape(0.3f), b => b.InterpolationColors = new ColorBlend { Colors = [Color.Red, Color.Lime, Color.Blue], Positions = [0, 0.3f, 1] }, b => b.WrapMode = WrapMode.TileFlipXY]) { Rectangle at = new(x, 75, 50, 60); using LinearGradientBrush b = new(at with { Width = 25 }, Color.Red, Color.Blue, 0f); set(b); g.FillRectangle(b, at); x += 57; } }),
        ("path-gradients", g => { using GraphicsPath p = new(); p.AddEllipse(5, 5, 100, 70); using PathGradientBrush b = new(p) { CenterColor = Color.White, SurroundColors = [Color.Navy] }; g.FillPath(b, p); Point[] three = [new(120, 10), new(220, 20), new(160, 80)]; using PathGradientBrush t = new(three) { CenterColor = Color.Yellow, SurroundColors = [Color.Red, Color.Lime, Color.Blue] }; g.FillPolygon(t, three); Rectangle square = new(10, 85, 90, 60); using GraphicsPath s = new(); s.AddRectangle(square); using PathGradientBrush f = new(s) { CenterColor = Color.White, SurroundColors = [Color.Green], FocusScales = new PointF(0.5f, 0.5f) }; g.FillRectangle(f, square); }),
        ("hatches", g => { int i = 0; foreach (HatchStyle style in Enum.GetValues<HatchStyle>().Distinct().Take(53)) { using HatchBrush b = new(style, Color.Black, Color.White); g.FillRectangle(b, 3 + (i % 10 * 23), 3 + (i / 10 * 25), 20, 22); i++; } }),
        ("text", g => { using Font f = new("Segoe UI", 9); using Font big = new("Segoe UI", 18, FontStyle.Bold); g.DrawString("As the system has it", f, Brushes.Black, 5, 5); int y = 22; foreach (TextRenderingHint hint in (TextRenderingHint[])[TextRenderingHint.AntiAlias, TextRenderingHint.AntiAliasGridFit, TextRenderingHint.ClearTypeGridFit, TextRenderingHint.SingleBitPerPixelGridFit]) { g.TextRenderingHint = hint; g.DrawString(hint.ToString(), f, Brushes.Black, 5, y); y += 17; } g.TextRenderingHint = TextRenderingHint.SystemDefault; g.DrawString("Large", big, Brushes.Navy, 5, 95); using StringFormat s = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord }; RectangleF at = new(120, 95, 110, 55); g.DrawRectangle(Pens.Gray, 120, 95, 110, 55); g.DrawString("Words in the middle of a box that are too many for it to hold them all", f, Brushes.Black, at, s); g.TranslateTransform(200, 80); g.RotateTransform(-30); g.DrawString("Turned", f, Brushes.Red, 0, 0); }),
        ("labels", g => { using Font f = new("Segoe UI", 9, FontStyle.Underline); using Font b = new("Segoe UI", 9, FontStyle.Bold | FontStyle.Italic | FontStyle.Strikeout); TextRenderer.DrawText(g, "&Underlined", f, new Point(5, 5), Color.Navy); TextRenderer.DrawText(g, "Bold, slanted", b, new Point(5, 25), Color.Black); Rectangle at = new(5, 50, 110, 40); g.DrawRectangle(Pens.Gray, at); TextRenderer.DrawText(g, "A label's words, too many for its box to hold", SystemFonts.MessageBoxFont, at, Color.Black, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter); TextRenderer.DrawText(g, @"C:\\A folder\\with a long\\path.txt", SystemFonts.MessageBoxFont, new Rectangle(5, 100, 110, 20), Color.Black, TextFormatFlags.PathEllipsis); TextRenderer.DrawText(g, "On a ground", SystemFonts.MessageBoxFont, new Point(125, 5), Color.White, Color.Maroon); TextRenderer.DrawText(g, "Right", SystemFonts.MessageBoxFont, new Rectangle(125, 30, 100, 20), Color.Black, TextFormatFlags.Right | TextFormatFlags.VerticalCenter); }),
        ("images", g => { using Bitmap b = new(8, 8); for (int i = 0; i < 64; i++) { b.SetPixel(i % 8, i / 8, (i % 8 + i / 8) % 2 == 0 ? Color.Red : Color.FromArgb(100, Color.Blue)); } g.DrawImage(b, 5, 5); g.DrawImage(b, new Rectangle(25, 5, 40, 40)); g.InterpolationMode = InterpolationMode.NearestNeighbor; g.DrawImage(b, new Rectangle(75, 5, 40, 40)); g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(b, new Rectangle(125, 5, 40, 40)); g.PixelOffsetMode = PixelOffsetMode.Default; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(b, new Rectangle(175, 5, 40, 40)); using ImageAttributes grey = new(); grey.SetColorMatrix(new ColorMatrix([[0.3f, 0.3f, 0.3f, 0, 0], [0.59f, 0.59f, 0.59f, 0, 0], [0.11f, 0.11f, 0.11f, 0, 0], [0, 0, 0, 0.5f, 0], [0, 0, 0, 0, 1]])); g.DrawImage(b, new Rectangle(5, 60, 40, 40), 0, 0, 8, 8, GraphicsUnit.Pixel, grey); g.DrawImage(b, new Rectangle(55, 60, 40, 40), 2, 2, 4, 4, GraphicsUnit.Pixel); ControlPaint.DrawImageDisabled(g, b, 110, 60, Color.White); g.DrawImage(b, [new Point(130, 60), new Point(170, 70), new Point(120, 100)]); using TextureBrush t = new(b); g.FillEllipse(t, 180, 60, 50, 50); }),
        ("preview", g => Previews.Drawn(g, smooth: false)),
        ("preview-smooth", g => Previews.Drawn(g, smooth: true)),
        ("clipped", g => { using GraphicsPath p = new(); p.AddEllipse(10, 10, 100, 70); g.SetClip(p); g.FillRectangle(Brushes.Orange, 0, 0, 240, 160); g.ResetClip(); using Region r = new(new Rectangle(120, 10, 100, 70)); r.Exclude(new Rectangle(140, 30, 20, 20)); g.FillRegion(Brushes.Green, r); g.TranslateTransform(20, 100); g.RotateTransform(15); g.ScaleTransform(1.5f, 0.8f); g.FillRectangle(Brushes.SteelBlue, 0, 0, 60, 30); g.DrawRectangle(Pens.Black, 0, 0, 60, 30); }),
        ("edges", g => { int x = 5; foreach (Border3DStyle style in Enum.GetValues<Border3DStyle>()) { ControlPaint.DrawBorder3D(g, new Rectangle(x, 5, 18, 24), style); x += 22; } ControlPaint.DrawButton(g, 5, 40, 40, 22, ButtonState.Normal); ControlPaint.DrawButton(g, 50, 40, 40, 22, ButtonState.Pushed); ControlPaint.DrawCheckBox(g, 95, 40, 16, 16, ButtonState.Checked); ControlPaint.DrawRadioButton(g, 115, 40, 16, 16, ButtonState.Checked); ControlPaint.DrawComboButton(g, 135, 40, 17, 20, ButtonState.Normal); ControlPaint.DrawScrollButton(g, 155, 40, 17, 17, ScrollButton.Up, ButtonState.Normal); ControlPaint.DrawMenuGlyph(g, 175, 40, 16, 16, MenuGlyph.Arrow); ControlPaint.DrawCaptionButton(g, 195, 40, 18, 16, CaptionButton.Close, ButtonState.Normal); ControlPaint.DrawSizeGrip(g, SystemColors.Control, 215, 40, 16, 16); ControlPaint.DrawBorder(g, new Rectangle(5, 75, 60, 30), Color.Red, ButtonBorderStyle.Dashed); ControlPaint.DrawBorder(g, new Rectangle(70, 75, 60, 30), Color.Red, 3, ButtonBorderStyle.Solid, Color.Blue, 3, ButtonBorderStyle.Outset, Color.Green, 3, ButtonBorderStyle.Inset, Color.Black, 3, ButtonBorderStyle.Dotted); ControlPaint.DrawFocusRectangle(g, new Rectangle(140, 75, 60, 30)); ControlPaint.DrawGrid(g, new Rectangle(5, 115, 100, 40), new Size(8, 8), Color.White); ControlPaint.DrawStringDisabled(g, "Disabled", SystemFonts.MessageBoxFont!, SystemColors.Control, new RectangleF(115, 120, 100, 20), StringFormat.GenericDefault); }),
    ];
}
