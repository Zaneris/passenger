using System.Globalization;
using System.Resources;
using Passenger.Core;

namespace Passenger.Win32;

/// <summary>What a message box's buttons say, its title where a program gives none, and what the system itself asks in one (BoxWords.resx, by their keys), in the language
/// of the person's system, whatever the program speaks: on Windows they are the system's own words. English where none of the
/// languages the person asks for is here, as in an app that takes only some along.</summary>
internal static class BoxWords
{
    public const string Ok = nameof(Ok), Cancel = nameof(Cancel), Abort = nameof(Abort), Retry = nameof(Retry), Ignore = nameof(Ignore), Yes = nameof(Yes), No = nameof(No), TryAgain = nameof(TryAgain),
        Continue = nameof(Continue), Help = nameof(Help), Error = nameof(Error);

    /// <summary>What copying, moving and deleting files asks and says, and its titles.</summary>
    public const string Copy = nameof(Copy), Move = nameof(Move), Delete = nameof(Delete), Replace = nameof(Replace), ReplaceOrKeep = nameof(ReplaceOrKeep), SecondOfAName = nameof(SecondOfAName), ReplaceMany = nameof(ReplaceMany), DeleteForGood = nameof(DeleteForGood),
        DeleteManyForGood = nameof(DeleteManyForGood), CopyFailed = nameof(CopyFailed), MoveFailed = nameof(MoveFailed), DeleteFailed = nameof(DeleteFailed), TrashFailed = nameof(TrashFailed);

    /// <summary>What the dialog for a color says.</summary>
    public const string Color = nameof(Color), BasicColors = nameof(BasicColors), CustomColors = nameof(CustomColors), DefineColors = nameof(DefineColors), AddColor = nameof(AddColor), Hue = nameof(Hue), Saturation = nameof(Saturation), Light = nameof(Light), Red = nameof(Red), Green = nameof(Green), Blue = nameof(Blue);

    /// <summary>What the dialog for a font says, its styles, its colors and its scripts.</summary>
    public const string Font = nameof(Font), FontName = nameof(FontName), FontStyle = nameof(FontStyle), FontSize = nameof(FontSize), Effects = nameof(Effects), StrikeOut = nameof(StrikeOut), Underline = nameof(Underline), FontColor = nameof(FontColor), Sample = nameof(Sample), Script = nameof(Script), Apply = nameof(Apply), Regular = nameof(Regular), Bold = nameof(Bold), Italic = nameof(Italic), BoldItalic = nameof(BoldItalic),
        ColorBlack = nameof(ColorBlack), ColorMaroon = nameof(ColorMaroon), ColorGreen = nameof(ColorGreen), ColorOlive = nameof(ColorOlive), ColorNavy = nameof(ColorNavy), ColorPurple = nameof(ColorPurple), ColorTeal = nameof(ColorTeal), ColorGray = nameof(ColorGray), ColorSilver = nameof(ColorSilver), ColorRed = nameof(ColorRed), ColorLime = nameof(ColorLime), ColorYellow = nameof(ColorYellow), ColorBlue = nameof(ColorBlue), ColorFuchsia = nameof(ColorFuchsia), ColorAqua = nameof(ColorAqua), ColorWhite = nameof(ColorWhite),
        ScriptWestern = nameof(ScriptWestern), ScriptCentral = nameof(ScriptCentral), ScriptBaltic = nameof(ScriptBaltic), ScriptTurkish = nameof(ScriptTurkish), ScriptVietnamese = nameof(ScriptVietnamese), ScriptCyrillic = nameof(ScriptCyrillic), ScriptGreek = nameof(ScriptGreek), ScriptHebrew = nameof(ScriptHebrew), ScriptArabic = nameof(ScriptArabic), ScriptThai = nameof(ScriptThai), ScriptJapanese = nameof(ScriptJapanese), ScriptSimplified = nameof(ScriptSimplified), ScriptTraditional = nameof(ScriptTraditional), ScriptKorean = nameof(ScriptKorean), ScriptSymbols = nameof(ScriptSymbols), SizeIsNoNumber = nameof(SizeIsNoNumber), SizeBetween = nameof(SizeBetween), NoSuchFont = nameof(NoSuchFont);
    /// <summary>What stands in the place of a web page the system can't show, over what a page says by itself, and what a browser says of how far it is.</summary>
    public const string NoWebView = nameof(NoWebView), NoActiveX = nameof(NoActiveX), SaidByPage = nameof(SaidByPage), PageAwaited = nameof(PageAwaited), PageThere = nameof(PageThere), PageKind = nameof(PageKind);

