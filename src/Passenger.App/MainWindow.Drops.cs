using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Terminal;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Files dropped on the window from the system's file manager (Files, Finder, Explorer): a folder, solution or
/// project opens as Open Solution and Open Folder open one, the first of several with the rest named, any other file in the
/// editor of the window it was dropped on; on a folder's row in the Explorer all are copied into it, as Paste copies them, and
/// on the terminal each path is typed for the shell. Files dragged out of the Explorer onto the editors or the terminal do the
/// same there.</summary>
public partial class MainWindow
{
    private void AcceptDrops(Window window)
    {
        DragDrop.SetAllowDrop(window, true);
        window.AddHandler(DragDrop.DragOverEvent, OnDragOver, RoutingStrategies.Bubble);
        window.AddHandler(DragDrop.DragLeaveEvent, (_, _) => Explorer.Light(null), RoutingStrategies.Bubble);
        window.AddHandler(DragDrop.DropEvent, (sender, e) => OnDrop(window, e), RoutingStrategies.Bubble);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        bool files = e.DataTransfer.Contains(DataFormat.File);
        e.DragEffects = files ? DragDropEffects.Copy : DragDropEffects.None;
        Explorer.Light(files && OverExplorer(e) ? Explorer.TakesFiles(e) : null);
    }

    private bool OverExplorer(DragEventArgs e) => e.Source is Visual over && (over == Explorer || Explorer.IsVisualAncestorOf(over));

    private void OnDrop(Window window, DragEventArgs e)
    {
        List<string> paths = [.. (e.DataTransfer.TryGetFiles() ?? []).Select(item => item.TryGetLocalPath()).OfType<string>()];
        if (paths.Count == 0)
        {
            return;
        }
        e.Handled = true;
        e.DragEffects = DragDropEffects.Copy;
        Explorer.Light(null);
        if (OverExplorer(e) && Explorer.TakesFiles(e)?.Into is { } into)
        {
            // The keys come with what was dropped, so Undo takes it back.
            Explorer.FocusRows();
            IdeErrors.Observe(PutAsync(Outermost(paths), into, copy: true));
            return;
        }
        Editors.Front(window, e.GetPosition(window));
        TakeFiles(e.Source as Visual, paths);
    }

    /// <summary>The paths of rows dragged out of the Explorer, each once.</summary>
    private static IReadOnlyList<string> FilesOf(IReadOnlyList<Passenger.App.Explorer.ExplorerNode> items) => [.. items.Select(i => i.Path).OfType<string>().Distinct(PathNames.Comparer)];

    /// <summary>Where files dragged out of the Explorer would go at a point on the screen: the terminal's shell, or a group of editors,
    /// lit up, in whichever window is there; null anywhere else, and over the editors for folders alone.</summary>
    private Docking.DropZone? OutsideZone(IReadOnlyList<string> paths, PixelPoint at) =>
        paths.Count == 0 || Under(at) is not ({ } window, var there) ? null
            : (window.InputHitTest(there) as Visual)?.FindAncestorOfType<TerminalView>(includeSelf: true) is { Session: not null } ? new Docking.DropZone(null)
            : paths.Any(File.Exists) ? Editors.ZoneOver(window, there) : null;

    /// <summary>The window of Passenger's at a point on the screen, and the point in it: the editors' and the tool windows' own before the
    /// main one, which they may stand over; null for none.</summary>
    private (Window Window, Point At)? Under(PixelPoint at)
    {
        foreach (Window window in Editors.Windows.Select(w => w.Window).Concat(Dock.OwnWindows).Append(this).Where(w => w.IsVisible && w.WindowState != WindowState.Minimized))
        {
            if (window.PointToClient(at) is var there && new Rect(window.ClientSize).Contains(there))
            {
                return (window, there);
            }
        }
        return null;
    }

    /// <summary>Files let go of over a part of the window: typed for the shell of a terminal, else opened, a folder, solution or project
    /// as Open opens one.</summary>
    private void TakeFiles(Visual? over, IReadOnlyList<string> paths)
    {
        if (over?.FindAncestorOfType<TerminalView>(includeSelf: true) is { Session: { } shell } terminal)
        {
            terminal.Focus();
            shell.Paste(string.Join(' ', paths.Select(path => ShellWords.Quoted(path, shell.Shell))) + " ");
            return;
        }
        List<string> workspaces = [];
        foreach (string path in paths)
        {
            if (ShareFiles.Is(path))
            {
                Open(path);
            }
            else if (Directory.Exists(path) || WorkspaceModel.Opens(path))
            {
                workspaces.Add(path);
            }
            else if (File.Exists(path))
            {
                OpenFile(path, Navigation.OpenedAs.Whole);
            }
        }
        if (workspaces is [{ } first, .. { } others])
        {
            Open(first);
            if (others.Count > 0)
            {
                Say(WindowWords.OpenedAlone(opened: Name(first), others: Plural.Listed(Words.Names(others.Select(Name)))));
            }
        }

        static string Name(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
    }
}
