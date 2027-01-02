using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Passenger.WinFormsDesigner;

/// <summary>A form's title bar drawn over its client area as its window gets it where it runs: Windows 11's, a Mac's or GNOME's, of a window in front (<see cref="FormTitle"/>). Measured on each system's own, in units of
/// 96 to the inch. Its words are drawn over the bar's own colour, which the letters' smoothed edges are blended into: told none, GDI draws them heavy in a bitmap.</summary>
internal sealed class TitleBar
{
    private const int WindowsHeight = 31, MacHeight = 32, LinuxHeight = 39, Dpi = 96, PointsAnInch = 72, IconSize = 16;

    /// <summary>The system's own face, which it names so.</summary>
    private const string MacFace = ".AppleSystemUIFont";

    /// <summary>How high the words are in a Mac's bar and in GNOME's, where they stand a little above the middle.</summary>
    private const float MacWords = 13, LinuxWords = 14.67f;

    private const int AboveMiddle = 3;

    private readonly FormTitle title;
    private readonly Form form;
    private readonly float unit;

    /// <summary>The bar's, its words' and signs', and how much of a sign is seen where its button is greyed.</summary>
    private readonly Color ground, ink;
    private readonly bool isDark;
    private const int Greyed = 60;

    private TitleBar(Form form, FormTitle title)
    {
        (this.form, this.title, unit) = (form, title, OperatingSystem.IsWindows() ? form.DeviceDpi / (float)Dpi : 1);
        isDark = SystemColors.Window.GetBrightness() < 0.5f;
        ground = OperatingSystem.IsWindows() ? isDark ? Color.FromArgb(0x20, 0x20, 0x20) : Color.FromArgb(0xF3, 0xF3, 0xF3)
            : OperatingSystem.IsMacOS() ? isDark ? Color.FromArgb(0x1E, 0x1E, 0x1E) : Color.White
            : isDark ? Color.FromArgb(0x2B, 0x2B, 0x2B) : Color.FromArgb(0xE1, 0xDE, 0xDB);
        ink = OperatingSystem.IsLinux() ? isDark ? Color.FromArgb(0xEE, 0xEE, 0xEC) : Color.FromArgb(0x2E, 0x34, 0x36)
            : OperatingSystem.IsMacOS() ? isDark ? Color.FromArgb(0x9A, 0x9A, 0x9A) : Color.FromArgb(0x59, 0x59, 0x59) : isDark ? Color.White : Color.Black;
    }

    /// <summary>A form's, whose window is made; null for one without, or for another control.</summary>
    public static TitleBar? Of(Control root) => root is Form form && FormTitle.Of(form) is { } title ? new TitleBar(form, title) : null;

    public int Height => (int)MathF.Round(unit * (OperatingSystem.IsWindows() ? WindowsHeight : OperatingSystem.IsMacOS() ? MacHeight : LinuxHeight));

    public void Draw(Graphics drawing, int width)
    {
        using (SolidBrush fill = new(ground))
        {
            drawing.FillRectangle(fill, 0, 0, width, Height);
        }
        GraphicsState before = drawing.Save();
        drawing.SmoothingMode = SmoothingMode.AntiAlias;
        drawing.PixelOffsetMode = PixelOffsetMode.Half;
        (float left, float right, bool isCentered) = OperatingSystem.IsWindows() ? OnWindows(drawing, width) : OperatingSystem.IsMacOS() ? OnMac(drawing, width) : OnLinux(drawing, width);
        drawing.Restore(before);
        Words(drawing, left * unit, width - (right * unit), isCentered ? width : null);
    }

    private void Words(Graphics drawing, float from, float to, int? middleOf)
    {
        Font caption = SystemFonts.CaptionFont ?? Control.DefaultFont;
        using Font font = OperatingSystem.IsWindows() ? (Font)caption.Clone() : new Font(OperatingSystem.IsMacOS() ? MacFace : GnomeSettings.Font?.Family ?? caption.FontFamily.Name,
            OperatingSystem.IsMacOS() ? MacWords : GnomeSettings.Font is { } gnome ? gnome.Points * Dpi / PointsAnInch : LinuxWords, FontStyle.Bold, GraphicsUnit.Pixel);
        bool isWindows = OperatingSystem.IsWindows(), fromRight = isWindows && form.RightToLeft == RightToLeft.Yes;
        using StringFormat set = new(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };
        set.FormatFlags |= StringFormatFlags.NoWrap;
        if (middleOf is { } width)
        {
            // In the middle of the whole bar, or as near to it as the buttons leave room.
            float wide = drawing.MeasureString(form.Text, font, PointF.Empty, set).Width;
            from = Math.Max(from, Math.Min((width - wide) / 2, to - wide));
        }
        Rectangle room = Rectangle.FromLTRB((int)from, 0, Math.Max((int)from, (int)to), OperatingSystem.IsLinux() ? Height - AboveMiddle : Height);
        if (!isWindows)
        {
            // Each letter at its true place, as those systems set them, and not at the next whole pixel as GDI does.
            using SolidBrush color = new(ink);
            drawing.TextRenderingHint = TextRenderingHint.AntiAlias;
            drawing.DrawString(form.Text, font, color, RectangleF.FromLTRB(from, room.Top, Math.Max(from, to), room.Bottom), set);
            return;
        }
        TextRenderer.DrawText(drawing, form.Text, font, room, ink, ground, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding
            | (fromRight ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left));
    }

