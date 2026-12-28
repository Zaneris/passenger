using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>Rename, Safe Delete, Move, Change Signature and Find Usages asked for in a list of a symbol's (the Find window's
/// usages, a hierarchy): they act on that symbol (<see cref="ListedSymbol"/>), at its place in the code, and the list goes by
/// its new name once it is renamed.</summary>
public partial class MainWindow
{
    /// <summary>The actions a list of a symbol's takes for that symbol.</summary>
    private static readonly string[] OnListed = [AppActions.Rename, AppActions.SafeDelete, AppActions.Move, AppActions.ChangeSignature, AppActions.FindUsages];

    /// <summary>Has the actions of <see cref="OnListed"/> act on the symbol the tool window with the keys lists, where it lists one's.
    /// Added once every action is.</summary>
    private void AddListedSymbols()
    {
        // Rename asks for it itself, after what else a row renames.
        foreach (string id in OnListed.Where(id => id != AppActions.Rename))
        {
            actions!.Over(id, action => action with
            {
                Run = context => (OnListedSymbol(context, id)?.Run ?? (() => action.Run(context)))(),
                WhyNot = context => OnListedSymbol(context, id) is { } act ? act.WhyNot : action.WhyNot(context),
            });
        }
        Editors.Opened += (_, document) =>
        {
            if (document.HoldsText)
            {
                EachInHierarchy(document.Path, symbol => symbol.Attach(document.Text));
            }
        };
        Editors.Closed += (_, document) => EachInHierarchy(document.Path, symbol => symbol.Detach());
        Editors.Moved += (_, move) => MoveInHierarchy(move.From, move.To);
        Editors.Followed += (_, move) => MoveInHierarchy(move.From, move.To);
        assist.Renamed += (_, renamed) => IdeErrors.Observe(FollowRenameAsync(renamed.Old, renamed.New));
        Editors.Commands.Ended += (_, _) => IdeErrors.Observe(FollowNamesAsync());
    }

    /// <summary>What an action does on the symbol the tool window with the keys lists (<see cref="Docking.ToolWindow.Symbol"/>): the
    /// editor's own, run at the symbol's place. Null where it lists none's.</summary>
    private RowAct? OnListedSymbol(ActionContext context, string id) => context.OnCode || context.ToolWindow?.Symbol?.Invoke() is not { } symbol ? null
        : new RowAct(() =>
        {
            NavigateTo(symbol.Path, symbol.At);
            RequestOnShown(id, symbol.Path, symbol.Stands, Refusals.ListedSymbolGone(Words.Verbatim(symbol.Name)));
        }, id == AppActions.FindUsages ? null : OpenDocument.Refused(symbol.Path, Path.GetFileName(symbol.Path)));

    /// <summary>An action run as the editor runs it at the place just gone to in a file, the code given the keys; refused with
    /// <paramref name="gone"/> where the file isn't the one shown or its text no longer has there what was meant.</summary>
    private void RequestOnShown(string id, string? path, Func<TextSnapshot, bool> stands, Words gone)
    {
        if (path is null || Editors.ActiveFile?.Path is not { } shown || !PathNames.Same(shown, path) || !stands(Editors.CodeEditor.Document.Snapshot))
        {
            Refuse(gone);
            return;
        }
        Editors.CodeEditor.Focus();
        Request(id, ContextAt(Editors.CodeEditor, null));
    }

    private void EachInHierarchy(string path, Action<ListedSymbol> each)
    {
        foreach (ListedSymbol symbol in hierarchy?.Symbols ?? [])
        {
            if (PathNames.Same(symbol.Path, path))
            {
                each(symbol);
            }
        }
    }

    private void MoveInHierarchy(string from, string to)
    {
        foreach (ListedSymbol symbol in hierarchy?.Symbols ?? [])
        {
            symbol.Move(from, to);
        }
    }

    /// <summary>A symbol was renamed: the lists asked for it, or naming it in a row, go by its new name.</summary>
    private async Task FollowRenameAsync(string old, string now)
    {
        if (find is { } usages)
        {
            await usages.RenamedAsync(old, now);
        }
        bool any = false;
        foreach (ListedSymbol symbol in hierarchy?.Symbols ?? [])
        {
            any |= symbol.Renamed(old, now);
        }
        if (any)
        {
            await AskHierarchyAgainAsync();
        }
    }

    /// <summary>A command ended, a rename's Undo or Redo perhaps: the lists of a symbol renamed go by what its place reads now.</summary>
    private async Task FollowNamesAsync()
    {
        if (find is { } usages)
        {
            await usages.ReadNamesAsync();
        }
        ListedSymbol[] renamed = [.. (hierarchy?.Symbols ?? []).Where(s => s.WasRenamed)];
        if (renamed.Length == 0)
        {
            return;
        }
        string[] closed = [.. renamed.Select(s => s.Path).Distinct(PathNames.Comparer).Where(p => Open(p) is null)];
        Dictionary<string, TextSnapshot?> read = closed.Length == 0 ? [] : await BackgroundWork.Run(() => closed.ToDictionary(p => p, CSharp.ServerPlaces.Read, PathNames.Comparer));
        if (renamed.Any(s => (Open(s.Path) ?? read.GetValueOrDefault(s.Path)) is { } text && s.Take(text)))
        {
            await AskHierarchyAgainAsync();
        }

        TextSnapshot? Open(string path) => Editors.Find(path) is { HoldsText: true } document ? document.Text.Snapshot : null;
    }
}
