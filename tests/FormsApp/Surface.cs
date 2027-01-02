using System.Drawing.Drawing2D;

namespace FormsApp;

/// <summary>A control that draws itself and takes the mouse and the keys itself.</summary>
internal sealed class Surface : Panel
{
    public Surface()
    {
        SetStyle(ControlStyles.Selectable | ControlStyles.UserMouse | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        TabStop = true;
    }

    protected override bool IsInputKey(Keys keyData) => true;

    protected override void OnPaint(PaintEventArgs e)
    {
        using LinearGradientBrush ground = new(ClientRectangle, Color.SteelBlue, Color.White, 30);
        e.Graphics.FillRectangle(ground, ClientRectangle);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawEllipse(Pens.DarkRed, 10, 10, Width - 24, Height - 24);
        TextRenderer.DrawText(e.Graphics, $"{Width} by {Height}", Font, ClientRectangle, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private static string Of(MouseEventArgs e) => $"{e.Button} {e.X},{e.Y}";

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Program.Say($"surface down {Of(e)} {e.Clicks}");
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Program.Say($"surface up {Of(e)}");
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Program.Say($"surface move {Of(e)}");
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Program.Say($"surface wheel {e.Delta}");
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        Program.Say($"surface key {e.KeyData}");
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        Program.Say($"surface char {(int)e.KeyChar:X}");
    }
}
