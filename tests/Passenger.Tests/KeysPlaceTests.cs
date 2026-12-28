using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;

namespace Passenger.Tests;

/// <summary>The keys go where the person is: a popup closing gives them back to what had them as it opened, a tool
/// window's keys give it the keys, Escape in one gives them back to the editor, and the menu key opens a row's menu at
/// the row.</summary>
public sealed class KeysPlaceTests : IDisposable
{
    private readonly string folder = TestFolders.Create("keys-place-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Rename and Find Action opened from an Explorer row and closed by Escape give the row the keys back, so the
    /// next Down chooses the next row rather than moving the editor's caret.</summary>
    internal void A_popup_opened_from_an_Explorer_row_gives_the_row_the_keys_back_as_it_closes()
    {
        foreach (string name in (string[])["Alpha.txt", "Beta.txt", "Gamma.txt", "Delta.txt"])
        {
            TestFolders.Write(folder, name, $"{name}\nsecond line\n");
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("Alpha.txt");
        Ui.Settle();
        string text = window.EditorArea.Active!.Text.Snapshot.ToString();
        Ui.Run(window, AppActions.FocusExplorer);
        ExplorerNode first = window.ExplorerView.Selected ?? throw new Xunit.Sdk.XunitException("The Explorer chose no row as it took the keys");
        Assert.True(RowHasKeys(window, first), $"The Explorer's action left the keys on {Focused(window)}, not its chosen row {first.Name}");

        foreach (string action in (string[])[AppActions.Rename, AppActions.FindAction])
        {
            ExplorerNode was = window.ExplorerView.Selected!;
            Ui.Run(window, action);
            Assert.True(window.IsPopupOpen, $"{window.Actions[action]!.Title.English} on the Explorer's row {was.Name} opened no popup");
            Ui.Press(window, "ESCAPE");
            Assert.False(window.IsPopupOpen, $"Escape left {window.Actions[action]!.Title.English}'s popup open");
            Assert.True(RowHasKeys(window, was),
                $"{window.Actions[action]!.Title.English} closed by Escape gave the keys to {Focused(window)}, not back to the Explorer's row {was.Name} that had them");
            Ui.Press(window, "DOWN");
            ExplorerNode next = window.ExplorerView.Selected!;
            Assert.True(next != was && RowHasKeys(window, next),
                $"Down after {window.Actions[action]!.Title.English} closed did not choose the Explorer's next row: {next.Name} is chosen, {Focused(window)} has the keys");
            Assert.True(window.EditorArea.Active!.Text.Snapshot.ToString() == text, $"Down after {window.Actions[action]!.Title.English} closed went into the editor and changed Alpha.txt");
        }
        window.Close();
    }

    /// <summary>Each tool window's keys show it and give it the keys, its search or its list's chosen row first, so what
    /// is typed next goes to it rather than into the open file.</summary>
    internal void Each_tool_windows_keys_show_it_with_the_keys_inside_it()
    {
        TestFolders.Write(folder, "Notes.txt", "one\ntwo\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        // Every window's keys, whatever this folder's projects bring.
        Ui.ServeEveryWindow(window);
        window.OpenFile("Notes.txt");
        Ui.Settle();
        List<string> outside = [];
        foreach (Passenger.App.Docking.ToolWindow tool in window.DockHost.Windows.Where(w => w.Action is not null).ToList())
        {
            window.EditorArea.CodeEditor.Focus();
            Ui.Settle();
            if (AppActions.Keymap().ShortcutsFor(tool.Action!).Count > 0)
            {
                Ui.Run(window, tool.Action!);
            }
            else
            {
                Assert.True(window.Perform(tool.Action!), $"{tool.Title}'s action did not run");
                Ui.Settle();
            }
            TopLevel shownIn = TopLevel.GetTopLevel(tool.Content) ?? window;
            object? focused = shownIn.FocusManager?.GetFocusedElement();
            if (!tool.IsShown || focused is not Visual inside || (inside != tool.Content && !tool.Content.IsVisualAncestorOf(inside)))
            {
                outside.Add($"{tool.Title} ({(tool.IsShown ? "shown" : "not shown")}, the keys on {Describe(focused)})");
            }
        }
        Assert.True(outside.Count == 0, $"These tool windows' keys left the keys outside them, so what is typed next goes elsewhere: {string.Join("; ", outside)}");
        Assert.Equal("one\ntwo\n", window.EditorArea.Active!.Text.Snapshot.ToString());
        window.Close();
    }

    /// <summary>A tool window shown by a press takes the keys as its shortcut gives them, and one hidden by a press gives them
    /// to the editor, where the stripe's button kept them (#3555): by its stripe's button, its header's Hide, and under titled
    /// tabs its edge's or its place's tab. The keys of another window stay as one beside it is hidden, and an agent's press
    /// takes them to none.</summary>
    internal void A_press_that_shows_a_tool_window_gives_it_the_keys_and_one_that_hides_it_gives_them_to_the_editor()
    {
        TestFolders.Write(folder, "Notes.txt", "one\ntwo\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("Notes.txt");
        Ui.Settle();
        // Find's icon, which comes to the stripe once it is used.
        Ui.GiveEveryIcon(window);
        Passenger.App.Docking.DockHost dock = window.DockHost;
        List<string> wrong = [];
        foreach (string id in (string[])[ToolWindowIds.Structure, ToolWindowIds.Problems, ToolWindowIds.Find, ToolWindowIds.Tests, ToolWindowIds.Terminal])
        {
            window.EditorArea.CodeEditor.Focus();
            Assert.False(dock.IsShown(id), $"{id} was shown before its button was pressed");
            Ui.Click(Named(id));
            Holds(id, "its stripe button showed it");
            Ui.Click(Named(id));
            Assert.False(dock.IsShown(id), $"A second press on its stripe button left {id} shown");
            EditorHolds($"its stripe button hid {id}");
            Ui.Click(Named(id));
            if (id != ToolWindowIds.Terminal)
            {
                Ui.Press(window, "ESCAPE");
                EditorHolds($"Escape in {id} shown by its button");
                Ui.Click(Named(id));
                Ui.Click(Named(id));
                Holds(id, "its stripe button showed it again");
            }
            Ui.Click(HideOf(id));
            Assert.False(dock.IsShown(id), $"Its header's Hide left {id} shown");
            EditorHolds($"its header's Hide hid {id}");
        }

        Ui.Click(Named(ToolWindowIds.Problems));
        Ui.Run(window, AppActions.FocusExplorer);
        ExplorerNode row = window.ExplorerView.Selected!;
        Ui.Click(HideOf(ToolWindowIds.Problems));
        Assert.True(RowHasKeys(window, row), $"Hiding Problems by its header took the keys from the Explorer's row to {Focused(window)}");

        AgentAsks.Input(() => Ui.Click(Named(ToolWindowIds.Problems)));
        Assert.True(dock.IsShown(ToolWindowIds.Problems) && !dock[ToolWindowIds.Problems].Content.IsKeyboardFocusWithin, "An agent's press on Problems' button gave Problems the person's keys");
        dock.Hide(ToolWindowIds.Problems);

        window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
        Ui.Settle();
        // With no window of their place shown, its windows are named by tabs along the edge, each opening over the editor.
        foreach (Passenger.App.Docking.ToolWindow shown in dock.Windows.Where(w => w.IsShown && w.Anchor == dock[ToolWindowIds.Problems].Anchor).ToList())
        {
            dock.Hide(shown.Id);
        }
        Ui.Settle();
        window.EditorArea.CodeEditor.Focus();
        foreach (string id in (string[])[ToolWindowIds.Problems, ToolWindowIds.Find])
        {
            Ui.Click(EdgeTab(id));
            Assert.True(dock.Peeked == dock[id], $"{id}'s tab along the edge opened {dock.Peeked?.Id ?? "nothing"} over the editor");
            Holds(id, "its edge's tab opened it over the editor");
            Ui.Click(EdgeTab(id));
            Assert.False(dock.IsShown(id), $"A second press on its edge's tab left {id} shown");
            EditorHolds($"its edge's tab hid {id}");
        }
        dock.Show(ToolWindowIds.Problems);
        Ui.Settle();
        Ui.Click(Named(ToolWindowIds.Find));
        Holds(ToolWindowIds.Find, "its tab at its place's foot showed it");
        window.ApplySettings(new Passenger.App.Settings.AppSettings());
        window.Close();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));

        void Holds(string id, string why)
        {
            if (!dock.IsShown(id) || window.FocusManager?.GetFocusedElement() is not Visual focused || (focused != dock[id].Content && !dock[id].Content.IsVisualAncestorOf(focused)))
            {
                wrong.Add($"After {why}, {id} is {(dock.IsShown(id) ? "shown" : "not shown")} with the keys on {Describe(window.FocusManager?.GetFocusedElement())}");
            }
        }

        void EditorHolds(string why)
        {
            if (!window.EditorArea.CodeEditor.IsFocused)
            {
                wrong.Add($"After {why}, the keys are on {Describe(window.FocusManager?.GetFocusedElement())}, not the editor");
            }
        }

        // Its stripe's button, or under titled tabs its tab along an edge or at its place's foot.
        Control Named(string id) => dock.GetVisualDescendants().OfType<Control>().First(c => c is Avalonia.Controls.Primitives.ToggleButton or Border && Equals(c.Tag, id) && c.IsEffectivelyVisible);

        Control EdgeTab(string id) => dock.GetVisualDescendants().OfType<Border>().First(b => Equals(b.Tag, id) && b.IsEffectivelyVisible
            && b.GetVisualAncestors().OfType<Border>().Any(a => a.Classes.Contains(StyleClasses.EdgeTabs)));

        Button HideOf(string id) => dock[id].Content.GetVisualAncestors().OfType<DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane)).GetVisualDescendants().OfType<Button>()
            .First(b => b.Name == AppActions.HideToolWindow && b.IsEffectivelyVisible);
    }

