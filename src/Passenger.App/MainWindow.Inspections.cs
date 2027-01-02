using Passenger.App.CSharp;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Choice = Passenger.App.Vcs.Choice;
using ChoicePopup = Passenger.App.Vcs.ChoicePopup;

namespace Passenger.App;

/// <summary>Run Inspection by Name: one rule of the solution's analyzers, chosen from every rule they report by its title or
/// id, run over every C# project whatever severity it is set to, the places it reports listed in Problems' Inspection tab
/// under what it ran.</summary>
public partial class MainWindow
{
    private void AddInspections() =>
        Add(AppActions.RunInspectionByName, ActionTitles.RunInspectionByName, ActionGroups.Code, _ => IdeErrors.Observe(ShowInspectionsAsync()),
            _ => session.CSharp is null ? session.WhyNoCSharp : null, ("Code", 4, 2), words: ["Analyzer Rule", "Diagnostic", "Run Rule"]);

    /// <summary>Every rule the solution's analyzers report, in a popup narrowed as words of its title or id are typed; the one
    /// chosen runs over the solution. The C# server's load is waited for, its work held and stoppable meanwhile; null where it
    /// cannot list them, refused saying why.</summary>
    public async Task<ChoicePopup?> ShowInspectionsAsync()
    {
        Words title = TitleOf(AppActions.RunInspectionByName);
        ProjectSession current = session;
        // Held, so what comes next in the window finds the rules offered.
        using IDisposable held = BackgroundWork.Scope();
        InspectionsFound found;
        using (Working? reading = actions!.Work.Begin(AppActions.RunInspectionByName, WindowWords.WaitingToLoadSolution))
        {
            if (reading is null)
            {
                status.Text = actions.Work.Busy(AppActions.RunInspectionByName);
                return null;
            }
            try
            {
                if (current.CSharp is not { } csharp || !await ReadyAsync(csharp, reading.Stopping) || csharp.Session is not { } server)
                {
                    Words why = current.WhyCSharpCannot(title);
                    Refuse(why);
                    reading.Tell(false, why);
                    return null;
                }
                reading.Say(WindowWords.ReadingRules);
                found = await server.ExtensionAsync<InspectionsFound>(Handlers.Inspections, new InspectionsAsked(), reading.Stopping);
            }
            catch (OperationCanceledException) when (reading.IsStopped)
            {
                Say(WindowWords.InspectionStopped);
                return null;
            }
            catch (LanguageServerFailed failed)
            {
                Refuse(SharedWords.Failed(title, failed.Why));
                reading.Tell(false, SharedWords.Failed(title, failed.Why));
                return null;
            }
            if (session != current)
            {
                return null;
            }
        }
        ChoicePopup popup = new(title, WindowWords.SearchRules, [.. found.Rules.Select(r => new Choice(r.Title, $"{r.Id} · {r.Category}", r))], Refusals.NoInspections);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is EditorConfigDiagnostic rule)
            {
                IdeErrors.Observe(RunInspectionAsync(rule));
            }
        });
        return popup;
    }

    /// <summary>One rule run over the solution, the places it reports listed in Problems' Inspection tab, which shows, and what
    /// the run came to said; Stop ends it.</summary>
    public async Task RunInspectionAsync(EditorConfigDiagnostic rule)
    {
        // Held, so what comes next in the window finds the rule's places listed.
        using IDisposable held = BackgroundWork.Scope();
        using Working? running = actions!.Work.Begin(AppActions.RunInspectionByName, CSharp.AssistWords.RunningRuleOver(rule.Id));
        if (running is null)
        {
            status.Text = actions.Work.Busy(AppActions.RunInspectionByName);
            return;
        }
        if (session.CSharp?.Session is not { } server)
        {
            Words why = session.WhyCSharpCannot(TitleOf(AppActions.RunInspectionByName));
            Refuse(why);
            running.Tell(false, why);
            return;
        }
        ProjectSession current = session;
        InspectionFound found;
        try
        {
            found = await server.ExtensionAsync<InspectionFound>(Handlers.RunInspection, new InspectionAsked(rule.Id), running.Stopping);
        }
        catch (OperationCanceledException) when (running.IsStopped)
        {
            Say(WindowWords.InspectionStopped);
            return;
        }
        catch (LanguageServerFailed failed)
        {
            Refuse(Refusals.InspectionNotRun(rule.Id, failed.Why));
            running.Tell(false, Refusals.InspectionNotRun(rule.Id, failed.Why));
            return;
        }
        if (session != current)
        {
            return;
        }
        Func<string, TextSnapshot?> texts = ServerPlaces.Texts(Editors);
        Problem[] problems = [.. found.Places.Select(p => new Problem(SeverityOf(p.Severity), p.Message, rule.Id, p.Path,
            ServerPlaces.PositionOf(texts(p.Path), new LspPosition(p.At.Line, p.At.Character)), p.Project))];
        int files = problems.Select(p => p.Path).Distinct(PathNames.Comparer).Count();
        Words said = problems.Length == 0
            ? WindowWords.InspectionFoundNone(rule.Id, rule.Title, found.Projects)
            : WindowWords.InspectionFound(rule.Id, rule.Title, problems.Length, files);
        if (found.Threw is [var first, ..])
        {
            said = WindowWords.InspectionThrew(said, Plural.Listed(Words.Names(found.Threw.Select(t => t.Project))), Words.Verbatim(first.Why));
        }
        Bottom.Problems.ShowInspection(said, problems);
        ShowToolWindow(ToolWindowIds.Problems);
        Say(said);
        running.Tell(found.Threw.Count == 0, said);
    }

    /// <summary>A rule's severity, as .editorconfig writes it, as Problems lists it: a suggestion, or a rule turned off, a message.</summary>
    private static ProblemSeverity SeverityOf(string severity) => severity switch
    {
        "error" => ProblemSeverity.Error,
        "warning" => ProblemSeverity.Warning,
        _ => ProblemSeverity.Message,
    };
}
