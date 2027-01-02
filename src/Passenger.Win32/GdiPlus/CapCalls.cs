using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s ends of lines of a program's own.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class CapCalls
{
    private static GpCap Cap(nint cap) => Of<GpCap>(cap);

    public static int GdipCreateCustomLineCap(nint filled, nint drawn, int baseCap, float inset, nint* cap) =>
        Made(new GpCap { Filled = filled == 0 ? null : P(filled).Clone(), Drawn = drawn == 0 ? null : P(drawn).Clone(), Base = baseCap, Inset = inset }, cap);

    public static int GdipCreateAdjustableArrowCap(float height, float width, int filled, nint* cap) => Made(new GpCap { Kind = GpCap.ArrowKind, Height = height, Width = width, IsFilled = filled != 0, Base = Ends.Triangle }, cap);

    public static int GdipCloneCustomLineCap(nint cap, nint* to) => Made(Cap(cap).Clone(), to);
    public static int GdipDeleteCustomLineCap(nint cap) => Free(cap);
    public static int GdipGetCustomLineCapType(nint cap, int* kind) => Give(kind, Cap(cap).Kind);
    public static int GdipGetCustomLineCapBaseCap(nint cap, int* c) => Give(c, Cap(cap).Base);
    public static int GdipSetCustomLineCapBaseCap(nint cap, int c) => Set(Cap(cap).Base = c);
    public static int GdipGetCustomLineCapBaseInset(nint cap, float* inset) => Give(inset, Cap(cap).Inset);
    public static int GdipSetCustomLineCapBaseInset(nint cap, float inset) => Set(Cap(cap).Inset = inset);
    public static int GdipGetCustomLineCapStrokeJoin(nint cap, int* join) => Give(join, Cap(cap).Join);
    public static int GdipSetCustomLineCapStrokeJoin(nint cap, int join) => Set(Cap(cap).Join = join);
    public static int GdipGetCustomLineCapWidthScale(nint cap, float* scale) => Give(scale, Cap(cap).Scale);
    public static int GdipSetCustomLineCapWidthScale(nint cap, float scale) => Set(Cap(cap).Scale = scale);

    public static int GdipGetCustomLineCapStrokeCaps(nint cap, int* start, int* end)
    {
        (*start, *end) = (Cap(cap).StartCap, Cap(cap).EndCap);
        return Ok;
    }

    public static int GdipSetCustomLineCapStrokeCaps(nint cap, int start, int end)
    {
        GpCap held = Cap(cap);
        (held.StartCap, held.EndCap) = (start, end);
        return Ok;
    }

    public static int GdipGetAdjustableArrowCapWidth(nint cap, float* width) => Give(width, Cap(cap).Width);
    public static int GdipSetAdjustableArrowCapWidth(nint cap, float width) => Set(Cap(cap).Width = width);
    public static int GdipGetAdjustableArrowCapHeight(nint cap, float* height) => Give(height, Cap(cap).Height);
    public static int GdipSetAdjustableArrowCapHeight(nint cap, float height) => Set(Cap(cap).Height = height);
    public static int GdipGetAdjustableArrowCapMiddleInset(nint cap, float* inset) => Give(inset, Cap(cap).Middle);
    public static int GdipSetAdjustableArrowCapMiddleInset(nint cap, float inset) => Set(Cap(cap).Middle = inset);
    public static int GdipGetAdjustableArrowCapFillState(nint cap, int* filled) => Give(filled, Cap(cap).IsFilled ? 1 : 0);
    public static int GdipSetAdjustableArrowCapFillState(nint cap, int filled) => Set(Cap(cap).IsFilled = filled != 0);

    private static int Own(nint* into, GpCap? cap) => cap is null ? Give(into, (nint)0) : Made(cap.Clone(), into);

    public static int GdipGetPenCustomStartCap(nint pen, nint* cap) => Own(cap, Of<GpPen>(pen).OwnStart);
    public static int GdipGetPenCustomEndCap(nint pen, nint* cap) => Own(cap, Of<GpPen>(pen).OwnEnd);

    public static int GdipSetPenCustomStartCap(nint pen, nint cap)
    {
        GpPen held = Of<GpPen>(pen);
        (held.StartCap, held.OwnStart) = cap == 0 ? (Ends.Flat, null) : (Ends.Own, Cap(cap).Clone());
        return Ok;
    }

    public static int GdipSetPenCustomEndCap(nint pen, nint cap)
    {
        GpPen held = Of<GpPen>(pen);
        (held.EndCap, held.OwnEnd) = cap == 0 ? (Ends.Flat, null) : (Ends.Own, Cap(cap).Clone());
        return Ok;
    }
}
