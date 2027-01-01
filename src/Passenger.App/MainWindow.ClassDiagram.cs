using Avalonia;
using Avalonia.VisualTree;
using Passenger.App.CSharp;
using Passenger.App.DependencyMap;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Xaml.Features;

namespace Passenger.App;

/// <summary>A class diagram in the Dependency Map: Show in Class Diagram shows the type at the caret, the Explorer's C# file's
/// or the map's chosen node's in the diagram shown (a new one where none is), or opens a .cd file as one; its chosen type's
/// bases, derived types or held types are added by one action each. Every change is made to the diagram's text: an unsaved
/// diagram's in memory, a .cd's as one command of global Undo, written as Class Designer writes it and keeping all else of
/// the file. The diagram follows its file as it changes, in an editor or on disk. Its chosen type or member is renamed and
/// refactored by the editor's own refactorings, run at its declaration.</summary>
public partial class MainWindow
{
    private Func<Task<string?>>? pickDiagramSave;

    /// <summary>The class diagram read again from its file once a change to it rests.</summary>
    private Debounce? diagramFollowing;

    /// <summary>Asks the person where to save the class diagram; null where they chose nowhere.</summary>
    public Func<Task<string?>> PickDiagramSave
    {
        get => pickDiagramSave ?? PickDiagramSaveAsync;
        set => pickDiagramSave = value;
    }

    /// <summary>The kinds of type added beside a diagram's chosen type.</summary>
    private enum Related
    {
        Bases,
        Derived,
        Held,
    }

    private void AddClassDiagram()
    {
        diagramFollowing = new Debounce(Passenger.App.Editors.TypingPauses.DependencyMap, FollowDiagramFileAsync);
        Editors.Opened += (_, document) =>
        {
            if (ClassDiagramFile.Is(document.Path))
            {
                document.Text.Changed += (_, _) =>
                {
                    if (dependencyMap?.Diagram is { Path: { } shown } && PathNames.Same(shown, document.Path))
                    {
                        diagramFollowing.Restart();
                    }
                };
            }
        };
        Editors.Moved += (_, move) => dependencyMap?.MoveDiagram(move.From, move.To);
        Editors.Followed += (_, move) => dependencyMap?.MoveDiagram(move.From, move.To);
        actions!.Add(new IdeAction(AppActions.ShowInClassDiagram, ActionTitles.ShowInClassDiagram, ActionGroups.Ide, context => IdeErrors.Observe(ShowInClassDiagramAsync(context)))
        {
            WhyNot = _ => session.CSharp is null ? session.WhyNoCSharp : null,
            Menus = [new MenuPlace("Navigate", 2, 13)],
        });
        AddDiagramAction(AppActions.DiagramAddBases, ActionTitles.DiagramAddBases, () => AddRelatedAsync(AppActions.DiagramAddBases, Related.Bases));
        AddDiagramAction(AppActions.DiagramAddDerived, ActionTitles.DiagramAddDerived, () => AddRelatedAsync(AppActions.DiagramAddDerived, Related.Derived));
        AddDiagramAction(AppActions.DiagramAddHeld, ActionTitles.DiagramAddHeld, () => AddRelatedAsync(AppActions.DiagramAddHeld, Related.Held));
        AddDiagramAction(AppActions.DiagramRemove, ActionTitles.DiagramRemove, RemoveFromDiagramAsync);
        AddDiagramAction(AppActions.DiagramSaveAs, ActionTitles.DiagramSaveAs, async () => await SaveDiagramAsAsync());
        AddDiagramAction(AppActions.DiagramText, ActionTitles.DiagramText, () =>
        {
            if (dependencyMap?.Diagram is { Path: { } path })
            {
                OpenFile(path, Navigation.OpenedAs.AtPlace);
            }
            return Task.CompletedTask;
        });
        AddDiagramAction(AppActions.DiagramClose, ActionTitles.DiagramClose, async () =>
        {
            if (await DiagramAskedAsync())
            {
                DependencyMapWindow.CloseDiagram();
            }
            else if (Mcp.AgentCall.Current is not null)
            {
                Refuse(MapWords.DiagramKept);
            }
        });
    }

