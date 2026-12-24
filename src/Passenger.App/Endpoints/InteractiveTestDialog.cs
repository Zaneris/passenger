using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Endpoints;

/// <summary>Interactive Test: a request of an .http file opened to change before it goes (method, URL, headers, body),
/// the criteria its answer is held to, and how it is sent (timeout, redirects, untrusted certificates). Send sends it on
/// a client of its own, as many times as asked, each answer shown beside it, the last in the Endpoints window too. What was
/// changed of the request is kept in its file as the dialog closes (<see cref="Change"/>),
/// which stays open once where it can't be (<see cref="WhyNotKept"/>).</summary>
public sealed class InteractiveTestDialog : IdeWindow
{
    private readonly EndpointRequest request;
    private readonly EndpointsView endpoints;
    private readonly TextBlock problem = new WrappingWords { MaxWidth = 520 };
    private static readonly Words[] TabNames = [EndpointWords.Params, EndpointWords.Headers, EndpointWords.Body, EndpointWords.Expected];

    /// <summary>Criteria as Expected takes them, shown while it is empty: written as the .http file writes them, in every language.</summary>
    [VerbatimWords("criteria as an .http file writes them, the same in every language")]
    private const string CriteriaExamples = "status 2xx\ntime < 500\nheader Content-Type contains json\njson $.id exists";
    private readonly ToolWindows.ToolTabs.Strip<int> tabs = new();
    private readonly Control[] pages;

