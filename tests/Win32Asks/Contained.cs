using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>A Graphics' container, whose units and clip lie in those round it, paths joined to one another, shapes of no width and of less than none, a window found by its title in other letters, and the
/// item a list's choice goes on from as one is put in at its place.</summary>
internal static partial class Contained
{
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowW(string? type, string? title);

    [LibraryImport("gdi32")]
    private static partial int Rectangle(nint context, int left, int top, int right, int bottom);

    [LibraryImport("gdi32")]
    private static partial int Ellipse(nint context, int left, int top, int right, int bottom);

    [LibraryImport("gdi32")]
    private static partial int RoundRect(nint context, int left, int top, int right, int bottom, int width, int height);

    public static void Ask()
    {
        Containers();
        Ways();
        Paths();
        Thin();
        using Form form = new() { Text = "Found By Its Title", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(300, 200) };
        ListView list = new() { Bounds = new Rectangle(10, 10, 250, 150), View = View.Details };
        list.Columns.Add("One", 100);
        list.Items.AddRange([.. Enumerable.Range(0, 5).Select(i => new ListViewItem($"item {i}"))]);
        form.Controls.Add(list);
        form.Show();
        Application.DoEvents();
        foreach (string title in new[] { "Found By Its Title", "found by its title", "FOUND BY ITS TITLE", "Found By Its" })
        {
            Program.Tell($"a window titled '{title}'", FindWindowW(null, title) == form.Handle ? "found" : "none");
        }
        const uint SetMark = 0x1043, GetMark = 0x1042;
        foreach (int at in new[] { 1, 2, 3 })
        {
            Native.SendMessageW(list.Handle, SetMark, 0, 2);
            list.Items.Insert(at, "new");
            Program.Tell($"the mark at 2 once an item is put in at {at}", $"{Native.SendMessageW(list.Handle, GetMark, 0, 0)}");
            list.Items.RemoveAt(at);
            Program.Tell($"and taken out at {at}", $"{Native.SendMessageW(list.Handle, GetMark, 0, 0)}");
        }
    }

