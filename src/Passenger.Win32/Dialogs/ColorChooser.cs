using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>CHOOSECOLORW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ColorAsked
{
    public const uint BeginsWith = 0x1, IsWhole = 0x2, StaysSmall = 0x4, HasHelp = 0x8, HasHook = 0x10, AsksForSolid = 0x80;

    public const int CustomColors = 16;

    public uint Size;
    public nint Owner, Instance;
    public uint Color;
    public uint* Custom;
    public uint Flags;
    public nint Data, Hook;
    public char* Template;
}

/// <summary>The dialog for a color: those always there, sixteen of the program's own, and beside them, opened by a button or from the beginning, every color
/// to point at or to type. What a person adds is the program's at once, whether the dialog is agreed to or left, as on Windows; the parts have Windows' numbers.</summary>
internal sealed unsafe class ColorChooser : SystemDialog
{
    private const int Bar = 702, Hue = 703, Saturation = 704, Light = 705, Red = 706, Green = 707, Blue = 708, Mixed = 709, Field = 710, AddsCustom = 712, TakesSolid = 713, Opens = 719, Basic = 720, Own = 721, Labels = 723, OfMixed = 730, OfSolid = 731;

    private const uint DigitsAlone = 0x2000, AtRight = 2, InMiddle = 0x1;

    /// <summary>Windows' own forty-eight, by rows, as red, green and blue.</summary>
    private static readonly uint[] Always = [.. new uint[]
    {
        0xFF8080, 0xFFFF80, 0x80FF80, 0x00FF80, 0x80FFFF, 0x0080FF, 0xFF80C0, 0xFF80FF, 0xFF0000, 0xFFFF00, 0x80FF00, 0x00FF40, 0x00FFFF, 0x0080C0, 0x8080C0, 0xFF00FF,
        0x804040, 0xFF8040, 0x00FF00, 0x008080, 0x004080, 0x8080FF, 0x800040, 0xFF0080, 0x800000, 0xFF8000, 0x008000, 0x008040, 0x0000FF, 0x0000A0, 0x800080, 0x8000FF,
        0x400000, 0x804000, 0x004000, 0x004040, 0x000080, 0x000040, 0x400040, 0x400080, 0x000000, 0x808000, 0x808040, 0x808080, 0x408080, 0xC0C0C0, 0x400040, 0xFFFFFF,
    }.Select(rgb => Contexts.ReferenceOf(new SKColor(0xFF000000 | rgb)))];

    private readonly ColorAsked* asked;
    private readonly uint first;
    private int red, green, blue;

    /// <summary>Which of the program's own the next added takes the place of, counted down each pair of them.</summary>
    private int nextOwn;

    /// <summary>Whether the dialog itself writes what its boxes say, which is nothing typed.</summary>
    private bool isWriting;
    private int narrow, wide, high;

    private ColorChooser(Window window, Window? owner, ColorAsked* asked) : base(window, owner, (nint)asked, (asked->Flags & ColorAsked.HasHook) != 0 ? asked->Hook : 0)
    {
        this.asked = asked;
        first = (asked->Flags & ColorAsked.BeginsWith) != 0 ? asked->Color : 0;
        (red, green, blue) = PartsOf(first);
        Tones = ColorTones.Of(red, green, blue);
    }

    /// <summary>The color as it is now, as Windows writes one.</summary>
    public uint Color => (uint)(red | (green << 8) | (blue << 16));

    public ColorTones Tones { get; private set; }

    private static (int Red, int Green, int Blue) PartsOf(uint color) => ((int)(color & 0xFF), (int)(color >> 8 & 0xFF), (int)(color >> 16 & 0xFF));

    public static SKColor Shown(ColorTones tones) => tones.Mixed() is var (red, green, blue) ? new SKColor((byte)red, (byte)green, (byte)blue) : default;

