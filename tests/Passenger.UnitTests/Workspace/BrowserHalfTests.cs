using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>Which projects' code a web program's pages run in the browser, whose edits its server alone may take: a Blazor Web
/// App's client and all that references, by the references and packages evaluated, never a name; none for a program that
/// serves no page, whatever it references.</summary>
public sealed class BrowserHalfTests
{
    private const string Server = "/work/Orchard/Orchard.csproj";
    private const string Client = "/work/Fruit/Fruit.csproj";
    private const string Shared = "/work/Shared/Shared.csproj";
    private const string Data = "/work/Orchard.Client.Data/Orchard.Client.Data.csproj";
    private const string Tests = "/work/Orchard.Tests/Orchard.Tests.csproj";
    private const string Host = "/work/Orchard.AppHost/Orchard.AppHost.csproj";

    [Fact]
    public void The_browsers_half_of_a_program_is_what_its_references_send_there() => Cases.All(
        ("a Blazor Web App's is its client and what that references, never what the server alone references", () => Assert.Equal([Client, Shared], Half(Server))),
        ("a standalone app's is itself and what it references", () => Assert.Equal([Client, Shared], Half(Client))),
        ("a test project serves no page", () => Assert.Empty(Half(Tests))),
        ("an AppHost serves no page", () => Assert.Empty(Half(Host))),
        ("a web app with no client has none", () => Assert.Empty(Project(Server, web: true).InBrowser([Project(Server, web: true)]))));

    private static IEnumerable<string> Half(string program) => Projects.First(p => p.Path == program).InBrowser(Projects).Select(p => p.Path);

    private static readonly ProjectModel[] Projects =
    [
        Project(Server, web: true) with { ProjectReferences = [Client, Data] },
        Project(Client, web: true, package: "Microsoft.AspNetCore.Components.WebAssembly") with { ProjectReferences = [Shared] },
        Project(Shared),
        Project(Data),
        Project(Tests, web: true, test: true) with { ProjectReferences = [Server, Client] },
        Project(Host) with { ProjectReferences = [Server] },
    ];

    private static ProjectModel Project(string path, bool web = false, bool test = false, string? package = null) => ProjectModel.From(path, new EvaluatedProject
    {
        Path = path,
        TargetFrameworks = ["net10.0"],
        IsWeb = web,
        IsTestProject = test,
        Dependencies = [new FrameworkDependencies(null, package is null ? [] : [new PackageDependency(package, "10.0.0", false)], [])],
    });
}