    private static void Containers()
    {
        foreach (string way in new[] { "a container", "one in units of its own", "a state kept" })
        {
            using Bitmap on = new(120, 100);
            using Graphics g = Graphics.FromImage(on);
            g.TranslateTransform(20, 10);
            g.ScaleTransform(2, 1);
            g.SetClip(new Rectangle(0, 0, 40, 50));
            GraphicsContainer? container = way switch { "a container" => g.BeginContainer(), "one in units of its own" => g.BeginContainer(new Rectangle(0, 0, 30, 30), new Rectangle(0, 0, 10, 10), GraphicsUnit.Pixel), _ => null };
            GraphicsState? state = container is null ? g.Save() : null;
            Tell("begun");
            g.TranslateTransform(5, 5);
            Tell("moved");
            g.ResetTransform();
            Tell("its units reset");
            g.SetClip(new Rectangle(-100, -100, 500, 500), CombineMode.Replace);
            Tell("a large clip set");
            g.Clear(Color.Red);
            Program.Tell($"{way}: cleared", Filled(on));
            g.ResetClip();
            Tell("its clip reset");
            using (SolidBrush blue = new(Color.Blue))
            {
                g.FillRectangle(blue, 0, 0, 4, 4);
            }
            Program.Tell($"{way}: a square at its corner", Filled(on, Color.Blue));
            if (container is not null)
            {
                g.EndContainer(container);
            }
            else
            {
                g.Restore(state!);
            }
            Tell("ended");

            void Tell(string what)
            {
                PointF[] corner = [new(0, 0), new(1, 1)];
                g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, corner);
                using Matrix matrix = g.Transform;
                Program.Tell($"{way}: {what}", string.Create(CultureInfo.InvariantCulture, $"units {string.Join(' ', matrix.Elements.Select(each => $"{each:0.##}"))}, corner at {corner[0].X:0.##},{corner[0].Y:0.##} and {corner[1].X:0.##},{corner[1].Y:0.##}, clip {Shown(g.ClipBounds)} seen {Shown(g.VisibleClipBounds)}"));
            }
        }
    }

    /// <summary>How a container draws where the Graphics round it was told how, in which units it measures, and what clip there is under units of its own where none was set.</summary>
    private static void Ways()
    {
        using Bitmap on = new(120, 100);
        using Graphics g = Graphics.FromImage(on);
        g.ScaleTransform(2, 1);
        g.TranslateTransform(3, 4);
        Program.Tell("no clip in other units", $"{Shown(g.ClipBounds)} seen {Shown(g.VisibleClipBounds)}");
        g.ResetTransform();
        (g.PageUnit, g.PageScale, g.SmoothingMode, g.PixelOffsetMode) = (GraphicsUnit.Millimeter, 2, SmoothingMode.AntiAlias, PixelOffsetMode.Half);
        (g.InterpolationMode, g.CompositingMode, g.CompositingQuality) = (InterpolationMode.NearestNeighbor, CompositingMode.SourceCopy, CompositingQuality.HighQuality);
        (g.TextRenderingHint, g.TextContrast, g.RenderingOrigin) = (System.Drawing.Text.TextRenderingHint.AntiAlias, 7, new Point(3, 5));
        Tell("as told");
        GraphicsContainer container = g.BeginContainer();
        Tell("in a container");
        g.PageUnit = GraphicsUnit.Point;
        Tell("in one that measures in points");
        g.EndContainer(container);
        Tell("after it");
        foreach (PixelOffsetMode offset in new[] { PixelOffsetMode.HighQuality, PixelOffsetMode.HighSpeed, PixelOffsetMode.None })
        {
            g.PixelOffsetMode = offset;
            Tell($"with {offset}");
        }
        g.PixelOffsetMode = PixelOffsetMode.Default;
        g.PageScale = 1;
        g.TranslateTransform(5, 6);
        g.ScaleTransform(2, 3);
        g.SetClip(new Rectangle(1, 1, 4, 3));
        Lies("moved in millimeters");
        foreach ((string begun, Func<GraphicsContainer> begins) in new (string, Func<GraphicsContainer>)[]
                 {
                     ("a container", () => g.BeginContainer()), ("one of pixels", () => g.BeginContainer(new Rectangle(1, 2, 30, 30), new Rectangle(3, 4, 10, 10), GraphicsUnit.Pixel)),
                     ("one of points", () => g.BeginContainer(new Rectangle(1, 2, 30, 30), new Rectangle(3, 4, 10, 10), GraphicsUnit.Point)),
                 })
        {
            GraphicsContainer outer = begins();
            Lies($"{begun} begun there");
            g.PageUnit = GraphicsUnit.Point;
            g.TranslateTransform(7, 8);
            Lies($"{begun} moved in points");
            GraphicsContainer inner = g.BeginContainer();
            Lies($"a container in {begun}");
            g.EndContainer(inner);
            g.EndContainer(outer);
        }
        g.ResetTransform();
        using Graphics page = new System.Drawing.Printing.PrinterSettings { PrinterName = Prints.Pdf }.CreateMeasurementGraphics();
        float before = One(page);
        GraphicsContainer onPage = page.BeginContainer();
        float inside = One(page);
        page.EndContainer(onPage);
        Program.Tell("a hundredth of an inch of a printed page, in a container", string.Create(CultureInfo.InvariantCulture, $"{inside / before:0.##} times as large, after it {One(page) / before:0.##}"));

        void Lies(string what)
        {
            PointF[] world = [new(0, 0), new(1, 1)], page = [new(0, 0), new(1, 1)];
            g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, world);
            g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.Page, page);
            Program.Tell($"lies {what}", string.Create(CultureInfo.InvariantCulture, $"{world[0].X:0.##},{world[0].Y:0.##} and {world[1].X:0.##},{world[1].Y:0.##}, its page {page[0].X:0.##},{page[0].Y:0.##} and {page[1].X:0.##},{page[1].Y:0.##}, seen {Shown(g.VisibleClipBounds)}"));
        }

        static float One(Graphics g)
        {
            PointF[] ends = [new(0, 0), new(100, 0)];
            g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, ends);
            return ends[1].X - ends[0].X;
        }