    /// <summary>The text of the new class diagram as Show in Class Diagram made it, of one type alone, whose end loses nothing.</summary>
    private string? diagramMade;

    /// <summary>Whether the class diagram shown is one the person built and no file holds.</summary>
    private bool HoldsNewDiagram => !Unseen && !AgentsOwn && dependencyMap?.Diagram is { Path: null } shown && shown.File.Shapes.Count > 0 && shown.Text != diagramMade;

    /// <summary>Asks, before the class diagram shown goes, whether one no file holds is saved or discarded: true once it may go,
    /// false for Cancel, a save that came to nothing, or an agent, which answers nothing of the person's.</summary>
    private async Task<bool> DiagramAskedAsync(Mcp.AgentOpening? opener = null)
    {
        if (!HoldsNewDiagram)
        {
            return true;
        }
        if (opener is null && Mcp.AgentCall.Current is not null)
        {
            return false;
        }
        MapDiagram asked = dependencyMap!.Diagram!;
        Words? answer = await AskLeavingAsync(MapWords.NewDiagram, MapWords.DiagramUnsavedAsked, [ActionTitles.DiagramSaveAs, MapWords.DiscardDiagram], ActionTitles.DiagramSaveAs, opener);
        if (answer == ActionTitles.DiagramSaveAs)
        {
            return await SaveDiagramAsAsync();
        }
        if (answer is null || dependencyMap.Diagram != asked)
        {
            return false;
        }
        dependencyMap.CloseDiagram();
        return true;
    }

    /// <summary>Another folder opened here over a new class diagram: asked, it opens once answered, else not at all.</summary>
    private async Task OpenDiagramAnsweredAsync(string path, Mcp.AgentOpening? opener, Action? opened) =>
        await OpenOnceAnsweredAsync(await DiagramAskedAsync(opener), path, opener, opened);

    /// <summary>Close Solution once the new class diagram is answered for.</summary>
    private async Task CloseSolutionDiagramAsync()
    {
        if (await DiagramAskedAsync())
        {
            CloseSolution();
        }
    }

    /// <summary>The refactorings a class diagram offers (<see cref="DiagramRefactorings"/>), asked there by their keys or its
    /// menu, act on its chosen type or member; asked anywhere else, as they did. Added once every action is.</summary>
    private void AddDiagramRefactorings()
    {
        foreach (string id in DiagramRefactorings.Offered)
        {
            actions!.Over(id, action => action with
            {
                Run = context =>
                {
                    if (InDiagram(context) && dependencyMap!.Chosen is { } node)
                    {
                        RefactorInDiagram(id, node);
                    }
                    else
                    {
                        action.Run(context);
                    }
                },
                WhyNot = context => InDiagram(context) ? WhyNotInDiagram(id) : action.WhyNot(context),
            });
        }
    }

    /// <summary>Whether a person asks an action in the class diagram the Dependency Map shows: its keys pressed or its menu
    /// opened there. An agent's, which would open the declaration in front, renames and refactors through its own tools.</summary>
    private bool InDiagram(ActionContext context) => !context.ByAgent && InMap(context) && dependencyMap?.Diagram is not null;

    /// <summary>Whether an action is asked where the Dependency Map shows, its tab of the Code Quality window open.</summary>
    private bool InMap(ActionContext context) => context.ToolWindow?.Id == ToolWindowIds.CodeQuality && codeQuality?.Open == ToolWindows.CodeQualityTab.Map;

    /// <summary>Why a refactoring can't act on the class diagram's chosen type or member; null where it can.</summary>
    private Words? WhyNotInDiagram(string id) => session.CSharp is null ? session.WhyNoCSharp
        : dependencyMap?.Chosen is not { } node ? Refusals.NoDiagramTypeChosen
        : DiagramRefactorings.WhyNot(id, actions![id]!.Title, node);

