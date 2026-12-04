using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The Explorer with every folder open, thousands of rows long: its scrollbar's thumb stays under the pointer
/// through a drag, a scroll step hands the rows on screen other files rather than making them again, and what the UI
/// thread does for a step, a file written elsewhere or File Nesting turned off costs what it does in a short list.</summary>
[SameOnEverySystem]
public sealed class ExplorerLongListTests : IDisposable
{
    private readonly List<string> folders = [];

    public void Dispose()
    {
        foreach (string folder in folders)
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Down a long list and back up the scrollbar's thumb stays under the pointer moving no file, and a scroll step
    /// hands its rows other files at the cost of a short list's, as one flow, each step the check one test made in an
    /// instance of its own.</summary>
    [AvaloniaFact]
    public void The_Explorers_long_list_scrolls_under_the_pointer_and_reuses_its_rows()
    {
        Flow.StepApart<ExplorerLongListTests>("dragging the scrollbars thumb down the long list and back up at another display scale keeps it under the pointer to each end and moves no file", t => t.Dragging_the_scrollbars_thumb_down_the_long_list_and_back_up_at_another_display_scale_keeps_it_under_the_pointer_to_each_end_and_moves_no_file());
        Flow.StepApart<ExplorerLongListTests>("a scroll step down the long list hands its rows other files never making a row again and costs what it does in a short one", t => t.A_scroll_step_down_the_long_list_hands_its_rows_other_files_never_making_a_row_again_and_costs_what_it_does_in_a_short_one());
    }

    /// <summary>The thumb dragged to the track's end at 100%, then back to its top at 125%, where the pointer's places fall
    /// between the bar's pixels.</summary>
    private void Dragging_the_scrollbars_thumb_down_the_long_list_and_back_up_at_another_display_scale_keeps_it_under_the_pointer_to_each_end_and_moves_no_file()
    {
        string folder = Folder(areas: 20, parts: 6, files: 10);
        int files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count();
        MainWindow window = Open(folder);
        ListBox rows = window.ExplorerView.Rows();
        Drag(window, ThumbOf(rows), 12);
        Assert.True(rows.ContainerFromItem(window.ExplorerView.Tree.Rows[^1]) is not null,
            "The thumb dragged to the end of its track left the list's last row out of sight");
        window.ApplySettings(window.Settings with { DisplayScale = 1.25 });
        Ui.Settle();
        Drag(window, ThumbOf(rows), -12);
        Assert.True(rows.ContainerFromItem(window.ExplorerView.Tree.Rows[0]) is not null,
            "The thumb dragged to the top of its track at a 125% display scale left the list's first row out of sight");
        Assert.Equal(files, Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count());
        Assert.All(Directory.EnumerateDirectories(folder), area => Assert.Equal(6, Directory.EnumerateDirectories(area).Count()));
        window.Close();
    }

    /// <summary>Drags a scrollbar's thumb from its middle by <paramref name="step"/> of the window's units at a time to its
    /// track's end that way, holding it under the pointer at each step, and on past the end, where it is let go.</summary>
    private static void Drag(MainWindow window, Thumb thumb, double step)
    {
        double scale = window.Settings.DisplayScale;
        Point grip = Centre(thumb, window);
        Rect bar = Bounds(thumb.FindAncestorOfType<ScrollBar>()!, window);
        double half = Bounds(thumb, window).Height / 2;
        window.MouseMove(grip, RawInputModifiers.None);
        Ui.Settle();
        window.MouseDown(grip, MouseButton.Left);
        Ui.Settle();
        int steps = 0;
        for (Point at = grip + new Point(0, step); at.Y > bar.Top + half + 2 && at.Y < bar.Bottom - half - 2; at += new Point(0, step))
        {
            window.MouseMove(at, RawInputModifiers.LeftMouseButton);
            Ui.Settle();
            steps++;
            double off = Centre(thumb, window).Y - at.Y;
            Assert.True(Math.Abs(off) <= 2,
                $"After {steps} steps of a drag {(step > 0 ? "down" : "up")} at a {scale * 100:0}% display scale the thumb's middle is {off:0.#} px from the pointer: "
                + "the thumb slipped from under it, or stopped following it, the press on it taken for the start of a drag of the row the scrollbar lies over");
        }
        Point end = new(grip.X, step > 0 ? bar.Bottom + 20 : bar.Top - 20);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Ui.Settle();
        window.MouseUp(end, MouseButton.Left);
        Ui.Settle();
        Assert.True(steps >= 20, $"The bar's track gave the drag {(step > 0 ? "down" : "up")} at a {scale * 100:0}% display scale only {steps} steps");
    }

    private void A_scroll_step_down_the_long_list_hands_its_rows_other_files_never_making_a_row_again_and_costs_what_it_does_in_a_short_one()
    {
        (long shortStep, int shortMade) = Steps(Folder(areas: 2, parts: 3, files: 8));
        (long longStep, int longMade) = Steps(Folder(areas: 30, parts: 10, files: 10));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"A wheel step allocated {shortStep / 1024} KB on the UI thread over 57 rows, {longStep / 1024} KB over 3,331; a page down made {shortMade} and {longMade} rows again");
        Assert.True(shortMade == 0 && longMade == 0,
            $"Scrolling made {shortMade} rows of the short list and {longMade} of the long one again, where each container keeps its row and is handed "
            + "another file: every row scrolled into view was built and styled anew, which a long list pays for on every frame of a thumb's drag");
        Assert.True(longStep <= shortStep + (64 * 1024),
            $"A wheel step allocated {longStep / 1024} KB on the UI thread over 3,331 rows, against {shortStep / 1024} KB over 57: a step costs the list's length");

        // The least a wheel step allocated on the UI thread, and the rows a page down the bar's track made again.
        (long Least, int Made) Steps(string folder)
        {
            MainWindow window = Open(folder);
            ListBox rows = window.ExplorerView.Rows();
            Point middle = Centre(rows, window);
            long least = long.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.MouseWheel(middle, new Vector(0, -1));
                Ui.Settle();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            HashSet<TextBlock> names = [.. rows.GetRealizedContainers().Select(Name)];
            ExplorerNode top = (ExplorerNode)rows.GetRealizedContainers().MinBy(rows.IndexFromContainer)!.DataContext!;
            Ui.Click(ThumbOf(rows).FindAncestorOfType<ScrollBar>()!.GetVisualDescendants().OfType<RepeatButton>().Single(b => b.Name == "PART_PageDownButton"));
            Assert.True(rows.ContainerFromItem(top) is null, "A click on the bar's track below its thumb left the list where it was");
            int made = rows.GetRealizedContainers().Count(row => !names.Contains(Name(row)));
            window.Close();
            return (least, made);
        }

        static TextBlock Name(Control row) => row.GetVisualDescendants().OfType<TextBlock>().First();
    }