    /// <summary>The Terminal chosen where windows are listed, by the Switcher, More Tool Windows, View's list, Tools and Find
    /// Action, shows with the keys though it had them (#3784): its shortcut and its icon alone hide it.</summary>
    internal void The_terminal_chosen_in_a_list_shows_whatever_had_the_keys_and_its_shortcut_and_icon_alone_hide_it()
    {
        TestFolders.Write(folder, "Notes.txt", "one\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("Notes.txt");
        Func<bool> byHand = NativeMenus.ChosenByHand;
        Passenger.App.Docking.DockHost dock = window.DockHost;
        try
        {
            NativeMenus.ChosenByHand = () => true;
            (string From, Action Choose)[] lists =
            [
                ("the Switcher", () =>
                {
                    Assert.True(window.Perform(AppActions.Switcher));
                    Ui.Settle();
                    Passenger.App.Navigation.SwitcherPopup switcher = Assert.IsType<Passenger.App.Navigation.SwitcherPopup>(window.Popup);
                    switcher.Query = ToolWindowTitles.Terminal.Shown;
                    Ui.Settle();
                    Ui.Press(window, "ENTER");
                }),
                ("More Tool Windows", () => Passenger.App.Docking.ToolWindowRows.Of(dock).Single(r => r.Window.Id == ToolWindowIds.Terminal).Choose()),
                ("macOS's View | Tool Windows", () => Native(Ui.Submenu(Ui.Submenu(window.MenuBar, "View"), MainMenu.ToolWindows), ToolWindowTitles.Terminal.Shown)),
                ("macOS's Tools", () => Native(Ui.Submenu(window.MenuBar, "Tools"), ToolWindowTitles.Terminal.Shown)),
                ("Find Action", () => Assert.True(window.Perform(AppActions.ShowTerminal))),
            ];
            foreach ((string from, Action choose) in lists)
            {
                foreach (bool inside in (bool[])[false, true])
                {
                    if (inside)
                    {
                        window.TerminalPanel.View.Focus();
                    }
                    else
                    {
                        dock.Hide(ToolWindowIds.Terminal);
                        window.EditorArea.CodeEditor.Focus();
                    }
                    Ui.Settle();
                    choose();
                    Ui.Settle();
                    Assert.True(dock.IsShown(ToolWindowIds.Terminal) && window.TerminalPanel.View.IsFocused,
                        $"The Terminal chosen from {from} with the keys {(inside ? "in it" : "in the editor")} is {(dock.IsShown(ToolWindowIds.Terminal) ? "shown without them" : "hidden")}");
                }
            }
            Ui.Run(window, AppActions.ShowTerminal);
            Assert.False(dock.IsShown(ToolWindowIds.Terminal), "The Terminal's shortcut pressed in it left it shown");
            Ui.Run(window, AppActions.ShowTerminal);
            Assert.True(dock.IsShown(ToolWindowIds.Terminal), "The Terminal's shortcut did not show it again");
            NativeMenus.ChosenByHand = () => false;
            Native(Ui.Submenu(window.MenuBar, "Tools"), ToolWindowTitles.Terminal.Shown);
            Ui.Settle();
            Assert.False(dock.IsShown(ToolWindowIds.Terminal), "The Terminal's shortcut, which macOS's bar takes first, left it shown");
        }
        finally
        {
            NativeMenus.ChosenByHand = byHand;
            window.Close();
        }

        static void Native(NativeMenu menu, string title) =>
            menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == title).Command!.Execute(null);
    }

