using Passenger.App.Editors;
using Passenger.App.State;
using Passenger.Core;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The previews beside the editor that each group makes itself: a Markdown file's (<see cref="MarkdownPreview"/>),
/// an SVG's picture (<see cref="SvgPreview"/>) and an HTML file's page (<see cref="HtmlPreview"/>); and every preview's
/// layouts, a previewed XAML file's too: Editor Only, Editor and Preview and Preview Only on a group's tab strip choose what
/// every file of the kind shown shows, and View, Markdown, SVG, HTML or XAML Preview turns its kind's preview on or off,
/// the choice kept in the store's previews.json, so a file opens as the last one was left; a link to a file in a Markdown
/// preview opens that file here.</summary>
public partial class MainWindow
{
    /// <summary>The kinds of file the layouts of a file with a preview take; a form's design has layouts of its own.</summary>
    private static readonly PaneKind[] Previewed = [PaneKind.Markdown, PaneKind.Svg, PaneKind.Html, PaneKind.Xaml];

    private void AddMarkdownPreview()
    {
        AddPreviewToggle(A.MarkdownPreview, ActionTitles.MarkdownPreview, PaneKind.Markdown, 1, ["Preview Markdown"]);
        AddPreviewLayout(A.EditorOnly, ActionTitles.EditorOnly, PaneView.Editor, ["Hide Preview", "Hide Markdown Preview"]);
        AddPreviewLayout(A.EditorAndPreview, ActionTitles.EditorAndPreview, PaneView.Split,
            ["Preview Beside the Editor", "Preview Under the Editor", "Turn Split", "Markdown Preview Beside the Editor", "Markdown Preview Under the Editor"]);
        AddPreviewLayout(A.PreviewOnly, ActionTitles.PreviewOnly, PaneView.Preview, ["Preview Alone", "Markdown Preview Alone"]);
        AddPreviewToggle(A.SvgPreview, ActionTitles.SvgPreview, PaneKind.Svg, 2, ["Preview SVG", "SVG Picture"]);
        AddPreviewToggle(A.HtmlPreview, ActionTitles.HtmlPreview, PaneKind.Html, 3, ["Preview HTML", "Web Page Preview"]);
        Editors.LayoutChanged += (_, changed) =>
        {
            if (changed.Keep && keepsWorkspace && state is not null)
            {
                state.Previews.Set(state.Previews.Value.With(changed.Kind, Editors.LayoutOf(changed.Kind)));
            }
        };
        Editors.Root = () => Folder;
        Editors.LeftOutUnder = LeftOutUnderAsync;
        Editors.FileLinkClicked += (_, path) => IdeErrors.Observe(OpenLinkedFileAsync(path));
        Editors.Closed += (_, document) =>
        {
            if (!leavingFolder && session.Folder is { } open && IsTopReadme(open, document.Path))
            {
                readmeClosed = true;
                if (keepsWorkspace)
                {
                    KeepWorkspace();
                }
            }
        };
    }

    /// <summary>Why a preview's action that takes some kinds of file is greyed: no file is shown, or one of another kind.</summary>
    private Words? WhyNotPreview(ActionContext context, params IReadOnlyList<PaneKind> kinds) => context.File is null ? Refusals.NoFile
        : Editors.KindOf(context.File) is { } kind && kinds.Contains(kind) ? null : Refusals.PreviewIsFor(kinds);

    /// <summary>A kind's preview turned on or off under View, checked while its files show it: on, beside its editor; a file of
    /// another kind shown takes the Markdown preview's keys for its own kind's (<see cref="AppActions.KeysIn"/>).</summary>
    private void AddPreviewToggle(string id, Words title, PaneKind kind, int order, IReadOnlyList<string> words) =>
        actions!.Add(new IdeAction(id, title, ActionGroups.Editor, _ =>
        {
            Editors.ChooseLayout(kind, Editors.LayoutOf(kind) with { View = Editors.ViewOf(kind) == PaneView.Editor ? PaneView.Split : PaneView.Editor });
        })
        {
            WhyNot = context => WhyNotPreview(context, kind),
            IsChecked = _ => Editors.ViewOf(kind) != PaneView.Editor,
            Menus = [new MenuPlace("View", 4, order)],
            Words = words,
            KeysOf = () => AppActions.KeysIn(id) is var keys && keys != id ? keys : null,
        });

    /// <summary>A layout of the file shown's kind as an action, checked while it is in force.</summary>
    private void AddPreviewLayout(string id, Words title, PaneView view, IReadOnlyList<string> words) =>
        actions!.Add(new IdeAction(id, title, ActionGroups.Editor, context => ChooseLayout(Editors.KindOf(context.File!)!.Value, view))
        {
            WhyNot = context => WhyNotPreview(context, Previewed),
            IsChecked = context => context.File is { } file && Editors.KindOf(file) is { } kind && Previewed.Contains(kind) && Editors.ViewOf(kind) == view,
            Words = words,
        });

