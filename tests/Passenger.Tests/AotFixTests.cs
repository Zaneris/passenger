using System.Runtime.InteropServices;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;

namespace Passenger.Tests;

/// <summary>Two apps for native AOT that build and then fail where they read and write JSON, a console's and a web app's,
/// put right by what Show Fixes offers: published, each writes what it wrote run without AOT. Skipped where the compiler's
/// packages for this system aren't in the package folder.</summary>
public sealed class AotFixTests(AotFixTests.Apps apps) : IClassFixture<AotFixTests.Apps>
{
    private static readonly string Framework = $"net{Environment.Version.Major}.0";

    private static readonly string Runtime = RuntimeInformation.RuntimeIdentifier;

    /// <summary>The first of the packages a publish with native AOT needs here that no restore has brought; null where it has all.</summary>
    internal static readonly string? Lacks = new[] { $"runtime.{Runtime}.microsoft.dotnet.ilcompiler", "microsoft.dotnet.ilcompiler", $"microsoft.netcore.app.runtime.nativeaot.{Runtime}",
        $"microsoft.aspnetcore.app.runtime.{Runtime}", $"microsoft.netcore.app.runtime.{Runtime}", "microsoft.net.illink.tasks" }
        .FirstOrDefault(p => !Directory.Exists(Path.Combine(TestRun.Packages, p, Environment.Version.ToString(3))));

    /// <summary>The title .NET's own analyzers give what only has their warning said no more, and how Roslyn's of its suppressions begin.</summary>
    private const string Silencing = "Add UnconditionalSuppressMessage attribute to parent method", Suppressions = "Suppress";

    private const string Till = """
        using System.Reflection;
        using System.Text.Json;

        JsonSerializerOptions pretty = new() { WriteIndented = true };
        Person ada = new("Ada", 36, [new("Milk", 2)]);
        Console.WriteLine(JsonSerializer.Serialize(ada));
        Console.WriteLine(JsonSerializer.Serialize(new List<Person> { ada }, pretty));
        Console.WriteLine(Readers.Name("{\"name\":\"Bo\",\"age\":3,\"lines\":[]}"));
        Console.WriteLine(File.Exists(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "nothing")));

        public record Person(string Name, int Age, List<Line> Lines);
        public record Line(string What, int Count);

        public static class Readers
        {
            public static string Name(string text) => JsonSerializer.Deserialize<Person>(text, JsonSerializerOptions.Web)!.Name;
        }

        """;

    private const string Shop = """
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(args);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        WebApplication app = builder.Build();
        app.MapGet("/orders/{id}", (int id) => Results.Ok(new Order(id, 3)));
        app.MapPost("/orders", (Order order) => new[] { order, order });
        app.MapPut("/found", Task<Found?> () => Task.FromResult<Found?>(new("Ada")));
        await app.StartAsync();
        using HttpClient client = new() { BaseAddress = new Uri(app.Urls.First()) };
        Console.WriteLine(await client.GetStringAsync("/orders/4"));
        using HttpResponseMessage answer = await client.PostAsync("/orders", new StringContent("{\"id\":1,\"total\":2}", System.Text.Encoding.UTF8, "application/json"));
        Console.WriteLine(await answer.Content.ReadAsStringAsync());
        using HttpResponseMessage found = await client.PutAsync("/found", null);
        Console.WriteLine(await found.Content.ReadAsStringAsync());
        await app.StopAsync();

        public record Order(int Id, decimal Total);
        public record Found(string What);

        """;

    [AvaloniaFact]
    public void An_app_for_aot_writes_the_same_json_published_as_run_without_once_its_fixes_are_made()
    {
        Assert.SkipWhen(Lacks is not null, $"No app is published with native AOT here: {Lacks} {Environment.Version.ToString(3)} is not in the package folder");
        using IDisposable hang = Limits.BeginHang();
        MainWindow window = apps.Open("Till/Program.cs");
        Flow.Step("a line's fix comes first, and having its warning said no more last of all", () => Offered(window));
        Flow.Step("every call of the project is changed at once, its contexts made, and one Undo takes all of it back", () => EveryCall(window));
        Flow.Step("nothing is told of the app's lines once each is changed", () => Rest(window));
        Flow.Step("the app published writes what it wrote run without AOT", () => Same("Till", Till));
        Flow.Step("a web app's endpoints have their types told, of which .NET says nothing", () => Endpoints(window));
        Flow.Step("the web app published answers what it answered run without AOT", () => Same("Shop", Shop));
        window.Close();
    }

