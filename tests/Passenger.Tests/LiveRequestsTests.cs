using System.Net.Http;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Endpoints;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Profiler;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The Requests window: a web app on EF Core and SQLite that Run runs, followed while the window shows with no
/// change to the app, lists each request it serves with its status, the route of the folder's code it reached and the SQL
/// commands it issued, a command run again and again for one request marked (an N+1), a value its Password column takes
/// as dots; a request opens at its handler, one that failed where its exception was thrown. A step debugs a web app
/// through the window, so the class runs alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class LiveRequestsTests(LiveRequestsFixture fixture) : IClassFixture<LiveRequestsFixture>
{
    internal const string Program = """
        using Microsoft.EntityFrameworkCore;

        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.Services.AddDbContext<Shop>(options => options.UseSqlite("Data Source=" + Path.Combine(AppContext.BaseDirectory, "shop.db")).EnableSensitiveDataLogging());
        WebApplication app = builder.Build();
        using (IServiceScope scope = app.Services.CreateScope())
        {
            Shop made = scope.ServiceProvider.GetRequiredService<Shop>();
            made.Database.EnsureDeleted();
            made.Database.EnsureCreated();
            made.Orders.AddRange(new Order { Customer = "Ada" }, new Order { Customer = "Grace" }, new Order { Customer = "Linus" });
            made.SaveChanges();
        }

        app.Use(async (context, next) =>
        {
            app.Logger.LogWarning("Serving {Path}", context.Request.Path);
            await next();
        });
        app.MapGet("/orders/{id:int}", (int id, Shop db) => db.Orders.Single(o => o.Id == id).Customer);
        app.MapGet("/orders", (Shop db) => string.Join(", ", db.Orders.ToList().Select(o => $"{o.Customer}: {db.Lines.Count(l => l.OrderId == o.Id)}")));
        app.MapGet("/sign-in/{name}", (string name, Shop db) =>
        {
            // Held over a second, so its time is said in thousands.
            Thread.Sleep(1100);
            string password = name + "-secret";
            return db.Orders.Any(o => o.Customer == password) ? "in" : "out";
        });
        app.MapGet("/sign-up/{name}", (string name, Shop db) =>
        {
            Customer customer = new() { Name = name, Password = name + "-first" };
            db.Customers.Add(customer);
            db.SaveChanges();
            customer.Password = name + "-second";
            db.SaveChanges();
            string kept = name + "-second";
            return db.Customers.Count(c => c.Password == kept) == 1 ? "signed up" : "lost";
        });
        app.MapGet("/boom", Fail);
        app.Run();

        static string Fail() => throw new InvalidOperationException("No orders today");

        public class Shop(DbContextOptions<Shop> options) : DbContext(options)
        {
            public DbSet<Order> Orders => Set<Order>();

            public DbSet<Line> Lines => Set<Line>();

            public DbSet<Customer> Customers => Set<Customer>();
        }

        public class Customer
        {
            public int Id { get; set; }

            public string Name { get; set; } = "";

            public string Password { get; set; } = "";
        }

        public class Order
        {
            public int Id { get; set; }

            public string Customer { get; set; } = "";
        }

        public class Line
        {
            public int Id { get; set; }

            public int OrderId { get; set; }
        }
        """;

    /// <summary>The Requests window lists a running app's requests with their routes and commands and opens their
    /// handlers, each request of one trace with its own commands; a runtime that takes no session is said and asked no
    /// more, nor is one the window stopped looking at; it follows a web app Run runs in the terminal and one Debug
    /// launches; a thousand requests scroll on rows made once, and a request heard costs what it changed.</summary>
    [AvaloniaFact]
    public void The_Requests_window_lists_a_running_apps_requests_while_someone_looks_and_costs_what_each_changed()
    {
        Flow.StepApart("the requests window lists the running app's requests with their routes and commands and opens their handlers", () => new LiveRequestsTests(fixture), t =>
        {
            t.The_requests_window_lists_the_running_apps_requests_with_their_routes_and_commands_and_opens_their_handlers();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("two requests of one trace served at once each list only their own commands", () => new LiveRequestsTests(fixture), t =>
        {
            t.Two_requests_of_one_trace_served_at_once_each_list_only_their_own_commands();
            OpenWindows.CloseAll();
        });
        Quiet_program_steps();
        Flow.StepApart("the requests window follows a web app Run runs in the terminal", () => new LiveRequestsTests(fixture), t =>
        {
            t.The_requests_window_follows_a_web_app_Run_runs_in_the_terminal();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("the requests window follows each web app of a run of several", () => new LiveRequestsTests(fixture), t =>
        {
            t.The_requests_window_follows_each_web_app_of_a_run_of_several();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("the requests window follows a web app Debug launches as it follows Run's", () => new LiveRequestsDebuggingTests(fixture), t =>
        {
            t.A_debugged_apps_requests_are_followed_as_a_run_ones_are();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("a scroll step down a thousand requests a running app answered hands the rows other requests never making one again", () => new LiveRequestsTests(fixture), t =>
        {
            t.A_scroll_step_down_a_thousand_requests_a_running_app_answered_hands_the_rows_other_requests_never_making_one_again();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("a request heard costs the window what it changed however many are listed", () => new LiveRequestsTests(fixture), t =>
        {
            t.A_request_heard_costs_the_window_what_it_changed_however_many_are_listed();
            OpenWindows.CloseAll();
        });
    }

    private void The_requests_window_lists_the_running_apps_requests_with_their_routes_and_commands_and_opens_their_handlers()
    {
        fixture.Reset();
        using HeldPort port = new();
        string gateFolder = TestFolders.Create("requests-gate-");
        string gate = HeldPort.GateIn(gateFolder);
        MainWindow window = fixture.Open(file: null);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Requests);
            Ui.WaitFor(() => window.Session.Routes.All.Count == 5, "the app's five routes, read from its code", TimeSpan.FromMinutes(3));
            ConfigureHttp(window, "Shop: http", port.Port, gate);
            Ui.Launched(window, window.RunAsync(), "the shop to start", TimeSpan.FromMinutes(2));
            port.LetGo(gate);
            Ui.WaitFor(() => window.BottomPanel.Run.Document.Snapshot.ToString().Contains("Now listening on:", StringComparison.Ordinal), "the shop to listen",
                TimeSpan.FromMinutes(2));
            try
            {
                Ui.WaitFor(() => window.RequestLog.Following.English.StartsWith("Following", StringComparison.Ordinal) && window.RequestLog.Following.English.Contains("process", StringComparison.Ordinal),
                    "the Requests window to follow the shop", TimeSpan.FromMinutes(1));
            }
            catch (TimeoutException)
            {
                throw new Xunit.Sdk.XunitException($"The Requests window did not follow the running shop; it says: {window.RequestLog.Following}");
            }

            // With none come yet, the list leads to the app it follows.
            Assert.Equal([$"http://127.0.0.1:{port.Port}/"], (window.RequestLog.Addresses ?? []).Select(address => address.ToString()));
            Ui.Settle();
            Assert.Contains(window.Requests.GetVisualDescendants().OfType<EmptyState>().SelectMany(empty => empty.GetVisualDescendants().OfType<Button>()),
                link => link.IsEffectivelyVisible && link.Content as string == $"http://127.0.0.1:{port.Port}/");

            using (HttpClient client = new())
            {
                Assert.Equal("Grace", Get(client, $"http://127.0.0.1:{port.Port}/orders/2"));
                Assert.Equal("Ada: 0, Grace: 0, Linus: 0", Get(client, $"http://127.0.0.1:{port.Port}/orders"));
                Assert.Equal("out", Get(client, $"http://127.0.0.1:{port.Port}/sign-in/ada?token=ada-query-secret&page=1"));
                Assert.Equal("signed up", Get(client, $"http://127.0.0.1:{port.Port}/sign-up/ada"));
                HttpResponseMessage failed = Asked(() => client.GetAsync($"http://127.0.0.1:{port.Port}/boom"), "the shop's answer at /boom");
                Assert.Equal(500, (int)failed.StatusCode);
            }
            try
            {
                Ui.WaitFor(() => window.RequestLog.Requests.Count(r => r.Status is not null) == 5 && window.RequestLog.Requests.Sum(r => r.Commands.Count) == 9,
                    "the five requests, listed as they ended, with their nine commands", TimeSpan.FromSeconds(30));
            }
            catch (TimeoutException)
            {
                throw new Xunit.Sdk.XunitException($"The requests were not all listed: [{string.Join("; ", window.RequestLog.Requests.Select(r => $"{r.Method} {r.Path} status {r.Status}, {r.Commands.Count} commands"))}], "
                    + $"the window says: {window.RequestLog.Following}");
            }

            LiveRequest one = window.RequestLog.Requests.Single(r => r.Path == "/orders/2");
            Assert.Equal(("GET", 200, "GET /orders/{id:int}"), (one.Method, one.Status, one.Route is { } route ? RouteRequests.Title(route) : null));
            LiveCommand read = Assert.Single(one.Commands);
            Assert.Contains("FROM \"Orders\"", read.Text, StringComparison.Ordinal);
            Assert.Equal(2, read.Reads);
            // The app logs its parameters' values (EF's sensitive data logging): shown, but a secret's never in the clear.
            Ui.WaitFor(() => read.Parameters is not null, "the command's parameters, from EF Core's log of it");
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(read.Parameters!, @"^@\w*id\w*='2'"), $"{read.Parameters}; the console: {string.Join(" | ", window.BottomPanel.Run.Document.Snapshot.ToString().Split('\n').Where(l => l.Contains("Parameters", StringComparison.Ordinal)))}");
            LiveCommand signIn = Assert.Single(window.RequestLog.Requests.Single(r => r.Path == "/sign-in/ada").Commands);
            Ui.WaitFor(() => signIn.Parameters is not null, "the sign-in's parameters");
            Assert.Matches(@"^@\w*password\w*='" + Passenger.App.Containers.ContainerSecrets.Masked + "'", signIn.Parameters);
            Assert.DoesNotContain("ada-secret", signIn.Parameters, StringComparison.Ordinal);
            Assert.DoesNotContain("ada-secret", window.Requests.Rows.OfType<RequestsView.CommandRow>().Select(r => r.Command.Text + r.Command.Parameters).Aggregate(string.Empty, string.Concat), StringComparison.Ordinal);
            // A query part named as a secret's is listed as dots, the rest of the query as sent.
            Assert.Equal($"?token={Passenger.App.Containers.ContainerSecrets.Masked}&page=1", window.RequestLog.Requests.Single(r => r.Path == "/sign-in/ada").Query);
            Assert.False(one.HasRepeats, "A request that ran one command was marked as an N+1");
            // A request's time is said in the IDE's digits, thousands set apart.
            string time = RequestTime(window, window.RequestLog.Requests.Single(r => r.Path == "/sign-in/ada"));
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(time, @"^200  \d,\d{3} ms$"), $"The sign-in, over a second, is said as \"{time}\", not as the IDE says a number");

            // EF's @p0, @p1… name no column: a value is masked by the column its command's text has it fill or meet.
            LiveRequest signUp = window.RequestLog.Requests.Single(r => r.Path == "/sign-up/ada");
            Assert.Equal(["INSERT", "UPDATE", "SELECT"], signUp.Commands.Select(c => c.Text.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[0]));
            Ui.WaitFor(() => signUp.Commands.All(c => c.Parameters is not null), () => $"the sign-up's parameters, from EF Core's logs of its commands: "
                + $"[{string.Join(" | ", signUp.Commands.Select(c => $"{c.Text} => {c.Parameters ?? "none"}"))}]; the console: "
                + string.Join(" | ", window.BottomPanel.Run.Document.Snapshot.ToString().Split('\n').Where(l => l.Contains("Parameters", StringComparison.Ordinal) || l.Contains("Customers", StringComparison.Ordinal))));
            Assert.Contains("='ada'", signUp.Commands[0].Parameters, StringComparison.Ordinal);
            string[] tips = CommandTips(window, signUp);
            Assert.Equal(3, tips.Length);
            foreach (string said in (string[])[.. signUp.Commands.Select(c => c.Parameters!), .. tips])
            {
                Assert.True(said.Contains($"='{Passenger.App.Containers.ContainerSecrets.Masked}'", StringComparison.Ordinal)
                    && !said.Contains("ada-first", StringComparison.Ordinal) && !said.Contains("ada-second", StringComparison.Ordinal),
                    $"A value of the Password column shows in the clear, or not as dots: {said}");
            }

            // The orders' list counts each order's lines with a command of its own: the same text three times, an N+1.
            LiveRequest all = window.RequestLog.Requests.Single(r => r.Path == "/orders");
            Assert.Equal(4, all.Commands.Count);
            Assert.True(all.HasRepeats, "The request that ran one command for each order was not marked as an N+1");
            Assert.Equal([false, true, true, true], all.Commands.Select(c => c.Repeated));
            Assert.Equal(3, all.Commands[1].Runs);
            Assert.Equal(["/boom", "/sign-up/ada", "/sign-in/ada", "/orders", "/orders/2"], window.Requests.Rows.OfType<LiveRequest>().Select(r => r.Path));

            LiveRequest boom = window.RequestLog.Requests.Single(r => r.Path == "/boom");
            Assert.Equal(500, boom.Status);
            Assert.Contains("No orders today", boom.Error, StringComparison.Ordinal);
            // Chosen, it shows its exception, the place that threw a link, and what the app logged while it ran, none of another's.
            window.Requests.Choose(boom);
            Ui.Settle();
            ThrownView thrown = Assert.Single(window.Requests.Details.GetVisualDescendants().OfType<ThrownView>());
            Ui.WaitFor(() => thrown.Trace!.FrameLinks.Count > 0, "a link to where the exception was thrown");
            Ui.WaitFor(() => boom.Messages.Any(m => m.Level == 3), "the warning the app logged as it served /boom");
            Assert.Equal(["Serving /boom"], boom.Messages.Where(m => m.Level == 3).Select(m => m.Text));
            Assert.Equal($"http://127.0.0.1:{port.Port}/boom", boom.Url);
            Ui.Click(thrown.Trace!.FrameLinks[0]);
            Ui.WaitFor(() => window.EditorArea.Active?.Path.EndsWith("Program.cs", StringComparison.Ordinal) == true
                && window.EditorArea.CodeEditor.CaretPosition.Line == LineOf("static string Fail()"), "the line that threw, opened from the trace");

            // Sent again from its row's menu, a request with nothing but its address goes at once.
            window.Requests.Choose(one);
            ListBox listed = window.Requests.GetVisualDescendants().OfType<ListBox>().Single(list => list.ItemCount == window.Requests.Rows.Count);
            Ui.RightClick(listed.GetVisualDescendants().OfType<TextBlock>().First(text => text.IsEffectivelyVisible && text.Text == "/orders/2").FindAncestorOfType<ListBoxItem>()!);
            Ui.Choose(listed.ContextMenu, EndpointWords.SendAgain.Shown);
            Ui.WaitFor(() => window.RequestLog.Requests.Count(r => r is { Path: "/orders/2", Status: 200 }) == 2, () => $"the request sent again ({window.Status})", TimeSpan.FromMinutes(1));

            window.Requests.Open(one);
            Ui.WaitFor(() => window.EditorArea.Active?.Path.EndsWith("Program.cs", StringComparison.Ordinal) == true
                && window.EditorArea.CodeEditor.CaretPosition.Line == LineOf("app.MapGet(\"/orders/{id:int}\""), "the order's handler, opened");
            window.Requests.Open(boom);
            Ui.WaitFor(() => window.EditorArea.CodeEditor.CaretPosition.Line == LineOf("static string Fail()"), "the line that threw, opened");
            window.Requests.Open(window.Requests.Rows.OfType<RequestsView.CommandRow>().First(r => r.Request == one));
            Ui.WaitFor(() => window.EditorArea.Active?.Path.EndsWith(".sql", StringComparison.Ordinal) == true, "the command's text, opened in a tab");
            Assert.Equal($"-- {read.Parameters}\n{read.Text}", window.EditorArea.CodeEditor.Document.Snapshot.ToString());
            Assert.True(window.EditorArea.CodeEditor.IsReadOnly, "A command's text opened as something to edit");
            LiveCommand insert = signUp.Commands[0];
            window.Requests.Open(window.Requests.Rows.OfType<RequestsView.CommandRow>().Single(r => r.Command == insert));
            Ui.WaitFor(() => window.EditorArea.CodeEditor.Document.Snapshot.ToString().StartsWith("-- ", StringComparison.Ordinal)
                && window.EditorArea.CodeEditor.Document.Snapshot.ToString().Contains("INSERT", StringComparison.Ordinal), "the sign-up's INSERT, opened in a tab");
            string opened = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
            Assert.Equal($"-- {insert.Parameters}\n{insert.Text}", opened);
            Assert.DoesNotContain("ada-first", opened, StringComparison.Ordinal);

            // A command opens in a console of the database its connection told it ran on, the shop's file, listed in Database.
            Assert.Equal("shop.db", Path.GetFileName(read.Database?.Source));
            window.Requests.Choose(window.Requests.Rows.OfType<RequestsView.CommandRow>().First(r => r.Request == one));
            Assert.True(window.Perform(AppActions.RequestsCommandConsole), $"Open Command in Query Console did not run: {window.Status}");
            Ui.WaitFor(() => window.EditorArea.Active is { } console && window.Database.ConsoleOf(console.Path) is { Connection: { } id }
                && window.Database.Find(id) is { Kind: Passenger.App.Database.DatabaseKind.Sqlite, Database: "shop.db" }
                && console.Text.Snapshot.ToString().Contains(read.Text.TrimEnd(), StringComparison.Ordinal), () => $"the command in a console of shop.db ({window.Status}; {window.Database.Said})");
            Assert.Contains(window.Database.Sources, s => s.Found is { } found && found.StartsWith("used by ", StringComparison.Ordinal) && found.EndsWith("'s requests", StringComparison.Ordinal));
            Assert.Contains($"-- {read.Parameters}\n{read.Text.TrimEnd()}", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the shop to stop");
            window.Close();
            TestFolders.Delete(gateFolder);
        }
    }

    /// <summary>Two requests of one trace (a page's two calls carrying its trace on) served at once by one app, each running
    /// a query of its own, each list only their own command: a command is tied to the request whose activity it ran under,
    /// not to the trace's latest.</summary>
    private void Two_requests_of_one_trace_served_at_once_each_list_only_their_own_commands()
    {
        using HeldPort port = new();
        string gateFolder = TestFolders.Create("requests-pair-gate-");
        string gate = HeldPort.GateIn(gateFolder);
        MainWindow window = Ui.OpenFolder(fixture.PairedFolder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Requests);
            ConfigureHttp(window, "Shop: http", port.Port, gate);
            Ui.Launched(window, window.RunAsync(), "the shop to start", TimeSpan.FromMinutes(2));
            port.LetGo(gate);
            Ui.WaitFor(() => window.BottomPanel.Run.Document.Snapshot.ToString().Contains("Now listening on:", StringComparison.Ordinal), "the shop to listen",
                TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.RequestLog.Following.English.StartsWith("Following", StringComparison.Ordinal) && window.RequestLog.Following.English.Contains("process", StringComparison.Ordinal),
                () => $"the Requests window to follow the shop; it says: {window.RequestLog.Following}", TimeSpan.FromMinutes(1));

            using HttpClient client = new();
            string[] answers = Asked(() => Task.WhenAll(Traced(client, port.Port, "orders"), Traced(client, port.Port, "customers")), "the shop's answers to the two requests");
            Assert.Equal(["3 orders", "0 customers"], answers);
            LiveRequest[] Pair() => [.. window.RequestLog.Requests.Where(r => r.Path.StartsWith("/pair/", StringComparison.Ordinal))];
            Ui.WaitFor(() => Pair().Count(r => r.Status is not null) == 2 && Pair().Sum(r => r.Commands.Count) == 2,
                () => $"the two requests, listed as they ended, with their two commands: [{string.Join("; ", Pair().Select(r => $"{r.Path} status {r.Status}: {string.Join(" | ", r.Commands.Select(c => c.Text))}"))}]",
                TimeSpan.FromSeconds(30));
            LiveRequest orders = Pair().Single(r => r.Path == "/pair/orders");
            LiveRequest customers = Pair().Single(r => r.Path == "/pair/customers");
            Assert.True(orders.Trace.Length > 0 && orders.Trace == customers.Trace, $"The two requests are not of one trace: {orders.Trace} and {customers.Trace}");
            Assert.Contains("FROM \"Orders\"", Assert.Single(orders.Commands).Text, StringComparison.Ordinal);
            Assert.Contains("FROM \"Customers\"", Assert.Single(customers.Commands).Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the shop to stop");
            window.Close();
            TestFolders.Delete(gateFolder);
        }

        // Both carry one trace, as a page's calls carry the page's on.
        static async Task<string> Traced(HttpClient client, int port, string side)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, $"http://127.0.0.1:{port}/pair/{side}");
            request.Headers.Add("traceparent", "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01");
            using HttpResponseMessage answer = await client.SendAsync(request);
            return await answer.Content.ReadAsStringAsync();
        }
    }

    /// <summary>A route whose two requests wait for each other before each runs its own query, so they are served at once.</summary>
    internal const string Paired = """
        app.MapGet("/pair/{side}", async (string side, Shop db) =>
        {
            if (Interlocked.Increment(ref Pair.Arrived) == 2)
            {
                Pair.Both.TrySetResult();
            }
            await Pair.Both.Task.WaitAsync(TimeSpan.FromSeconds(30));
            return side == "orders" ? $"{await db.Orders.CountAsync()} orders" : $"{await db.Customers.CountAsync()} customers";
        });
        app.MapGet("/boom", Fail);
        """;

    internal const string PairedTypes = """

        static class Pair
        {
            public static int Arrived;

            public static readonly TaskCompletionSource Both = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        """;

    /// <summary>Runs the two silent-port steps on one running Quiet process and window: hiding Requests first, then
    /// letting the session timeout expire and report itself.</summary>
    private void Quiet_program_steps()
    {
        MainWindow window = Ui.OpenFolder(fixture.QuietFolder, languageServer: false);
        try
        {
            int program = RunQuiet(window);
            Flow.Step("a start the window stops looking at asks the program nothing more", () =>
            {
                using SilentPort port = new(program);
                window.ShowToolWindow(ToolWindowIds.Requests);
                Ui.PumpUntil(() => port.AskedHere.Count > 0, "the window's start to reach the silent port", TimeSpan.FromSeconds(30));
                window.DockHost.Hide(ToolWindowIds.Requests);
                string hidden = $"hidden at {port.Time}";
                Ui.Settle();
                Assert.Equal(string.Empty, window.RequestLog.Following.English);
                Assert.True(port.TakenHere == 1, $"The window's start was to be all this process asked of the port, where it made {port.TakenHere} connections. "
                    + $"The window was {hidden} and quiet by {port.Time}; the port took {port.Account()}");
            });
            Flow.Step("a program whose runtime takes no session is said to and asked no more", () =>
            {
                using SilentPort port = new(program);
                window.ShowToolWindow(ToolWindowIds.Requests);
                string began = $"began at {port.Time} saying \"{window.RequestLog.Following}\"";
                Ui.WaitFor(() => window.RequestLog.Following.English.StartsWith("Its requests could not be followed: its runtime took no session in ", StringComparison.Ordinal),
                    () => $"the window to say the program's runtime took no session (it says {window.RequestLog.Following}; the port took {port.Account()})",
                    TimeSpan.FromMinutes(1));
                string said = $"said so by {port.Time}";
                Ui.Settle();
                if (port.TakenFromElsewhere)
                {
                    TestContext.Current.TestOutputHelper?.WriteLine($"Other processes reached the silent port too: {port.Account()}");
                }
                Assert.True(port.TakenHere == 2, $"The window's start and its account of the port were to be the two connections this process made to it, where it made "
                    + $"{port.TakenHere}. The window {began}, {said} and was quiet by {port.Time}; the port took {port.Account()}");
            });
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the program to stop");
            window.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>Runs the quiet program, giving its process once it is up and its own diagnostic port is open.</summary>
    private static int RunQuiet(MainWindow window)
    {
        Assert.True(window.SelectConfiguration("Quiet: quiet"), $"No configuration Quiet: quiet among {string.Join(", ", window.Configurations.Select(c => c.Name))}");
        Ui.Launched(window, window.RunAsync(), "the program to start", TimeSpan.FromMinutes(2));
        Ui.WaitFor(() => window.BottomPanel.Run.Document.Snapshot.ToString().Contains("The quiet program is up", StringComparison.Ordinal), "the program to say it is up",
            TimeSpan.FromMinutes(2));
        int program = window.Runner.ProcessId ?? throw new Xunit.Sdk.XunitException("Run's program has no process");
        Ui.WaitFor(() => Microsoft.Diagnostics.NETCore.Client.DiagnosticsClient.GetPublishedProcesses().Contains(program), "the program's diagnostic port to open",
            TimeSpan.FromSeconds(30));
        return program;
    }

    /// <summary>A web app whose configuration runs it in the terminal has its requests followed as one in the Run console
    /// does: Run's program is the same wherever it runs.</summary>
    private void The_requests_window_follows_a_web_app_Run_runs_in_the_terminal()
    {
        fixture.Reset();
        using HeldPort port = new();
        string gateFolder = TestFolders.Create("requests-terminal-gate-");
        string gate = HeldPort.GateIn(gateFolder);
        MainWindow window = fixture.Open(file: null, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Requests);
            ConfigureHttp(window, "Shop: http", port.Port, gate, name: "Shop in the terminal", console: ConsoleKind.Terminal);
            Ui.Launched(window, window.RunAsync(), "the shop to start in the terminal", TimeSpan.FromMinutes(2));
            port.LetGo(gate);
            Assert.True(window.RunInTerminal is { IsRunning: true }, "The shop does not run in the terminal");
            using HttpClient client = new();
            Ui.WaitFor(() => Answers(client, $"http://127.0.0.1:{port.Port}/orders/2"), "the shop to listen", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.RequestLog.Following.English.StartsWith("Following", StringComparison.Ordinal) && window.RequestLog.Following.English.Contains("process", StringComparison.Ordinal),
                () => $"the Requests window to follow the shop in the terminal; it says: {window.RequestLog.Following}", TimeSpan.FromMinutes(1));
            Assert.Equal("Grace", Get(client, $"http://127.0.0.1:{port.Port}/orders/2"));
            Ui.WaitFor(() => window.RequestLog.Requests.Any(r => r.Path == "/orders/2" && r.Status == 200),
                () => $"the request, listed as it ended: [{string.Join("; ", window.RequestLog.Requests.Select(r => $"{r.Method} {r.Path} {r.Status}"))}]", TimeSpan.FromSeconds(30));
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => window.RunInTerminal is not { IsRunning: true }, "the shop to stop");
            window.Close();
            TestFolders.Delete(gateFolder);
        }

        static bool Answers(HttpClient client, string url)
        {
            try
            {
                return Asked(() => client.GetAsync(url), $"the shop's answer at {url}").IsSuccessStatusCode;
            }
            catch (HttpRequestException)
            {
                return false;
            }
        }
    }

    /// <summary>A run of several web apps, each in a tab of its own, has the requests of each followed under its own name.</summary>
    private void The_requests_window_follows_each_web_app_of_a_run_of_several()
    {
        using HeldPort first = new(), second = new();
        string gates = TestFolders.Create("requests-several-gate-");
        (string Name, HeldPort Port, string Gate)[] apps = [("first", first, Path.Combine(gates, "first")), ("second", second, Path.Combine(gates, "second"))];
        MainWindow window = Ui.OpenFolder(fixture.CounterFolder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Requests);
            string project = window.Configurations.FirstOrDefault(c => c.Name == "Counter: http")?.Project ?? throw new Xunit.Sdk.XunitException("No configuration of the app was found");
            window.Session.Configurations.SetOwnRuns([new RunConfiguration
            {
                Name = "Several",
                Kind = RunKind.Projects,
                Starts = [.. apps.Select(app => new RunPart(project, ProjectLaunchAction.Start, string.Empty)
                {
                    Name = app.Name,
                    Environment = new Dictionary<string, string>
                    {
                        [AspNetCoreVariables.Urls] = $"http://127.0.0.1:{app.Port.Port.ToString(System.Globalization.CultureInfo.InvariantCulture)}", [HeldPort.GateVariable] = app.Gate,
                    },
                })],
            }]);
            Assert.True(window.SelectConfiguration("Several"));
            Ui.Launched(window, window.RunAsync(), "the apps to start", TimeSpan.FromMinutes(2));
            using HttpClient client = new();
            foreach ((string name, HeldPort port, string gate) in apps)
            {
                port.LetGo(gate);
                PartRun tab = window.RunParts.Single(p => p.Name == name);
                Ui.WaitFor(() => tab.Console.Document.Snapshot.ToString().Contains("Now listening on:", StringComparison.Ordinal), $"the {name} app to listen", TimeSpan.FromMinutes(2));
            }
            // Asked until heard: the window follows a program once its runtime takes a session.
            foreach ((string name, HeldPort port, _) in apps)
            {
                Ui.WaitFor(() =>
                {
                    Get(client, $"http://127.0.0.1:{port.Port}/items/{port.Port}");
                    return window.RequestLog.Requests.Any(r => r.Path == $"/items/{port.Port}" && r.Status == 200 && r.From == name);
                }, () => $"a request of the {name} app, listed as its own; the window says {window.RequestLog.Following} and lists [{string.Join("; ", window.RequestLog.Requests.Select(r => $"{r.From} {r.Path} {r.Status}"))}]",
                    TimeSpan.FromMinutes(1));
            }
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Builds.IsRunning, "the apps to stop");
            window.Close();
            TestFolders.Delete(gates);
        }
    }

    /// <summary>A web app Run runs answers a thousand requests, the window listing as many as it keeps, and the list
    /// scrolled with the wheel as <see cref="LongListsTests"/> scrolls the IDE's own: a step down it allocates what one
    /// down fifty requests does, and its rows are handed other requests, none made again.</summary>
    private void A_scroll_step_down_a_thousand_requests_a_running_app_answered_hands_the_rows_other_requests_never_making_one_again()
    {
        using HeldPort port = new();
        string gateFolder = TestFolders.Create("requests-many-gate-");
        string gate = HeldPort.GateIn(gateFolder);
        MainWindow window = Ui.OpenFolder(fixture.CounterFolder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Requests);
            ConfigureHttp(window, "Counter: http", port.Port, gate);
            Ui.Launched(window, window.RunAsync(), "the app to start", TimeSpan.FromMinutes(2));
            port.LetGo(gate);
            Ui.WaitFor(() => window.BottomPanel.Run.Document.Snapshot.ToString().Contains("Now listening on:", StringComparison.Ordinal), "the app to listen", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.RequestLog.Following.English.StartsWith("Following", StringComparison.Ordinal) && window.RequestLog.Following.English.Contains("process", StringComparison.Ordinal),
                () => $"the Requests window to follow the app; it says: {window.RequestLog.Following}", TimeSpan.FromMinutes(1));
            Avalonia.Controls.ListBox list = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.Requests).OfType<Avalonia.Controls.ListBox>().Single();
            using HttpClient client = new();
            int sent = 0;
            LongListsTests.Holds("The Requests window", "requests", 50, 1000, count =>
            {
                int from = sent;
                Ui.AwaitPumped(Waiting.Apart(() => Send(client, port.Port, from, count)), $"the app's answers to requests {from} to {count - 1}", TimeSpan.FromMinutes(2));
                sent = count;
                int listed = Math.Min(count, RequestLog.Most);
                Ui.WaitFor(() => window.RequestLog.Requests.Count(r => r.Status is not null) == listed && window.RequestLog.Requests.Any(r => r.Path == $"/items/{count - 1}"),
                    () => $"the last {listed} of {count} requests listed, where the window lists {window.RequestLog.Requests.Count}: {window.RequestLog.Following}", TimeSpan.FromSeconds(30));
                Ui.Settle();
                return (list, () => { });
            });
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the app to stop");
            window.Close();
            TestFolders.Delete(gateFolder);
        }

        // Requests to the app's one route, twenty at a time.
        static async Task Send(HttpClient client, int port, int from, int to)
        {
            for (int at = from; at < to; at += 20)
            {
                await Task.WhenAll(Enumerable.Range(at, Math.Min(20, to - at)).Select(n => client.GetStringAsync(new Uri($"http://127.0.0.1:{port}/items/{n}"))));
            }
        }
    }

    /// <summary>A request heard with the list full costs the window what one costs with a few listed: its rows go in at
    /// the top, the oldest's come out, and every other row keeps its control. The app's diagnostic events are stood in
    /// for by the events the profiler's reader gives the window; an N+1 of many commands is counted by its
    /// text.</summary>
    private void A_request_heard_costs_the_window_what_it_changed_however_many_are_listed()
    {
        string folder = TestFolders.Create("requests-listed-");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        int heard = 0;
        try
        {
            // The log alone, as it keeps the requests while no one looks: a drawn row's cost is held by the test above.
            Ui.Settle();
            long few = Costs(5);
            long many = Costs(RequestLog.Most);
            Assert.True(many < few + 64 * 1024,
                $"A request heard with {RequestLog.Most} listed allocated {many / 1024} KB on the UI thread, with 5 listed {few / 1024} KB: the list is made again at each batch");

            IReadOnlyList<object> rows = window.Requests.Rows;
            Assert.Equal(RequestLog.Most * 4, rows.Count);
            Assert.Equal($"/orders/{heard - 1}", Assert.IsType<LiveRequest>(rows[0]).Path);
            Assert.All(rows.Skip(1).Take(3), row => Assert.Same(rows[0], Assert.IsType<RequestsView.CommandRow>(row).Request));
            Assert.Equal($"/orders/{heard - RequestLog.Most}", Assert.IsType<LiveRequest>(rows[^4]).Path);
            Assert.Equal(RequestLog.Most, window.RequestLog.Requests.Count);

            window.RequestLog.Clear();
            Hear(commands: 1000, ended: true);
            Ui.Settle();
            LiveRequest repeated = Assert.Single(window.RequestLog.Requests);
            Assert.True(repeated.HasRepeats && repeated.Commands.All(c => c.Runs == 1000), "The request's thousand like commands were not counted as run a thousand times");
            Assert.Equal(1001, window.Requests.Rows.Count);

            window.RequestLog.Clear();
            string trace = Hear(commands: 2, ended: false);
            Ui.Settle();
            window.RequestLog.Hear(new RequestEnded(trace, DateTime.UtcNow, trace, 404), "Shop", null);
            Ui.Settle();
            Assert.Equal(404, Assert.IsType<LiveRequest>(Assert.Single(window.Requests.Rows, r => r is LiveRequest)).Status);
            Assert.Equal(3, window.Requests.Rows.Count);
        }
        finally
        {
            window.Close();
        }

        // The least a request heard allocated on the UI thread, with as many listed as given, each with three commands.
        long Costs(int listed)
        {
            window.RequestLog.Clear();
            for (int i = 0; i < listed; i++)
            {
                Hear(commands: 3, ended: true);
            }
            Ui.Settle();
            long least = long.MaxValue;
            for (int round = 0; round < 5; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Hear(commands: 3, ended: true);
                Ui.Settle();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            return least;
        }

        // A request as the app tells of it: its start, its commands (all of one text) and, when given, its end.
        string Hear(int commands, bool ended)
        {
            string id = $"request-{heard}";
            DateTime at = DateTime.UtcNow;
            window.RequestLog.Hear(new RequestBegan(id, at, id, "GET", $"/orders/{heard++}", string.Empty), "Shop", null);
            for (int i = 0; i < commands; i++)
            {
                window.RequestLog.Hear(new CommandRan(id, at, $"{id}-{i}", "SELECT \"o\".\"Id\" FROM \"Orders\" AS \"o\" WHERE \"o\".\"Id\" = @id", 1.5, null, null), "Shop", null);
            }
            if (ended)
            {
                window.RequestLog.Hear(new RequestEnded(id, at, id, 200), "Shop", null);
            }
            return id;
        }
    }

    /// <summary>The tooltip of each of a request's command rows, as the pointer resting on the row's words finds it (never
    /// on a part the row hides), each row found by its command and scrolled into view first.</summary>
    private static string[] CommandTips(MainWindow window, LiveRequest request)
    {
        ListBox list = window.Requests.GetVisualDescendants().OfType<ListBox>().Single();
        List<string> tips = [];
        foreach (RequestsView.CommandRow row in window.Requests.Rows.OfType<RequestsView.CommandRow>().Where(r => r.Request == request).ToList())
        {
            list.ScrollIntoView(window.Requests.Rows.ToList().IndexOf(row));
            Ui.Settle();
            Control shown = list.ContainerFromIndex(window.Requests.Rows.ToList().IndexOf(row)) ?? throw new Xunit.Sdk.XunitException($"The row of the command {row.Command.Text} is not shown");
            TextBlock words = shown.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 })
                ?? throw new Xunit.Sdk.XunitException($"The row of the command {row.Command.Text} shows no words");
            Point at = words.TranslatePoint(new Point(2, words.Bounds.Height / 2), window) ?? throw new Xunit.Sdk.XunitException("The command's row is not laid out");
            // What covers the row (a tooltip the window opened under a pointer that never moved) is passed over.
            Visual? found = window.InputHitTest(at, v => v == shown || v.IsVisualAncestorOf(shown) || shown.IsVisualAncestorOf(v)) as Visual;
            tips.Add((found ?? list).GetSelfAndVisualAncestors().TakeWhile(v => v != list).OfType<Control>().Select(ToolTip.GetTip).OfType<string>().FirstOrDefault()
                ?? throw new Xunit.Sdk.XunitException($"The pointer on the words of the command {row.Command.Text}'s row finds {found?.GetType().Name ?? "nothing"}, with no tooltip"));
        }
        return [.. tips];
    }

    /// <summary>What a request's row says of its status and time, the row scrolled into view first.</summary>
    private static string RequestTime(MainWindow window, LiveRequest request)
    {
        ListBox list = window.Requests.GetVisualDescendants().OfType<ListBox>().Single();
        list.ScrollIntoView(window.Requests.Rows.ToList().IndexOf(request));
        Ui.Settle();
        Control shown = list.ContainerFromIndex(window.Requests.Rows.ToList().IndexOf(request)) ?? throw new Xunit.Sdk.XunitException($"The row of the request {request.Path} is not shown");
        return shown.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).OfType<string>().FirstOrDefault(t => t.EndsWith(" ms", StringComparison.Ordinal))
            ?? throw new Xunit.Sdk.XunitException($"The row of the request {request.Path} says no time");
    }

    /// <summary>Selects a configuration based on <paramref name="profile"/> with per-run port and gate variables so
    /// the shared project's files stay untouched across steps.</summary>
    internal static void ConfigureHttp(MainWindow window, string profile, int port, string gate, string? name = null, ConsoleKind console = ConsoleKind.Internal)
    {
        RunConfiguration found = window.Configurations.FirstOrDefault(c => c.Name == profile)
            ?? throw new Xunit.Sdk.XunitException($"No configuration {profile} among {string.Join(", ", window.Configurations.Select(c => c.Name))}");
        RunConfiguration configured = found with
        {
            Name = name ?? $"{found.Name} ({port})",
            Generated = false,
            Console = console,
            Environment = new Dictionary<string, string>(found.Environment, StringComparer.OrdinalIgnoreCase)
            {
                [AspNetCoreVariables.Urls] = $"http://127.0.0.1:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                [HeldPort.GateVariable] = gate,
            },
        };
        window.SetConfigurations([configured], configured.Name);
    }

    /// <summary>The shop written into a folder and restored from the run's local feed, its launch profile serving at the port
    /// given: this class's and an agent's test of the requests (McpRequestsTests); restored from the UI thread, the
    /// window's loop running meanwhile.</summary>
    internal static void WriteShop(string folder, int port, string program = Program)
    {
        Write(folder, port, program);
        Restore.Run(folder);
    }

    /// <inheritdoc cref="WriteShop"/>
    internal static Task WriteShopAsync(string folder, int port)
    {
        Write(folder, port, Program);
        return Restore.RunAsync(folder);
    }

    internal static void WriteShopFiles(string folder, int port, string program = Program) => Write(folder, port, program);

    private static void Write(string folder, int port, string program)
    {
        AvaloniaApp.UseFeed(folder);
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>", "<Nullable>enable</Nullable>")
            .With($"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{ShopApp.Version}\" />\n  </ItemGroup>\n"));
        string variables = port == 0 ? string.Empty : $", \"environmentVariables\": {{ {HeldPort.GateMember(HeldPort.GateIn(folder))} }}";
        TestFolders.Write(folder, "Properties/launchSettings.json", $"{{\n  \"profiles\": {{\n    \"http\": {{ \"commandName\": \"Project\", \"applicationUrl\": \"http://127.0.0.1:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"{variables} }}\n  }}\n}}\n");
        TestFolders.Write(folder, "Program.cs", HeldPort.Gated(program));
    }

    /// <summary>The app's answer at the address, asked from the UI thread with the window's loop running meanwhile, never
    /// waiting for the window's work to land; a test with no window awaits the client itself.</summary>
    internal static string Get(HttpClient client, string url) => Asked(() => client.GetStringAsync(url), $"the shop's answer at {url}");

    /// <summary>A request of the test's own, sent on the thread pool and waited for on the UI thread for as long as the client
    /// gives it and a moment more, so the client's own timeout fails it first.</summary>
    private static T Asked<T>(Func<Task<T>> request, string what) =>
        Ui.AwaitPumped(Waiting.Apart(request), what, TimeSpan.FromSeconds(100) + TestFolders.Spare);

    private static int LineOf(string text) => Array.FindIndex(HeldPort.Gated(Program).Split('\n'), l => l.Contains(text, StringComparison.Ordinal));
}

