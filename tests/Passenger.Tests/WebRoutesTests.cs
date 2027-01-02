using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Endpoints;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.CSharp;
using Passenger.Editor;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A web app's routes, read from its code with no build and no running app: the Endpoints window lists each kind
/// under its project with its methods, template and parameters; the icon on a route's line sends its request to the
/// running app, opened first where it takes a value, and its project's .http file gains it only as it is saved; Go to
/// Declaration goes from that request to the route, and Find Usages from the route to the request.</summary>
public sealed class WebRoutesTests(WebRoutesTests.Prepared prepared) : IClassFixture<WebRoutesTests.Prepared>
{
    /// <summary>Each route the shop declares, as the Endpoints window and an agent's workspace (McpLanguagesTests) title it,
    /// with what declares it.</summary>
    internal static readonly (string Title, string Kind)[] Declared =
    [
        ("GET /health", RouteKinds.Minimal),
        ("GET /api/todos/{id:int}", RouteKinds.Minimal),
        ("POST /api/todos", RouteKinds.Minimal),
        ("DELETE /admin/cache", RouteKinds.Minimal),
        ("PUT /orders/{id:guid}", RouteKinds.Minimal),
        ("GET /api/Products/{id}", RouteKinds.Controller),
        ("POST /api/Products", RouteKinds.Controller),
        ("GET /Admin/Reports/Daily", RouteKinds.Controller),
        ("POST /api/import", RouteKinds.Controller),
        ("ANY /Home/About/{id?}", RouteKinds.Controller),
        ("POST /Home/Save/{id?}", RouteKinds.Controller),
        ("GET /", RouteKinds.RazorPage),
        ("GET /Orders/Edit/{id:int}", RouteKinds.RazorPage),
        ("POST /Orders/Edit/{id:int}?handler=Cancel", RouteKinds.RazorPage),
        ("GET /counter", RouteKinds.Blazor),
        ("HUB /live/chat", RouteKinds.SignalR),
    ];

    /// <summary>The Endpoints window lists every kind of route and gRPC method the app's code declares, with example
    /// bodies.</summary>
    [AvaloniaFact]
    public void The_endpoints_window_lists_the_apps_routes_and_services()
    {
        MainWindow window = Ui.OpenFolder(prepared.Shop);
        try
        {
            Flow.Step(nameof(The_endpoints_window_lists_each_kind_of_route_the_apps_code_declares_with_its_parameters),
                () => The_endpoints_window_lists_each_kind_of_route_the_apps_code_declares_with_its_parameters(window, prepared.Shop));
            Flow.Step(nameof(A_grpc_services_methods_are_listed_by_their_paths_from_its_proto),
                () => A_grpc_services_methods_are_listed_by_their_paths_from_its_proto(window, prepared.Grpc));
            Flow.Step(nameof(A_route_that_comes_while_the_routes_are_read_is_listed_once_that_read_has_answered),
                () => A_route_that_comes_while_the_routes_are_read_is_listed_once_that_read_has_answered(window, prepared.During));
            Flow.Step(nameof(An_endpoint_taking_a_list_of_itself_is_listed_with_its_example_body),
                () => An_endpoint_taking_a_list_of_itself_is_listed_with_its_example_body(window, prepared.Nodes));
            Flow.Step(nameof(Modules_and_controllers_are_mapped_into_their_hosts),
                () => Modules_and_controllers_are_mapped_into_their_hosts(window, prepared.Hosts));
            Flow.Step(nameof(A_modules_routes_keep_the_group_its_caller_gives_it),
                () => A_modules_routes_keep_the_group_its_caller_gives_it(window, prepared.Groups));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
        Flow.Step(nameof(Filtering_ten_thousand_routes_keeps_the_list_scrollable_and_follows_edits),
            Filtering_ten_thousand_routes_keeps_the_list_scrollable_and_follows_edits);
        Flow.Step(nameof(A_call_the_request_delegate_generator_intercepts_is_marked_its_card_names_the_interceptor_and_a_click_goes_there),
            A_call_the_request_delegate_generator_intercepts_is_marked_its_card_names_the_interceptor_and_a_click_goes_there);
    }

    /// <summary>A route's icon sends its request to the running app, one with values from its window first, and writes it in the
    /// app's .http file only as it is saved.</summary>
    [AvaloniaFact]
    public void A_routes_request_is_sent_to_the_running_app_and_saved_when_asked()
    {
        Flow.Step(nameof(A_routes_icon_sends_to_the_running_app_what_takes_values_opens_first_and_only_a_saved_request_is_written),
            A_routes_icon_sends_to_the_running_app_what_takes_values_opens_first_and_only_a_saved_request_is_written);
    }

    private void The_endpoints_window_lists_each_kind_of_route_the_apps_code_declares_with_its_parameters(MainWindow window, string folder)
    {
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => Declared.All(d => Titles(window).Contains(d.Title)), "every route the shop declares, listed",
            TimeSpan.FromMinutes(3));
        Assert.Equal([.. Declared.OrderBy(d => d.Title, StringComparer.Ordinal)],
            [.. window.Endpoints.Routes.Select(r => (RouteRequests.Title(r), r.Kind)).OrderBy(d => d.Item1, StringComparer.Ordinal)]);

        WebRoute todo = Route(window, "GET /api/todos/{id:int}");
        RouteParameter id = Assert.Single(todo.Parameters);
        Assert.Equal(("id", "route", "int"), (id.Name, id.Source, id.Constraints));
        WebRoute order = Route(window, "PUT /orders/{id:guid}");
        Assert.Equal("Orders.Update", order.Handler);
        Assert.Equal("Order", order.BodyType);
        // Listed, a route holds its body's type alone: the body is shaped as a request of it is made.
        Assert.False(System.Text.Json.JsonSerializer.Serialize(window.Endpoints.Routes).Contains("quantity", StringComparison.Ordinal),
            "A listed route holds its JSON body: every route of a folder keeps its body whole, whether or not a request is made of it");
        Assert.Equal("{\n  \"customer\": \"\",\n  \"lines\": [\n    {\n      \"product\": \"\",\n      \"quantity\": 0\n    }\n  ],\n  \"status\": 0\n}",
            Body(window, order));
        WebRoute product = Route(window, "GET /api/Products/{id}");
        Assert.Equal(["id (route)", "details (query)"], product.Parameters.Select(p => $"{p.Name} ({p.Source})"));
        Assert.Equal("Product", Route(window, "POST /api/Products").BodyType);
        Assert.Equal(["Send"], Route(window, "HUB /live/chat").Operations);

        // A key typed in a file of routes costs the UI thread what it costs in a file as long that declares none.
        long plain = KeyCosts(Path.Combine(folder, "Notes.cs"), routes: false);
        long routed = KeyCosts(Path.Combine(folder, "Orders.cs"), routes: true);
        Assert.True(routed < plain + 512 * 1024,
            $"A key in Orders.cs, 20,000 lines declaring a route, allocated {routed / 1024} KB on the UI thread, one in Notes.cs, as long with none, {plain / 1024} KB: the file's text is hashed at each key");
        Passenger.App.Workspace.OpenDocument orders = window.EditorArea.Active!;
        Ui.WaitFor(() => orders.RouteMarks.Count > 0, "Orders.cs's icon back once its routes are read again", TimeSpan.FromMinutes(1));

        window.OpenFile(Path.Combine(folder, "Program.cs"));
        Ui.Settle();
        Typing.Replace(window, "app.MapGet(\"/health\", () => \"ok\");", "app.MapGet(\"/health\", () => \"ok\");\napp.MapGet(\"/version\", () => \"1\");");
        Ui.WaitFor(() => Titles(window).Contains("GET /version"), "the route typed into Program.cs, listed", TimeSpan.FromMinutes(1));

        TextBox search = Assert.IsType<TextBox>(SearchBox.FindingIn(window.Endpoints));
        Ui.Click(search);
        window.KeyTextInput("put /orders Orders.Update");
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.EditorArea.Active?.Path == order.Path, "Enter in the filter opening Orders.cs");

