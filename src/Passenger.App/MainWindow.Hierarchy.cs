using Passenger.App.CSharp;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App;

/// <summary>Call Hierarchy, Type Hierarchy and Inspect This: the symbol at the caret in the Hierarchy window, its callers or
/// callees, its supertypes or subtypes, or where its value comes from or goes, from the language server.</summary>
public partial class MainWindow
{
    private HierarchyView? hierarchy;

    /// <summary>The Hierarchy tool window, built as it is first shown or asked for.</summary>
    public HierarchyView Hierarchy => hierarchy ?? (HierarchyView)Dock[ToolWindowIds.Hierarchy].Content;

    private void AddHierarchy()
    {
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Hierarchy, ToolWindowTitles.Hierarchy, IconKeys.Hierarchy, () =>
        {
            hierarchy = new HierarchyView();
            hierarchy.GoToRequested += (_, node) => NavigateTo(node.Path, node.Where);
            hierarchy.ActionRequested += (_, action) => Request(action);
            hierarchy.Failed += (_, why) => status.Text = why;
            return hierarchy;
        }, Docking.ToolAnchor.RightTop)
        {
            Purpose = ToolWindowPurposes.Hierarchy,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.WhenShown,
            Action = AppActions.ShowHierarchyWindow,
            Leaves = Docking.ToolWindowLeaves.Emptied(() =>
            {
                hierarchyAsk = null;
                hierarchy?.LetGo();
            }),
            ExpandAll = () => IdeErrors.Observe(ExpandHierarchyAsync()),
            CollapseAll = () => Hierarchy.CollapseAll(),
            Symbol = () => hierarchy?.Symbol,
        });
        // What the server finds at the caret, or why it found nothing, the status bar says as it answers.
        actions!.Add(new IdeAction(AppActions.CallHierarchy, ActionTitles.CallHierarchy, ActionGroups.Ide, context => IdeErrors.Observe(ShowCallHierarchyAsync()))
        {
            WhyNot = NeedsCSharpServer,
            Menus = [new MenuPlace("Navigate", 2, 7)],
        });
        actions.Add(new IdeAction(AppActions.TypeHierarchy, ActionTitles.TypeHierarchy, ActionGroups.Ide, context => IdeErrors.Observe(ShowTypeHierarchyAsync()))
        {
            WhyNot = NeedsCSharpServer,
            Menus = [new MenuPlace("Navigate", 2, 8)],
        });
        actions.Add(new IdeAction(AppActions.InspectThis, ActionTitles.InspectThis, ActionGroups.Ide, context => IdeErrors.Observe(InspectThisAsync()))
        {
            WhyNot = NeedsCSharpServer,
            Menus = [new MenuPlace("Navigate", 2, 11)],
            Words = ["Value Origin", "Value Destination", "Data Flow", "Track Value Source", "Incoming Calls", "Outgoing Calls"],
        });
    }

    /// <summary>Expand All in the Hierarchy window, which Stop Background Work ends: a much-called method's levels are thousands of
    /// questions. Told under an id of its own, as the action's would grey Expand All in every other window.</summary>
    private async Task ExpandHierarchyAsync()
    {
        using Working? expanding = actions!.Work.Begin(HierarchyView.Opening, ToolWindowWords.OpeningHierarchy);
        if (expanding is null)
        {
            status.Text = actions.Work.Busy(HierarchyView.Opening);
            return;
        }
        await Hierarchy.ExpandAllAsync(expanding.Stopping);
    }

    /// <summary>Inspect This: what the symbol at the caret offers to inspect, at the caret (where its value comes from and goes,
    /// its callers and callees, its supertypes and subtypes), the one chosen shown in the Hierarchy window; null once offered,
    /// else why not.</summary>
    public async Task<Words?> InspectThisAsync()
    {
        // Held, so what comes next in the window finds the choices offered.
        using IDisposable held = BackgroundWork.Scope();
        (Roslyn.Extension.Inspected? found, Words? why) = await InspectedAsync();
        if (found is not { Name: { } name })
        {
            return why;
        }
        (bool Offered, Words Title, Words Detail, Func<Task> Show)[] offers =
        [
            (found.Value is not null, WindowWords.ValueOrigins, WindowWords.ValueOriginsOf(name), () => ShowValueFlowAsync(name, found.Value!, destinations: false)),
            (found.Value is not null, WindowWords.ValueDestinations, WindowWords.ValueDestinationsOf(name), () => ShowValueFlowAsync(name, found.Value!, destinations: true)),
            (found.Calls, ToolWindows.ToolWindowWords.Callers, WindowWords.CallersOf(name), () => ShowCallHierarchyAsync()),
            (found.Calls, ToolWindows.ToolWindowWords.Callees, WindowWords.CalleesOf(name), () => ShowCallHierarchyAsync(callees: true)),
            (found.Types, ToolWindows.ToolWindowWords.Supertypes, WindowWords.SupertypesOf(name), () => ShowTypeHierarchyAsync()),
            (found.Types, ToolWindows.ToolWindowWords.Subtypes, WindowWords.SubtypesOf(name), () => ShowTypeHierarchyAsync(subtypes: true)),
        ];
        List<Choice> choices = [.. offers.Where(o => o.Offered).Select(o => new Choice(o.Title, o.Detail, o.Show))];
        if (choices.Count == 0)
        {
            return Said(Refusals.NothingToInspect(name));
        }
        assist.OfferAtCaret(ActionTitles.InspectThis.TrimmedEnd('…'), choices, choice => choice?.Value is Func<Task> show ? show() : Task.CompletedTask);
        return null;
    }

    /// <summary>What the extension finds to inspect at the caret, or why nothing, said in the status bar.</summary>
    private async Task<(Roslyn.Extension.Inspected? Found, Words? Why)> InspectedAsync()
    {
        Words what = ActionTitles.InspectThis.TrimmedEnd('…');
        if (session.CSharp is not { } csharp)
        {
            return (null, Said(session.WhyNoCSharp));
        }
        if (Editors.Active is not { } active || (csharp.For(active) is null && !GeneratedCode.IsCopy(active.Path)))
        {
            return (null, Said(Refusals.NothingToInspect(null)));
        }
        CSharpDocument? features = csharp.For(active);
        if (!csharp.IsReady || features is { Lsp: null })
        {
            return (null, Said(csharp.Unready(what, active)));
        }
        try
        {
            (LspDocument? lsp, Words? refused) = features is null ? await csharp.Generated.AskableAsync(active) : (features.Lsp, null);
            if (lsp is null || Editors.Active != active)
            {
                return (null, Said(refused ?? Refusals.NothingToInspect(null)));
            }
            Roslyn.Extension.Inspected found = await lsp.ExtensionAsync<Roslyn.Extension.Inspected>(Roslyn.Extension.Handlers.InspectAt,
                new Roslyn.Extension.Caret(lsp.PlaceOf(Editors.CodeEditor.Selections.Primary.Caret)));
            return found.Name is null ? (null, Said(Refusals.NothingToInspect(null))) : (found, null);
        }
        catch (LanguageServerFailed failed)
        {
            return (null, Said(SharedWords.Failed(what, failed.Why)));
        }
    }

    /// <summary>A hierarchy as the window shows it: its top, its heading, its two directions, and which is shown first.</summary>
    private sealed record HierarchyFound(HierarchyNode Top, Words Heading, HierarchyDirection One, HierarchyDirection Other, bool First);

    /// <summary>How the hierarchy shown is found from its symbol's place, asked again once a symbol in it is renamed.</summary>
    private Func<LspDocument, int, Task<HierarchyFound?>>? hierarchyAsk;

    /// <summary>A hierarchy found at the caret shown in the window, which asks for it again as <paramref name="ask"/> does.</summary>
    private Task ShowHierarchyAsync(HierarchyFound found, Func<LspDocument, int, Task<HierarchyFound?>> ask)
    {
        hierarchyAsk = ask;
        ShowToolWindow(ToolWindowIds.Hierarchy);
        return Hierarchy.ShowAsync(found.Heading, found.Top, found.One, found.Other, found.First);
    }

    /// <summary>A value's flow in the Hierarchy window: its holder at the top, and under it where its value comes from, the
    /// server's own value tracking, or where it goes, each place opened on to where its own value comes from or goes.</summary>
    public async Task<Words?> ShowValueFlowAsync(string name, Roslyn.Extension.ValueFlowItem value, bool destinations)
    {
        // Held, so what comes next in the window finds the first level listed.
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            await ShowHierarchyAsync(await FlowAsync(name, value), async (lsp, offset) =>
                await lsp.ExtensionAsync<Roslyn.Extension.Inspected>(Roslyn.Extension.Handlers.InspectAt, new Roslyn.Extension.Caret(lsp.PlaceOf(offset))) is { Name: { } now, Value: { } again }
                    ? await FlowAsync(now, again) : null);
            return null;
        }
        catch (LanguageServerFailed failed)
        {
            return Said(SharedWords.Failed(ActionTitles.InspectThis.TrimmedEnd('…'), failed.Why));
        }

        async Task<HierarchyFound> FlowAsync(string named, Roslyn.Extension.ValueFlowItem of)
        {
            HierarchyItem root = ItemOf(of);
            HierarchyNode top = (await NodesAsync([(root, root.SelectionRange)]))[0];
            return new HierarchyFound(top, ToolWindowWords.ValueOf(named), new HierarchyDirection(ToolWindowWords.Origins, from => ValueLevelAsync(from, origins: true)),
                new HierarchyDirection(ToolWindowWords.Destinations, from => ValueLevelAsync(from, origins: false)), First: !destinations);
        }
    }

    /// <summary>One level of a value's flow, where the item's value comes from or goes.</summary>
    private async Task<IReadOnlyList<HierarchyNode>> ValueLevelAsync(HierarchyItem of, bool origins)
    {
        if (of.Data is not { } data || System.Text.Json.JsonSerializer.Deserialize<Roslyn.Extension.ValueFlowItem>(data) is not { } asked)
        {
            return [];
        }
        Roslyn.Extension.ValueFlowFound found = await Running().ExtensionAsync<Roslyn.Extension.ValueFlowFound>(Roslyn.Extension.Handlers.ValueFlow,
            new Roslyn.Extension.ValueFlowAsked(asked, origins));
        return await NodesAsync([.. found.Items.Select(ItemOf).Select(i => (i, i.SelectionRange))], names: false);
    }

    /// <summary>A place of a value's flow as a hierarchy's item, the place itself its data to ask on from.</summary>
    private static HierarchyItem ItemOf(Roslyn.Extension.ValueFlowItem place)
    {
        LspRange range = new(new LspPosition(place.From.Line, place.From.Character), new LspPosition(place.To.Line, place.To.Character));
        return new HierarchyItem
        {
            Name = place.Name,
            Kind = (SymbolKind)place.Kind,
            Detail = place.Detail,
            Uri = DocumentUris.FromPath(place.Path),
            Range = range,
            SelectionRange = range,
            Data = System.Text.Json.JsonSerializer.SerializeToElement(place),
        };
    }

    /// <summary>Call Hierarchy: who calls the symbol at the caret, and whom it calls (first with <paramref name="callees"/>);
    /// null when shown, else why not.</summary>
    public Task<Words?> ShowCallHierarchyAsync(bool callees = false) => ShowAtCaretAsync(ActionTitles.CallHierarchy, WindowWords.NoCallableAtCaret, async (lsp, offset) =>
        await TopAsync(await lsp.PrepareCallHierarchyAsync(offset)) is not { } top ? null
            : new HierarchyFound(top, ToolWindowWords.CallsOf(top.Name), new HierarchyDirection(ToolWindowWords.Callers, async of =>
                CallerOrder.Of(await NodesAsync([.. (await Running().IncomingCallsAsync(of)).SelectMany(call => call.Sites())]), n => n.Path, n => n.Where.Line, n => n.Where.Column))
            {
                Without = session.UsesWithout(top.Path),
            },
            new HierarchyDirection(ToolWindowWords.Callees, async of => await NodesAsync([.. (await Running().OutgoingCallsAsync(of)).Select(call => (call.To, call.To.SelectionRange))])), First: !callees));

    /// <summary>Type Hierarchy: the type at the caret's base types and interfaces, and the types that derive from it, first
    /// with <paramref name="subtypes"/> or where it has no base but object (an interface, a class deriving from nothing).</summary>
    public Task<Words?> ShowTypeHierarchyAsync(bool subtypes = false) => ShowAtCaretAsync(ActionTitles.TypeHierarchy, WindowWords.NoTypeAtCaret, async (lsp, offset) =>
    {
        if (await TopAsync(await lsp.PrepareTypeHierarchyAsync(offset)) is not { } top)
        {
            return null;
        }
        IReadOnlyList<HierarchyItem>? above = await Running().Server.SupertypesAsync(top.Item);
        bool aboveObject = above.Count > 0;
        return new HierarchyFound(top, ToolWindowWords.HierarchyOf(top.Name),
            new HierarchyDirection(ToolWindowWords.Supertypes, async of =>
            {
                // The root's are those just asked for, once; any other level's, and the root's again, asked as it opens.
                IReadOnlyList<HierarchyItem> types = ReferenceEquals(of, top.Item) && above is { } asked ? asked : await Running().Server.SupertypesAsync(of);
                above = null;
                return await NodesAsync([.. types.Select(t => (t, t.SelectionRange))]);
            }),
            new HierarchyDirection(ToolWindowWords.Subtypes, async of => await NodesAsync([.. (await Running().Server.SubtypesAsync(of)).Select(t => (t, t.SelectionRange))]))
            {
                Without = session.DeclaredWithout(top.Path),
            },
            First: !subtypes && aboveObject);
    });

    /// <summary>A hierarchy's root from what the server prepares; null where it prepares none.</summary>
    private async Task<HierarchyNode?> TopAsync(HierarchyItem? item) => item is null ? null : (await NodesAsync([(item, item.SelectionRange)]))[0];

    /// <summary>The hierarchy <paramref name="ask"/> finds of the symbol at the caret, shown; null when shown, else why not.</summary>
    private async Task<Words?> ShowAtCaretAsync(Words what, Words none, Func<LspDocument, int, Task<HierarchyFound?>> ask)
    {
        (HierarchyFound? found, Words? why) = await Prepare(what, none, ask);
        if (found is null)
        {
            return why;
        }
        await ShowHierarchyAsync(found, ask);
        return null;
    }

    /// <summary>Asks for the hierarchy shown again from its symbol's place, a symbol in it renamed or that taken back, so its rows
    /// go by their names now; left as it is where its file can't be read or its server answers nothing.</summary>
    private async Task AskHierarchyAgainAsync()
    {
        if (hierarchyAsk is not { } ask || hierarchy is not { Asked: { } of } view || session.CSharp is not { } csharp)
        {
            return;
        }
        using IDisposable held = BackgroundWork.Scope();
        OpenDocument document;
        IDisposable lent;
        try
        {
            (document, lent) = Editors.Lend(of.Path);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return;
        }
        try
        {
            // The rename's files not open are the server's once it has read them.
            await csharp.TakeInWrittenAsync(Patience.Limit, null, CancellationToken.None);
            if (csharp.For(document)?.Lsp is { } lsp && await ask(lsp, document.Text.Snapshot.GetOffset(of.At)) is { } found
                && hierarchyAsk == ask && view.Asked == of && session.CSharp == csharp)
            {
                await view.ShowAgainAsync(found.Heading, found.Top, found.One, found.Other);
            }
        }
        catch (LanguageServerFailed failed)
        {
            status.Text = failed.Why;
        }
        finally
        {
            lent.Dispose();
        }
    }

    /// <summary>The hierarchy of the symbol at the caret, in a file of the server's or a generator's code copied, or
    /// why there is none, said in the status bar: no server, nothing there, the server not ready, or its failure.</summary>
    private async Task<(HierarchyFound? Found, Words? Why)> Prepare(Words what, Words none, Func<LspDocument, int, Task<HierarchyFound?>> ask)
    {
        if (session.CSharp is not { } csharp)
        {
            return (null, Said(session.WhyNoCSharp));
        }
        if (Editors.Active is not { } active || (csharp.For(active) is null && !GeneratedCode.IsCopy(active.Path)))
        {
            return (null, Said(none));
        }
        CSharpDocument? features = csharp.For(active);
        if (!csharp.IsReady || features is { Lsp: null })
        {
            return (null, Said(csharp.Unready(what, active)));
        }
        try
        {
            (LspDocument? lsp, Words? refused) = features is null ? await csharp.Generated.AskableAsync(active) : (features.Lsp, null);
            if (lsp is null || Editors.Active != active)
            {
                return (null, Said(refused ?? none));
            }
            HierarchyFound? found = await ask(lsp, Editors.CodeEditor.Selections.Primary.Caret);
            // Answered once another folder is open, it is no symbol of that one's.
            return found is null || session.CSharp != csharp ? (null, Said(none)) : (found, null);
        }
        catch (LanguageServerFailed failed)
        {
            return (null, Said(SharedWords.Failed(what, failed.Why)));
        }
    }

    /// <summary>The server running now, asked for as each level of a hierarchy opens: the window may have been shown by
    /// one since started again.</summary>
    private RoslynSession Running() =>
        session.CSharp?.Session ?? throw new LanguageServerFailed(Refusals.CSharpNotRunning);

    private Words Said(Words why)
    {
        status.Text = why;
        return why;
    }

    /// <summary>A level's rows, each landing at its place (a call, or the item's name) in the editor's lines of the file
    /// its code was written in (<see cref="RoslynSession.WrittenAsync"/>), each file read once for it.</summary>
    private async Task<IReadOnlyList<HierarchyNode>> NodesAsync(IReadOnlyList<(HierarchyItem Item, LspRange At)> found, bool names = true)
    {
        // Each row's place, then where each symbol a row names is declared.
        IReadOnlyList<LspLocation> places = await Running().WrittenAsync([.. found.Select(f => new LspLocation(f.Item.Uri, f.At)),
            .. names ? found.Select(f => new LspLocation(f.Item.Uri, f.Item.SelectionRange)) : []]);
        if (session.CSharp is { } csharp)
        {
            places = await csharp.Generated.CopiedAsync(places);
        }
        Func<string, TextSnapshot?> texts = ServerPlaces.Texts(Editors);
        return [.. found.Select((f, i) =>
        {
            string path = DocumentUris.ToPath(places[i].Uri);
            HierarchyNode node = new(f.Item, path, ServerPlaces.PositionOf(texts(path), places[i].Range.Start)) { Symbol = names ? SymbolAt(places[found.Count + i]) : null };
            foreach (string file in new[] { path, node.Symbol?.Path }.OfType<string>().Distinct(PathNames.Comparer))
            {
                if (Editors.Find(file) is { HoldsText: true } open)
                {
                    node.Attach(file, open.Text);
                }
            }
            return node;
        })];

        ListedSymbol? SymbolAt(LspLocation declared)
        {
            string path = DocumentUris.ToPath(declared.Uri);
            if (texts(path) is not { } text || ServerPlaces.PositionOf(text, declared.Range.Start) is var at && at.Line >= text.LineCount
                || AssistContext.NameAt(text, text.GetOffset(at)) is not { Length: > 0 } name)
            {
                return null;
            }
            return new ListedSymbol(name, path, at);
        }
    }
}