    /// <summary>A drag of any edge, the Explorer's, the Terminal's and the line between two editors, leaves the keys in the
    /// code or the shell they were in (#3573); the edge is still a stop of Tab the arrows move.</summary>
    internal void A_drag_of_a_panels_edge_leaves_the_keys_where_they_were()
    {
        TestFolders.Write(folder, "Notes.txt", "one\ntwo\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("Notes.txt");
        Assert.True(window.Perform(AppActions.SplitRight), "Split Right did not run");
        Ui.Settle();
        Ui.Run(window, AppActions.ShowTerminal);
        GridSplitter[] edges = [.. window.GetVisualDescendants().OfType<GridSplitter>().Where(s => s.IsEffectivelyVisible && s.IsEffectivelyEnabled)];
        Assert.True(edges.Length >= 3, $"The Explorer, the Terminal and two editors shown have {edges.Length} edges to drag between them");
        List<string> wrong = [];
        foreach (Control holder in (Control[])[window.EditorArea.CodeEditor, window.TerminalPanel.View])
        {
            foreach (GridSplitter edge in edges)
            {
                holder.Focus();
                Point from = Ui.Centre(edge, window);
                bool across = edge.ResizeDirection == GridResizeDirection.Columns;
                Ui.Drag(window, from, from + (across ? new Vector(-24, 0) : new Vector(0, -24)));
                if (Math.Abs(across ? Ui.Centre(edge, window).X - from.X : Ui.Centre(edge, window).Y - from.Y) < 8)
                {
                    wrong.Add($"A drag of the edge at {from} did not move it");
                }
                if (!holder.IsFocused)
                {
                    wrong.Add($"A drag of the edge at {from} took the keys from {holder.GetType().Name} to {Describe(window.FocusManager?.GetFocusedElement())}");
                }
            }
        }
        Assert.True(edges[0].Focus(Avalonia.Input.NavigationMethod.Tab) && edges[0].IsFocused, "An edge no longer takes the keys as by Tab, so nobody without a mouse can move it");
        window.Close();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>Escape in a tool window with nothing of its own to cancel gives the editor the keys, the window still shown;
    /// a search with words in it takes Escape for itself first.</summary>
    internal void Escape_in_a_tool_window_gives_the_editor_the_keys_with_the_window_still_shown()
    {
        TestFolders.Write(folder, "Notes.txt", "one\ntwo\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("Notes.txt");
        Ui.Settle();
        Ui.Run(window, AppActions.FocusExplorer);
        Assert.True(RowHasKeys(window, window.ExplorerView.Selected!), $"The Explorer's action left the keys on {Focused(window)}");
        Ui.Press(window, "ESCAPE");
        Assert.True(window.EditorArea.CodeEditor.IsFocused, $"Escape in the Explorer left the keys on {Focused(window)}, not the editor");
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Explorer), "Escape in the Explorer hid it, where only Shift+Escape hides a tool window");

        Ui.Run(window, AppActions.ShowTests);
        TextBox search = Assert.IsType<TextBox>(window.FocusManager?.GetFocusedElement());
        search.Text = "Sums";
        Ui.Press(window, "ESCAPE");
        Assert.True(search.Text == string.Empty && search.IsFocused, "Escape in the Unit Tests' search with words in it did not empty it first, keeping the keys");
        Ui.Press(window, "ESCAPE");
        Assert.True(window.EditorArea.CodeEditor.IsFocused, $"Escape in the Unit Tests' empty search with no test to go to left the keys on {Focused(window)}, not the editor");
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Tests), "Escape in the Unit Tests window hid it");
        window.Close();
    }

    /// <summary>The menu key (Shift+F10) opens a row's menu under the chosen row, its frame's corner at the row's bottom
    /// left, in the Explorer and in a tool window's list, wherever the pointer is, so a person at the keys finds it where
    /// they are.</summary>
    internal void The_menu_key_opens_a_rows_menu_under_the_chosen_row_wherever_the_pointer_is()
    {
        foreach (string name in (string[])["Alpha.txt", "Beta.txt", "Gamma.txt"])
        {
            TestFolders.Write(folder, name, $"{name}\nsecond line\n");
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("Beta.txt");
        Ui.Settle();
        Ui.Run(window, AppActions.ToggleBookmark);
        // Over the toolbar, far from every row.
        window.MouseMove(new Point(window.Bounds.Width - 300, 20), Avalonia.Input.RawInputModifiers.None);

        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Press(window, "DOWN");
        Control explorerRow = window.FocusManager?.GetFocusedElement() as Control ?? throw new Xunit.Sdk.XunitException("No Explorer row has the keys");
        Ui.Run(window, AppActions.ShowContextMenu);
        ContextMenu explorerMenu = window.ExplorerView.OpenMenu ?? throw new Xunit.Sdk.XunitException("Shift+F10 on an Explorer row opened no menu");
        Assert.True(Under(explorerMenu, explorerRow, out string explorerOff), $"Shift+F10 opened the Explorer row's menu {explorerOff}");
        explorerMenu.Close();
        Ui.Settle();

        Ui.Run(window, AppActions.ShowBookmarks);
        Control bookmarkRow = window.FocusManager?.GetFocusedElement() as Control ?? throw new Xunit.Sdk.XunitException("No Bookmarks row has the keys");
        ListBox bookmarks = bookmarkRow.FindAncestorOfType<ListBox>() ?? throw new Xunit.Sdk.XunitException($"The Bookmarks window's keys went to {Describe(bookmarkRow)}, not a row");
        Ui.Run(window, AppActions.ShowContextMenu);
        ContextMenu bookmarkMenu = bookmarks.ContextMenu is { IsOpen: true } open ? open : throw new Xunit.Sdk.XunitException("Shift+F10 on a bookmark opened no menu");
        Assert.True(Under(bookmarkMenu, bookmarkRow, out string bookmarkOff), $"Shift+F10 opened a bookmark's menu {bookmarkOff}");
        bookmarkMenu.Close();
        Ui.Settle();
        window.Close();

        static bool Under(ContextMenu menu, Control row, out string off)
        {
            PixelPoint menuAt = menu.GetVisualDescendants().OfType<Border>().First(b => b.BoxShadow.Count > 0).PointToScreen(default);
            PixelPoint rowAt = row.PointToScreen(new Point(0, row.Bounds.Height));
            double pixel = TopLevel.GetTopLevel(row)!.RenderScaling;
            off = $"with its frame at {menuAt}, where the chosen row's bottom left is at {rowAt}";
            return Math.Abs(menuAt.X - rowAt.X) <= 2 * pixel && Math.Abs(menuAt.Y - rowAt.Y) <= 2 * pixel;
        }
    }

    /// <summary>The menu key, pressed and let go, and Shift+F10, held until it repeats and let go, each open the menu of what
    /// has the keys and leave it open, in every kind of place: the editor, a row of a tree and of a list, a tab's button, a
    /// tool window's button, a text field, and a dialog's field and list, which no keymap of the window's reaches. The menu's
    /// first item that can run has the keys, and Escape gives them back to what had them.</summary>
    internal void The_menu_key_and_ShiftF10_open_the_menu_of_whatever_has_the_keys_its_first_item_taking_them_and_Escape_giving_them_back()
    {
        TestFolders.Write(folder, "Alpha.txt", "first\nsecond\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("Alpha.txt");
        Ui.Settle();
        Ui.Run(window, AppActions.ToggleBookmark);
        ListBox listed = new() { ItemsSource = new[] { "one", "two" }, SelectedIndex = 1 };
        Passenger.App.ToolWindows.ListMenus.Attach(listed, () => [Passenger.App.ToolWindows.ListMenus.Item("Greyed", () => { }, "why"), Passenger.App.ToolWindows.ListMenus.Item("Runs", () => { })]);
        Window dialog = new() { Width = 400, Height = 300, Content = new StackPanel { Children = { new TextBox { Name = "Field", Text = "words" }, listed } } };
        dialog.Show(window);
        Ui.Settle();
        List<string> wrong = [];
        foreach ((string place, TopLevel shown, Action take) in ((string, TopLevel, Action)[])
        [
            ("the editor", window, () => window.EditorArea.CodeEditor.Focus()),
            ("an Explorer row", window, () => Ui.Run(window, AppActions.FocusExplorer)),
            ("a bookmark's row", window, () => Ui.Run(window, AppActions.ShowBookmarks)),
            ("the \u00d7 of the file's tab", window, () => window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains(StyleClasses.TabClose)).Focus()),
            ("a tool window's button", window, () => window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(b => b.Tag is ToolWindowIds.Explorer && b.IsEffectivelyVisible).Focus()),
            ("the Find bar's field", window, () =>
            {
                window.EditorArea.CodeEditor.Focus();
                Ui.Run(window, AppActions.Find);
            }),
            ("a dialog's field", dialog, () =>
            {
                TextBox field = dialog.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "Field");
                field.Focus();
                field.CaretIndex = field.Text!.Length;
            }),
            ("a dialog's list", dialog, () => listed.ContainerFromIndex(1)!.Focus()),
        ])
        {
            foreach (string keys in (string[])["CONTEXT_MENU", "shift F10"])
            {
                take();
                Ui.Settle();
                object? had = shown.FocusManager?.GetFocusedElement();
                Passenger.Editor.Keystroke stroke = Passenger.Editor.Keystroke.Parse(keys);
                Avalonia.Input.RawInputModifiers held = (Avalonia.Input.RawInputModifiers)stroke.Modifiers;
                for (int presses = keys == "CONTEXT_MENU" ? 1 : 3; presses > 0; presses--)
                {
                    Ui.RawKeyPress(shown, stroke.Key, held, Avalonia.Input.PhysicalKey.None, null);
                    Ui.Settle();
                }
                Ui.RawKeyRelease(shown, stroke.Key, held, Avalonia.Input.PhysicalKey.None, null);
                Ui.Settle();
                MenuBase[] open = Menus(shown);
                if (open.Length != 1)
                {
                    wrong.Add($"{keys} on {place} ({Describe(had)}) left {open.Length} menus open");
                    continue;
                }
                MenuItem? first = open[0].Items.OfType<MenuItem>().FirstOrDefault(i => i.IsEffectivelyEnabled);
                if (first is null || shown.FocusManager?.GetFocusedElement() != first)
                {
                    wrong.Add($"{keys} on {place} left the keys on {Describe(shown.FocusManager?.GetFocusedElement())}, not on its menu's first item, {first?.Header ?? "of which it has none"}");
                }
                else if (!first.Classes.Contains(":focus-visible"))
                {
                    wrong.Add($"{keys} on {place} gave its menu's first item, {first.Header}, the keys with no ring to show it");
                }
                if (had is TextBox typed && OffCaret(open[0], typed) is { } off)
                {
                    wrong.Add($"{keys} on {place} opened its menu {off}");
                }
                Ui.Press(shown, "ESCAPE");
                object? now = shown.FocusManager?.GetFocusedElement();
                if (Menus(shown).Length > 0 || now != had)
                {
                    wrong.Add($"Escape in the menu {keys} opened on {place} {(Menus(shown).Length > 0 ? "left it open" : $"gave the keys to {Describe(now)}, not back to {Describe(had)}")}");
                }
            }
        }
        dialog.Close();
        window.Close();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));

        static MenuBase[] Menus(TopLevel shown) => [.. shown.GetVisualDescendants().OfType<MenuBase>().Where(m => m.IsEffectivelyVisible)];

        static string? OffCaret(MenuBase menu, TextBox field)
        {
            Avalonia.Controls.Presenters.TextPresenter text = field.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().First();
            PixelPoint caret = text.PointToScreen(text.TextLayout.HitTestTextPosition(field.CaretIndex).BottomLeft);
            PixelPoint frame = menu.GetVisualDescendants().OfType<Border>().First(b => b.BoxShadow.Count > 0).PointToScreen(default);
            double pixel = TopLevel.GetTopLevel(field)!.RenderScaling;
            return Math.Abs(frame.X - caret.X) <= 2 * pixel && Math.Abs(frame.Y - caret.Y) <= 2 * pixel ? null : $"with its frame at {frame}, where the caret's foot is at {caret}";
        }
    }

    private static string Describe(object? focused) => focused switch
    {
        null => "nothing",
        Control { Name: { Length: > 0 } name } control => $"{control.GetType().Name} {name}",
        Control control => $"{control.GetType().Name} in {control.FindAncestorOfType<ListBox>()?.GetType().Name ?? control.GetVisualParent()?.GetType().Name}",
        _ => focused.GetType().Name,
    };

    /// <summary>Whether the Explorer's container of a row has the keys.</summary>
    private static bool RowHasKeys(MainWindow window, ExplorerNode row)
    {
        ListBox rows = window.ExplorerView.GetVisualDescendants().OfType<ListBox>().First(l => l.Name == "Rows");
        return window.FocusManager?.GetFocusedElement() is Control focused && focused == rows.ContainerFromItem(row);
    }

    private static string Focused(MainWindow window) => window.FocusManager?.GetFocusedElement() switch
    {
        null => "nothing",
        Control { DataContext: ExplorerNode node } => $"the Explorer's row {node.Name}",
        object other => other.GetType().Name,
    };
}
