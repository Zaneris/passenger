namespace Passenger.Win32;

/// <summary>gdi32's and user32's functions that measure and draw a text or tell of a font, of one byte a letter.</summary>
[Answers]
internal static unsafe class OneByteDrawingCalls
{
    public static nint CreateDCA(byte* driver, byte* device, byte* port, [HasText] nint mode)
    {
        using Lent named = Lent.Of(device);
        PrintMode wide = mode == 0 ? default : LetteredShapes.ModeOf((void*)mode);
        return Contexts.CreateDCW(null, named.At, null, mode == 0 ? 0 : (nint)(&wide));
    }

    public static nint CreateICA(byte* driver, byte* device, byte* port, [HasText] nint mode) => CreateDCA(driver, device, port, mode);

    public static nint ResetDCA(nint context, PrintMode* mode)
    {
        PrintMode wide = mode == null ? default : LetteredShapes.ModeOf(mode);
        return PrintCalls.ResetDCW(context, mode == null ? null : &wide);
    }

    public static int StartDocA(nint context, PrintCalls.DocumentAsked* asked)
    {
        if (asked == null)
        {
            return PrintCalls.StartDocW(context, null);
        }
        using Lent name = Lent.Of((byte*)asked->Name), output = Lent.Of((byte*)asked->Output), kind = Lent.Of((byte*)asked->Kind);
        PrintCalls.DocumentAsked wide = *asked;
        wide.Name = name.At;
        wide.Output = output.At;
        wide.Kind = kind.At;
        return PrintCalls.StartDocW(context, &wide);
    }

    public static nint CreateFontIndirectA(FontDescribed* described)
    {
        FontDescribed wide = described == null ? default : LetteredShapes.FontOf(described);
        return Contexts.CreateFontIndirectW(described == null ? null : &wide);
    }

    public static int GetObjectA(nint handle, int size, [HasText, GivesText] void* into)
    {
        if (Handles.Of<GdiObject>(handle) is not GdiFont font)
        {
            return Contexts.GetObjectW(handle, size, into);
        }
        int whole = LetteredShapes.Narrowed(sizeof(FontDescribed), LetteredShapes.Font);
        if (into == null || size <= 0)
        {
            return into == null ? whole : 0;
        }
        FontDescribed described = font.Described;
        LetteredShapes.Narrow(&described, sizeof(FontDescribed), LetteredShapes.Font, into, size);
        return Math.Min(size, whole);
    }

    /// <summary>Unlike the one of two bytes a letter it doesn't count the end it writes.</summary>
    public static int GetTextFaceA(nint context, int most, [GivesText] byte* into)
    {
        if (into == null)
        {
            return ByHandDrawingCalls.GetTextFaceW(context, most, null);
        }
        return OneByte.Fill(into, most, (made, room) => Math.Max(0, ByHandDrawingCalls.GetTextFaceW(context, room, made) - 1));
    }

    public static int GetTextMetricsA(nint context, TextMetrics* into)
    {
        TextMetrics told;
        int answered = TextCalls.GetTextMetricsW(context, &told);
        if (answered != 0)
        {
            LetteredShapes.Give(told, into);
        }
        return answered;
    }

    public static int EnumFontFamiliesExA(nint context, FontDescribed* asked, [GivesText] delegate* unmanaged<FontTold*, MetricsTold*, uint, nint, int> each, nint given, uint none)
    {
        FontDescribed wide = asked == null ? default : LetteredShapes.FontOf(asked);
        bool isTurned = OneByte.IsTurned(each);
        return ByHandDrawingCalls.EachFont(asked == null ? null : &wide, (font, metrics, kind) =>
        {
            const int NewsAt = 56, WideNewsAt = 60;
            byte* described = stackalloc byte[LetteredShapes.Narrowed(sizeof(FontTold), LetteredShapes.Listed)], measured = stackalloc byte[NewsAt + sizeof(MetricsTold) - WideNewsAt];
            LetteredShapes.Narrow(font, sizeof(FontTold), LetteredShapes.Listed, described, int.MaxValue, isTurned);
            LetteredShapes.Give(metrics->Metrics, measured);
            Buffer.MemoryCopy((byte*)metrics + WideNewsAt, measured + NewsAt, sizeof(MetricsTold) - WideNewsAt, sizeof(MetricsTold) - WideNewsAt);
            return each((FontTold*)described, (MetricsTold*)measured, kind, given);
        });
    }

    public static int EnumFontFamiliesA(nint context, byte* family, [GivesText] delegate* unmanaged<FontTold*, MetricsTold*, uint, nint, int> each, nint given)
    {
        FontDescribed asked = FontDescribed.Of(OneByte.Read(family) ?? string.Empty, 0, 0, italic: false);
        FontDescribed* narrow = stackalloc FontDescribed[1];
        LetteredShapes.Give(asked, narrow);
        return EnumFontFamiliesExA(context, narrow, each, given, 0);
    }

    public static int DrawTextA(nint context, byte* text, int count, Rect* area, uint format) => DrawTextExA(context, text, count, area, format, null);

    public static int DrawTextExA(nint context, byte* text, int count, Rect* area, uint format, int* parameters)
    {
        using Lent said = Lent.Of(text, ref count);
        return TextCalls.DrawTextExW(context, said.At, count, area, format, parameters);
    }

    public static int TextOutA(nint context, int x, int y, byte* text, int count) => ExtTextOutA(context, x, y, 0, null, text, (uint)count, null);

    public static int ExtTextOutA(nint context, int x, int y, uint options, Rect* area, byte* text, uint count, int* advances)
    {
        int letters = (int)count;
        using Lent said = Lent.Of(text, ref letters);
        return TextCalls.ExtTextOutW(context, x, y, options, area, said.At, (uint)letters, advances);
    }

    public static int TabbedTextOutA(nint context, int x, int y, byte* text, int count, int stops, int* places, int from)
    {
        using Lent said = Lent.Of(text, ref count);
        return ByHandDrawingCalls.TabbedTextOutW(context, x, y, said.At, count, stops, places, from);
    }

    public static uint GetTabbedTextExtentA(nint context, byte* text, int count, int stops, int* places)
    {
        using Lent said = Lent.Of(text, ref count);
        return ByHandDrawingCalls.GetTabbedTextExtentW(context, said.At, count, stops, places);
    }

    public static int GetTextExtentPoint32A(nint context, byte* text, int count, Size* into)
    {
        using Lent said = Lent.Of(text, ref count);
        return TextCalls.GetTextExtentPoint32W(context, said.At, count, into);
    }

    public static int GetTextExtentExPointA(nint context, byte* text, int count, int most, int* fit, int* ends, Size* into)
    {
        using Lent said = Lent.Of(text, ref count);
        return TextCalls.GetTextExtentExPointW(context, said.At, count, most, fit, ends, into);
    }
}
