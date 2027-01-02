using System.Text.Json;
using Passenger.App.Docking;
using Passenger.App.Theme;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A tool window a theme places, by its id (<see cref="ToolWindowIds"/>), and where it docks.</summary>
public sealed record PlacedWindow(string Id, ToolAnchor Anchor);

/// <summary>The default layout a theme gives: where tool windows dock, in its order at each place before the windows it
/// leaves where Passenger puts them; the windows open at the start, or null for Passenger's own; and the areas' sizes, each
/// null where it keeps Passenger's own. A layout a person arranged always wins over it, as their own arrangement in
/// Settings wins over the theme's (each null where the theme keeps Passenger's own).</summary>
public sealed record ThemeLayout(IReadOnlyList<PlacedWindow> Places, IReadOnlyList<string>? Open, double? LeftWidth, double? RightWidth, double? BottomHeight)
{
    /// <summary>The tool windows it shows as tabs among the editors, by their ids, each kept off the places.</summary>
    public IReadOnlyList<string> InEditor { get; init; } = [];

    /// <summary>How the main menu stands on the toolbar, where the system has no menu bar of its own.</summary>
    public MainMenuLook? MainMenu { get; init; }

    /// <summary>Where the toolbar's buttons stand.</summary>
    public ToolbarPlace? Toolbar { get; init; }

    /// <summary>Where the editor's tabs stand.</summary>
    public EditorTabsPlace? EditorTabs { get; init; }

    /// <summary>How docked tool windows are named.</summary>
    public ToolWindowLook? ToolWindows { get; init; }

    /// <summary>What closing a tool window does to its stripe icon.</summary>
    public ClosedToolWindows? ClosedWindows { get; init; }

    /// <summary>Where Find in Files' results stay.</summary>
    public FindResults? FindResults { get; init; }
}

/// <summary>A theme's <c>layout</c> (docs/themes.md).</summary>
public static partial class ThemeFiles
{
    /// <summary>The narrowest a side area, or the lowest the bottom one, a theme may give.</summary>
    public const double LeastArea = 100;

    /// <summary>The widest a side area, or the tallest the bottom one, a theme may give.</summary>
    public const double MostArea = 2000;

    private static readonly (string Word, ToolAnchor Anchor)[] AnchorWords =
    [
        ("leftTop", ToolAnchor.LeftTop), ("leftBottom", ToolAnchor.LeftBottom), ("rightTop", ToolAnchor.RightTop),
        ("rightBottom", ToolAnchor.RightBottom), ("bottomLeft", ToolAnchor.BottomLeft), ("bottomRight", ToolAnchor.BottomRight),
    ];

