using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>CHOOSEFONTW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct FontAsked
{
    public const uint HasHelp = 0x4, HasHook = 0x8, BeginsWith = 0x40, UsesStyle = 0x80, HasEffects = 0x100, HasApply = 0x200, NoSigns = 0x400, HasLimits = 0x2000, EvenlySpaced = 0x4000, MustExist = 0x10000, NoFace = 0x80000,
        NoStyle = 0x100000, NoSize = 0x200000, OneScript = 0x400000, NoScripts = 0x800000;

    public uint Size;
    public nint Owner, Context;
    public FontDescribed* Font;
    public int Points;
    public uint Flags, Color;
    public nint Data, Hook;
    public char* Template;
    public nint Instance;
    public char* Style;
    public ushort Type, Padding;
    public int Least, Most;
}

/// <summary>The dialog for a font: its families, styles and sizes, what is done to its letters besides, and a few of them as they come out. A size is a whole
/// number of points, as in Windows' own, and what the program hears and is given is as there; the parts have Windows' numbers.</summary>
internal sealed unsafe class FontChooser : SystemDialog
{
    private const int Applies = 0x402, StrikeOut = 0x410, Underline = 0x411, EffectsGroup = 0x430, SampleGroup = 0x431, NameLabel = 0x440, StyleLabel = 0x441, SizeLabel = 0x442, ColorLabel = 0x443, SamplePlace = 0x444, SampleShown = 0x445,
        ScriptLabel = 0x446, Names = 0x470, Styles = 0x471, Sizes = 0x472, Colors = 0x473, Scripts = 0x474;

    /// <summary>What a hook or its program asks of the dialog while it is up (WM_CHOOSEFONT_).</summary>
    private const uint GetFontNow = 0x401, SetFontNow = 0x465, SetFlagsNow = 0x466;

    private const int BoldWeight = 700, PlainWeight = 400, UsualPoints = 10, DotsAnInch = 96, PointsAnInch = 72;

    private static readonly (string Words, int Weight, bool IsItalic)[] Looks = [(BoxWords.Regular, PlainWeight, false), (BoxWords.Italic, PlainWeight, true), (BoxWords.Bold, BoldWeight, false), (BoxWords.BoldItalic, BoldWeight, true)];

