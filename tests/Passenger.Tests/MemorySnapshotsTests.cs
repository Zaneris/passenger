using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Profiling;
using Passenger.App.Settings;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.Tests;

/// <summary>Memory snapshots, from the profiler window: two snapshots of a run compared object by object (new, dead and
/// survived, however the GC moved what lived on), a type's objects opened to the shortest paths that keep them from the
/// GC roots with each root's kind and what they retain, and a heap of a million objects read, compared and opened; only
/// the newest three keep their objects, a program that ends as it is snapshot is said to have ended, one that ends in the
/// snapshot's own full collection leaves the snapshot taken, a snapshot given up leaves no dump behind, and a hardened
/// program on macOS is snapshot from its runtime's own heap dump.</summary>
[AboutMacOS]
public sealed class MemorySnapshotsTests : IClassFixture<MemorySnapshotsTests.Fixtures>, IDisposable
{
    private readonly string folder = TestFolders.Create("memory-");
    private readonly Apps apps;
    private readonly Eleven eleven;

    public MemorySnapshotsTests(Fixtures fixtures)
    {
        apps = fixtures.Apps;
        eleven = fixtures.Eleven;
        apps.Reset();
        eleven.Reset();
    }

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Two snapshots compared show the objects made, collected and survived; a type's objects open to their
    /// shortest paths from the roots with what they retain; a heap of a million objects is read, compared and opened;
    /// a program on .NET 11 lists its objects and the static keeping them.</summary>
    [AvaloniaFact]
    public void A_memory_snapshot_is_read_compared_and_opened_to_what_keeps_each_type()
    {
        MainWindow window = Ui.OpenFolder(apps.Folder, width: 1400, height: 900, languageServer: false, autosaves: false);
        try
        {
            Flow.Step("two snapshots compared show the objects made and collected between them and those the GC moved as survived", () =>
            {
                Two_snapshots_compared_show_the_objects_made_and_collected_between_them_and_those_the_GC_moved_as_survived(window);
                ResetWindow(window);
            });
            Flow.Step("a type's objects open to their shortest paths from the roots with each root's kind and what they retain", () =>
            {
                Ui.SwitchFolder(window, apps.Folder, "the profiler project to reopen");
                A_types_objects_open_to_their_shortest_paths_from_the_roots_with_each_roots_kind_and_what_they_retain(window);
                ResetWindow(window);
            });
            Flow.Step("a heap of a million objects is read compared and opened", () =>
            {
                Ui.SwitchFolder(window, apps.Folder, "the profiler project to reopen");
                A_heap_of_a_million_objects_is_read_compared_and_opened(window);
                ResetWindow(window);
            });
            Flow.Step("a memory snapshot of a program on dotnet 11 lists its objects and the static that keeps them", () =>
            {
                Ui.SwitchFolder(window, eleven.Folder, "the .NET 11 profiler project to open");
                A_memory_snapshot_of_a_program_on_dotnet_11_lists_its_objects_and_the_static_that_keeps_them(window);
            });
        }
        finally
        {
            window.Profiling?.Kill();
            window.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>A snapshot writes nothing into a program's output; past three the oldest lets go of its objects, and
    /// Delete and the folder's end let go of the rest; a program that ends as its snapshot is taken, or in its full
    /// collection, is said or leaves the snapshot taken; an agent's snapshot given up as its dump is written leaves no
    /// dump.</summary>
    [AvaloniaFact]
    public void A_memory_snapshot_leaves_its_program_as_it_was_and_lets_go_of_what_it_no_longer_keeps()
    {
        MainWindow window = Ui.OpenFolder(apps.Folder, width: 1400, height: 900, languageServer: false, autosaves: false);
        try
        {
            Flow.Step("a memory snapshot writes nothing into the output of a program that echoes its input byte for byte", () =>
            {
                A_memory_snapshot_writes_nothing_into_the_output_of_a_program_that_echoes_its_input_byte_for_byte(window);
                ResetWindow(window);
            });
            Flow.Step("past three snapshots the oldest lets go of its objects which a comparison names and Delete and the folder's end let go of the rest", () =>
            {
                Ui.SwitchFolder(window, apps.Folder, "the profiler project to reopen");
                Past_three_snapshots_the_oldest_lets_go_of_its_objects_which_a_comparison_names_and_Delete_and_the_folders_end_let_go_of_the_rest(window);
                ResetWindow(window);
            });
            Flow.Step("a memory snapshot of a program that ends as it is taken says the program ended", () =>
            {
                Ui.SwitchFolder(window, apps.Folder, "the profiler project to reopen");
                A_memory_snapshot_of_a_program_that_ends_as_it_is_taken_says_the_program_ended(window);
                ResetWindow(window);
            });
            Flow.Step("a program that ends in its snapshot's full collection leaves the snapshot taken", () =>
            {
                Ui.SwitchFolder(window, apps.Folder, "the profiler project to reopen");
                A_program_that_ends_in_its_snapshots_full_collection_leaves_the_snapshot_taken(window);
                ResetWindow(window);
            });
            Flow.Step("an agent's memory snapshot given up as its dump is written leaves no dump behind", () =>
            {
                Ui.SwitchFolder(window, apps.Folder, "the profiler project to reopen");
                An_agents_memory_snapshot_given_up_as_its_dump_is_written_leaves_no_dump_behind(window);
            });
        }
        finally
        {
            window.Profiling?.Kill();
            window.Close();
            OpenWindows.CloseAll();
        }
    }

    private void Two_snapshots_compared_show_the_objects_made_and_collected_between_them_and_those_the_GC_moved_as_survived(MainWindow window)
    {
        // Survivors with garbage between them, so a compacting collection moves them.
        Start(window, "Grower", "grower");
        ProfilerView view = window.ProfilerView;
        MemoryView memory = view.MemoryPage;
        MemorySnapshot first = Snapshot(window, 1);
        window.Profiling!.Input!.WriteLine("grow");
        window.Profiling.Input!.Flush();
        Ui.PumpUntil(() => Console(window).Contains("grown", StringComparison.Ordinal), "the program to grow");
        MemorySnapshot second = Snapshot(window, 2);
        Assert.Equal([first, second], memory.Snapshots);
        Assert.Same(second, memory.Snapshot);
        InCubiclesBottom(window, memory);

        Ui.ClickButton(memory, "Compare with…");
        MenuItem older = Assert.Single(memory.CompareMenu!.Items.OfType<MenuItem>());
        Assert.StartsWith("Snapshot 1", (string?)older.Header, StringComparison.Ordinal);
        Ui.Click(older, settle: false);
        memory.CompareMenu.Hide();
        Ui.WaitFor(() => memory.Comparison is not null, "the comparison");
        Assert.Equal("Snapshot 2 › Comparison of Snapshot 1 to Snapshot 2", memory.Trail);
        Assert.Null(memory.Comparison!.Inexact);

        // The new objects grew the most, so they lead; the doomed died; the survivors, moved, are the same objects.
        TypeDelta leaks = memory.DeltaRows[0];
        Assert.Equal(("Leak", 4000, 4000, 0, 0), (leaks.Name, leaks.ObjectsDelta, leaks.NewObjects, leaks.DeadObjects, leaks.SurvivedObjects));
        TypeDelta doomed = Assert.Single(memory.DeltaRows, t => t.Name == "Doomed");
        Assert.Equal((-300, 0, 300, 0), (doomed.ObjectsDelta, doomed.NewObjects, doomed.DeadObjects, doomed.SurvivedObjects));
        TypeDelta survivors = Assert.Single(memory.DeltaRows, t => t.Name == "Survivor");
        Assert.Equal((0, 0, 0, 500), (survivors.ObjectsDelta, survivors.NewObjects, survivors.DeadObjects, survivors.SurvivedObjects));
        Assert.Equal(survivors.SurvivedBytes, first.Types.Single(t => t.Name == "Survivor").Bytes);

        // A name longer than the Type column's room stands in view under the first row, and widens the table at neither width.
        Assert.Equal("AnEntryWhoseTypeNameRunsLongerThanTheTypeColumnHasRoomForAtAnyWidth", memory.DeltaRows[1].Name);

        // At the smallest window a type's name keeps its room and the other columns are a scroll away; wider, all are in sight.
        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        CellGrid grid = memory.DeltasGrid;
        ScrollViewer across = grid.FindAncestorOfType<ScrollViewer>()!;
        ColumnTitles deltaTitles = across.GetVisualDescendants().OfType<ColumnTitles>().Single();
        ScrollBar upright = grid.GetVisualChildren().OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical);
        double[] edges = deltaTitles.Edges(across);
        Assert.True(edges[1] - edges[0] >= MemoryView.NameLeast - 1,
            $"At {MainWindow.SmallestWidth} wide the comparison's Type column has {edges[1] - edges[0]:0.#} pixels, under its least {MemoryView.NameLeast}");
        Assert.True(across.Extent.Width <= across.Viewport.Width + 0.5 || Math.Abs(edges[1] - edges[0] - MemoryView.NameLeast) < 1,
            $"At {MainWindow.SmallestWidth} wide the comparison is {across.Extent.Width:0.#} wide in {across.Viewport.Width:0.#} with its Type column at {edges[1] - edges[0]:0.#}, past its least {MemoryView.NameLeast}: its columns move as the names in view change");
        Assert.True(AtRightEdge(upright, across), $"At {MainWindow.SmallestWidth} wide the comparison's upright scroll bar is out of sight until the table is scrolled to its right end");
        Control survivedTitle = deltaTitles.Titles[7];
        Focus(grid, leaks);
        int leaking = memory.DeltaRows.ToList().IndexOf(leaks);
        // The name the Type column cuts short is whole in its tip over its own cell alone; a whole name and a number give none.
        foreach ((int row, int column, string? tip) in (ReadOnlySpan<(int, int, string?)>)[(1, 0, memory.DeltaRows[1].Name), (1, 1, null), (leaking, 0, null)])
        {
            Ui.Hover(grid, grid.WordsAt(row, column)!.Value.Center);
            Assert.True(Passenger.Editor.ShownWords.Of(grid, ToolTip.TipProperty)?.English == tip,
                $"Over row {row}'s column {column} at {MainWindow.SmallestWidth} wide the comparison's tip says \"{Passenger.Editor.ShownWords.Of(grid, ToolTip.TipProperty)?.English}\", where a tip belongs over a name cut short alone");
        }
        Point over = Ui.Centre(grid, window);
        // A hair's scroll keeps every column: the names' edge reaches no column's words yet.
        across.Offset = new Vector(3, 0);
        Ui.Settle();
        Assert.All(Enumerable.Range(1, 7), column => Assert.True(grid.WordsAt(leaking, column) is not null && TitleOf(deltaTitles, column).Clip is null,
            $"Scrolled sideways 3 pixels, the comparison's column {column} went whole, its words still clear of the names"));
        for (int turn = 0; turn < 40 && across.Offset.X < across.Extent.Width - across.Viewport.Width - 0.5; turn++)
        {
            window.MouseWheel(over, new Vector(-1, 0));
            Ui.Settle();
        }
        Assert.True(InSight(Drawn(grid, leaking, 7, across), across) && InSight(survivedTitle, across),
            $"Scrolled sideways to {across.Offset.X:0.#} of {across.Extent.Width:0.#} in {across.Viewport.Width:0.#} at {MainWindow.SmallestWidth} wide, the comparison's Survived objects column is not in sight, so no way reaches it");
        Assert.True(AtRightEdge(upright, across), $"Scrolled sideways to {across.Offset.X:0.#}, the comparison's upright scroll bar left the place's right edge");
        Assert.True(ClearOf(Drawn(grid, leaking, 7, across).Right, upright, across) && ClearOf(EndOf(survivedTitle, across), upright, across),
            $"Scrolled to its end at {MainWindow.SmallestWidth} wide, the comparison's Survived objects column ends at {Drawn(grid, leaking, 7, across).Right:0.#} and its title at {EndOf(survivedTitle, across):0.#}, under its upright scroll bar at {upright.TranslatePoint(default, across)?.X:0.#}, which hides their last digits");
        double scrolled = across.Offset.X;
        Ui.Press(window, "down");
        Assert.True(Math.Abs(across.Offset.X - scrolled) < 0.5, $"A key down the comparison's rows took it back from {scrolled:0.#} to {across.Offset.X:0.#} sideways");
        Ui.Press(window, "up");

        // Scrolled sideways, the Type column and the chosen mark stay at the left edge, beside whole numbers, none drawn over them.
        Rect name = Drawn(grid, leaking, 0, across);
        Rect title = Shown(TitleOf(deltaTitles, 0), across);
        foreach (Rect frozen in new[] { name, title })
        {
            Assert.True(frozen.Left >= 0 && frozen.Left <= ListRow.TextStart + Gaps.Wide && frozen.Width > 0,
                $"Scrolled sideways to {across.Offset.X:0.#}, the comparison's Type column stands at {frozen.Left:0.#}, off the table's left edge, where it stays put");
        }
        for (int column = 1; column < 8; column++)
        {
            Assert.True(grid.WordsAt(leaking, column) is null || Drawn(grid, leaking, column, across).Left >= name.Right - 1,
                $"Scrolled sideways, column {column}'s words stand from {Drawn(grid, leaking, column, across).Left:0.#}, over the type's name that ends at {name.Right:0.#}");
            Control cell = TitleOf(deltaTitles, column);
            Rect shown = Shown(cell, across);
            Assert.True(shown.Width <= 0 || (shown.Width >= cell.Bounds.Width - 0.5 && WordsFrom(cell, across) >= title.Right - 1),
                $"Scrolled sideways, column {column}'s title draws {shown.Width:0.#} of its {cell.Bounds.Width:0.#}, its words from {WordsFrom(cell, across):0.#}, beside the Type title that ends at {title.Right:0.#}: a title shown in part reads as another, and one over the name hides it");
            Assert.True((grid.WordsAt(leaking, column) is null) == (shown.Width <= 0),
                $"Scrolled sideways to {across.Offset.X:0.#}, column {column} is {(grid.WordsAt(leaking, column) is null ? "gone" : "shown")} in the rows but {(shown.Width <= 0 ? "gone" : "shown")} in the titles");
        }
        Rect mark = grid.ChosenMarkAt(leaking) is { } bar && grid.TranslatePoint(bar.TopLeft, across) is { } at ? new Rect(at, bar.Size) : default;
        Assert.True(mark.Width > 0 && mark.X >= -0.5 && mark.Right <= name.Left + 0.5,
            $"Scrolled sideways to {across.Offset.X:0.#}, the chosen row's mark stands at {mark.X:0.#}, not beside its name at {name.Left:0.#}: the row shows its ground alone");
        window.Width = 1400;
        Ui.Settle();
        Assert.All(Enumerable.Range(0, 8), column => Assert.True(grid.WordsAt(leaking, column) is not null && InSight(Drawn(grid, leaking, column, across), across),
            $"At 1400 wide the comparison's cell in column {column} is out of sight"));
        Assert.True(AtRightEdge(upright, across), "At 1400 wide the comparison's upright scroll bar is out of sight");
        Assert.True(ClearOf(Drawn(grid, leaking, 7, across).Right, upright, across) && ClearOf(EndOf(survivedTitle, across), upright, across),
            $"At 1400 wide the comparison's Survived objects column ends at {Drawn(grid, leaking, 7, across).Right:0.#} and its title at {EndOf(survivedTitle, across):0.#}, under its upright scroll bar at {upright.TranslatePoint(default, across)?.X:0.#}, which hides their last digits");

        // Words typed on the types go to the filter, which narrows them; none left is said, and Escape gives them back.
        Focus(memory.DeltasGrid, leaks);
        foreach (char typed in "doom")
        {
            Ui.Type(window, char.ToUpperInvariant(typed).ToString(), typed.ToString());
        }
        Assert.Equal("doom", memory.Filter);
        Assert.True(memory.FilterBox.IsKeyboardFocusWithin, "The filter did not take the keys typed on the types");
        Assert.Equal(["System.Collections.Generic.List<Doomed>", "Doomed[]", "Doomed"], memory.DeltaRows.Select(t => t.Name));
        Assert.Null(memory.NoneFits);
        Ui.Type(window, "X", "x");
        Assert.Empty(memory.DeltaRows);
        Assert.Equal("No type fits the filter", memory.NoneFits);
        Ui.Press(window, "escape");
        Assert.Equal(string.Empty, memory.Filter);
        Assert.Same(leaks, memory.DeltaRows[0]);
        Assert.Contains(survivors, memory.DeltaRows);
        Assert.Null(memory.NoneFits);

        // The types' words are the types' own: an object set opens with a filter of its own, empty.
        memory.Filter = "surviv";
        Ui.Settle();
        Assert.Contains(survivors, memory.DeltaRows);
        Assert.DoesNotContain(leaks, memory.DeltaRows);
        memory.Choose(survivors);
        Ui.ClickButton(memory, "Open Survived Objects");
        Ui.WaitFor(() => memory.Set is not null, "the survived objects");
        Assert.Equal("Survived objects of the type Survivor", memory.Set!.Title);
        Assert.Equal(string.Empty, memory.Filter);
        HashSet<ulong> before = [.. Ui.Await(Waiting.Apart(() => first.ObjectsOf(first.Types.Single(t => t.Name == "Survivor")).Objects.Select(o => o.Address).ToList()), "the first snapshot's survivors")];
        int moved = memory.ObjectRows.Count(o => !before.Contains(o.Address));
        Assert.Equal(500, memory.ObjectRows.Count);
        // An object is found by its address as it is shown, and by its type, every word of the filter held.
        HeapObject last = memory.ObjectRows[^1];
        string found = $"SURVIV 0x{last.Address:x}";
        memory.Filter = found;
        Ui.Settle();
        Assert.Equal([last], memory.ObjectRows);
        // An address narrows the objects alone: the set's key retention paths are all there, and the objects stay narrowed.
        Ui.ClickButton(memory, "Key Retention Paths");
        Assert.Equal(string.Empty, memory.Filter);
        Assert.NotEmpty(memory.KeyPathRows);
        Assert.Null(memory.NoneFits);
        Ui.ClickButton(memory, "Objects");
        Assert.Equal(found, memory.Filter);
        Assert.Equal([last], memory.ObjectRows);
        memory.Filter = string.Empty;
        Ui.Settle();
        Assert.Equal(500, memory.ObjectRows.Count);
        Assert.True(moved > 250, $"Only {moved} of the 500 survivors moved: the compacting collection was to move them, so their being survived proves nothing");

        // A pass still under way as the page leaves its set lands nothing, and the set opened next (below) lists its objects.
        TaskCompletionSource left = new();
        Task leaving = memory.HoldNextObjectsPass(left.Task);
        memory.Filter = "surviv";
        Ui.PumpUntil(() => leaving.IsCompleted, "the filter's pass over the survivors to be held on its worker");
        Button back = memory.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Comparison of Snapshot 1 to Snapshot 2");
        Ui.Click(back, settle: false);
        left.SetResult();
        Ui.Settle();
        Assert.NotNull(memory.Comparison);
        // Back on the comparison, the types are narrowed as they were left.
        Assert.Equal("surviv", memory.Filter);
        Assert.DoesNotContain(leaks, memory.DeltaRows);
        memory.Filter = string.Empty;
        Ui.Settle();
        memory.Choose(memory.DeltaRows[0]);
        Ui.ClickButton(memory, "Open New Objects");
        Ui.WaitFor(() => memory.Set is not null, "the new objects");
        Assert.Equal("Snapshot 2 › Comparison of Snapshot 1 to Snapshot 2 › New objects of the type Leak", memory.Trail);
        Assert.Same(second, memory.Set!.Snapshot);
        Assert.Equal(4000, memory.ObjectRows.Count);
        Assert.All(memory.ObjectRows, o => Assert.Equal("Leak", o.Type));
        Assert.Equal(4000, memory.ObjectRows.Select(o => o.Address).Distinct().Count());

        back = memory.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Comparison of Snapshot 1 to Snapshot 2");
        Ui.Click(back);
        memory.Choose(doomed);
        Ui.ClickButton(memory, "Open Dead Objects");
        Ui.WaitFor(() => memory.Set is not null, "the dead objects");
        Assert.Equal("Dead objects of the type Doomed", memory.Set!.Title);
        Assert.Same(first, memory.Set.Snapshot);
        Assert.Equal(300, memory.ObjectRows.Count);

        // Beside Build in the smallest window, the pages' tabs give way in one row and the Memory page keeps its room.
        DockLayout own = window.DockHost.Capture();
        try
        {
            window.Width = MainWindow.SmallestWidth;
            window.DockHost.Move(window.DockHost[ToolWindowIds.Profiler], ToolAnchor.BottomRight);
            window.DockHost.Show(ToolWindowIds.Build);
            Ui.Settle();
            Assert.True(window.DockHost[ToolWindowIds.Build].IsShown && view.Bounds.Width <= window.Bounds.Width / 2,
                $"The profiler is {view.Bounds.Width:0.#} wide in the {window.Bounds.Width:0.#} window, not in half the bottom beside Build");
            PagesInOneRow(window, view);
            double under = memory.TranslatePoint(default, view)?.Y ?? double.NaN;
            Assert.True(under <= ToolBars.Height + 1 && memory.Bounds.Height >= view.Bounds.Height - ToolBars.Height - 1,
                $"In half the bottom at {MainWindow.SmallestWidth} wide, the Memory page stands {under:0.#} down the profiler's {view.Bounds.Height:0.#}, {memory.Bounds.Height:0.#} high: the bar over it takes the page's room");
        }
        finally
        {
            window.DockHost.Apply(own);
            window.Width = 1400;
            Ui.Settle();
        }
        window.Profiling.Kill();
    }

    /// <summary>The profiler's page tabs as a header's tabs short of room stand: on one row, each standing whole, the open one
    /// among them, those with no room gone behind Hidden Tabs (one of them cut at the row's end), none wrapped to a line of
    /// its own.</summary>
    private static void PagesInOneRow(MainWindow window, ProfilerView view)
    {
        ToggleButton[] tabs = [.. ((ToolTabs.Strip<ProfilerPage>)view.Pages).Toggles];
        Assert.True(tabs[0].Parent is ShrinkingRow, $"The profiler's page tabs stand in a {tabs[0].Parent?.GetType().Name}, wrapping onto lines of their own where the place is narrow, not in a row of tabs that gives way");
        ShrinkingRow row = (ShrinkingRow)tabs[0].Parent!;
        ToggleButton[] standing = [.. tabs.Where(t => !row.GoneWhole.Contains(t))];
        double top = standing[0].TranslatePoint(default, window)?.Y ?? double.NaN;
        foreach (ToggleButton tab in standing)
        {
            Point at = tab.TranslatePoint(default, window) ?? throw new InvalidOperationException("A page's tab is out of the window");
            Assert.True(Math.Abs(at.Y - top) < 0.5 && tab.Bounds.Width >= tab.DesiredSize.Width - 0.5 && tab.TranslatePoint(new Point(tab.Bounds.Width, 0), view)?.X <= view.Bounds.Width + 0.5,
                $"The page tab {Array.IndexOf(tabs, tab)} stands at {at.Y:0.#} beside the first at {top:0.#}, {tab.Bounds.Width:0.#} of its {tab.DesiredSize.Width:0.#} wide: a tab shown is whole on the row");
        }
        Assert.True(standing.Contains(tabs[(int)ProfilerPage.Memory]), "The Memory page's tab went behind Hidden Tabs while its page is shown, so nothing says which page it is");
        Assert.True(row.GoneWhole.Count == 0 || row.Lister is { IsEffectivelyVisible: true },
            $"{row.GoneWhole.Count} of the profiler's page tabs have no room and Hidden Tabs, which lists them, is not shown");
    }

    private void A_types_objects_open_to_their_shortest_paths_from_the_roots_with_each_roots_kind_and_what_they_retain(MainWindow window)
    {
        // A thousand entries a static field keeps through its list, and one only a GC handle does.
        Start(window, "Cacher", "cacher");
        MemoryView memory = window.ProfilerView.MemoryPage;
        Snapshot(window, 1);
        HeapType entries = Assert.Single(memory.TypeRows, t => t.Name == "Entry");
        Assert.Equal(1001, entries.Count);
        Assert.True(entries.RetainedBytes > entries.Bytes, "The entries' retained bytes leave out the names and data only they hold");

        Focus(memory.TypesGrid, entries);
        Ui.Press(window, "enter");
        Ui.WaitFor(() => memory.Set is not null, "the entries");
        ObjectSet set = memory.Set!;
        Assert.Equal(("Entry", 1001), (set.Title, set.Count));
        Assert.Equal(set.RetainedBytes, memory.ObjectRows.Sum(o => o.RetainedBytes));
        Assert.All(memory.ObjectRows, o => Assert.True(o.RetainedBytes >= o.Bytes + 64, $"An entry retains {o.RetainedBytes} bytes, less than itself and its data"));
        ulong held = memory.ObjectRows.Single(o => set.Snapshot.ObjectAt(o.Address)!.ShortestPathsToRoots().Children[0].Root?.Kind == RootKind.Handle).Address;

        Ui.ClickButton(memory, "Shortest Paths to Roots");
        Assert.Equal(1, memory.SetTab);
        // Named anew in a language of other words and line heights, every tab stands whole, as a window opened in it shows it.
        try
        {
            UiLanguage.Put(UiLanguage.Of("ja", LanguageSetting.Carried)!);
            Ui.Settle();
            TextBlock[] named = [.. memory.SetTabs.Toggles.Where(tab => tab.IsEffectivelyVisible).Select(tab => tab.GetVisualDescendants().OfType<TextBlock>().First())];
            Assert.True(named.Length == 3 && !named.Any(TrimmedTip.IsCutShort),
                $"Named anew in Japanese the set's tabs read [{string.Join(" | ", named.Select(words => $"{words.Text} {words.Bounds.Width:0}/{words.DesiredSize.Width:0} tab {words.FindAncestorOfType<ToggleButton>()?.Bounds.Width:0}/{words.FindAncestorOfType<ToggleButton>()?.DesiredSize.Width:0}"))}] in a row {memory.SetTabs.Bounds.Width:0} wide, one cut short where a window opened in Japanese shows each whole");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
            Ui.Settle();
        }
        string[] shown = [.. memory.PathRows.Select(r => $"{new string(' ', r.Depth)}{r.Node.Text} {r.Node.Objects}")];
        Assert.Equal(
            [
                "Entry 1001",
                " Entry[] elements 1000",
                "  System.Collections.Generic.List<Entry>._items 1000",
                "   Static reference: Cache.Entries 1000",
                " Handle 1",
            ],
            shown);
        MeasuredRow<RetentionNode> staticRoot = memory.PathRows[3];
        Assert.Equal(RootKind.StaticReference, staticRoot.Node.Root?.Kind);
        long cached = memory.ObjectRows.Where(o => o.Address != held).Sum(o => o.RetainedBytes);
        Assert.Equal(cached, staticRoot.Node.RetainedBytes);
        Assert.Equal(cached, memory.PathRows[1].Node.RetainedBytes);
        Assert.Equal(cached, memory.PathRows[2].Node.RetainedBytes);
        Assert.Equal(RootKind.Handle, memory.PathRows[4].Node.Root?.Kind);
        TreeKeysCheck.Press(window, memory.PathRows, memory.PathRows[0], "Shortest Paths to Roots");

        Ui.ClickButton(memory, "Key Retention Paths");
        Assert.Equal(
            [
                "Static reference: Cache.Entries → System.Collections.Generic.List<Entry>._items → Entry[] elements → Entry",
                "Handle → Entry",
            ],
            memory.KeyPathRows.Select(p => p.Text));
        Assert.Equal((1000, cached), (memory.KeyPathRows[0].Objects, memory.KeyPathRows[0].RetainedBytes));

        Ui.ClickButton(memory, "Objects");
        HeapObject one = memory.ObjectRows.First(o => o.Address != held);
        Focus(memory.ObjectsGrid, one);
        Ui.Press(window, "enter");
        Ui.WaitFor(() => memory.Set?.Count == 1, "the entry alone");
        Assert.Equal(1, memory.SetTab);
        Assert.Equal($"Entry at 0x{one.Address:x}", memory.Set!.Title);
        Assert.Matches(@"^Entry\[\] at \[\d+\]$", memory.PathRows[1].Node.Text);
        Assert.Equal("Static reference: Cache.Entries", memory.PathRows[^1].Node.Text);
        Assert.Equal(one.RetainedBytes, memory.Set.RetainedBytes);
        window.Profiling!.Kill();
    }

    private void A_heap_of_a_million_objects_is_read_compared_and_opened(MainWindow window)
    {
        Start(window, "Million", "million");
        MemoryView memory = window.ProfilerView.MemoryPage;
        MemorySnapshot first = Snapshot(window, 1);
        window.Profiling!.Input!.WriteLine("add");
        window.Profiling.Input!.Flush();
        Ui.PumpUntil(() => Console(window).Contains("added", StringComparison.Ordinal), "the program to add its nodes");
        MemorySnapshot second = Snapshot(window, 2);
        Assert.True(second.Objects > 1_200_000, $"{second.Objects} objects in the second snapshot");
        // A million nodes each holding a reference are read as their references alone, their field's name read once.
        Assert.True(first.NamedFrom < 5_000, $"The first snapshot read {first.NamedFrom:N0} of its {first.Objects:N0} objects with their fields' names");

        Task compared = memory.CompareWithAsync(first);
        Ui.PumpUntil(() => memory.Comparison is not null, "the comparison", TimeSpan.FromMinutes(2));
        TypeDelta nodes = memory.DeltaRows[0];
        Assert.Equal(("Node", 200_000, 200_000, 1_000_000), (nodes.Name, nodes.ObjectsDelta, nodes.NewObjects, nodes.SurvivedObjects));

        memory.Choose(nodes);
        Ui.ClickButton(memory, "Open New Objects");
        Ui.PumpUntil(() => memory.Set is not null, "the new nodes and their paths", TimeSpan.FromMinutes(2));
        Assert.Equal(200_000, memory.ObjectRows.Count);
        Assert.Equal("Static reference: Heap.Nodes", memory.PathRows[^1].Node.Text);
        Assert.True(compared.IsCompletedSuccessfully);

        // The filter's pass over 200,000 objects is a worker's: held there the rows stay, and a later key's lands, which the held one never lands over.
        HeapObject last = memory.ObjectRows[^1];
        TaskCompletionSource release = new();
        Task held = memory.HoldNextObjectsPass(release.Task);
        memory.Filter = "NoNodeIsCalledThis";
        Ui.PumpUntil(() => held.IsCompleted, "the filter's pass over the nodes to be held on its worker");
        Assert.Equal(200_000, memory.ObjectRows.Count);
        Assert.Null(memory.NoneFits);
        memory.Filter = $"node 0x{last.Address:x}";
        Ui.PumpUntil(() => memory.ObjectRows.Count == 1, "the later key's node listed while the earlier key's pass is held");
        release.SetResult();
        Ui.Settle();
        Assert.Equal([last], memory.ObjectRows);
        Assert.Null(memory.NoneFits);
        memory.Filter = string.Empty;
        Ui.Settle();
        Assert.Equal(200_000, memory.ObjectRows.Count);

        // Enter in the filter while its pass is under way opens the node the filter names once it is listed, never a row listed before.
        memory.FilterBox.Focus();
        release = new();
        held = memory.HoldNextObjectsPass(release.Task);
        memory.Filter = $"0x{last.Address:x}";
        Ui.PumpUntil(() => held.IsCompleted, "the pass for the node's address to be held on its worker");
        Ui.Press(window, "enter", settle: false);
        release.SetResult();
        Ui.WaitFor(() => memory.Set?.Count == 1, "the node Enter opened from the filter");
        Assert.Equal($"Node at 0x{last.Address:x}", memory.Set!.Title);

        TestContext.Current.TestOutputHelper?.WriteLine($"Snapshot 1, {first.Objects:N0} objects: {first.Phases.Words.English}; snapshot 2, {second.Objects:N0} objects: {second.Phases.Words.English}");
        window.Profiling.Kill();
    }

    private static void A_memory_snapshot_of_a_program_on_dotnet_11_lists_its_objects_and_the_static_that_keeps_them(MainWindow window)
    {
        StartProfiled(window);
        MemoryView memory = window.ProfilerView.MemoryPage;
        Snapshot(window, 1);
        HeapType items = Assert.Single(memory.TypeRows, t => t.Name == "Item");
        Assert.Equal(100, items.Count);
        Focus(memory.TypesGrid, items);
        Ui.Press(window, "enter");
        Ui.WaitFor(() => memory.Set is not null, "the items");
        Ui.ClickButton(memory, "Shortest Paths to Roots");
        Assert.Equal("Static reference: Kept.Items", memory.PathRows[^1].Node.Text);
        Assert.False(window.Profiling!.HasExited, "The program profiled ended with its memory snapshot");
        window.Profiling.Kill();
    }

    /// <summary>A program signed with macOS's hardened runtime and without get-task-allow, as a notarized app is, lets no
    /// other program read its memory, so its snapshot is read from its runtime's own GC heap dump: the type it made is
    /// listed with its count and the bytes they take, the path that keeps them ends at the static that holds their array,
    /// and the snapshot, in the window and the status alike, says what it lacks. Skips off macOS.</summary>
    [AvaloniaFact]
    public void A_hardened_programs_memory_snapshot_is_read_from_its_runtimes_heap_dump_with_its_types_counts_and_sizes()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only macOS keeps a hardened-runtime program's memory from other programs");
        string project = Path.Combine(folder, "Hoarder");
        TestFolders.Write(project, "Hoarder.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n"
            + $"    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <ImplicitUsings>enable</ImplicitUsings>\n    <Nullable>enable</Nullable>\n"
            + "    <RunCommand>$(MSBuildProjectDirectory)/signed/Hoarder</RunCommand>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(project, "Program.cs", """
            Hoard.Fill();
            Console.WriteLine($"size {Hoard.Size}");
            Console.WriteLine("ready");
            Console.ReadLine();
            static class Hoard
            {
                public static readonly Hoarded[] Kept = new Hoarded[1234];
                public static long Size;

                public static void Fill()
                {
                    Hoarded[] kept = Kept;
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < kept.Length; i++)
                    {
                        kept[i] = new Hoarded();
                    }
                    Size = (GC.GetAllocatedBytesForCurrentThread() - before) / kept.Length;
                }
            }
            sealed class Hoarded
            {
                public long Weight = 7;
            }
            """);
        // What a notarized .NET app is given, without get-task-allow, which would let other programs read it.
        TestFolders.Write(folder, "hardened.plist", """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
                <key>com.apple.security.cs.allow-jit</key>
                <true/>
                <key>com.apple.security.cs.allow-unsigned-executable-memory</key>
                <true/>
                <key>com.apple.security.cs.disable-library-validation</key>
                <true/>
            </dict>
            </plist>
            """);
        Restore.Run(project);
        ChildResult built = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", project, "--no-restore", "-nologo", "-v:q"]),
            limit: Restore.Limit.Scaled())), "the program's build", Restore.Limit.Scaled() + TestFolders.Spare);
        Assert.True(built.Succeeded, $"The program does not build:\n{built.Output}{built.Error}");
        // A copy apart from the build's output, which the window's next build leaves as it is, signed as a notarized app is.
        string signed = Path.Combine(project, "signed");
        Directory.CreateDirectory(signed);
        foreach (string file in Directory.GetFiles(Path.Combine(project, "bin", "Debug", TestProjects.Framework)))
        {
            File.Copy(file, Path.Combine(signed, Path.GetFileName(file)), overwrite: true);
        }
        ChildResult signing = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("codesign",
            ["-s", "-", "--options", "runtime", "--entitlements", Path.Combine(folder, "hardened.plist"), "-f", Path.Combine(signed, "Hoarder")]),
            limit: TimeSpan.FromMinutes(1).Scaled())), "the program's signing", TimeSpan.FromMinutes(1).Scaled() + TestFolders.Spare);
        Assert.True(signing.Succeeded, $"codesign did not sign the program: {signing.Output}{signing.Error}");

        MainWindow window = Ui.OpenFolder(project, width: 1400, height: 900, languageServer: false);
        Ui.Launched(window, window.ProfileAsync(), "the build and the start", TimeSpan.FromMinutes(3));
        Ui.PumpUntil(() => Console(window).Contains("ready", StringComparison.Ordinal), "the program to be ready");
        Assert.True(DotnetProcesses.WhyUnreadable(window.Profiling!.ProcessId) is not null,
            $"The program profiled is one other programs may read, so its snapshot proves nothing of the heap dump: {Processes.Describe(window.Profiling.ProcessId)}");
        long size = long.Parse(System.Text.RegularExpressions.Regex.Match(Console(window), @"size (\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

        MemorySnapshot heap = Snapshot(window, 1);
        Assert.True(heap.Lacks?.English.StartsWith("Read from the runtime's own GC heap dump", StringComparison.Ordinal) == true, $"The snapshot does not say it came from the heap dump: {heap.Lacks}");
        Assert.Contains("read from its runtime's GC heap dump", window.Status, StringComparison.Ordinal);
        MemoryView memory = window.ProfilerView.MemoryPage;
        HeapType hoarded = Assert.Single(memory.TypeRows, t => t.Name == "Hoarded");
        Assert.Equal((1234, 1234 * size), (hoarded.Count, hoarded.Bytes));
        Focus(memory.TypesGrid, hoarded);
        Ui.Press(window, "enter");
        Ui.WaitFor(() => memory.Set is not null, "the hoarded objects");
        Ui.ClickButton(memory, "Key Retention Paths");
        Assert.Equal("Static reference: Kept → Hoarded[] elements → Hoarded", memory.KeyPathRows[0].Text);
        Assert.False(window.Profiling!.HasExited, "The program profiled ended with its memory snapshot");
        window.Profiling.Kill();
        window.Close();
    }

    private void A_memory_snapshot_writes_nothing_into_the_output_of_a_program_that_echoes_its_input_byte_for_byte(MainWindow window)
    {
        // A program whose output is its input, as a language or MCP server's output is its protocol's alone.
        Start(window, "Echo", "echo", sent: "ready\n");
        string before = Console(window);
        List<string> asked = [];
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(false);
        };
        Ui.ClickButton(window.ProfilerView, "Get Memory Snapshot");
        // Bounded, so a createdump that never finishes fails here, not the run.
        Ui.PumpUntil(() => window.ProfilerView.Memory is not null || window.Status?.StartsWith("No memory snapshot", StringComparison.Ordinal) == true,
            "the memory snapshot", TimeSpan.FromMinutes(2));
        if (asked.Count == 0)
        {
            Assert.True(window.ProfilerView.Memory?.Number == 1, window.Status);
        }
        else
        {
            // Only where Passenger may not read a program it did not start (Linux's ptrace_scope) is it asked first.
            Assert.True(OperatingSystem.IsLinux(), $"Passenger asked before a memory snapshot, saying: {asked[0]}");
            Assert.Contains("createdump", asked[0], StringComparison.Ordinal);
            Assert.Null(window.ProfilerView.Memory);
        }
        window.Profiling!.Input!.Write("after\n");
        window.Profiling.Input.Flush();
        Ui.PumpUntil(() => Console(window).EndsWith("after\n", StringComparison.Ordinal), "the program to echo what it was sent after the snapshot");
        Assert.Equal(before + "after\n", Console(window));
        window.Profiling.Kill();
    }

    /// <summary>Past three snapshots the oldest lets go of its objects, its row and its page saying so and a comparison with
    /// it saying why there is none, while the rest compare as before; Delete removes a snapshot, its objects let go at once,
    /// and the folder's end lets go of the others.</summary>
    private void Past_three_snapshots_the_oldest_lets_go_of_its_objects_which_a_comparison_names_and_Delete_and_the_folders_end_let_go_of_the_rest(MainWindow window)
    {
        Start(window, "Keeper", "wait");
        MemoryView memory = window.ProfilerView.MemoryPage;
        MemorySnapshot first = Snapshot(window, 1);
        MemorySnapshot second = Snapshot(window, 2);
        MemorySnapshot third = Snapshot(window, 3);
        Assert.All(memory.SnapshotRows, r => Assert.Null(r.Gone));
        MemorySnapshot fourth = Snapshot(window, 4);

        const string Gone = "Snapshot 1's objects were let go as Snapshot 4 was taken: a run keeps those of its newest 3 snapshots";
        Assert.Equal([first, second, third, fourth], memory.Snapshots);
        Assert.Equal([Gone, null, null, null], memory.SnapshotRows.Select(r => r.Gone?.English));
        Assert.Single(memory.SnapshotList.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "objects let go" && t.IsEffectivelyVisible);
        Assert.Same(fourth, memory.Snapshot);

        Ui.ClickButton(memory, "Compare with…");
        MenuItem oldest = memory.CompareMenu!.Items.OfType<MenuItem>().First();
        Assert.StartsWith("Snapshot 1", (string?)oldest.Header, StringComparison.Ordinal);
        Ui.Click(oldest, settle: false);
        memory.CompareMenu.Hide();
        Ui.WaitFor(() => memory.Summary == Gone, () => $"the comparison with the oldest to say why there is none, not '{memory.Summary}'");
        Assert.Null(memory.Comparison);
        Ui.Await(memory.CompareWithAsync(second), "the comparison with the second");
        Assert.Equal("Snapshot 4 › Comparison of Snapshot 2 to Snapshot 4", memory.Trail);

        // The oldest's page lists its types and says its objects no longer open, as Enter on one finds.
        Focus(memory.SnapshotList, memory.SnapshotRows[0]);
        Assert.Same(first, memory.Snapshot);
        Assert.EndsWith($". {Gone}: its types are listed, its objects no longer open", memory.Summary, StringComparison.Ordinal);
        Focus(memory.TypesGrid, memory.TypeRows[0]);
        Ui.Press(window, "enter");
        Ui.WaitFor(() => memory.Summary == Gone, () => $"the oldest's objects to be said let go, not '{memory.Summary}'");
        // In the language in force, as all the window says (#3991).
        UiLanguage.Put(UiLanguage.Of("de", Passenger.App.Settings.LanguageSetting.Carried)!);
        try
        {
            Ui.WaitFor(() => memory.Summary != Gone && memory.Summary == first.Gone!.Shown, () => $"why the objects don't open to be said in German, not '{memory.Summary}'");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
        Assert.Null(memory.Set);

        Focus(memory.SnapshotList, memory.SnapshotRows[2]);
        Ui.Press(window, "delete");
        Assert.Equal([first, second, fourth], memory.Snapshots);
        Assert.Equal("Snapshot 3 was removed", third.Gone?.English);
        Assert.Same(fourth, memory.Snapshot);

        Assert.Null(window.CloseSolution());
        Assert.Empty(memory.Snapshots);
        Assert.Null(window.ProfilerView.Memory);
        Assert.All([second, fourth], s => Assert.NotNull(s.Gone));
    }

    /// <summary>A memory snapshot of a program that ends as it is taken says the program ended, not what failed as it went.</summary>
    private void A_memory_snapshot_of_a_program_that_ends_as_it_is_taken_says_the_program_ended(MainWindow window)
    {
        Start(window, "Ender", "wait");
        Task<(MemorySnapshot? Heap, string? Note)> taking = window.MemorySnapshotUnaskedAsync(CancellationToken.None);
        window.Profiling!.Kill();
        (MemorySnapshot? heap, string? note) = Ui.Await(taking, "the memory snapshot of the program that ended", TimeSpan.FromMinutes(1));
        Assert.Null(heap);
        Assert.Equal("Ender ended before its memory snapshot", note);
    }

    /// <summary>A program that ends in its snapshot's full collection, which finalizes what ends it, after its dump was
    /// read, leaves the snapshot of what it held, placed among no collections: the snapshot failed, as the runtime gone
    /// answered neither that collection's session's start nor its stop.</summary>
    private void A_program_that_ends_in_its_snapshots_full_collection_leaves_the_snapshot_taken(MainWindow window)
    {
        Start(window, "Finalized", "finalized");
        Task<(MemorySnapshot? Heap, string? Note)> taking = window.MemorySnapshotUnaskedAsync(CancellationToken.None);
        (MemorySnapshot? heap, string? note) = Ui.Await(taking, "the memory snapshot of the program that ended in its collection", TimeSpan.FromMinutes(2));
        Assert.True(heap is not null, $"The snapshot failed as the program ended in its full collection, though its dump had been read: {note}");
        Assert.Equal(100, heap.Types.Single(t => t.Name == "Kept").Count);
        // The window lets go of its profiled program once it ended.
        Ui.PumpUntil(() => window.Profiling is not { HasExited: false }, "the program to end in the snapshot's collection");
    }

    /// <summary>An agent's memory snapshot given up while its dump is on disk leaves none there once the dump's writer and
    /// reader have ended; the program goes on, and the next snapshot is taken as before.</summary>
    private void An_agents_memory_snapshot_given_up_as_its_dump_is_written_leaves_no_dump_behind(MainWindow window)
    {
        Start(window, "Quitter", "wait");
        int program = window.Profiling!.ProcessId;
        using CancellationTokenSource giveUp = new();
        Task<(MemorySnapshot? Heap, string? Note)> taking = window.MemorySnapshotUnaskedAsync(giveUp.Token);
        Ui.PumpUntil(() => Dumps(program).Length > 0 || taking.IsCompleted, "the snapshot's dump to be written", TimeSpan.FromMinutes(1));
        Assert.False(taking.IsCompleted, "The snapshot was over before its dump was seen on disk");
        giveUp.Cancel();
        (MemorySnapshot? heap, string? note) = Ui.Await(taking, "the snapshot given up", TimeSpan.FromMinutes(1));
        Assert.Null(heap);
        Assert.Equal("it was stopped", note);
        Ui.PumpUntil(() => Dumps(program).Length == 0, "the given-up snapshot's dump to be deleted", TimeSpan.FromMinutes(1));
        Assert.False(window.Profiling.HasExited, "The program ended with its snapshot given up");
        Snapshot(window, 1);
        window.Profiling.Kill();
    }

    /// <summary>This process's dumps of a program in the temporary folder.</summary>
    private static string[] Dumps(int program) => Directory.GetFiles(ProfilingSession.DumpFolder, $"passenger-heap-{Environment.ProcessId}-{program}-*.dmp");

    /// <summary>Starts a mode of the shared profiler project under the profiler until it says it is ready (having been
    /// <paramref name="sent"/> a line to say back, for a program that says nothing by itself).</summary>
    private void Start(MainWindow window, string name, string mode, string? sent = null)
    {
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration { Name = name, Project = apps.ProjectPath, Arguments = mode }], name);
        StartProfiled(window, sent);
    }

    private static void StartProfiled(MainWindow window, string? sent = null)
    {
        Task<Words?> started = window.ProfileAsync();
        Ui.Launched(window, started, "the build and the start", TimeSpan.FromMinutes(3));
        if (sent is not null)
        {
            window.Profiling!.Input!.Write(sent);
            window.Profiling.Input.Flush();
        }
        Ui.PumpUntil(() => Console(window).Contains("ready", StringComparison.Ordinal), "the program to be ready");
    }

    /// <summary>Leaves the open solution and resets prompts and window bounds between steps sharing one window.</summary>
    private static void ResetWindow(MainWindow window)
    {
        Ui.ResetPrompts(window);
        window.Width = 1400;
        window.Height = 900;
        if (window.Folder is not null)
        {
            Assert.Null(window.CloseSolution());
        }
        Ui.Settle();
    }

    /// <summary>Restores the shared multi-mode profiler console project and the .NET 11 project in parallel once.</summary>
    public sealed class Fixtures : IAsyncLifetime
    {
        public Apps Apps { get; } = new();

        public Eleven Eleven { get; } = new();

        public async ValueTask InitializeAsync() => await Task.WhenAll(Apps.InitializeAsync().AsTask(), Eleven.InitializeAsync().AsTask());

        public async ValueTask DisposeAsync() => await Task.WhenAll(Apps.DisposeAsync().AsTask(), Eleven.DisposeAsync().AsTask());
    }

    /// <summary>One console project holding all memory-snapshot test modes selected by args[0], restored and built once
    /// so UpToDate skips rebuilding across Grower, Cacher, Million, Echo, Keeper, Ender, Finalized and Quitter.</summary>
    public sealed class Apps : SharedProject
    {
        public Apps()
            : base("memory-apps-")
        {
            File.WriteAllText(PathOf("Apps.csproj"),
                $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
                + "    <ImplicitUsings>enable</ImplicitUsings>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n");
            File.WriteAllText(PathOf("Program.cs"), """
                using System.Runtime.CompilerServices;
                using System.Runtime.InteropServices;

                switch (args[0])
                {
                    case "grower":
                        Holder.Run();
                        break;
                    case "cacher":
                        Cache.Run();
                        break;
                    case "million":
                        Heap.Run();
                        break;
                    case "echo":
                        Echo.Run();
                        break;
                    case "wait":
                        Console.WriteLine("ready");
                        Console.ReadLine();
                        break;
                    case "finalized":
                        Ender.Arm();
                        Console.WriteLine("ready");
                        Console.ReadLine();
                        break;
                }

                static class Holder
                {
                    public static readonly List<Survivor> Survivors = [];
                    public static List<Doomed>? Doomed = [];
                    public static readonly List<Leak> Leaks = [];
                    public static readonly List<AnEntryWhoseTypeNameRunsLongerThanTheTypeColumnHasRoomForAtAnyWidth> Entries = [];
                    private static readonly List<byte[]> ballast = [];

                    public static void Run()
                    {
                        Start();
                        Console.WriteLine("ready");
                        while (Console.ReadLine() is { } line)
                        {
                            Grow(4000);
                            Console.WriteLine("grown");
                        }
                    }

                    [MethodImpl(MethodImplOptions.NoInlining)]
                    public static void Start()
                    {
                        for (int i = 0; i < 500; i++)
                        {
                            Survivors.Add(new Survivor(i));
                            ballast.Add(new byte[200]);
                        }
                        for (int i = 0; i < 300; i++)
                        {
                            Doomed!.Add(new Doomed());
                        }
                    }

                    [MethodImpl(MethodImplOptions.NoInlining)]
                    public static void Grow(int count)
                    {
                        Doomed = null;
                        ballast.Clear();
                        for (int i = 0; i < count; i++)
                        {
                            Leaks.Add(new Leak(i));
                        }
                        for (int i = 0; i < count / 2; i++)
                        {
                            Entries.Add(new AnEntryWhoseTypeNameRunsLongerThanTheTypeColumnHasRoomForAtAnyWidth(i));
                        }
                        long garbage = 0;
                        for (int i = 0; i < 200_000; i++)
                        {
                            garbage += new byte[100].Length;
                        }
                        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                        GC.KeepAlive(garbage);
                    }
                }

                sealed class Survivor(int number) { public int Number { get; } = number; }
                sealed class Doomed { public long Value { get; } = 1; }
                sealed class Leak(int number) { public int Number { get; } = number; }
                sealed class AnEntryWhoseTypeNameRunsLongerThanTheTypeColumnHasRoomForAtAnyWidth(int number) { public int Number { get; } = number; }

                static class Cache
                {
                    public static readonly List<Entry> Entries = [];

                    public static void Run()
                    {
                        Fill(1000);
                        GCHandle handle = Hold();
                        Console.WriteLine("ready");
                        Console.ReadLine();
                        handle.Free();
                    }

                    [MethodImpl(MethodImplOptions.NoInlining)]
                    public static void Fill(int count)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            Entries.Add(new Entry($"entry {i}", new byte[64]));
                        }
                    }