    private static ThemeLayout? Layout(Words file, JsonElement? layout, List<Words> problems)
    {
        if (layout is null)
        {
            return null;
        }
        if (layout.Value.ValueKind != JsonValueKind.Object)
        {
            throw new ThemeRefusedException(ThemeWords.LayoutNoObject(ThemeJson.Shown(layout.Value)));
        }
        // A format 1 file may still give stripeIcons, which arranges nothing now and so is passed over unsaid.
        PassOver(file, layout.Value, ["places", "open", "sizes", "mainMenu", "toolbar", "editorTabs", "toolWindows", "stripeIcons", "closedWindows", "findResults"], Words.Verbatim("layout"), problems);
        List<PlacedWindow> places = [];
        List<string> inEditor = [];
        HashSet<string> joined = new(StringComparer.Ordinal);
        if (Part(layout.Value, "places") is { } placed)
        {
            foreach (JsonProperty place in placed.EnumerateObject())
            {
                if (place.Name == "editor")
                {
                    inEditor.AddRange(Windows(file, place.Value, ThemeWords.LayoutPlace(place.Name), problems, joined));
                    continue;
                }
                int found = Array.FindIndex(AnchorWords, a => a.Word == place.Name);
                if (found < 0)
                {
                    problems.Add(ThemeWords.PlacePassedOver(file, place.Name, Listed([.. AnchorWords.Select(a => a.Word), "editor"])));
                    continue;
                }
                foreach (string id in Windows(file, place.Value, ThemeWords.LayoutPlace(place.Name), problems, joined))
                {
                    if (places.FirstOrDefault(p => p.Id == id) is { } before)
                    {
                        throw new ThemeRefusedException(ThemeWords.PlacedTwice(id, AnchorWords.First(a => a.Anchor == before.Anchor).Word, place.Name));
                    }
                    places.Add(new PlacedWindow(id, AnchorWords[found].Anchor));
                }
            }
        }
        if (inEditor.FirstOrDefault(id => places.Any(p => p.Id == id)) is { } twice)
        {
            throw new ThemeRefusedException(ThemeWords.PlacedTwice(twice, AnchorWords.First(a => a.Anchor == places.First(p => p.Id == twice).Anchor).Word, Words.Verbatim("editor")));
        }
        List<string>? open = JsonMembers.Value(layout.Value, "open") is { } opened ? [.. Windows(file, opened, ThemeWords.LayoutOpen, problems, []).Distinct(StringComparer.Ordinal)] : null;
        JsonElement? sizes = Part(layout.Value, "sizes");
        PassOver(file, sizes ?? default, ["left", "right", "bottom"], ThemeWords.LayoutSizes, problems);
        return new ThemeLayout(places, open, Area(sizes, "left"), Area(sizes, "right"), Area(sizes, "bottom"))
        {
            InEditor = [.. inEditor.Distinct(StringComparer.Ordinal)],
            MainMenu = Word(layout.Value, "mainMenu", [("button", MainMenuLook.Button), ("bar", MainMenuLook.MenuBar)]),
            Toolbar = Word(layout.Value, "toolbar", [("titleBar", ToolbarPlace.TitleBar), ("row", ToolbarPlace.Row)]),
            EditorTabs = Word(layout.Value, "editorTabs", [("top", EditorTabsPlace.Top), ("left", EditorTabsPlace.Left), ("right", EditorTabsPlace.Right)]),
            ToolWindows = Word(layout.Value, "toolWindows", [("icons", ToolWindowLook.StripeIcons), ("tabs", ToolWindowLook.TitledTabs)]),
            ClosedWindows = Word(layout.Value, "closedWindows", [("keep", ClosedToolWindows.KeepIcons), ("leave", ClosedToolWindows.LeaveStripe)]),
            FindResults = Word(layout.Value, "findResults", [("popup", Passenger.App.FindResults.Popup), ("window", Passenger.App.FindResults.FindWindow)]),
        };
    }

    /// <summary>One of a member's words, as what it stands for; null where the layout gives none.</summary>
    private static T? Word<T>(JsonElement layout, string member, (string Word, T Value)[] words) where T : struct
    {
        if (JsonMembers.Value(layout, member) is not { } given)
        {
            return null;
        }
        int found = given.ValueKind == JsonValueKind.String ? Array.FindIndex(words, w => w.Word == given.GetString()) : -1;
        return found >= 0 ? words[found].Value
            : throw new ThemeRefusedException(ThemeWords.LayoutWordUnknown(member, ThemeJson.Shown(given), Listed(words.Select(w => w.Word))));
    }

    private static JsonElement? Part(JsonElement layout, string member)
    {
        JsonElement? value = JsonMembers.Value(layout, member);
        if (value is { } given && given.ValueKind != JsonValueKind.Object)
        {
            throw new ThemeRefusedException(ThemeWords.MemberNoObject(ThemeWords.LayoutOf(member), ThemeJson.Shown(given), member));
        }
        return value;
    }

    /// <summary>A list of tool windows' ids, each one this Passenger has, the rest passed over and named. Windows that are one
    /// now (<see cref="ToolWindowIds.Joined"/>) are it where the first of them is named, those in <paramref name="joined"/>
    /// passed over.</summary>
    private static List<string> Windows(Words file, JsonElement list, Words where, List<Words> problems, HashSet<string> joined)
    {
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > MostEntries)
        {
            throw new ThemeRefusedException(ThemeWords.WindowsNoList(where, ThemeJson.Shown(list)));
        }
        List<string> ids = [];
        foreach (JsonElement item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw new ThemeRefusedException(ThemeWords.WindowNotNamed(ThemeJson.Shown(item), where));
            }
            string id = item.GetString()!;
            if (ToolWindowIds.Joined.FirstOrDefault(j => j.Former == id).Now is { } now)
            {
                if (joined.Add(now))
                {
                    ids.Add(now);
                }
                continue;
            }
            if (!ToolWindowIds.All.Contains(id))
            {
                problems.Add(ThemeWords.WindowPassedOver(file, ThemeJson.Shown(item), where));
                continue;
            }
            ids.Add(id);
        }
        return ids;
    }

    private static double? Area(JsonElement? sizes, string side)
    {
        if (JsonMembers.Value(sizes, side) is not { } given)
        {
            return null;
        }
        return Number(given, LeastArea, MostArea)
            ?? throw new ThemeRefusedException(ThemeWords.AreaOutside(side, ThemeJson.Shown(given), Written(LeastArea), Written(MostArea)));
    }
}