    private static readonly int[] Offered = [8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    private static readonly (string Words, uint Color)[] Inks =
    [
        (BoxWords.ColorBlack, 0x000000), (BoxWords.ColorMaroon, 0x000080), (BoxWords.ColorGreen, 0x008000), (BoxWords.ColorOlive, 0x008080), (BoxWords.ColorNavy, 0x800000), (BoxWords.ColorPurple, 0x800080), (BoxWords.ColorTeal, 0x808000),
        (BoxWords.ColorGray, 0x808080), (BoxWords.ColorSilver, 0xC0C0C0), (BoxWords.ColorRed, 0x0000FF), (BoxWords.ColorLime, 0x00FF00), (BoxWords.ColorYellow, 0x00FFFF), (BoxWords.ColorBlue, 0xFF0000), (BoxWords.ColorFuchsia, 0xFF00FF),
        (BoxWords.ColorAqua, 0xFFFF00), (BoxWords.ColorWhite, 0xFFFFFF),
    ];

    private readonly FontAsked* asked;
    private readonly FontDescribed begun;

    /// <summary>The family that counts, whatever is typed that names none; empty for none yet.</summary>
    private string family = string.Empty;
    private IReadOnlyList<FontScript> scripts = [];
    private bool isWriting;

    private FontChooser(Window window, Window? owner, FontAsked* asked) : base(window, owner, (nint)asked, Has(asked, FontAsked.HasHook) ? asked->Hook : 0)
    {
        this.asked = asked;
        begun = Has(asked, FontAsked.BeginsWith) ? *asked->Font : default;
    }

    private static bool Has(FontAsked* asked, uint flag) => (asked->Flags & flag) != 0;

    /// <summary>Asks for a font; what is chosen is written where the program asked from.</summary>
    public static bool Ask(FontAsked* asked)
    {
        Window? owner = Desk.Of(asked->Owner);
        FontChooser chooser = new(Frame(owner, BoxWords.Of(BoxWords.Font)), owner, asked);
        chooser.Lay();
        chooser.Begin();
        return chooser.Run(chooser.Item(Names)!);
    }

    private void Lay()
    {
        const int LabelHeight = 17, NameWide = 190, StyleWide = 130, SizeWide = 62, ListsHigh = 152, GroupHigh = 134, SampleHigh = 80, Inset = 12, CheckHigh = 17, Dropped = 220, ToNext = 12, BesideMark = 20;
        const uint Scrolls = Style.VerticalScroll, AutoScroll = 0x40, Simple = ComboStyle.Simple | AutoScroll | Scrolls;
        bool hasEffects = Has(asked, FontAsked.HasEffects);
        string ok = BoxWords.Of(BoxWords.Ok), cancel = BoxWords.Of(BoxWords.Cancel), help = BoxWords.Of(BoxWords.Help), apply = BoxWords.Of(BoxWords.Apply), strike = BoxWords.Of(BoxWords.StrikeOut), under = BoxWords.Of(BoxWords.Underline);
        int button = WidthOf(ok, cancel, help, apply), names = Math.Max(NameWide, Math.Max(Wide(strike), Wide(under)) + BesideMark + (2 * Inset)), styles = Math.Max(StyleWide, Wide(BoxWords.Of(BoxWords.BoldItalic)) + (2 * Inset)), sizes = Math.Max(SizeWide, Wide(BoxWords.Of(BoxWords.FontSize)) + 2);
        int x = Margin, stylesAt = x + names + ToNext, sizesAt = stylesAt + styles + ToNext, end = Math.Max(sizesAt + sizes, x + (4 * (button + Between)) - Between), y = Margin;
        sizes = end - sizesAt;

        Label(BoxWords.Of(BoxWords.FontName), new Rect(x, y, x + names, y + LabelHeight), NameLabel);
        List(Names, Simple, new Rect(x, y + LabelHeight, x + names, y + LabelHeight + ListsHigh));
        Label(BoxWords.Of(BoxWords.FontStyle), new Rect(stylesAt, y, stylesAt + styles, y + LabelHeight), StyleLabel);
        List(Styles, Simple, new Rect(stylesAt, y + LabelHeight, stylesAt + styles, y + LabelHeight + ListsHigh));
        Label(BoxWords.Of(BoxWords.FontSize), new Rect(sizesAt, y, end, y + LabelHeight), SizeLabel);
        List(Sizes, Simple, new Rect(sizesAt, y + LabelHeight, end, y + LabelHeight + ListsHigh));
        y += LabelHeight + ListsHigh + Margin;

        Part("Button", BoxWords.Of(BoxWords.Effects), ButtonStyle.Group | Group, EffectsGroup, new Rect(x, y, x + names, y + GroupHigh));
        int at = y + LabelHeight + 5, inside = x + Inset, insideEnd = x + names - Inset;
        Button(strike, StrikeOut, new Rect(inside, at, insideEnd, at + CheckHigh), ButtonStyle.AutoCheckBox | Group);
        at += CheckHigh + 7;
        Button(under, Underline, new Rect(inside, at, insideEnd, at + CheckHigh), ButtonStyle.AutoCheckBox);
        at += CheckHigh + 8;
        Label(BoxWords.Of(BoxWords.FontColor), new Rect(inside, at, insideEnd, at + LabelHeight), ColorLabel);
        List(Colors, ComboStyle.DropDownList | ComboStyle.OwnerDrawn | ComboStyle.HasStrings | Scrolls, new Rect(inside, at + LabelHeight, insideEnd, at + LabelHeight + Dropped));

        Part("Button", BoxWords.Of(BoxWords.Sample), ButtonStyle.Group | Group, SampleGroup, new Rect(stylesAt, y, end, y + SampleHigh));
        Rect sample = new(stylesAt + 4, y + LabelHeight, end - 4, y + SampleHigh - 5);
        WindowKeeper.Show(Label(string.Empty, sample, SamplePlace), false);
        Window shown = Label(string.Empty, sample, SampleShown);
        shown.State = new FontSample(shown);
        Label(BoxWords.Of(BoxWords.Script), new Rect(stylesAt, y + SampleHigh + 8, end, y + SampleHigh + 8 + LabelHeight), ScriptLabel);
        List(Scripts, ComboStyle.DropDownList | Scrolls, new Rect(stylesAt, y + SampleHigh + 8 + LabelHeight, end, y + SampleHigh + LabelHeight + Dropped));
        y += GroupHigh + Margin;

        int okAt = end - (2 * button) - Between;
        Button(ok, Ok, new Rect(okAt, y, okAt + button, y + ButtonHeight), ButtonStyle.DefaultPush | Group);
        Button(cancel, Cancel, new Rect(end - button, y, end, y + ButtonHeight));
        Button(apply, Applies, new Rect(okAt - Between - button, y, okAt - Between, y + ButtonHeight));
        Button(help, HelpAsked, new Rect(x, y, x + button, y + ButtonHeight));
        foreach ((int id, bool isThere) in new[] { (Applies, Has(asked, FontAsked.HasApply)), (HelpAsked, Has(asked, FontAsked.HasHelp)), (EffectsGroup, hasEffects), (StrikeOut, hasEffects), (Underline, hasEffects), (ColorLabel, hasEffects), (Colors, hasEffects) })
        {
            if (!isThere)
            {
                WindowKeeper.Enable(Item(id)!, false);
                WindowKeeper.Show(Item(id)!, false);
            }
        }
        WindowKeeper.Enable(Item(Scripts)!, !Has(asked, FontAsked.NoScripts));
        Fit(end + Margin, y + ButtonHeight + Margin);

        void List(int id, uint style, Rect place) => Part("ComboBox", string.Empty, TabStop | Group | style, id, place);
    }

    private void Begin()
    {
        FontDescribed font = begun;
        byte only = Has(asked, FontAsked.OneScript) ? font.CharSet : FontScripts.Default;
        Fill(Names, Typefaces.Families.Where(name => (!Has(asked, FontAsked.EvenlySpaced) || FontScripts.IsEvenlySpaced(name)) && (!Has(asked, FontAsked.NoSigns) || FontScripts.Of(name)[0].Set != FontScripts.Symbols)
            && (only == FontScripts.Default || FontScripts.Of(name).Any(script => script.Set == only))));
        Fill(Styles, Looks.Select(look => BoxWords.Of(look.Words)));
        Fill(Sizes, Offered.Where(size => !Has(asked, FontAsked.HasLimits) || (size >= asked->Least && size <= asked->Most)).Select(size => size.ToString(CultureInfo.InvariantCulture)));
        Fill(Colors, Inks.Select(ink => BoxWords.Of(ink.Words)));
        for (int i = 0; i < Inks.Length; i++)
        {
            Send(Colors, Cb.SetItemData, i, (nint)Inks[i].Color);
        }
        Send(Colors, Cb.SetCurSel, Array.FindIndex(Inks, ink => ink.Color == asked->Color));
        Send(StrikeOut, Bm.SetCheck, font.StrikeOut != 0 ? 1 : 0);
        Send(Underline, Bm.SetCheck, font.Underline != 0 ? 1 : 0);
        Show(font, named: !Has(asked, FontAsked.NoFace), styled: !Has(asked, FontAsked.NoStyle), sized: !Has(asked, FontAsked.NoSize));
        if (Has(asked, FontAsked.UsesStyle) && asked->Style != null)
        {
            Choose(Styles, new string(asked->Style));
        }
        Told();
    }

    /// <summary>Has the lists show a font: a family that isn't here is left out, and a size of none.</summary>
    private void Show(FontDescribed font, bool named = true, bool styled = true, bool sized = true)
    {
        (string name, int weight, bool isItalic) = (new string(font.Name), font.Weight >= Face.Bold ? BoldWeight : PlainWeight, font.Italic != 0);
        if (named && Choose(Names, name))
        {
            Family(Row(Names, (int)Send(Names, Cb.GetCurSel)), font.CharSet);
        }
        if (styled)
        {
            Choose(Styles, BoxWords.Of(Looks.First(look => look.Weight == weight && look.IsItalic == isItalic).Words));
        }
        int points = !Has(asked, FontAsked.BeginsWith) && font.Height == 0 ? UsualPoints : (int)Math.Round(Math.Abs(font.Height) * (double)PointsAnInch / DotsAnInch, MidpointRounding.AwayFromZero);
        if (sized && points > 0 && !Choose(Sizes, points.ToString(CultureInfo.InvariantCulture)))
        {
            isWriting = true;
            Write(Sizes, points.ToString(CultureInfo.InvariantCulture));
            isWriting = false;
        }
    }

    private void Fill(int id, IEnumerable<string> rows)
    {
        Send(id, Cb.ResetContent);
        foreach (string row in rows)
        {
            fixed (char* text = row)
            {
                Send(id, Cb.AddString, 0, (nint)text);
            }
        }
    }

    /// <summary>Chooses the row of a list that says something, in any case of its letters; false where none does.</summary>
    private bool Choose(int id, string text)
    {
        fixed (char* words = text)
        {
            int at = text.Length == 0 ? -1 : (int)Send(id, Cb.FindStringExact, -1, (nint)words);
            if (at >= 0)
            {
                Send(id, Cb.SetCurSel, at);
            }
            return at >= 0;
        }
    }

    private string Row(int id, int at)
    {
        int length = at < 0 ? 0 : (int)Send(id, Cb.GetTextLen, at);
        if (length <= 0)
        {
            return string.Empty;
        }
        char[] text = new char[length + 1];
        fixed (char* into = text)
        {
            Send(id, Cb.GetText, at, (nint)into);
        }
        return new string(text, 0, length);
    }

    /// <summary>A family is chosen: the kinds of writing are its own, the one there was kept where it has it.</summary>
    private void Family(string name, byte set)
    {
        family = name;
        scripts = FontScripts.Of(name);
        Fill(Scripts, scripts.Select(script => BoxWords.Of(script.Words)));
        Send(Scripts, Cb.SetCurSel, Math.Max(0, scripts.ToList().FindIndex(script => script.Set == set)));
    }

    private FontScript? Script => scripts.ElementAtOrDefault((int)Send(Scripts, Cb.GetCurSel));

    private (string Words, int Weight, bool IsItalic) Look => Looks.FirstOrDefault(look => BoxWords.Of(look.Words).Equals(TextOf(Styles), StringComparison.CurrentCultureIgnoreCase)) is { Words: not null } look ? look : Looks[0];

    /// <summary>The color chosen, as Windows writes one; the program's own while none of the list is.</summary>
    private uint Colored => (int)Send(Colors, Cb.GetCurSel) is >= 0 and int at && Has(asked, FontAsked.HasEffects) ? Inks[at].Color : asked->Color;

    /// <summary>The size typed or chosen; null for one that is no whole number, and the usual one for none.</summary>
    private int? Points => TextOf(Sizes).Trim() is var text && text.Length == 0 ? UsualPoints : int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int points) ? points : null;