    /// <summary>A refactoring asked in the class diagram, run as the editor runs it at the chosen type's or member's
    /// declaration, which the editor shows with its caret on the name: Rename's box there, a dialog asked of it. The
    /// diagram follows what it changed as it follows any change of the code.</summary>
    private void RefactorInDiagram(string id, MapNode node)
    {
        GoToMapNode(node);
        RequestOnShown(id, node.Given.Path, _ => true, Refusals.DiagramDeclarationNotOpened(Words.Verbatim(node.Name)));
    }

    private void AddDiagramAction(string id, Words title, Func<Task> run) => actions!.Add(new IdeAction(id, title, ActionGroups.Ide, _ => IdeErrors.Observe(run()))
    {
        WhyNot = _ => id is AppActions.DiagramAddBases or AppActions.DiagramAddDerived or AppActions.DiagramAddHeld && session.CSharp is null
            ? session.WhyNoCSharp : dependencyMap is null ? Refusals.NoDiagramShown : dependencyMap.WhyNotDiagram(id),
    });

    /// <summary>Show in Class Diagram: a .cd (the Explorer's, else the editor's) opened as the diagram shown; else the type
    /// the map's chosen node is or is in, the Explorer's C# file's first, or the one at the editor's caret, added to the
    /// diagram shown (a new one where none is) and chosen there. Null once shown, else why not, refused.</summary>
    public async Task<Words?> ShowInClassDiagramAsync(ActionContext context)
    {
        bool fromMap = InMap(context);
        string? file = fromMap ? null : context.ExplorerRow is { } row ? row.Path : context.File?.Path;
        if (file is not null && ClassDiagramFile.Is(file))
        {
            return await ShowDiagramFileAsync(file);
        }
        OpenDocument? shown = Editors.Active;
        int caret = Editors.CodeEditor.Selections.Primary.Caret;
        return await WhenServerReadyAsync(async (csharp, work) =>
        {
            string? id = fromMap
                ? context.Row is MapNode chosen ? DependencyMapView.TypeIdOf(chosen) : null
                : (context.ExplorerRow is { } explorer ? await MapPathOfAsync(csharp, explorer) : await MapPathAtCaretAsync(csharp, shown, caret))?.LastOrDefault(i => DependencyIds.Read(i) is { Level: 2 });
            DiagramFound found = id is null ? new DiagramFound([], []) : await csharp.DiagramAsync([new DiagramTypeAsked(null, Id: id)]);
            if (found.Types is not [{ } type])
            {
                work.Tell(false, MapWords.NoTypeHere);
                return Refused(MapWords.NoTypeHere);
            }
            ShowCodeQuality(ToolWindows.CodeQualityTab.Map);
            DependencyMapView view = DependencyMapWindow;
            bool fresh = view.Diagram is null;
            if (fresh)
            {
                await view.ShowDiagramAsync(new MapDiagram(null, ClassDiagramFile.Empty("\r\n")), DiagramTypesAsync);
            }
            Words? refused = await AddToDiagramAsync(view.Diagram!, [type], beside: null, above: false);
            diagramMade = fresh ? view.Diagram?.Text : diagramMade;
            if (refused is null)
            {
                ChooseInDiagram(type.Name);
            }
            work.Tell(refused is null, refused ?? MapWords.TypeShown(Words.Verbatim(type.Shown)));
            return refused;
        });
    }

    /// <summary>Show in Class Diagram's work, held from its first moment through the C# server's load, as the map's is, Stop
    /// ending the wait, then <paramref name="show"/> run with the server; null once shown, else why not, refused.</summary>
    private async Task<Words?> WhenServerReadyAsync(Func<CSharpService, Working, Task<Words?>> show)
    {
        if (session.CSharp is not { } csharp)
        {
            return Refused(session.WhyNoCSharp);
        }
        ProjectSession current = session;
        using Working? work = actions!.Work.Begin(AppActions.ShowInClassDiagram, WindowWords.WaitingToLoadSolution);
        if (work is null)
        {
            return Refused(actions.Work.Busy(AppActions.ShowInClassDiagram));
        }
        try
        {
            if (!await ReadyAsync(csharp, work.Stopping) || session != current)
            {
                Words why = session != current ? MapWords.FolderClosed : UnreadyWhy(csharp);
                work.Tell(false, why);
                return session != current ? null : Refused(why);
            }
            work.Say(MapWords.Reading);
            return await show(csharp, work);
        }
        catch (LanguageServerFailed failed)
        {
            work.Tell(false, failed.Why);
            return Refused(failed.Why);
        }
        catch (OperationCanceledException) when (work.IsStopped)
        {
            work.Tell(false, MapWords.Stopped);
            return Refused(MapWords.Stopped);
        }
    }

