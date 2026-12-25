using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.App.Workspace;
using Passenger.Dap;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.Debugging;

/// <summary>Step back debugging's calls: the Timeline lists one method's recorded calls, the member the caret is in or a
/// moment's, counts the run along its overview and plots one numeric column of the calls along it, each read at the stop
/// shown as the pane asks, a read landing after the stop moved on let go.</summary>
public sealed partial class DebugController
{
    /// <summary>The file shown and where its caret is, as the window has them; null with no file shown.</summary>
    public Func<(OpenDocument File, int Caret)?>? CaretAt { get; set; }

    /// <summary>A file as the C# language server has it, as the window finds it; null for one it has not.</summary>
    public Func<OpenDocument, LspDocument?> ServedBy { get; set; } = _ => null;

    /// <summary>The members of a file of no C# syntax of its own (a Razor component's, Visual Basic's) as its language server
    /// outlined a text of it, none while they are asked for.</summary>
    private (OpenDocument File, TextSnapshot Text, IReadOnlyList<DocumentSymbol> Outline)? served;

    /// <summary>The member the caret is in, with its file; null where it is in none, or while the language server is asked
    /// for the file's, which has the calls follow the caret once it answers.</summary>
    private (string Path, CalledMember Member)? MemberAtCaret()
    {
        if (CaretAt?.Invoke() is not ({ } file, int caret))
        {
            return null;
        }
        if (file.Syntax is { } syntax)
        {
            return CalledMembers.At(syntax.Current, caret) is { } written ? (file.Path, written) : null;
        }
        TextSnapshot text = file.Text.Snapshot;
        if (served is not { } known || known.File != file || known.Text != text)
        {
            if (!file.Language.HoldsBreakpoints || ServedBy(file) is not { } lsp)
            {
                return null;
            }
            served = (file, text, []);
            IdeErrors.Observe(ServeMembersAsync(file, text, lsp));
            return null;
        }
        return CalledMembers.Served(known.Outline, text, caret, file.Language == Languages.Language.Razor) is { } member ? (file.Path, member) : null;
    }

