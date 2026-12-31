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
/// on the terminal each path is typed for the shell.</summary>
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
        if ((e.Source as Visual)?.FindAncestorOfType<TerminalView>(includeSelf: true) is { Session: { } shell } terminal)
        {
            terminal.Focus();
            shell.Paste(string.Join(' ', paths.Select(path => ShellWords.Quoted(path, shell.Shell))) + " ");
            return;
        }
        Editors.Front(window);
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