    /// <summary>Whether a file opened whole is shown as its class diagram (<see cref="ShowDiagramFileAsync"/>): a .cd, where a
    /// C# server runs to read its types.</summary>
    private bool MayShowAsDiagram(string file) => ClassDiagramFile.Is(file) && session.CSharp is not null;

    /// <summary>A .cd shown as the class diagram in the Dependency Map once the C# server has loaded, as a .cd opened whole
    /// (from the Explorer, Go to File, the command line) is; one the diagram does not show (no class diagram, no server to
    /// read it) opened in the editor in its place, but where the person called it off. Null once shown, else why not.</summary>
    private async Task<Words?> ShowDiagramFileAsync(string file)
    {
        ProjectSession asked = session;
        Words? why = await WhenServerReadyAsync(async (_, work) =>
        {
            Words? unread = await OpenDiagramAsync(file);
            work.Tell(unread is null, unread ?? MapWords.DiagramHeading(Words.Verbatim(Path.GetFileName(file))));
            return unread;
        });
        bool shown = dependencyMap?.Diagram?.Path is { } now && PathNames.Same(now, file);
        bool called = MapWords.Stopped.Equals(why) || MapWords.DiagramKept.Equals(why) && Mcp.AgentCall.Current is null;
        if (why is not null && !shown && !called && session == asked)
        {
            OpenInEditor(file, Navigation.OpenedAs.Whole);
        }
        return why;
    }

    /// <summary>A .cd file opened as the class diagram shown, its types asked of the code; null once shown, else why not.</summary>
    public async Task<Words?> OpenDiagramAsync(string path)
    {
        OpenTexts texts = Editors.Texts();
        string? text = await BackgroundWork.Run(() => texts.Text(path));
        (MapDiagram? diagram, Words? unread) = ReadDiagram(path, text);
        if (diagram is null)
        {
            return unread;
        }
        if (!await DiagramAskedAsync())
        {
            return Refused(MapWords.DiagramKept);
        }
        ShowCodeQuality(ToolWindows.CodeQualityTab.Map);
        return await DependencyMapWindow.ShowDiagramAsync(diagram, DiagramTypesAsync);
    }

    /// <summary>A diagram of a .cd's text; none, said, and why, where the text is none or no class diagram.</summary>
    private (MapDiagram? Diagram, Words? Why) ReadDiagram(string path, string? text)
    {
        Words why;
        if (text is null)
        {
            why = MapWords.NoDiagramFile(Words.Verbatim(Path.GetFileName(path)));
        }
        else
        {
            try
            {
                return (new MapDiagram(path, text), null);
            }
            catch (Exception unread) when (unread is System.Xml.XmlException or MalformedException)
            {
                why = MapWords.DiagramUnread(Words.Verbatim(Path.GetFileName(path)), RefusedException.Of(unread));
            }
        }
        Refuse(why);
        return (null, why);
    }

    /// <summary>A class diagram's types asked of the server running now, refused while it is not ready.</summary>
    private async Task<DiagramFound> DiagramTypesAsync(IReadOnlyList<DiagramTypeAsked> asked)
    {
        if (session.CSharp is not { IsReady: true } csharp)
        {
            throw new RefusedException(session.WhyCSharpCannot(MapWords.TheDependencyMap));
        }
        return await csharp.DiagramAsync(asked);
    }