    /// <summary>A folder of areas, each of parts, each of files, with nothing else in it.</summary>
    private string Folder(int areas, int parts, int files)
    {
        string folder = PathNames.Canonical(TestFolders.Create("long-"));
        folders.Add(folder);
        for (int a = 0; a < areas; a++)
        {
            for (int p = 0; p < parts; p++)
            {
                for (int f = 0; f < files; f++)
                {
                    TestFolders.Write(folder, $"Area{a:00}/Part{p:00}/File{f:00}.cs", "class C { }\n");
                }
            }
        }
        return folder;
    }

    /// <summary>A solution of one project, its folder holding areas, each of parts, each of files.</summary>
    private string Solution(int areas, int parts, int files)
    {
        string folder = Folder(0, 0, 0);
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop/Shop.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Shop/Shop.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        for (int a = 0; a < areas; a++)
        {
            for (int p = 0; p < parts; p++)
            {
                for (int f = 0; f < files; f++)
                {
                    TestFolders.Write(folder, $"Shop/Area{a:00}/Part{p:00}/File{f:00}.cs", "class C { }\n");
                }
            }
        }
        return folder;
    }

    /// <summary>The window on a folder, every folder of the Explorer opened as a click on its chevron opens it.</summary>
    private static MainWindow Open(string folder)
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        ExplorerTree tree = window.ExplorerView.Tree;
        for (int i = 0; i < tree.Rows.Count; i++)
        {
            if (tree.Rows[i] is { HasChildren: true, IsExpanded: false } row)
            {
                tree.Toggle(row);
            }
        }
        Ui.Settle();
        return window;
    }

    private static Thumb ThumbOf(ListBox rows) =>
        rows.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Orientation.Vertical && b.IsEffectivelyVisible)
            .GetVisualDescendants().OfType<Thumb>().First();

    private static Point Centre(Control control, Visual within) => Bounds(control, within).Center;

    /// <summary>A control's bounds in another's units, a display scale between them taken in.</summary>
    private static Rect Bounds(Control control, Visual within) =>
        new(control.TranslatePoint(default, within) ?? throw new Xunit.Sdk.XunitException($"{control.GetType().Name} is not laid out"),
            control.TranslatePoint(new Point(control.Bounds.Width, control.Bounds.Height), within)!.Value);
}
