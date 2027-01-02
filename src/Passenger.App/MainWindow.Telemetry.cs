using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.CSharp;
using Passenger.App.Debugging;
using Passenger.App.Navigation;
using Passenger.App.Run;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>From a log, a span or a metric of the Run, Debug, Aspire or Containers window to the C# that writes it: the line its record names,
/// else the calls Roslyn finds in the program's project and those it references; and the next one captured under the
/// debugger, a snapshot point there for that session alone.</summary>
public partial class MainWindow
{
    private DebugView MakeDebugView()
    {
        debugView = new DebugView(Bottom.Debug);
        BindTelemetry(debugView.Telemetry, ToolWindowIds.Debug);
        debugView.Telemetry.Navigation.CannotCapture = () => Bottom.Debug.NotLive() ?? (session.Debug.Breakpoints.Muted ? TelemetryWords.MutedCapture : null);
        return debugView;
    }

    private void BindTelemetry(TelemetryPane pane, [IdentifierOf(typeof(ToolWindowIds))] string window)
    {
        pane.Session = () => session;
        pane.Navigation.ProjectOf = _ => pane.Project;
        pane.Navigation.DebuggedBy = _ => session.Debug.Session;
        pane.Navigation.Requested += (_, id) => Request(id, ToolContext(window, pane));
        pane.LinkClicked += (_, target) => OpenLink(target);
    }

    /// <summary>The records of a run of several services (the Aspire and Containers windows'), each of whose project and debugger
    /// is its own service's in the run <paramref name="runOf"/> says is shown, else, for one program's run, the project
    /// <paramref name="alone"/> gives.</summary>
    private void BindTelemetry(TelemetryView view, [IdentifierOf(typeof(ToolWindowIds))] string window, Func<ServiceRun?> runOf, Func<string?>? alone = null)
    {
        TelemetryNavigation navigation = view.Navigation;
        navigation.ProjectOf = signal => ServiceOf(signal)?.Service.Project ?? alone?.Invoke();
        navigation.DebuggedBy = signal => ServiceOf(signal) is ({ } run, { } service)
            ? Bottom.Debug.Sessions.FirstOrDefault(tab => tab is { IsLive: true, Session: not null } && tab.Name == run.NameOf(service))?.Session : null;
        navigation.CannotCapture = () => navigation.Selected is not { } signal || navigation.DebuggedBy(signal) is null ? TelemetryWords.DebugToCapture
            : session.Debug.Breakpoints.Muted ? TelemetryWords.MutedCapture : null;
        navigation.Requested += (_, id) => Request(id, ToolContext(window, view.Both));

        (ServiceRun Run, IRunService Service)? ServiceOf(TelemetrySignal signal) => runOf() is { } run
            && run.Services.FirstOrDefault(s => TelemetrySource.Of(signal.From.Service, signal.From.Resource, s.Name)) is { } service ? (run, service) : null;
    }

    private void AddTelemetryActions()
    {
        SourceAction(A.GoToTelemetrySource, TelemetryWords.GoToSource);
        SourceAction(A.FindTelemetrySites, TelemetryWords.FindSites);
        SourceAction(A.CaptureTelemetry, TelemetryWords.CaptureNext);

        void SourceAction(string id, Words title) => Add(id, title, ActionGroups.Run, context =>
        {
            if (TelemetryShown(context) is { Selected: { } signal } shown)
            {
                IdeErrors.Observe(WorkingAsync(id, TelemetryWords.LookingForSource, () => TelemetrySourceAsync(id, shown, signal)));
            }
        }, context => WhyNoTelemetrySource(id, title, TelemetryShown(context)));
    }

    /// <summary>The Telemetry a tool window shows, the keys being in it, else the Run window's or the Debug window's with
    /// something chosen; null where none is seen.</summary>
    private TelemetryNavigation? TelemetryShown(ActionContext context)
    {
        TelemetryNavigation run = Bottom.RunWindow.Telemetry.Navigation;
        TelemetryNavigation? shown = context.ToolWindow?.Id switch
        {
            ToolWindowIds.Debug => debugView?.Telemetry.Navigation,
            ToolWindowIds.Run => run,
            ToolWindowIds.Aspire => aspireView?.Telemetry.Navigation,
            ToolWindowIds.Containers => containersView?.Telemetry.Navigation,
            _ => run is { Selected: not null } && Seen(run) ? run : debugView?.Telemetry.Navigation,
        };
        return shown is not null && Seen(shown) ? shown : null;

        static bool Seen(TelemetryNavigation navigation) => navigation.View?.Both.IsEffectivelyVisible == true;
    }