    /// <summary>The request opened, sent through the Endpoints window in the variables of the environment chosen
    /// there.</summary>
    public InteractiveTestDialog(EndpointRequest request, EndpointsView endpoints)
    {
        this.request = request;
        this.endpoints = endpoints;
        string? environment = endpoints.Environment;
        this[ShownWords.TitleProperty] = EndpointWords.InteractiveTitle(request.Title);
        Width = DialogWidths.Workspace;
        Height = 640;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // A method of the request's own beyond those offered is offered too, so it goes as written.
        Method = new ComboBox { ItemsSource = HttpFile.Methods.Contains(request.Method) ? HttpFile.Methods : [.. HttpFile.Methods, request.Method], SelectedItem = request.Method, Width = 110 };
        Url = Mono(request.Url, multiline: false);
        Params = new KeyValueGrid(EndpointWords.Key, EndpointWords.Value);
        Params.Set(SplitQuery(request.Url).Pairs.Select(p => (true, p.Key, p.Value)));
        Headers = new KeyValueGrid(EndpointWords.Header, EndpointWords.Value);
        Headers.Set(request.Headers.Select(h => (true, h.Key, h.Value)));
        Body = Mono(request.Body, multiline: true);
        Body[ShownWords.PlaceholderTextProperty] = EndpointWords.BodyPlaceholder;
        Criteria = Mono(string.Join("\n", request.Expectations.Select(e => e.ToString())), multiline: true);
        Criteria.PlaceholderText = CriteriaExamples;
        Timeout = NumberBoxes.Counting(new NumericUpDown { Minimum = 1, Maximum = 600, Value = 30, Increment = 5, Width = 120 });
        FollowRedirects = new CheckBox { [ShownWords.ContentProperty] = EndpointWords.FollowRedirects, IsChecked = true };
        AcceptAnyCertificate = new CheckBox { [ShownWords.ContentProperty] = EndpointWords.AcceptAnyCertificate, [ShownWords.TipProperty] = EndpointWords.AcceptAnyTip };

        // The URL's query and the Params table are one: typing in either rewrites the other.
        TypedText.Hear(Url, FollowUrl);
        Params.Changed += (_, _) => FollowParams();
        Params.Changed += (_, _) => Count();
        Headers.Changed += (_, _) => Count();
        TypedText.Hear(Criteria, Count);

        foreach ((Control field, Words name) in ((Control, Words)[])[(Method, EndpointWords.MethodName), (Url, EndpointWords.AddressName), (Body, TabNames[2]), (Criteria, TabNames[3])])
        {
            ShownWords.SetName(field, name);
        }
        DockPanel urlRow = new() { Children = { Method, Url } };
        DockPanel.SetDock(Method, Dock.Left);
        Method.Margin = new Thickness(0, 0, Gaps.Normal, 0);

        pages =
        [
            Page(Params, EndpointWords.ParamsNote),
            Page(Headers, null),
            Page(Body, null),
            Page(Criteria, EndpointWords.CriteriaNote),
        ];
        for (int i = 0; i < TabNames.Length; i++)
        {
            tabs.Add(i, TabNames[i]);
        }
        tabs.Chosen += (_, page) => ShowPage(page);
        Panel pageArea = new();
        pageArea.Children.AddRange(pages);

        Grid fields = new() { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"), RowSpacing = Gaps.Small };
        Add(fields, urlRow, 0);
        Add(fields, Caption(environment is null ? EndpointWords.FileValues : EndpointWords.EnvironmentValues(environment)), 1);
        Add(fields, tabs, 2);
        Add(fields, pageArea, 3);
        TextBlock timeoutLabel = new() { [ShownWords.TextProperty] = EndpointWords.Timeout, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetLabeledBy(Timeout, timeoutLabel);
        // Wrapped, so a narrow request pane puts the check boxes under the timeout rather than past the divider.
        WrapPanel options = new()
        {
            Orientation = Orientation.Horizontal,
            ItemSpacing = Gaps.Group,
            LineSpacing = Gaps.Small,
            Margin = new Thickness(0, Gaps.Tight, 0, 0),
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { timeoutLabel, Timeout } },
                FollowRedirects,
                AcceptAnyCertificate,
            },
        };
        Add(fields, options, 4);
        // A request with a body and no query opens on its body, as that is what there is to change.
        ShowPage((Body.Text ?? string.Empty).Length > 0 && SplitQuery(request.Url).Pairs.Count == 0 ? 2 : 0);
        Count();

        Response = new ResponseView(EndpointWords.SendToSee);
        Grid panes = new() { ColumnDefinitions = new ColumnDefinitions("*,1,*"), Margin = new Thickness(0) };
        fields.Margin = new Thickness(Gaps.Group, Gaps.Group, Gaps.Wide, Gaps.Wide);
        panes.Children.Add(fields);
        panes.Children.Add(new HairlineDivider(GridResizeDirection.Columns) { [Grid.ColumnProperty] = 1 });
        Response[Grid.ColumnProperty] = 2;
        Response.Margin = new Thickness(Gaps.Tight, Gaps.Normal, Gaps.Normal, Gaps.Normal);
        panes.Children.Add(Response);

        Send = DialogFooter.Default(EndpointWords.Send);
        Button close = DialogFooter.Cancel(Close, SharedWords.Close);
        Send.Click += (_, _) => IdeErrors.Observe(SendAsync());
        // A send under way is the window's test, which ends with the dialog.
        Closed += (_, _) => endpoints.Stop();
        Closing += StayWithWhatIsLost;
        Content = DialogFooter.Page(panes, DialogFooter.Bar(DialogFooter.Of(Send, close), problem));
        Paint(problem, TokenKeys.Error);
        if (request.Body.Length == 0)
        {
            IdeErrors.Observe(CompleteBodyAsync());
        }
    }

    /// <summary>The body put in the box for a request written with none, which is nobody's change until it is typed in.</summary>
    private string given = string.Empty;

    /// <summary>What the person changed of the request, each part as it stands in the dialog; empty for one opened, or sent, as
    /// it is written.</summary>
    public RequestChange Change
    {
        get
        {
            string method = Method.SelectedItem as string ?? request.Method;
            string body = (Body.Text ?? string.Empty).Replace("\r\n", "\n");
            string[] criteria = [.. Lines(Criteria.Text)];
            bool sameHeaders = Headers.Pairs.SequenceEqual(request.Headers.Select(h => (true, h.Key, h.Value)));
            return new RequestChange(method == request.Method ? null : method, (Url.Text ?? string.Empty).Trim() is { Length: > 0 } url && url != request.Url ? url : null,
                sameHeaders ? null : Headers.Pairs, body.TrimEnd() == request.Body.TrimEnd() || body == given ? null : body,
                criteria.SequenceEqual(request.Expectations.Select(e => e.ToString())) ? null : criteria);
        }
    }