    /// <summary>The class diagram's file read again where it changed from the text shown; one deleted closes the diagram, said, as it closes
    /// its tab.</summary>
    private async Task FollowDiagramFileAsync()
    {
        if (dependencyMap?.Diagram is not { Path: { } path } shown)
        {
            return;
        }
        OpenTexts texts = Editors.Texts();
        (string? text, bool there) = await BackgroundWork.Run(() => (texts.Text(path), File.Exists(path) || RemoteVolume.Of(path)?.Answers() == false));
        if (dependencyMap.Diagram == shown && shown.Path == path && !there && Editors.Find(path) is null)
        {
            dependencyMap.CloseDiagram();
            Refuse(MapWords.NoDiagramFile(Words.Verbatim(Path.GetFileName(path))));
            return;
        }
        if (dependencyMap.Diagram != shown || text is null || text == shown.Text || ReadDiagram(path, text).Diagram is not { } read)
        {
            return;
        }
        await dependencyMap.ShowDiagramAsync(read);
    }

    /// <summary>A class diagram's Undo and Redo take back or make again the last command, a change of its .cd among them, as
    /// the Explorer's do.</summary>
    private bool DiagramTakes(string action, object? focused) => action is EditorActions.Undo or EditorActions.Redo
        && dependencyMap is { Diagram: not null } map && focused is Visual inside && map.IsVisualAncestorOf(inside) && UndoCommand(action == EditorActions.Redo, null);

    /// <summary>The class diagram's file changed on disk, or it went or a folder it is in (or every file may have): read again once it rests.</summary>
    private void DiagramFilesChanged(IEnumerable<string> paths, bool every)
    {
        if (dependencyMap?.Diagram is { Path: { } shown } && (every || paths.Any(p => PathNames.Within(shown, p))))
        {
            diagramFollowing?.Restart();
        }
    }

    /// <summary>Types added to a class diagram beside one of its types (above it, or under it), each as wide as its members
    /// need, the first of a new diagram at its top left; those it shows already passed over. Null once added, else why not.</summary>
    private async Task<Words?> AddToDiagramAsync(MapDiagram diagram, IReadOnlyList<DiagramType> types, MapNode? beside, bool above)
    {
        DependencyMapView view = DependencyMapWindow;
        HashSet<string> there = [.. diagram.File.Shapes.Select(s => s.Name), .. diagram.Found.OfType<DiagramType>().Select(t => t.Name)];
        List<DiagramType> adding = [.. types.Where(t => !there.Contains(t.Name)).DistinctBy(t => t.Name)];
        if (adding.Count == 0)
        {
            return null;
        }
        MapBox? from = beside is not null && view.Picture.Boxes.TryGetValue(beside, out MapBox box) ? box : null;
        List<double> widths = [.. adding.Select(view.Picture.WidthFor)];
        IReadOnlyList<(double X, double Y)> places = ClassDiagramLayout.PlacesBeside([.. view.Picture.Boxes.Where(b => b.Key.Parent is null).Select(b => b.Value)], from, widths, above);
        string? project = DiagramProject(diagram, adding);
        IReadOnlyList<DiagramChange> changes = [.. adding.Select((t, i) => new DiagramChange.Add(ElementOf(t.Kind), t.Name, places[i].X, places[i].Y,
            widths[i] / ClassDiagramFile.Inch, MapDiagram.FileNamed(t, project)))];
        return await ChangeDiagramAsync(diagram, changes);
    }

    /// <summary>The project a class diagram is an item of, as Class Designer's always is (<see cref="MapDiagram.FileNamed"/>):
    /// the nearest holding its file, an unsaved one's its first type's; null for a file of no project's.</summary>
    private string? DiagramProject(MapDiagram diagram, IReadOnlyList<DiagramType> adding)
    {
        if (diagram.Path is { } path)
        {
            return ProjectOf(path)?.Path;
        }
        return (diagram.Found.OfType<DiagramType>().FirstOrDefault() ?? adding.FirstOrDefault()) is { } first ? DependencyIds.Read(first.Id)?.Project : null;
    }

    /// <summary>A .cd's element for a type of a kind.</summary>
    private static string ElementOf(string kind) => kind switch
    {
        "interface" => "Interface",
        "struct" or "record struct" => "Struct",
        "enum" => "Enum",
        "delegate" => "Delegate",
        _ => "Class",
    };