    private Words? WhyNoTelemetrySource(string action, Words title, TelemetryNavigation? shown)
    {
        if (shown?.Selected is not { } signal)
        {
            return TelemetryWords.ChooseSignal;
        }
        if (action == A.CaptureTelemetry && shown.CannotCapture() is { } why)
        {
            return why;
        }
        return signal.Written is not null ? null : shown.ProjectOf(signal) is null ? TelemetryWords.NoProject : session.CSharp is { IsReady: true } ? null : session.WhyCSharpCannot(title);
    }

    /// <summary>Goes to where a signal is written (Go to Telemetry Source, Capture Next Emission), a choice where it may be
    /// several calls, or lists them (Find All Emission Sites). What is chosen since, or another program, lets it go.</summary>
    private async Task<(bool, Words)> TelemetrySourceAsync(string action, TelemetryNavigation shown, TelemetrySignal signal)
    {
        using IDisposable held = BackgroundWork.Scope();
        using CancellationTokenSource stop = new();
        ProjectSession owner = session;
        string? project = shown.ProjectOf(signal);
        bool Current() => owner == session && !owner.IsEnded && shown.Selected == signal && shown.ProjectOf(signal) == project;
        void Cancel(object? sender, EventArgs e) => stop.Cancel();
        shown.SelectionChanged += Cancel;
        TelemetrySite? written;
        List<TelemetrySite> sites = [];
        try
        {
            written = await WrittenAtAsync(shown, signal);
            if ((written is null || action == A.FindTelemetrySites) && Current() && project is not null && owner.CSharp is { IsReady: true, Session: { } server })
            {
                TelemetryRequest request = new(project, signal.Kind, signal.Name, signal.Scope, signal.Level);
                sites = await BackgroundWork.Run(async () => TelemetryPlaces.Of(signal,
                    await server.ExtensionAsync<TelemetrySitesFound>(Handlers.TelemetrySites, request, stop.Token).ConfigureAwait(false), stop.Token));
            }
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
            shown.SelectionChanged -= Cancel;
        }
        if (!Current())
        {
            return (false, TelemetryWords.SelectionChanged);
        }
        if (written is not null && !sites.Any(s => PathNames.Same(s.Path, written.Path) && s.At.Line == written.At.Line))
        {
            sites.Insert(0, written);
        }
        Words? without = project is null ? null : owner.ReachWithout(project);
        if (sites.Count == 0)
        {
            Words none = project is null ? TelemetryWords.NoProject : owner.CSharp is { IsReady: true }
                ? TelemetryWords.NoSites(Path.GetFileNameWithoutExtension(project)) : owner.WhyCSharpCannot(TelemetryWords.GoToSource);
            return (false, without is null ? none : Clauses.Below(none, without));
        }
        if (action == A.FindTelemetrySites)
        {
            Words title = TelemetryWords.SitesOf(signal.Label);
            await ShowUsagesAsync(new UsagesFound(title, [.. sites.Select(s => new LspLocation(DocumentUris.FromPath(s.Path), new LspRange(PositionOf(s.At), PositionOf(s.End))))], without, null));
            return (true, title);
        }
        return sites.Count == 1 ? await GoToSiteAsync(action, shown, signal, sites[0], Current) : ChooseSite(action, shown, signal, sites, Current);
    }

    /// <summary>Where a record says it was written, in its file's text as it is now: through the lines edited since the build
    /// under the debugger, which carries them; null where it names no file there is, or a line the file no longer has.</summary>
    private async Task<TelemetrySite?> WrittenAtAsync(TelemetryNavigation shown, TelemetrySignal signal)
    {
        if (shown.View is not { } view || await view.WrittenAtAsync(signal) is not { } link)
        {
            return null;
        }
        int line = link.Position.Line;
        DebugSession? running = shown == Bottom.RunWindow.Telemetry.Navigation ? null : shown.DebuggedBy(signal);
        bool debugged = running is not null || shown == debugView?.Telemetry.Navigation;
        if (running is not null)
        {
            line = session.Debug.LineNow(running, link.Path, line + 1) - 1;
        }
        TextSnapshot? open = Editors.Find(link.Path)?.Text.Snapshot;
        return await BackgroundWork.Run(() => TelemetryPlaces.Reported(link.Path, line, compiled: !debugged && link.CompiledLines, open));
    }

