using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A label of the system's own drawing: its text as its style stands it.</summary>
internal sealed class StaticText(Window window) : SystemControl(window)
{
    /// <summary>A label's styles (SS_): its kind, and its words as written.</summary>
    public const uint KindMask = 0x1F, Icon = 3;

    /// <summary>Gives it the icon it shows (STM_SETICON), and asks which that is.</summary>
    public const uint SetIcon = 0x170, GetIcon = 0x171;

    private const uint Center = 1, Right = 2, Simple = 11, LeftAsWritten = 12, NoPrefix = 0x80, Tells = 0x100, BrokenAsEdited = 0x2000, Sunken = 0x1000, EllipsisMask = 0xC000, EndEllipsis = 0x4000;

    private nint icon;

    protected override bool TakesKeys => false;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        if (message == Wm.NcHitTest && !Window.Has(Tells))
        {
            return Hit.Transparent;
        }
        if (message == Wm.GetDialogCode)
        {
            return DialogCode.Label;
        }
        if (message == Wm.NcCreate && Window.Has(Sunken))
        {
            Window.ExtendedStyle |= ExtendedStyle.StaticEdge;
        }
        if (message is SetIcon or GetIcon)
        {
            nint before = icon;
            if (message == SetIcon)
            {
                icon = w;
                Repaint();
            }
            return before;
        }
        if (message != Wm.SetText)
        {
            return null;
        }
        DefaultProcedure.Answer(Window, message, w, l);
        Repaint();
        return 1;
    }

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Ground(context, Wm.ColorStatic, SystemColor.ButtonFace));
        uint kind = Window.Style & KindMask;
        if (kind == Icon)
        {
            if (Handles.Of<GdiIcon>(icon) is { } shown)
            {
                shown.Draw(context, new SKRect(0, 0, shown.Picture.Width, shown.Picture.Height));
            }
            return;
        }
        uint format = (kind switch { Center => TextFormat.Center, Right => TextFormat.Right, _ => 0u }) | (kind is Simple or LeftAsWritten ? TextFormat.SingleLine : TextFormat.WordBreak) | TextFormat.ExpandTabs;
        format |= Window.Has(BrokenAsEdited) ? TextFormat.EditControl : 0;
        format |= Window.Has(NoPrefix) ? TextFormat.NoPrefix : TextFormat.HidePrefix;
        format |= (Window.Style & EllipsisMask) == EndEllipsis ? TextFormat.EndEllipsis : 0;
        Write(context, Window.Text, Client, format, Window.IsEnabled ? null : SystemColors.Of(SystemColor.GrayText));
    }
}
