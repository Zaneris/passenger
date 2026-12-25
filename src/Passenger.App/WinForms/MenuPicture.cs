using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Passenger.Core;

namespace Passenger.App.WinForms;

/// <summary>An open menu's picture as Windows Forms drew it, made wider by what is typed in it: its left side with the items'
/// texts and its right with their arrows as they are, the ground between them drawn on; and a square outline round a row
/// chosen, in a colour that shows on the menu's ground.</summary>
internal sealed class MenuPicture(DesignMenu menu, Bitmap picture, double wider, DesignBounds? marked, IBrush line) : Control
{
    /// <summary>The menu's right side with its items' arrows, kept as wide as it is.</summary>
    private const double Arrows = 20;

    protected override Size MeasureOverride(Size availableSize) => new(menu.Width + wider, menu.Height);

    public override void Render(DrawingContext context)
    {
        double scale = picture.Size.Width / menu.Width;
        double left = Math.Floor(menu.Width - Arrows);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
        {
            Piece(0, left, 0, left);
            if (wider > 0)
            {
                Piece(left - 1, 1, left, wider);
            }
            Piece(left, menu.Width - left, left + wider, menu.Width - left);
        }
        if (marked is { } row)
        {
            context.DrawRectangle(new Pen(line, FormDesignPane.OutlineWidth), new Rect(row.X, row.Y, row.Width + wider, row.Height).Deflate(FormDesignPane.OutlineWidth / 2));
        }

        void Piece(double from, double width, double to, double across) =>
            context.DrawImage(picture, new Rect(from * scale, 0, width * scale, picture.Size.Height), new Rect(to, 0, across, menu.Height));
    }
}