                    [MethodImpl(MethodImplOptions.NoInlining)]
                    public static GCHandle Hold() => GCHandle.Alloc(new Entry("held", new byte[64]));
                }

                sealed class Entry(string name, byte[] data)
                {
                    public string Name { get; } = name;
                    public byte[] Data { get; } = data;
                }

                static class Heap
                {
                    public static readonly List<Node> Nodes = [];

                    public static void Run()
                    {
                        Add(1_000_000);
                        Console.WriteLine("ready");
                        while (Console.ReadLine() is { } line)
                        {
                            Add(200_000);
                            Console.WriteLine("added");
                        }
                    }

                    [MethodImpl(MethodImplOptions.NoInlining)]
                    public static void Add(int count)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            Nodes.Add(new Node(i) { Before = Nodes.Count > 0 ? Nodes[^1] : null });
                        }
                    }
                }

                sealed class Node(int number)
                {
                    public int Number { get; } = number;

                    public Node? Before { get; init; }
                }

                static class Echo
                {
                    public static void Run()
                    {
                        Stream input = Console.OpenStandardInput();
                        Stream output = Console.OpenStandardOutput();
                        byte[] buffer = new byte[4096];
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            output.Write(buffer, 0, read);
                            output.Flush();
                        }
                    }
                }

                static class Ender
                {
                    public static readonly List<Kept> Held = [.. Enumerable.Range(0, 100).Select(i => new Kept(i))];
                    private static Exiter? armed = new();

                    public static void Arm()
                    {
                        GC.Collect();
                        GC.Collect();
                        armed = null;
                    }
                }

                sealed class Kept(int number) { public int Number { get; } = number; }

                sealed class Exiter
                {
                    ~Exiter() => System.Diagnostics.Process.GetCurrentProcess().Kill();
                }
                """);
            Directory.CreateDirectory(PathOf("bin"));
        }

        public string ProjectPath => Path.Combine(PathNames.Canonical(Folder), "Apps.csproj");
    }

    /// <summary>A .NET 11 console project restored once alongside <see cref="Apps"/> for the .NET 11 snapshot step.</summary>
    public sealed class Eleven : SharedProject
    {
        public Eleven()
            : base("memory-eleven-")
        {
            File.WriteAllText(PathOf("Eleven.csproj"),
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net11.0</TargetFramework>\n"
                + "    <ImplicitUsings>enable</ImplicitUsings>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n");
            File.WriteAllText(PathOf("Program.cs"), """
                using System.Runtime.CompilerServices;
                Kept.Fill(100);
                Console.WriteLine("ready");
                Console.ReadLine();
                static class Kept
                {
                    public static readonly List<Item> Items = [];

                    [MethodImpl(MethodImplOptions.NoInlining)]
                    public static void Fill(int count)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            Items.Add(new Item(i));
                        }
                    }
                }
                sealed class Item(int number) { public int Number { get; } = number; }
                """);
            Directory.CreateDirectory(PathOf("bin"));
        }
    }

    /// <summary>Under Cubicle's default layout at the least window, 640 high, the profiler stands alone across the bottom's
    /// whole width, its Memory page with a few of its types in sight (#3280); then the window as it was.</summary>
    private static void InCubiclesBottom(MainWindow window, MemoryView memory)
    {
        DockLayout own = window.DockHost.Capture();
        Passenger.App.Settings.AppSettings settings = window.Settings;
        (double Width, double Height) size = (window.Width, window.Height);
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            (window.Width, window.Height) = (MainWindow.SmallestWidth, 640);
            Assert.True(window.Perform(AppActions.RestoreDefaultLayout), "Restore Default Layout was refused");
            window.DockHost.Show(ToolWindowIds.Profiler);
            Ui.Settle();
            DockPanel place = window.ProfilerView.GetVisualAncestors().OfType<DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane));
            Grid bottom = (Grid)place.GetVisualParent()!;
            Assert.True(Math.Abs(place.Bounds.Width - bottom.Bounds.Width) < 1,
                $"In Cubicle's layout at {window.Bounds.Width} by {window.Bounds.Height} the profiler stands {place.Bounds.Width:0.#} wide in a bottom {bottom.Bounds.Width:0.#} wide, beside another place there");
            Assert.True(memory.TypesGrid.IsEffectivelyVisible && memory.TypesGrid.Bounds.Height >= 3 * ListRow.Height,
                $"In Cubicle's layout at {window.Bounds.Width} by {window.Bounds.Height} the Memory page's types stand {memory.TypesGrid.Bounds.Height:0.#} high, too few to read where three are in sight");
        }
        finally
        {
            window.ApplySettings(settings);
            window.DockHost.Apply(own);
            (window.Width, window.Height) = size;
            Ui.Settle();
        }
    }

    /// <summary>Whether a table's title lies whole within what its sideways scroller shows.</summary>
    private static bool InSight(Control part, ScrollViewer across) =>
        part.TranslatePoint(default, across) is { } at && InSight(new Rect(at, part.Bounds.Size), across);

    /// <summary>Whether a part of a table's view lies whole within what its sideways scroller shows.</summary>
    private static bool InSight(Rect drawn, ScrollViewer across) => drawn.X >= -0.5 && drawn.Right <= across.Viewport.Width + 0.5;

    /// <summary>Whether what ends at <paramref name="end"/> in the table's view ends left of the rows' upright scroll bar,
    /// which lies over what reaches it.</summary>
    private static bool ClearOf(double end, ScrollBar upright, ScrollViewer across) =>
        upright.TranslatePoint(default, across) is { } bar && end <= bar.X + 0.5;

    /// <summary>A title's cell, its button where it sorts.</summary>
    private static Control TitleOf(ColumnTitles titles, int column) => (Control?)titles.Titles[column].GetVisualAncestors().OfType<Button>().FirstOrDefault() ?? titles.Titles[column];

    /// <summary>Where a row's cell draws its words in the table's view; empty where it draws none.</summary>
    private static Rect Drawn(CellGrid grid, int row, int column, Visual view) =>
        grid.WordsAt(row, column) is { } words && grid.TranslatePoint(words.TopLeft, view) is { } at ? new Rect(at, words.Size) : default;

    /// <summary>Where a title's words begin in the table's view, as its text is laid.</summary>
    private static double WordsFrom(Control cell, Visual view)
    {
        TextBlock words = cell as TextBlock ?? cell.GetVisualDescendants().OfType<TextBlock>().First();
        return words.TranslatePoint(new Point(words.TextLayout.HitTestTextPosition(0).X, 0), view)?.X ?? throw new InvalidOperationException("The title is off the table");
    }

    /// <summary>Where a title ends in the table's view.</summary>
    private static double EndOf(Control cell, Visual view) =>
        cell.TranslatePoint(new Point(cell.Bounds.Width, 0), view)?.X ?? throw new InvalidOperationException("The title is off the table");

    /// <summary>Where a title draws in the table's view, past any part of it cut away.</summary>
    private static Rect Shown(Control cell, Visual view)
    {
        Rect drawn = cell.Clip is { } clip ? clip.Bounds : new Rect(cell.Bounds.Size);
        Point from = cell.TranslatePoint(drawn.TopLeft, view) ?? throw new InvalidOperationException("The title is off the table");
        return new Rect(from, drawn.Size);
    }

    /// <summary>Whether a table's rows' upright scroll bar stands whole at the right edge of what its sideways scroller shows.</summary>
    private static bool AtRightEdge(ScrollBar upright, ScrollViewer across) =>
        upright.IsEffectivelyVisible && upright.TranslatePoint(default, across) is { } at && Math.Abs(at.X + upright.Bounds.Width - across.Viewport.Width) < 1;

    /// <summary>Get Memory Snapshot pressed, and its snapshot listed.</summary>
    private static MemorySnapshot Snapshot(MainWindow window, int number)
    {
        // Where only the runtime can write it, into the program's output (Linux's ptrace_scope), that is let.
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Ui.ClickButton(window.ProfilerView, "Get Memory Snapshot");
        // Bounded, so a createdump that never finishes fails here, not the run.
        Ui.PumpUntil(() => window.ProfilerView.Memory?.Number == number || window.Status?.StartsWith("No memory snapshot", StringComparison.Ordinal) == true,
            $"memory snapshot #{number}", TimeSpan.FromMinutes(2));
        Assert.True(window.ProfilerView.Memory?.Number == number, window.Status);
        Ui.Settle();
        return window.ProfilerView.Memory!;
    }

    /// <summary>A table's row chosen and given the keys, as a click on it gives them.</summary>
    private static void Focus(CellGrid grid, object row)
    {
        int at = Enumerable.Range(0, grid.Table!.RowCount).First(i => Equals(grid.Table.StandsFor(i), row));
        grid.Choose((at, 0), (at, 0));
        Ui.Settle();
        Assert.True(grid.Focus(), "The chosen row's table could not take the keys");
    }

    /// <summary>A row chosen and given the keys, as a click on it gives them.</summary>
    private static void Focus(ListBox list, object row)
    {
        list.SelectedItem = row;
        list.ScrollIntoView(row);
        Ui.Settle();
        Assert.True(list.ContainerFromItem(row)?.Focus() == true, "The chosen row could not take the keys");
    }

    private static string Console(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();
}
