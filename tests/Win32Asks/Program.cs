using System.Globalization;

namespace Win32Asks;

/// <summary>Asks one area's questions and writes what it was told to a file: Win32Asks AREA FILE, or every area into a folder,
/// each in AREA.txt; or "pictures FOLDER [PREFIX]", "faces FILE" and "address FILE WHICH".</summary>
internal static class Program
{
    private static readonly Dictionary<string, Action> Areas = new(StringComparer.Ordinal)
    {
        ["windows"] = Windows.Ask,
        ["mdi"] = Mdi.Ask,
        ["mdi-forms"] = MdiForms.Ask,
        ["mdi-stands"] = MdiForms.AskStands,
        ["mdi-borders"] = MdiForms.AskBorders,
        ["mdi-hands"] = MdiForms.AskHands,
        ["mdi-menus"] = MdiMenus.Ask,
        ["fronts"] = Fronts.Ask,
        ["stacked"] = Stacked.Ask,
        ["through"] = Through.Ask,
        ["bare"] = Bare.Ask,
        ["clicks"] = Clicks.Ask,
        ["boxes"] = Boxes.Ask,
        ["controls"] = Controls.Ask,
        ["theme"] = Theme.Ask,
        ["drawing"] = Drawing.Ask,
        ["breaks"] = Breaks.Ask,
        ["fitted"] = Fitted.Ask,
        ["tabs"] = Tabs.Ask,
        ["tab-states"] = TabStates.Ask,
        ["getters"] = Getters.Ask,
        ["families"] = Families.Ask,
        ["calendar-steps"] = Dates.AskStepping,
        ["metrics"] = Metrics.Ask,
        ["dark"] = Boxes.AskDark,
        ["bars"] = Bars.Ask,
        ["typing"] = Typing.Ask,
        ["steps"] = Stepping.Ask,
        ["dates"] = Dates.Ask,
        ["datewords"] = Dates.Words,
        ["paging"] = Dates.AskPaging,
        ["from-right"] = FromRight.Ask,
        ["tasks"] = Tasks.Ask,
        ["emptied"] = Emptied.Ask,
        ["stills"] = Stills.Ask,
        ["tracks"] = Tracks.Ask,
        ["regions"] = Regions.Ask,
        ["contained"] = Contained.Ask,
        ["sentences"] = Sentences.Ask,
        ["rich"] = Rich.Ask,
        ["rich-changes"] = Rich.AskChanges,
        ["rich-breaks"] = RichBreaks.Ask,
        ["rich-fields"] = Rich.AskFields,
        ["rich-raised"] = Rich.AskRaised,
        ["rich-heard"] = Rich.AskHeard,
        ["rich-options"] = Rich.AskOptions,
        ["drags"] = Drags.Ask,
        ["rich-drags"] = RichDrags.Ask,
        ["helps"] = Helps.Ask,
        ["view-boxes"] = ViewBoxes.Ask,
        ["help-windows"] = Helps.AskWindows,
        ["registry"] = Keys.Ask,
        ["counters"] = Counted.Ask,
        ["inis"] = Inis.Ask,
        ["onebyte"] = OneByte.Ask,
        ["hooks"] = Hooked.Ask,
        ["pages"] = Pages.Ask,
        ["page-states"] = Pages.AskStates,
        ["page-least"] = Pages.AskLeast,
        ["page-markup"] = Pages.AskMarkup,
        ["page-mode"] = Pages.AskMode,
        ["elements"] = Pages.AskParts,
        ["addresses"] = Pages.AskAddresses,
        ["queries"] = Pages.AskQueries,
        ["scripts"] = Pages.AskScripts,
        ["says"] = Pages.AskSays,
        ["byhand"] = ByHand.Ask,
        ["byhandclips"] = ByHand.AskClips,
        ["clips"] = Typing.AskClips,
        ["copies"] = Copies.Ask,
        ["asked-rows"] = AskedRows.Ask,
        ["month-grids"] = MonthGrids.Ask,
        ["parts"] = Parts.Ask,
        ["small"] = Small.Ask,
        ["nearest"] = Nearest.Ask,
        ["theme-edges"] = ThemeEdges.Ask,
        ["placed"] = Placed.Ask,
        ["cell-places"] = CellPlaces.Ask,
        ["group-folds"] = GroupFolds.Ask,
        ["group-hands"] = GroupFolds.AskByHand,
        ["time-patterns"] = TimePatterns.Ask,
        ["titles"] = Titles.Ask,
        ["lists"] = Lists.Ask,
        ["combos"] = Combos.Ask,
        ["combo-heights"] = ComboHeights.Ask,
        ["making"] = Making.Ask,
        ["edit-rects"] = EditRects.Ask,
        ["depths"] = Depths.Ask,
        ["dpi-modes"] = DpiModes.Ask,
        ["long-texts"] = LongTexts.Ask,
        ["tips"] = Tips.Ask,
        ["shown-tips"] = ShownTips.Ask,
        ["completes"] = Completes.Ask,
        ["views"] = Views.Ask,
        ["sub-pictures"] = SubPictures.Ask,
        ["framed"] = Framed.Ask,
        ["settled"] = Settled.Ask,
        ["saves"] = Saves.Ask,
        ["icon-pictures"] = IconPictures.Ask,
        ["gif-frames"] = Frames.Ask,
        ["gone"] = Gone.Ask,
        ["changes"] = Changes.Ask,
        ["timers"] = Timers.Ask,
        ["unseen"] = Unseen.Ask,
        ["formats"] = PixelFormats.Ask,
        ["shifted"] = Shifted.Ask,
        ["wide"] = Wide.Ask,
        ["group-keys"] = GroupKeys.Ask,
        ["scroll-menus"] = ScrollMenus.Ask,
        ["trees"] = Trees.Ask,
        ["grids"] = Grids.Ask,
        ["emoji"] = Emoji.Ask,
        ["headings"] = Headings.Ask,
        ["sent"] = Sent.Ask,
        ["buttons"] = Buttons.Ask,
        ["strips"] = Strips.Ask,
        ["menus"] = MenusUnder.Ask,
        ["sendkeys"] = SendsKeys.Ask,
        ["strip-boxes"] = StripBoxes.Ask,
        ["links"] = Links.Ask,
        ["turned"] = Turned.Ask,
        ["blits"] = Blits.Ask,
        ["patterned"] = Patterned.Ask,
        ["scrolled"] = Scrolled.Ask,
        ["mirrored"] = Mirrored.Ask,
        ["loads"] = Loads.Ask,
        ["loads-groups"] = Loads.AskGroups,
        ["colors"] = Choosers.AskColors,
        ["fonts"] = Choosers.AskFonts,
        ["prints"] = Prints.Ask,
        ["setups"] = Setups.Ask,
        ["dialogs"] = DialogKeys.Ask,
        ["readers"] = Readers.Ask,
        ["folders"] = Folders.Ask,
    };

