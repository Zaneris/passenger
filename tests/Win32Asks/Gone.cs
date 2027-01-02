using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>What becomes of a picture, a Graphics, a brush and a device context once what they stand on is disposed of or deleted while they are still held.</summary>
internal static partial class Gone
{
    [LibraryImport("gdi32")] private static partial nint CreateCompatibleDC(nint context);
    [LibraryImport("gdi32")] private static partial int DeleteDC(nint context);
    [LibraryImport("gdi32")] private static partial nint SelectObject(nint context, nint held);
    [LibraryImport("gdi32")] private static partial int DeleteObject(nint held);
    [LibraryImport("gdi32")] private static partial uint GetObjectType(nint held);
    [LibraryImport("gdi32")] private static partial uint GetPixel(nint context, int x, int y);
    [LibraryImport("gdi32")] private static partial uint SetPixel(nint context, int x, int y, uint color);
    [LibraryImport("gdi32")] private static partial nint CreateSolidBrush(uint color);
    [LibraryImport("gdi32")] private static partial nint CreatePatternBrush(nint bitmap);

    private static readonly (string Name, Action<Graphics> Does)[] Uses =
    [
        ("Clear", g => g.Clear(Color.Blue)), ("FillRectangle", g => g.FillRectangle(Brushes.Green, 1, 1, 5, 5)), ("DrawLine", g => g.DrawLine(Pens.Red, 0, 0, 5, 5)),
        ("DrawString", g => g.DrawString("a", SystemFonts.DefaultFont, Brushes.Red, 1, 1)), ("MeasureString", g => g.MeasureString("a", SystemFonts.DefaultFont)),
        ("DrawImage", g => g.DrawImage(SystemIcons.Error.ToBitmap(), 0, 0)), ("TranslateTransform", g => g.TranslateTransform(1, 1)), ("SetClip", g => g.SetClip(new Rectangle(0, 0, 4, 4))),
        ("Save and Restore", g => g.Restore(g.Save())), ("VisibleClipBounds", g => _ = g.VisibleClipBounds), ("DpiX", g => _ = g.DpiX), ("SmoothingMode", g => g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality),
        ("Flush", g => g.Flush()), ("GetHdc", g => { _ = g.GetHdc(); g.ReleaseHdc(); }), ("Dispose", g => g.Dispose()),
    ];

    public static void Ask()
    {
        foreach ((string name, Action<Graphics> does) in Uses)
        {
            Bitmap picture = new(20, 20);
            Graphics graphics = Graphics.FromImage(picture);
            picture.Dispose();
            Program.Tell($"{name} on a picture disposed of", Saves.Tried(() => does(graphics)));
            Program.Tell($"{name} on it, and then again", Saves.Tried(() => does(graphics)));
        }
        using (Bitmap picture = Red())
        {
            TextureBrush brush = new(picture);
            Bitmap clone = (Bitmap)picture.Clone(), part = picture.Clone(new Rectangle(2, 2, 6, 6), PixelFormat.Format32bppArgb);
            nint handle = picture.GetHbitmap();
            Icon icon = Icon.FromHandle(picture.GetHicon());
            using ImageList list = new() { ImageSize = new Size(16, 16) };
            list.Images.Add(picture);
            _ = list.Handle;
            picture.Dispose();
            using Bitmap onto = new(20, 20);
            using Graphics graphics = Graphics.FromImage(onto);
            graphics.FillRectangle(brush, 0, 0, 20, 20);
            Program.Tell("a texture of a picture disposed of", $"{onto.GetPixel(3, 3)}");
            Program.Tell("its clone, its part, its handle, its icon and its place in a list",
                $"{clone.GetPixel(3, 3)} {part.GetPixel(3, 3)} {Image.FromHbitmap(handle).GetPixel(3, 3)} {icon.ToBitmap().GetPixel(3, 3)} {((Bitmap)list.Images[0]).GetPixel(3, 3)}");
            Program.Tell("its width, its pixel, its clone once it is gone", $"{Saves.Tried(() => _ = picture.Width)}; {Saves.Tried(() => _ = picture.GetPixel(0, 0))}; {Saves.Tried(() => _ = picture.Clone())}");
            Image back = Image.FromHbitmap(handle);
            Program.Tell("a handle deleted whose picture was made", $"{DeleteObject(handle)}, {((Bitmap)back).GetPixel(3, 3)}, and again {DeleteObject(handle)}");
        }
        AskDeleted();
        AskElsewhere();
    }

