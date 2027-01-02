using System.Globalization;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A date's or a time's box: its value in the form its style or its holder asks, its check box, and its arrow or its
/// two.</summary>
internal sealed unsafe partial class DateBox(Window window) : SystemControl(window)
{
    /// <summary>Its styles (DTS_).</summary>
    private const uint Spins = 0x1, ShowsNone = 0x2, LongDate = 0x4, TimeOfDay = 0x8, FormMask = 0xC;

    private const uint Edging = 0xFF8D8D8D, KeysEdging = 0xFF0078D4, OffEdging = 0xFFC8C8C8, OffGround = 0xFFFEFEFE, Arrows = 0xFF606060;

    private const int Pad = 2, CheckSize = 13, CheckLeft = 5, CheckRoom = 15, CalendarRoom = 33, ArrowRoom = 17, SpinWidth = 17;

    /// <summary>DTM_GETSYSTEMTIME's and DTM_SETSYSTEMTIME's word of a date, and of none (GDT_).</summary>
    private const int HasDate = 0, None = 1;

    private DateTime value = DateTime.Now;
    private bool isSet = true;
    private string? form;

    private DateTimeFormatInfo Names => CultureDates.For(value, CultureInfo.CurrentCulture).DateTimeFormat;

    /// <summary>Its form, a narrow space a culture puts in it an ordinary one, as Windows has it.</summary>
    private string Pattern => (form ?? ((Window.Style & FormMask) switch { TimeOfDay => Names.LongTimePattern, LongDate => Names.LongDatePattern, _ => Names.ShortDatePattern })).Replace('\u202F', ' ');

    /// <summary>What it says, which is its window's text to its program.</summary>
    private string Text => string.Concat(Fields().Select(part => part.Text));

    private static string In(string form, DateTime time) => time.ToString(form.Length == 1 ? "%" + form : form, CultureDates.For(time, CultureInfo.CurrentCulture));

    /// <summary>Its value's parts, each as wide as the widest of its kind, so one typed over another moves nothing; and whether a
    /// part is a value's or what stands between them.</summary>
    private List<(string Text, int Width, uint Stands, string? Form)> Fields()
    {
        List<(string, int, uint, string?)> fields = [];
        string pattern = Pattern;
        for (int i = 0; i < pattern.Length;)
        {
            char mark = pattern[i];
            int end = i + 1;
            if (mark is '\'' or '"')
            {
                // Two of its marks in quoted words are one that is said, as in o'clock.
                string words = string.Empty;
                for (; end < pattern.Length && (pattern[end] != mark || (end + 1 < pattern.Length && pattern[end + 1] == mark)); end++)
                {
                    end += pattern[end] == mark ? 1 : 0;
                    words += pattern[end];
                }
                end = Math.Min(end + 1, pattern.Length);
                Add(words, null);
            }
            else
            {
                while (end < pattern.Length && pattern[end] == mark && char.IsAsciiLetter(mark))
                {
                    end++;
                }
                string form = pattern[i..end];
                Add(char.IsAsciiLetter(mark) ? In(form, value) : form, char.IsAsciiLetter(mark) ? form : null);
            }
            i = end;
        }
        return fields;

        // A number stands at its field's end, a name in its middle.
        void Add(string text, string? form) => fields.Add((text, form is null ? Wide(text) : Widest(form).Append(text).Max(Wide), form?.Length <= 2 && form[0] != 't' ? TextFormat.Right : form is { Length: > 2 } ? TextFormat.Center : 0, form));

        int Wide(string text) => Face.Width(text, kerned: true);
    }