    /// <summary>The calls a signal may be written at, each by its code and place, the one chosen gone to.</summary>
    private (bool, Words) ChooseSite(string action, TelemetryNavigation shown, TelemetrySignal signal, List<TelemetrySite> sites, Func<bool> current)
    {
        Words title = TelemetryWords.SitesOf(signal.Label);
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(sites.Select(s => s.Path), ProjectNameOf);
        Vcs.ChoicePopup popup = new(title, History.HistoryWords.SearchByName, [.. sites.Select(s => new Vcs.Choice(
            Words.Verbatim(TextCuts.To(s.Preview, 44)), Navigation.FilePlace.Of(s.Path, s.At.Line, apart), s, IsCode: true))], NavigationWords.NothingFound);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is TelemetrySite site)
            {
                IdeErrors.Observe(WorkingAsync(action, TelemetryWords.LookingForSource, () => GoToSiteAsync(action, shown, signal, site, current)));
            }
        });
        return (true, title);
    }

    /// <summary>Goes to a call, its file still as it was found in; for Capture Next Emission, the next capture set there too.</summary>
    private async Task<(bool, Words)> GoToSiteAsync(string action, TelemetryNavigation shown, TelemetrySignal signal, TelemetrySite site, Func<bool> current)
    {
        TextSnapshot? opened = Editors.Find(site.Path)?.Text.Snapshot;
        TextSnapshot? text = await BackgroundWork.Run(() => TelemetryPlaces.Unchanged(site, opened));
        if (!current())
        {
            return (false, TelemetryWords.SelectionChanged);
        }
        if (text is null || Editors.Find(site.Path)?.Text.Snapshot != opened)
        {
            return (false, TelemetryWords.SourceChanged);
        }
        TextPosition position = ServerPlaces.PositionOf(text, PositionOf(site.At));
        NavigateTo(site.Path, position);
        Words place = Navigation.FilePlace.Of(site.Path, position.Line);
        if (Editors.Active is not { } document || !PathNames.Same(document.Path, site.Path))
        {
            return (false, TelemetryWords.SourceChanged);
        }
        if (action != A.CaptureTelemetry)
        {
            return (true, place);
        }
        // The program may have ended as the calls were looked for, or one was chosen.
        return shown.CannotCapture() is { } why ? (false, why) : await CaptureNextAsync(document, position, shown.DebuggedBy(signal));
    }

    private static LspPosition PositionOf(Place at) => new(at.Line, at.Character);

    /// <summary>Has the program debugged take one snapshot as it next runs the code at a place, going on by itself: a
    /// temporary snapshot point of that session's alone, taken away with its hit or the session, and at once where its
    /// debugger says it can't stop there, which is said.</summary>
    private async Task<(bool, Words)> CaptureNextAsync(OpenDocument document, TextPosition position, DebugSession? by)
    {
        BreakpointStore points = session.Debug.Breakpoints;
        if (session.Debug.WhyNoBreakpoint(document, position.Line) is { } none)
        {
            return (false, none);
        }
        if (by is not { } debugged)
        {
            return (false, Refusals.NothingDebugged);
        }
        (int line, int? column) = StopFor(document, position);
        Words place = Navigation.FilePlace.Of(document.Path, line);
        if (points.In(document.Path).FirstOrDefault(p => p.Line == line && p.Column == column) is { } there)
        {
            return there.Session == debugged ? (true, TelemetryWords.Capturing(place)) : (false, TelemetryWords.BreakpointKept(place));
        }
        LineBreakpoint point = points.Set(document.Path, line, column: column, kind: made =>
        {
            BreakpointStore.MadeTemporary(made);
            made.Snapshot = new SnapshotPoint(Limit: 1);
            made.Session = debugged;
        });
        await debugged.BreakpointsAnswered;
        if (point.Status == BreakpointStatus.Invalid)
        {
            Words? said = point.Message;
            points.Remove(point);
            return (false, said is null ? TelemetryWords.NotCaptured(place) : Clauses.Below(TelemetryWords.NotCaptured(place), said));
        }
        return (true, TelemetryWords.Capturing(place));
    }

    /// <summary>Where a breakpoint stops as the code at a place runs: the line its statement begins on, a call written over
    /// several lines stopping there alone, or inside the lambda whose body begins after its line's code does.</summary>
    private static (int Line, int? Column) StopFor(OpenDocument document, TextPosition position)
    {
        if (document.Syntax?.Current is not { } parsed)
        {
            return (position.Line, null);
        }
        int offset = parsed.Text.GetOffset(position);
        if (LambdaBreakpoints.At(parsed, offset) is { } lambda)
        {
            return (position.Line, lambda.Body - parsed.Text.GetLineStart(position.Line));
        }
        SyntaxNode? runs = parsed.Root.FindToken(offset).Parent?.AncestorsAndSelf().FirstOrDefault(node => node is StatementSyntax and not BlockSyntax
            || node.Parent is ArrowExpressionClauseSyntax || node.Parent is AnonymousFunctionExpressionSyntax function && function.Body == node);
        return (runs is null ? position.Line : parsed.Text.GetPosition(runs.SpanStart).Line, null);
    }
}
