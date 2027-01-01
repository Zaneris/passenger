using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.App.Docking;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Vcs;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>What can be done with a file wherever one is shown, made here alone: its path copied, where else it opens, its Local
/// History and what Git has of it. The Explorer's rows, the tabs and the code add it to their own menus, and every list whose
/// rows name files (<see cref="ListActs.Files"/>) has it after its own items; its actions then act on those rows' files.</summary>
public partial class MainWindow
{
    /// <summary>The window a control is in, its own or one it owns (a tool window apart, a dialog); null for one in none.</summary>
    private static MainWindow? Of(Control control)
    {
        TopLevel? at = control.IsAttachedToVisualTree() ? TopLevel.GetTopLevel(control) : null;
        while (at is Window { Owner: { } owner } and not MainWindow)
        {
            at = owner as TopLevel;
        }
        return at as MainWindow;
    }

    /// <summary>The file's items for a list whose chosen rows name <paramref name="files"/>, but for the actions <paramref name="own"/>
    /// of the list's items above them, the submenus made as each opens.</summary>
    internal static IReadOnlyList<Control> FileItems(Control list, IReadOnlyList<string> files, IReadOnlyList<string> own)
    {
        if (files.Count == 0 || Of(list) is not { } window)
        {
            return [];
        }
        ToolWindow? tool = window.Dock.Windows.FirstOrDefault(w => w.IsBuilt && w.Content.IsVisualAncestorOf(list));
        return [.. Without(window.FileEntries(files[0]), own).Select(entry => entry.Items is { } items
            ? ListMenus.Sub(MainMenu.TitleOf(entry.Title!), () => [.. items.Select(item => window.FlyoutEntry(item, Context()))])
            : window.FlyoutEntry(entry, Context()))];

        ActionContext Context() => window.ContextAt(list, tool, fileMenu: true, files);
    }

    /// <summary>A menu's entries but for the actions named, with no line left at an end or beside another, nor a submenu with nothing in it.</summary>
    private static IReadOnlyList<MenuEntry> Without(IEnumerable<MenuEntry> entries, IReadOnlyList<string> named)
    {
        List<MenuEntry> kept = [];
        foreach (MenuEntry entry in entries)
        {
            MenuEntry left = entry.Items is { } items ? entry with { Items = Without(items, named) } : entry;
            if (left.IsSeparator ? kept is [.., { IsSeparator: false }] : left.Items is not { Count: 0 } && !(left.Action is { } action && named.Contains(action)))
            {
                kept.Add(left);
            }
        }
        if (kept is [.., { IsSeparator: true }])
        {
            kept.RemoveAt(kept.Count - 1);
        }
        return kept;
    }

    /// <summary>A file's menu: Copy Path, Open In, Local History and, in a repository, Git.</summary>
    private IEnumerable<MenuEntry> FileEntries(string path) => [new(A.CopyPath), OpenIn(path), LocalHistoryOf(), .. GitOf(path)];

    /// <summary>Open In: the file manager and a terminal, and the browser for a page.</summary>
    private static MenuEntry OpenIn(string? path) => new(null, "Open In", Languages.Language.ForPath(path ?? string.Empty) == Languages.Language.Html
        ? Items(A.RevealInFileManager, A.OpenInTerminal, A.OpenInBrowser)
        : Items(A.RevealInFileManager, A.OpenInTerminal));

    /// <summary>Local History: the file's own, then what its place adds.</summary>
    private static MenuEntry LocalHistoryOf(params string?[] more) => new(null, "Local History", Items([A.ShowLocalHistory, .. more]));

    /// <summary>Git, where the path lies in a repository, the folder's own or another it holds: a file's differences, or a folder's history alone; its place
    /// adds what it has <paramref name="first"/>, beside Show History and beside Rollback.</summary>
    private IEnumerable<MenuEntry> GitOf(string path, bool file = true, string[]? first = null, string[]? history = null, string[]? rollback = null) =>
        session.VcsFor(path).Repository?.IsInside(path) != true ? [] :
        [
            new(null, "Git", Items(
            [
                .. first ?? [],
                .. file ? (string[])[A.ShowDiff, A.CompareWithRevision, A.CompareWithBranch, A.GetFromBranch] : [],
                A.ShowHistory, .. history ?? [], null,
                .. file ? (string?[])[.. rollback ?? [], A.Rollback, null] : [],
                A.AddToGitIgnore, A.GoToIgnoringLine,
            ])),
        ];

    /// <summary>The changes Git has of the files an action is asked on: those of the rows chosen, else of the file shown.</summary>
    private IReadOnlyList<FileChange> ChangesAt(ActionContext context) =>
        [.. (context.ExplorerRow is null && context.Files is { } named ? named : Target(context, fileOnly: true) is { } one ? [one] : [])
            .Select(path => session.VcsFor(path).Changes.FirstOrDefault(change => PathNames.Same(change.Path, path))).OfType<FileChange>()];

    /// <summary>Why Rollback can't take back the files it is asked on: none is chosen, none is changed, or git can't write one out.</summary>
    private Words? WhyNotRollback(ActionContext context) =>
        context.Files is null && WhyNoTarget(context, fileOnly: true) is { } none ? none
        : ChangesAt(context) is { Count: > 0 } changes ? VcsOf(changes).WhyNotRollback(changes) : Passenger.App.Vcs.VcsWords.NoFilesToRollBack;
}