    /// <summary>Why a change would not be written in the request's file, asked as the dialog closes; null where it would.</summary>
    public Func<RequestChange, Words?>? WhyNotKept { get; init; }

    /// <summary>What the dialog stayed open with, as a second close leaves it.</summary>
    private string? stayedWith;

    /// <summary>A close by the person with changes the file would not take: the dialog stays, saying why, so nothing typed is
    /// lost, and closes the next time unless something was changed since.</summary>
    private void StayWithWhatIsLost(object? sender, WindowClosingEventArgs e)
    {
        if (SystemEnd.Ends(e) || e.CloseReason is not (WindowCloseReason.WindowClosing or WindowCloseReason.Undefined) || Change is not { IsEmpty: false } change)
        {
            return;
        }
        string?[] typed = [Method.SelectedItem as string, Url.Text, Body.Text, Criteria.Text, .. Headers.Pairs.Select(p => p.ToString())];
        string stands = string.Join('\n', typed);
        if (stands == stayedWith || WhyNotKept?.Invoke(change) is not { } why)
        {
            return;
        }
        stayedWith = stands;
        e.Cancel = true;
        ShownWords.Set(problem, TextBlock.TextProperty, EndpointWords.CloseAgainToLeave(why));
        if (change.Body is not null)
        {
            ShowPage(2);
        }
    }

    public ComboBox Method { get; }
    public TextBox Url { get; }
    public KeyValueGrid Params { get; }
    public KeyValueGrid Headers { get; }
    public TextBox Body { get; }

    public TextBox Criteria { get; }
    public NumericUpDown Timeout { get; }
    public CheckBox FollowRedirects { get; }
    public CheckBox AcceptAnyCertificate { get; }
    public Button Send { get; }
    public ResponseView Response { get; }

    /// <summary>A body left empty, completed from the request schema of the document the app the request goes to gave a test
    /// or a generate, unless the person has begun to change it, or where it goes, by then.</summary>
    private async Task CompleteBodyAsync()
    {
        string? completed = await endpoints.SchemaBodyAsync(request);
        if (completed is not null && string.IsNullOrEmpty(Body.Text) && Url.Text == request.Url && Method.SelectedItem as string == request.Method)
        {
            Body.Text = completed;
            given = completed.Replace("\r\n", "\n");
            if (PageShown == 0 && SplitQuery(request.Url).Pairs.Count == 0)
            {
                ShowPage(2);
            }
        }
    }

    /// <summary>Why the request as it stands cannot go, empty when it can.</summary>
    public string Problem => problem.Text ?? string.Empty;

    /// <summary>Sends the request as the dialog has it on a new client and shows the answer held to the criteria; while
    /// one is under way, says so.</summary>
    public async Task SendAsync()
    {
        UiThread.Check();
        ShownWords.Set(problem, TextBlock.TextProperty, null);
        IReadOnlyList<KeyValuePair<string, string>> headers = Headers.Enabled;
        if (headers.Any(h => h.Key.Length == 0))
        {
            ShownWords.Set(problem, TextBlock.TextProperty, EndpointWords.HeaderUnnamed(headers.First(h => h.Key.Length == 0).Value));
            ShowPage(1);
            return;
        }
        List<Expectation> criteria = [];
        foreach (string line in Lines(Criteria.Text))
        {
            if (Expectation.Problem(line) is { } why)
            {
                ShownWords.Set(problem, TextBlock.TextProperty, why);
                return;
            }
            criteria.Add(Expectation.Parse(line)!);
        }
        string method = Method.SelectedItem as string ?? "GET";
        EndpointDraft draft = new(method, Url.Text ?? string.Empty, headers, (Body.Text ?? string.Empty).Replace("\r\n", "\n"));
        SendOptions options = new()
        {
            Timeout = TimeSpan.FromSeconds((double)(Timeout.Value ?? 30)),
            FollowRedirects = FollowRedirects.IsChecked == true,
            AcceptAnyCertificate = AcceptAnyCertificate.IsChecked == true,
        };
        if (endpoints.Busy is { } under)
        {
            ShownWords.Set(problem, TextBlock.TextProperty, ActionWork.Busy(under));
            return;
        }
        endpoints.Took(request, await endpoints.SendAsync(request, draft, options, criteria.Count > 0 ? criteria : [Expectation.Answered], Response, this, again: SendAsync), Response);
    }

