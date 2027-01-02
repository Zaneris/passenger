using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Every tool window's header, as a person narrows its place: its title, its own tools (the Explorer's view
/// switch, the Terminal's tabs) and its buttons stay apart and whole, the buttons one pitch apart, what has no room going
/// whole, down to the least its place may be, giving way as it is read, its tools narrowing before its title and its title
/// before its tools go, its tabs with no room reached through Hidden Tabs; and its Options open their menu on every click
/// that finds it closed.</summary>
public sealed class ToolHeaderTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("tool-headers-"));

    public ToolHeaderTests()
    {
        TestFolders.Write(folder, "Shop.App/Shop.App.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Shop.App/Program.cs", "System.Console.WriteLine(\"Shop\");\n");
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop.App/Shop.App.csproj\" />\n</Solution>\n");
    }

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Every tool window's header keeps its parts apart and whole from a wide place down to its least, and its
    /// options open their menu on every click that finds it closed, as one flow sharing a single window.</summary>
    [AvaloniaFact]
    public void A_tool_windows_header_keeps_its_parts_whole_and_its_options_open_their_menu()
    {
        AppSettings defaults = new();
        MainWindow window = Open();
        try
        {
            Flow.Step("every tool windows header keeps its parts apart and whole from a wide place down to its least",
                () => Every_tool_windows_header_keeps_its_parts_apart_and_whole_from_a_wide_place_down_to_its_least(window));
            ResetDock(window);
            Flow.Step("each tool windows options open their menu on every click that finds it closed",
                () => Each_tool_windows_options_open_their_menu_on_every_click_that_finds_it_closed(window));
            ResetDock(window);
            Flow.Step("in a longer language a tool windows title gives way before its own tools and its tabs stay within reach at its places default width",
                () => In_a_longer_language_a_tool_windows_title_gives_way_before_its_own_tools_and_its_tabs_stay_within_reach_at_its_places_default_width(window));
            ResetDock(window);
            Flow.Step("at Cubicles own width the Explorers header stands whole in every carried language",
                () => At_Cubicles_own_width_the_Explorers_header_stands_whole_in_every_carried_language(window));
            window.ApplySettings(defaults);
            ResetDock(window);
            Flow.Step("a view choosers name is cut last and stands at a width as it did whichever way its side is dragged to it",
                () => A_view_choosers_name_is_cut_last_and_stands_at_a_width_as_it_did_whichever_way_its_side_is_dragged_to_it(window));
            ResetDock(window);
            Flow.Step("an empty windows link keeps its keys whole on one line and leaves them to its tip where none has room", An_empty_windows_link_keeps_its_keys_whole_on_one_line_and_leaves_them_to_its_tip_where_none_has_room);
            Flow.Step("at its places first width every tool windows header gives way in one order in every language the same changed to it as laid out anew",
                () => At_its_places_first_width_every_tool_windows_header_gives_way_in_one_order_in_every_language_the_same_changed_to_it_as_laid_out_anew(window));
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            window.ApplySettings(defaults);
            window.Close();
        }
    }

    /// <summary>Each window, docked on the left as Move to puts it, its side dragged narrower step by step to as far as it
    /// goes: at every width its header's parts are apart, inside it and uncut, and its Options still open their menu there.
    /// A window that wants a width of its own (<see cref="IWantsWidth"/>: Properties, its names read whole) stops at that,
    /// its title whole, and any other narrower still.</summary>
    private static void Every_tool_windows_header_keeps_its_parts_apart_and_whole_from_a_wide_place_down_to_its_least(MainWindow window)
    {
        DockHost dock = window.DockHost;
        List<string> wrong = [];
        int drag = 0;
        foreach (ToolWindow tool in dock.Windows.ToList())
        {
            if (tool.Anchor != ToolAnchor.LeftTop)
            {
                dock.Move(tool, ToolAnchor.LeftTop);
            }
            dock.Show(tool.Id);
            Ui.Settle();
            if (tool.Id == ToolWindowIds.Terminal)
            {
                Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the shell to start");
            }
            Assert.True(tool.IsShown && tool.Mode == ToolMode.Docked, $"{tool.Title} did not show docked on the left");
            List<double> stood = [];
            foreach (double width in (double[])[360, 330, 300, 270, 240, 210, 180, 150, 120, 0])
            {
                DragSide(window, width, drag++);
                double now = dock.ColumnDefinitions[1].ActualWidth;
                wrong.AddRange(Apart(HeaderOf(tool), $"{tool.Title} {now:0} wide"));
                if (width == 0)
                {
                    bool wants = tool.Content is IWantsWidth;
                    double wider = stood[wants ? ^2 : ^1];
                    Assert.True(now < wider, $"{tool.Title}'s side, {wider:0} wide, did not narrow as its divider was dragged to the stripe");
                    Assert.True(!wants || Parts(HeaderOf(tool)).OfType<TextBlock>().First().TextLayout.TextLines.All(l => !l.HasCollapsed),
                        $"{tool.Title}'s side, held at the {now:0} its view wants, cuts its title");
                    Button options = OptionsOf(tool);
                    Ui.Click(options);
                    Assert.True(OpensFrom(dock, options), $"{tool.Title}'s Options, its side at its least ({now:0} wide), opened no menu");
                    Ui.Click(options);
                }
                stood.Add(now);
            }
            DragSide(window, 300, drag++);
        }
        Assert.True(wrong.Count == 0, $"Headers draw parts over one another or cut them: {string.Join("; ", wrong)}");
    }

    /// <summary>Each window's Options clicked several times over open its menu on each click that found it closed and close
    /// it on each that found it open; and a click on them while another side's window's menu is open opens theirs, the
    /// click that closes the other passed on to them.</summary>
    private static void Each_tool_windows_options_open_their_menu_on_every_click_that_finds_it_closed(MainWindow window)
    {
        DockHost dock = window.DockHost;
        List<string> wrong = [];
        foreach (ToolWindow tool in dock.Windows.ToList())
        {
            // A window that starts among the editors has its header once docked.
            dock.SetMode(tool, ToolMode.Docked);
            // Another side's window, whose menu lies over none of this one's header (the Explorer's covers the one below).
            string beside = tool.Anchor is ToolAnchor.LeftTop or ToolAnchor.LeftBottom ? ToolWindowIds.Run : ToolWindowIds.Explorer;
            dock.Show(tool.Id);
            dock.Show(beside);
            Ui.Settle();
            ToolWindow other = dock.Windows.First(w => w.Id == beside && w != tool && w.IsShown && w.Mode == ToolMode.Docked);
            Button options = OptionsOf(tool);
            List<string> seen = [];
            for (int click = 0; click < 4; click++)
            {
                bool was = OpensFrom(dock, options);
                Ui.Click(options);
                bool now = OpensFrom(dock, options);
                seen.Add($"{(was ? "open" : "closed")} to {(now ? "open" : "closed")}");
                if (now == was)
                {
                    wrong.Add($"{tool.Title}'s Options, clicked {click + 1} times, went {string.Join(", ", seen)}");
                    break;
                }
            }
            Button others = OptionsOf(other);
            Ui.Click(others);
            Ui.Click(options);
            if (!OpensFrom(dock, options) || OpensFrom(dock, others))
            {
                wrong.Add($"{tool.Title}'s Options, clicked while {other.Title}'s menu was open, left "
                    + $"{(OpensFrom(dock, others) ? $"{other.Title}'s" : OpensFrom(dock, options) ? "its own" : "no")} menu open");
            }
            dock.OpenOptions?.Hide();
            Ui.Settle();
        }
        Assert.True(wrong.Count == 0, $"Options opened no menu on a click that found it closed: {string.Join("; ", wrong)}");
    }

    /// <summary>Under the pseudo-locale, whose words run longer than English's, the Explorer's view switch, the Terminal's
    /// tabs and New Session, the NuGet, Git and Problems windows' tabs (and the Debug window's sessions, where it has one),
    /// each window docked on the left at the side's default width: its title is cut where the room is short, none of its
    /// tools has gone, and each of its tabs is drawn whole or, gone for want of room, listed by Hidden Tabs, which opens it.</summary>
    private static void In_a_longer_language_a_tool_windows_title_gives_way_before_its_own_tools_and_its_tabs_stay_within_reach_at_its_places_default_width(MainWindow window)
    {
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            DockHost dock = window.DockHost;
            double side = dock.ColumnDefinitions[1].ActualWidth;
            List<string> wrong = [];
            List<string> held = [];
            List<string> folded = [];
            foreach (ToolWindow tool in dock.Windows.Where(w => w.Id is ToolWindowIds.Explorer or ToolWindowIds.Terminal or ToolWindowIds.Debug or ToolWindowIds.NuGet or ToolWindowIds.Git or ToolWindowIds.Problems).ToList())
            {
                if (tool.Anchor != ToolAnchor.LeftTop)
                {
                    dock.Move(tool, ToolAnchor.LeftTop);
                }
                dock.Show(tool.Id);
                Ui.Settle();
                if (tool.Id == ToolWindowIds.Terminal)
                {
                    Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the shell to start");
                }
                // What follows the title in the header's start, where the window puts tools there and they hold something.
                ShrinkingRow start = HeaderOf(tool).GetVisualDescendants().OfType<ToolbarRow>().First().Children.OfType<ShrinkingRow>().First(r => DockPanel.GetDock(r) != Dock.Right);
                if (start.Children.OfType<ContentControl>().FirstOrDefault() is not { Content: Control { IsVisible: true } own } tools || own is ItemsControl { ItemCount: 0 })
                {
                    continue;
                }
                held.Add(tool.Id);
                if (ShrinkingRow.HasGone(tools))
                {
                    TextBlock title = Parts(HeaderOf(tool)).OfType<TextBlock>().First();
                    wrong.Add($"{tool.Id}'s tools went while its title '{title.Text}' stood {title.Bounds.Width:0} wide");
                    continue;
                }
                wrong.AddRange(TabsOutOfReach(window, tool.Id, own, folded));
            }
            Assert.True(held.Contains(ToolWindowIds.Explorer) && held.Contains(ToolWindowIds.Terminal) && held.Contains(ToolWindowIds.NuGet),
                $"The Explorer's switch and the Terminal's and NuGet's tabs were not among the headers' own tools held: {string.Join(", ", held)}");
            Assert.True(wrong.Count == 0, $"Under the pseudo-locale, docked on the left at its default {side:0} wide, a header lost its own tools or tabs: {string.Join("; ", wrong)}");
            Assert.True(folded.Contains(ToolWindowIds.NuGet), $"Under the pseudo-locale at {side:0} wide no NuGet tab went behind Hidden Tabs, so none was reached there (those that did: {string.Join(", ", folded)})");
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
    }

    /// <summary>Under Cubicle, the window as wide as the first start's pictures show it (936 by 585, tools/site-shots), the
    /// Explorer at the right as Cubicle docks it: its header reads whole in every language Passenger carries, its title and
    /// its view switch cut in none, where the longest leaves no room the pin and × gone, which its Options hold.</summary>
    private static void At_Cubicles_own_width_the_Explorers_header_stands_whole_in_every_carried_language(MainWindow window)
    {
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            (window.Width, window.Height) = (936, 585);
            Ui.Settle();
            ToolWindow explorer = window.DockHost[ToolWindowIds.Explorer];
            Assert.True(explorer is { Anchor: ToolAnchor.RightTop, IsShown: true, Mode: ToolMode.Docked }, $"Cubicle shows the Explorer in {explorer.Anchor}, {explorer.Mode}, shown {explorer.IsShown}, not docked open at the right");
            TextBlock title = Parts(HeaderOf(explorer)).OfType<TextBlock>().First();
            Button viewSwitch = window.ExplorerView.ViewSwitchButton;
            List<string> cut = [];
            foreach (UiLanguage language in LanguageSetting.Carried.Select(c => UiLanguage.Of(c.Name, LanguageSetting.Carried)!).Prepend(UiLanguage.English))
            {
                UiLanguage.Put(language);
                Ui.Settle();
                TextBlock view = viewSwitch.GetVisualDescendants().OfType<TextBlock>().First();
                if (!Whole(title) || !Reachable(viewSwitch) || !Whole(view))
                {
                    cut.Add($"in {language.Tag} '{title.Text}' {(Whole(title) ? "whole" : "cut")} beside '{view.Text}' {(!Reachable(viewSwitch) ? "gone" : Whole(view) ? "whole" : "cut")}, its buttons {Buttons(explorer)}");
                }
            }
            Assert.True(cut.Count == 0, $"At Cubicle's own width the Explorer's header ({HeaderOf(explorer).Bounds.Width:0} wide) stands cut {string.Join("; ", cut)}");
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
    }

    /// <summary>Each tool window in its own place at the width that place first opens at, under Passenger's own theme and
    /// under Cubicle, the language changed as it stands to each carried one and to the pseudo-locale, whose words run longer:
    /// its header's parts are apart, inside it and uncut, Options among them; its title, and the name of its view where it has a
    /// chooser of one, give a letter only once what Options holds too (Hide, Close, the pin) has gone, the view's last; the links of a window with nothing to show wrap inside its
    /// words' margins, whole, their keys on one line (#3530); and laid out anew, as in a window started so, it stands the same (#3464).</summary>
    private static void At_its_places_first_width_every_tool_windows_header_gives_way_in_one_order_in_every_language_the_same_changed_to_it_as_laid_out_anew(MainWindow window)
    {
        DockHost dock = window.DockHost;
        List<string> wrong = [];
        HashSet<string> held = [];
        int cutTitles = 0;
        int links = 0;
        try
        {
            foreach (string? look in (string?[])[null, "Cubicle"])
            {
                window.ApplySettings(window.Settings with { Look = look is null ? null : SourcedTheme.BuiltIn(look) });
                ResetDock(window);
                foreach (ToolAnchor[] places in (ToolAnchor[][])[[ToolAnchor.LeftTop, ToolAnchor.RightTop, ToolAnchor.BottomLeft], [ToolAnchor.LeftBottom, ToolAnchor.RightBottom, ToolAnchor.BottomRight]])
                {
                    ToolWindow[][] there = [.. places.Select(place => dock.Windows.Where(w => w.Anchor == place && w.Mode == ToolMode.Docked).ToArray())];
                    for (int at = 0; at < there.Max(windows => windows.Length); at++)
                    {
                        foreach (ToolWindow open in dock.Windows.Where(w => w.IsShown).ToList())
                        {
                            dock.Hide(open.Id);
                        }
                        ToolWindow[] shown = [.. there.Where(windows => at < windows.Length).Select(windows => windows[at])];
                        foreach (ToolWindow tool in shown)
                        {
                            dock.Show(tool.Id);
                            held.Add(tool.Id);
                        }
                        foreach (string tag in LanguageSetting.Carried.Select(c => c.Name).Append(UiLanguage.PseudoTag))
                        {
                            UiLanguage.Put(UiLanguage.Of(tag, LanguageSetting.Carried)!);
                            Ui.Settle();
                            string[] changed = [.. shown.Select(Stands)];
                            foreach (Layoutable part in shown.SelectMany(tool => HeaderOf(tool).GetSelfAndVisualDescendants()).OfType<Layoutable>())
                            {
                                part.InvalidateMeasure();
                            }
                            Ui.Settle();
                            foreach ((ToolWindow tool, string was) in shown.Zip(changed))
                            {
                                string where = $"{tool.Id} in {tag} under {look ?? "Passenger's own theme"}, {HeaderOf(tool).Bounds.Width:0} wide";
                                wrong.AddRange(Apart(HeaderOf(tool), where));
                                if (Stands(tool) is var anew && anew != was)
                                {
                                    wrong.Add($"{where}, stood [{was}] as the language changed, and stands [{anew}] laid out anew");
                                }
                                TextBlock title = Parts(HeaderOf(tool)).OfType<TextBlock>().First();
                                Control[] left = Whole(title) ? [] : [.. Parts(HeaderOf(tool)).Where(p => ShrinkingRow.GetHeldElsewhere(p) && Reachable(p))];
                                cutTitles += Whole(title) ? 0 : 1;
                                if (left.Length > 0)
                                {
                                    wrong.Add($"{where}, cuts its title '{title.Text}' while {string.Join(" and ", left.Select(Name))} stands, which Options holds too");
                                }
                                // A view chooser's words are read to know what the window shows.
                                if (tool.HeaderTools is Button view && view.GetVisualDescendants().OfType<TextBlock>().First() is var named && !Whole(named)
                                    && (title.Bounds.Width > ShrinkingRow.GetLeast(title) + 0.5 || Parts(HeaderOf(tool)).Any(p => ShrinkingRow.GetHeldElsewhere(p) && Reachable(p))))
                                {
                                    wrong.Add($"{where}, cuts its view's name '{named.Text}' beside its title {title.Bounds.Width:0} wide and {Buttons(tool)}");
                                }
                                links += tool.Content.GetVisualDescendants().OfType<EmptyState>().Where(e => e.IsEffectivelyVisible).Sum(empty => LinksWrong(empty, where, wrong));
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
        Assert.True(held.Count > 20 && cutTitles > 0 && links > 50, $"Only {held.Count} tool windows were shown in their places, {cutTitles} titles short of room, {links} links of empty ones");
        Assert.True(wrong.Count == 0, $"{wrong.Count} headers stand wrong at their first width: {string.Join("; ", wrong.Take(12))}");
    }

    /// <summary>A link's keys written out, as on Windows and Linux, are longer than a narrow window's line: they stand whole on
    /// one line where one has room for them, and where none has, the title stands without them, cut no more (#3617).</summary>
    private static void An_empty_windows_link_keeps_its_keys_whole_on_one_line_and_leaves_them_to_its_tip_where_none_has_room()
    {
        WrappingWords link = Assert.IsType<WrappingWords>(EmptyState.OfLink.Convert("Show Coverage (Ctrl+Shift+Alt+F11)", typeof(object), null, System.Globalization.CultureInfo.InvariantCulture));
        double keys = link.LeastWidth;
        bool Uncut() => link.TextLayout.TextLines.All(l => !l.HasCollapsed);
        link.Measure(new Size(keys + 1, double.PositiveInfinity));
        Assert.True(!link.IsShort && Uncut(), $"With {keys + 1:0} of room for keys {keys:0} wide, the link leaves them out or is cut");
        link.Measure(new Size(keys - 1, double.PositiveInfinity));
        Assert.True(link.IsShort && Uncut() && link.TextLayout.TextLines.Sum(l => l.Length) <= "Show Coverage".Length + link.TextLayout.TextLines.Count,
            $"With {keys - 1:0} of room for keys {keys:0} wide, the link is {(Uncut() ? "whole, its keys in it" : "cut")}");
    }

    /// <summary>The links under what an empty window says that are cut, stand past its words' margins or break the keys they
    /// name, which are left to the tip where no line has room for them, added to <paramref name="wrong"/>; how many it has.</summary>
    private static int LinksWrong(EmptyState empty, string where, List<string> wrong)
    {
        Button[] links = [.. empty.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains(StyleClasses.Link) && b.IsEffectivelyVisible)];
        foreach (Button link in links)
        {
            WrappingWords words = link.GetVisualDescendants().OfType<WrappingWords>().Single();
            Rect place = Placed(link, empty);
            string text = (words.IsShort ? words.Short : words.Text) ?? string.Empty;
            string[] lines = [.. words.TextLayout.TextLines.Select(l => text.Substring(l.FirstTextSourceIndex, Math.Min(l.Length, text.Length - l.FirstTextSourceIndex)))];
            string? keys = ActionTips.Keys(link.Name!)?.Shown.Replace(' ', '\u00a0');
            if (!Whole(words) || place.X < Gaps.Group - 0.5 || place.Right > empty.Bounds.Width - Gaps.Group + 0.5 || (keys is not null && !words.IsShort && !lines.Any(l => l.Contains($"{keys}", StringComparison.Ordinal))))
            {
                wrong.Add($"{where}, shows its link as [{string.Join(" | ", lines)}] from {place.X:0} to {place.Right:0} of {empty.Bounds.Width:0}{(Whole(words) ? string.Empty : ", cut")}");
            }
        }
        return links.Length;
    }

    /// <summary>In Italian, whose title and view name together have no room at the side's first width, the Explorer's side
    /// dragged narrower step by step and back: Hide goes first, then the title gives way down to its few letters, its whole
    /// words in its tip, and only then is the view's name cut; and at each width the header stands as it did on the way there,
    /// so nothing jumps to and fro as a divider rests where it changes (#3524).</summary>
    private static void A_view_choosers_name_is_cut_last_and_stands_at_a_width_as_it_did_whichever_way_its_side_is_dragged_to_it(MainWindow window)
    {
        try
        {
            UiLanguage.Put(UiLanguage.Of("it", LanguageSetting.Carried)!);
            Ui.Settle();
            ToolWindow explorer = window.DockHost[ToolWindowIds.Explorer];
            TextBlock title = Parts(HeaderOf(explorer)).OfType<TextBlock>().First();
            TextBlock view = window.ExplorerView.ViewSwitchButton.GetVisualDescendants().OfType<TextBlock>().First();
            double[] narrower = [.. Enumerable.Range(0, 28).Select(step => 400.0 - (step * 10))];
            Dictionary<double, string> stood = [];
            List<string> wrong = [];
            (int titles, int views, int drag) = (0, 0, 0);
            foreach (double width in (double[])[.. narrower, .. narrower.Reverse()])
            {
                DragSide(window, width, drag++);
                double at = window.DockHost.ColumnDefinitions[1].ActualWidth;
                string stands = Stands(explorer);
                if (!stood.TryAdd(at, stands) && stood[at] != stands)
                {
                    wrong.Add($"{at:0} wide it stood [{stood[at]}] and, dragged back there, stands [{stands}]");
                }
                bool holds = Parts(HeaderOf(explorer)).Any(p => ShrinkingRow.GetHeldElsewhere(p) && Reachable(p));
                bool least = title.Bounds.Width <= ShrinkingRow.GetLeast(title) + 0.5;
                titles += Whole(title) ? 0 : 1;
                views += Reachable(view) && !Whole(view) ? 1 : 0;
                if ((!Whole(title) && holds) || (Reachable(view) && !Whole(view) && (holds || !least)))
                {
                    wrong.Add($"{at:0} wide it stands [{stands}], its title {(Whole(title) ? "whole" : "cut")}, its view's name {(Whole(view) ? "whole" : "cut")}");
                }
                if (titles == 1 && !Whole(title))
                {
                    Ui.Hover(title);
                    Ui.WaitFor(() => ToolTip.GetIsOpen(title), "the tip of the title cut short");
                    Assert.Equal(TrimmedTip.Parted(title.Text!), ToolTip.GetTip(title) as string);
                    Ui.Hover(window.EditorArea);
                    titles++;
                }
            }
            Assert.True(wrong.Count == 0 && titles > 1 && views > 0, $"With its title cut {titles} times and its view's name {views}, the Explorer's header gives way out of order: {string.Join("; ", wrong)}");
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
    }

    /// <summary>How a header stands: each of its parts by its name, where it is drawn, or gone.</summary>
    private static string Stands(ToolWindow tool) => string.Join(", ", Parts(HeaderOf(tool)).Where(p => p.IsVisible)
        .Select(p => $"{Name(p)} {(Reachable(p) ? $"{Placed(p, HeaderOf(tool)).X:0.#} to {Placed(p, HeaderOf(tool)).Right:0.#}" : "gone")}"));

    /// <summary>Whether a header's title is drawn whole, no word of it cut.</summary>
    private static bool Whole(TextBlock title) => title.IsEffectivelyVisible && title.TextLayout.TextLines.All(l => !l.HasCollapsed) && title.Bounds.Width >= title.TextLayout.Width - 0.5;

    /// <summary>Whether a header's part is drawn where a pointer finds it: shown, not gone whole, not see-through.</summary>
    private static bool Reachable(Control part) => part.IsEffectivelyVisible && part.Bounds.Width > 0.5 && part.IsHitTestVisible
        && part.GetSelfAndVisualAncestors().TakeWhile(v => v is not ToolbarRow).All(v => v.Opacity > 0 && (v is not Control c || c.IsHitTestVisible));

    /// <summary>A header's buttons drawn, by their tips, with their widths.</summary>
    private static string Buttons(ToolWindow tool) => string.Join(", ", Parts(HeaderOf(tool)).OfType<Button>().Where(Reachable).Select(b => $"{Name(b)} {b.Bounds.Width:0}"));

    /// <summary>What of a header's tabs a pointer cannot reach: a tab neither drawn nor listed by Hidden Tabs, Hidden Tabs drawn
    /// with no tab gone or hidden with one, or a tab gone that its menu does not open; each window whose tabs went behind
    /// it noted in <paramref name="folded"/>.</summary>
    private static List<string> TabsOutOfReach(MainWindow window, string id, Control tools, List<string> folded)
    {
        List<string> wrong = [];
        // Those its window shows (Problems' Hot Reload, say, only while it has something to say).
        ToggleButton[] tabs = [.. tools.GetVisualDescendants().OfType<ToggleButton>().Where(t => t.Classes.Contains(StyleClasses.PanelTab)
            && t.GetVisualAncestors().TakeWhile(a => a != tools).Prepend(t).All(v => v.IsVisible))];
        if (tabs.Length == 0)
        {
            return wrong;
        }
        if (tools.GetVisualDescendants().OfType<ShrinkingRow>().FirstOrDefault(r => r.HoldsTabs) is not { Lister: Button hidden } row)
        {
            return [$"{id}'s tabs stand in no row of a header's tabs, so none goes behind Hidden Tabs"];
        }
        ToggleButton[] gone = [.. tabs.Where(t => row.GoneWhole.Any(g => g == t || g.IsVisualAncestorOf(t)))];
        foreach (ToggleButton tab in tabs.Except(gone).Where(t => t.Bounds.Width < 0.5 || t.Opacity < 1))
        {
            wrong.Add($"{id}'s tab '{Said(tab)}' is neither drawn nor gone behind Hidden Tabs");
        }
        // A tab short of room goes whole, the open one staying whole while another stands beside it.
        ToggleButton[] standing = [.. tabs.Except(gone).Where(t => t.Bounds.Width >= 0.5)];
        foreach (ToggleButton tab in standing.Where(t => t.GetVisualDescendants().OfType<TextBlock>().Any(text => text.IsEffectivelyVisible && !Whole(text)) && (t.IsChecked != true || standing.Length > 1)))
        {
            wrong.Add($"{id}'s tab '{Said(tab)}' is drawn cut, where a tab short of room goes whole behind Hidden Tabs");
        }
        bool listing = hidden.Opacity > 0 && hidden.Bounds.Width > 0.5 && hidden.IsHitTestVisible;
        if (listing != gone.Length > 0)
        {
            wrong.Add($"{id}'s Hidden Tabs is {(listing ? "drawn" : "not drawn")} with {gone.Length} tabs gone");
            return wrong;
        }
        if (gone.Length > 0)
        {
            folded.Add(id);
        }
        foreach (ToggleButton tab in gone)
        {
            if (!row.GoneWhole.Any(g => g == tab || g.IsVisualAncestorOf(tab)))
            {
                // Another chosen from the menu before it left it room.
                continue;
            }
            string name = Said(tab);
            Ui.Click(hidden);
            ContextMenu? menu = window.GetVisualDescendants().OfType<ContextMenu>().FirstOrDefault(m => m.IsOpen);
            string[] listed = [.. menu?.Items.OfType<MenuItem>().Select(i => i.Header as string ?? string.Empty) ?? []];
            if (!listed.Contains(name))
            {
                wrong.Add($"{id}'s Hidden Tabs listed [{string.Join(", ", listed)}], not its tab '{name}' gone");
                menu?.Close();
                continue;
            }
            Ui.Choose(menu, name);
            if (tab.IsChecked != true || row.GoneWhole.Any(g => g == tab || g.IsVisualAncestorOf(tab)) || tab.Bounds.Width < 0.5)
            {
                wrong.Add($"{id}'s tab '{name}', chosen from Hidden Tabs, did not open there");
            }
        }
        return wrong;
    }

    /// <summary>A tab's words as it shows them: its name, and where what it stands for is.</summary>
    private static string Said(ToggleButton tab) => tab.Content as string
        ?? string.Join(" ", tab.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)));

    /// <summary>A window on the folder, with no C# language server, every header's Close shown as the Closed Tool Windows
    /// setting that takes a closed window off its stripe shows it, and the Terminal's shell the system's plain one.</summary>
    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        // Every window's header, whatever this folder's projects bring.
        Ui.ServeEveryWindow(window);
        window.ApplySettings(window.Settings with { ClosedToolWindows = ClosedToolWindows.LeaveStripe });
        window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
        Ui.Settle();
        Assert.True(window.ExplorerView.ViewSwitchButton.IsVisible, "The Explorer shows no view switch on a folder with a solution");
        return window;
    }

    /// <summary>Hides any open options menu and puts every tool window back in its default place and width.</summary>
    private static void ResetDock(MainWindow window)
    {
        window.DockHost.OpenOptions?.Hide();
        window.DockHost.RestoreDefault();
        Ui.Settle();
    }

    /// <summary>The left side dragged by its divider until it is <paramref name="width"/> wide, or as narrow as it goes,
    /// alternating vertical grip points so repeated drags on a clamped side stay distinct single drags.</summary>
    private static void DragSide(MainWindow window, double width, int step)
    {
        DockHost dock = window.DockHost;
        GridSplitter divider = Divider(dock, c => Grid.GetColumn(c) == 2);
        double offsetY = Math.Min(12, Math.Max(4, divider.Bounds.Height / 4));
        Point grip = Ui.Centre(divider, window) + new Point(3, (step & 1) == 0 ? -offsetY : offsetY);
        double side = dock.ColumnDefinitions[1].ActualWidth;
        Ui.Drag(window, grip, new Point(Math.Max(1, grip.X + width - side), grip.Y));
    }

    /// <summary>What is wrong with a header as it is drawn: a part shown (its title, its own tools, a button not gone whole)
    /// over another or past its edge, words or an icon cut by the part holding them, its title or Options gone, or its
    /// buttons not one pitch apart.</summary>
    private static List<string> Apart(Border header, string where)
    {
        List<string> wrong = [];
        Rect bounds = new(header.Bounds.Size);
        List<(string Name, Rect Place, Control Part)> shown = [.. Parts(header)
            .Where(p => p.IsVisible && !ShrinkingRow.HasGone(p) && p.Bounds.Width > 0.5)
            .Select(p => (Name(p), Placed(p, header), p))];
        if (!shown.Any(p => p.Part is TextBlock))
        {
            wrong.Add($"{where}: its title is gone");
        }
        if (!shown.Any(p => p.Name == DockingWords.Options.Shown))
        {
            wrong.Add($"{where}: its Options are gone");
        }
        foreach ((string name, Rect place, Control part) in shown)
        {
            if (place.X < -0.5 || place.Right > bounds.Right + 0.5)
            {
                wrong.Add($"{where}: {name} stands at {place}, past the header's {bounds}");
            }
            foreach (Control inside in part.GetVisualDescendants().OfType<Control>().Where(c => c is PathIcon or TextBlock && c.IsEffectivelyVisible && c.Bounds.Width > 0.5 && Drawn(c, part)))
            {
                Rect drawn = Clipped(inside, part, header);
                if (drawn.Width < 0.5)
                {
                    // Cut away whole at its row's end, nothing of it is drawn.
                    continue;
                }
                if (drawn.X < place.X - 0.5 || drawn.Right > place.Right + 0.5)
                {
                    wrong.Add($"{where}: {name}'s {inside.GetType().Name} at {drawn} is cut by {name} at {place}");
                }
            }
        }
        for (int i = 0; i < shown.Count; i++)
        {
            for (int j = i + 1; j < shown.Count; j++)
            {
                if (shown[i].Place.Intersect(shown[j].Place).Width > 0.5)
                {
                    wrong.Add($"{where}: {shown[i].Name} at {shown[i].Place} and {shown[j].Name} at {shown[j].Place} overlap");
                }
            }
        }
        double[] starts = [.. shown.Where(p => p.Part.Parent is Control row && DockPanel.GetDock(row) == Dock.Right).Select(p => p.Place.X).Order()];
        double[] pitches = [.. starts.Zip(starts.Skip(1), (a, b) => b - a)];
        if (pitches.Length > 0 && pitches.Max() - pitches.Min() > 0.5)
        {
            wrong.Add($"{where}: its buttons stand {string.Join(", ", pitches.Select(p => p.ToString("0.#")))} apart, not one pitch");
        }
        return wrong;
    }

    /// <summary>Whether a part's words or icon are drawn: nothing between it and the part is see-through (a tab gone behind
    /// Hidden Tabs, Hidden Tabs while none has).</summary>
    private static bool Drawn(Control inside, Control part) =>
        inside.GetSelfAndVisualAncestors().TakeWhile(v => v != part).All(v => v.Opacity > 0);

    /// <summary>Where a part's words or icon are drawn in the header: as far as a tab cut at its row's end is drawn, against
    /// Hidden Tabs, where one is.</summary>
    private static Rect Clipped(Control inside, Control part, Border header)
    {
        Rect drawn = Placed(inside, header);
        foreach (Visual clipping in inside.GetSelfAndVisualAncestors().TakeWhile(v => v != part).Where(v => v.Clip is not null))
        {
            drawn = drawn.Intersect(clipping.Clip!.Bounds.Translate((Vector)(clipping.TranslatePoint(default, header) ?? default)));
        }
        return drawn;
    }

    /// <summary>The header's parts: the title and its own tools at its start, its buttons at its end, in their order.</summary>
    private static IEnumerable<Control> Parts(Border header) =>
        header.GetVisualDescendants().OfType<ToolbarRow>().First().Children.OfType<ShrinkingRow>().OrderBy(r => DockPanel.GetDock(r) == Dock.Right).SelectMany(r => r.Children);

    private static string Name(Control part) => part switch
    {
        TextBlock title => $"the title '{title.Text}'",
        Button button when ToolTip.GetTip(button) is string tip => tip.Split(" (")[0],
        _ => "its own tools",
    };

    private static Rect Placed(Control control, Visual within) =>
        new(control.TranslatePoint(default, within) ?? throw new Xunit.Sdk.XunitException($"{control} is not laid out in the header"), control.Bounds.Size);

    /// <summary>Whether the dock's Options menu is open, opened from these Options.</summary>
    private static bool OpensFrom(DockHost dock, Button options) => dock.OpenOptions is { IsOpen: true } menu && menu.Target == options;

    private static Border HeaderOf(ToolWindow tool) =>
        PaneOf(tool).GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.ToolHeader));

    private static Button OptionsOf(ToolWindow tool) =>
        HeaderOf(tool).GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == DockingWords.Options.Shown);

    private static DockPanel PaneOf(ToolWindow tool) =>
        tool.Content.GetVisualAncestors().OfType<DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane));

    private static GridSplitter Divider(DockHost dock, Func<Control, bool> place) =>
        dock.Children.First(place).GetVisualDescendants().OfType<GridSplitter>().Single();
}