    private static string Json(string context) => Wordings.SourceGeneratedJson(context).Said.Shown;

    private static void Offered(MainWindow window)
    {
        // In a method: a program's own statements have none to be told anything of.
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "=> JsonSerializer.Dese");
        Ui.ShowFixes(window);
        // Once the list's last part has come: Roslyn's own suppressions are in it.
        Ui.WaitFor(() => window.Assist.Offered.Contains(Silencing) && window.Assist.Offered.Any(o => o.StartsWith(Suppressions, StringComparison.Ordinal)),
            () => $"the whole of what is offered, not {string.Join("; ", window.Assist.Offered)}");
        Ui.Settle();
        Assert.Equal(Json("AppWebJsonContext"), window.Assist.Offered[0]);
        Assert.Contains(Silencing, window.Assist.Offered[^1], StringComparison.Ordinal);
        Ui.Press(window, "ESCAPE");
    }

    private static void EveryCall(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        string before = editor.Document.Snapshot.ToString();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string all = App.CSharp.AssistWords.FixAll(Wordings.SourceGeneratedJson("AppJsonContext").Said).Shown, folder = Path.GetDirectoryName(window.EditorArea.Active!.Path)!;
        string[] contexts = [Path.Combine(folder, "AppJsonContext.cs"), Path.Combine(folder, "AppWebJsonContext.cs")];

        void Change()
        {
            Ui.PlaceAfter(editor, "JsonSerializer.Seri");
            Ui.ShowFixes(window);
            Ui.WaitFor(() => window.Assist.Offered.Contains(all), () => $"every call's change to be offered, not {string.Join("; ", window.Assist.Offered)}");
            Choose(window, all);
            Ui.WaitFor(() => window.Assist.Offered.Contains("Project"), "the scopes it may cover");
            Choose(window, "Project");
            Ui.WaitFor(() => contexts.All(File.Exists) && !editor.Document.Snapshot.ToString().Contains("Serialize(ada)", StringComparison.Ordinal), () => $"both contexts made: {window.Status}");
        }

        Change();
        editor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Assert.Equal(before, editor.Document.Snapshot.ToString());
        Assert.DoesNotContain(contexts, File.Exists);
        Change();
    }

    private static void Rest(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "GetExecutingAssembly().Loca");
        Ui.ShowFixes(window);
        string folder = Wordings.AppBaseDirectory.Said.Shown;
        Ui.WaitFor(() => window.Assist.Offered.Contains(folder), () => $"the app's folder to be offered, not {string.Join("; ", window.Assist.Offered)}");
        Choose(window, folder);
        OpenDocument till = window.EditorArea.Active!;
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("AppContext.BaseDirectory", StringComparison.Ordinal)
            && !window.CSharpService!.For(till)!.Diagnostics.Any(d => d.Code?.ToString() is { } code && code.StartsWith("IL", StringComparison.Ordinal) || d.Severity == Lsp.DiagnosticSeverity.Error),
            () => $"nothing told of the app, not {string.Join("; ", window.CSharpService!.For(till)!.Diagnostics.Select(d => $"{d.Code} {d.Message}"))}\n{editor.Document.Snapshot}", TimeSpan.FromMinutes(1));
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
    }

    private void Endpoints(MainWindow window)
    {
        window.OpenFile(apps.PathOf("Shop/Program.cs"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        string given = Wordings.EndpointJson("AppJsonContext").Said.Shown;
        OpenDocument shop = window.EditorArea.Active!;
        string[] Untold() => [.. window.CSharpService!.For(shop)!.Diagnostics.Where(d => d.Source == "Passenger.Aot").Select(d => editor.Document.Snapshot.GetLineText(d.Range.Start.Line)[d.Range.Start.Character..d.Range.End.Character])];
        Ui.WaitFor(() => Untold().SequenceEqual(["MapGet", "MapPost", "MapPut"]), () => $"each endpoint told to fail, not [{string.Join(", ", Untold())}]", TimeSpan.FromMinutes(1));
        Ui.PlaceAfter(editor, "app.MapG");
        editor.Focus();
        Ui.WaitFor(() =>
        {
            Ui.Run(window, AppActions.QuickFix);
            Ui.Settle();
            return window.Assist.Offered.Contains(given);
        }, () => $"the endpoints' types to be offered, not {string.Join("; ", window.Assist.Offered)}", TimeSpan.FromMinutes(1));
        Choose(window, given);
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("ConfigureHttpJsonOptions", StringComparison.Ordinal), () => $"the app's options to hold the context: {window.Status}");
        Ui.Run(window, AppActions.SaveAll);
        Ui.WaitFor(() => Untold().Length == 0, () => $"no endpoint told to fail once its types are known, not [{string.Join(", ", Untold())}]", TimeSpan.FromMinutes(1));
        string context = File.ReadAllText(apps.PathOf("Shop/AppJsonContext.cs"));
        Assert.Contains("typeof(Order))", context, StringComparison.Ordinal);
        Assert.Contains("typeof(Order[]))", context, StringComparison.Ordinal);
        // Given by a Task of one that may be null, which no typeof says.
        Assert.Contains("typeof(Found))", context, StringComparison.Ordinal);
    }

    /// <summary>The app as it was first written, run without AOT, against the one its fixes made, published with it.</summary>
    private void Same(string name, string written)
    {
        string plain = Path.Combine(TestFolders.Create("plain-"), name), published = Path.Combine(plain, "out");
        TestFolders.Write(plain, "Program.cs", written);
        TestFolders.Write(plain, $"{name}.csproj", Apps.ProjectOf(name, aot: false));
        string expected = Ran(["run", "--project", plain], plain);
        Assert.NotEqual(string.Empty, expected.Trim());
        Ran(["publish", apps.PathOf(name), "-r", Runtime, "-o", published, "-v:q", "-nologo"], apps.PathOf(name));
        ChildResult said = Done(ChildProcesses.Command(Path.Combine(published, OperatingSystem.IsWindows() ? name + ".exe" : name), []), $"{name}, published");
        Assert.True(said.Succeeded && said.Output == expected, $"{name} published with native AOT wrote\n{said.Output}{said.Error}\nwhere it wrote, run without:\n{expected}");
    }

    private static string Ran(string[] arguments, string folder)
    {
        ChildResult result = Done(ChildProcesses.DotnetCommand(arguments, folder), string.Join(' ', arguments));
        // What .NET says where the system has no C linker, which only a publish's last step needs.
        Assert.SkipWhen(result.Output.Contains("aka.ms/nativeaot-prerequisites", StringComparison.Ordinal), $"This system has no linker to publish with: {result.Output}");
        Assert.True(result.Succeeded, $"dotnet {string.Join(' ', arguments)} failed:\n{result.Output}{result.Error}");
        return result.Output;
    }

    private static ChildResult Done(System.Diagnostics.ProcessStartInfo command, string what) =>
        Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(command, null, TimeSpan.FromMinutes(5).Scaled(), CancellationToken.None)), what, TimeSpan.FromMinutes(5) + TestFolders.Spare);

    private static void Choose(MainWindow window, string item)
    {
        int at = window.Assist.Offered.ToList().IndexOf(item);
        Assert.True(at >= 0, $"{item} is not offered: {string.Join("; ", window.Assist.Offered)}");
        Ui.Settle();
        for (int i = 0; i < at; i++)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
    }

    /// <summary>A console and a web app of the newest .NET, to be published with native AOT.</summary>
    public class Apps : SharedProject
    {
        public Apps()
            : base("aot-")
        {
            TestFolders.Write(Folder, "Apps.slnx", "<Solution>\n  <Project Path=\"Shop/Shop.csproj\" />\n  <Project Path=\"Till/Till.csproj\" />\n</Solution>\n");
            foreach ((string name, string code) in ((string, string)[])[(nameof(Till), Till), (nameof(Shop), Shop)])
            {
                TestFolders.Write(Folder, $"{name}/{name}.csproj", ProjectOf(name, aot: true));
                TestFolders.Write(Folder, $"{name}/Program.cs", code);
            }
        }

        public override ValueTask InitializeAsync() => new(PrepareAsync(restore: Lacks is null));

        public static string ProjectOf(string name, bool aot) => $"""
            <Project Sdk="Microsoft.NET.Sdk{(name == nameof(Shop) ? ".Web" : "")}">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>{Framework}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <PublishAot>{(aot ? "true" : "false")}</PublishAot>
              </PropertyGroup>
            </Project>
            """;
    }
}
