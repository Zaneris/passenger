using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Testing;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>The rule every menu's words are held to: a title and its keys are never cut in any language, and a name in a menu
/// gives way first. A change of words can break it anywhere, so it runs with the rules.</summary>
[AboutMacOS]
public sealed class MenuWidthRulesTests : MenuRig
{
    /// <summary>Every kind of menu is as wide as its own words and keys need, a name in it giving way, in every language and in
    /// the smallest window, as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public void Every_menu_is_wide_enough_for_its_words_and_keys_in_every_language()
    {
        Flow.StepApart<MenuWidthRulesTests>("every kind of menu stops at one width for a name its words giving way inside it and stands wider for the menus own words", t => t.Every_kind_of_menu_stops_at_one_width_for_a_name_its_words_giving_way_inside_it_and_stands_wider_for_the_menus_own_words());
        Flow.StepApart<MenuWidthRulesTests>("items naming one long test keep their own words in every language and none is cut beside room", t => t.Items_naming_one_long_test_keep_their_own_words_in_every_language_and_none_is_cut_beside_room());
        Flow.StepApart<MenuWidthRulesTests>("no menu of the main menu cuts a title or its keys in any language in the smallest window", t => t.No_menu_of_the_main_menu_cuts_a_title_or_its_keys_in_any_language_in_the_smallest_window());
        Flow.StepApart<MenuWidthRulesTests>("a menu in less room than its words and keys need ends its keys before a title", t => t.A_menu_in_less_room_than_its_words_and_keys_need_ends_its_keys_before_a_title());
    }

    /// <summary>Every kind of menu, a context menu (the editor's, a list's), a menu flyout (a widget's, a run icon's, the
    /// main menu's) and a submenu of each, stops at the one width for an item holding a name (Shell.axaml's
    /// Passenger.MenuWidth), the name giving way inside its frame (MenuTrimming) with nothing cut at its edge, and stands
    /// wider where an item's own words and keys need it, both whole.</summary>
    private void Every_kind_of_menu_stops_at_one_width_for_a_name_its_words_giving_way_inside_it_and_stands_wider_for_the_menus_own_words()
    {
        MainWindow window = OpenOne();
        try
        {
            double named = (double)window.FindResource(TokenKeys.MenuWidth)!;
            string name = string.Concat(Enumerable.Repeat("A_long_name_", 12));
            Words words = TestingWords.RunNamedUntilFailure(name);
            CodeEditor editor = window.EditorArea.CodeEditor;
            List<string> wrong = [];
            foreach (bool wide in (bool[])[false, true])
            {
                ContextMenu context = new() { ItemsSource = Items(wide).Append(Holding(wide)).ToArray() };
                context.Open(editor);
                Ui.Settle();
                Holds("A context menu", context, wide);
                Holds("A context menu's submenu", Submenu(context.Items.OfType<MenuItem>().Last()), wide);
                context.Close();
                Ui.Settle();
                MenuFlyout flyout = new() { ItemsSource = Items(wide).Append(Holding(wide)).ToArray() };
                flyout.ShowAt(editor);
                Ui.Settle();
                Holds("A menu flyout", window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().First(p => p.IsEffectivelyVisible), wide);
                Holds("A menu flyout's submenu", Submenu(flyout.ItemsSource!.OfType<MenuItem>().Last()), wide);
                flyout.Hide();
                Ui.Settle();
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));

            // An item of a long name, and with it, wide, one of the menu's own words with the longest keys a keymap gives.
            MenuItem[] Items(bool wide) => wide ? [Naming(words), OwnItem()] : [Naming(words)];

            MenuItem Holding(bool wide) => new() { Header = "More", ItemsSource = Items(wide) };

            void Holds(string what, Control menu, bool wide)
            {
                MenuRows rows = menu.GetVisualDescendants().OfType<MenuRows>().First();
                MenuItem[] items = [.. rows.Children.OfType<MenuItem>()];
                string shown = Shown(Title(items[0]));
                if (wide ? rows.Bounds.Width <= named : Math.Abs(rows.Bounds.Width - named) > 1)
                {
                    wrong.Add($"{what} {(wide ? "with an item of its own words and long keys" : "of a long name")} stands {rows.Bounds.Width:0.#} wide, where a name alone takes {named:0.#}");
                }
                if (!GivesWayInItsName(shown, words, name))
                {
                    wrong.Add($"{what} shows its long item as '{shown}', where its name gives way inside the menu's width and the words after it stand whole");
                }
                wrong.AddRange(items.Skip(1).SelectMany(item => new[] { Title(item), Keys(item) }).Where(Cut).Select(text => $"{what} ends its own words '{text!.Text}' as '{Shown(text)}' with the window {window.Width} wide"));
                wrong.AddRange(LayoutFaults.Of(window, menu, what));
            }
        }
        finally
        {
            window.Close();
        }

