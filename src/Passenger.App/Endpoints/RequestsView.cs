using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Endpoints;

/// <summary>The Requests window: the live requests of the web app Run or Debug runs, newest first, each with its method,
/// path, status and time, and under it the database commands it issued with their time and rows, a command its request ran
/// again and again marked as repeated (an N+1) and a slow one as slow. Followed only while the window shows. A view of the
/// <see cref="RequestLog"/>, built as the window is first shown, listing what it heard before.</summary>
public sealed class RequestsView : DockPanel
{
    /// <summary>A command's row, under its request's.</summary>
    public sealed record CommandRow(LiveRequest Request, LiveCommand Command);

    /// <summary>A row listed: a request or a command, which its row shows anew in place as what it shows changes.</summary>
    private sealed class Row(object data) : Observable
    {
        public object Data { get; } = data;

        public void Redraw() => Raise(nameof(Data));
    }

    private readonly ListBox list;
    private readonly EmptyState placeholder;
    private readonly TextBlock following;
    private readonly RequestLog log;
    private readonly ObservableCollection<Row> rows = [];

    /// <summary>Each request listed, its row and how many of its commands are listed under it.</summary>
    private readonly Dictionary<LiveRequest, (Row Row, int Commands)> listed = [];

    public RequestsView(RequestLog log)
    {
        this.log = log;
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = rows,
        };
        ReusedRows.Use(list, View);
        ListKeys.Act(list, new ListActs { Open = Open, Source = Open });
        ListMenus.Attach(list, () => Chosen is not CommandRow ? [] :
        [
            ListMenus.Open(EndpointWords.OpenCommand, Open),
            ListMenus.Item(EndpointWords.OpenInSqlConsole, () => ActionRequested?.Invoke(this, AppActions.RequestsCommandConsole), icon: IconKeys.SqlConsole),
        ]);
        placeholder = new EmptyState(EndpointWords.NoRequestsYet);
        following = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Tight, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        following.Classes.Add(StyleClasses.Muted);
        Button clear = ToolButtons.Of(IconKeys.Clear, EndpointWords.ClearRequests, log.Clear);
        DockPanel.SetDock(clear, Dock.Left);
        Children.Add(ToolBars.Top(new DockPanel { Margin = new Thickness(Gaps.Normal, 0), Children = { clear, following } }));
        Children.Add(new Panel { Children = { list, placeholder } });
        log.Changed += (_, told) => Take(told);
        log.FollowingChanged += (_, _) => following[ShownWords.TextProperty] = log.Following;
        following[ShownWords.TextProperty] = log.Following;
        Take(new RequestChanges([], [], [], All: true));
    }

    /// <summary>The window shows, or no longer does: the app is followed only while it does.</summary>
    public event EventHandler<bool>? ShownChanged;

    /// <summary>A request to open where its route's handler is (or, for one that failed, where its exception was thrown).</summary>
    public event EventHandler<LiveRequest>? RequestOpened;

    /// <summary>A command to open its text in an editor tab.</summary>
    public event EventHandler<LiveCommand>? CommandOpened;

    /// <summary>One of the window's actions asked by its menu.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>The row chosen: a request or a <see cref="CommandRow"/>.</summary>
    public object? Chosen => (list.SelectedItem as Row)?.Data;

    /// <summary>Chooses a row, as a click would.</summary>
    public void Choose(object row) => list.SelectedItem = rows.FirstOrDefault(r => Equals(r.Data, row));

    /// <summary>Whether the window shows now.</summary>
    public bool IsShown { get; private set; }

    /// <summary>The rows listed: each request, newest first, followed by its commands.</summary>
    public IReadOnlyList<object> Rows => [.. rows.Select(row => row.Data)];

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        IsShown = true;
        ShownChanged?.Invoke(this, true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        IsShown = false;
        ShownChanged?.Invoke(this, false);
    }

    /// <summary>Opens a row as a double click does.</summary>
    public void Open(object row)
    {
        switch (row)
        {
            case LiveRequest request:
                RequestOpened?.Invoke(this, request);
                break;
            case CommandRow command:
                CommandOpened?.Invoke(this, command.Command);
                break;
        }
    }

    private void Open()
    {
        if (list.SelectedItem is Row chosen)
        {
            Open(chosen.Data);
        }
    }

    /// <summary>What a batch changed, and that alone: a request that came put in at the top with its commands, one that changed
    /// drawn again with its new commands put in under it, one that went taken out; every other row and its control kept.</summary>
    private void Take(RequestChanges told)
    {
        if (told.All)
        {
            rows.Clear();
            listed.Clear();
            foreach (LiveRequest request in Enumerable.Reverse(log.Requests))
            {
                Put(rows.Count, request);
            }
        }
        foreach (LiveRequest gone in told.Went)
        {
            if (listed.Remove(gone, out (Row Row, int Commands) was))
            {
                // The oldest are last.
                int at = rows.Count - 1;
                while (at >= 0 && rows[at] != was.Row)
                {
                    at--;
                }
                for (int i = 0; at >= 0 && i <= was.Commands; i++)
                {
                    rows.RemoveAt(at);
                }
            }
        }
        foreach (LiveRequest request in told.Came)
        {
            Put(0, request);
        }
        foreach (LiveRequest request in told.Changed)
        {
            if (!listed.TryGetValue(request, out (Row Row, int Commands) shown) || rows.IndexOf(shown.Row) is not (>= 0 and var at))
            {
                continue;
            }
            // A new command can change those before it (how often its text ran), so each is drawn again where it is shown.
            for (int i = 0; i <= shown.Commands; i++)
            {
                rows[at + i].Redraw();
            }
            for (int i = shown.Commands; i < request.Commands.Count; i++)
            {
                rows.Insert(at + 1 + i, new Row(new CommandRow(request, request.Commands[i])));
            }
            listed[request] = (shown.Row, request.Commands.Count);
        }
        placeholder.IsVisible = rows.Count == 0;
    }

    /// <summary>A request's row and its commands' put in at a place.</summary>
    private void Put(int at, LiveRequest request)
    {
        Row row = new(request);
        rows.Insert(at, row);
        for (int i = 0; i < request.Commands.Count; i++)
        {
            rows.Insert(at + 1 + i, new Row(new CommandRow(request, request.Commands[i])));
        }
        listed[request] = (row, request.Commands.Count);
    }

    /// <summary>A row for whichever request or command the list hands its container, shown anew in place as what it shows
    /// changes.</summary>
    private static Control View()
    {
        RequestLine request = new();
        CommandLine command = new();
        return new Panel { Children = { request.Line, command.Line } }.Showing<Row>(row =>
        {
            request.Line.IsVisible = row.Data is LiveRequest;
            command.Line.IsVisible = row.Data is CommandRow;
            if (row.Data is LiveRequest shown)
            {
                request.Show(shown);
            }
            else if (row.Data is CommandRow listed)
            {
                command.Show(listed.Command);
            }
        });
    }

    /// <summary>A request's line: its method, its path, its status and time, and a mark where it ran a command again and again.</summary>
    private sealed class RequestLine
    {
        private readonly Border method = EndpointsView.MethodTag(string.Empty);
        private readonly TextBlock outcome = Muted(string.Empty);
        private readonly Border repeated = Marked(Words.Verbatim("N+1"), TokenKeys.Warning);
        /// <summary>The path, which a reader hears the row by, after its method.</summary>
        private readonly TextBlock path = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        private string? methodColour = EndpointsView.MethodColour(string.Empty);
        private string? outcomeColour;

        public RequestLine()
        {
            DockPanel.SetDock(method, Dock.Left);
            DockPanel.SetDock(outcome, Dock.Right);
            DockPanel.SetDock(repeated, Dock.Right);
            Line = new DockPanel { Height = ListRow.Height, Margin = new Thickness(Gaps.Normal, 0, Gaps.Tight, 0), Children = { method, outcome, repeated, path } };
        }

        public DockPanel Line { get; }

        public void Show(LiveRequest request)
        {
            TextBlock verb = Tags.WordsOf(method);
            verb.Text = request.Method;
            verb.Resource(TextBlock.ForegroundProperty, ref methodColour, EndpointsView.MethodColour(request.Method));
            // With a space of its own, so two part it from the time.
            Words answered = Words.Verbatim($"{(request.Status is { } status ? status.ToString(CultureInfo.InvariantCulture) : "…")} ");
            ShownWords.Set(outcome, TextBlock.TextProperty, Clauses.Apart(answered, request.Milliseconds is { } ms ? EndpointWords.Milliseconds(Numbers.Words(ms, 0)) : Words.Verbatim("…")));
            outcome.Resource(TextBlock.ForegroundProperty, ref outcomeColour, request.Error is not null || request.Status >= 500 ? TokenKeys.Error : null);
            repeated.IsVisible = request.HasRepeats;
            path.Text = request.Path + request.Query;
            ShownWords.Set(Line, ToolTip.TipProperty, EndpointWords.RequestFrom(request.Route is { } route ? EndpointWords.RouteTip(Words.Code(RouteRequests.Title(route)), Words.Code(route.Handler))
                : Words.Code($"{request.Method} {request.Path}{request.Query}"), Words.Verbatim(request.From)));
        }
    }

    /// <summary>A command's line under its request's: its text, its rows or reads and time, and marks where it was slow or
    /// ran again and again.</summary>
    private sealed class CommandLine
    {
        private readonly TextBlock outcome = Muted(string.Empty);
        private readonly Border slow = Marked(EndpointWords.Slow, TokenKeys.Error);
        private readonly Border repeated = Marked(Words.Verbatim(string.Empty), TokenKeys.Warning);
        private readonly TextBlock text = new TextBlock
        {
            Classes = { StyleClasses.Code },
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        public CommandLine()
        {
            DockPanel.SetDock(outcome, Dock.Right);
            DockPanel.SetDock(slow, Dock.Right);
            DockPanel.SetDock(repeated, Dock.Right);
            Line = new DockPanel { Height = ListRow.Height, Margin = new Thickness(Gaps.Indent + Gaps.Small + Gaps.Normal, 0, Gaps.Tight, 0), Children = { outcome, slow, repeated, text } };
        }

        public DockPanel Line { get; }

        public void Show(LiveCommand command)
        {
            Words time = Numbers.Words(command.Milliseconds, 1);
            ShownWords.Set(outcome, TextBlock.TextProperty, command.Error is { } error ? Words.Verbatim(error)
                : command.Rows is { } count and >= 0 ? EndpointWords.RowsChanged(count, time)
                : command.Reads is { } reads ? EndpointWords.Reads(reads, time) : EndpointWords.Milliseconds(time));
            slow.IsVisible = command.Slow;
            repeated.IsVisible = command.Repeated;
            ((TextBlock)repeated.Child!).Text = command.Repeated ? string.Create(CultureInfo.InvariantCulture, $"×{command.Runs}") : string.Empty;
            text.Text = Database.SqlConsole.Line(command.Text);
            ShownWords.Set(Line, ToolTip.TipProperty, Words.Code(command.Parameters is { Length: > 0 } parameters ? command.Text + "\n" + parameters : command.Text));
        }
    }

    private static TextBlock Muted(string words)
    {
        TextBlock text = new() { Classes = { StyleClasses.Caption }, Text = words, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        text.Classes.Add(StyleClasses.Muted);
        return text;
    }

    private static Border Marked(Words words, string colour)
    {
        Border tag = Tags.Said(words, colour);
        tag.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        return tag;
    }
}