    /// <summary>What is being done now, for one that never ends to say.</summary>
    public static string At { get; set; } = string.Empty;

    private static void Ended()
    {
        Tell("# never came back from", At);
        Environment.Exit(3);
    }

    /// <summary>The file the area asked now is told into, line by line, so one that never ends says how far it came.</summary>
    private static string into = string.Empty;

    [STAThread]
    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        // A Mac's menus write their keys in its own way; what is asked here is held to Windows' (KeySigns.AsOnWindows).
        AppContext.SetSwitch("Passenger.WindowsForms.KeysAsOnWindows", true);
        ApplicationConfiguration.Initialize();
        // A window that waits for a hand that never comes would hold the desktop for good.
        using System.Threading.Timer most = new(_ => Ended(), null, args[0] == "address" ? TimeSpan.FromSeconds(25) : TimeSpan.FromMinutes(8), Timeout.InfiniteTimeSpan);
        Application.ThreadException += (_, thrown) => Console.Error.WriteLine(thrown.Exception);
        if (args[0] == "pictures")
        {
            string only = args.Length > 2 ? args[2] : string.Empty;
            if (only is "" or "theme")
            {
                Theme.Pictures(args[1]);
            }
            if (only is "" or "drawn")
            {
                Drawing.Pictures(args[1]);
            }
            if (only == "mdi-parts")
            {
                MdiForms.Parts(args[1]);
            }
            if (only is "mdi-menus" or "dark-mdi-menus")
            {
                Application.SetColorMode(only == "mdi-menus" ? SystemColorMode.Classic : SystemColorMode.Dark);
                MdiMenus.Pictures(args[1], dark: only == "dark-mdi-menus");
            }
            if (only is "mdi" or "dark-mdi")
            {
                Application.SetColorMode(only == "mdi" ? SystemColorMode.Classic : SystemColorMode.Dark);
                MdiForms.Pictures(args[1], dark: only == "dark-mdi");
            }
            Controls.Pictures(args[1], only);
            if (only is "" or "boxes" or "dark")
            {
                if (only == "dark")
                {
                    Application.SetColorMode(SystemColorMode.Dark);
                }
                Boxes.Pictures(args[1], dark: only == "dark");
            }
            if (only is "" or "boxes-in-views")
            {
                ViewBoxes.Pictures(args[1]);
            }
            if (only is "help")
            {
                Helps.Pictures(args[1]);
            }
            if (only is "" or "task" or "dark-task")
            {
                if (only == "dark-task")
                {
                    Application.SetColorMode(SystemColorMode.Dark);
                }
                Tasks.Pictures(args[1]);
            }
            if (only == "dark-theme")
            {
                Application.SetColorMode(SystemColorMode.Dark);
                Theme.Pictures(args[1], dark: true);
            }
            if (only is "common" or "dark-common")
            {
                Application.SetColorMode(only == "common" ? SystemColorMode.Classic : SystemColorMode.Dark);
                Common.Picture(args[1], dark: only == "dark-common");
            }
            if (only is "groups" or "dark-groups")
            {
                Application.SetColorMode(only == "groups" ? SystemColorMode.Classic : SystemColorMode.Dark);
                GroupFolds.Pictures(args[1], only == "groups" ? string.Empty : "dark-");
            }
            if (only is "dark-keys" or "dark-combo-open")
            {
                Application.SetColorMode(SystemColorMode.Dark);
                Controls.Pictures(args[1], only["dark-".Length..], "dark-");
            }
            if (only is "choosers" or "dark-choosers")
            {
                Application.SetColorMode(only == "choosers" ? SystemColorMode.Classic : SystemColorMode.Dark);
                Choosers.Pictures(args[1], dark: only == "dark-choosers");
            }
            if (only is "lists" or "dark-lists")
            {
                Application.SetColorMode(only == "lists" ? SystemColorMode.Classic : SystemColorMode.Dark);
                Common.Lists(args[1], dark: only == "dark-lists");
            }
            if (only is "turned" or "mirrored")
            {
                Common.Turned(args[1], mirrored: only == "mirrored");
            }
            if (only is "setups" or "dark-setups")
            {
                Application.SetColorMode(only == "setups" ? SystemColorMode.Classic : SystemColorMode.Dark);
                Setups.Pictures(args[1], dark: only == "dark-setups");
            }
            if (only is "titles-shown")
            {
                Titles.Show();
            }
            if (only is "titles" or "dark-titles")
            {
                Application.SetColorMode(only == "titles" ? SystemColorMode.Classic : SystemColorMode.Dark);
                Titles.Pictures(args[1], only == "titles" ? string.Empty : "dark-");
            }
            if (only is "" or "look")
            {
                Look.Picture(args[1]);
            }
            return 0;
        }
        if (args[0] == "address")
        {
            into = args[1];
            Pages.AskAddressAlone(int.Parse(args[2], CultureInfo.InvariantCulture));
            return 0;
        }
        if (args[0] == "faces")
        {
            File.WriteAllText(args[1], Faces.Asked());
            return 0;
        }
        foreach (string area in args[0] == "all" ? [.. Areas.Keys] : (string[])[args[0]])
        {
            into = args[0] == "all" ? Path.Combine(args[1], area + ".txt") : args[1];
            File.WriteAllText(into, string.Empty);
            try
            {
                Areas[area]();
            }
            catch (Exception e)
            {
                Tell("failed", e);
            }
        }
        return 0;
    }

    /// <summary>One question and its answer; nowhere while only pictures are drawn.</summary>
    public static void Tell(string asked, object? told)
    {
        if (into.Length > 0)
        {
            File.AppendAllText(into, $"{asked} = {Convert.ToString(told, CultureInfo.InvariantCulture)}\n");
        }
    }
}
