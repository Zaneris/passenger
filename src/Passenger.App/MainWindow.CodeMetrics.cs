using Passenger.App.Docking;
using Passenger.App.Explorer;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App;

public partial class MainWindow
{
    private CancellationTokenSource? codeMetricsRequest;

    /// <summary>The Code Metrics tab of the Code Quality window, built as it is first shown or asked for.</summary>
    public Avalonia.Controls.Control CodeMetricsWindow => CodeMetrics;

    private CodeMetricsView CodeMetrics => (CodeMetricsView)CodeQuality.PageOf(CodeQualityTab.Metrics);

    private void AddCodeMetrics()
    {
        actions!.Add(new IdeAction(AppActions.ShowCodeMetrics, ToolWindowTitles.CodeMetrics, ActionGroups.ToolWindows, context =>
        {
            ShowCodeQuality(CodeQualityTab.Metrics);
            if (!context.ByAgent)
            {
                Dock.Activate(ToolWindowIds.CodeQuality);
            }
        }) { FromTerminal = true });
        actions.Add(new IdeAction(AppActions.CalculateCodeMetrics, ActionTitles.CalculateCodeMetrics, ActionGroups.Code,
            context => IdeErrors.Observe(CalculateCodeMetricsAsync(context.ExplorerRow)))
        {
            Menus = [new MenuPlace("Code", 5, 2)],
            WhyNot = _ => session.CSharp is null ? session.WhyNoCSharp : null,
            Words = ["source lines", "line count", "maintainability", "cyclomatic complexity"],
        });
        Closed += (_, _) => codeMetricsRequest?.Cancel();
    }

    private CodeMetricsView MakeCodeMetrics()
    {
        CodeMetricsView view = new(source => NavigateTo(source.Path, new LspPosition(source.At.Line, source.At.Character)));
        view.ActionRequested += (_, action) => Request(action);
        return view;
    }

    private void ResetCodeMetrics()
    {
        codeMetricsRequest?.Cancel();
        if (codeQuality?.Made(CodeQualityTab.Metrics) is CodeMetricsView view)
        {
            view.Clear();
        }
    }

    private async Task CalculateCodeMetricsAsync(ExplorerNode? row)
    {
        using Working? working = work.Begin(AppActions.CalculateCodeMetrics, WindowWords.WaitingToLoadSolution);
        if (working is null)
        {
            return;
        }

        using IDisposable tracked = BackgroundWork.Scope();
        ProjectSession current = session;
        string? project = row is { Kind: NodeKind.Project, IsShared: false } ? row.Path : null;
        string scope = project is null ? current.Solution?.Name ?? Path.GetFileName(current.Folder) ?? CodeMetricsWords.Solution.Shown : row!.Name;
        string[] projects = project is not null ? [project]
            : current.Workspace?.Projects.Select(model => model.Path).Distinct(PathNames.Comparer).ToArray() ?? [];
        string[] unloaded = [.. projects.Where(current.Unloaded.Contains)];
        string[] loaded = [.. projects.Where(path => !current.Unloaded.Contains(path))];

        using CancellationTokenSource request = CancellationTokenSource.CreateLinkedTokenSource(working.Stopping);
        codeMetricsRequest = request;
        ShowCodeQuality(CodeQualityTab.Metrics);
        CodeMetricsView view = CodeMetrics;
        view.Say(WindowWords.WaitingToLoadSolution);
        try
        {
            if (current.CSharp is not { } csharp || !await ReadyAsync(csharp, request.Token))
            {
                request.Token.ThrowIfCancellationRequested();
                Finish(false, current.CSharp?.Unready(ToolWindowTitles.CodeMetrics) ?? current.WhyNoCSharp, inView: true);
                return;
            }

            Words calculating = CodeMetricsWords.Calculating(scope);
            working.Say(calculating);
            view.Say(calculating);
            CodeMetricsReport report = await csharp.CodeMetricsAsync(loaded, request.Token);
            request.Token.ThrowIfCancellationRequested();

            working.Say(CodeMetricsWords.Presenting);
            (bool succeeded, Words said) = view.Show(scope, project is null, report, unloaded);
            Finish(succeeded, said);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            if (working.IsStopped && session == current)
            {
                Finish(false, CodeMetricsWords.Stopped, inView: true);
            }
            else
            {
                working.Tell(false, CodeMetricsWords.WorkspaceChanged);
            }
        }
        catch (Exception failure) when (failure is LanguageServerFailed or RefusedException)
        {
            if (!request.IsCancellationRequested)
            {
                Finish(false, failure is LanguageServerFailed failed
                    ? SharedWords.Failed(ActionTitles.CalculateCodeMetrics, failed.Why)
                    : RefusedException.Of(failure), inView: true);
            }
        }
        finally
        {
            codeMetricsRequest = null;
        }

        void Finish(bool succeeded, Words said, bool inView = false)
        {
            if (inView)
            {
                view.Say(said);
            }
            if (succeeded || working.IsStopped)
            {
                Say(said);
            }
            else
            {
                Refuse(said);
            }
            working.Tell(succeeded, said);
        }
    }
}
