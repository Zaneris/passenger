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

    private void AddCodeMetrics()
    {
        Dock.Add(new ToolWindow(ToolWindowIds.CodeMetrics, ToolWindowTitles.CodeMetrics, IconKeys.DocumentText,
            () => new CodeMetricsView(), ToolAnchor.BottomLeft)
        {
            Serves = ToolWindowServes.EveryFolder,
            Action = AppActions.ShowCodeMetrics,
        });
        actions!.Add(new IdeAction(AppActions.CalculateCodeMetrics, ActionTitles.CalculateCodeMetrics, ActionGroups.Code,
            context => IdeErrors.Observe(CalculateCodeMetricsAsync(context.ExplorerRow)))
        {
            Menus = [new MenuPlace("Code", 3, 2)],
            WhyNot = _ => session.CSharp is null ? session.WhyNoCSharp : null,
            Words = ["source lines", "line count", "maintainability", "cyclomatic complexity"],
        });
        Closed += (_, _) => codeMetricsRequest?.Cancel();
    }

    private void ResetCodeMetrics()
    {
        codeMetricsRequest?.Cancel();
        if (Dock[ToolWindowIds.CodeMetrics] is { IsBuilt: true, Content: CodeMetricsView view })
        {
            view.Clear();
        }
    }

    private async Task CalculateCodeMetricsAsync(ExplorerNode? row)
    {
        ProjectSession current = session;
        string? project = row is { Kind: NodeKind.Project, IsShared: false } ? row.Path : null;
        string scope = project is null ? current.Solution?.Name ?? Path.GetFileName(current.Folder) ?? CodeMetricsWords.Solution.Shown : row!.Name;
        string[] projects = project is not null ? [project]
            : current.Workspace?.Projects.Select(model => model.Path).Distinct(PathNames.Comparer).ToArray() ?? [];
        string[] unloaded = [.. projects.Where(current.Unloaded.Contains)];
        string[] loaded = [.. projects.Where(path => !current.Unloaded.Contains(path))];

        codeMetricsRequest?.Cancel();
        using CancellationTokenSource request = new();
        codeMetricsRequest = request;
        ShowToolWindow(ToolWindowIds.CodeMetrics);
        CodeMetricsView view = (CodeMetricsView)Dock[ToolWindowIds.CodeMetrics].Content;
        view.Say(CodeMetricsWords.Calculating(scope));
        try
        {
            if (current.CSharp is not { } csharp || !await ReadyAsync(csharp, request.Token))
            {
                request.Token.ThrowIfCancellationRequested();
                view.Say(current.CSharp?.Unready("Code Metrics") ?? current.WhyNoCSharp);
                return;
            }
            CodeMetricsReport report = await BackgroundWork.Run(() => csharp.CodeMetricsAsync(loaded, request.Token), request.Token);
            request.Token.ThrowIfCancellationRequested();
            view.Show(scope, project is null, report, unloaded);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            // The workspace changed or another calculation took its place.
        }
        catch (Exception failure) when (failure is LanguageServerFailed or RefusedException)
        {
            if (!request.IsCancellationRequested)
            {
                view.Say(failure is LanguageServerFailed failed
                    ? SharedWords.Failed(ActionTitles.CalculateCodeMetrics, failed.Why).Shown
                    : RefusedException.Of(failure).Shown);
            }
        }
        finally
        {
            if (codeMetricsRequest == request)
            {
                codeMetricsRequest = null;
            }
        }
    }
}