        void Tell(string what)
        {
            PointF[] world = [new(0, 0), new(1, 1)], page = [new(0, 0), new(1, 1)];
            g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, world);
            g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.Page, page);
            Program.Tell($"ways {what}", string.Create(CultureInfo.InvariantCulture, $"{g.PageUnit} by {g.PageScale} {g.SmoothingMode} {g.PixelOffsetMode} {g.InterpolationMode} {g.CompositingMode} {g.CompositingQuality} {g.TextRenderingHint} {g.TextContrast} {g.RenderingOrigin}, one is {world[1].X:0.##},{world[1].Y:0.##}, of the page {page[1].X:0.##},{page[1].Y:0.##}"));
        }
    }

    private static void Paths()
    {
        (string What, Action<GraphicsPath> Does)[] begins =
        [
            ("a line", path => path.AddLine(0, 0, 10, 0)), ("a closed figure", path => { path.AddLines([new Point(0, 0), new Point(10, 0), new Point(10, 10)]); path.CloseFigure(); }),
            ("a line and a figure begun", path => { path.AddLine(0, 0, 10, 0); path.StartFigure(); }), ("nothing", _ => { }), ("a rectangle", path => path.AddRectangle(new Rectangle(0, 0, 10, 10))),
        ];
        foreach ((string what, Action<GraphicsPath> does) in begins)
        {
            foreach (bool joined in new[] { true, false })
            {
                using GraphicsPath path = new(), other = new();
                does(path);
                other.AddLine(20, 20, 30, 20);
                path.AddPath(other, joined);
                path.AddLine(40, 40, 50, 40);
                Program.Tell($"a line added to {what}{(joined ? ", joined" : string.Empty)}", string.Join(' ', path.PathPoints.Zip(path.PathTypes, (point, type) => $"{point.X},{point.Y}:{type:X}")));
            }
        }
    }

    private static void Thin()
    {
        foreach ((string what, int right, int bottom) in new[] { ("of no width", 10, 30), ("of no height", 30, 10), ("of neither", 10, 10), ("a pixel wide", 11, 30), ("two wide", 12, 30), ("the other way round", 5, 4) })
        {
            foreach ((string shape, Func<nint, int> draws) in new (string, Func<nint, int>)[]
                     { ("a rectangle", context => Rectangle(context, 10, 10, right, bottom)), ("an ellipse", context => Ellipse(context, 10, 10, right, bottom)), ("a rounded one", context => RoundRect(context, 10, 10, right, bottom, 6, 6)) })
            {
                using Bitmap on = new(40, 40);
                int answer;
                using (Graphics g = Graphics.FromImage(on))
                {
                    g.Clear(Color.Lime);
                    nint context = g.GetHdc();
                    answer = draws(context);
                    g.ReleaseHdc(context);
                }
                Program.Tell($"{shape} {what}", $"{answer}: {Filled(on, Color.Black)}, white {Filled(on, Color.White)}");
            }
        }
        foreach ((int width, int height) in new[] { (-5, 10), (10, -5), (-5, -5), (0, 10) })
        {
            foreach ((string shape, Action<Graphics, Brush> draws) in new (string, Action<Graphics, Brush>)[]
                     {
                         ("a rectangle filled", (g, brush) => g.FillRectangle(brush, 20, 20, width, height)), ("an ellipse filled", (g, brush) => g.FillEllipse(brush, 20, 20, width, height)),
                         ("a rectangle drawn", (g, brush) => { using Pen pen = new(brush); g.DrawRectangle(pen, 20, 20, width, height); }), ("an ellipse drawn", (g, brush) => { using Pen pen = new(brush); g.DrawEllipse(pen, 20, 20, width, height); }),
                     })
            {
                using Bitmap on = new(40, 40);
                using Graphics g = Graphics.FromImage(on);
                string threw = string.Empty;
                try
                {
                    draws(g, Brushes.Black);
                }
                catch (Exception refused) when (refused is ArgumentException or ExternalException)
                {
                    threw = $" threw {refused.GetType().Name}";
                }
                Program.Tell($"{shape}, {width} by {height}", $"{Filled(on)}{threw}");
            }
        }
    }

    private static string Shown(RectangleF at) => string.Create(CultureInfo.InvariantCulture, $"{at.X:0.#},{at.Y:0.#} {at.Width:0.#}x{at.Height:0.#}");

    /// <summary>Where pixels of a color lie, or any there are, and how many.</summary>
    private static string Filled(Bitmap on, Color? of = null)
    {
        List<Point> found = [.. Enumerable.Range(0, on.Height).SelectMany(y => Enumerable.Range(0, on.Width).Select(x => new Point(x, y))).Where(at => of is { } asked ? on.GetPixel(at.X, at.Y).ToArgb() == asked.ToArgb() : on.GetPixel(at.X, at.Y).A > 0)];
        return found.Count == 0 ? "none" : $"{found.Min(at => at.X)},{found.Min(at => at.Y)} to {found.Max(at => at.X)},{found.Max(at => at.Y)}: {found.Count}";
    }
}
