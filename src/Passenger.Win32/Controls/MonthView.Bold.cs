using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The days a program has written bold (MCS_DAYSTATE): it is asked for those of the months in sight whenever these are others, and may say them itself.</summary>
internal sealed unsafe partial class MonthView
{
    /// <summary>What its holder is asked with (NMDAYSTATE): the first month in sight, how many there are, and where a bit goes for each of a month's days.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DaysAsked
    {
        public Notice Told;
        public fixed ushort Start[8];
        public int Count;
        public uint* Days;
    }

    private const uint KeepsDays = 0x1;

    private const int AsksDays = -747;

    /// <summary>The bold days, a bit for each and a number for each month, and which month the first is of.</summary>
    private uint[] bold = [];
    private int boldFrom;

    private Face Bold { get; } = Face.Of("Segoe UI", -12, 700, italic: false);

    /// <summary>The months in sight, those of the pale days before and after among them: the first and how many.</summary>
    private (int First, int Count) InSight => NumberOf(Within(First)) is var first ? (first, NumberOf(Within(FirstIn(MonthsShown - 1).AddDays((Weeks * Days) - 1))) - first + 1) : default;

    private void AskBold()
    {
        (int first, int count) = InSight;
        if (!Window.Has(KeepsDays) || (first == boldFrom && count == bold.Length))
        {
            return;
        }
        (bold, boldFrom) = (new uint[count], first);
        fixed (uint* days = bold)
        {
            DaysAsked asked = new() { Told = new Notice { From = Window.Handle, Id = Window.Id, What = AsksDays }, Count = count, Days = days };
            Write(MonthOf(first), asked.Start);
            Desk.Tell(Window, Wm.Notify, Window.Id, (nint)(&asked));
        }
    }

    private nint SetBold(int count, uint* days)
    {
        if (count != InSight.Count)
        {
            return 0;
        }
        (bold, boldFrom) = (new Span<uint>(days, count).ToArray(), InSight.First);
        Repaint();
        return 1;
    }

    private bool IsBold(DateTime day) => NumberOf(day) - boldFrom is >= 0 and int month && month < bold.Length && (bold[month] & (1u << (day.Day - 1))) != 0;

    private void WriteDay(DeviceContext context, DateTime day, Rect area, uint format, SKColor color)
    {
        SKColor before = context.State.TextColor;
        context.State.TextColor = color;
        new Lines(IsBold(day) ? Bold : Face, day.Day.ToString(System.Globalization.CultureInfo.CurrentCulture), area, format).Draw(context);
        context.State.TextColor = before;
    }
}
