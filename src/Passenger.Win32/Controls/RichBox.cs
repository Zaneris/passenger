using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A rich edit box as far as a design shows one: its words without their marks, in its own color on its own ground.</summary>
internal sealed unsafe class RichBox(Window window) : EditBox(window)
{
    private const char Break = '\r';

    private SKColor? ground;
    private SKColor? ink;
    private int events;
    private int options;

    protected override ControlEdge? Edge => null;

    /// <summary>They go where it needs none, unless its style keeps them (ES_DISABLENOSCROLL).</summary>
    protected override bool KeepsBars => Window.Has(0x2000);

    protected override Point Origin => new(1, 1);

    protected override GdiBrush Ground(DeviceContext context)
    {
        context.State.TextColor = ink ?? SystemColors.Of(SystemColor.WindowText);
        return new GdiBrush(ground ?? SystemColors.Of(SystemColor.Window));
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        // A text's range (CHARRANGE), its characters counted; a format's (CHARFORMAT) mask and color.
        const int MaskAt = 4, ColorAt = 20;
        const uint HasColor = 0x40000000, AutomaticColor = 0x40000000;
        switch (message)
        {
            case Em.StreamIn:
                string text = RichStream.Read(l, (int)w);
                fixed (char* given = text)
                {
                    base.Answer(Wm.SetText, 0, (nint)given);
                }
                return Window.Text.Length;
            case Em.StreamOut:
                return RichStream.Write(l, (int)w, Window.Text);
            case Wm.GetTextLength or Em.GetTextLengthEx:
                return Window.Text.Length;
            case Em.GetTextEx:
                return Strings.Put(Window.Text.Replace('\n', Break), (char*)l, *(int*)w / sizeof(char));
            case Em.GetTextRange:
                (int from, int to) = (((int*)l)[0], ((int*)l)[1]);
                to = to < 0 ? Window.Text.Length : Math.Min(to, Window.Text.Length);
                return Strings.Put(Window.Text[Math.Min(from, to)..to], *(char**)(l + 8), to - from + 1);
            case Em.ExGetSel:
                int start, end;
                base.Answer(Em.GetSel, (nint)(&start), (nint)(&end));
                (((int*)l)[0], ((int*)l)[1]) = (start, end);
                return 0;
            case Em.ExSetSel:
                base.Answer(Em.SetSel, ((int*)l)[0], ((int*)l)[1]);
                return Math.Min(((int*)l)[1], Window.Text.Length);
            case Em.ExLineFromChar:
                return base.Answer(Em.LineFromChar, l, 0);
            case Em.ExLimitText:
                return base.Answer(Em.LimitText, l, 0);
            case Em.PosFromChar:
                // The place asked for first, the character after it, as a rich edit box takes it.
                nint place = base.Answer(message, l, 0) ?? -1;
                *(Point*)w = place == -1 ? default : new Point((short)place, (short)(place >> 16));
                return 0;
            case Em.CharFromPos:
                Point asked = *(Point*)l;
                return base.Answer(message, 0, WindowKeeper.Pair(asked.X, asked.Y)) & 0xFFFF;
            case Em.SetBackColor:
                uint before = Contexts.ReferenceOf(ground ?? SystemColors.Of(SystemColor.Window));
                ground = w != 0 ? null : Contexts.ColorOf((uint)l);
                Repaint();
                return (nint)before;
            case Em.SetCharFormat:
                if ((*(uint*)(l + MaskAt) & HasColor) != 0)
                {
                    ink = (*(uint*)(l + (2 * MaskAt)) & AutomaticColor) != 0 ? null : Contexts.ColorOf(*(uint*)(l + ColorAt));
                    Repaint();
                }
                return 1;
            case Em.SetEventMask:
                int heard = events;
                events = (int)l;
                return heard;
            case Em.SetOptions:
                options = (int)l;
                return options;
            case Em.SetLangOptions or Em.SetParaFormat or Em.SetOleCallback or Em.SetTargetDevice or Em.SetZoom or Em.HideSelection or Em.GetCharFormat or Em.GetParaFormat:
                return 1;
            case Em.GetLangOptions or Em.AutoUrlDetect or Em.SelectionType or Em.CanRedo or Em.CanPaste or Em.GetUndoName or Em.GetRedoName or Em.GetZoom or Em.GetOleInterface:
                return 0;
            default:
                return base.Answer(message, w, l);
        }
    }
}