    /// <summary>The diagram's type of a name chosen, in the tree and the picture.</summary>
    private void ChooseInDiagram(string name)
    {
        DependencyMapView view = DependencyMapWindow;
        if (view.Diagram is { } diagram && diagram.File.Shapes.Select((s, i) => (s, i)).FirstOrDefault(s => s.s.Name == name || diagram.Found[s.i]?.Name == name) is ({ } shape, _)
            && view.Graph[MapDiagram.IdOf(shape.Name)] is { } node)
        {
            view.Choose(node, fromPicture: false);
        }
    }

    /// <summary>Changes made to a class diagram's text, the names of the types the code renamed or moved written with them:
    /// an unsaved diagram's in memory, a .cd's as one command of Undo, and the diagram shown again from it; changes that
    /// leave its text as it is (a type dropped where it stood) write nothing. Null once made, else why not, refused, the
    /// diagram shown again as it was.</summary>
    private async Task<Words?> ChangeDiagramAsync(MapDiagram diagram, IReadOnlyList<DiagramChange> changes)
    {
        DependencyMapView view = DependencyMapWindow;
        IReadOnlyList<DiagramChange> all = [.. diagram.Followed, .. changes];
        Words? refused;
        try
        {
            string changed = ClassDiagramFile.Changed(diagram.Text, all);
            if (changed == diagram.Text)
            {
                return view.Diagram == diagram ? await view.ShowDiagramAsync(diagram) : null;
            }
            if (diagram.Path is not { } path)
            {
                RecordNew(diagram.Text, changed);
                return await view.ShowDiagramAsync(new MapDiagram(null, changed));
            }
            refused = await Assist.ApplyFileChangesAsync(MapWords.DiagramChanged(Words.Verbatim(Path.GetFileName(path))),
                [new XamlFileChange(path, text => [TextEdit.Between(text, ClassDiagramFile.Changed(text, all))])]);
            if (refused is null)
            {
                await FollowDiagramFileAsync();
                return null;
            }
        }
        catch (Exception unread) when (unread is System.Xml.XmlException or MalformedException)
        {
            refused = MapWords.DiagramUnread(Words.Verbatim(DependencyMapView.DiagramName(diagram)), RefusedException.Of(unread));
        }
        Refuse(refused);
        if (view.Diagram == diagram)
        {
            await view.ShowDiagramAsync(diagram);
        }
        return refused;
    }

    /// <summary>A change of a diagram not yet saved, one command of global Undo as a .cd's is: Undo shows the new diagram as
    /// it was before it and Redo as after, while the new diagram shown stands as the command left it.</summary>
    private void RecordNew(string before, string after)
    {
        Words name = MapWords.NewDiagram;
        using CommandHistory.Recording made = Editors.Commands.Record(MapWords.DiagramChanged(name));
        made.Also(new CommandHistory.Part(name,
            redo => dependencyMap?.Diagram is not { Path: null } shown ? EditorWords.NoLongerThere(name)
                : shown.Text == (redo ? before : after) ? null : EditorWords.ChangedSince(name),
            async redo =>
            {
                await DependencyMapWindow.ShowDiagramAsync(new MapDiagram(null, redo ? after : before));
                return null;
            }));
    }