    private static int HeightOf(int points) => -(int)Math.Round((points == 0 ? UsualPoints : points) * (double)DotsAnInch / PointsAnInch, MidpointRounding.AwayFromZero);

    /// <summary>The font as it stands now.</summary>
    private FontDescribed Now
    {
        get
        {
            const byte Outlines = 3, WhereStrokes = 2, Draft = 1, Italic = 255;
            (string _, int weight, bool isItalic) = Look;
            FontDescribed font = FontDescribed.Of(family, HeightOf(Points ?? UsualPoints), weight, isItalic);
            (font.Italic, font.CharSet) = (isItalic ? Italic : (byte)0, 0);
            (font.StrikeOut, font.Underline) = ((byte)Send(StrikeOut, Bm.GetCheck), (byte)Send(Underline, Bm.GetCheck));
            if (family.Length > 0)
            {
                (font.OutPrecision, font.ClipPrecision, font.Quality, font.PitchAndFamily) = (Outlines, WhereStrokes, Draft, FontScripts.PitchOf(family));
                font.CharSet = Has(asked, FontAsked.NoScripts) ? FontScripts.Default : Script?.Set ?? 0;
            }
            return font;
        }
    }

    /// <summary>The letters shown, in the font as it stands, and their color.</summary>
    public (FontDescribed Font, string Letters, SKColor Color) Shown => (Now, Script?.Letters ?? string.Empty, Has(asked, FontAsked.HasEffects) && (Colored != 0 || !IsDark) ? Contexts.ColorOf(Colored) : Ink);