    /// <summary>Asks for a color; what is chosen is written where the program asked from.</summary>
    public static bool Ask(ColorAsked* asked)
    {
        Window? owner = Desk.Of(asked->Owner);
        ColorChooser chooser = new(Frame(owner, BoxWords.Of(BoxWords.Color)), owner, asked);
        chooser.Lay();
        Window swatches = chooser.Item(Basic)!;
        chooser.Mark();
        return chooser.Run(swatches);
    }

    public IReadOnlyList<uint> ColorsOf(Window swatches) => swatches.Id == Basic ? Always : new ReadOnlySpan<uint>(asked->Custom, ColorAsked.CustomColors).ToArray();

    private void Lay()
    {
        const int LabelHeight = 17, Beside = 16, BarWidth = 16, SampleWidth = 60, RowHigh = 27, NumberWidth = 38, BesideLabel = 6, ToNext = 10, MostDigits = 3;
        const uint Tells = 0x100;
        string ok = BoxWords.Of(BoxWords.Ok), cancel = BoxWords.Of(BoxWords.Cancel), help = BoxWords.Of(BoxWords.Help), opens = BoxWords.Of(BoxWords.DefineColors), adds = BoxWords.Of(BoxWords.AddColor);
        bool hasHelp = (asked->Flags & ColorAsked.HasHelp) != 0;
        (int swatches, int basicHigh) = ColorSwatches.SizeOf(Always.Length);
        int ownHigh = ColorSwatches.SizeOf(ColorAsked.CustomColors).Height, button = WidthOf(hasHelp ? [ok, cancel, help] : [ok, cancel]), buttons = hasHelp ? 3 : 2;
        int left = Math.Max(Math.Max(swatches, WidthOf(opens)), (buttons * (button + Between)) - Between), x = Margin, y = Margin;

        Label(BoxWords.Of(BoxWords.BasicColors), new Rect(x, y, x + left, y + LabelHeight));
        y += LabelHeight + 2;
        Drawn(Basic, new Rect(x, y, x + swatches, y + basicHigh), TabStop | Group, part => new ColorSwatches(part));
        y += basicHigh + Margin;
        Label(BoxWords.Of(BoxWords.CustomColors), new Rect(x, y, x + left, y + LabelHeight));
        y += LabelHeight + 2;
        Drawn(Own, new Rect(x, y, x + swatches, y + ownHigh), TabStop | Group, part => new ColorSwatches(part));
        y += ownHigh + Margin;
        Button(opens, Opens, new Rect(x, y, x + left, y + ButtonHeight), Group);
        int row = y + ButtonHeight + Margin;
        Button(ok, Ok, new Rect(x, row, x + button, row + ButtonHeight), ButtonStyle.DefaultPush | Group);
        Button(cancel, Cancel, new Rect(x + button + Between, row, x + (2 * button) + Between, row + ButtonHeight));
        Window helps = Button(help, HelpAsked, new Rect(x + (2 * (button + Between)), row, x + (3 * button) + (2 * Between), row + ButtonHeight));
        if (!hasHelp)
        {
            WindowKeeper.Enable(helps, false);
            WindowKeeper.Show(helps, false);
        }

        string[] tones = [BoxWords.Of(BoxWords.Hue), BoxWords.Of(BoxWords.Saturation), BoxWords.Of(BoxWords.Light)], mixes = [BoxWords.Of(BoxWords.Red), BoxWords.Of(BoxWords.Green), BoxWords.Of(BoxWords.Blue)];
        int tone = tones.Max(Wide) + 2, mix = mixes.Max(Wide) + 2, at = x + left + Beside;
        int right = Math.Max(SampleWidth + ToNext + tone + BesideLabel + NumberWidth + ToNext + mix + BesideLabel + NumberWidth, WidthOf(adds)), end = at + right;
        int rows = row - Margin - (3 * RowHigh) + (RowHigh - FieldHeight), bottom = rows - Margin;
        Drawn(Field, new Rect(at, Margin, end - BarWidth - ColorBar.ArrowRoom - ToNext, bottom), TabStop | Group, part => new ColorField(part));
        Drawn(Bar, new Rect(end - BarWidth - ColorBar.ArrowRoom, Margin - ColorBar.Half, end, bottom + ColorBar.Half), TabStop | Group, part => new ColorBar(part));
        Drawn(Mixed, new Rect(at, rows, at + SampleWidth, row - Margin - LabelHeight), 0, part => new ColorShown(part));
        Label(BoxWords.Of(BoxWords.Color), new Rect(at, row - Margin - LabelHeight + 2, at + SampleWidth, row - Margin + 2), OfMixed, InMiddle);
        // Windows says there that a color is solid, and has a button with no size that makes it so: every color is, and a hook may look for them.
        WindowKeeper.Show(Label(string.Empty, default, OfSolid), (asked->Flags & ColorAsked.AsksForSolid) == 0);
        Part("Button", string.Empty, 0, TakesSolid, default);
        int toneAt = end - (NumberWidth + BesideLabel + mix) - ToNext - NumberWidth, mixAt = end - NumberWidth;
        for (int i = 0; i < tones.Length; i++)
        {
            int top = rows + (i * RowHigh);
            Number(tones[i], Labels + i, Hue + i, toneAt, tone, top);
            Number(mixes[i], Labels + tones.Length + i, Red + i, mixAt, mix, top);
        }
        Button(adds, AddsCustom, new Rect(at, row, end, row + ButtonHeight), Group);
        (narrow, wide, high) = (x + left + Margin, end + Margin, row + ButtonHeight + Margin);
        Told(except: 0);
        Open((asked->Flags & ColorAsked.IsWhole) != 0);
        if ((asked->Flags & ColorAsked.StaysSmall) != 0)
        {
            WindowKeeper.Enable(Item(Opens)!, false);
        }

        void Drawn(int id, Rect place, uint style, Func<Window, ColorPart> made)
        {
            Window part = Part("Static", string.Empty, style | Tells, id, place);
            part.State = made(part);
        }

        void Number(string text, int label, int id, int numberAt, int labelWide, int top)
        {
            const int Down = 4;
            Label(text, new Rect(numberAt - BesideLabel - labelWide, top + Down, numberAt - BesideLabel, top + FieldHeight), label, AtRight);
            Part("Edit", string.Empty, TabStop | Group | DigitsAlone | EditStyle.AutoScrollAcross, id, new Rect(numberAt, top, numberAt + NumberWidth, top + FieldHeight), ExtendedStyle.ClientEdge);
            Send(id, Em.LimitText, MostDigits);
        }
    }

