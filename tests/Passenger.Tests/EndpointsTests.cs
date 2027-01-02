using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Endpoints;
using Passenger.App.State;
using Passenger.App.ToolWindows;

namespace Passenger.Tests;

/// <summary>The Endpoints window, an HTTP client: the requests of a folder's .http files listed with their methods,
/// Test sending one as written and holding its answer to the file's criteria, Edit and Send sending it as changed in
/// its dialog, what reads the person's environment or a file outside the folder asking first and a redirect taking
/// nothing to another host or port.</summary>
public sealed class EndpointsTests : IDisposable
{
    private readonly StandInApi api = new();

    public void Dispose() => api.Dispose();

    /// <summary>The Endpoints window lists a folder's requests and sends each as written, holding its answer to its
    /// file's criteria, one taking a value from an earlier request's answer once that one is sent, and a route's to an app
    /// not running once it runs.</summary>
    [AvaloniaFact]
    public void The_endpoints_window_lists_and_tests_a_folders_requests()
    {
        Flow.StepApart<EndpointsTests>(nameof(The_window_lists_each_request_of_the_folders_http_files_with_its_method_and_name),
            test => test.The_window_lists_each_request_of_the_folders_http_files_with_its_method_and_name());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(Filtering_requests_and_opening_a_match_sends_nothing),
            test => test.Filtering_requests_and_opening_a_match_sends_nothing());
        Flow.StepApart<EndpointsTests>(nameof(A_files_requests_close_and_open_under_it_and_stay_closed),
            test => test.A_files_requests_close_and_open_under_it_and_stay_closed());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(Test_sends_the_request_as_written_and_holds_its_answer_to_the_files_criteria),
            test => test.Test_sends_the_request_as_written_and_holds_its_answer_to_the_files_criteria());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(The_environment_chosen_stays_through_a_reread_a_half_written_env_file_and_the_next_opening),
            test => test.The_environment_chosen_stays_through_a_reread_a_half_written_env_file_and_the_next_opening());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(The_icon_on_an_http_files_request_line_sends_that_request),
            test => test.The_icon_on_an_http_files_request_line_sends_that_request());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(A_request_variable_takes_its_value_from_its_requests_answer_once_the_person_sends_that_one),
            test => test.A_request_variable_takes_its_value_from_its_requests_answer_once_the_person_sends_that_one());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(Send_on_a_route_of_an_app_not_running_offers_to_run_it_and_sends_once_it_answers),
            test => test.Send_on_a_route_of_an_app_not_running_offers_to_run_it_and_sends_once_it_answers());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(Save_body_writes_a_binary_answers_bytes_as_they_came_under_the_name_its_server_gives),
            test => test.Save_body_writes_a_binary_answers_bytes_as_they_came_under_the_name_its_server_gives());
    }

    /// <summary>Edit and Send sends a request as changed, what reads the person's environment or a file outside the
    /// folder asks first, variables naming each other send nothing, a long answer is cut, and a redirect takes nothing
    /// to another host or port.</summary>
    [AvaloniaFact]
    public void A_request_sends_what_was_written_and_reaches_no_other_host()
    {
        Flow.StepApart<EndpointsTests>(nameof(Interactive_test_sends_the_request_as_changed_in_its_dialog_and_checks_the_criteria_given_there),
            test => test.Interactive_test_sends_the_request_as_changed_in_its_dialog_and_checks_the_criteria_given_there());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(An_answer_longer_than_passenger_reads_is_cut_there_and_says_so),
            test => test.An_answer_longer_than_passenger_reads_is_cut_there_and_says_so());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(A_request_whose_variables_name_each_other_over_and_over_sends_nothing_and_says_why),
            test => test.A_request_whose_variables_name_each_other_over_and_over_sends_nothing_and_says_why());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(A_request_that_reads_the_persons_environment_asks_first_naming_the_host_and_each_variable_and_sends_nothing_unless_allowed),
            test => test.A_request_that_reads_the_persons_environment_asks_first_naming_the_host_and_each_variable_and_sends_nothing_unless_allowed());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(Always_for_this_folder_is_kept_with_the_folder_so_the_next_window_sends_unasked_until_the_request_reads_more),
            test => test.Always_for_this_folder_is_kept_with_the_folder_so_the_next_window_sends_unasked_until_the_request_reads_more());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(A_body_from_a_file_outside_the_folder_asks_first_and_one_inside_does_not),
            test => test.A_body_from_a_file_outside_the_folder_asks_first_and_one_inside_does_not());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(A_test_is_the_windows_work_until_its_answer_and_Stop_ends_it),
            test => test.A_test_is_the_windows_work_until_its_answer_and_Stop_ends_it());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(A_redirect_to_another_host_goes_without_the_requests_headers_and_says_so),
            test => test.A_redirect_to_another_host_goes_without_the_requests_headers_and_says_so());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(A_redirect_to_another_port_of_the_same_host_takes_neither_the_requests_headers_nor_its_body_there),
            test => test.A_redirect_to_another_port_of_the_same_host_takes_neither_the_requests_headers_nor_its_body_there());
        OpenWindows.CloseAll();
        Flow.StepApart<EndpointsTests>(nameof(A_redirect_to_another_port_does_not_forward_an_allowed_environment_header),
            test => test.A_redirect_to_another_port_does_not_forward_an_allowed_environment_header());
    }

    private void The_window_lists_each_request_of_the_folders_http_files_with_its_method_and_name()
    {
        MainWindow window = Open(Folder());
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 3, "the .http file's three requests");
        Assert.Equal(["GET", "POST", "GET"], window.Endpoints.Requests.Select(r => r.Method));
        Assert.Equal(["All items", "Add an item", "{{base}}/missing"], window.Endpoints.Requests.Select(r => r.Title));
        // Requests to one host read apart: an unnamed one's row leads with its path, and names no address its file doesn't say.
        DockPanel missing = RowButton(window, window.Endpoints.Requests[2], "endpointTest").GetVisualAncestors().OfType<DockPanel>().First();
        Assert.Equal(["GET", "/missing"], missing.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 }).Select(t => t.Text));
        Assert.Equal("dev", window.Endpoints.Environment);
        window.Close();
    }

    private void Filtering_requests_and_opening_a_match_sends_nothing()
    {
        string folder = Folder();
        File.AppendAllText(Path.Combine(folder, "api.http"), "\n\n### Token\nPOST {{base}}/connect/token\n");
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 4, "the .http file's four requests");

        TextBox search = Assert.IsType<TextBox>(SearchBox.FindingIn(window.Endpoints));
        ToolDropDown environment = window.Endpoints.GetVisualDescendants()
            .OfType<ToolDropDown>()
            .First();
        foreach (int width in new[] { 300, 440 })
        {
            window.DockHost.Apply(window.DockHost.Capture() with { RightWidth = width, Wide = null });
            Ui.Settle();
            Assert.True(Ui.Centre(search, window).Y > Ui.Centre(environment, window).Y);
            Assert.Equal(window.Endpoints.Bounds.Width - ToolBars.Inset.Left - ToolBars.Inset.Right, search.Bounds.Width, precision: 1);
        }

        ListBox list = window.Endpoints.GetVisualDescendants()
            .OfType<ListBox>()
            .Single(l => l.Items.OfType<EndpointRequest>().Any());
        Ui.Click(list.ContainerFromItem(window.Endpoints.Requests[0])!);
        Ui.Run(window, AppActions.Find);
        window.KeyTextInput("connect");
        Ui.Settle();
        Assert.Equal("Token", Assert.Single(list.Items.OfType<EndpointRequest>()).Name);
        window.KeyTextInput(" token");
        Ui.Settle();
        Assert.Equal("Token", Assert.Single(list.Items.OfType<EndpointRequest>()).Name);
        search.Text = "post  API.http /items add";
        Ui.Settle();
        Assert.Equal(2, list.ItemCount);
        Assert.IsType<EndpointsView.FileRow>(list.Items[0]);
        Assert.Equal("Add an item", Assert.IsType<EndpointRequest>(list.Items[1]).Name);
        Assert.Null(window.Endpoints.Chosen);
        Assert.Equal(4, window.Endpoints.Requests.Count);

        Ui.Press(window, "ENTER");
        Assert.Equal(window.Endpoints.Requests[1].File, window.EditorArea.Active?.Path);
        Assert.Empty(api.Received);
        window.Close();
    }

    /// <summary>A file's requests close and open under it as a tree's rows do (#3859): by its chevron, by the keys and by Expand
    /// All and Collapse All, the file chosen where the row chosen went with them; closed they stay as the files are read
    /// again, a filter opens them for what it finds and leaves them closed after, and a request sent is shown again.</summary>
    private void A_files_requests_close_and_open_under_it_and_stay_closed()
    {
        string folder = Folder();
        File.WriteAllText(Path.Combine(folder, "other.http"), "### Other\nGET http://127.0.0.1/other\n");
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 4, "both files' requests");
        TreeList list = window.Endpoints.GetVisualDescendants().OfType<TreeList>().Single(l => l.Items.OfType<EndpointRequest>().Any());
        EndpointsView.FileRow file = list.Items.OfType<EndpointsView.FileRow>().Single(f => f.Name == "api.http");
        int Under() => list.Items.OfType<EndpointRequest>().Count(r => r.File == file.Path);
        Assert.Equal(3, Under());

        Ui.Click(Chevron());
        Assert.True(Under() == 0 && list.Items.OfType<EndpointRequest>().Count() == 1, $"A press on api.http's chevron leaves {Under()} of its requests, and {list.Items.OfType<EndpointRequest>().Count()} in all");
        Assert.False(Chevron().IsOpen, "api.http's chevron is still turned down with its requests closed");
        Ui.Click(Chevron());
        Assert.Equal(3, Under());

        Ui.Click(list.ContainerFromItem(window.Endpoints.Requests.First(r => r.File == file.Path))!);
        Ui.Press(window, "LEFT");
        Assert.Equal(file, list.SelectedItem);
        Ui.Press(window, "LEFT");
        Assert.Equal(0, Under());
        window.Perform(AppActions.EndpointsRefresh);
        Ui.Settle();
        Assert.True(Under() == 0, "The files read again open what the person closed");
        Assert.True(Equals(list.SelectedItem, file), "The files read again take the choice off the closed file");

        TextBox search = Assert.IsType<TextBox>(SearchBox.FindingIn(window.Endpoints));
        search.Text = "missing";
        Ui.Settle();
        Assert.True(Under() == 1, $"The filter shows {Under()} of the closed file's requests, not the one it finds");
        search.Text = string.Empty;
        Ui.Settle();
        Assert.True(Under() == 0, "The filter gone, the file it opened stays open");

        Ui.Await(window.Endpoints.TestAsync(window.Endpoints.Requests.First(r => r.File == file.Path)), "a request of the closed file sent");
        Assert.True(Under() == 3 && window.Endpoints.Chosen?.File == file.Path, "A request sent from its file isn't shown where the list had its file closed");

        window.Endpoints.CollapseAll();
        Ui.Settle();
        Assert.True(list.Items.All(row => row is EndpointsView.HeadingRow) && Equals(list.SelectedItem, file), "Collapse All leaves more than the files, or not the chosen request's file chosen");
        window.Endpoints.ExpandAll();
        Ui.Settle();
        Assert.Equal(4, list.Items.OfType<EndpointRequest>().Count());
        window.Close();

        RowExpander Chevron() => list.ContainerFromItem(file)!.GetVisualDescendants().OfType<RowExpander>().Single();
    }

    private void Test_sends_the_request_as_written_and_holds_its_answer_to_the_files_criteria()
    {
        string folder = Folder();
        // $shared fills only what every environment leaves out, and Visual Studio's private file's dev names the host.
        File.WriteAllText(Path.Combine(folder, "http-client.private.env.json"), """{ "$shared": { "base": "http://shared.invalid" } }""");
        File.WriteAllText(Path.Combine(folder, "http-client.env.json"), """{ "dev": { "base": "http://public.invalid" } }""");
        File.WriteAllText(Path.Combine(folder, "http-client.env.json.user"), $$"""{ "dev": { "base": "{{api.Root}}" } }""");
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 3, "the requests");
        EndpointRequest all = window.Endpoints.Requests[0];

        Ui.Click(RowButton(window, all, "endpointTest"));
        Ui.WaitFor(() => window.Endpoints.Response.Response is not null, "the answer");

        Assert.True(window.Endpoints.Response.Passed, $"The answer met none of its criteria: {window.Endpoints.Response.Summary}");
        Assert.StartsWith("200 OK", window.Endpoints.Response.Summary);
        Assert.Equal(3, window.Endpoints.Response.Results.Count);
        Assert.Contains("\"name\": \"Ada\"", window.Endpoints.Response.Shown);
        Assert.True(window.Endpoints.Outcome(all));
        Assert.Equal(IconKeys.TestPassed, ResultIcon(all));
        StandInApi.Request received = Assert.Single(api.Received);
        Assert.Equal("GET /items", received.Line);
        Assert.Equal("application/json", received.Header("Accept"));

        Ui.Click(RowButton(window, window.Endpoints.Requests[2], "endpointTest"));
        Ui.WaitFor(() => window.Endpoints.Response.Response is not null, "the second answer");
        Assert.False(window.Endpoints.Response.Passed, "A 404 passed a test that expects an answer below 400");
        Assert.False(window.Endpoints.Outcome(window.Endpoints.Requests[2]));
        Assert.Equal(IconKeys.TestFailed, ResultIcon(window.Endpoints.Requests[2]));
        Assert.Equal(IconKeys.TestPassed, ResultIcon(all));
        Assert.Null(window.OpenFile(Path.Combine(folder, "http-client.env.json.user")));
        Assert.True(window.EditorArea.Active!.Language == Passenger.Languages.Language.Json,
            $"Visual Studio's private environments of an .http file opened as {window.EditorArea.Active.Language.Name}, not as JSON");
        window.Close();

        string? ResultIcon(EndpointRequest request) => RowButton(window, request, "endpointTest")
            .GetVisualAncestors()
            .OfType<DockPanel>()
            .First()
            .Children
            .OfType<RowIcon>()
            .Single()
            .DataKey;
    }

    private void The_environment_chosen_stays_through_a_reread_a_half_written_env_file_and_the_next_opening()
    {
        string folder = Folder();
        string env = Path.Combine(folder, "http-client.env.json");
        string whole = $$"""{ "prod": { "base": "http://prod.invalid" }, "dev": { "base": "{{api.Root}}" } }""";
        File.WriteAllText(env, whole);
        string settings = TestFolders.Create("endpoints-environment-");
        MainWindow window = Shown();
        Assert.Equal("prod", window.Endpoints.Environment);
        window.Endpoints.ChooseEnvironment("dev");
        Written(whole[..^20]);
        Assert.True(window.Endpoints.Environment is null, $"{window.Endpoints.Environment} was chosen while the file naming dev was half written");
        Written(whole);
        Assert.Equal("dev", window.Endpoints.Environment);

        // One of the private files half written: what the public one gives in its place is another's.
        string own = Path.Combine(folder, "http-client.env.json.user");
        File.WriteAllText(own, """{ "dev": { "base": """);
        Ui.Click(RowButton(window, window.Endpoints.Requests[0], "endpointTest"));
        Ui.WaitFor(() => window.Endpoints.Outcome(window.Endpoints.Requests[0]) is not null, "the request refused");
        Assert.Empty(api.Received);
        File.Delete(own);
        window.Close();
        Ui.Settle();

        window = Shown();
        Assert.Equal("dev", window.Endpoints.Environment);
        ToolDropDown environments = window.Endpoints.GetVisualDescendants().OfType<ToolDropDown>().First();
        environments.SelectedIndex = 0;
        Written(whole + "\n");
        Assert.Equal((null, 0), (window.Endpoints.Environment, environments.SelectedIndex));
        window.Close();

        MainWindow Shown()
        {
            MainWindow opened = Open(folder, settings);
            opened.ShowToolWindow(ToolWindowIds.Endpoints);
            Ui.WaitFor(() => opened.Endpoints.Requests.Count == 3, "the requests");
            return opened;
        }

        void Written(string text)
        {
            File.WriteAllText(env, text);
            Assert.True(window.Perform(AppActions.EndpointsRefresh), "Refresh did not run");
            Ui.Settle();
        }
    }

    /// <summary>A PDF's answer shows as its type and size, and Save Body, greyed until an answer comes, offers the name its
    /// Content-Disposition gives and writes its bytes as they came, never the text they would read as.</summary>
    private void Save_body_writes_a_binary_answers_bytes_as_they_came_under_the_name_its_server_gives()
    {
        string folder = Folder();
        File.WriteAllText(Path.Combine(folder, "invoice.http"), "GET {{base}}/invoice\n");
        string saved = Path.Combine(TestFolders.Create("endpoints-saved"), "kept.pdf");
        MainWindow window = Open(folder);
        string? offered = null;
        window.PickResponseBodySave = (response, _) =>
        {
            offered = response.FileName;
            return Task.FromResult<string?>(saved);
        };
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 4, "the requests");
        Button save = window.Endpoints.Response.Save;
        Assert.False(save.IsEnabled, "Save Body could be pressed before any answer came");

        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Url.EndsWith("/invoice", StringComparison.Ordinal)), "endpointTest"));
        Ui.WaitFor(() => window.Endpoints.Response.Response is not null, "the PDF's answer");
        Assert.Equal(EndpointWords.BinaryBody("application/pdf", Passenger.Core.Sizes.Words(StandInApi.Invoice.Length)).Shown, window.Endpoints.Response.Shown);
        Ui.Settle();
        ScrollViewer said = window.Endpoints.Response.GetVisualDescendants().OfType<TextBox>().Single(t => t.Text == window.Endpoints.Response.Shown).GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(said.Extent.Width <= said.Viewport.Width, $"What is said of a binary body runs {said.Extent.Width - said.Viewport.Width} past the pane's edge");
        Assert.True(save.IsEnabled, $"Save Body was greyed over a whole answer: {ToolButtons.WhyGreyed(save)?.English}");

        Ui.Click(save);
        Ui.WaitFor(() => File.Exists(saved), "the body saved");
        Assert.Equal("invoice-42.pdf", offered);
        Assert.Equal(StandInApi.Invoice, File.ReadAllBytes(saved));
        Assert.Equal(EndpointWords.BodySaved(Passenger.Core.PathNames.Shown(saved, window.Folder)).Shown, window.Status);
        window.Close();
    }

    /// <summary>The send icon on an .http file's request line sends that request as Test does, with the environment the
    /// Endpoints window chooses, though the window was never shown before.</summary>
    private void The_icon_on_an_http_files_request_line_sends_that_request()
    {
        string folder = Folder();
        MainWindow window = Open(folder);
        Assert.Null(window.OpenFile(Path.Combine(folder, "api.http")));
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        int line = Array.IndexOf(document.Text.Snapshot.ToString().Split('\n'), "GET {{base}}/items");
        Ui.WaitFor(() => document.RouteMarks.Any(m => m.Line == line),
            () => $"the send icon beside GET {{{{base}}}}/items; there are icons on lines [{string.Join(", ", document.RouteMarks.Select(m => m.Line))}]");
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        double x = Enumerable.Range(0, 400).First(x => editor.IsOnGutterColumn(editor.Gutter!.Marks, new Point(x, 0))) + 3;
        Ui.Click(editor, new Point(x, editor.PointOf(document.Text.Snapshot.GetLineStart(line)).Y + (editor.LineHeight / 2)));
        Assert.Empty(api.Received);
        Ui.Choose(window.RouteMarkMenu, "Send 'All items'");
        Ui.WaitFor(() => api.Received.Count == 1 && window.Endpoints.Response.Response is not null,
            () => $"the request's answer; the Endpoints window says {window.Endpoints.Response.Summary}");
        Assert.Equal("GET /items", api.Received[0].Line);
        Assert.True(window.Endpoints.Response.Passed, $"The answer met none of its criteria: {window.Endpoints.Response.Summary}");
        window.Close();
    }

    /// <summary>The issue's example (#2904): a request whose Authorization header takes the access token of the file's request
    /// named token is refused, naming that request, until the person sends it, by the offer over the refusal, which then
    /// sends the first again with the token; the URL said with the token in it hides it. Completion between braces offers
    /// the file's requests and variables, then each part of a request variable, the last answer's members among them.</summary>
    private void A_request_variable_takes_its_value_from_its_requests_answer_once_the_person_sends_that_one()
    {
        string folder = Folder();
        File.WriteAllText(Path.Combine(folder, "token.http"), """
            @clientId = test
            @clientSecret = secret

            # @name token
            POST {{base}}/oauth/token
            Content-Type: application/json

            {"clientId":"{{clientId}}", "clientSecret": "{{clientSecret}}"}

            ###

            GET {{base}}/SomeEndpoint?session={{token.response.body.$.accessToken}}
            Authorization: Bearer {{token.response.body.$.accessToken}}

            ###
            GET {{base}}/items?q=
            """);
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 6, "the requests of both files");
        EndpointRequest some = window.Endpoints.Requests.Single(r => r.Url.Contains("/SomeEndpoint", StringComparison.Ordinal));

        Ui.Click(RowButton(window, some, "endpointTest"));
        Assert.Empty(api.Received);
        Assert.Equal("No value for {{token.response.body.$.accessToken}}: token has not been sent since the folder opened", window.Endpoints.Response.Summary);
        Assert.Equal("Needs the last answer of token", window.Endpoints.Response.Offered);
        Ui.Click(window.Endpoints.Response.GetVisualDescendants().OfType<Button>().Single(b => b.Content is string words && words == "Send token First"));
        Ui.WaitFor(() => api.Received.Count == 2 && window.Endpoints.Busy is null,
            () => $"token, then the request taking its token, sent; the server had {string.Join(", ", api.Received.Select(r => r.Line))}");
        Assert.Equal(["POST /oauth/token", $"GET /SomeEndpoint?session={StandInApi.Token}"], api.Received.Select(r => r.Line));
        Assert.Equal("""{"clientId":"test", "clientSecret": "secret"}""", api.Received[0].Body);
        Assert.Equal($"Bearer {StandInApi.Token}", api.Received[1].Header("Authorization"));
        Assert.True(window.Endpoints.Response.Passed, $"The request taking token's token was not answered as sent: {window.Endpoints.Response.Summary}");
        Assert.True(window.Status?.Contains(Passenger.App.Containers.ContainerSecrets.Masked, StringComparison.Ordinal) == true
            && !window.Status.Contains(StandInApi.Token, StringComparison.Ordinal), $"The URL said with token's token in it showed it: {window.Status}");

        Assert.Null(window.OpenFile(Path.Combine(folder, "token.http")));
        Ui.Settle();
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "/items?q=");
        window.KeyTextInput("{");
        window.KeyTextInput("{");
        Ui.WaitFor(() => window.Assist.CompletionLabels.SequenceEqual(["token", "clientId", "clientSecret", "base"]),
            () => $"the file's request, its variables and its environment's offered between braces: {string.Join(", ", window.Assist.CompletionLabels)}");
        window.KeyTextInput("to");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.Assist.CompletionLabels.SequenceEqual(["response", "request"]), () => $"a request's parts: {string.Join(", ", window.Assist.CompletionLabels)}");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.Assist.CompletionLabels.SequenceEqual(["body", "headers"]), () => $"an answer's parts: {string.Join(", ", window.Assist.CompletionLabels)}");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.Assist.CompletionLabels.SequenceEqual(["*", "$.accessToken", "$.expiresIn"]),
            () => $"the whole body and its last answer's members: {string.Join(", ", window.Assist.CompletionLabels)}");
        window.KeyTextInput("$.acc");
        Ui.Press(window, "ENTER");
        Assert.EndsWith("GET {{base}}/items?q={{token.response.body.$.accessToken}}", editor.Document.Snapshot.ToString().TrimEnd(), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>Send on a route whose app nothing runs says over the answer that the app is not running, by its project's
    /// name, the status bar naming the URL the request went to with its variables filled, and offers Run: it runs the app's
    /// configuration and sends the request once the app answers there, its answer shown.</summary>
    private void Send_on_a_route_of_an_app_not_running_offers_to_run_it_and_sends_once_it_answers()
    {
        int port = AspireApp.FreePort();
        string folder = TestFolders.Create("endpoints-run");
        TestFolders.Write(folder, "Shop.Api/Shop.Api.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk.Web\"><PropertyGroup><TargetFramework>{TestProjects.Framework}</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>");
        TestFolders.Write(folder, "Shop.Api/Program.cs", "WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/products\", () => \"tea\");\napp.MapGet(\"/broken\", string () => throw new InvalidOperationException(\"no tea\"));\napp.Run();\n");
        TestFolders.Write(folder, "Shop.Api/Properties/launchSettings.json",
            $$"""{ "profiles": { "http": { "commandName": "Project", "launchBrowser": false, "applicationUrl": "http://localhost:{{port}}", "environmentVariables": { "ASPNETCORE_ENVIRONMENT": "Development" } } } }""");
        TestFolders.Write(folder, "Shop.Api/Shop.Api.http", $"@Shop.Api_HostAddress = http://localhost:{port}\n\nGET {{{{Shop.Api_HostAddress}}}}/products\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            string project = Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Shop.Api", "Shop.Api.csproj"));
            Ui.WaitFor(() => window.Session.Configurations.All.Any(c => Passenger.Core.PathNames.Same(c.Project, project)), "Shop.Api's run configuration");
            string configuration = window.Session.Configurations.All.First(c => Passenger.Core.PathNames.Same(c.Project, project)).Name;
            Passenger.Roslyn.Extension.WebRoute route = new(project, Passenger.Roslyn.Extension.RouteKinds.Minimal, ["GET"], "/products", null, [], "Program",
                Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Shop.Api", "Program.cs")), new(2, 0), new(2, 44), string.Empty);
            Task<Passenger.Core.Words?> sent = window.SendRouteAsync(route);
            Ui.WaitFor(() => sent.IsCompleted, "the route's request, which nothing takes");
            Assert.Equal("Shop.Api is not running", Ui.Await(sent, "the route's request")?.English);
            Assert.Equal("Shop.Api is not running", window.Endpoints.Response.Offered);
            Assert.StartsWith($"http://localhost:{port}/products failed: ", window.Status, StringComparison.Ordinal);
            Button run = window.Endpoints.Response.GetVisualDescendants().OfType<Button>().Single(b => b.Content is string words && words == $"Run {configuration} and Send");
            Ui.Click(run);
            Ui.WaitFor(() => window.Endpoints.Response.Response is { Status: 200 }, () => $"Shop.Api run and the request sent once it answered: {window.Status}", TimeSpan.FromMinutes(3));
            Assert.Equal("tea", window.Endpoints.Response.Shown);
            Assert.Null(window.Endpoints.Response.Offered);

            // One that fails is answered with its exception as every one is shown, the place that threw a link to it.
            sent = window.SendRouteAsync(route with { Template = "/broken", At = new(3, 0), End = new(3, 40) });
            Ui.WaitFor(() => window.Endpoints.Response.Thrown?.Trace?.FrameLinks.Count > 0, () => $"the exception /broken answered with, its place a link: {window.Endpoints.Response.Summary}", TimeSpan.FromMinutes(1));
            // Its type breaks at its parts, never inside a name, and is whole beside its Copy in the window's own width.
            TextBlock type = window.Endpoints.Response.Thrown!.Lead!;
            string said = type.Text!;
            Assert.False(TrimmedTip.IsCutShort(type), $"{said} is cut short");
            Assert.All(type.TextLayout.TextLines.Skip(1), line => Assert.True(said[line.FirstTextSourceIndex - 1] is TrimmedTip.PartBreak or ' ', $"{said} is broken inside a name, before \"{said[line.FirstTextSourceIndex..]}\""));
            Ui.Click(window.Endpoints.Response.Thrown!.Trace!.FrameLinks[0]);
            Ui.WaitFor(() => window.EditorArea.Active?.Path.EndsWith("Program.cs", StringComparison.Ordinal) == true && window.EditorArea.CodeEditor.CaretPosition.Line == 2,
                "the line that threw, opened from the answer");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            window.Close();
        }
    }

    private void Interactive_test_sends_the_request_as_changed_in_its_dialog_and_checks_the_criteria_given_there()
    {
        MainWindow window = Open(Folder());
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 3, "the requests");
        EndpointRequest add = window.Endpoints.Requests[1];
        // The query's pairs fill the table as they are written, the URL left as the request has it.
        InteractiveTestDialog written = window.OpenInteractiveTest(add with { Url = "{{base}}/items?notify=&" });
        Ui.Settle();
        Assert.Equal([(true, "notify", string.Empty)], written.Params.Pairs);
        Assert.Equal("{{base}}/items?notify=&", written.Url.Text);
        written.Close();
        Ui.Settle();
        Ui.Click(RowButton(window, add, "endpointInteractive"));
        InteractiveTestDialog dialog = DialogButtonsTests.Check(window.InteractiveTest ?? throw new Xunit.Sdk.XunitException("Edit and Send opened no dialog"));
        Ui.Settle();
        Assert.Equal("POST", dialog.Method.SelectedItem);
        Assert.Equal("status 201", dialog.Criteria.Text);

        Assert.Equal([(true, "Content-Type", "application/json")], dialog.Headers.Pairs);

        dialog.Method.SelectedItem = "PUT";
        KeyValueGrid.Row trace = dialog.Headers.Rows[^1];
        trace.Key.Text = "X-Trace";
        Ui.Settle();
        trace.Value.Text = "{{trace}}";
        Ui.Settle();
        Assert.Equal(3, dialog.Headers.Rows.Count);
        Assert.Equal("Headers (2)", dialog.TabTitles[1]);
        dialog.Body.Text = """{ "name": "Grace" }""";
        dialog.Criteria.Text = "status 2xx\nheader Content-Type contains json\njson $.name equals Grace\ntime < 5000";
        Ui.Click(dialog.Send);
        Ui.WaitFor(() => dialog.Response.Response is not null, "the dialog's answer");

        Assert.True(dialog.Response.Passed, $"The changed request's answer failed: {string.Join("; ", dialog.Response.Results.Where(r => !r.Passed).Select(r => $"{r.Expectation} got {r.Actual.English}"))}");
        StandInApi.Request received = api.Received[^1];
        Assert.Equal("PUT /items", received.Line);
        Assert.Equal("t-42", received.Header("X-Trace"));
        Assert.Equal("""{ "name": "Grace" }""", received.Body);

        dialog.Criteria.Text = "status 200";
        Ui.Click(dialog.Send);
        Ui.WaitFor(() => dialog.Response.Response is not null, "the second answer");
        ExpectationResult failed = Assert.Single(dialog.Response.Results);
        Assert.False(failed.Passed);
        Assert.Equal("201", failed.Actual.English);
        Assert.Contains("POST {{base}}/items", File.ReadAllText(add.File));

        int sent = api.Received.Count;
        dialog.Criteria.Text = "colour blue";
        Ui.Click(dialog.Send);
        Assert.Contains("no criterion", dialog.Problem);
        Assert.Equal(sent, api.Received.Count);
        dialog.Criteria.Text = "status 201";
        string before = File.ReadAllText(add.File);

        // A body its file would read as another request keeps the window open once, saying why, so nothing typed is lost.
        string body = dialog.Body.Text!;
        dialog.Body.Text = "one\n### two";
        dialog.Close();
        Ui.Settle();
        Passenger.Core.Words title = Passenger.Core.Words.Code(add.Title);
        Passenger.Core.Words file = Passenger.Core.Words.Verbatim(Path.GetFileName(add.File));
        Assert.True(dialog.IsVisible && dialog.Problem == EndpointWords.CloseAgainToLeave(EndpointWords.RequestUnwritable(title, file)).Shown, $"With a body its file can't hold the window {(dialog.IsVisible ? "stayed" : "closed")}, saying \"{dialog.Problem}\"");
        dialog.Body.Text = body;

        // A token pasted for one try is a secret, which the file never gets.
        KeyValueGrid.Row token = dialog.Headers.Rows[^1];
        token.Key.Text = "Authorization";
        Ui.Settle();
        token.Value.Text = "Bearer pasted-once";
        Ui.Settle();
        dialog.Close();

        // What was changed is in the file, in one step of Undo, and the last answer in the Endpoints window (#3621).
        Ui.WaitFor(() => window.Endpoints.Requests.FirstOrDefault(r => r.Name == add.Name)?.Method == "PUT", () => $"the request as its dialog left it, in its file and the list ({window.Status}):\n{File.ReadAllText(add.File)}");
        string kept = before.Replace("POST {{base}}/items HTTP/1.1", "PUT {{base}}/items HTTP/1.1", StringComparison.Ordinal)
            .Replace("Content-Type: application/json\n\n", "Content-Type: application/json\nX-Trace: {{trace}}\n\n", StringComparison.Ordinal).Replace("\"Ada\" }\n\n>", "\"Grace\" }\n\n>", StringComparison.Ordinal);
        Assert.Equal(kept, File.ReadAllText(add.File));
        Ui.Settle();
        Assert.Equal(EndpointWords.KeptButSecrets(EndpointWords.RequestKept(title, file), Passenger.Core.Words.Verbatim("Authorization"), 1).Shown, window.Status);
        Cases.Each<(string Name, string Value, bool Secret)>(
        [
            ("Authorization", "Bearer abc", true), ("Proxy-Authorization", "Basic YTpi", true), ("Cookie", "session=abc", true), ("X-Api-Key", "abc", true), ("X-Sent", "Bearer abc", true),
            ("Authorization", "Bearer {{token}}", false), ("Accept", "application/json", false), ("Authorization", string.Empty, false),
        ], row => Assert.True(RequestSecrets.WrittenOut(row.Name, row.Value) == row.Secret, $"{row.Name}: {row.Value} is {(row.Secret ? "no" : "a")} secret to a request's window"));
        Assert.True(window.Endpoints.Response.Response is { Status: 201 } && window.Endpoints.Chosen?.Name == add.Name, "The answer got in the dialog does not show in the Endpoints window, or its request is not chosen there");
        Assert.True(window.Endpoints.Outcome(add) is false, "The request's row does not say what its last send came to");
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Ui.Press(window, Ui.Shortcut(Passenger.Editor.EditorActions.Undo));
        Ui.WaitFor(() => File.ReadAllText(add.File) == before, () => $"Undo to take the request's changes back whole:\n{File.ReadAllText(add.File)}");

        // Sent from its window while the filter hides its row, its answer shows here, the filter stays, and the row says it once shown again.
        EndpointRequest hidden = window.Endpoints.Requests.First(r => r.Name == add.Name);
        TextBox filter = window.Endpoints.GetVisualDescendants().OfType<TextBox>().First(t => Avalonia.Automation.AutomationProperties.GetName(t) == EndpointWords.FilterEndpoints.Shown);
        filter.Text = "nothing like it";
        Ui.Settle();
        InteractiveTestDialog again = window.OpenInteractiveTest(hidden);
        Ui.Settle();
        Ui.Click(again.Send);
        Ui.WaitFor(() => again.Response.Response is not null, "the answer to the request hidden by the filter");
        again.Close();
        Ui.Settle();
        Assert.True(ReferenceEquals(window.Endpoints.Response.Response, again.Response.Response) && window.Endpoints.Chosen is null && filter.Text == "nothing like it",
            $"With its row hidden the request's answer {(window.Endpoints.Response.Response is null ? "does not show" : "shows")} in Endpoints, the filter reading \"{filter.Text}\"");
        filter.Text = string.Empty;
        Ui.Settle();
        Assert.Equal(IconKeys.TestPassed, RowButton(window, hidden, "endpointTest").GetVisualAncestors().OfType<DockPanel>().First().GetVisualDescendants().OfType<RowIcon>().First(i => i.DataKey is IconKeys.TestPassed or IconKeys.TestFailed).DataKey);
        window.Close();
    }

    private void An_answer_longer_than_passenger_reads_is_cut_there_and_says_so()
    {
        string folder = Folder();
        File.WriteAllText(Path.Combine(folder, "huge.http"), "GET {{base}}/huge\n");
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 4, "the requests");
        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Url.EndsWith("/huge", StringComparison.Ordinal)), "endpointTest"));
        Ui.WaitFor(() => window.Endpoints.Response.Response is not null, "the huge answer");

        EndpointResponse answer = window.Endpoints.Response.Response!;
        Assert.True(answer.Error is null, $"The huge answer failed: {answer.Error?.English}");
        Assert.True(answer.Cut, "An answer longer than Passenger reads was read whole");
        Assert.Equal(EndpointClient.MostRead, answer.Size);
        Assert.Contains("the rest unread", window.Endpoints.Response.Summary);
        Assert.EndsWith("more characters not shown", window.Endpoints.Response.Shown);
        window.Close();
    }

    private void A_request_whose_variables_name_each_other_over_and_over_sends_nothing_and_says_why()
    {
        string folder = Folder();
        // Each variable names the next ten times, ten deep: ten billion references filled in, were nothing to stop it.
        StringBuilder file = new();
        for (int i = 0; i < 10; i++)
        {
            string next = "{{v" + (i + 1).ToString(CultureInfo.InvariantCulture) + "}}";
            file.Append(CultureInfo.InvariantCulture, $"@v{i} = {string.Concat(Enumerable.Repeat(next, 10))}\n");
        }
        file.Append("@v10 = x\n\nGET {{base}}/items?q={{v0}}\n");
        File.WriteAllText(Path.Combine(folder, "laughs.http"), file.ToString());
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 4, "the requests");

        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.File.EndsWith("laughs.http", StringComparison.Ordinal)), "endpointTest"));
        Assert.Contains("over and over", window.Endpoints.Response.Summary);
        Assert.Empty(api.Received);
        window.Close();
    }

    private void A_request_that_reads_the_persons_environment_asks_first_naming_the_host_and_each_variable_and_sends_nothing_unless_allowed()
    {
        MainWindow window = Open(SecretsFolder());
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 4, "the requests");
        EndpointRequest whoami = window.Endpoints.Requests.Single(r => r.Name == "Who am I");
        string set = System.Environment.GetEnvironmentVariable(StateStore.Variable)!;

        // The env file's token hides a $processEnv the .http file never shows; the question names it, and one not set.
        Ui.Click(RowButton(window, whoami, "endpointTest"));
        EndpointQuestionDialog question = DialogButtonsTests.Check(window.Endpoints.Question ?? throw new Xunit.Sdk.XunitException("A request reading the person's environment was sent unasked"));
        Assert.Contains($"127.0.0.1:{api.Port}", question.Title);
        Assert.Equal([new EndpointRead(false, "PASSENGER_ENDPOINTS_UNSET", Missing: true), new EndpointRead(false, StateStore.Variable)], question.Reads);
        Assert.Contains(question.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("PASSENGER_ENDPOINTS_UNSET, which is not set", StringComparison.Ordinal) == true);
        Ui.Click(question.DontAllowButton);
        Assert.Null(window.Endpoints.Question);
        Assert.Empty(api.Received);
        Assert.StartsWith("Not sent", window.Endpoints.Response.Summary, StringComparison.Ordinal);
        Assert.Null(window.Endpoints.Outcome(whoami));

        Ui.Click(RowButton(window, whoami, "endpointTest"));
        question = window.Endpoints.Question ?? throw new Xunit.Sdk.XunitException("A Don't allow was kept, where the next send should ask again");
        Ui.Click(question.AllowButton);
        StandInApi.Request received = Assert.Single(api.Received);
        Assert.Equal(set, received.Header("X-Token"));
        Assert.Equal(string.Empty, received.Header("X-Missing"));

        Ui.Click(RowButton(window, whoami, "endpointTest"));
        Assert.Null(window.Endpoints.Question);
        Assert.Equal(2, api.Received.Count);

        Ui.Click(RowButton(window, window.Endpoints.Requests[0], "endpointTest"));
        Assert.Null(window.Endpoints.Question);
        Assert.Equal(3, api.Received.Count);
        window.Close();
    }

    private void Always_for_this_folder_is_kept_with_the_folder_so_the_next_window_sends_unasked_until_the_request_reads_more()
    {
        string folder = SecretsFolder();
        string settings = TestFolders.Create("endpoints-settings-");
        MainWindow window = Open(folder, settings);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 4, "the requests");
        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Who am I"), "endpointTest"));
        EndpointQuestionDialog question = window.Endpoints.Question ?? throw new Xunit.Sdk.XunitException("A request reading the person's environment was sent unasked");
        question.Always.IsChecked = true;
        Ui.Click(question.AllowButton);
        Assert.Single(api.Received);
        window.Close();
        Ui.Settle();
        string kept = File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(settings, "workspaces"), "endpoints.json", SearchOption.AllDirectories)));
        Assert.Contains($"127.0.0.1:{api.Port} env PASSENGER_SETTINGS", kept);

        MainWindow again = Open(folder, settings);
        again.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => again.Endpoints.Requests.Count == 4, "the requests in the next window");
        Ui.Click(RowButton(again, again.Endpoints.Requests.Single(r => r.Name == "Who am I"), "endpointTest"));
        Assert.True(again.Endpoints.Question is null, "Always for this folder was not kept: the next window asked again");
        Assert.Equal(2, api.Received.Count);

        // The env files are read as a request is sent.
        File.WriteAllText(Path.Combine(folder, "http-client.env.json"),
            $$$"""{ "dev": { "base": "{{{api.Root}}}", "token": "{{$processEnv PASSENGER_SETTINGS}}{{$env.PASSENGER_ENDPOINTS_OTHER}}" } }""");
        Ui.Click(RowButton(again, again.Endpoints.Requests.Single(r => r.Name == "Who am I"), "endpointTest"));
        question = again.Endpoints.Question ?? throw new Xunit.Sdk.XunitException("A variable the folder never allowed was sent unasked");
        Assert.Contains(question.Reads, r => r.Name == "PASSENGER_ENDPOINTS_OTHER");
        Ui.Click(question.DontAllowButton);
        Assert.Equal(2, api.Received.Count);
        again.Close();
    }

    private void A_body_from_a_file_outside_the_folder_asks_first_and_one_inside_does_not()
    {
        string folder = Folder();
        string outside = Path.Combine(TestFolders.Create("endpoints-outside-"), "secret.json");
        File.WriteAllText(outside, """{ "secret": true }""");
        byte[] inside = [0xFF, 0xFE, .. Enumerable.Range(0, 256).Select(value => (byte)value)];
        File.WriteAllBytes(Path.Combine(folder, "body.bin"), inside);
        bool links = !OperatingSystem.IsWindows();
        if (links)
        {
            File.CreateSymbolicLink(Path.Combine(folder, "linked.json"), outside);
        }
        File.WriteAllText(Path.Combine(folder, "bodies.http"), $"""
            ### Inside
            POST {"{{base}}"}/items
            Content-Type: application/octet-stream

            < ./body.bin

            ### Outside
            POST {"{{base}}"}/items
            Content-Type: application/json

            < {outside}

            ### Linked
            POST {"{{base}}"}/items
            Content-Type: application/json

            < ./linked.json
            """);
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 6, "the requests");

        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Inside"), "endpointTest"));
        Assert.Null(window.Endpoints.Question);
        Assert.Equal(inside, Assert.Single(api.Received).Bytes);

        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Outside"), "endpointTest"));
        EndpointQuestionDialog question = window.Endpoints.Question ?? throw new Xunit.Sdk.XunitException("A body from outside the folder was sent unasked");
        Assert.Equal([new EndpointRead(true, Passenger.Core.PathNames.Canonical(outside))], question.Reads);
        Ui.Click(question.DontAllowButton);
        Assert.Single(api.Received);

        if (links)
        {
            Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Linked"), "endpointTest"));
            question = window.Endpoints.Question ?? throw new Xunit.Sdk.XunitException("A link to a file outside the folder was sent unasked");
            Assert.Equal([new EndpointRead(true, Passenger.Core.PathNames.Canonical(outside))], question.Reads);
            Ui.Click(question.AllowButton);
            Assert.Equal("""{ "secret": true }""", api.Received[^1].Body);
        }
        window.Close();
    }

    private void A_test_is_the_windows_work_until_its_answer_and_Stop_ends_it()
    {
        string folder = Folder();
        File.AppendAllText(Path.Combine(folder, "api.http"), "\n\n### Slow\nGET {{base}}/slow\n");
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 4, "the requests");
        Button slow = RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Slow"), "endpointTest");
        Button other = RowButton(window, window.Endpoints.Requests[0], "endpointTest");
        WorkingRing ring = window.FindControl<WorkingRing>("StatusWorking")!;

        Ui.Click(slow, settle: false);
        Ui.PumpUntil(() => window.Status?.StartsWith($"Sending GET {api.Root}/slow", StringComparison.Ordinal) == true, "the status bar to say the test's stage");
        Assert.True(ring.IsVisible, "The status bar should turn its ring while a test waits for its answer");
        Ui.Click(other, settle: false);
        Ui.PumpUntil(() => window.Status?.StartsWith("Already under way: ", StringComparison.Ordinal) == true, "a second test to be refused while one is under way");
        // Sending is said as the request sets out: stopped before it reaches the server, it would never arrive.
        Ui.PumpUntil(() => api.Received.Any(r => r.Line == "GET /slow"), "the slow request to reach the server");

        Assert.True(window.Perform(AppActions.StopWork), $"Stop Background Work did not run: {window.Status}");
        Ui.WaitFor(() => window.Endpoints.Busy is null, "Stop to end the test");
        Assert.Equal("Stopped before an answer came", window.Endpoints.Response.Summary);
        Assert.False(ring.IsVisible, "The status bar's ring should stop once the test is stopped");
        Assert.Null(window.Endpoints.Outcome(window.Endpoints.Requests.Single(r => r.Name == "Slow")));
        Assert.Equal(["GET /slow"], api.Received.Select(r => r.Line));
        window.Close();
    }

    private void A_redirect_to_another_host_goes_without_the_requests_headers_and_says_so()
    {
        string folder = Folder();
        File.AppendAllText(Path.Combine(folder, "api.http"), "\n\n### Moved\nGET {{base}}/moved\nX-Trace: {{trace}}\n\n### Elsewhere\nGET {{base}}/elsewhere\nX-Trace: {{trace}}\n");
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 5, "the requests");

        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Moved"), "endpointTest"));
        Assert.Equal(["GET /moved", "GET /items"], api.Received.Select(r => r.Line));
        Assert.Equal("t-42", api.Received[^1].Header("X-Trace"));
        Assert.Empty(window.Endpoints.Response.Response!.Notes);

        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Elsewhere"), "endpointTest"));
        Assert.Equal(["GET /moved", "GET /items", "GET /elsewhere", "GET /items"], api.Received.Select(r => r.Line));
        Assert.StartsWith("localhost:", api.Received[^1].Header("Host"), StringComparison.Ordinal);
        Assert.Null(api.Received[^1].Header("X-Trace"));
        Assert.Equal(200, window.Endpoints.Response.Response!.Status);
        Assert.Equal([$"Redirected to http://localhost:{api.Port}, another origin, without the request's headers"], window.Endpoints.Response.Response.Notes.Select(n => n.English));
        window.Close();
    }

    /// <summary>Another port of the same host is another server, which what a request reads was never allowed to: a redirect
    /// there goes without the request's headers, the person's environment in them, and one that would carry the body there
    /// is not followed.</summary>
    private void A_redirect_to_another_port_of_the_same_host_takes_neither_the_requests_headers_nor_its_body_there()
    {
        using StandInApi other = new();
        api.RedirectRoot = other.Root;
        string folder = Folder();
        File.AppendAllText(Path.Combine(folder, "api.http"), "\n\n### Other port\nGET {{base}}/other-port\nX-Secret: {{$env.PASSENGER_SETTINGS}}\n"
            + "\n### Posted to another port\nPOST {{base}}/other-port\nContent-Type: application/json\n\n{\"secret\":\"posted\"}\n");
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => window.Endpoints.Requests.Count == 5, "the requests");

        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Other port"), "endpointTest"));
        EndpointQuestionDialog question = window.Endpoints.Question ?? throw new Xunit.Sdk.XunitException("A request reading the person's environment was sent unasked");
        Ui.Click(question.AllowButton);
        Assert.Equal(System.Environment.GetEnvironmentVariable(StateStore.Variable), Assert.Single(api.Received).Header("X-Secret"));
        StandInApi.Request redirected = Assert.Single(other.Received);
        Assert.Equal("GET /items", redirected.Line);
        Assert.True(redirected.Header("X-Secret") is null, "What the request read was allowed to one port of the host and sent to another");
        Assert.Equal(200, window.Endpoints.Response.Response!.Status);
        Assert.Equal([$"Redirected to {other.Root}, another origin, without the request's headers"], window.Endpoints.Response.Response.Notes.Select(n => n.English));

        Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Posted to another port"), "endpointTest"));
        Assert.Equal("POST /other-port", api.Received[^1].Line);
        Assert.Contains("posted", api.Received[^1].Body, StringComparison.Ordinal);
        Assert.True(other.Received.Count == 1, "A 307 carried the request's body to another port of the host");
        Assert.Equal(307, window.Endpoints.Response.Response!.Status);
        Assert.Equal([$"Not followed to {other.Root}: a 307 would send the request's body there"], window.Endpoints.Response.Response.Notes.Select(n => n.English));
        window.Close();
    }

    private void A_redirect_to_another_port_does_not_forward_an_allowed_environment_header()
    {
        using StandInApi other = new();
        api.RedirectRoot = other.Root;
        string folder = Folder();
        File.AppendAllText(Path.Combine(folder, "api.http"), "\n\n### Other port\nGET {{base}}/other-port\nX-Secret: {{$env.PASSENGER_SETTINGS}}\n");
        MainWindow window = Open(folder);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Endpoints);
            Ui.WaitFor(() => window.Endpoints.Requests.Any(r => r.Name == "Other port"), "the redirect request");
            Ui.Click(RowButton(window, window.Endpoints.Requests.Single(r => r.Name == "Other port"), "endpointTest"));
            EndpointQuestionDialog question = Assert.IsType<EndpointQuestionDialog>(window.Endpoints.Question);
            Ui.Click(question.AllowButton);
            Assert.Equal(Environment.GetEnvironmentVariable(StateStore.Variable), Assert.Single(api.Received).Header("X-Secret"));
            Assert.Null(Assert.Single(other.Received).Header("X-Secret"));
            Assert.Equal(200, window.Endpoints.Response.Response!.Status);
            Assert.Equal([$"Redirected to {other.Root}, another origin, without the request's headers"], window.Endpoints.Response.Response.Notes.Select(n => n.English));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The folder with a request whose env file's token is the person's PASSENGER_SETTINGS, which the .http file
    /// never names, and a variable the run never sets.</summary>
    private string SecretsFolder()
    {
        string folder = Folder();
        File.WriteAllText(Path.Combine(folder, "secrets.http"), """
            ### Who am I
            GET {{base}}/items
            X-Token: {{token}}
            X-Missing: {{$env.PASSENGER_ENDPOINTS_UNSET}}
            """);
        File.WriteAllText(Path.Combine(folder, "http-client.env.json"),
            $$$"""{ "dev": { "base": "{{{api.Root}}}", "token": "{{$processEnv PASSENGER_SETTINGS}}" } }""");
        return folder;
    }

    private string Folder()
    {
        string folder = TestFolders.Create("endpoints");
        File.WriteAllText(Path.Combine(folder, "api.http"), """
            @trace = t-42

            ### All items
            # @expect status 200
            # @expect header Content-Type contains json
            # @expect json $.items[0].name equals Ada
            GET {{base}}/items
            Accept: application/json

            ###
            # @name Add an item
            # @expect status 201
            POST {{base}}/items HTTP/1.1
            Content-Type: application/json

            { "name": "Ada" }

            > {%
                client.test("made", () => {});
            %}

            ###
            {{base}}/missing
            """);
        File.WriteAllText(Path.Combine(folder, "http-client.env.json"), $$"""{ "dev": { "base": "{{api.Root}}" } }""");
        return folder;
    }

    private static MainWindow Open(string folder, string? settings = null)
    {
        MainWindow window = settings is null ? new() { Width = 1200, Height = 800 } : new() { Width = 1200, Height = 800, StateFolder = settings };
        window.Show();
        if (settings is not null)
        {
            window.KeepLayout();
        }
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    internal static Button RowButton(MainWindow window, object request, string name)
    {
        Button? found = null;
        Ui.WaitFor(() => (found = window.Endpoints.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Name == name && Ancestors(b).Any(a => ReferenceEquals(a.DataContext, request)))) is not null, $"the {name} button of {request}");
        return found!;

        static IEnumerable<Visual> Ancestors(Visual visual) => visual.GetVisualAncestors();
    }

    /// <summary>A small JSON API on a loopback port: GET /items lists one item, POST and PUT /items answer 201 with the
    /// body sent, QUERY /items 200 with it, GET /moved redirects to /items and GET /elsewhere to it under the name localhost, GET and POST
    /// /other-port to <see cref="RedirectRoot"/>'s /items (a 302 and a 307), GET /slow answers only as the test ends, GET /invoice a PDF,
    /// POST /oauth/token an access token, GET /SomeEndpoint with any query 200, anything else 404. It keeps every request with the connection it came on, and counts connections made and still
    /// open, so a test sees whether a client was kept.</summary>
    private sealed class StandInApi : IDisposable
    {
        public sealed record Request(int Connection, string Line, IReadOnlyDictionary<string, string> Headers, string Body)
        {
            /// <summary>The body as it came.</summary>
            public byte[] Bytes { get; init; } = [];

            public string? Header(string name) => Headers.TryGetValue(name, out string? value) ? value : null;
        }

        private readonly StandInHttp http;
        private readonly List<Request> received = [];
        private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The PDF GET /invoice answers, as an attachment named invoice-42.pdf: bytes no text decoding keeps.</summary>
        public static readonly byte[] Invoice = [.. "%PDF-1.7\n%"u8, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A, 0x00, 0xFF, 0xFE, 0x80, 0x0D, 0x0A, .. "%%EOF\n"u8];

        /// <summary>The access token POST /oauth/token answers.</summary>
        public const string Token = "passenger-request-variable-token";

        public StandInApi() => http = new StandInHttp(AnswerAsync, keepAlive: true);

        /// <summary>Its port, which GET /elsewhere sends the client to under another host's name, localhost.</summary>
        public int Port => http.Port;

        public string Root => http.Root;

        /// <summary>Where GET and POST /other-port send the client: another stand-in's root, at another port of this host.</summary>
        public string? RedirectRoot { get; set; }

        public int Connections => http.Connections;

        public int Open => http.Open;

        public IReadOnlyList<Request> Received
        {
            get
            {
                lock (received)
                {
                    return [.. received];
                }
            }
        }

        public void Dispose()
        {
            held.TrySetResult();
            http.Dispose();
        }

        private async Task AnswerAsync(StandInHttp.Exchange exchange)
        {
            Request request = new(exchange.Connection, exchange.Line, exchange.Headers, Encoding.UTF8.GetString(exchange.Body)) { Bytes = exchange.Body };
            lock (received)
            {
                received.Add(request);
            }
            if (request.Line == "GET /slow")
            {
                // Held until the test is done with it, as a server that never answers.
                await held.Task.WaitAsync(exchange.Ending);
            }
            if (request.Line == "GET /invoice")
            {
                await exchange.ReplyAsync(200, "application/pdf", Invoice, "Content-Disposition: attachment; filename=\"invoice-42.pdf\"\r\n");
                return;
            }
            string? location = request.Line switch
            {
                "GET /moved" => "/items",
                "GET /elsewhere" => $"http://localhost:{Port}/items",
                "GET /other-port" or "POST /other-port" => $"{RedirectRoot}/items",
                _ => null,
            };
            (int status, string body) = Answer(request);
            await exchange.ReplyAsync(status, "application/json; charset=utf-8", body, location is null ? string.Empty : $"Location: {location}\r\n");
        }

        private static (int, string) Answer(Request request) => request.Line switch
        {
            "GET /items" => (200, """{"items":[{"id":1,"name":"Ada"}]}"""),
            "GET /moved" or "GET /elsewhere" or "GET /other-port" => (302, string.Empty),
            "POST /other-port" => (307, string.Empty),
            "GET /slow" => (200, "{}"),
            "GET /huge" => (200, string.Concat(Enumerable.Repeat(new string('a', 99) + "\n", (EndpointClient.MostRead / 100) + 10_000))),
            "POST /items" or "PUT /items" => (201, request.Body),
            "QUERY /items" => (200, request.Body),
            "POST /oauth/token" => (200, $$"""{"accessToken":"{{Token}}","expiresIn":3600}"""),
            string line when line.StartsWith("GET /SomeEndpoint", StringComparison.Ordinal) => (200, """{"some":"thing"}"""),
            _ => (404, """{"error":"not found"}"""),
        };
    }
}