    /// <summary>Signs alone, 46 units apart, and a tool window's close in a small red box; the whole of it the other way round where the form's layout is.</summary>
    private (float Left, float Right, bool IsCentered) OnWindows(Graphics drawing, int width)
    {
        const float Step = 46, FromEdge = 24, Across = 15, Small = 21, SmallDown = 8, Side = 8, IconLeft = 9, AfterIcon = 29;
        float whole = width / unit, used = Side;
        drawing.ScaleTransform(unit, unit);
        if (title.IsSmall)
        {
            if (title.Close != TitleButton.None)
            {
                float at = title.IsMirrored ? 0 : whole - Small;
                using SolidBrush red = new(Color.FromArgb(0xC7, 0x50, 0x50));
                using Pen cross = new(Color.White, 1.6f);
                drawing.FillRectangle(red, at, SmallDown, Small, Small);
                Cross(drawing, cross, at + (Small / 2), SmallDown + (Small / 2), 2.5f);
                used = Small + Side;
            }
        }
        else
        {
            float at = FromEdge;
            foreach ((TitleButton button, Action<Pen, float> sign) in new (TitleButton, Action<Pen, float>)[]
            {
                (title.Close, (pen, x) => Cross(drawing, pen, x, Across, 4.5f)), (title.Help, (pen, x) => Question(drawing, pen, x, Across)),
                (title.Maximize, (pen, x) => Rounded(drawing, pen, x - 4.5f, Across - 4.5f, 9, 1)), (title.Minimize, (pen, x) => drawing.DrawLine(pen, x - 5, Across, x + 5, Across)),
            })
            {
                if (button != TitleButton.None)
                {
                    using Pen pen = new(button == TitleButton.Greyed ? Color.FromArgb(Greyed, ink) : ink, 1);
                    sign(pen, title.IsMirrored ? at : whole - at);
                    at += Step;
                }
            }
            used = at > FromEdge ? at - FromEdge + Side : Side;
        }
        if (title.HasIcon)
        {
            Icon(drawing, title.IsMirrored ? whole - IconLeft - IconSize : IconLeft, (WindowsHeight - IconSize) / 2);
        }
        float before = title.HasIcon ? AfterIcon : Side;
        return title.IsMirrored ? (used, before, false) : (before, used, false);
    }

    /// <summary>Three lights, each with a darker edge, grey where they do nothing, over a fine line, and no icon; a form that isn't to be sized can't be made large there.</summary>
    private (float Left, float Right, bool IsCentered) OnMac(Graphics drawing, int width)
    {
        const float First = 9, Step = 23, Size = 14, Down = 9, Words = 84, Side = 12, Edge = 1;
        bool isSized = form.FormBorderStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow;
        using (SolidBrush line = new(isDark ? Color.FromArgb(0x23, 0x23, 0x23) : Color.FromArgb(0xE6, 0xE6, 0xE6)))
        {
            drawing.FillRectangle(line, 0, MacHeight - 1, width, 1);
        }
        (int Light, int Edge) grey = isDark ? (0x414141, 0x4A4A4A) : (0xDCDCDC, 0xD3D3D3);
        float at = First;
        foreach ((bool works, (int Light, int Edge) colors) in new[]
        {
            (title.Close == TitleButton.There, (0xFF5C5F, isDark ? 0xED2125 : 0xFF3337)), (title.Minimize == TitleButton.There, (0xFAC800, isDark ? 0xF2AF00 : 0xF8B500)),
            (isSized && title.Maximize == TitleButton.There, (0x34C759, isDark ? 0x00A61D : 0x01B930)),
        })
        {
            (int light, int edge) = works ? colors : grey;
            using SolidBrush around = new(Solid(edge)), within = new(Solid(light));
            drawing.FillEllipse(around, at, Down, Size, Size);
            drawing.FillEllipse(within, at + Edge, Down + Edge, Size - (2 * Edge), Size - (2 * Edge));
            at += Step;
        }
        return (Words, Side, false);

        static Color Solid(int color) => Color.FromArgb(0xFF, Color.FromArgb(color));
    }