    /// <summary>Add Base Types, Add Derived Types or Add Held Types to Diagram: the solution's types the chosen type derives
    /// from (under it), that derive from it (above it, as what uses a type stands above it) or that its fields and
    /// properties hold (under it), those the diagram lacks, added.</summary>
    private async Task AddRelatedAsync(string action, Related related)
    {
        DependencyMapView view = DependencyMapWindow;
        if (session.CSharp is not { } csharp || view.Diagram is not { } diagram || view.DiagramType() is not { } node || diagram.FoundOf(node) is not { } type)
        {
            return;
        }
        using Working? work = actions!.Work.Begin(action, MapWords.Reading, stoppable: false);
        if (work is null)
        {
            Refuse(actions.Work.Busy(action));
            return;
        }
        try
        {
            IReadOnlyList<string> names = related switch
            {
                Related.Bases => type.Bases,
                Related.Held => [.. type.Members.Select(m => m.Holds).OfType<string>().Distinct(StringComparer.Ordinal)],
                _ => (await csharp.DiagramAsync([new DiagramTypeAsked(type.Name)], derivedOf: type.Name)).Derived,
            };
            HashSet<string> there = [.. diagram.File.Shapes.Select(s => s.Name), .. diagram.Found.OfType<DiagramType>().Select(t => t.Name)];
            List<string> adding = [.. names.Where(n => !there.Contains(n))];
            if (adding.Count == 0)
            {
                Words none = related switch
                {
                    Related.Bases => MapWords.NoBaseToAdd(Words.Verbatim(type.Shown)),
                    Related.Held => MapWords.NoHeldToAdd(Words.Verbatim(type.Shown)),
                    _ => MapWords.NoDerivedToAdd(Words.Verbatim(type.Shown)),
                };
                work.Tell(false, none);
                Refuse(none);
                return;
            }
            DiagramFound found = await csharp.DiagramAsync([.. adding.Select(n => new DiagramTypeAsked(n))]);
            List<DiagramType> types = [.. found.Types.OfType<DiagramType>()];
            if (await AddToDiagramAsync(diagram, types, node, above: related == Related.Derived) is { } refused)
            {
                work.Tell(false, refused);
                return;
            }
            Words added = MapWords.TypesAdded(types.Count);
            Say(added);
            work.Tell(true, added);
        }
        catch (LanguageServerFailed failed)
        {
            work.Tell(false, failed.Why);
            Refuse(failed.Why);
        }
    }

    /// <summary>Remove from Diagram: the chosen type taken out of the class diagram, its code left as it is.</summary>
    private async Task RemoveFromDiagramAsync()
    {
        DependencyMapView view = DependencyMapWindow;
        if (view.Diagram is { } diagram && view.DiagramType() is { } node && diagram.ShapeOf(node) is { } shape)
        {
            await ChangeDiagramAsync(diagram, [new DiagramChange.Remove(shape.Name)]);
        }
    }

    /// <summary>Save Diagram As: the class diagram written where the person names, as one step of Undo where that is the
    /// folder's, then shown as that file's: true once it is.</summary>
    private async Task<bool> SaveDiagramAsAsync()
    {
        if (dependencyMap?.Diagram is not { } diagram || await PickDiagramSave() is not { } path)
        {
            return false;
        }
        string text;
        try
        {
            text = ClassDiagramFile.Changed(diagram.Text, diagram.Followed);
        }
        catch (Exception unread) when (unread is System.Xml.XmlException or MalformedException)
        {
            Refuse(MapWords.DiagramNotSaved(RefusedException.Of(unread)));
            return false;
        }
        if (await ExportAsync(MapWords.DiagramChanged(Words.Verbatim(Path.GetFileName(path))), path, text) is { } refused)
        {
            Refuse(MapWords.DiagramNotSaved(refused));
            return false;
        }
        OpenTexts texts = Editors.Texts();
        if (ReadDiagram(path, await BackgroundWork.Run(() => texts.Text(path))).Diagram is { } saved && dependencyMap.Diagram == diagram)
        {
            await dependencyMap.ShowDiagramAsync(saved);
        }
        Say(MapWords.DiagramSaved(Words.Verbatim(Folder is { } folder ? PathNames.Shown(path, folder) : path)));
        return dependencyMap.Diagram is { Path: not null };
    }

    /// <summary>Asks where to save the class diagram, starting in the folder of the project it is an item of.</summary>
    private async Task<string?> PickDiagramSaveAsync() => await Pickers.SaveAsync(this, ActionTitles.DiagramSaveAs.TrimmedEnd('…'), "ClassDiagram.cd", "cd",
        Pickers.Type(MapWords.DiagramFileType, ["*" + ClassDiagramFile.Extension]),
        dependencyMap?.Diagram is { } diagram && DiagramProject(diagram, []) is { } project ? Path.GetDirectoryName(project) : Folder);
}