    /// <summary>Shows the right half, or leaves it out of sight and of reach.</summary>
    private void Open(bool whole)
    {
        foreach (Window part in Window.Children.Where(part => (int)part.Id is (>= Hue and <= Blue) or AddsCustom or TakesSolid or (>= Labels and < OfMixed) or OfSolid))
        {
            WindowKeeper.Enable(part, whole);
        }
        foreach (Window part in Window.Children.Where(part => (int)part.Id is Field or Bar))
        {
            part.Style = whole ? part.Style | TabStop : part.Style & ~TabStop;
        }
        if (whole)
        {
            WindowKeeper.Enable(Item(Opens)!, false);
        }
        Fit(whole ? wide : narrow, high);
    }

    /// <summary>Writes what the color is now where it is said, but for the box a person types in, and has it drawn.</summary>
    private void Told(int except)
    {
        isWriting = true;
        foreach ((int id, int number) in new[] { (Hue, Tones.Hue), (Saturation, Tones.Saturation), (Light, Tones.Light), (Red, red), (Green, green), (Blue, blue) })
        {
            string text = number.ToString(CultureInfo.InvariantCulture);
            if (id != except && TextOf(id) != text)
            {
                Write(id, text);
            }
        }
        isWriting = false;
        foreach (int id in new[] { Field, Bar, Mixed })
        {
            Painter.Invalidate(Item(id)!);
        }
    }