    /// <summary>GNOME's, as it frames an X11 window: each sign eight units across, and the words in the middle of the whole where they have room there.</summary>
    private (float Left, float Right, bool IsCentered) OnLinux(Graphics drawing, int width)
    {
        const float FromEdge = 19, Step = 36, Beside = 22, Down = 19, Reach = 4, Line = 2, Inner = Reach - (Line / 2);
        bool isSized = form.FormBorderStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow;
        using (LinearGradientBrush shade = new(new Rectangle(0, 0, 1, LinuxHeight), ground, isDark ? Color.FromArgb(0x26, 0x26, 0x26) : Color.FromArgb(0xDA, 0xD6, 0xD2), LinearGradientMode.Vertical))
        using (SolidBrush foot = new(isDark ? Color.FromArgb(0x07, 0x07, 0x07) : Color.FromArgb(0xBF, 0xB8, 0xB1)))
        {
            drawing.FillRectangle(shade, 0, 0, width, LinuxHeight - 1);
            drawing.FillRectangle(foot, 0, LinuxHeight - 1, width, 1);
        }
        using Pen pen = new(ink, Line);
        Dictionary<string, (bool Stands, Action<float> Sign)> signs = new()
        {
            ["close"] = (title.Close == TitleButton.There, x => Cross(drawing, pen, x, Down, Reach - 0.5f)), ["minimize"] = (title.Minimize == TitleButton.There, x => drawing.DrawLine(pen, x - Reach, Down + Inner, x + Reach, Down + Inner)),
            ["maximize"] = (isSized && title.Maximize == TitleButton.There, x => drawing.DrawRectangle(pen, x - Inner, Down - Inner, 2 * Inner, 2 * Inner)),
        };
        (string[] atLeft, string[] atRight) = GnomeSettings.Buttons;
        return (Side(atLeft, at => at), Side(atRight.Reverse(), at => width - at), true);

        // How far the buttons of a side reach into the bar, the first of them at its edge, and the room that is kept beside them.
        float Side(IEnumerable<string> names, Func<float, float> place)
        {
            float at = FromEdge;
            foreach (string name in names)
            {
                if (signs.TryGetValue(name, out (bool Stands, Action<float> Sign) button) && button.Stands)
                {
                    button.Sign(place(at));
                    at += Step;
                }
            }
            return at - (Step / 2) + Beside;
        }
    }

    private static void Cross(Graphics drawing, Pen pen, float x, float y, float reach)
    {
        drawing.DrawLine(pen, x - reach, y - reach, x + reach, y + reach);
        drawing.DrawLine(pen, x - reach, y + reach, x + reach, y - reach);
    }

    private static void Rounded(Graphics drawing, Pen pen, float x, float y, float side, float corner)
    {
        using GraphicsPath path = new();
        float turn = 2 * corner;
        path.AddArc(x, y, turn, turn, 180, 90);
        path.AddArc(x + side - turn, y, turn, turn, 270, 90);
        path.AddArc(x + side - turn, y + side - turn, turn, turn, 0, 90);
        path.AddArc(x, y + side - turn, turn, turn, 90, 90);
        path.CloseFigure();
        drawing.DrawPath(pen, path);
    }

    private static void Question(Graphics drawing, Pen pen, float x, float y)
    {
        drawing.DrawBezier(pen, x - 2.5f, y - 2.5f, x - 2, y - 6.5f, x + 3.5f, y - 6, x + 2.5f, y - 2.5f);
        drawing.DrawBezier(pen, x + 2.5f, y - 2.5f, x + 2, y - 0.5f, x, y - 0.5f, x, y + 2);
        using SolidBrush dot = new(pen.Color);
        drawing.FillEllipse(dot, x - 0.75f, y + 4, 1.5f, 1.5f);
    }

    private void Icon(Graphics drawing, float x, float y)
    {
        if (form.Icon is { } own)
        {
            int size = (int)MathF.Round(IconSize * unit);
            using Icon fitted = new(own, size, size);
            using Bitmap picture = fitted.ToBitmap();
            drawing.DrawImage(picture, x, y, IconSize, IconSize);
        }
    }
}