    /// <summary>What printing says, and the dialog for it.</summary>
    public const string PrintToPdf = nameof(PrintToPdf), NotPrinted = nameof(NotPrinted), Envelope = nameof(Envelope), Print = nameof(Print), PrinterName = nameof(PrinterName), PrintRange = nameof(PrintRange), AllPages = nameof(AllPages), ChosenPages = nameof(ChosenPages), FromPage = nameof(FromPage), ToPage = nameof(ToPage), Selection = nameof(Selection), CurrentPage = nameof(CurrentPage), Copies = nameof(Copies), CopyCount = nameof(CopyCount), Collate = nameof(Collate), BothSides = nameof(BothSides), IntoFile = nameof(IntoFile), PagesBetween = nameof(PagesBetween), CopiesBetween = nameof(CopiesBetween);

    /// <summary>What the dialog for a page's paper and margins says.</summary>
    public const string PageSetup = nameof(PageSetup), PaperGroup = nameof(PaperGroup), PaperSize = nameof(PaperSize), Orientation = nameof(Orientation), Upright = nameof(Upright), Sideways = nameof(Sideways), MarginsMillimeters = nameof(MarginsMillimeters), MarginsInches = nameof(MarginsInches), MarginLeft = nameof(MarginLeft), MarginTop = nameof(MarginTop), MarginRight = nameof(MarginRight), MarginBottom = nameof(MarginBottom), ChoosePrinter = nameof(ChoosePrinter), MarginsTooWide = nameof(MarginsTooWide), MarginIsNoNumber = nameof(MarginIsNoNumber);

    /// <summary>What a window's own menu says.</summary>
    public const string MenuRestore = nameof(MenuRestore), MenuMove = nameof(MenuMove), MenuSize = nameof(MenuSize), MenuMinimize = nameof(MenuMinimize), MenuMaximize = nameof(MenuMaximize), MenuClose = nameof(MenuClose), MenuNext = nameof(MenuNext);

    /// <summary>What the menu of a scroll bar says.</summary>
    public const string ScrollHere = nameof(ScrollHere), ScrollTop = nameof(ScrollTop), ScrollBottom = nameof(ScrollBottom), ScrollLeftEdge = nameof(ScrollLeftEdge), ScrollRightEdge = nameof(ScrollRightEdge), ScrollPageUp = nameof(ScrollPageUp), ScrollPageDown = nameof(ScrollPageDown),
        ScrollPageLeft = nameof(ScrollPageLeft), ScrollPageRight = nameof(ScrollPageRight), ScrollUp = nameof(ScrollUp), ScrollDown = nameof(ScrollDown), ScrollLeft = nameof(ScrollLeft), ScrollRight = nameof(ScrollRight);

    /// <summary>What a calendar says of today under its days.</summary>
    public const string TodayIs = nameof(TodayIs);

    /// <summary>What the menu of a text box says.</summary>
    public const string TextUndo = nameof(TextUndo), TextCut = nameof(TextCut), TextCopy = nameof(TextCopy), TextPaste = nameof(TextPaste), TextDelete = nameof(TextDelete), TextSelectAll = nameof(TextSelectAll);

    /// <summary>What a dialog of tasks says beside its other buttons.</summary>
    public const string TaskClose = nameof(TaskClose), TaskHelp = nameof(TaskHelp), SeeDetails = nameof(SeeDetails), HideDetails = nameof(HideDetails);

    /// <summary>What a Mac's menu of the app says of it.</summary>
    public const string MenuAbout = nameof(MenuAbout), MenuHide = nameof(MenuHide), MenuHideOthers = nameof(MenuHideOthers), MenuShowAll = nameof(MenuShowAll), MenuQuit = nameof(MenuQuit);

    private static readonly ResourceManager Held = new("Passenger.Win32.Controls.BoxWords", typeof(BoxWords).Assembly);
    private static readonly Lazy<CultureInfo> Language = new(() => Of(SystemLanguages.Read()));

    public static string Of(string key) => Of(key, Language.Value);

    /// <summary>Words with a file's name in them, or with how many there are.</summary>
    public static string With(string key, string name) => Of(key).Replace("{name}", name, StringComparison.Ordinal);

    public static string With(string key, int count) => Of(key).Replace("{count}", count.ToString(Language.Value), StringComparison.Ordinal);

    internal static string Of(string key, CultureInfo language) => Held.GetString(key, language) ?? key;

    /// <summary>The first of the languages asked for that there are words of, or English, whose words are the assembly's own.</summary>
    internal static CultureInfo Of(IEnumerable<string> tags)
    {
        foreach (string tag in tags)
        {
            try
            {
                for (CultureInfo culture = CultureInfo.GetCultureInfo(tag); culture.Name.Length > 0; culture = culture.Parent)
                {
                    if (culture.Name == "en" || Held.GetResourceSet(culture, createIfNotExists: true, tryParents: false) is not null)
                    {
                        return culture;
                    }
                }
            }
            catch (CultureNotFoundException)
            {
                // An app that takes no cultures along knows none by name: the next, and English at last.
            }
        }
        return CultureInfo.InvariantCulture;
    }
}
