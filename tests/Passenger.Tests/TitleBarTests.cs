using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The toolbar is the main window's title bar: the window's title (solution and file) still named for the
/// taskbar, Alt+Tab and Mission Control, the bar's empty space moving the window and a double click on it maximizing it,
/// what is on the bar keeping its own clicks; the window's buttons at its right on Windows and Linux, macOS's traffic
/// lights' room at its left; and on Linux alone the choice of the merged bar, on at first, a right press on it showing
/// the window manager's menu. Where Windows decides what a press in the bar is (its caption, a button, the bar's own),
/// the roles it asks are checked, as no test sees the system's own window.</summary>
[AboutMacOS]
public sealed class TitleBarTests : IDisposable
{
    private readonly string folder = TestFolders.Create("title-bar-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Where the title bar is merged its empty space and the space beside the menus' titles move the window, a
    /// double click maximising it, as one flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void The_merged_title_bar_moves_the_window_and_keeps_the_menus_clicks()
    {
        Flow.StepApart<TitleBarTests>("the toolbar is the title bar whose empty space moves the window and a double click on it maximizes it", t => t.The_toolbar_is_the_title_bar_whose_empty_space_moves_the_window_and_a_double_click_on_it_maximizes_it());
        Flow.StepApart<TitleBarTests>("the main menus titles on the bar keep their clicks and the space beside them still moves the window", t => t.The_main_menus_titles_on_the_bar_keep_their_clicks_and_the_space_beside_them_still_moves_the_window());
        Flow.StepApart<TitleBarTests>("the toolbars own row under the bar moves the window where it is empty and never by what stands in it", t => t.The_toolbars_own_row_under_the_bar_moves_the_window_where_it_is_empty_and_never_by_what_stands_in_it());
    }

    private void The_toolbar_is_the_title_bar_whose_empty_space_moves_the_window_and_a_double_click_on_it_maximizes_it()
    {
        MainWindow window = Open();
        Assert.SkipUnless(window.TitleBarMerged, $"This desktop keeps the system's title bar: {TitleBars.NotOnThisDesktop}");
        Assert.True(window.ExtendClientAreaToDecorationsHint, "The window did not extend into its frame, so the system's title bar stays over the toolbar");
        // The name the taskbar, Alt+Tab and Mission Control show, which the bar does not draw.
        Assert.Equal($"{Path.GetFileName(folder)} – One.cs", window.Title);
        Assert.DoesNotContain(Bar(window).GetVisualDescendants().OfType<TextBlock>(), text => text.Text == window.Title);

        // Windows takes a press on the bar's empty space as one on its own caption: moving, snapping, the window menu.
        Point empty = EmptySpace(window);
        Assert.Equal(OperatingSystem.IsWindows() ? WindowDecorationsElementRole.TitleBar : null, ChromeAt(window, empty));
        Click(window, empty);
        Assert.True(window.MovesStarted == 1, "A press on the bar's empty space did not move the window");
        AsksForTheWindowMenu(window, empty, "the title bar's empty space");

        // What is on the bar keeps its clicks: Windows hands them to it.
        foreach (Button button in Bar(window).GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && !b.Classes.Contains(StyleClasses.WindowButton)))
        {
            Assert.True(ChromeAt(window, Ui.Centre(button, window)) == WindowDecorationsElementRole.User,
                $"Windows would take a press on the toolbar's {button.Name ?? ToolTip.GetTip(button)} as one on its caption, moving the window instead of clicking it");
        }
        Button settings = Bar(window).GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SettingsButton");
        Click(window, Ui.Centre(settings, window));
        Assert.IsType<SettingsDialog>(window.Frontmost);
        Assert.True(window.MovesStarted == 1, "A click on the toolbar's Settings moved the window");
        window.Frontmost.Close();
        Ui.Settle();

        // A double click does what the system's own title bar's does: maximize and restore (macOS: as its settings say).
        WindowState? doubled = TitleBars.DoubleClicked(WindowState.Normal);
        DoubleClick(window, empty);
        Assert.Equal(doubled ?? WindowState.Normal, window.WindowState);
        if (window.WindowState == WindowState.Maximized)
        {
            DoubleClick(window, empty + new Point(40, 0));
            Assert.True(window.WindowState == WindowState.Normal, "A second double click on the bar did not restore the window");
        }
        window.WindowState = WindowState.Normal;
        window.Close();
    }