    /// <summary>The values a part may have that are the widest: each day's or month's name, else the widest digits.</summary>
    private IEnumerable<string> Widest(string form) => form switch
    {
        "dddd" or "ddd" => Enumerable.Range(0, 7).Select(day => In(form, new DateTime(2024, 1, 1 + day))), "MMMM" or "MMM" => Enumerable.Range(1, 12).Select(month => In(form, new DateTime(2024, month, 1))),
        "t" or "tt" => [Names.AMDesignator, Names.PMDesignator], _ => [new string('0', form.Length == 1 ? 2 : form.Length)],
    };

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Common.DateGetTime:
                if (Window.Has(ShowsNone) && !isSet)
                {
                    return None;
                }
                MonthView.Write(value, (ushort*)l);
                return HasDate;
            case Common.DateSetTime:
                isSet = w != None;
                value = isSet ? MonthView.Read((ushort*)l) : value;
                Repaint();
                return 1;
            case Common.DateSetFormat:
                form = l == 0 || *(char*)l == 0 ? null : new string((char*)l);
                Repaint();
                return 1;
            case Common.DateSetRange:
                const int HasLeast = 1, HasMost = 2, Fields = 8;
                (least, most) = ((w & HasLeast) != 0 ? MonthView.Read((ushort*)l) : DateTime.MinValue, (w & HasMost) != 0 ? MonthView.Read((ushort*)l + Fields) : DateTime.MaxValue);
                return 1;
            case Common.DateSetMonthColor or Common.DateSetMonthFont:
                return 1;
            case Common.DateGetMonth:
                return month?.Window.Handle ?? 0;
            case Common.DateCloseMonth:
                drop?.Close();
                return 0;
            case Wm.GetText:
                return Strings.Put(Text, (char*)l, (int)w);
            case Wm.GetTextLength:
                return Text.Length;
            case Wm.SetText:
                // Its words are its date's alone.
                return -1;
            case Wm.NcCalcSize or Wm.NcPaint:
                // It draws its own edge, whatever its style asks.
                return 0;
            default:
                return Used(message, w, l);
        }
    }

    protected override void Draw(DeviceContext context)
    {
        (uint ground, uint edging) = Window.IsEnabled ? ((uint)SystemColors.Of(SystemColor.Window), HasKeys ? KeysEdging : Edging) : (OffGround, OffEdging);
        GdiBrush behind = Ground(context, Wm.ColorStatic, SystemColor.ButtonFace);
        context.Fill(Client, behind);
        context.Draw(canvas => Shapes.Rounded(canvas, Client, 1.5f, ground, edging, edging));
        int left = Pad;
        if (Window.Has(ShowsNone))
        {
            const int CheckPart = 3, Checked = 5, Unchecked = 1;
            int y = (Client.Height - CheckSize) / 2;
            context.Draw(canvas => PartDrawing.Draw(canvas, "BUTTON", CheckPart, isSet ? Checked : Unchecked, SKRect.Create(CheckLeft, y, CheckSize, CheckSize), Window.HasDarkTheme));
            left += CheckRoom + CheckLeft;
        }
        int right = DrawEnd(context);
        bool lit = Window.IsEnabled && isSet;
        context.ClipTo(new Rect(left, 0, right, Client.Height));
        foreach ((int index, (string text, int width, uint stands, _)) in Fields().Index())
        {
            bool isAt = lit && index == part && HasKeys;
            if (isAt)
            {
                context.Fill(new Rect(left, (Client.Height - Face.Height) / 2, left + width, (Client.Height + Face.Height) / 2), SystemColors.Of(SystemColor.Highlight));
            }
            Write(context, isAt && typed.Length > 0 ? typed : text, new Rect(left, 0, left + width, Client.Height), TextFormat.SingleLine | TextFormat.VerticalCenter | stands | TextFormat.NoPrefix | TextFormat.NoClip,
                SystemColors.Of(isAt ? SystemColor.HighlightText : lit ? SystemColor.WindowText : SystemColor.GrayText));
            left += width;
        }
    }

    /// <summary>How much of its end opens its calendar.</summary>
    private int EndRoom => Pad + (Window.Has(ShowsNone) ? CheckRoom + CheckLeft : 0) + Fields().Sum(part => part.Width) + CalendarRoom > Client.Width ? ArrowRoom : CalendarRoom;

    /// <summary>Its arrow, or its calendar's picture with one where there is room for it beside its words, or its two; where they begin.</summary>
    private int DrawEnd(DeviceContext context)
    {
        uint color = Window.IsEnabled ? Arrows : 0xFFBFBFBF;
        if (Window.Has(Spins))
        {
            int x = Client.Width - SpinWidth - 2;
            return x;
        }
        if (EndRoom == ArrowRoom)
        {
            context.Draw(canvas => Shapes.Chevron(canvas, new SKRect(0, 0, Client.Width - 1, Client.Height), color, 1.1f));
            return Client.Width - ArrowRoom;
        }
        context.Draw(canvas => DrawCalendar(canvas, Client.Width - CalendarRoom + 6, ((Client.Height - CheckSize) / 2)));
        return Client.Width - CalendarRoom;
    }

    private static void DrawCalendar(SKCanvas canvas, int x, int y)
    {
        const uint Paper = 0xFFF3F5FA, PaperEdge = 0xFF776B68, Lines = 0xFFBBBEC3, Blue = 0xFF4D6185, Shade = 0xFFE4E4E4;
        const int Wide = 11, High = 12, Days = 7, Weeks = 5, Apart = 2, ArrowAt = 13, ArrowDown = 4, ArrowWide = 7;
        Shapes.Box(canvas, SKRect.Create(x + 1, y + High, Wide, 1), Shade);
        Shapes.Box(canvas, SKRect.Create(x, y, Wide, High), Paper, PaperEdge);
        for (int i = 0; i < Weeks; i++)
        {
            Shapes.Box(canvas, SKRect.Create(x + Apart, y + 1 + (i * Apart), Days, 1), Lines);
        }
        for (int i = 0; i < Days / 2; i++)
        {
            Shapes.Box(canvas, SKRect.Create(x + Apart + 1 + (i * Apart), y + Apart + 1, 1, Weeks), Lines);
        }
        for (int i = 0; i * 2 < ArrowWide; i++)
        {
            Shapes.Box(canvas, SKRect.Create(x + ArrowAt + i, y + ArrowDown + i, ArrowWide - (2 * i), 1), Blue);
        }
    }
}
