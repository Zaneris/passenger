using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>A page seen before it is printed, drawn far smaller than its printer's dots: what of its thin lines, dashes and bars is still there.</summary>
internal static class Previews
{
    /// <summary>What is left of the page's part that the pictures look at, in hundredths of an inch.</summary>
    private const int Across = 230, Down = 150;

    [DllImport("gdi32")]
    private static extern bool Rectangle(nint context, int left, int top, int right, int bottom);

    [DllImport("gdi32")]
    private static extern bool MoveToEx(nint context, int x, int y, nint before);

    [DllImport("gdi32")]
    private static extern bool LineTo(nint context, int x, int y);

    public static void Drawn(Graphics onto, bool smooth)
    {
        PreviewPrintController seen = new() { UseAntiAlias = smooth };
        PrinterSettings printer = new() { PrinterName = Prints.Pdf };
        using PrintDocument document = new() { PrinterSettings = printer, PrintController = seen };
        document.PrintPage += (_, page) => Page(page.Graphics!);
        document.Print();
        PreviewPageInfo info = seen.GetPreviewPageInfo()[0];
        using Image picture = info.Image;
        onto.SmoothingMode = smooth ? SmoothingMode.AntiAlias : SmoothingMode.None;
        // The first are the sizes a preview has a page in where it shows it whole.
        foreach ((float scale, int x, int y) in new[] { (0.5f, 4, 4), (0.25f, 124, 4), (0.12f, 188, 4), (0.36f, 4, 88), (0.73f, 92, 60) })
        {
            GraphicsState before = onto.Save();
            onto.SetClip(new RectangleF(x, y, Across * scale, Down * scale));
            onto.DrawImage(picture, new RectangleF(x, y, info.PhysicalSize.Width * scale, info.PhysicalSize.Height * scale));
            onto.Restore(before);
        }
    }

    private static void Page(Graphics g)
    {
        const int Left = 10, Right = 110, Beside = 125;
        int y = 10;
        foreach (float width in (float[])[0, 1, 2, 5])
        {
            using Pen pen = new(Color.Red, width);
            g.DrawLine(pen, Left, y, Right, y);
            g.DrawRectangle(pen, Beside, y, 40, 10);
            y += 17;
        }
        foreach (DashStyle dash in (DashStyle[])[DashStyle.Dash, DashStyle.Dot])
        {
            using Pen pen = new(Color.Black) { DashStyle = dash };
            g.DrawLine(pen, Left, y, Right, y);
            y += 9;
        }
        using (Pen pen = new(Color.FromArgb(120, Color.Blue)))
        {
            g.DrawLine(pen, Left, y, Right, y);
            g.DrawEllipse(pen, Beside, y - 18, 40, 25);
            g.DrawLine(pen, Beside + 50, 10, Beside + 90, 90);
        }
        y += 9;
        foreach (float height in (float[])[0.5f, 1, 3])
        {
            g.FillRectangle(Brushes.Green, Left, y, Right - Left, height);
            g.FillRectangle(Brushes.Green, Beside + (height * 10), y - 5, height, 40);
            y += 9;
        }
        nint context = g.GetHdc();
        const int Dots = 6;
        MoveToEx(context, Left * Dots, y * Dots, 0);
        LineTo(context, Right * Dots, y * Dots);
        Rectangle(context, (Beside + 50) * Dots, 100 * Dots, (Beside + 90) * Dots, 130 * Dots);
        g.ReleaseHdc(context);
    }
}
