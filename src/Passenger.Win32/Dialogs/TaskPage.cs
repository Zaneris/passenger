namespace Passenger.Win32;

/// <summary>What a program asks a dialog of tasks to be (TASKDIALOGCONFIG), read whole as it is asked, as what it points at may be gone afterwards; and what the program or
/// the person has changed of it since.</summary>
internal sealed unsafe class TaskPage
{
    /// <summary>What it asks for (TDF_).</summary>
    public const uint HasLinks = 0x1, MainIsHandle = 0x2, FootIsHandle = 0x4, MayBeLeft = 0x8, AsLinks = 0x10, AsLinksWithNoSign = 0x20, ExpandsFoot = 0x40, Expanded = 0x80, IsTicked = 0x100, HasBar = 0x200, HasEndlessBar = 0x400,
        Ticks = 0x800, OverItsOwner = 0x1000, FromRight = 0x2000, NoChoice = 0x4000, MayBeSmall = 0x8000, StaysBehind = 0x10000, FitsContent = 0x1000000;

    /// <summary>The buttons every program may have (TDCBF_), in the order they stand, each with the answer it gives and its words.</summary>
    private static readonly (uint Flag, int Id, string Words)[] Common =
    [
        (0x1, 1, BoxWords.Ok), (0x2, 6, BoxWords.Yes), (0x4, 7, BoxWords.No), (0x10000, 3, BoxWords.Abort), (0x10, 4, BoxWords.Retry), (0x8, 2, BoxWords.Cancel), (0x20000, 5, BoxWords.Ignore), (0x40000, 10, BoxWords.TryAgain),
        (0x80000, 11, BoxWords.Continue), (0x20, 8, BoxWords.TaskClose), (0x100000, 9, BoxWords.TaskHelp),
    ];

    /// <summary>A button or a choice by its number.</summary>
    public sealed class Choice(int id, string text, bool isCommon)
    {
        public int Id { get; } = id;
        public string Text { get; } = text;
        public bool IsCommon { get; } = isCommon;
        public bool IsEnabled { get; set; } = true;
        public bool HasShield { get; set; }

        /// <summary>The words of a link, and what stands after its first line, which is its note.</summary>
        public (string Title, string Note) Parts => Text.IndexOf('\n', StringComparison.Ordinal) is >= 0 and int ends ? (Text[..ends], Text[(ends + 1)..]) : (Text, string.Empty);
    }

    private const int Packed = 160, ChoiceSize = 12;

    private readonly nint called, with;

    /// <summary>Reads what is asked; null for what is no such structure.</summary>
    public static TaskPage? Of(byte* asked) => asked != null && *(uint*)asked == Packed ? new TaskPage(asked) : null;

    private TaskPage(byte* asked)
    {
        // Its fields stand one on the other, with nothing between them.
        const int OwnerAt = 4, FlagsAt = 20, ButtonsAt = 24, TitleAt = 28, IconAt = 36, HeadingAt = 44, TextAt = 52, OwnCountAt = 60, OwnAt = 64, DefaultAt = 72, ChoiceCountAt = 76, ChoicesAt = 80, DefaultChoiceAt = 88, TickAt = 92,
            MoreAt = 100, LessWordsAt = 108, MoreWordsAt = 116, FootIconAt = 124, FootAt = 132, CallAt = 140, WithAt = 148, WidthAt = 156;
        (Owner, Flags, Icon, FootIcon) = (*(nint*)(asked + OwnerAt), *(uint*)(asked + FlagsAt), *(nint*)(asked + IconAt), *(nint*)(asked + FootIconAt));
        (Title, Heading, Text, Tick, More, Foot) = (Words(TitleAt), Words(HeadingAt) ?? string.Empty, Words(TextAt) ?? string.Empty, Words(TickAt) ?? string.Empty, Words(MoreAt) ?? string.Empty, Words(FootAt) ?? string.Empty);
        // Where only one is given it stands for both.
        LessWords = Words(LessWordsAt) ?? Words(MoreWordsAt) ?? BoxWords.Of(BoxWords.HideDetails);
        MoreWords = Words(MoreWordsAt) ?? Words(LessWordsAt) ?? BoxWords.Of(BoxWords.SeeDetails);
        (Default, Chosen, Width) = (*(int*)(asked + DefaultAt), *(int*)(asked + DefaultChoiceAt), *(int*)(asked + WidthAt));
        (called, with) = (*(nint*)(asked + CallAt), *(nint*)(asked + WithAt));
        uint common = *(uint*)(asked + ButtonsAt);
        Choice[] own = Read(OwnCountAt, OwnAt);
        Links = Has(AsLinks) || Has(AsLinksWithNoSign) ? own : [];
        Buttons = [.. Links.Length > 0 ? [] : own, .. Common.Where(each => (common & each.Flag) != 0).Select(each => new Choice(each.Id, BoxWords.Of(each.Words), isCommon: true))];
        if (Buttons.Length == 0 && Links.Length == 0)
        {
            Buttons = [new Choice(SystemDialog.Ok, BoxWords.Of(BoxWords.Ok), isCommon: true)];
        }
        Choices = Read(ChoiceCountAt, ChoicesAt);
        Chosen = Has(NoChoice) ? 0 : Choices.Any(each => each.Id == Chosen) ? Chosen : Choices.FirstOrDefault()?.Id ?? 0;
        (IsOpen, HasTick) = (More.Length > 0 && Has(Expanded), Has(IsTicked));

        string? Words(int at) => *(char**)(asked + at) is var words && words == null ? null : new string(words);

        Choice[] Read(int countAt, int at)
        {
            byte* all = *(byte**)(asked + at);
            return all == null ? [] : [.. Enumerable.Range(0, (int)*(uint*)(asked + countAt)).Select(i => (nint)(all + (i * ChoiceSize))).Select(each => new Choice(*(int*)each, new string(*(char**)(each + sizeof(int))), isCommon: false))];
        }
    }

