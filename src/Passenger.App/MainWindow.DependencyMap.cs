using Passenger.App.CSharp;
using Passenger.App.DependencyMap;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App;

/// <summary>Show Dependency Map: the Dependency Map window, opened on the solution's projects, or from the editor on the
/// symbol at the caret (else the declaration around it), from the Explorer on a project or a C# file's first type, each
/// level read by Passenger's extension in the C# language server as it is opened.</summary>
public partial class MainWindow
{
    private DependencyMapView? dependencyMap;

    /// <summary>The Dependency Map tool window, built as it is first shown or asked for.</summary>
    public DependencyMapView DependencyMapWindow => dependencyMap ?? (DependencyMapView)Dock[ToolWindowIds.DependencyMap].Content;

    private void AddDependencyMap()
    {
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.DependencyMap, ToolWindowTitles.DependencyMap, IconKeys.DependencyMap, () =>
        {
            dependencyMap = new DependencyMapView();
            dependencyMap.GoToRequested += (_, node) => GoToMapNode(node);
            dependencyMap.Failed += (_, why) => Refuse(why);
            dependencyMap.ActionRequested += (_, action) => Request(action, MapContext());
            dependencyMap.ActionItem = id => RowMenuItem(id, MapContext);
            dependencyMap.DiagramChangeRequested += (_, change) =>
            {
                if (dependencyMap.Diagram is { } diagram)
                {
                    IdeErrors.Observe(ChangeDiagramAsync(diagram, [change]));
                }
            };
            return dependencyMap;
        }, Docking.ToolAnchor.BottomLeft)
        {
            Chosen = () => dependencyMap?.Chosen,
            Serves = ToolWindowServes.EveryFolder,
            InEditorAtFirst = true,
        });
        // The code changing anywhere: an open C# file typed in, the server's projects loaded, C# files written on disk.
        Editors.Opened += (_, document) =>
        {
            if (document.Language == Languages.Language.CSharp)
            {
                document.Text.Changed += (_, _) => dependencyMap?.CodeMoved();
            }
        };
        actions!.Add(new IdeAction(AppActions.ShowDependencyMap, ActionTitles.ShowDependencyMap, ActionGroups.Ide, context => IdeErrors.Observe(ShowDependencyMapAsync(context)))
        {
            WhyNot = _ => session.CSharp is null ? session.WhyNoCSharp : null,
            Menus = [new MenuPlace("Navigate", 2, 11)],
        });
        actions!.Add(new IdeAction(AppActions.DependencyMapReadAgain, ActionTitles.DependencyMapReadAgain, ActionGroups.Ide, _ => IdeErrors.Observe(dependencyMap!.RefreshAsync()))
        {
            WhyNot = _ => session.CSharp is null ? session.WhyNoCSharp : dependencyMap is not { HasRead: true } ? Refusals.NoDependencyMapRead : null,
        });
        // The map as drawn, for a document: Mermaid's flowchart, which renders where Markdown does.
        actions!.Add(new IdeAction(AppActions.DependencyMapMermaid, ActionTitles.DependencyMapMermaid, ActionGroups.Ide, _ =>
        {
            if (dependencyMap?.Picture.Mermaid() is { } flowchart)
            {
                IdeErrors.Observe(CopyAsync(flowchart, MapWords.CopiedMermaid(dependencyMap.Picture.Diagram is not null ? "true" : "false", dependencyMap.Picture.Boxes.Count)));
            }
        })
        {
            WhyNot = _ => dependencyMap is not { HasRead: true } ? Refusals.NoDependencyMapRead : null,
        });
        AddClassDiagram();
    }

    /// <summary>Opens the Dependency Map window on the place a context names: the Explorer's project or C# file, the editor's
    /// symbol at the caret, else the projects alone, its work held from the first moment through the server's load, which
    /// the window says it waits for, to the map read, Stop ending the wait; null once shown, else why not, refused.</summary>
    public async Task<Words?> ShowDependencyMapAsync(ActionContext context)
    {
        if (session.CSharp is not { } csharp)
        {
            return Said(session.WhyNoCSharp);
        }
        ProjectSession current = session;
        // Taken before the map shows, as it may show among the editors.
        OpenDocument? shown = Editors.Active;
        int caret = Editors.CodeEditor.Selections.Primary.Caret;
        using Working? work = actions!.Work.Begin(AppActions.ShowDependencyMap, WindowWords.WaitingToLoadSolution);
        if (work is null)
        {
            return Said(actions.Work.Busy(AppActions.ShowDependencyMap));
        }
        ShowToolWindow(ToolWindowIds.DependencyMap);
        try
        {
            if (!csharp.IsReady)
            {
                DependencyMapWindow.Say(csharp.Unready(MapWords.TheDependencyMap));
                bool ready = await ReadyAsync(csharp, work.Stopping);
                if (session != current)
                {
                    work.Tell(false, MapWords.FolderClosed);
                    return null;
                }
                if (!ready)
                {
                    Words why = UnreadyWhy(csharp);
                    DependencyMapWindow.Say(why);
                    work.Tell(false, why);
                    Refuse(why);
                    return why;
                }
            }
            IReadOnlyList<string>? path = null;
            try
            {
                path = context.ExplorerRow is { } row ? await MapPathOfAsync(csharp, row) : await MapPathAtCaretAsync(csharp, shown, caret);
            }
            catch (LanguageServerFailed failed)
            {
                // The map shows the projects all the same.
                Refuse(MapWords.CaretCodeNotFound(failed.Why));
            }
            work.Say(MapWords.Reading);
            if (await DependencyMapWindow.ShowAsync(of => MapLevelAsync(of), path) is { } unread)
            {
                work.Tell(false, unread);
                return unread;
            }
            work.Tell(true, MapWords.Shown);
            return null;
        }
        catch (OperationCanceledException) when (work.IsStopped)
        {
            DependencyMapWindow.Say(MapWords.Stopped);
            return Said(MapWords.Stopped);
        }
    }

    /// <summary>Why the C# server can't answer the map once a wait for its load ended without it: stopped, unable to start,
    /// else still loading.</summary>
    private static Words UnreadyWhy(CSharpService csharp) =>
        csharp.IsStopped ? Refusals.CSharpStopped : csharp.Unavailable is { } down ? Refusals.CSharpUnavailable(down) : csharp.Unready(MapWords.TheDependencyMap);

    /// <summary>A level of the map, of the server running now, refused while it is not ready.</summary>
    private async Task<DependenciesFound> MapLevelAsync(string? of)
    {
        if (session.CSharp is not { IsReady: true } csharp)
        {
            throw new RefusedException(session.WhyCSharpCannot(DependencyMap.MapWords.TheDependencyMap));
        }
        return await csharp.DependenciesAsync(of);
    }

    /// <summary>The map's path of the symbol at a C# file's caret, as the file was shown when the map was asked for; none
    /// with no C# file shown.</summary>
    private static async Task<IReadOnlyList<string>?> MapPathAtCaretAsync(CSharpService csharp, OpenDocument? shown, int caret)
    {
        if (shown is null || csharp.For(shown)?.Lsp is not { IsRazor: false } lsp)
        {
            return null;
        }
        IReadOnlyList<string> path = await lsp.DependencyAtAsync(caret);
        return path.Count > 0 ? path : null;
    }

    /// <summary>The map's path of an Explorer row: a project's own node, a C# file's first type (asked of the server, as the
    /// file is open in it or as it holds it unopened), else its project's.</summary>
    private async Task<IReadOnlyList<string>?> MapPathOfAsync(CSharpService csharp, ExplorerNode row)
    {
        if (row is { Kind: NodeKind.Project, Path: { } project })
        {
            return [DependencyIds.Project(project)];
        }
        if (row is { Kind: NodeKind.File, Path: { } file } && Languages.Language.ForPath(file) == Languages.Language.CSharp
            && (Editors.Documents.FirstOrDefault(d => PathNames.Same(d.Path, file)) is { } open ? csharp.For(open)?.Lsp
                : csharp.Session?.Unopened(DocumentUris.FromPath(file), new TextDocument(string.Empty))) is { IsRazor: false } lsp)
        {
            IReadOnlyList<string> path = await lsp.DependencyAtAsync(0);
            return path.Count > 0 ? path : null;
        }
        return session.ProjectOf(row.Path ?? string.Empty) is { } owner ? [DependencyIds.Project(owner.Path)] : null;
    }

    /// <summary>Reads the folder's layer rules from its passenger-layers.json (an open one's as the editor has it), off the
    /// window's thread: the session keeps them, each open C# file is checked against them again, and the map draws their
    /// broken edges; a file that cannot be read is said in the status bar and holds no rules.</summary>
    private void ReadLayers()
    {
        if (session.Folder is not { } folder)
        {
            return;
        }
        ProjectSession of = session;
        OpenTexts texts = Editors.Texts();
        IdeErrors.Observe(ReadLayersAsync(of, folder, texts));
    }

    private async Task ReadLayersAsync(ProjectSession of, string folder, OpenTexts texts)
    {
        (LayerRules? rules, Words? problem) = await BackgroundWork.Run(() => texts.Text(LayersFile.PathIn(folder)) is { } text ? LayersFile.Read(folder, text) : (null, null));
        if (session != of || of.IsEnded)
        {
            return;
        }
        if (problem is not null)
        {
            Refuse(problem);
        }
        of.Layers = rules;
        of.CSharp?.LayersChanged();
        of.MSBuild.LayersChanged();
        dependencyMap?.RulesChanged();
    }

    /// <summary>The fixes of an open project file's references breaking the folder's layer rules on an offset's line: the
    /// project's layer let use the other's, as a C# file's broken use is fixed.</summary>
    private IReadOnlyList<CSharp.EditorFix> ProjectLayerFixes(OpenDocument file, int offset)
    {
        if (session.MSBuild.For(file) is not { LayersBroken.Count: > 0 } project || session.Layers is not { } rules)
        {
            return [];
        }
        TextSnapshot text = file.Text.Snapshot;
        int line = text.GetLineFromOffset(Math.Min(offset, text.Length));
        return assist.LetUseFixes(rules, [.. project.LayersBroken.Where(b => b.Mark.Range.Start <= text.Length && text.GetLineFromOffset(b.Mark.Range.Start) == line)
            .Select(b => (b.Mark.Range, b.From, b.To))]);
    }

    /// <summary>Where the Dependency Map's bars and row menus run their actions: on its chosen node, as with the keys in the
    /// window.</summary>
    private ActionContext MapContext() => ToolContext(ToolWindowIds.DependencyMap, dependencyMap);

    /// <summary>Goes to where a node of the map is written: a project's file, else the declaration's name.</summary>
    private void GoToMapNode(MapNode node)
    {
        if (node.Given.Path is not { } path)
        {
            Refuse(Refusals.MapNodeUnplaced);
            return;
        }
        NavigateTo(path, new LspPosition(node.Given.At?.Line ?? 0, node.Given.At?.Character ?? 0));
    }
}