    private void Told() => Painter.Invalidate(Item(SampleShown)!);

    protected override void Heard(int id, int what)
    {
        const int Clicked = 0;
        if (isWriting)
        {
            return;
        }
        switch (id, what)
        {
            case (Names, ComboStyle.SelectionChanged):
                Family(Row(Names, (int)Send(Names, Cb.GetCurSel)), Script?.Set ?? 0);
                Told();
                break;
            case (Names, ComboStyle.EditChanged) when Typefaces.Families.FirstOrDefault(name => name.Equals(TextOf(Names), StringComparison.OrdinalIgnoreCase)) is { } typed:
                Family(typed, Script?.Set ?? 0);
                Told();
                break;
            case (Styles or Sizes, ComboStyle.SelectionChanged):
                // Its box says the row chosen only once this is heard.
                isWriting = true;
                Write(id, Row(id, (int)Send(id, Cb.GetCurSel)));
                isWriting = false;
                Told();
                break;
            case (Styles or Sizes, ComboStyle.EditChanged) or (Colors or Scripts, ComboStyle.SelectionChanged) or (StrikeOut or Underline, Clicked):
                Told();
                break;
        }
    }

    protected override bool Agrees()
    {
        const int Tenths = 10;
        const ushort Screen = 0x6000, Outline = 0x4, IsRegular = 0x400, IsBold = 0x100, IsItalicType = 0x200;
        if (Points is not { } points)
        {
            return Refused(BoxWords.Of(BoxWords.SizeIsNoNumber), Sizes);
        }
        if (Has(asked, FontAsked.HasLimits) && (points < asked->Least || points > asked->Most))
        {
            return Refused(BoxWords.Of(BoxWords.SizeBetween).Replace("{least}", asked->Least.ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal).Replace("{most}", asked->Most.ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal), Sizes);
        }
        if (Has(asked, FontAsked.MustExist) && !TextOf(Names).Equals(family, StringComparison.OrdinalIgnoreCase))
        {
            return Refused(BoxWords.Of(BoxWords.NoSuchFont), Names);
        }
        (string words, int weight, bool isItalic) = Look;
        *asked->Font = Now;
        asked->Points = points * Tenths;
        asked->Color = Colored;
        asked->Type = (ushort)((family.Length == 0 ? 0 : KindOf(family)) | (weight >= Face.Bold ? IsBold : 0) | (isItalic ? IsItalicType : 0) | (weight < Face.Bold && !isItalic ? IsRegular : 0));
        if (Has(asked, FontAsked.UsesStyle) && asked->Style != null)
        {
            Strings.Put(BoxWords.Of(words), asked->Style, FontDescribed.NameLength);
        }
        return true;

        static int KindOf(string family) => Screen | (FontScripts.Of(family)[0].Set == FontScripts.Symbols ? 0 : Outline);
    }

