using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.CSharp;
using Passenger.App.Debugging;
using Passenger.App.Navigation;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>From a Run or Debug signal to the source of the selected program. An explicit location is enough to open
/// source without a server. A Roslyn search can identify several calls contributing to one reading.</summary>
public partial class MainWindow
{
    private Action? clearTelemetryMark;

    private DebugView MakeDebugView()
    {
        debugView = new DebugView(Bottom.Debug);
        BindTelemetry(debugView.Telemetry, ToolWindowIds.Debug);
        return debugView;
    }

    private void BindTelemetry(TelemetryPane pane, string window)
    {
        pane.Folders = () => session.ConsoleFolders(Path.GetDirectoryName(pane.Project));
        pane.Navigation.Requested += (_, id) => Request(id, ToolContext(window, pane));
        pane.LinkClicked += (_, target) =>
        {
            if (target is TelemetryLink)
            {
                pane.Navigation.Open();
            }
            else
            {
                OpenLink(target);
            }
        };
    }

    private void AddTelemetryActions()
    {
        SourceAction(A.GoToTelemetrySource, TelemetryWords.GoToSource);
        SourceAction(A.FindTelemetrySites, TelemetryWords.FindSites);
        SourceAction(A.TelemetryCallHierarchy, TelemetryWords.EmitterHierarchy);
        SourceAction(A.CaptureTelemetry, TelemetryWords.CaptureNext);
        Add(A.GoToCapturedCaller, TelemetryWords.CapturedCaller, ActionGroups.Run, _ =>
        {
            if (ChosenSnapshot() is { } snapshot)
            {
                session.Debug.ShowSnapshot(snapshot, caller: true);
            }
        }, _ => ChosenSnapshot()?.Caller is null ? TelemetryWords.NoCapturedCaller : null);

        TakenSnapshot? ChosenSnapshot() =>
            debugView?.SnapshotsList is { IsEffectivelyVisible: true, SelectedItem: TakenSnapshot snapshot } ? snapshot : null;

        Add(A.ShowTelemetrySample, TelemetryWords.ShowSampleTrace, ActionGroups.Run, context =>
        {
            if (Selected(context) is { Navigation.Sample: { } sample } pane)
            {
                pane.View.ShowPage(TelemetryPage.Traces);
                pane.View.SelectTrace(sample.TraceId, sample.SpanId);
            }
        }, context => Selected(context)?.Navigation.Sample is null ? TelemetryWords.ChooseSample : null);

        void SourceAction(string id, Words title)
        {
            Add(id, title, ActionGroups.Run, context =>
            {
                if (Selected(context) is { Navigation.Selected: { } signal } pane)
                {
                    IdeErrors.Observe(WorkingAsync(id, TelemetryWords.LookingForSource, () => TelemetrySourceAsync(id, pane, signal)));
                }
            }, context => Selected(context) is { Navigation.Selected: { } signal } pane
                ? signal.Reported is null && (pane.Project is null || session.CSharp is not { IsReady: true })
                    ? pane.Project is null ? TelemetryWords.NoSites : session.WhyCSharpCannot(title)
                    : null
                : TelemetryWords.ChooseSignal);
        }

        TelemetryPane? Selected(ActionContext context)
        {
            TelemetryPane run = Bottom.RunWindow.Telemetry;
            TelemetryPane? debug = debugView?.Telemetry;
            TelemetryPane? choice = context.ToolWindow?.Id switch
            {
                ToolWindowIds.Debug => debug,
                ToolWindowIds.Run => run,
                _ => run.IsEffectivelyVisible && run.Navigation.Selected is not null ? run : debug,
            };
            return choice is { IsEffectivelyVisible: true } ? choice : null;
        }
    }

    /// <summary>The same reported locations in a dashboard with no local run, such as the Aspire window.</summary>
    private async Task OpenReportedSourceAsync(TelemetryLink link)
    {
        ProjectSession owner = session;
        TelemetrySite? site = await ReportedAsync(new TelemetryFiles(owner, null), link);
        if (owner == session && !owner.IsEnded)
        {
            if (site is null)
            {
                Say(TelemetryWords.NoSites);
            }
            else
            {
                NavigateTo(site.Path, SitePosition(site.At));
            }
        }
    }