    private void The_main_menus_titles_on_the_bar_keep_their_clicks_and_the_space_beside_them_still_moves_the_window()
    {
        // The menu on the toolbar, as on Windows and Linux, rather than in macOS's own menu bar.
        MainWindow.SystemMenuBar = false;
        try
        {
            // Wide enough for several titles beside Windows' own window buttons.
            MainWindow window = Open(width: 1600);
            Assert.SkipUnless(window.TitleBarMerged, $"This desktop keeps the system's title bar: {TitleBars.NotOnThisDesktop}");
            window.ApplySettings(window.Settings with { MainMenuLook = MainMenuLook.MenuBar });
            Ui.Settle();
            Button[] titles = [.. Find<Control>(window, "MainMenuPlace").GetVisualChildren().OfType<Button>().Where(b => b.Tag is string && b.IsHitTestVisible)];
            Assert.True(titles.Length > 3, $"The bar shows {titles.Length} of the main menu's titles at 1600 wide");
            foreach (Button title in titles)
            {
                Assert.True(ChromeAt(window, Ui.Centre(title, window)) == WindowDecorationsElementRole.User,
                    $"Windows would take a press on the bar's {title.Content} as one on its caption, moving the window instead of opening the menu");
            }
            Assert.Equal(OperatingSystem.IsWindows() ? WindowDecorationsElementRole.TitleBar : null, ChromeAt(window, EmptySpace(window)));
            window.Close();
        }
        finally
        {
            MainWindow.SystemMenuBar = OperatingSystem.IsMacOS();
        }
    }