    public nint Owner { get; }
    public uint Flags { get; }
    public string? Title { get; }
    public nint Icon { get; set; }
    public nint FootIcon { get; set; }
    public string Heading { get; set; }
    public string Text { get; set; }
    public string More { get; set; }
    public string Foot { get; set; }
    public string Tick { get; }
    public string MoreWords { get; }
    public string LessWords { get; }
    public Choice[] Buttons { get; }
    public Choice[] Links { get; }
    public Choice[] Choices { get; }
    public int Default { get; }
    public int Chosen { get; set; }

    /// <summary>How wide it is asked to be, in quarters of a letter's width; 0 for as it needs.</summary>
    public int Width { get; }

    public bool IsOpen { get; set; }
    public bool HasTick { get; set; }

    public bool Has(uint flag) => (Flags & flag) != 0;

    /// <summary>Tells the program of something (TDN_); what it answers, 0 for go on.</summary>
    public nint Tell(nint dialog, int what, nint w = 0, nint l = 0) => called == 0 ? 0 : Desk.Call(called, dialog, (uint)what, w, l, with);

    /// <summary>The bar of color an icon gives the heading, and the ink on it (TD_SHIELD_BLUE_ICON and on); null for one with none.</summary>
    public (uint From, uint To, uint Ink)? Bar => Has(MainIsHandle) ? null : (ushort)Icon switch
    {
        0xFFFB => (0xFF045082, 0xFF1C7885, 0xFFFFFFFF), 0xFFFA => (0xFFF2B100, 0xFFFECD48, 0xFF000000), 0xFFF9 => (0xFFAC0100, 0xFFE30100, 0xFFFFFFFF), 0xFFF8 => (0xFF157615, 0xFF39963F, 0xFFFFFFFF), 0xFFF7 => (0xFF9D8F85, 0xFFA49890, 0xFFFFFFFF),
        _ => null,
    };

    public GdiIcon? MainPicture => PictureOf(Icon, Has(MainIsHandle));

    public GdiIcon? FootPicture => PictureOf(FootIcon, Has(FootIsHandle));

    private static GdiIcon? PictureOf(nint icon, bool isHandle) => icon == 0 ? null : isHandle ? Handles.Of<GdiIcon>(icon) : (ushort)icon switch
    {
        0xFFFF => IconCalls.OfSystem(IconCalls.WarningName), 0xFFFE => IconCalls.OfSystem(IconCalls.ErrorName), 0xFFFD => IconCalls.OfSystem(IconCalls.InformationName),
        0xFFFA => IconCalls.OfSystem(IconCalls.CareName), 0xFFF9 => IconCalls.OfSystem(IconCalls.RefusedName), 0xFFF8 => IconCalls.OfSystem(IconCalls.WellName),
        0xFFFC or 0xFFFB or 0xFFF7 => IconCalls.OfSystem(IconCalls.ShieldName), _ => IconCalls.OfSystem(icon),
    };
}