    /// <summary>A file's members as its language server outlines them, the calls then following the caret where the file still
    /// has the text asked of.</summary>
    private async Task ServeMembersAsync(OpenDocument file, TextSnapshot text, LspDocument lsp)
    {
        // Held until it is known, so a picture or a test taken at a stop shows the calls.
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            IReadOnlyList<DocumentSymbol> outline = await lsp.OutlineAsync();
            if (!disposed && served is { } asked && asked.File == file && asked.Text == text)
            {
                served = (file, text, outline);
                FollowCaret();
            }
        }
        catch (LanguageServerFailed)
        {
            // The calls stay as they are; the next edit or stop asks again.
            served = null;
        }
    }

    /// <summary>The member at a line (from zero) of a file: read from its C#, or as its language server outlines a file open.</summary>
    private async Task<CalledMember?> MemberAtAsync(string path, int line)
    {
        if (await LambdaBreakpoints.ParsedAsync(editors, path) is { } parsed)
        {
            return line < 0 || line >= parsed.Text.LineCount ? null : CalledMembers.At(parsed, parsed.Text.GetLineStart(line));
        }
        if (editors.Documents.FirstOrDefault(open => PathNames.Same(open.Path, path)) is not { } file || ServedBy(file) is not { } lsp)
        {
            return null;
        }
        TextSnapshot text = file.Text.Snapshot;
        if (line < 0 || line >= text.LineCount)
        {
            return null;
        }
        LineSpan span = text.GetLine(line);
        int code = span.Start + span.Length - text.GetLineText(line).TrimStart().Length;
        return CalledMembers.Served(await lsp.OutlineAsync(), text, code, file.Language == Languages.Language.Razor);
    }

    /// <summary>The newest page of the recorded calls of the member at a line (from zero) of a file, as This Method reads the
    /// caret's, with the member's name; null where no member is there.</summary>
    public async Task<(string Name, CallsResponse Read)?> CallsAtAsync(DebugSession session, string path, int line)
    {
        UiThread.Check();
        if (session.Engine != DebugEngine.Managed)
        {
            throw new RefusedException(Refusals.RecordsDotnet);
        }
        if (await MemberAtAsync(path, line) is not { } member)
        {
            return null;
        }
        return (member.Name, await session.CallsAsync(session.StoppedThread, new CallsArguments(MemberCalls(path, member), Count: DebugModel.CallsReadAtOnce)));
    }

    /// <summary>What a member's calls are asked by: its file, its lines and those apart in it as the build has them (from one).</summary>
    private CallsOf MemberCalls(string path, CalledMember member) => new(path, Built(path, member.Line) + 1, Built(path, member.EndLine) + 1)
    {
        Apart = [.. member.Apart.Select(span => new DapSpan(Built(path, span.Line) + 1, span.Column + 1, Built(path, span.EndLine) + 1, span.EndColumn + 1))],
    };

    /// <summary>Whether a session's stop has a recording whose calls the Timeline reads.</summary>
    private static bool ReadsCalls(DebugSession? session) => session is { State: DebugState.Paused, Engine: DebugEngine.Managed, HasRecorded: true };

    /// <summary>The Timeline's calls follow the member the caret moved into, read anew; a caret in none, or in the method
    /// they are of already, leaves them.</summary>
    public void FollowCaret()
    {
        UiThread.Check();
        if (Session is not { } session || !ReadsCalls(session) || MemberAtCaret() is not ({ } path, { } member))
        {
            return;
        }
        CallsOf of = MemberCalls(path, member);
        if (view.Subject?.Of == of || view.CallsRead?.Method?.Place is { } place && of.Holds(place) && view.Subject?.Of.Moment is null)
        {
            return;
        }
        view.ShowSubject(new CallsSubject(of, member.Name));
        ReadCalls(session);
    }

    /// <summary>At a stop of a recording: its method's calls read from the caret, the overview and the plot read anew.</summary>
    private void FollowCalls(DebugSession? session)
    {
        if (!ReadsCalls(session))
        {
            return;
        }
        if (view.Subject is null && MemberAtCaret() is ({ } path, { } member))
        {
            view.ShowSubject(new CallsSubject(MemberCalls(path, member), member.Name));
        }
        ReadCalls(session!);
    }

    /// <summary>Reads what the Timeline's calls show: a page of them round the moment shown (the newest at the live stop), the
    /// overview and the plotted column.</summary>
    private void ReadCalls(DebugSession session)
    {
        if (view.Subject is { } subject)
        {
            IdeErrors.Observe(ReadCallsAsync(session, new CallsArguments(subject.Of, Count: DebugModel.CallsReadAtOnce, Around: view.MomentShown?.Index)));
            if (view.Plotted is int column)
            {
                IdeErrors.Observe(ReadTrendAsync(session, subject, column));
            }
        }
        IdeErrors.Observe(ReadBinsAsync(session));
    }

    /// <summary>A page of the method's calls as the pane asks it, shown while the stop and the method stay, held as the
    /// window's work until it is shown or let go.</summary>
    private async Task ReadCallsAsync(DebugSession session, CallsArguments asked)
    {
        UiThread.Check();
        using IDisposable held = BackgroundWork.Scope();
        int stop = session.Stops;
        CallsSubject? subject = view.Subject;
        CallsResponse read;
        try
        {
            read = await session.CallsAsync(session.StoppedThread, asked);
        }
        catch (DapException refused)
        {
            Message?.Invoke(this, refused.Why);
            return;
        }
        if (Still(session, stop) && view.Subject == subject)
        {
            view.ShowCalls(read);
        }
    }

    /// <summary>The run counted for the overview, the moment shown marked, shown while the stop stays, held as the window's
    /// work until it is shown or let go.</summary>
    private async Task ReadBinsAsync(DebugSession session)
    {
        UiThread.Check();
        using IDisposable held = BackgroundWork.Scope();
        int stop = session.Stops;
        CallsSubject? subject = view.TimelineShows == TimelineShows.Calls ? view.Subject : null;
        int? marked = view.MomentShown?.Index;
        TimelineBinsResponse read;
        try
        {
            read = await session.TimelineBinsAsync(session.StoppedThread, new TimelineBinsArguments(view.Bins, subject?.Of, Marked: marked));
        }
        catch (DapException refused)
        {
            Message?.Invoke(this, refused.Why);
            return;
        }
        if (Still(session, stop) && view.MomentShown?.Index == marked)
        {
            view.ShowBins(read);
        }
    }

    /// <summary>The plotted column along the run, shown while the stop, the method and the column stay, held as the window's
    /// work until it is shown or let go.</summary>
    private async Task ReadTrendAsync(DebugSession session, CallsSubject subject, int column)
    {
        UiThread.Check();
        using IDisposable held = BackgroundWork.Scope();
        int stop = session.Stops;
        TrendResponse read;
        try
        {
            read = await session.TrendAsync(session.StoppedThread, new TrendArguments(subject.Of, column, view.Bins));
        }
        catch (DapException refused)
        {
            Message?.Invoke(this, refused.Why);
            return;
        }
        if (Still(session, stop) && view.Subject == subject && view.Plotted == column)
        {
            view.ShowTrend(read);
        }
    }

    /// <summary>Whether a read made at a session's stop is still of the stop the window shows.</summary>
    private bool Still(DebugSession session, int stop) => session == Session && session.Stops == stop && session.State == DebugState.Paused;

    /// <summary>The pane asked for calls it has not read.</summary>
    private void OnCallsWanted(object? sender, CallsArguments asked)
    {
        if (Session is { } session && ReadsCalls(session) && view.Subject is { } subject)
        {
            IdeErrors.Observe(ReadCallsAsync(session, asked with { Of = subject.Of }));
        }
    }

    /// <summary>The overview's width changed: the run counted again in as many stretches as it now has room for.</summary>
    private void OnBinsWanted(object? sender, int bins)
    {
        if (Session is { } session && ReadsCalls(session))
        {
            IdeErrors.Observe(ReadBinsAsync(session));
            if (view.Subject is { } subject && view.Plotted is int column)
            {
                IdeErrors.Observe(ReadTrendAsync(session, subject, column));
            }
        }
    }

    /// <summary>A column plotted along the run, or none.</summary>
    private void OnPlotWanted(object? sender, int? column)
    {
        view.ShowPlotted(column);
        if (Session is { } session && ReadsCalls(session) && view.Subject is { } subject && column is int plotted)
        {
            IdeErrors.Observe(ReadTrendAsync(session, subject, plotted));
        }
    }

    /// <summary>The Timeline lists its method's calls or every moment, the overview counting the calls it lists.</summary>
    private void OnTimelineShowsWanted(object? sender, TimelineShows shows)
    {
        view.ShowTimelineOf(shows);
        if (Session is { } session && ReadsCalls(session))
        {
            if (shows == TimelineShows.Calls && view.Subject is null)
            {
                FollowCalls(session);
                return;
            }
            IdeErrors.Observe(ReadBinsAsync(session));
            if (shows == TimelineShows.Calls && view.CallsRead is null)
            {
                ReadCalls(session);
            }
        }
    }

    /// <summary>A moment's method made the one whose calls the Timeline lists, and listed.</summary>
    private void OnMethodOfMomentWanted(object? sender, DapMoment moment)
    {
        view.ShowSubject(new CallsSubject(new CallsOf(Moment: moment.Index), RecordedCalls.NameOf(moment.Place.Name)));
        view.ShowTimelineOf(TimelineShows.Calls);
        if (Session is { } session && ReadsCalls(session))
        {
            ReadCalls(session);
        }
    }

    /// <summary>The overview's mark follows the moment shown, the run counted again with it marked.</summary>
    private void MarkShown()
    {
        if (Session is { } session && ReadsCalls(session))
        {
            IdeErrors.Observe(ReadBinsAsync(session));
        }
    }
}