    private async Task<TelemetrySite?> ReportedAsync(TelemetryFiles files, TelemetryLink link)
    {
        if (await BackgroundWork.Run(() => files.Match(link)) is not { } path)
        {
            return null;
        }
        TextSnapshot? open = Editors.Find(path)?.Text.Snapshot;
        return await BackgroundWork.Run(() => TelemetryFiles.Reported(path, link, open ?? ServerPlaces.Read(path)));
    }

    private async Task<(bool, Words)> TelemetrySourceAsync(string action, TelemetryPane pane, TelemetrySignal signal)
    {
        using IDisposable held = BackgroundWork.Scope();
        ProjectSession owner = session;
        string? project = pane.Project;
        TelemetryFiles files = new(owner, project);
        bool Current() => owner == session && !owner.IsEnded && pane.Navigation.Selected == signal && pane.Project == project;
        TelemetrySite? given = signal.Reported is { } link ? await ReportedAsync(files, link) : null;
        List<TelemetrySite> sites = [];
        if ((given is null || action == A.FindTelemetrySites) && Current() && project is not null && owner.CSharp is { IsReady: true, Session: { } server })
        {
            using CancellationTokenSource stop = new();
            pane.Navigation.SelectionChanged += Cancel;
            try
            {
                TelemetryRequest request = new(project, signal.Kind, signal.Name, signal.Scope, signal.Level);
                sites = await BackgroundWork.Run(async () =>
                {
                    TelemetrySitesFound found = await server.ExtensionAsync<TelemetrySitesFound>(Handlers.TelemetrySites, request, stop.Token).ConfigureAwait(false);
                    return files.Matches(found, signal, stop.Token);
                });
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested || !Current())
            {
                return (false, TelemetryWords.SelectionChanged);
            }
            catch (LanguageServerFailed failure)
            {
                return (false, SharedWords.Failed(TelemetryWords.LookingForSource, failure.Why));
            }
            finally
            {
                pane.Navigation.SelectionChanged -= Cancel;
            }

            void Cancel(object? sender, EventArgs e) => stop.Cancel();
        }
        if (!Current())
        {
            return (false, TelemetryWords.SelectionChanged);
        }
        if (given is not null && !sites.Any(s => PathNames.Same(s.Path, given.Path) && s.At.Line == given.At.Line))
        {
            sites.Insert(0, given);
        }
        if (sites.Count == 0)
        {
            return (false, owner.CSharp is not { IsReady: true } && given is null && project is not null
                ? owner.WhyCSharpCannot(TelemetryWords.GoToSource) : TelemetryWords.NoSites);
        }
        Words title = TelemetryWords.SitesOf(signal.Label);
        if (action == A.FindTelemetrySites)
        {
            await ShowUsagesAsync(new UsagesFound(title, [.. sites.Select(s => new LspLocation(DocumentUris.FromPath(s.Path),
                new LspRange(SitePosition(s.At), SitePosition(s.End))))], null, null));
            return (true, title);
        }
        if (sites.Count == 1)
        {
            return await GoAsync(sites[0]);
        }
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(sites.Select(s => s.Path), ProjectNameOf);
        Vcs.ChoicePopup popup = new(title, History.HistoryWords.SearchByName, [.. sites.Select(s => new Vcs.Choice(
            Words.Verbatim(TextCuts.To(s.Preview, 44)), FilePlace.Of(s.Path, s.At.Line, apart), s, IsCode: true))], NavigationWords.NothingFound);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is TelemetrySite site)
            {
                IdeErrors.Observe(WorkingAsync(action, TelemetryWords.LookingForSource, () => GoAsync(site)));
            }
        });
        return (true, title);

        async Task<(bool, Words)> GoAsync(TelemetrySite site)
        {
            TextSnapshot? opened = Editors.Find(site.Path)?.Text.Snapshot;
            TextSnapshot? text = await BackgroundWork.Run(() => files.Unchanged(site, opened));
            if (!Current())
            {
                return (false, TelemetryWords.SelectionChanged);
            }
            if (text is null || Editors.Find(site.Path)?.Text.Snapshot != opened)
            {
                return (false, TelemetryWords.SourceChanged);
            }
            TextPosition position = ServerPlaces.PositionOf(text, SitePosition(site.At));
            NavigateTo(site.Path, position);
            if (Editors.Active is not { } document || !PathNames.Same(document.Path, site.Path))
            {
                return (false, TelemetryWords.NoSites);
            }
            MarkTelemetry(document, position.Line, pane.Navigation, signal, sites.Count > 1);
            Words place = FilePlace.Of(site.Path, position.Line);
            if (action == A.CaptureTelemetry)
            {
                return CaptureTelemetry(document, position, place);
            }
            if (action == A.TelemetryCallHierarchy)
            {
                if (document.Syntax?.Current.Root.FindToken(text.GetOffset(position)).Parent?.AncestorsAndSelf().FirstOrDefault(node =>
                    node is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or BasePropertyDeclarationSyntax) is not { } declaration
                    || DeclaredNames.Of(declaration) is not SyntaxToken token)
                {
                    return (false, WindowWords.NoCallableAtCaret);
                }
                Editors.CodeEditor.GoTo(text.GetPosition(token.SpanStart));
                if (await ShowCallHierarchyAsync() is { } why)
                {
                    return (false, why);
                }
            }
            return (true, place);
        }
    }

    private static LspPosition SitePosition(Place at) => new(at.Line, at.Character);

    private (bool, Words) CaptureTelemetry(OpenDocument document, TextPosition position, Words place)
    {
        BreakpointStore points = session.Debug.Breakpoints;
        if (document.Syntax?.Current is not { } parsed)
        {
            return (false, Refusals.NotCSharp);
        }
        if (points.Muted)
        {
            return (false, TelemetryWords.MutedCapture);
        }
        int line = position.Line;
        if (points.In(document.Path).Any(p => p.Line == line))
        {
            return (false, TelemetryWords.BreakpointKept(place));
        }
        // An inline observable callback shares a line with its registration. Only the callback runs for each reading.
        int? column = LambdaBreakpoints.At(parsed, parsed.Text.GetOffset(position))?.Body - parsed.Text.GetLineStart(line);
        points.Set(document.Path, line, column: column, kind: point =>
        {
            BreakpointStore.MadeTemporary(point);
            point.Snapshot = new SnapshotPoint(Limit: 1);
        });
        return (true, TelemetryWords.Capturing(place));
    }

    /// <summary>Keep the value on just the line requested. A chart reading belongs to its series, which can include
    /// several calls. The mark leaves with the selection or the version of the document it names.</summary>
    private void MarkTelemetry(OpenDocument document, int line, TelemetryNavigation navigation, TelemetrySignal signal, bool several)
    {
        clearTelemetryMark?.Invoke();
        clearTelemetryMark = Clear;
        navigation.SelectionChanged += Changed;
        signal.Changed += Show;
        document.Text.Changed += Changed;
        Editors.Closed += ClosedDocument;
        Show(null, EventArgs.Empty);

        void Show(object? sender, EventArgs e)
        {
            Words label = several && signal.Kind == TelemetryKind.Metric ? TelemetryWords.AllSites(signal.Annotation) : signal.Annotation;
            document.TelemetryAnnotations = [new LineAnnotation(line, label, LineAnnotationLook.Chip)];
        }

        void ClosedDocument(object? sender, OpenDocument closed)
        {
            if (document == closed)
            {
                Clear();
            }
        }

        void Changed(object? sender, EventArgs e) => Clear();

        void Clear()
        {
            clearTelemetryMark = null;
            navigation.SelectionChanged -= Changed;
            signal.Changed -= Show;
            document.Text.Changed -= Changed;
            Editors.Closed -= ClosedDocument;
            document.TelemetryAnnotations = [];
        }
    }
}
