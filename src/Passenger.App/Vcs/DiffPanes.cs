using System.ComponentModel;
using Avalonia.Controls;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>Every diff and merge a window shows, made one way whoever opens it: each pane coloured by its file's language,
/// a pane of an open file's own text in that file's colours as they change, and taking the editor's settings as the
/// window's editors do; a diff's Highlighting Differences as Settings has it, a change to it kept for every diff after;
/// a diff's and a merge's Soft-Wrap and Show Whitespaces as Settings has them as each is made, its own from then on; and the colours made let go
/// once the view leaves its window.</summary>
/// <param name="chosen">Highlighting Differences as Settings has it now.</param>
/// <param name="keep">Keeps the way a person chose in a diff.</param>
/// <param name="takeSettings">Has a pane take the editor's settings, as the window's editors take them.</param>
/// <param name="look">Whether a new diff or merge wraps its lines and shows whitespace, as Settings has it now.</param>
/// <param name="sideMenu">Opens a diff's side's menu, at the pointer that asked or from the keys.</param>
public sealed class DiffPanes(Func<DiffHighlighting> chosen, Action<DiffHighlighting> keep, Action<CodeEditor> takeSettings, Func<PaneLook> look,
    Action<CodeEditor, Avalonia.Point?> sideMenu)
{
    /// <summary>A file's diff: <paramref name="diff"/>'s other text on the left in <paramref name="leftPath"/>'s colours,
    /// <paramref name="mine"/> on the right in <paramref name="rightPath"/>'s, editable while it is <paramref name="open"/>'s
    /// own text; <paramref name="noFile"/> the side whose version has no such file, shown saying so; <paramref name="places"/>
    /// where each side's lines are (<see cref="DiffView.Places"/>); <paramref name="breaksAlike"/> asks git whether a line's
    /// separator changing is nothing it keeps.</summary>
    public DiffView ForFile(Words name, FileDiff diff, TextDocument mine, OpenDocument? open, (Words Left, Words Right) titles,
        string leftPath, string rightPath, (string? Left, string? Right) places, MergeSide? noFile = null, Func<Task<bool>>? breaksAlike = null)
    {
        DiffView view = new(name, diff, mine, editable: open is not null, titles, chosen(), noFile, breaksAlike) { Source = rightPath, Places = places };
        foreach (CodeEditor side in (CodeEditor[])[view.Left, view.Right])
        {
            side.ContextMenuRequested += (_, at) => sideMenu(side, at);
        }
        view.HighlightingChanged += (_, way) => keep(way);
        Colour(view, [(view.Left, leftPath, null), (view.Right, rightPath, open)]);
        takeSettings(view.Left);
        takeSettings(view.Right);
        view.Looks.Now = look();
        return view;
    }

    /// <summary>A file's three-way merge, its three panes in the file's colours, its result's lines at <paramref name="place"/>
    /// (<see cref="MergeView.Place"/>).</summary>
    public MergeView ForMerge(MergeTexts texts, string path, string place)
    {
        MergeView view = new(texts, Path.GetFileName(path)) { Place = place };
        Colour(view, [(view.Left, path, null), (view.Result, path, null), (view.Right, path, null)]);
        foreach (CodeEditor pane in (CodeEditor[])[view.Left, view.Result, view.Right])
        {
            takeSettings(pane);
        }
        view.Looks.Now = look();
        return view;
    }

    /// <summary>Colours each pane while the view is in a window: let go as it leaves one, made again as it is put back
    /// (after the view shows its texts again, whose handler runs first).</summary>
    private static void Colour(Control view, IReadOnlyList<(CodeEditor Pane, string Path, OpenDocument? Open)> panes)
    {
        List<Action> letGo = [];
        bool coloured = false;
        void Paint()
        {
            coloured = true;
            foreach ((CodeEditor pane, string path, OpenDocument? open) in panes)
            {
                ColourPane(pane, path, open, letGo);
            }
        }
        Paint();
        view.DetachedFromVisualTree += (_, _) =>
        {
            coloured = false;
            letGo.ForEach(go => go());
            letGo.Clear();
        };
        view.AttachedToVisualTree += (_, _) =>
        {
            if (!coloured)
            {
                Paint();
            }
        };
    }

    /// <summary>A pane's colours: the open file's own as they change, else a highlighter of its own, each let go by <paramref name="letGo"/>;
    /// the theme's for the file's language over them.</summary>
    private static void ColourPane(CodeEditor pane, string path, OpenDocument? open, List<Action> letGo)
    {
        Languages.Language language = open?.Language ?? Languages.Language.ForPath(path);
        pane.SetGuideSource(language.Blocks, open?.Conventions["max_line_length"]);
        ThemeLanguages.Follow(pane, language.Id);
        if (open is not null && ReferenceEquals(pane.Document, open.Text))
        {
            pane.Highlighter = open.Highlighter;
            void OnOpenChanged(object? sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(OpenDocument.Highlighter))
                {
                    pane.Highlighter = open.Highlighter;
                }
            }
            open.PropertyChanged += OnOpenChanged;
            letGo.Add(() => open.PropertyChanged -= OnOpenChanged);
        }
        // Colours alone, of a revision the project may have compiled otherwise: a file in no project's options are guess enough.
        else if (Languages.Highlighters.For(Languages.Language.ForPath(path), pane.Document) is { } colours)
        {
            pane.Highlighter = colours;
            if (colours is IDisposable owned)
            {
                letGo.Add(owned.Dispose);
            }
        }
    }
}