    /// <summary>Says why it can't be agreed to, and goes to what is to be put right.</summary>
    private bool Refused(string why, int id)
    {
        const uint Warning = 0x30;
        MessageBox.Ask(Window.Handle, why, Window.Text, Warning);
        DialogKeys.Go(Window, Item(id)!);
        return false;
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case GetFontNow when l != 0:
                *(FontDescribed*)l = Now;
                return 1;
            case SetFontNow when l != 0:
                Show(*(FontDescribed*)l);
                Told();
                return 1;
            case SetFlagsNow when l != 0:
                asked->Flags = ((FontAsked*)l)->Flags;
                return 1;
            case Wm.DrawItem when w == Colors:
                DrawInk(*(DrawingItem*)l);
                return 1;
            default:
                return base.Answer(message, w, l);
        }
    }

    /// <summary>A row of the colors: the color, then its name.</summary>
    private void DrawInk(DrawingItem row)
    {
        const uint Chosen = 0x1;
        const int Inset = 3, SwatchWide = 26;
        if (DeviceContext.Of(row.Context) is not { } context)
        {
            return;
        }
        bool isChosen = (row.State & Chosen) != 0;
        context.Fill(row.Area, isChosen ? SystemColors.Of(SystemColor.Highlight) : IsDark ? new SKColor(0xFF2B2B2B) : SystemColors.Of(SystemColor.Window));
        if ((int)row.Item is < 0 or >= 16)
        {
            return;
        }
        SKColor ink = isChosen ? SystemColors.Of(SystemColor.HighlightText) : Ink;
        Rect swatch = new(row.Area.Left + Inset, row.Area.Top + 2, row.Area.Left + SwatchWide, row.Area.Bottom - 2);
        context.Fill(swatch, ink);
        context.Fill(new Rect(swatch.Left + 1, swatch.Top + 1, swatch.Right - 1, swatch.Bottom - 1), Contexts.ColorOf(Inks[row.Item].Color));
        Write(context, BoxWords.Of(Inks[row.Item].Words), new Rect(swatch.Right + Inset, row.Area.Top, row.Area.Right, row.Area.Bottom), TextFormat.SingleLine | TextFormat.VerticalCenter, ink);
    }
}

/// <summary>A few letters in the font chosen, in the middle of their place and cut to it.</summary>
internal sealed class FontSample(Window window) : SystemControl(window)
{
    protected override bool TakesKeys => false;

    protected override nint? Answer(uint message, nint w, nint l) => message == Wm.GetDialogCode ? DialogCode.Label : null;

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Ground(context, Wm.ColorStatic, SystemColor.ButtonFace));
        if (Window.Parent?.State is not FontChooser chooser)
        {
            return;
        }
        (FontDescribed described, string letters, SKColor color) = chooser.Shown;
        if (letters.Length == 0)
        {
            return;
        }
        GdiFont font = new(described);
        int wide = font.Face.Width(letters, kerned: true), left = Math.Max(0, (Client.Width - wide) / 2), baseline = ((Client.Height - font.Face.Height) / 2) + font.Face.Ascent;
        using SKPaint paint = new() { Color = color, IsAntialias = true };
        context.Draw(canvas =>
        {
            canvas.ClipRect(Client);
            font.Face.Draw(canvas, letters, left, baseline, paint, kerned: true, SKFontEdging.SubpixelAntialias);
            font.Rule(canvas, left, wide, baseline, paint);
        });
    }
}