    /// <summary>Marks the swatch of the color there is now, the ones always there first.</summary>
    private void Mark()
    {
        bool isBasic = Swatches(Basic).Mark(Color);
        Swatches(Own).Mark(isBasic ? null : Color);
    }

    private ColorSwatches Swatches(int id) => (ColorSwatches)Item(id)!.State!;

    private void Mix(uint color, int except = 0)
    {
        (red, green, blue) = PartsOf(color);
        Tones = ColorTones.Of(red, green, blue);
        Told(except);
    }

    /// <summary>A swatch was gone to.</summary>
    public void Picked(ColorSwatches from, uint color)
    {
        if (from == Swatches(Own))
        {
            const int Rows = 2;
            nextOwn = (from.At % ColorSwatches.Across * Rows) + (from.At / ColorSwatches.Across);
        }
        Swatches(from == Swatches(Own) ? Basic : Own).Mark(null);
        Mix(color);
    }

    /// <summary>The color's tones were changed by pointing: what red, green and blue it has follows, and its tones stay as they were given.</summary>
    public void Toned(Func<ColorTones, ColorTones> changed) => Tone(changed(Tones), except: 0);

    private void Tone(ColorTones tones, int except)
    {
        Tones = tones;
        (red, green, blue) = tones.Mixed();
        Told(except);
        Swatches(Basic).Mark(null);
        Swatches(Own).Mark(null);
    }

    protected override void Heard(int id, int what)
    {
        const int Clicked = 0;
        if (id is >= Hue and <= Blue && what == EditStyle.Changed && !isWriting)
        {
            Typed(id);
        }
        else if (id == Opens && what == Clicked)
        {
            Open(whole: true);
            DialogKeys.Go(Window, Item(Field)!);
        }
        else if (id == AddsCustom && what == Clicked)
        {
            const int Rows = 2;
            int at = (nextOwn / Rows) + (nextOwn % Rows * ColorSwatches.Across);
            asked->Custom[at] = Color;
            nextOwn = (nextOwn + 1) % ColorAsked.CustomColors;
            Painter.Invalidate(Item(Own)!);
        }
    }

    /// <summary>A number was typed: one past the most becomes that, and none leaves the color as it is.</summary>
    private void Typed(int id)
    {
        string text = TextOf(id);
        if (text.Length == 0)
        {
            return;
        }
        int most = id == Hue ? ColorTones.Steps - 1 : id < Red ? ColorTones.Steps : ColorTones.MostOfOne, number = (int)Math.Min(DialogCalls.NumberIn(text, signed: false).Number, (uint)most);
        string stands = number.ToString(CultureInfo.InvariantCulture);
        bool isAsTyped = text.All(char.IsAsciiDigit) && DialogCalls.NumberIn(text, signed: false).Number == number;
        int except = isAsTyped ? id : 0;
        if (id < Red)
        {
            Tone(id switch { Hue => Tones with { Hue = number }, Saturation => Tones with { Saturation = number }, _ => Tones with { Light = number } }, except);
        }
        else
        {
            Mix(id switch { Red => (Color & 0xFFFF00) | (uint)number, Green => (Color & 0xFF00FF) | ((uint)number << 8), _ => (Color & 0x00FFFF) | ((uint)number << 16) }, except);
            Mark();
        }
        if (!isAsTyped)
        {
            Send(id, Em.SetSel, stands.Length, stands.Length);
        }
    }

    protected override bool Agrees()
    {
        // The byte above its blue stays the program's own while the color does.
        asked->Color = Color == (first & 0xFFFFFF) ? first : Color;
        return Hooked(MessageCalls.NumberOf("commdlg_ColorOK"), 0, (nint)asked) == 0;
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        if (message == MessageCalls.NumberOf("commdlg_SetRGBColor"))
        {
            Mix((uint)l & 0xFFFFFF);
            Mark();
            return 0;
        }
        return base.Answer(message, w, l);
    }
}