    /// <summary>Shows a tab's page: 0 Params, 1 Headers, 2 Body, 3 Expected.</summary>
    public void ShowPage(int page)
    {
        tabs.Choice = page;
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].IsVisible = i == page;
        }
    }

    /// <summary>The page shown.</summary>
    public int PageShown => Array.FindIndex(pages, p => p.IsVisible);

    /// <summary>The tabs' names as shown, each with how many rows or criteria it holds: Params (2).</summary>
    public IReadOnlyList<string> TabTitles => [.. tabs.Toggles.Select(t => t.Content as string ?? string.Empty)];

    private void Count()
    {
        int[] counts = [Params.Enabled.Count, Headers.Enabled.Count, 0, Lines(Criteria.Text).Count()];
        for (int i = 0; i < TabNames.Length; i++)
        {
            tabs[i][ShownWords.ContentProperty] = counts[i] > 0 ? EndpointWords.TabCounted(TabNames[i], counts[i]) : TabNames[i];
        }
    }

    /// <summary>The URL typed: the table takes its query's pairs, the rows turned off kept after them; a query that still is
    /// the table's rows on (?a=1&amp;) leaves the table as it is.</summary>
    private void FollowUrl()
    {
        List<(string Key, string Value)> query = SplitQuery(Url.Text ?? string.Empty).Pairs;
        if (query.SequenceEqual(Params.Enabled.Select(p => (p.Key, p.Value))))
        {
            return;
        }
        List<(bool, string, string)> off = [.. Params.Pairs.Where(p => !p.On)];
        Params.Set([.. query.Select(p => (true, p.Key, p.Value)), .. off]);
        Count();
    }

    /// <summary>The table changed: the URL's query is its rows turned on, the rest of the URL as it was.</summary>
    private void FollowParams()
    {
        string url = JoinQuery(SplitQuery(Url.Text ?? string.Empty).Base, Params.Enabled);
        if (url != Url.Text)
        {
            TypedText.Set(Url, url);
        }
    }

    /// <summary>A URL's part before its query, and the query's pairs as written, {{variables}} and escapes kept.</summary>
    internal static (string Base, List<(string Key, string Value)> Pairs) SplitQuery(string url)
    {
        int mark = url.IndexOf('?');
        if (mark < 0)
        {
            return (url, []);
        }
        List<(string, string)> pairs = [];
        foreach (string part in url[(mark + 1)..].Split('&'))
        {
            if (part.Length > 0)
            {
                int equals = part.IndexOf('=');
                pairs.Add(equals < 0 ? (part, string.Empty) : (part[..equals], part[(equals + 1)..]));
            }
        }
        return (url[..mark], pairs);
    }

    internal static string JoinQuery(string head, IEnumerable<KeyValuePair<string, string>> pairs)
    {
        string query = string.Join("&", pairs.Select(p => p.Value.Length == 0 ? p.Key : $"{p.Key}={p.Value}"));
        return query.Length == 0 ? head : $"{head}?{query}";
    }

    private static Control Page(Control content, Words? caption)
    {
        if (caption is null)
        {
            return content;
        }
        TextBlock note = Caption(caption);
        note.Margin = new Thickness(0, Gaps.Small, 0, 0);
        DockPanel.SetDock(note, Dock.Bottom);
        return new DockPanel { Children = { note, content } };
    }

    private static IEnumerable<string> Lines(string? text) =>
        (text ?? string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'));

    private static TextBox Mono(string text, bool multiline)
    {
        TextBox box = new TextBox { Classes = { StyleClasses.Code }, Text = text, AcceptsReturn = multiline, TextWrapping = TextWrapping.NoWrap };
        if (multiline)
        {
            ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        }
        return box;
    }

    private static TextBlock Caption(Words text)
    {
        TextBlock caption = new() { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = text, TextTrimming = TextTrimming.CharacterEllipsis };
        Paint(caption, TokenKeys.TextMuted);
        return caption;
    }

    private static void Paint(TextBlock text, string token) => text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(token));

    private static void Add(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }
}
