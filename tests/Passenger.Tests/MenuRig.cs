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

/// <summary>What the tests of the menus share: a folder of the test's own, menus opened as a click opens them, and what they
/// show and where.</summary>
public abstract class MenuRig : IDisposable
{
    private protected readonly string folder = TestFolders.Create("menu-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>An item's title, and its keys, as its template draws them.</summary>
    private protected static TextBlock Title(MenuItem item) => item.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First(p => p.Name == "PART_HeaderPresenter")
        .GetVisualDescendants().OfType<TextBlock>().First();

    private protected static string Shown(TextBlock words) => string.Concat(words.TextLayout.TextLines.SelectMany(l => l.TextRuns).Select(r => r.Text.ToString()));

    /// <summary>A window on a C# file, with no language server: a menu's place is the window's.</summary>
    private protected MainWindow OpenOne()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("One.cs");
        Ui.Settle();
        return window;
    }

    /// <summary>The main menu closed by Escape, its open submenu by the first press.</summary>
    private protected static void CloseMainMenu(MainWindow window)
    {
        Ui.Press(window, "ESCAPE");
        if (MenuOpen(window))
        {
            Ui.Press(window, "ESCAPE");
        }
        Assert.False(MenuOpen(window), "Escape left the main menu open");
    }

    private protected static Rect Placed(Visual window, Visual control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    /// <summary>A toolbar widget clicked, as a person's pointer clicks it, and its menu waited for.</summary>
    private protected static void ClickOpen(MainWindow window, string widget)
    {
        Ui.Click(window.FindControl<Button>(widget)!, settle: false);
        Ui.WaitFor(() => MenuOpen(window), $"the menu of the toolbar's {widget}");
    }

    /// <summary>Whether a menu is open over the window: a widget's, or the main menu's.</summary>
    private protected static bool MenuOpen(MainWindow window) =>
        window.OpenContextMenu is { IsOpen: true } || window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Any(p => p.IsEffectivelyVisible);

    private protected static NativeMenu Open(NativeMenu parent, string title) => Ui.Submenu(parent, title);
}