    [LibraryImport("user32", SetLastError = true)] private static partial int DestroyWindow(nint window);
    [LibraryImport("user32")] private static partial int IsWindow(nint window);

    /// <summary>A window ended, and a control disposed of, by another thread than its own, which goes on with its messages meanwhile.</summary>
    private static void AskElsewhere()
    {
        using Form form = new();
        foreach ((string what, Control one, bool isChild) in new (string, Control, bool)[] { ("a control", new Button(), true), ("a control of no form", new Control(), false), ("a form", new Form(), false) })
        {
            if (isChild)
            {
                form.Controls.Add(one);
            }
            nint window = one.Handle;
            (int answer, int why) = (0, 0);
            Elsewhere(() => (answer, why) = (DestroyWindow(window), Marshal.GetLastPInvokeError()));
            Program.Tell($"{what} ended by another thread", $"{answer} as {why}, there still {IsWindow(window)}");
            bool ends = Elsewhere(one.Dispose);
            Typing.Pump();
            Program.Tell($"{what} disposed of by another thread", $"{(ends ? "comes back" : "never comes back")}, disposed of {one.IsDisposed}, there still {IsWindow(window)}");
        }

        static bool Elsewhere(Action does)
        {
            Thread other = new(() => does()) { IsBackground = true };
            other.Start();
            for (int i = 0; i < 300 && other.IsAlive; i++)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            return !other.IsAlive;
        }
    }

    private static void AskDeleted()
    {
        using Bitmap picture = Red();
        nint bitmap = picture.GetHbitmap(), context = CreateCompatibleDC(0), before = SelectObject(context, bitmap);
        Program.Tell("a bitmap deleted that is chosen", $"{DeleteObject(bitmap)}, its kind {GetObjectType(bitmap)}, its pixel {GetPixel(context, 3, 3):X}, one set {SetPixel(context, 3, 3, 0xFF00):X}, read {GetPixel(context, 3, 3):X}");
        Program.Tell("another chosen for it", $"{SelectObject(context, before) == bitmap}, its kind {GetObjectType(bitmap)}, deleted again {DeleteObject(bitmap)}, chosen again {SelectObject(context, bitmap) != 0}");
        nint second = picture.GetHbitmap();
        SelectObject(context, second);
        Program.Tell("a context deleted with a bitmap chosen", $"{DeleteDC(context)}, its bitmap {Image.FromHbitmap(second).GetPixel(3, 3)}, its kind {GetObjectType(second)}, read from it {GetPixel(context, 3, 3):X}, deleted again {DeleteDC(context)}");
        nint third = CreateCompatibleDC(0), brush = CreateSolidBrush(0xFF), pattern = CreatePatternBrush(second);
        SelectObject(third, brush);
        Program.Tell("a brush deleted that is chosen", $"{DeleteObject(brush)}, its kind {GetObjectType(brush)}");
        Program.Tell("a pattern's bitmap deleted", $"{DeleteObject(second)}, the pattern's kind {GetObjectType(pattern)}, deleted {DeleteObject(pattern)}");
        using Bitmap drawn = Red();
        using Graphics graphics = Graphics.FromImage(drawn);
        nint own = graphics.GetHdc();
        drawn.Dispose();
        Program.Tell("a picture disposed of whose context is out", $"{SetPixel(own, 2, 2, 0xFF00):X}, {Saves.Tried(() => graphics.ReleaseHdc())}");
        using Bitmap locked = Red();
        BitmapData bits = locked.LockBits(new Rectangle(0, 0, 4, 4), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        locked.Dispose();
        Program.Tell("a picture disposed of whose bits are out", Saves.Tried(() => locked.UnlockBits(bits)));
    }

    private static Bitmap Red()
    {
        Bitmap made = new(16, 16);
        using Graphics graphics = Graphics.FromImage(made);
        graphics.Clear(Color.Red);
        return made;
    }
}