        // The least a key typed at a long file's end allocated on the UI thread, the icons of its routes shown first.
        long KeyCosts(string file, bool routes)
        {
            window.OpenFile(file);
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument shown = window.EditorArea.Active!;
            if (routes)
            {
                Ui.WaitFor(() => shown.RouteMarks.Count > 0, $"{Path.GetFileName(file)}'s icons", TimeSpan.FromMinutes(1));
            }
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "line 19999");
            long least = long.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.KeyTextInput("x");
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Ui.Settle();
            return least;
        }
    }

    private void Modules_and_controllers_are_mapped_into_their_hosts(MainWindow window, string folder)
    {
        SwitchTo(window, folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => Titles(window).Contains("GET /mvc/orders/list"), "the library controller", TimeSpan.FromMinutes(2));
        Assert.All(window.Endpoints.Routes.Where(r => r.Kind == RouteKinds.Controller), r =>
            Assert.EndsWith("OrdersController.cs", r.Path, StringComparison.Ordinal));
        Assert.Equal(2, Titles(window).Count(t => t == "POST /mvc/orders"));
        Assert.Equal(2, Titles(window).Count(t => t == "PUT /mvc/orders/{id}/patch"));
        Assert.Equal(
            [
                "First /First/captured/ping", "First /First/items", "First /First/right/check",
                "First /callback/status", "First /local/ping",
                "First /mvc/orders", "First /mvc/orders/list", "First /mvc/orders/{id}/patch", "First /root",
                "Harness /test",
                "Second /Second/captured/ping", "Second /Second/items", "Second /Second/right/check",
                "Second /callback/status", "Second /local/ping",
                "Second /mvc/orders", "Second /mvc/orders/list", "Second /mvc/orders/{id}/patch", "Second /root",
            ],
            window.Endpoints.Routes
                .Select(r => $"{Path.GetFileNameWithoutExtension(r.Project)} {r.Template}")
                .Order(StringComparer.Ordinal));

        window.OpenFile(Path.Combine(folder, "First", "Program.cs"));
        Ui.Settle();
        Typing.Replace(window, "MapGroup(\"/mvc\")", "MapGroup(\"/v2\")");
        Ui.WaitFor(
            () => Titles(window).Contains("PUT /v2/orders/{id}/patch"),
            "the new controller prefix in the first app",
            TimeSpan.FromMinutes(1));
        Assert.Single(window.Endpoints.Routes, r => r.Template == "/mvc/orders/{id}/patch");
        Assert.Single(window.Endpoints.Routes, r => r.Template == "/test");
    }

    private void A_modules_routes_keep_the_group_its_caller_gives_it(MainWindow window, string folder)
    {
        SwitchTo(window, folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(
            () => Titles(window).Contains("GET /api/items/{id:int}"),
            () => $"the module's routes under /api/items (listed: {string.Join(", ", Titles(window))})",
            TimeSpan.FromMinutes(2));
        Assert.Equal(
            [
                "Other GET /other/items", "Other GET /other/items/{id:int}",
                "Web GET /api/items", "Web GET /api/items/{id:int}", "Web GET /api/session",
                "Web GET /callback/status", "Web GET /health",
                "Web GET /v2/items", "Web GET /v2/items/{id:int}",
                "Web POST /orders",
            ],
            window.Endpoints.Routes
                .Select(r => $"{Path.GetFileNameWithoutExtension(r.Project)} {RouteRequests.Title(r)}")
                .Order(StringComparer.Ordinal));

        Assert.Equal("{\n  \"quantity\": 0\n}", Body(window, Route(window, "POST /orders")));

        WebRoute other = Route(window, "GET /other/items/{id:int}");
        ListBox list = window.Endpoints.GetVisualDescendants()
            .OfType<ListBox>()
            .Single(box => box.Items.Contains(other));
        Ui.DoubleClick(list.ContainerFromItem(other)!);
        string catalog = Path.Combine(folder, "Catalog", "Catalog.cs");
        Ui.WaitFor(() => window.EditorArea.Active?.Path == catalog, "opening the shared route from its host");
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        int line = Line(document, "items.MapGet(\"/{id:int}");
        Ui.WaitFor(() => document.RouteMarks.Any(m => m.Line == line), "the module's send icon");
        string[] sends = [.. GutterMenu(window, line).Select(item => Ui.WordsOf(item)).Order(StringComparer.Ordinal)];
        string[] each = [.. new[] { ("/api", "Web"), ("/other", "Other"), ("/v2", "Web") }.Select(to => WindowWords.EditAndSendRouteTo(route: $"GET {to.Item1}/items/{{id:int}}", app: to.Item2).Shown).Order(StringComparer.Ordinal)];
        Assert.True(sends.SequenceEqual(each),
            $"The shared route's icon offers [{string.Join("; ", sends)}], where it sends to each app and prefix that serves it, naming the app");
        window.RouteMarkMenu!.Hide();

        window.OpenFile(Path.Combine(folder, "Groups", "Groups.cs"));
        Ui.Settle();
        Typing.Replace(window, "MapGroup(\"/callback\")", "MapGroup(\"/changed\")");
        Ui.WaitFor(
            () => Titles(window).Contains("GET /changed/status"),
            "the callback's route updated after editing its library",
            TimeSpan.FromMinutes(1));
        Assert.DoesNotContain("GET /callback/status", Titles(window));

        Typing.Replace(window, "MapGroup(\"/v2\")", "MapGroup(\"/v3\")");
        Ui.WaitFor(
            () => Titles(window).Contains("GET /v3/items"),
            "the library's routes updated after editing a sibling library",
            TimeSpan.FromMinutes(1));
        Assert.DoesNotContain("GET /v2/items", Titles(window));
        Assert.Single(window.Endpoints.Routes, r => r.Template == "/other/items");

        window.OpenFile(Path.Combine(folder, "Web", "Program.cs"));
        Ui.Settle();
        Typing.Replace(window, "MapGroup(\"/api\")", "MapGroup(\"/shop\")");
        Ui.WaitFor(
            () => Titles(window).Contains("GET /shop/items"),
            "the library's routes updated after editing the host",
            TimeSpan.FromMinutes(1));
        Assert.DoesNotContain("GET /api/items", Titles(window));
    }

    private void Filtering_ten_thousand_routes_keeps_the_list_scrollable_and_follows_edits()
    {
        string folder = TestFolders.Create("route-list-");
        TestFolders.Write(folder, "App.csproj", TestProjects.Web());
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Endpoints);
            Ui.Settle();
            WebRoute route = new(
                "App.csproj",
                RouteKinds.Minimal,
                ["GET"],
                "/",
                null,
                [],
                "Get",
                "Program.cs",
                new Place(0, 0),
                new Place(0, 1),
                "");
            TextBox search = Assert.IsType<TextBox>(SearchBox.FindingIn(window.Endpoints));
            Ui.Click(search);
            window.KeyTextInput("get app /ITEMS/");
            Ui.Settle();

            LongListsTests.Holds("Endpoints", "matching routes", 100, 10_000, count =>
            {
                window.Endpoints.ShowRoutes([
                    route with { Template = "/health" },
                    .. Enumerable.Range(0, count)
                        .Select(i => route with { Template = $"/items/{i}" }),
                ]);
                Ui.Settle();
                ListBox list = window.Endpoints.GetVisualDescendants()
                    .OfType<ListBox>()
                    .Single(l => l.ItemCount == count + 1);
                return (list, () => { });
            });

            ListBox rows = window.Endpoints.GetVisualDescendants()
                .OfType<ListBox>()
                .Single(l => l.ItemCount == 10_001);
            Ui.Click(search);
            Ui.Press(window, "END");
            window.KeyTextInput("9999");
            Ui.Settle();
            Assert.Equal(2, rows.ItemCount);
            Assert.IsType<EndpointsView.ProjectRow>(rows.Items[0]);
            Assert.Equal("/items/9999", Assert.IsType<WebRoute>(rows.Items[1]).Template);
            Assert.Equal(10_001, window.Endpoints.Routes.Count);

            // A refreshed list keeps the search, even if it now leaves no matches.
            WebRoute changed = route with { Template = "/items/9999", Methods = ["POST"], Handler = "Items.GetOrCreate" };
            window.Endpoints.ShowRoutes([changed, route with { Project = "Other.csproj" }]);
            Ui.Settle();
            Assert.Empty(rows.Items);
            Ui.Press(window, "ESCAPE");
            Assert.Equal(4, rows.ItemCount);

            Ui.Run(window, AppActions.Find);
            window.KeyTextInput("getorcreate program.cs");
            Ui.Settle();
            Assert.Equal(2, rows.ItemCount);
            Ui.Press(window, "DOWN");
            Assert.Same(changed, rows.SelectedItem);

            WebRoute connect = changed with { Template = "/connect/token" };
            WebRoute any = route with { Template = "/anyhealth", Methods = [] };
            WebRoute hub = any with { Kind = RouteKinds.SignalR };
            window.Endpoints.ShowRoutes([connect, any, hub]);
            search.Text = "connect";
            Ui.Settle();
            Assert.Same(connect, Assert.Single(rows.Items.OfType<WebRoute>()));
            search.Text = "connect token";
            Ui.Settle();
            Assert.Same(connect, Assert.Single(rows.Items.OfType<WebRoute>()));
            search.Text = "get anyhealth";
            Ui.Settle();
            Assert.Same(any, Assert.Single(rows.Items.OfType<WebRoute>()));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_routes_icon_sends_to_the_running_app_what_takes_values_opens_first_and_only_a_saved_request_is_written()
    {
        using HeldPort port = new();
        string folder = prepared.RunShop;
        WriteLaunchSettings(folder, port.Port);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(Path.Combine(folder, "Program.cs"));
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument program = window.EditorArea.Active!;
            int line = Line(program, "todos.MapGet(");
            try
            {
                Ui.WaitFor(() => program.RouteMarks.Any(m => m.Line == line), "the send icon beside the todo's route", TimeSpan.FromMinutes(3));
            }
            catch (TimeoutException)
            {
                throw new Xunit.Sdk.XunitException($"No send icon on line {line}: marks [{string.Join(", ", program.RouteMarks.Select(m => m.Line))}], "
                    + $"text hash {TextHash.Of(program.Text.Snapshot.ToString())}, routes: {string.Join("; ", window.Session.Routes.All.Select(r => $"{RouteRequests.Title(r)} {r.Path}:{r.At.Line} {r.SourceHash}"))}, doc {program.Path}");
            }

            Assert.True(window.SelectConfiguration("Shop: http"), $"No configuration Shop: http among {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Ui.Launched(window, window.RunAsync(), "the shop to start", TimeSpan.FromMinutes(2));
            port.LetGo(HeldPort.GateIn(folder));
            Ui.WaitFor(() => window.BottomPanel.Run.Document.Snapshot.ToString().Contains("Now listening on:", StringComparison.Ordinal), "the shop to listen",
                TimeSpan.FromMinutes(2));

            string http = Path.Combine(folder, "Shop.http");
            string address = $"http://127.0.0.1:{port.Port}";
            // A route with nothing to fill in is sent at once, its row saying what it came to where it stood.
            int health = Line(program, "app.MapGet(\"/health\"");
            GutterMenu(window, health);
            Ui.Choose(window.RouteMarkMenu!, WindowWords.SendRoute("GET /health").Shown);
            Ui.WaitFor(() => window.Endpoints.Response.Response is not null && window.Endpoints.Busy is null, "the running shop's answer", TimeSpan.FromMinutes(1));
            Assert.True(window.Endpoints.Response.Passed && window.Endpoints.Outcome(Route(window, "GET /health")) == true, $"The route's request failed: {window.Endpoints.Response.Summary}");
            ListBox list = window.Endpoints.GetVisualDescendants().OfType<ListBox>().Single(l => l.Items.OfType<WebRoute>().Any());
            string[] routes = Leading();

            // One with a value in its path opens first, the value chosen to be typed over.
            string todo = "GET /api/todos/{id:int}";
            Assert.Equal([WindowWords.EditAndSendRoute(todo).Shown], GutterMenu(window, line).Select(item => Ui.WordsOf(item)));
            InteractiveTestDialog dialog = OpenFrom(todo);
            Assert.Equal((address + "/api/todos/1", "1"), (dialog.Url.Text, dialog.Url.SelectedText));
            Send(dialog);
            Assert.Contains("Write tests", dialog.Response.Shown, StringComparison.Ordinal);
            Assert.False(File.Exists(http), "Trying a route wrote a file in the project");
            Assert.True(window.Endpoints.Outcome(Route(window, todo)) == true, "The route's row does not say what its send came to");
            Ui.Click(dialog.Save);
            Ui.WaitFor(() => !dialog.Save.IsVisible, () => $"the request saved: {window.Status}");
            Assert.Equal(BuildWords.OpenFile("Shop.http").Shown, window.StatusPlace?.Name.Shown);
            dialog.Close();
            Ui.Settle();
            string written = File.ReadAllText(http);
            Assert.Equal($"@Shop_HostAddress = {address}\n\n# GET /api/todos/1\nGET {{{{Shop_HostAddress}}}}/api/todos/1\nAccept: application/json\n\n###\n", written);
            Ui.WaitFor(() => window.Endpoints.Requests.Count == 1, "the saved request listed");
            Assert.True(routes.SequenceEqual(Leading()), $"A saved request moved the routes, which stood [{string.Join(", ", routes)}] first and now [{string.Join(", ", Leading())}]");

            // One with a body sends nothing as it opens, and what was typed is there again, in no file, until it is saved.
            string post = "POST /api/todos";
            GutterMenu(window, Line(program, "todos.MapPost("));
            dialog = OpenFrom(post);
            Assert.Equal("{\n  \"id\": 0,\n  \"title\": \"\",\n  \"done\": false\n}", dialog.Body.Text);
            Assert.True(dialog.Body.IsFocused, "The window of a route with a body does not open on its body");
            Assert.Null(window.Endpoints.Outcome(Route(window, post)));
            dialog.Body.Text = "{ \"id\": 7, \"title\": \"Ship it\", \"done\": false }";
            dialog.Close();
            Ui.Settle();
            Assert.Equal(written, File.ReadAllText(http));
            Ui.Click(EndpointsTests.RowButton(window, Route(window, post), "routeEdit"));
            dialog = Opened();
            Assert.Contains("Ship it", dialog.Body.Text, StringComparison.Ordinal);
            Send(dialog);
            Assert.Equal(201, dialog.Response.Response!.Status);
            Ui.Click(dialog.Save);
            Ui.WaitFor(() => !dialog.Save.IsVisible, () => $"the POST saved: {window.Status}");
            dialog.Close();
            Ui.Settle();
            written = File.ReadAllText(http);
            Assert.EndsWith("\n###\n# POST /api/todos\nPOST {{Shop_HostAddress}}/api/todos\nAccept: application/json\nContent-Type: application/json\n\n{ \"id\": 7, \"title\": \"Ship it\", \"done\": false }\n\n###\n",
                written, StringComparison.Ordinal);

            // Open with CRLF line ends, the file takes the controller's request in them.
            File.WriteAllText(http, written.Replace("\n", "\r\n", StringComparison.Ordinal));
            window.OpenFile(http);
            window.OpenFile(Path.Combine(folder, "Controllers", "ProductsController.cs"));
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument products = window.EditorArea.Active!;
            int action = Line(products, "[HttpGet(\"{id}\")]");
            Ui.WaitFor(() => products.RouteMarks.Any(m => m.Line == action), "the send icon beside the controller's action");
            GutterMenu(window, action);
            dialog = OpenFrom("GET /api/Products/{id}");
            Send(dialog);
            Assert.Contains("Tea", dialog.Response.Shown, StringComparison.Ordinal);
            Ui.Click(dialog.Save);
            Ui.WaitFor(() => !dialog.Save.IsVisible, () => $"the controller's request saved: {window.Status}");
            dialog.Close();
            Ui.Settle();
            written = window.EditorArea.Find(http)!.Text.Snapshot.ToString();
            Assert.False(written.Replace("\r\n", string.Empty, StringComparison.Ordinal).Contains('\n', StringComparison.Ordinal),
                $"The request written into the open Shop.http, whose line ends are CRLF, ends a line with LF alone: {written}");
            Assert.Contains("GET {{Shop_HostAddress}}/api/Products/1?details=true\r\n", written, StringComparison.Ordinal);

            // The routes over every file's requests, by their titles.
            string[] Leading() => [.. list.Items.TakeWhile(row => row is not EndpointsView.FileRow).OfType<WebRoute>().Select(RouteRequests.Title)];

            InteractiveTestDialog OpenFrom(string title)
            {
                Ui.Choose(window.RouteMarkMenu!, WindowWords.EditAndSendRoute(title).Shown);
                return Opened();
            }

            InteractiveTestDialog Opened()
            {
                Ui.WaitFor(() => window.InteractiveTest is { IsVisible: true }, "the route's request opened to change");
                Ui.Settle();
                return window.InteractiveTest!;
            }

            static void Send(InteractiveTestDialog dialog)
            {
                Ui.Click(dialog.Send);
                Ui.WaitFor(() => dialog.Response.Response is not null, "the shop's answer", TimeSpan.FromMinutes(1));
            }

            window.OpenFile(Path.Combine(folder, "Program.cs"));
            Ui.Settle();
            window.OpenFile(http);
            Ui.Settle();
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "GET {{Shop_Host");
            Ui.Run(window, AppActions.GoToDeclaration);
            Ui.WaitFor(() => window.EditorArea.Active?.Path.EndsWith("Program.cs", StringComparison.Ordinal) == true
                && window.EditorArea.CodeEditor.CaretPosition.Line == line, "Go to Declaration to the route's MapGet");
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "todos.Map");
            Ui.FindUsagesAtCaret(window);
            Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage is not null), "the route's requests in the Find window");
            Passenger.App.ToolWindows.Usage usage = Assert.Single(window.Find.Rows.Select(r => r.Usage).OfType<Passenger.App.ToolWindows.Usage>());
            Assert.EndsWith("Shop.http", usage.Path, StringComparison.Ordinal);

            // A request typed and not saved is one more, and the folder's files are read off the window's thread, this of 8 MB too (#4120).
            TestFolders.Write(folder, "requests/large.http", string.Concat(Enumerable.Repeat($"# {new string('x', 1022)}\n", 8 * 1024)));
            window.OpenFile(http);
            Ui.Settle();
            CodeEditor requests = window.EditorArea.CodeEditor;
            requests.GoTo(requests.Document.Snapshot.GetPosition(requests.Document.Snapshot.Length));
            window.KeyTextInput("\nGET {{Shop_HostAddress}}/api/todos/2\n");
            window.OpenFile(Path.Combine(folder, "Program.cs"));
            Ui.Settle();
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "todos.Map");
            long before = GC.GetAllocatedBytesForCurrentThread();
            Ui.FindUsagesAtCaret(window);
            Ui.WaitFor(() => window.Find.Rows.Count(r => r.Usage is not null) == 2, () => $"the request typed and the one saved in the Find window, where it has {window.Find.Rows.Count(r => r.Usage is not null)}");
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(allocated < 8 * 1024 * 1024, $"Find Usages on a route allocated {allocated / 1024} KB on the window's thread: it reads the folder's .http files there");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the shop to stop");
            window.Close();
        }
    }

    /// <summary>gRPC's packages at the versions tests/AspireGraphs' AppHost restores into the package cache (Aspire's
    /// dashboard client brings them), so the service restores from there, never from nuget.org.</summary>
    private static readonly (string Id, string Version)[] GrpcPackages = [("Grpc.AspNetCore", "2.83.0"), ("Google.Protobuf", "3.36.1")];

    private void A_grpc_services_methods_are_listed_by_their_paths_from_its_proto(MainWindow window, string folder)
    {
        string cache = AvaloniaApp.Metadata("NuGetPackageRoot");
        foreach ((string id, string version) in GrpcPackages)
        {
            Assert.True(Directory.Exists(Path.Combine(cache, id.ToLowerInvariant(), version)),
                $"{id} {version} is not in the package cache at {cache}: restore the tests first (tests/AspireGraphs' AppHost brings it)");
        }
        SwitchTo(window, folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        window.OpenFile(Path.Combine(folder, "GreeterService.cs"));
        Ui.WaitFor(() => Titles(window).Contains("POST /rpc/greet.Greeter/SayGoodbye"), "the gRPC service's methods, listed", TimeSpan.FromMinutes(3));
        Assert.Equal(["POST /rpc/greet.Greeter/SayGoodbye", "POST /rpc/greet.Greeter/SayHello"], Titles(window).Order(StringComparer.Ordinal));
        WebRoute hello = Route(window, "POST /rpc/greet.Greeter/SayHello");
        Assert.Equal((RouteKinds.Grpc, "GreeterService.SayHello", "HelloRequest"), (hello.Kind, hello.Handler, hello.BodyType));
        // A gRPC method takes a gRPC client, not the Endpoints window's HTTP request: no icon sends it.
        Ui.Settle();
        Assert.Empty(window.EditorArea.Active!.RouteMarks);
    }

    /// <summary>A change while the routes are read is read again once that read answers: a file of routes a web project takes
    /// in from a shared folder, written as the first read answers and loaded with the project again, is listed after that
    /// read, which lacked it; and a route typed while the project's routes are read again is listed as typed, not as that
    /// read found it a key before.</summary>
    private void A_route_that_comes_while_the_routes_are_read_is_listed_once_that_read_has_answered(MainWindow window, string folder)
    {
        SwitchTo(window, folder);
        Ui.WaitFor(() => window.CSharpService is { IsReady: true }, "the language server to load Web", TimeSpan.FromMinutes(2));
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        int loads = 0;
        window.CSharpService.ProjectsLoaded += (_, _) => loads++;

        // The first read answered before Shared/Routes.cs is written, and held until Web has loaded again with it.
        TaskCompletionSource first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task firstHeld = server.HoldNextAnswer(Passenger.Lsp.LspMethods.DispatchExtensionMessage, ReadsRoutes, first.Task);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Endpoints);
            Ui.PumpUntil(() => firstHeld.IsCompleted, "the first read of the routes, answered and held", TimeSpan.FromMinutes(1));
            TestFolders.Write(folder, "Shared/Routes.cs",
                "namespace Web;\n\npublic static class SharedRoutes\n{\n    public static void MapShared(this IEndpointRouteBuilder app) => app.MapGet(\"/shared\", () => \"shared\");\n}\n");
            Ui.PumpUntil(() => loads > 0, "the language server to load Web again with Shared/Routes.cs", TimeSpan.FromMinutes(2));
        }
        finally
        {
            first.SetResult();
        }
        Ui.WaitFor(() => Titles(window).Contains("GET /shared"),
            () => $"Shared/Routes.cs's route, written while the first read was under way, to be listed once Web loaded with it (listed: {string.Join(", ", Titles(window))})",
            TimeSpan.FromMinutes(1));

        window.OpenFile(Path.Combine(folder, "Web", "Program.cs"));
        Ui.Settle();
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.PlaceAfter(editor, "\"/health");
        // The read a key makes answered and held, and another key typed meanwhile.
        TaskCompletionSource typed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task typedHeld = server.HoldNextAnswer(Passenger.Lsp.LspMethods.DispatchExtensionMessage, ReadsRoutes, typed.Task);
        try
        {
            window.KeyTextInput("z");
            Ui.PumpUntil(() => typedHeld.IsCompleted, "the read of Web's routes the key made, answered and held", TimeSpan.FromMinutes(1));
            window.KeyTextInput("y");
        }
        finally
        {
            typed.SetResult();
        }
        Ui.WaitFor(() => Titles(window).Contains("GET /healthzy"),
            () => $"the route as typed, GET /healthzy, its last key typed while the read the first made was under way (listed: {string.Join(", ", Titles(window))})",
            TimeSpan.FromMinutes(1));
    }

    /// <summary>An endpoint whose body is a list of its own type (<c>Node : List&lt;Node&gt;</c>) is listed with its example
    /// body written, the list empty where it comes again, rather than the C# server reading it until its stack is gone.</summary>
    private void An_endpoint_taking_a_list_of_itself_is_listed_with_its_example_body(MainWindow window, string folder)
    {
        SwitchTo(window, folder);
        window.ShowToolWindow(ToolWindowIds.Endpoints);
        Ui.WaitFor(() => Titles(window).Contains("POST /nodes"),
            () => $"the route taking a list of itself, listed (listed: {string.Join(", ", Titles(window))}; the C# server {(window.CSharpService?.IsReady == true ? "ready" : "not ready")})",
            TimeSpan.FromMinutes(3));
        WebRoute nodes = Route(window, "POST /nodes");
        Assert.Equal(("Node", "[\n  []\n]"), (nodes.BodyType, Body(window, nodes)));
        WebRoute maps = Route(window, "POST /maps");
        Assert.Equal(("Map", "{\n  \"key\": {}\n}"), (maps.BodyType, Body(window, maps)));
    }

    /// <summary>Hides Endpoints, discards open tabs and switches the shared window to <paramref name="folder"/>.</summary>
    private static void SwitchTo(MainWindow window, string folder)
    {
        window.DockHost.Hide(ToolWindowIds.Endpoints);
        foreach (Passenger.App.Workspace.OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        Ui.SwitchFolder(window, folder, "the next routes folder to open");
    }

    /// <summary>A minimal API's MapGet, which ASP.NET's request delegate generator intercepts, shows a mark after its name
    /// with both kinds of hints off; the mark's card and the call's own hover name the interceptor (an agent reads it in the
    /// call's words), and Go to Declaration's click on the mark and Go to Interceptor at the call open the generated code at
    /// it, where a plain click places the caret. After a route written below, its mark leads to the interceptor its card names.</summary>
    private void A_call_the_request_delegate_generator_intercepts_is_marked_its_card_names_the_interceptor_and_a_click_goes_there()
    {
        string folder = TestFolders.Create("routes-intercepted-");
        // The request delegate generator intercepts the routes, the configuration binder's a generic Get<T>.
        void Intercepting(bool routes) => TestFolders.Write(folder, "Intercepted.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>",
            $"<EnableRequestDelegateGenerator>{(routes ? "true" : "false")}</EnableRequestDelegateGenerator>",
            "<EnableConfigurationBindingGenerator>true</EnableConfigurationBindingGenerator>",
            "<InterceptorsNamespaces>$(InterceptorsNamespaces);Louder</InterceptorsNamespaces>"));
        Intercepting(routes: true);
        // A call through ?., which ASP.NET's generators pass over, taken the place of by an interceptor written by hand.
        const string Quiet = """
            public class Greeter
            {
                public string Greet(string name) => name;

                public static string? Welcome(Greeter? greeter) => greeter?.Greet("there");
            }
            """;
        TestFolders.Write(folder, "Quiet.cs", Quiet);
        TestFolders.Write(folder, "Loud.cs", $$"""
            namespace System.Runtime.CompilerServices
            {
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                    }
                }
            }

            namespace Louder
            {
                public static class Loud
                {
                    {{Intercepts(Quiet, "Quiet.cs")}}
                    public static string Shout(this Greeter greeter, string name) => name.ToUpperInvariant();
                }
            }
            """);
        TestFolders.Write(folder, "Program.cs", """
            WebApplication app = WebApplication.CreateBuilder(args).Build();
            app.MapGet("/todos", () => "todo");
            app.Run();
            """);
        Restore.Run(folder);
        MainWindow window = Ui.OpenFolder(folder);
        (bool Types, bool Parameters, bool Interceptors) kept = (true, true, true);
        try
        {
            SettingsDialog settings = window.ShowSettings();
            Ui.Settle();
            settings.Change(s =>
            {
                kept = (s.TypeHints, s.ParameterHints, s.InterceptorHints);
                return s with { TypeHints = false, ParameterHints = false, InterceptorHints = true };
            });
            settings.Ok();
            Ui.Settle();
            string program = Path.Combine(folder, "Program.cs");
            window.OpenFile(program);
            CodeEditor editor = window.EditorArea.CodeEditor;
            int After(string text) => editor.Document.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal) + text.Length;
            InlayHint Mark(int count, int at)
            {
                Ui.WaitFor(() => editor.InlayHints.Count(h => h.Data is CSharpDocument.InterceptedCall) == count && editor.InlayHints.Any(h => h.Data is CSharpDocument.InterceptedCall && h.Offset == at),
                    () => $"{count} marks of intercepted calls, one after the name ending at {at} (hints: {string.Join(", ", editor.InlayHints.Select(h => $"'{h.Label}'@{h.Offset}"))})",
                    TimeSpan.FromMinutes(3));
                return editor.InlayHints.Single(h => h.Data is CSharpDocument.InterceptedCall && h.Offset == at);
            }
            double character = editor.PointOf(1).X - editor.PointOf(0).X;
            // Past the character a row's end allows a pointer, so a mark the row ends with is pointed at in its own room.
            Point On(int at) => editor.PointOf(at) + new Point(character * 1.5, editor.LineHeight / 2);
            string CardOf(Point point)
            {
                window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
                Ui.Settle();
                window.MouseMove(editor.TranslatePoint(point, window)!.Value, Avalonia.Input.RawInputModifiers.None);
                Ui.WaitFor(() => window.Assist.HoverText is not null, () => $"the card at {point} (text: {editor.Document.Snapshot}; marks: {string.Join(", ", editor.InlayHints.Select(h => $"'{h.Label}'@{h.Offset}"))})");
                string card = window.Assist.HoverText!;
                window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
                Ui.Settle();
                return card;
            }
            string Interceptor(string card) =>
                System.Text.RegularExpressions.Regex.Match(card, @"GeneratedRouteBuilderExtensionsCore\.(MapGet\d+)") is { Success: true } named ? named.Groups[1].Value
                    : throw new Xunit.Sdk.XunitException($"The card names no interceptor: {card}");
            void Landed(string method, string how, string file = "GeneratedRouteBuilderExtensions.g.cs") => LandedAt($@"\b{method}[<(]", how, file);
            void LandedAt(string declared, string how, string file = "GeneratedRouteBuilderExtensions.g.cs")
            {
                Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path.EndsWith(file, StringComparison.Ordinal) == true,
                    () => $"the interceptor's generated file, shown by {how} (shown: {window.EditorArea.ActiveFile?.Path})");
                CodeEditor generated = window.EditorArea.CodeEditor;
                Assert.True(generated.Document.IsReadOnly, "The generated code opened by " + how + " can be changed");
                string line = generated.Document.Snapshot.GetLineText(generated.CaretPosition.Line);
                Assert.Matches(declared, line);
                window.OpenFile(program);
                editor = window.EditorArea.CodeEditor;
            }
            // The card's names are links: the pointer goes from the mark onto the card, as a person's does, and clicks the one named.
            void ClickInCard(Point mark, string name)
            {
                window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
                Ui.Settle();
                Point on = editor.TranslatePoint(mark, window)!.Value;
                window.MouseMove(on, Avalonia.Input.RawInputModifiers.None);
                Ui.WaitFor(() => window.Assist.HoverCard is not null, () => $"the card of the mark at {mark}");
                Border card = window.Assist.HoverCard!;
                ColouredCode code = card.GetVisualDescendants().OfType<ColouredCode>().Single();
                SelectableTextBlock text = code.GetVisualDescendants().OfType<SelectableTextBlock>().Single();
                int start = code.Shown.IndexOf(name, StringComparison.Ordinal);
                Assert.True(start >= 0, $"The card's code [{code.Shown}] names no {name}");
                Point link = text.TextLayout.HitTestTextRange(start, name.Length).First().Translate(new Vector(text.Padding.Left, text.Padding.Top)).Center;
                Point edge = card.TranslatePoint(default, window)!.Value;
                window.MouseMove(new Point(on.X, edge.Y > on.Y ? edge.Y + 1 : edge.Y + card.Bounds.Height - 1), Avalonia.Input.RawInputModifiers.None);
                window.MouseMove(text.TranslatePoint(link, window)!.Value, Avalonia.Input.RawInputModifiers.None);
                Ui.Settle();
                Assert.True(window.Assist.HoverCard == card, $"The mark's card went as the pointer crossed onto it, so its {name} can never be clicked");
                Ui.Click(text, link);
            }

            int name = After("app.MapGet");
            InlayHint mark = Mark(1, name);
            Assert.True(mark is { ClickAction: AppActions.GoToDeclaration, Icon: not null, Label: "" }, $"The mark is {mark}, where it is an icon Go to Declaration's click follows");
            string first = CardOf(On(name));
            Assert.Contains(AssistWords.InterceptedBy.English, first, StringComparison.Ordinal);
            string method = Interceptor(first);
            string hover = CardOf(editor.PointOf(name - 2) + new Point(0, editor.LineHeight / 2));
            Assert.Equal(method, Interceptor(hover));
            ClickInCard(On(name), method);
            Landed(method, "a click on the interceptor's name in the mark's card");
            ClickInCard(On(name), "GeneratedRouteBuilderExtensionsCore");
            LandedAt(@"\bclass GeneratedRouteBuilderExtensionsCore\b", "a click on the interceptor's type in the mark's card");
            Ui.PlaceAfter(editor, "app.Map");
            string read = Ui.Await(window.Assist.WordsAtCaretAsync(CancellationToken.None), "the words at the call");
            Assert.Contains($"GeneratedRouteBuilderExtensionsCore.{method}(", read, StringComparison.Ordinal);

            Ui.Click(editor, On(name));
            Assert.True(window.EditorArea.ActiveFile?.Path == program && editor.Selections.Primary.Caret == name,
                $"A plain click on the mark went to {window.EditorArea.ActiveFile?.Path} at {editor.Selections.Primary.Caret}, where it places the caret at {name}");
            Avalonia.Input.RawInputModifiers declaration = Ui.Raw(window.Actions.Keymap.MouseShortcutsFor(AppActions.GoToDeclaration).First(g => g.Button == Avalonia.Input.MouseButton.Left).Modifiers);
            Ui.Click(editor, On(name), declaration);
            Landed(method, "Go to Declaration's click on the mark");
            // Go to Interceptor, as an agent's ide_action hears it: where it went, in the editor's line.
            Ui.PlaceAfter(editor, "app.Map");
            Hearing went = ActionWork.Hear();
            Assert.Null(window.Actions.Run(AppActions.GoToInterceptor)?.Shown);
            went.Ran();
            Ui.Await(went.DoneAsync(default), "Go to Interceptor's work to end");
            Assert.Equal((false, AssistWords.WentToInterceptor(Passenger.App.Navigation.FilePlace.Of(window.EditorArea.ActiveFile?.Path ?? program,
                window.EditorArea.CodeEditor.CaretPosition.Line)).English), (went.Outcome?.Failed, went.Outcome?.Said.English));
            Landed(method, "Go to Interceptor");
            // At a call nothing intercepts.
            Ui.PlaceAfter(editor, "app.Ru");
            Hearing heard = ActionWork.Hear();
            Assert.Null(window.Actions.Run(AppActions.GoToInterceptor)?.Shown);
            heard.Ran();
            Ui.Await(heard.DoneAsync(default), "Go to Interceptor's work to end");
            Assert.Equal((true, AssistWords.NoInterceptor.English), (heard.Outcome?.Failed, heard.Outcome?.Said.English));
            Assert.Equal(program, window.EditorArea.ActiveFile?.Path);

            // The marks are a kind of hint of their own, shown above with the type and parameter hints off: off, they go; on, they come back.
            void ShowInterceptors(bool shown)
            {
                SettingsDialog interceptors = window.ShowSettings();
                Ui.Settle();
                interceptors.Change(s => s with { InterceptorHints = shown });
                interceptors.Ok();
                Ui.Settle();
            }
            ShowInterceptors(false);
            Ui.WaitFor(() => !editor.InlayHints.Any(h => h.Data is CSharpDocument.InterceptedCall),
                () => $"no mark with interceptor hints off (hints: {string.Join(", ", editor.InlayHints.Select(h => $"'{h.Label}'@{h.Offset}"))})");
            ShowInterceptors(true);
            Mark(1, name);

            Typing.Replace(window, "app.Run();", "app.MapGet(\"/count/{n}\", (int n) => n + 1);\napp.Run();");
            int moved = After("app.MapGet(\"/count");
            moved -= "(\"/count".Length;
            Mark(2, moved);
            string added = Interceptor(CardOf(On(moved)));
            Assert.NotEqual(method, added);
            Ui.Click(editor, On(moved), declaration);
            Landed(added, "Go to Declaration's click on the mark of a route written since");

            Intercepting(routes: false);
            Ui.WaitFor(() => !editor.InlayHints.Any(h => h.Data is CSharpDocument.InterceptedCall),
                () => $"no mark once the project no longer intercepts its routes (hints: {string.Join(", ", editor.InlayHints.Select(h => $"'{h.Label}'@{h.Offset}"))})",
                TimeSpan.FromMinutes(3));
            Intercepting(routes: true);
            Mark(2, moved);
            string again = Interceptor(CardOf(On(moved)));
            Ui.Click(editor, On(moved), declaration);
            Landed(again, "Go to Declaration's click on a mark come back as the project intercepts again");

            // A route whose arguments go on the next line has its mark at the row's end; a generic call's stands after its type arguments.
            Typing.Replace(window, "app.Run();", "app.MapGet\n    (\"/wrapped\", () => 1);\nSettings? read = app.Configuration.Get<Settings>();\napp.Run();\n\nclass Settings\n{\n    public string? Name { get; set; }\n}");
            int wrapped = editor.Document.Snapshot.ToString().IndexOf("app.MapGet\n", StringComparison.Ordinal) + "app.MapGet".Length;
            int generic = After("Get<Settings>");
            Mark(4, wrapped);
            Mark(4, generic);
            string row = Interceptor(CardOf(On(wrapped)));
            Ui.Click(editor, On(wrapped), declaration);
            Landed(row, "Go to Declaration's click on the mark a row ends with");
            string binding = CardOf(On(generic));
            Assert.Contains(AssistWords.InterceptedBy.English, binding, StringComparison.Ordinal);
            string bound = System.Text.RegularExpressions.Regex.Match(binding.TrimEnd(), @"\.(\w+)$").Groups[1].Value;
            Ui.Click(editor, On(generic), declaration);
            Landed(bound, "Go to Declaration's click on a generic call's mark", file: ".g.cs");

            // Two calls on one line and one in a lambda each lead to their own interceptor.
            Typing.Replace(window, "app.Run();", "app.MapGet(\"/a/{a}\", (int a) => a); app.MapGet(\"/b/{b}\", (string b) => b);\nAction later = () => app.MapGet(\"/later/{on}\", (bool on) => on);\n"
                + "later();\napp.Run();");
            int Named(string route) => After($"app.MapGet(\"{route}") - $"(\"{route}".Length;
            HashSet<string> led = [];
            foreach (string route in (string[])["/a/", "/b/", "/later/"])
            {
                Mark(7, Named(route));
                string own = Interceptor(CardOf(On(Named(route))));
                Assert.True(led.Add(own), $"The mark of {route} names {own}, the interceptor of another call");
                Ui.Click(editor, On(Named(route)), declaration);
                Landed(own, $"Go to Declaration's click on the mark of {route}");
            }

            // A call through ?. has its mark too, which leads to an interceptor of the project's own code.
            window.OpenFile(Path.Combine(folder, "Quiet.cs"));
            editor = window.EditorArea.CodeEditor;
            int conditional = After("greeter?.Greet");
            Mark(1, conditional);
            Assert.Contains("Loud.Shout", CardOf(On(conditional)), StringComparison.Ordinal);
            Ui.Click(editor, On(conditional), declaration);
            Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path == Path.Combine(folder, "Loud.cs"),
                () => $"the interceptor's own file, shown by Go to Declaration's click on the mark of a call through ?. (shown: {window.EditorArea.ActiveFile?.Path})");
            Assert.Contains(" Shout(", window.EditorArea.CodeEditor.Document.Snapshot.GetLineText(window.EditorArea.CodeEditor.CaretPosition.Line), StringComparison.Ordinal);
            window.OpenFile(program);
            editor = window.EditorArea.CodeEditor;

            // A name that fills its row, with no space to wrap at: the row ends before the bracket, and the mark begins the next.
            string filling = "app" + new string('x', (int)((editor.Bounds.Width - editor.PointOf(0).X) / character) - ".MapGet".Length - 15 - "app".Length);
            Typing.Replace(window, "app.Run();", $"WebApplication {filling} = app;\n{filling}.MapGet(\"/{new string('r', 40)}\",(byte soft)=>soft);\napp.Run();");
            int atWrap = After(filling + ".MapGet");
            Mark(8, atWrap);
            Ui.Run(window, AppActions.SoftWrap);
            Ui.Settle();
            Assert.True(editor.PointOf(atWrap).Y > editor.PointOf(atWrap - 1).Y, "The row did not wrap before the call's bracket, so no mark stands at a wrap");
            string soft = Interceptor(CardOf(On(atWrap)));
            Assert.True(led.Add(soft), $"The mark at the wrap names {soft}, the interceptor of another call");
            Ui.Click(editor, On(atWrap), declaration);
            Landed(soft, "Go to Declaration's click on the mark at a soft wrap");
        }
        finally
        {
            SettingsDialog settings = window.ShowSettings();
            Ui.Settle();
            settings.Change(s => s with { TypeHints = kept.Types, ParameterHints = kept.Parameters, InterceptorHints = kept.Interceptors });
            settings.Ok();
            window.Close();
        }
    }

    /// <summary>The attribute that has a method take the place of the one call through <c>?.</c> of a file's code, as a
    /// generator is given it by the compiler.</summary>
    private static string Intercepts(string code, string path)
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        SyntaxTree tree = CSharpSyntaxTree.ParseText(code, path: path, cancellationToken: cancel);
        InvocationExpressionSyntax call = tree.GetRoot(cancel).DescendantNodes().OfType<InvocationExpressionSyntax>().Single(c => c.Expression is MemberBindingExpressionSyntax);
        return CSharpCompilation.Create("Intercepted", [tree]).GetSemanticModel(tree).GetInterceptableLocation(call, cancel)?.GetInterceptsLocationAttributeSyntax()
            ?? throw new Xunit.Sdk.XunitException($"The compiler lets nothing take the place of {call}");
    }

    /// <summary>Whether a request to the language server is a read of the routes.</summary>
    private static bool ReadsRoutes(object parameters) => parameters is Passenger.Lsp.RoslynExtension.DispatchWorkspaceMessageParams { MessageName: Handlers.WebRoutes };

    private static IReadOnlyList<string> Titles(MainWindow window) => [.. window.Endpoints.Routes.Select(RouteRequests.Title)];

    /// <summary>The JSON body a request of a route sends, as the C# server's extension shapes it when asked.</summary>
    private static string? Body(MainWindow window, WebRoute route) => Ui.Await(window.RouteBodyAsync(route), $"the body of {RouteRequests.Title(route)}");

    private static WebRoute Route(MainWindow window, string title) =>
        window.Endpoints.Routes.FirstOrDefault(r => RouteRequests.Title(r) == title) ?? throw new Xunit.Sdk.XunitException($"{title} is not listed: {string.Join(", ", Titles(window))}");

    private static int Line(Passenger.App.Workspace.OpenDocument document, string text)
    {
        int line = Array.FindIndex(document.Text.Snapshot.ToString().Split('\n'), l => l.Contains(text, StringComparison.Ordinal));
        Assert.True(line >= 0, $"No line has {text}");
        return line;
    }

    /// <summary>The menu of the icon beside a line of the file shown, opened by a click there.</summary>
    private static MenuItem[] GutterMenu(MainWindow window, int line)
    {
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        TextSnapshot text = editor.Document.Snapshot;
        editor.ScrollTo(new Vector(0, Math.Max(0, editor.ScrollOffset.Y + editor.PointOf(text.GetLineStart(line)).Y - editor.Bounds.Height / 3)));
        Ui.Settle();
        double x = Enumerable.Range(0, 400).First(x => editor.IsOnGutterColumn(editor.Gutter!.Marks, new Point(x, 0))) + 3;
        Ui.Click(editor, new Point(x, editor.PointOf(text.GetLineStart(line)).Y + editor.LineHeight / 2));
        return [.. Assert.IsType<MenuFlyout>(window.RouteMarkMenu).Items.OfType<MenuItem>()];
    }

    /// <summary>A web app of every kind of route, restored, its launch profile serving at the port given: minimal APIs (a
    /// group in a local, a group its convention keeps, a group mapped in a method of its own), API controllers (an area's
    /// too), Razor Pages with a named handler, a Blazor page and a SignalR hub.</summary>
    internal static string Shop(int port)
    {
        string folder = TestFolders.Create("routes-");
        WriteShop(folder, port);
        Restore.Run(folder);
        return folder;
    }

    /// <summary>The shop's files written into a folder: this class's and an agent's test of the routes (McpLanguagesTests).</summary>
    internal static void WriteShop(string folder, int port)
    {
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>", "<Nullable>enable</Nullable>"));
        WriteLaunchSettings(folder, port);
        TestFolders.Write(folder, "Program.cs", HeldPort.Gated("""
            using Shop;

            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Services.AddControllers();
            builder.Services.AddRazorPages();
            builder.Services.AddSignalR();
            builder.Services.AddSingleton<OrderBook>();
            WebApplication app = builder.Build();

            app.MapGet("/health", () => "ok");
            RouteGroupBuilder todos = app.MapGroup("/api/todos");
            todos.MapGet("/{id:int}", (int id) => new Todo(id, "Write tests", false));
            todos.MapPost("/", (Todo todo) => Results.Created($"/api/todos/{todo.Id}", todo));
            app.MapGroup("/admin").WithTags("admin").MapDelete("/cache", () => Results.NoContent());
            app.MapOrders();
            app.MapControllers();
            app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
            app.MapRazorPages();
            app.MapGroup("/live").MapHub<ChatHub>("/chat");
            app.Run();
            """));
        TestFolders.Write(folder, "Orders.cs", """
            namespace Shop;

            public static class Orders
            {
                public static void MapOrders(this IEndpointRouteBuilder app)
                {
                    RouteGroupBuilder orders = app.MapGroup("/orders");
                    orders.MapPut("/{id:guid}", Update);
                }

                // The registered service comes before the body, which ASP.NET Core takes from its services all the same.
                private static IResult Update(Guid id, OrderBook book, Order order, string? note) => Results.Ok(order);
            }

            public sealed class OrderBook
            {
                public List<Order> Kept { get; } = [];
            }

            public record Todo(int Id, string Title, bool Done);

            public record Order(string Customer, List<Line> Lines, Status Status);

            public record Line(string Product, int Quantity);

            public enum Status
            {
                Open,
                Shipped,
            }
            """);
        TestFolders.Write(folder, "ChatHub.cs", """
            using Microsoft.AspNetCore.SignalR;

            namespace Shop;

            public class ChatHub : Hub
            {
                public Task Send(string message) => Clients.All.SendAsync("said", message);
            }
            """);
        TestFolders.Write(folder, "Controllers/ProductsController.cs", """
            using Microsoft.AspNetCore.Mvc;

            namespace Shop.Controllers;

            [ApiController]
            [Route("api/[controller]")]
            public class ProductsController : ControllerBase
            {
                [HttpGet("{id}")]
                public ActionResult<Product> Get(int id, [FromQuery] bool details) => new Product(id, "Tea");

                [HttpPost]
                public IActionResult Create(Product product) => Ok(product);
            }

            [Area("Admin")]
            [Route("[area]/[controller]/[action]")]
            public class ReportsController : ControllerBase
            {
                [HttpGet]
                public string Daily() => "ok";
            }

            internal class ImportsController : ControllerBase
            {
                [HttpPost("api/import")]
                public IActionResult Import() => Ok();

                public void Helper() { }

                [NonAction, HttpGet("not-an-action")]
                public void Ignored() { }
            }

            // No route of its own: the conventional route's.
            public class HomeController : ControllerBase
            {
                public string About(int? id) => "about";

                [HttpPost]
                public string Save() => "saved";
            }

            public record Product(int Id, string Name);
            """);
        TestFolders.Write(folder, "Pages/Index.cshtml", "@page\n<h1>Shop</h1>\n");
        TestFolders.Write(folder, "Pages/Orders/Edit.cshtml", "@page \"{id:int}\"\n@model Shop.Pages.Orders.EditModel\n<h1>Order @Model.Id</h1>\n");
        TestFolders.Write(folder, "Pages/Orders/Edit.cshtml.cs", """
            using Microsoft.AspNetCore.Mvc;
            using Microsoft.AspNetCore.Mvc.RazorPages;

            namespace Shop.Pages.Orders;

            public class EditModel : PageModel
            {
                public int Id { get; set; }

                public void OnGet(int id) => Id = id;

                public IActionResult OnPostCancel(int id) => RedirectToPage("/Index");
            }
            """);
        TestFolders.Write(folder, "Components/Counter.razor", "@page \"/counter\"\n\n<h1>Counter</h1>\n");
    }

    private static void WriteLaunchSettings(string folder, int port) =>
        TestFolders.Write(folder, "Properties/launchSettings.json", $"{{\n  \"profiles\": {{\n    \"http\": {{ \"commandName\": \"Project\", \"applicationUrl\": \"http://127.0.0.1:{port}\", "
            + $"\"environmentVariables\": {{ {HeldPort.GateMember(HeldPort.GateIn(folder))} }} }}\n  }}\n}}\n");

    /// <summary>All seven folders for <see cref="WebRoutesTests"/> written up front and restored in parallel batches.</summary>
    public sealed class Prepared : IAsyncLifetime
    {
        private readonly List<string> owned = [];
        private readonly List<string[]> restoreGroups = [];

        public string Shop { get; }

        public string Grpc { get; }

        public string During { get; }

        public string Nodes { get; }

        public string Hosts { get; }

        public string Groups { get; }

        public string RunShop { get; }

        public Prepared()
        {
            Hosts = Make("route-hosts-");
            WriteHosts(Hosts);
            restoreGroups.Add([Path.Combine(Hosts, "First"), Path.Combine(Hosts, "Second"), Path.Combine(Hosts, "Harness")]);

            Groups = Make("route-groups-");
            WriteGroups(Groups);
            restoreGroups.Add([Path.Combine(Groups, "Web"), Path.Combine(Groups, "Other")]);

            Shop = Make("routes-");
            WriteShop(Shop, port: 5555);
            // A file of routes 20,000 lines long, and one as long that declares none: the lines one comment.
            string notes = $"/*\n{string.Concat(Enumerable.Range(0, 20_000).Select(i => $"The orders' notes, line {i}\n"))}*/\n";
            File.AppendAllText(Path.Combine(Shop, "Orders.cs"), notes);
            TestFolders.Write(Shop, "Notes.cs", "namespace Shop;\n\npublic static class Notes\n{\n}\n" + notes);
            restoreGroups.Add([Shop]);

            Grpc = Make("routes-grpc-");
            WriteGrpc(Grpc);
            if (HasGrpcPackages())
            {
                restoreGroups.Add([Grpc]);
            }

            During = Make("routes-during-");
            WriteDuring(During);
            restoreGroups.Add([Path.Combine(During, "Web")]);

            Nodes = Make("routes-nodes-");
            WriteNodes(Nodes);
            restoreGroups.Add([Nodes]);

            RunShop = Make("routes-run-");
            WriteShop(RunShop, port: 0);
            restoreGroups.Add([RunShop]);
        }

        public ValueTask InitializeAsync() => new(TestFolders.PrepareAsync(async () =>
        {
            CancellationToken cancel = TestContext.Current.CancellationToken;
            using SemaphoreSlim slots = new(4, 4);
            await Task.WhenAll(restoreGroups.Select(async group =>
            {
                await slots.WaitAsync(cancel);
                try
                {
                    foreach (string target in group)
                    {
                        await Restore.RunAsync(target);
                    }
                }
                finally
                {
                    slots.Release();
                }
            }));
        }, [.. owned]));

        public ValueTask DisposeAsync()
        {
            foreach (string folder in owned)
            {
                TestFolders.Delete(folder);
            }
            return ValueTask.CompletedTask;
        }

        private string Make(string prefix)
        {
            string folder = Passenger.Core.PathNames.Canonical(TestFolders.Unowned(prefix));
            owned.Add(folder);
            return folder;
        }

        private static bool HasGrpcPackages()
        {
            string cache = AvaloniaApp.Metadata("NuGetPackageRoot");
            return GrpcPackages.All(p => Directory.Exists(Path.Combine(cache, p.Id.ToLowerInvariant(), p.Version)));
        }

        private static void WriteGrpc(string folder)
        {
            TestFolders.Write(folder, "Greeter.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>").With(
                "  <ItemGroup>\n" + string.Concat(GrpcPackages.Select(p => $"    <PackageReference Include=\"{p.Id}\" Version=\"{p.Version}\" />\n"))
                + "    <Protobuf Include=\"Protos/greet.proto\" GrpcServices=\"Server\" />\n  </ItemGroup>\n"));
            TestFolders.Write(folder, "Protos/greet.proto", """
                syntax = "proto3";

                option csharp_namespace = "Greetings";

                package greet;

                service Greeter {
                  rpc SayHello (HelloRequest) returns (HelloReply);
                  rpc SayGoodbye (HelloRequest) returns (HelloReply);
                }

                message HelloRequest {
                  string name = 1;
                }

                message HelloReply {
                  string message = 1;
                }
                """);
            TestFolders.Write(folder, "GreeterService.cs", """
                using Grpc.Core;

                namespace Greetings;

                public class GreeterService : Greeter.GreeterBase
                {
                    public override Task<HelloReply> SayHello(HelloRequest request, ServerCallContext context) =>
                        Task.FromResult(new HelloReply { Message = "Hello " + request.Name });

                    public override Task<HelloReply> SayGoodbye(HelloRequest request, ServerCallContext context) =>
                        Task.FromResult(new HelloReply { Message = "Goodbye " + request.Name });
                }
                """);
            TestFolders.Write(folder, "Program.cs", """
                using Greetings;

                WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
                builder.Services.AddGrpc();
                WebApplication app = builder.Build();
                app.MapGroup("/rpc").MapGrpcService<GreeterService>();
                app.Run();
                """);
            AvaloniaApp.UseFeed(folder);
        }

        private static void WriteDuring(string folder)
        {
            TestFolders.Write(folder, "Web/Web.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>").With(
                "  <ItemGroup>\n    <Compile Include=\"../Shared/*.cs\" />\n  </ItemGroup>\n"));
            TestFolders.Write(folder, "Web/Program.cs",
                "using Web;\n\nWebApplication app = WebApplication.CreateBuilder(args).Build();\napp.MapGet(\"/health\", () => \"ok\");\napp.MapShared();\napp.Run();\n");
            TestFolders.Write(folder, "Shared/Names.cs", "namespace Web;\n\npublic static class Names\n{\n}\n");
        }

        private static void WriteNodes(string folder)
        {
            TestFolders.Write(folder, "Tree.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
            TestFolders.Write(folder, "Program.cs", """
                WebApplication app = WebApplication.CreateBuilder(args).Build();
                app.MapPost("/nodes", (Node node) => node.Count);
                app.MapPost("/maps", (Map map) => map.Count);
                app.Run();

                public class Node : List<Node>
                {
                }

                public class Map : Dictionary<string, Map>
                {
                }
                """);
        }

        private static void WriteHosts(string folder)
        {
            TestFolders.Write(folder, "Lib/Lib.csproj", TestProjects.Library()
                .With("  <ItemGroup><FrameworkReference Include=\"Microsoft.AspNetCore.App\" /></ItemGroup>\n"));
            MultiTargetedXamlTests.TargetBoth(
                Path.Combine(folder, "Lib", "Lib.csproj"),
                TestProjects.Framework,
                TestProjects.Framework,
                MultiTargetedXamlTests.Second);
            TestFolders.Write(folder, "Lib/Module.cs", """
                using Microsoft.AspNetCore.Builder;
                using Microsoft.AspNetCore.Mvc;
                using Microsoft.AspNetCore.Routing;

                public interface IModule { void Map(IEndpointRouteBuilder routes); }
                public sealed class Module : IModule
                {
                    public void Map(IEndpointRouteBuilder e)
                    {
                        e.MapGet("/items", () => "items");
                        Captured().MapGet("/ping", () => "ok");
                        Ignored(e.MapGroup("/wrong")).MapGet("/check", () => "ok");

                        RouteGroupBuilder Captured() => e.MapGroup("/captured");
                        RouteGroupBuilder Ignored(IEndpointRouteBuilder unused) => e.MapGroup("/right");
                    }
                }

                public sealed class Unregistered : IModule
                {
                    public void Map(IEndpointRouteBuilder e) => e.MapGet("/unused", () => "unused");
                }

                public abstract class OrdersBase : ControllerBase
                {
                    [HttpPost]
                    public abstract string Save();

                    [HttpPut("{id}/patch")]
                    public virtual string Update(int id) => "old";

                    [HttpGet("old")]
                    public virtual string List() => "old";

                    [NonAction]
                    public virtual string Helper() => "helper";

                    [HttpGet("hidden")]
                    public virtual string Hidden() => "hidden";
                }
                """);
            TestFolders.Write(folder, "Lib/OrdersController.cs", """
                using Microsoft.AspNetCore.Mvc;

                public abstract class OrdersMiddle : OrdersBase
                {
                    [HttpGet("middle")]
                    public override string Update(int id) => "middle";
                }

                [Route("orders")]
                public class OrdersController : OrdersMiddle
                {
                    public override string Save() => "save";
                    public override string Update(int id) => "update";
                    [HttpGet("list")]
                    public override string List() => "orders";
                    public override string Helper() => "helper";
                    [NonAction]
                    public override string Hidden() => "hidden";
                }
                """);
            string host = TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>")
                .With("  <ItemGroup><ProjectReference Include=\"../Lib/Lib.csproj\" /></ItemGroup>\n");
            foreach (string name in new[] { "First", "Second" })
            {
                TestFolders.Write(folder, $"{name}/{name}.csproj", host.Replace(
                    TestProjects.Framework,
                    MultiTargetedXamlTests.Second,
                    StringComparison.Ordinal));
                TestFolders.Write(folder, $"{name}/Program.cs", $$"""
                    var builder = WebApplication.CreateBuilder(args);
                    builder.Services.AddControllers();
                    var app = builder.Build();
                    app.MapGroup("/mvc").MapControllers();
                    IModule module = new Module();
                    module.Map(routes: app.MapGroup("/{{name}}"));
                    Local((IEndpointRouteBuilder)app).MapGet("/ping", () => "ok");
                    Configure(app, group => group.MapGet("/status", () => "ok"));
                    app.Run();

                    static RouteGroupBuilder Local(IEndpointRouteBuilder e) => e.MapGroup("/local");

                    static void Configure(IEndpointRouteBuilder e, Action<RouteGroupBuilder> configure)
                    {
                        configure(e.MapGroup("/callback"));
                    }

                    static class Endpoints
                    {
                        public static void Register(this WebApplication app) => app.MapGet("/root", () => "ok");
                    }
                    """);
            }
            TestFolders.Write(folder, "Harness/Harness.csproj", host.With("  <PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>\n"));
            TestFolders.Write(folder, "Harness/Program.cs", """
                var app = WebApplication.CreateBuilder(args).Build();
                app.MapControllers();
                app.MapGet("/test", () => "ok");
                """);
        }

        private static void WriteGroups(string folder)
        {
            string host = TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>")
                .With("  <ItemGroup><ProjectReference Include=\"../Catalog/Catalog.csproj\" /></ItemGroup>\n");
            string library = TestProjects.Library()
                .With("  <ItemGroup><FrameworkReference Include=\"Microsoft.AspNetCore.App\" /></ItemGroup>\n");
            TestFolders.Write(folder, "Groups/Groups.csproj", library);
            TestFolders.Write(folder, "Groups/Groups.cs", """
                using Microsoft.AspNetCore.Builder;
                using Microsoft.AspNetCore.Routing;

                public static class Groups
                {
                    public static void Configure(IEndpointRouteBuilder e, System.Action<RouteGroupBuilder> configure)
                    {
                        configure(e.MapGroup("/callback"));
                    }

                    public static RouteGroupBuilder VersionTwo(IEndpointRouteBuilder endpoints) => endpoints.MapGroup("/v2");
                }
                """);
            TestFolders.Write(folder, "Web/Web.csproj", host
                .With("  <ItemGroup><ProjectReference Include=\"../Groups/Groups.csproj\" /></ItemGroup>\n"));
            TestFolders.Write(folder, "Other/Other.csproj", host);
            TestFolders.Write(folder, "Other/Program.cs", """
                WebApplication app = WebApplication.CreateBuilder(args).Build();
                app.MapGroup("/other").MapCatalog();
                app.MapGroup(args[0]).MapOrders();
                app.Run();
                """);
            // A long chain of conventions still maps the same group.
            string conventions = string.Concat(Enumerable.Repeat(".RequireAuthorization()", 80));
            TestFolders.Write(folder, "Web/Program.cs", $$"""
                WebApplication app = WebApplication.CreateBuilder(args).Build();
                app.MapGet("/health", () => "ok");
                app.MapApi().MapCatalog();
                Groups.VersionTwo(app){{conventions}}.MapCatalog();
                Groups.Configure(app, group => group.MapGet("/status", () => "ok"));
                app.MapOrders();
                app.Replaced();
                ApiBase api = new Replacement();
                api.Group(app).MapGet("/unknown", () => "unknown");
                app.ReplaceByReference().MapGet("/unknown", () => "unknown");
                app.Swap(app.MapGroup("/swap")).MapGet("/unknown", () => "unknown");
                app.ChooseGroup(args.Length > 0).MapGet("/unknown", () => "unknown");
                app.Run();

                class ApiBase
                {
                    public virtual IEndpointRouteBuilder Group(IEndpointRouteBuilder routes) => routes;
                }

                class Replacement : ApiBase
                {
                    public override IEndpointRouteBuilder Group(IEndpointRouteBuilder routes) => routes.MapGroup("/nested");
                }

                static class Api
                {
                    public static RouteGroupBuilder MapApi(this IEndpointRouteBuilder endpoints)
                    {
                        var api = endpoints.MapGroup("/api").RequireAuthorization();
                        api.MapGet("/session", () => "session");
                        return api;
                    }

                    public static void OtherHost(IEndpointRouteBuilder endpoints) => endpoints.MapApi();

                    public static void Replaced(this IEndpointRouteBuilder endpoints)
                    {
                        endpoints = endpoints.MapGroup("/nested");
                        endpoints.MapGet("/changed", () => "changed");
                    }

                    public static IEndpointRouteBuilder ReplaceByReference(this IEndpointRouteBuilder endpoints)
                    {
                        Replace(out endpoints, endpoints.MapGroup("/nested"));
                        return endpoints;
                    }

                    private static void Replace(out IEndpointRouteBuilder builder, IEndpointRouteBuilder replacement) =>
                        builder = replacement;

                    public static IEndpointRouteBuilder Swap(this IEndpointRouteBuilder self, IEndpointRouteBuilder other)
                    {
                        (self, other) = (other, self);
                        return self;
                    }

                    public static IEndpointRouteBuilder ChooseGroup(this IEndpointRouteBuilder endpoints, bool nested)
                    {
                        if (nested)
                        {
                            return endpoints.MapGroup("/nested");
                        }
                        return endpoints;
                    }
                }
                """);
            TestFolders.Write(folder, "Catalog/Catalog.csproj", library);
            TestFolders.Write(folder, "Catalog/Catalog.cs", """
                using Microsoft.AspNetCore.Builder;
                using Microsoft.AspNetCore.Routing;

                public static class Catalog
                {
                    public record Order(int Quantity);

                    public static void MapOrders(this IEndpointRouteBuilder endpoints) =>
                        endpoints.MapPost("/orders", (Order order) => order.Quantity);

                    public static void MapCatalog(this IEndpointRouteBuilder endpoints) =>
                        endpoints.MapGroup("/items").MapList().MapDetails();

                    private static IEndpointRouteBuilder MapList(this IEndpointRouteBuilder items)
                    {
                        items.MapGet("", () => { return "items"; });
                        return items;
                    }

                    private static void MapDetails(this IEndpointRouteBuilder items) =>
                        items.MapGet("/{id:int}", (int id) => id);
                }
                """);
        }
    }
}