    /// <summary>A kind's layout chosen as its action or its button on the tab strip chooses it: the editor and the pane
    /// chosen while they are shown turns the split, the pane under the editor or beside it, back to as the group's shape
    /// stands it.</summary>
    private void ChooseLayout(PaneKind kind, PaneView view)
    {
        PaneLayout layout = Editors.LayoutOf(kind);
        Editors.ChooseLayout(kind, view == PaneView.Split && Editors.ViewOf(kind) == view ? layout with { Stacked = Editors.ActiveGroup.TurnedSplit } : layout with { View = view });
    }

    /// <summary>What .gitignore leaves out below a folder, as its repository's git says: none where it is in no repository
    /// or git is not installed, and the folder whole where git could not say, so nothing below it is served.</summary>
    private static async Task<IReadOnlyList<string>> LeftOutUnderAsync(string folder)
    {
        if (await Passenger.Vcs.Git.OpenAsync(folder) is not { Tree: { } git })
        {
            return [];
        }
        try
        {
            return await git.LeftOutUnderAsync(folder);
        }
        catch (InvalidOperationException error)
        {
            IdeErrors.Write($"The HTML preview serves nothing below {folder}, as git could not say what .gitignore leaves out: {error.Message}");
            return [folder];
        }
    }

    /// <summary>A file a preview's link names, opened in the editor; a folder of the open folder shown in the Explorer, opened
    /// and chosen; one not there said in the status bar. The disk is asked off the window's thread, and never of a share's
    /// or a device's path.</summary>
    private async Task OpenLinkedFileAsync(string path)
    {
        if (!FoundPaths.Askable(path))
        {
            status.Text = WindowWords.PreviewLinkNeverOpened(path);
            return;
        }
        if (await FoundPaths.FileAsync(path) is { } file)
        {
            OpenFile(file);
            return;
        }
        string? folder = Folder is { } open && PathNames.IsUnder(path, open)
            ? await BackgroundWork.Run(() => Directory.Exists(path) ? PathNames.Canonical(path) : null) : null;
        if (folder is null || !RevealFolder(folder))
        {
            status.Text = WindowWords.PreviewLinkMissing(PathNames.Shown(path, Folder));
        }
    }

    /// <summary>A folder shown in the Explorer, its row chosen and opened; false where neither of its views shows it.</summary>
    private bool RevealFolder(string folder)
    {
        ShowToolWindow(ToolWindowIds.Explorer);
        // A view just shown is laid out before its row is scrolled to.
        Dock.UpdateLayout();
        if (!Explorer.Locate(folder) || Explorer.Selected is not { } node)
        {
            return false;
        }
        Explorer.Tree.Expand(node);
        return true;
    }

    /// <summary>Opens the folder's top README in the Markdown preview behind the Explorer's focus when nothing else is
    /// open and the setting allows it; skipped for an agent's window or an agent's open call.</summary>
    private void OpenStartupReadme(string folder, bool forAgent)
    {
        if (forAgent || AgentsOwn || openingWithFiles || !settings.ShowReadmeOnOpen || readmeClosed || Editors.Documents.Count > 0)
        {
            return;
        }
        if (FindTopReadme(folder) is { } readme)
        {
            followed = readme;
            if (Editors.Open(readme, focus: false) is null && Editors.Find(readme) is { } doc)
            {
                Editors.ShowInPreview(doc);
                Explorer.FocusRows();
            }
        }
    }

    /// <summary>The top-level README file in <paramref name="folder"/> (<c>README.md</c>, <c>readme.md</c>, or
    /// extensionless <c>README</c>), or null when none exists or the folder cannot be listed.</summary>
    internal static string? FindTopReadme(string folder)
    {
        try
        {
            string? best = null;
            int bestRank = int.MaxValue;
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                int rank = Path.GetFileName(file) switch
                {
                    "README.md" => 0,
                    "readme.md" => 1,
                    string n when n.Equals("README.md", StringComparison.OrdinalIgnoreCase) => 2,
                    "README" => 3,
                    string n when n.Equals("README", StringComparison.OrdinalIgnoreCase) => 4,
                    _ => int.MaxValue,
                };
                if (rank < bestRank)
                {
                    best = file;
                    bestRank = rank;
                    if (bestRank == 0)
                    {
                        break;
                    }
                }
            }
            return best is null ? null : PathNames.Canonical(best);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsTopReadme(string folder, string path) =>
        Path.GetDirectoryName(path) is { } parent && PathNames.Same(parent, folder)
        && Path.GetFileName(path) is { } name
        && (name.Equals("README.md", StringComparison.OrdinalIgnoreCase) || name.Equals("README", StringComparison.OrdinalIgnoreCase));
}