        static Control Submenu(MenuItem item)
        {
            item.Open();
            Ui.Settle();
            return item.GetVisualDescendants().OfType<Popup>().Single().Child!;
        }
    }

    /// <summary>The editor's three items for the test at its caret, Run, Debug and Run Until Failure, in every carried language,
    /// whichever quotes it writes round a name and whichever side of it its words stand: a name longer than the menu gives way
    /// inside itself alone, so the three stay told apart, and one that fits in the menu, wide for another item's keys, stands
    /// whole over the room those keys have beside other items (#3458).</summary>
    private void Items_naming_one_long_test_keep_their_own_words_in_every_language_and_none_is_cut_beside_room()
    {
        Border asked = new() { Background = Brushes.Transparent };
        Window window = new() { Width = 1000, Height = 300, Content = asked };
        window.Show();
        List<string> wrong = [];
        try
        {
            foreach (UiLanguage language in (UiLanguage[])[UiLanguage.English, .. LanguageSetting.Carried.Select(c => UiLanguage.Of(c.Name, LanguageSetting.Carried)!)])
            {
                UiLanguage.Put(language);
                foreach (bool beside in (bool[])[false, true])
                {
                    string name = beside ? "A_bigger_tank_lasts_longer" : string.Concat(Enumerable.Repeat("A_long_name_", 12));
                    Words[] words = [TestingWords.RunNamed(name), TestingWords.DebugNamed(name), TestingWords.RunNamedUntilFailure(name)];
                    MenuItem[] naming = [.. words.Select(Naming)];
                    ContextMenu menu = new() { ItemsSource = beside ? [.. naming, OwnItem(ActionTitles.CodeCleanup)] : naming };
                    menu.Open(asked);
                    Ui.Settle();
                    wrong.AddRange(naming.Zip(words).Where(item => beside ? Cut(Title(item.First)) : !GivesWayInItsName(Shown(Title(item.First)), item.Second, name))
                        .Select(item => $"{language.Tag} shows '{item.Second.Shown}' as '{Shown(Title(item.First))}' in a menu {menu.GetVisualDescendants().OfType<MenuRows>().First().Bounds.Width:0} wide"));
                    menu.Close();
                    Ui.Settle();
                }
            }
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            window.Close();
        }
        Assert.True(wrong.Count == 0, $"A test's items lose the words that tell them apart, or are cut beside room to spare: {string.Join("; ", wrong)}");
    }

    private static MenuItem Naming(Words words) => new() { [ShownWords.HeaderProperty] = words };

    /// <summary>Whether words shown cut keep all that stands before and after the name they hold, the name alone giving way.</summary>
    private static bool GivesWayInItsName(string shown, Words words, string name)
    {
        string whole = words.Shown;
        int at = whole.IndexOf(name, StringComparison.Ordinal);
        return shown.Length < whole.Length && shown.Contains('…', StringComparison.Ordinal)
            && shown.StartsWith(whole[..at], StringComparison.Ordinal) && shown.EndsWith(whole[(at + name.Length)..], StringComparison.Ordinal);
    }

    /// <summary>The menus of the main menu, opened from its button in each carried language and in the pseudo-locale, whose
    /// words are 40% longer: every title and every shortcut stands whole in the smallest window (#3458).</summary>
    private void No_menu_of_the_main_menu_cuts_a_title_or_its_keys_in_any_language_in_the_smallest_window()
    {
        MainWindow.SystemMenuBar = false;
        MainWindow window = OpenOne();
        List<string> wrong = [];
        int widest = 0;
        try
        {
            window.Width = MainWindow.SmallestWidth;
            foreach (string tag in LanguageSetting.Carried.Select(c => c.Name).Append(UiLanguage.PseudoTag))
            {
                UiLanguage.Put(UiLanguage.Of(tag, LanguageSetting.Carried)!);
                Ui.Settle();
                ClickOpen(window, "MenuButton");
                foreach (MenuItem menu in window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().First(p => p.IsEffectivelyVisible).Items.OfType<MenuItem>().ToList())
                {
                    menu.Open();
                    Ui.Settle();
                    MenuRows rows = menu.GetVisualDescendants().OfType<Popup>().Single().Child!.GetVisualDescendants().OfType<MenuRows>().First();
                    widest = Math.Max(widest, (int)rows.Bounds.Width);
                    wrong.AddRange(rows.Children.OfType<MenuItem>().Where(item => !MenuRows.HoldsName(item) && (Cut(Title(item)) || Cut(Keys(item))))
                        .Select(item => $"{tag} {menu.Header}, {rows.Bounds.Width:0} wide, shows '{Shown(Title(item))}' with '{(Keys(item) is { } keys ? Shown(keys) : "no keys")}'"));
                    menu.Close();
                }
                CloseMainMenu(window);
            }
            double named = (double)window.FindResource(TokenKeys.MenuWidth)!;
            Assert.True(widest > named, $"The widest menu stands {widest} wide in every language, within what a name alone takes ({named:0}), so none was seen to grow for its own words");
            Assert.True(wrong.Count == 0, $"{wrong.Count} menu items are cut short with the window {window.Width} wide: {string.Join("; ", wrong.Take(20))}");
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            Ui.Settle();
            MainWindow.SystemMenuBar = OperatingSystem.IsMacOS();
            window.Close();
        }
    }

    /// <summary>A menu in a window narrower than its words and keys: the keys end in an ellipsis with every title whole, and
    /// a title only once the keys have no room left; as the window widens both stand whole again.</summary>
    private void A_menu_in_less_room_than_its_words_and_keys_need_ends_its_keys_before_a_title()
    {
        Border asked = new() { Background = Brushes.Transparent };
        Window window = new() { Width = 900, Height = 300, Content = asked };
        window.Show();
        try
        {
            List<string> wrong = [];
            double whole = 0;
            foreach ((double less, bool keysCut, bool titleCut) in ((double, bool, bool)[])[(0, false, false), (30, true, false), (400, true, true), (0, false, false)])
            {
                window.Width = less == 0 ? 900 : whole - less;
                Ui.Settle();
                ContextMenu menu = new() { ItemsSource = new[] { OwnItem(), new MenuItem { Header = "One.cs" } } };
                menu.Open(asked);
                Ui.Settle();
                MenuItem item = menu.Items.OfType<MenuItem>().First();
                Rect frame = Placed(window, menu.GetVisualDescendants().OfType<Border>().First(b => b.BoxShadow.Count > 0));
                whole = less == 0 ? frame.Width + menu.Margin.Left + menu.Margin.Right : whole;
                if (Cut(Keys(item)) != keysCut || Cut(Title(item)) != titleCut || frame.Left < -0.5 || frame.Right > window.Width + 0.5)
                {
                    wrong.Add($"in a window {window.Width:0} wide the menu, at {frame}, shows '{Shown(Title(item))}' with '{Shown(Keys(item)!)}'");
                }
                menu.Close();
                Ui.Settle();
            }
            Assert.True(wrong.Count == 0, $"Of an item's keys and its title, the keys give way first and only for want of room: {string.Join("; ", wrong)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An item of the IDE's own words, a sentence of them unless given, with the longest keys a keymap gives.</summary>
    private static MenuItem OwnItem(Words? words = null) => new()
    {
        [ShownWords.HeaderProperty] = words ?? Refusals.SolutionAnalysisOff,
        InputGesture = new KeyGesture(Key.F11, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift | KeyModifiers.Meta),
    };

    private static TextBlock? Keys(MenuItem item) => item.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "PART_InputGestureText" && t.IsEffectivelyVisible);

    /// <summary>Whether words end in an ellipsis, or have no room even for that.</summary>
    private static bool Cut(TextBlock? words) => words is { Text.Length: > 0 } && (words.TextLayout.TextLines.Any(line => line.HasCollapsed) || string.IsNullOrWhiteSpace(Shown(words)));
}