/// <summary>The shared EF Core Shop project (with a warm language server across the Run, Terminal and Debug steps) plus
/// the Paired, Quiet and Counter apps, all restored in parallel once for <see cref="LiveRequestsTests"/>.</summary>
public sealed class LiveRequestsFixture : SharedProject
{
    public string PairedFolder { get; }

    public string QuietFolder { get; }

    public string CounterFolder { get; }

    public LiveRequestsFixture() : base("requests-shop-")
    {
        LiveRequestsTests.WriteShopFiles(Folder, 0);
        PairedFolder = TestFolders.Unowned("requests-pair-");
        LiveRequestsTests.WriteShopFiles(PairedFolder, 0,
            LiveRequestsTests.Program.Replace("app.MapGet(\"/boom\", Fail);", LiveRequestsTests.Paired, StringComparison.Ordinal) + LiveRequestsTests.PairedTypes);
        QuietFolder = TestFolders.Unowned("requests-quiet-");
        TestFolders.Write(QuietFolder, "Quiet.csproj", TestProjects.Web());
        TestFolders.Write(QuietFolder, "Properties/launchSettings.json", "{\n  \"profiles\": {\n    \"quiet\": { \"commandName\": \"Project\" }\n  }\n}\n");
        TestFolders.Write(QuietFolder, "Program.cs", "System.Console.WriteLine(\"The quiet program is up\");\nSystem.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);\n");
        CounterFolder = TestFolders.Unowned("requests-many-");
        TestFolders.Write(CounterFolder, "Counter.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(CounterFolder, "Properties/launchSettings.json", "{\n  \"profiles\": {\n    \"http\": { \"commandName\": \"Project\", \"applicationUrl\": \"http://127.0.0.1:0\" }\n  }\n}\n");
        TestFolders.Write(CounterFolder, "Program.cs", HeldPort.Gated("WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/items/{id:int}\", (int id) => id);\napp.Run();\n"));
    }

    public override ValueTask InitializeAsync() => new(TestFolders.PrepareAsync(
        () => Task.WhenAll(PrepareAsync(), Restore.RunAsync(PairedFolder), Restore.RunAsync(QuietFolder), Restore.RunAsync(CounterFolder)),
        Folder, PairedFolder, QuietFolder, CounterFolder));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        TestFolders.Delete(PairedFolder);
        TestFolders.Delete(QuietFolder);
        TestFolders.Delete(CounterFolder);
    }
}