    private void The_toolbars_own_row_under_the_bar_moves_the_window_where_it_is_empty_and_never_by_what_stands_in_it()
    {
        // The menus on the title bar, as on Windows and Linux, so the row stands under it.
        MainWindow.SystemMenuBar = false;
        try
        {
            MainWindow window = Open(width: 1600);
            Assert.SkipUnless(window.TitleBarMerged, $"This desktop keeps the system's title bar: {TitleBars.NotOnThisDesktop}");
            window.ApplySettings(window.Settings with { Toolbar = ToolbarPlace.Row });
            Ui.Settle();
            Border row = Find<Border>(window, "ToolRow");
            Rect whole = Placed(window, row);
            (string? Name, Rect At, bool Greyed)[] shown = [.. row.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Opacity > 0).Select(b => (b.Name, Placed(window, b), !b.IsEffectivelyEnabled)).OrderBy(b => b.Item2.Left)];
            Assert.True(shown.Length > 10 && shown.Any(b => b.Greyed), $"The row shows {string.Join(", ", shown.Select(b => b.Name))}, {shown.Count(b => b.Greyed)} of them greyed");

            // A greyed button is as much a button as one that takes the press, and what is between two is no empty room.
            List<string> moving = [];
            foreach ((string? name, Rect at, bool greyed) in shown)
            {
                Press(name, at.Center, pressed: greyed);
            }
            foreach (((string? before, Rect left, _), (string? after, Rect right, _)) in shown.Zip(shown.Skip(1)))
            {
                Press($"the gap between {before} and {after}", new Point((left.Right + right.Left) / 2, left.Center.Y), pressed: true);
            }
            Assert.True(moving.Count == 0, $"The window is taken hold of by {string.Join(", ", moving)}");

            Point empty = new((shown[^1].At.Right + whole.Right) / 2, whole.Center.Y);
            Assert.Equal(OperatingSystem.IsWindows() ? WindowDecorationsElementRole.TitleBar : null, ChromeAt(window, empty));
            Click(window, empty);
            Assert.True(window.MovesStarted == 1, "A press on the toolbar's row where it is empty did not move the window, as one on the title bar over it does");
            AsksForTheWindowMenu(window, empty, "the toolbar's row where it is empty");
            WindowState? doubled = TitleBars.DoubleClicked(WindowState.Normal);
            DoubleClick(window, empty);
            Assert.Equal(doubled ?? WindowState.Normal, window.WindowState);
            window.WindowState = WindowState.Normal;
            window.Close();

            void Press(string? what, Point at, bool pressed)
            {
                int moves = window.MovesStarted;
                if (pressed)
                {
                    Click(window, at);
                }
                if (window.MovesStarted != moves || ChromeAt(window, at) != WindowDecorationsElementRole.User)
                {
                    moving.Add($"{what} at {at}, which is {ChromeAt(window, at)?.ToString() ?? "nothing"} to Windows and started {window.MovesStarted - moves} moves");
                }
            }
        }
        finally
        {
            MainWindow.SystemMenuBar = OperatingSystem.IsMacOS();
        }
    }

    [AvaloniaFact]
    public void The_window_buttons_stand_at_the_bars_right_end_and_minimize_maximize_and_close_the_window()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), "macOS's own traffic lights are the window's buttons");
        MainWindow window = Open();
        Assert.SkipUnless(window.TitleBarMerged, $"This desktop keeps the system's title bar: {TitleBars.NotOnThisDesktop}");
        Button minimize = Find<Button>(window, "MinimizeButton");
        Button maximize = Find<Button>(window, "MaximizeButton");
        Button close = Find<Button>(window, "CloseButton");
        Assert.True(minimize.IsEffectivelyVisible && maximize.IsEffectivelyVisible && close.IsEffectivelyVisible, "The bar shows no window buttons");
        // At the bar's right end: the window's, but for Linux's edge where Passenger draws the frame.
        Control root = Find<Control>(window, "Root");
        Assert.Equal(root.TranslatePoint(new Point(root.Bounds.Width, 0), window)!.Value.X, close.TranslatePoint(new Point(close.Bounds.Width, 0), window)!.Value.X, 1);
        // Windows takes them as its own caption buttons: Windows 11's snap layouts open over the maximize button.
        Assert.Equal(WindowDecorationsElementRole.MinimizeButton, ChromeAt(window, Ui.Centre(minimize, window)));
        Assert.Equal(WindowDecorationsElementRole.MaximizeButton, ChromeAt(window, Ui.Centre(maximize, window)));
        Assert.Equal(WindowDecorationsElementRole.CloseButton, ChromeAt(window, Ui.Centre(close, window)));

        Click(window, Ui.Centre(maximize, window));
        Assert.Equal(WindowState.Maximized, window.WindowState);
        Assert.True(AutomationProperties.GetName(maximize) == "Restore", "The maximized window's button does not offer to restore it");
        Click(window, Ui.Centre(maximize, window));
        Assert.Equal(WindowState.Normal, window.WindowState);
        Click(window, Ui.Centre(minimize, window));
        Assert.Equal(WindowState.Minimized, window.WindowState);
        window.WindowState = WindowState.Normal;
        Ui.Settle();

        bool closed = false;
        window.Closed += (_, _) => closed = true;
        Click(window, Ui.Centre(close, window));
        Assert.True(closed, "The bar's Close did not close the window");
    }

    [AvaloniaFact]
    public void On_macOS_the_bar_leaves_the_traffic_lights_their_room_at_its_left_but_in_full_screen()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The traffic lights are macOS's");
        MainWindow window = Open();
        Control start = Find<Control>(window, "ToolbarStart");
        Assert.False(Find<Control>(window, "WindowButtons").IsVisible, "The bar draws window buttons of its own beside macOS's");
        Assert.True(start.TranslatePoint(default, window)!.Value.X >= 72, "The project widget stands where macOS draws the traffic lights");
        window.WindowState = WindowState.FullScreen;
        Ui.Settle();
        Assert.True(start.TranslatePoint(default, window)!.Value.X < 20, "In full screen, with no traffic lights, the bar still leaves their room");
        window.WindowState = WindowState.Normal;
        window.Close();
    }

    /// <summary>macOS's own buttons in the middle of a bar of each height Passenger's takes, at the size and the distances the
    /// system gives them, and there still once macOS has laid them out again for the window's new size or look: asked of AppKit
    /// for a window never shown, by a program of its own, as AppKit makes windows on a process's first thread alone. Where the
    /// Mac has Apple's vtool, as a program built with macOS 26's SDK too, whose buttons stand further apart (#4318).</summary>
    [Fact]
    public async Task macOSs_own_buttons_stand_in_the_middle_of_the_bar_however_high_it_is_and_stay_there()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The buttons are macOS's");
        string program = Path.Combine(folder, "Buttons.dll");
        TestProjects.CompileProgram(program, ButtonsProgram, "the program asking AppKit for the buttons",
            [.. ((string[])["Passenger.dll", "Passenger.Core.dll", "Avalonia.Base.dll", "Avalonia.Controls.dll"]).Select(name => Path.Combine(AppContext.BaseDirectory, name))]);
        List<string> distances = [];
        string own = Path.Combine(Dotnet.Root(), "dotnet");
        foreach (string dotnet in File.Exists("/usr/bin/vtool") ? (string[])[own, await BuiltForNewerAsync(own)] : [own])
        {
            ChildResult said = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(dotnet, ["exec", program], folder), limit: TimeSpan.FromMinutes(1), cancel: TestContext.Current.CancellationToken);
            Assert.True(said.Succeeded, $"The program asking AppKit failed: {said.Error}{said.Output}");
            string[][] lines = [.. said.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('|'))];
            string system = lines[0][1];
            Assert.Equal(["40", "50", "36", "30", "60", "resized", "dark", "light"], lines[1..].Select(line => line[0]));
            foreach (string[] line in lines[1..])
            {
                Assert.True(line[1] == system, $"{line[0]}: the buttons have the sizes and distances {line[1]}, where the system gives them {system}");
                Assert.True(line[2] == "True", $"{line[0]}: the buttons' middles are not the bar's, or the first is not {MacWindowButtons.Left} in: {line[3]}");
            }
            distances.Add(system);
        }
        Assert.True(distances.Distinct().Count() == distances.Count, $"A program built with macOS 26's SDK has the buttons an older one has: {string.Join("; ", distances)}");
    }

    /// <summary>A .NET whose program says it was built with macOS 26.5's SDK, its runtime the one given.</summary>
    private async Task<string> BuiltForNewerAsync(string dotnet)
    {
        string root = Directory.CreateDirectory(Path.Combine(folder, "newer")).FullName;
        string made = Path.Combine(root, "dotnet");
        foreach (string part in (string[])["host", "shared"])
        {
            Directory.CreateSymbolicLink(Path.Combine(root, part), Path.Combine(Path.GetDirectoryName(dotnet)!, part));
        }
        foreach ((string tool, string[] arguments) in (IEnumerable<(string, string[])>)[
            ("/usr/bin/vtool", ["-set-build-version", "macos", "14.0", "26.5", "-replace", "-output", made, dotnet]), ("/usr/bin/codesign", ["--force", "--sign", "-", made])])
        {
            ChildResult done = await ChildProcesses.RunAsync(ChildProcesses.Command(tool, arguments, folder), limit: TimeSpan.FromMinutes(1), cancel: TestContext.Current.CancellationToken);
            Assert.True(done.Succeeded, $"{tool}: {done.Error}");
        }
        return made;
    }

    /// <summary>Says the system's own sizes and distances, then, for each height and each thing that has macOS lay the buttons
    /// out again, those the buttons then have, and whether they stand in the middle.</summary>
    private const string ButtonsProgram = """
        using System;
        using System.Linq;
        using System.Runtime.InteropServices;
        using Passenger.App;

        internal static class Buttons
        {
            [StructLayout(LayoutKind.Sequential)]
            private struct Rect { public double X, Y, W, H; }

            [DllImport("/usr/lib/libobjc.A.dylib")] private static extern nint objc_getClass(string name);
            [DllImport("/usr/lib/libobjc.A.dylib")] private static extern nint sel_registerName(string name);
            [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static extern nint Send(nint to, nint what);
            [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static extern nint Send(nint to, nint what, nint with);
            [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static extern nint Send(nint to, nint what, string with);
            [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static extern nint Make(nint to, nint what, Rect at, nuint style, nuint backing, byte later);
            [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static extern void Size(nint to, nint what, Rect at, byte shown);
            [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static extern Rect InRegisters(nint to, nint what);
            [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend_stret")] private static extern void InMemory(out Rect at, nint to, nint what);

            private static nint Send(nint to, string what) => Send(to, sel_registerName(what));

            private static Rect Frame(nint of)
            {
                if (RuntimeInformation.ProcessArchitecture != Architecture.X64) { return InRegisters(of, sel_registerName("frame")); }
                InMemory(out Rect at, of, sel_registerName("frame"));
                return at;
            }

            private static int Main()
            {
                NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
                // In no Dock and never in front: its window is made and not shown.
                Send(Send(objc_getClass("NSApplication"), "sharedApplication"), sel_registerName("setActivationPolicy:"), (nint)2);
                const nuint Titled = 1 | 2 | 4 | 8, WholeSize = 1 << 15;
                nint window = Make(Send(objc_getClass("NSWindow"), "alloc"), sel_registerName("initWithContentRect:styleMask:backing:defer:"), new Rect { W = 900, H = 600 }, Titled | WholeSize, 2, 1);
                Send(window, sel_registerName("setTitlebarAppearsTransparent:"), (nint)1);
                nint[] each = Enumerable.Range(0, 3).Select(at => Send(window, sel_registerName("standardWindowButton:"), (nint)at)).ToArray();
                nint holder = Send(Send(each[0], "superview"), "superview");
                string Given() { Rect[] at = each.Select(Frame).ToArray(); return $"{at[0].W}x{at[0].H} {at[1].X - at[0].X} {at[2].X - at[1].X}"; }
                Console.WriteLine("system|" + Given());
                MacWindowButtons kept = MacWindowButtons.Of(window);
                double bar = 0;
                void Say(string what)
                {
                    Rect over = Frame(holder), whole = Frame(Send(holder, "superview"));
                    Rect[] at = each.Select(Frame).ToArray();
                    bool stands = at.All(b => Math.Abs(whole.H - (over.Y + b.Y + b.H / 2) - bar / 2) < 0.01) && at[0].X == MacWindowButtons.Left && kept.Right == at[2].X + at[2].W;
                    Console.WriteLine($"{what}|{Given()}|{stands}|{string.Join(" ", at.Select(b => $"{b.X},{whole.H - (over.Y + b.Y + b.H / 2)}"))} of {bar}, the last ending at {kept.Right}");
                }
                foreach (double height in new double[] { 40, 50, 36, 30, 60 })
                {
                    kept.Place(bar = height);
                    Say($"{height}");
                }
                Size(window, sel_registerName("setFrame:display:"), new Rect { W = 700, H = 480 }, 0);
                Send(Send(holder, "superview"), "layoutSubtreeIfNeeded");
                Say("resized");
                foreach ((string what, string look) in new[] { ("dark", "NSAppearanceNameDarkAqua"), ("light", "NSAppearanceNameAqua") })
                {
                    nint name = Send(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), look);
                    Send(window, sel_registerName("setAppearance:"), Send(objc_getClass("NSAppearance"), sel_registerName("appearanceNamed:"), name));
                    Send(Send(holder, "superview"), "layoutSubtreeIfNeeded");
                    Say(what);
                }
                kept.Dispose();
                return 0;
            }
        }
        """;

    [AvaloniaFact]
    public void Linux_alone_offers_the_merged_title_bar_on_at_first_as_riders_merge_main_menu_with_window_title()
    {
        MainWindow window = Open();
        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Query = "merge main menu with window title";
        Ui.Settle();
        if (!TitleBars.Offered)
        {
            Assert.True(dialog.Pages.Count == 0, $"Settings offers the system's title bar on a system where the toolbar is always the title bar: {string.Join(", ", dialog.Pages)}");
            dialog.Close();
            window.Close();
            return;
        }
        Assert.Equal([SettingsDialog.LayoutPage], dialog.Pages);
        CheckBox merge = Editor<CheckBox>(dialog, "Merge main menu with window title");
        Assert.True(merge.IsChecked == true, "Merge main menu with window title is off before anyone turned it off");
        if (TitleBars.NotOnThisDesktop is { } why)
        {
            Assert.False(merge.IsEnabled, "The option can be changed on a desktop that keeps the system's title bar");
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == why.English);
            Assert.False(window.TitleBarMerged || window.ExtendClientAreaToDecorationsHint || Find<Control>(window, "WindowButtons").IsVisible,
                "A desktop that keeps the system's title bar has the toolbar as the title bar");
            Click(window, EmptySpace(window));
            Assert.True(window.MovesStarted == 0, "The toolbar under the system's title bar moves the window");
            dialog.Close();
            window.Close();
            return;
        }
        Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == TitleBars.OwnFrame.English);
        Assert.True(window.TitleBarMerged && window.ExtendClientAreaToDecorationsHint && Find<Control>(window, "WindowButtons").IsVisible,
            "On at first, the toolbar is not the title bar with the window's buttons");
        Click(window, EmptySpace(window));
        Assert.True(window.MovesStarted == 1, "The merged title bar's empty space did not move the window");
        RightClick(window, EmptySpace(window));
        Button settings = Bar(window).GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SettingsButton");
        RightClick(window, Ui.Centre(settings, window));
        Assert.True(window.WindowMenusAsked == 1, $"Right presses on the merged bar asked for the window manager's menu {window.WindowMenusAsked} times, not once (on its empty space)");
        Assert.True(window.MovesStarted == 1, "A right press on the merged bar moved the window");

        dialog.Change(s => s with { MergeMainMenuWithWindowTitle = false });
        dialog.Ok();
        Ui.Settle();
        Assert.False(window.TitleBarMerged || window.ExtendClientAreaToDecorationsHint || Find<Control>(window, "WindowButtons").IsVisible,
            "Turned off, the system's title bar did not come back over the toolbar");
        Click(window, EmptySpace(window));
        Assert.True(window.MovesStarted == 1, "The toolbar under the system's title bar moves the window");

        // On again, as every other window of the run has it.
        dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Change(s => s with { MergeMainMenuWithWindowTitle = true });
        dialog.Ok();
        Ui.Settle();
        Assert.True(window.TitleBarMerged, "Turned on again, the toolbar did not become the title bar");
        window.Close();
    }

    private MainWindow Open(double width = 1200)
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        MainWindow window = Ui.OpenFolder(folder, width: width);
        window.OpenFile("One.cs");
        Ui.Settle();
        return window;
    }

    private static Rect Placed(MainWindow window, Control control) => new(control.TranslatePoint(default, window) ?? default, control.Bounds.Size);

    private static Border Bar(MainWindow window) => Find<Border>(window, "Toolbar");

    private static T Find<T>(MainWindow window, string name) where T : Control =>
        window.FindControl<T>(name) ?? throw new InvalidOperationException($"The window has no {name}");

    /// <summary>Halfway between the bar's widgets at its left and those at its right.</summary>
    private static Point EmptySpace(MainWindow window)
    {
        Control start = Find<Control>(window, "ToolbarStart");
        Control end = Find<Control>(window, "ToolbarEnd");
        double left = start.TranslatePoint(new Point(start.Bounds.Width, 0), window)!.Value.X;
        double right = end.TranslatePoint(default, window)!.Value.X;
        Assert.True(right - left > 100, $"The bar has no empty space to take hold of between {left} and {right}");
        return new Point((left + right) / 2, Bar(window).Bounds.Height / 2);
    }

    /// <summary>What Windows is told a press there is: its caption, one of its buttons, the window's own (User), or nothing
    /// of the frame's. Avalonia answers Windows' non-client hit test (and X11's press) from this, which it keeps internal.</summary>
    private static WindowDecorationsElementRole? ChromeAt(MainWindow window, Point at)
    {
        System.Reflection.MethodInfo hitTest = typeof(IInputRoot).GetMethod("HitTestChromeElement", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Avalonia no longer answers the platform's chrome hit test by IInputRoot.HitTestChromeElement");
        return (WindowDecorationsElementRole?)hitTest.Invoke(window.GetPresentationSource(), [at]);
    }

    private static void Click(MainWindow window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Settle();
    }

    private static void RightClick(MainWindow window, Point at)
    {
        window.MouseDown(at, MouseButton.Right);
        window.MouseUp(at, MouseButton.Right);
        Ui.Settle();
    }

    /// <summary>Whether a right click there comes to the system's window menu, which no test sees: on Linux asked of the
    /// window manager, on Windows opened by the button's release over the caption, which comes there only where the press
    /// was taken and holds the pointer no longer. macOS's title bars have none.</summary>
    private static void AsksForTheWindowMenu(MainWindow window, Point at, string where)
    {
        int asked = window.WindowMenusAsked;
        bool taken = false;
        bool held = false;
        EventHandler<PointerPressedEventArgs> watch = (_, e) => (taken, held) = (e.Handled, e.Pointer.Captured is not null);
        window.AddHandler(InputElement.PointerPressedEvent, watch, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        RightClick(window, at);
        window.RemoveHandler(InputElement.PointerPressedEvent, watch);
        bool asks = !OperatingSystem.IsMacOS();
        Assert.True(taken == asks && window.WindowMenusAsked == asked + (asks ? 1 : 0),
            $"A right click on {where} was {(taken ? "" : "not ")}taken and asked for the window's menu {window.WindowMenusAsked - asked} times, where the system's title bar {(asks ? "opens it" : "has none")}");
        Assert.False(OperatingSystem.IsWindows() && held, $"A right press on {where} held the pointer, so Windows gives its release to the window's inside and opens no window menu");
    }

    private static void DoubleClick(MainWindow window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Settle();
    }

    private static T Editor<T>(SettingsDialog dialog, string label) where T : Control =>
        ((Visual)dialog.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == label).Parent!).GetVisualDescendants().OfType<T>().First();
}
