using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Database;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.Debugging;

internal sealed class VariableTableWindow : IdeWindow
{
    private readonly Func<int, CancellationToken, Task<VariableTableResponse>> read;
    private readonly CellGrid grid = new() { Name = "DebugVariableTable" };
    private readonly TextBlock status = MutedText.Wrapped(string.Empty);
    private readonly Button previous = ToolButtons.Give(new Button(), IconKeys.ArrowUp, DatabaseWords.PreviousPage, keys: true);
    private readonly Button next = ToolButtons.Give(new Button(), IconKeys.ArrowDown, DatabaseWords.NextPage, keys: true);
    private readonly CancellationTokenSource closing = new();
    private int start;
    private int count;

    public VariableTableWindow(string name, Func<int, CancellationToken, Task<VariableTableResponse>> read)
    {
        this.read = read;
        this[ShownWords.TitleProperty] = DebuggingWords.VariableTableTitle(Words.Verbatim(name));
        Width = DialogWidths.Wide;
        Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        previous.Name = "PreviousDebugRows";
        next.Name = "NextDebugRows";
        previous.Click += (_, _) => IdeErrors.Observe(LoadAsync(Math.Max(0, start - VariableTableArguments.PageSize)));
        next.Click += (_, _) => IdeErrors.Observe(LoadAsync(start + VariableTableArguments.PageSize));
        status.VerticalAlignment = VerticalAlignment.Center;
        ToolFlow tools = new() { Margin = new Thickness(Gaps.Small, 0), Spacing = Gaps.Small };
        tools.Children.AddRange([previous, next, status]);
        Content = new DockPanel { Children = { ToolBars.Top(tools), grid } };
        Opened += (_, _) => IdeErrors.Observe(LoadAsync(0));
        Closed += (_, _) =>
        {
            closing.Cancel();
            closing.Dispose();
        };
    }

    private async Task LoadAsync(int wanted)
    {
        CancellationToken cancellation = closing.Token;
        ToolButtons.Grey(previous, Refusals.AskingDebugger);
        ToolButtons.Grey(next, Refusals.AskingDebugger);
        ShownWords.Set(status, TextBlock.TextProperty, DatabaseWords.LoadingTable);
        try
        {
            VariableTableResponse page = await read(wanted, cancellation);
            cancellation.ThrowIfCancellationRequested();
            start = wanted;
            count = page.Count;
            string[] columns = [.. page.Columns.Select(name => name.Length == 0 ? DebuggingWords.VariableTableValue.Shown : name)];
            grid.Table = new TextRows(columns, page.Rows, start);
            grid.Choose((0, 0), (0, 0));
            ShownWords.Set(status, TextBlock.TextProperty, page.Rows.Count == 0 ? DebuggingWords.VariableTableEmpty
                : DebuggingWords.VariableTableRows(Words.Verbatim(Numbers.Said(start + 1)),
                    Words.Verbatim(Numbers.Said(start + page.Rows.Count)), Words.Verbatim(Numbers.Said(count))));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        catch (DapException error)
        {
            if (!cancellation.IsCancellationRequested)
            {
                ShownWords.Set(status, TextBlock.TextProperty, error.Why);
            }
        }
        if (!cancellation.IsCancellationRequested)
        {
            ToolButtons.Grey(previous, start > 0 ? null : Refusals.NoPreviousPage);
            ToolButtons.Grey(next, count - start > VariableTableArguments.PageSize ? null : Refusals.NoNextPage);
        }
    }
}
