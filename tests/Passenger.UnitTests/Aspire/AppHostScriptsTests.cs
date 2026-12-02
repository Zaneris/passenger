using Passenger.Languages.Aspire;
using Passenger.Text;

namespace Passenger.UnitTests.Aspire;

/// <summary>An AppHost of another language read as Passenger reads it: its generated SDK for the calls that add a resource,
/// name one or add a .NET project, as Aspire 17's generator declares them in TypeScript, Python and Go; its text for the
/// names it adds and gives, written plainly; and what is wrong with them, a name no resource has where every resource is
/// named plainly, one added twice where it runs straight through, one Aspire's rule refuses.</summary>
public sealed class AppHostScriptsTests
{
    /// <summary>Lines of the SDK Aspire 17.0.0's CLI generated for a TypeScript AppHost (.aspire/modules/aspire.mts).</summary>
    private const string TypeScriptSdk = """
            waitForResourceHealthy(resourceName: string): Promise<ResourceEventDto>;
            addContainer(name: string, image: string | AddContainerOptions): ContainerResourcePromise;
            addDockerfileBuilder(name: string, contextPath: string, callback: (arg: DockerfileBuilderCallbackContext) => Promise<void>, options?: AddDockerfileBuilderOptions): ContainerResourcePromise;
            addParameter(name: string, options?: AddParameterOptions): ParameterResourcePromise;
            addProject(name: string, projectPath: string, options?: AddProjectOptions): ProjectResourcePromise;
            addHealthCheck(name: string, check: (arg: HealthCheckContext) => Promise<HealthCheckResult>): DistributedApplicationBuilderPromise;
            addTag(tag: string): ResourcePromise;
            subscribeBeforeStart(callback: (arg: BeforeStartEvent) => Promise<void>): Promise<DistributedApplicationEventSubscriptionHandle>;
        """;

    /// <summary>Lines of the SDK it generated for a Python AppHost (.aspire/modules/aspire_app.py).</summary>
    private const string PythonSdk = """
            def add_container(self, name: str, image: str | AddContainerOptions, **kwargs: typing.Unpack["ContainerResourceKwargs"]) -> ContainerResource:  # type: ignore
            def add_parameter(self, name: str, *, value: str | None = None, publish_value_as_default: bool = False, secret: bool = False, **kwargs: typing.Unpack["ParameterResourceKwargs"]) -> ParameterResource:  # type: ignore
            def add_project(self, name: str, project_path: str, *, launch_profile_or_options: str | ProjectResourceOptions | None = None, **kwargs: typing.Unpack["ProjectResourceKwargs"]) -> ProjectResource:  # type: ignore
            def add_health_check(self, name: str, check: typing.Callable[[], HealthCheckResult]) -> None:
            def wait_for_resource_healthy(self, resource_name: str) -> ResourceEventDto:
        """;

    /// <summary>Lines of the SDK it generated for a Go AppHost (.aspire/modules/aspire.go).</summary>
    private const string GoSdk = """
        func (s *distributedApplicationBuilder) AddContainer(name string, image any) ContainerResource {
        func (s *distributedApplicationBuilder) AddDockerfileBuilder(name string, contextPath string, callback func(arg DockerfileBuilderCallbackContext), options ...AddDockerfileBuilderOption) ContainerResource {
        func (s *distributedApplicationBuilder) AddHealthCheck(name string, check func(...any) *HealthCheckResult) error {
        func (s *resourceNotificationService) WaitForResourceHealthy(resourceName string) (*ResourceEventDto, error) {
        """;

    [Fact]
    public void An_AppHosts_resource_names_are_read_by_its_SDK_and_checked_in_each_language() => Cases.All(
        ("each languages sdk declares its adders its name takers and its project paths", Each_languages_sdk_declares_its_adders_its_name_takers_and_its_project_paths),
        ("a typescript apphost is read for its resources names and projects", A_typescript_apphost_is_read_for_its_resources_names_and_projects),
        ("a name no resource has is found with those near it", A_name_no_resource_has_is_found_with_those_near_it),
        ("a python apphost gives names by place or by keyword", A_python_apphost_gives_names_by_place_or_by_keyword),
        ("a go apphost gives names in either string", A_go_apphost_gives_names_in_either_string),
        ("only a whole apphost is checked for names none has", Only_a_whole_apphost_is_checked_for_names_none_has),
        ("only a straight apphost is checked for names added twice", Only_a_straight_apphost_is_checked_for_names_added_twice),
        ("a name is found where the caret is in a string a resource name goes in", () => Cases.Each<(string Text, bool Found, bool Adds)>(
        [
            ("await notes.waitForResourceHealthy(\"ca|\");", true, false),
            ("await notes.waitForResourceHealthy(\"ca|\n", true, false),
            ("await notes.waitForResourceHealthy('|');", true, false),
            ("await builder.addContainer(\"ca|che\", \"redis\");", true, true),
            ("await builder.addContainer(\"cache\", \"red|is\");", false, false),
            ("// notes.waitForResourceHealthy(\"ca|\");", false, false),
            ("await notes.waitForResourceHealthy(prefix + \"ca|\");", false, false),
        ], A_name_is_found_where_the_caret_is_in_a_string_a_resource_name_goes_in)));

    private void Each_languages_sdk_declares_its_adders_its_name_takers_and_its_project_paths()
    {
        AppHostSdk typescript = AppHostScripts.Sdk(AppHostLanguage.TypeScript, TypeScriptSdk);
        Assert.Equal(["addcontainer", "adddockerfilebuilder", "addparameter", "addproject"], typescript.Adders.Keys.Order());
        Assert.Equal(new SdkParameter(0, "resourceName"), typescript.Names["waitforresourcehealthy"]);
        Assert.Equal(new SdkParameter(1, "projectPath"), typescript.Projects["addproject"]);
        AppHostSdk python = AppHostScripts.Sdk(AppHostLanguage.Python, PythonSdk);
        Assert.Equal(["addcontainer", "addparameter", "addproject"], python.Adders.Keys.Order());
        Assert.Equal(new SdkParameter(0, "resource_name"), python.Names["waitforresourcehealthy"]);
        Assert.Equal(new SdkParameter(1, "project_path"), python.Projects["addproject"]);
        AppHostSdk go = AppHostScripts.Sdk(AppHostLanguage.Go, GoSdk);
        Assert.Equal(["addcontainer", "adddockerfilebuilder"], go.Adders.Keys.Order());
        Assert.Equal(new SdkParameter(0, "resourceName"), go.Names["waitforresourcehealthy"]);
        Assert.Equal([true, true, true, false, false], new[] { "Host/.aspire/modules/aspire.mts", "Host/.aspire/modules/aspire_app.py", "Host/.aspire/modules/aspire.go",
            "Host/aspire.mts", "Host/.aspire/modules/base.mts" }.Select(path => AppHostScripts.IsSdk(Path.Combine([.. path.Split('/')]))));
    }

    private void A_typescript_apphost_is_read_for_its_resources_names_and_projects()
    {
        const string Host = """
            import { createBuilder } from './.aspire/modules/aspire.mjs';
            const builder = await createBuilder();
            // builder.addContainer("commented", "redis");
            const cache = await builder.addContainer("cache", "redis:latest");
            const api = await builder
                .addProject('api', "../Api/Api.csproj", { launchProfileName: "http" })
                .withReference(cache);
            await builder.subscribeBeforeStart(async (e) => {
                await e.services.waitForResourceHealthy(`cache`);
            });
            await builder.build().run();
            """;
        AppHostCode code = AppHostScripts.Read(AppHostLanguage.TypeScript, Host, AppHostScripts.Sdk(AppHostLanguage.TypeScript, TypeScriptSdk));
        Assert.Equal([("cache", "cache", null, null), ("api", "api", "../Api/Api.csproj", "../Api/Api.csproj")],
            code.Resources.Select(r => (r.Name, Of(Host, r.At), r.Project, r.Project is null ? null : Of(Host, r.ProjectAt))));
        Assert.Equal([("cache", "cache")], code.Uses.Select(u => (u.Name, Of(Host, u.At))));
        Assert.True(code.Whole && code.Straight, "An AppHost naming each resource plainly with no branch was read as one whose names are not all known");
        Assert.Empty(AppHostScripts.Findings(code));
    }

    private void A_name_no_resource_has_is_found_with_those_near_it()
    {
        const string Host = """
            const cache = await builder.addContainer("cache", "redis");
            await builder.addContainer("cache", "redis");
            await builder.addContainer("my_db", "postgres");
            await notes.waitForResourceHealthy("cahce");
            await notes.waitForResourceHealthy("queue");
            await notes.waitForResourceHealthy("");
            """;
        IReadOnlyList<AppHostFinding> found = AppHostScripts.Findings(AppHostScripts.Read(AppHostLanguage.TypeScript, Host, AppHostScripts.Sdk(AppHostLanguage.TypeScript, TypeScriptSdk)));
        Assert.Equal([("cache", true, false, ""), ("my_db", false, true, ""), ("cahce", false, false, "cache"), ("queue", false, false, "")],
            found.Select(f => (Of(Host, f.At), f.Twice, f.Refused is not null, string.Join(",", f.Near))));
        Assert.Equal(Host.IndexOf("\"cache\"", Host.IndexOf('\n'), StringComparison.Ordinal) + 1, found[0].At.Start);
    }

    private void A_python_apphost_gives_names_by_place_or_by_keyword()
    {
        const string Host = """
            from aspire_app import create_builder
            with create_builder() as builder:
                # builder.add_container("commented", "redis")
                cache = builder.add_container("cache", "redis")
                db = builder.add_container(name='db', image="postgres")
                api = builder.add_project("api", r"..\Api\Api.csproj")
                builder.add_health_check("alive", check)
                notes.wait_for_resource_healthy(resource_name="dbb")
                notes.wait_for_resource_healthy(f"{prefix}cache")
                builder.run()
            """;
        AppHostCode code = AppHostScripts.Read(AppHostLanguage.Python, Host, AppHostScripts.Sdk(AppHostLanguage.Python, PythonSdk));
        Assert.Equal([("cache", null), ("db", null), ("api", @"..\Api\Api.csproj")], code.Resources.Select(r => (r.Name, r.Project)));
        Assert.Equal(["dbb"], code.Uses.Select(u => u.Name));
        Assert.Equal([("dbb", "db")], AppHostScripts.Findings(code).Select(f => (Of(Host, f.At), string.Join(",", f.Near))));
    }

    private void A_go_apphost_gives_names_in_either_string()
    {
        const string Host = """
            func main() {
                builder, _ := aspire.CreateBuilder(nil)
                cache := builder.AddContainer("cache", "redis")
                queue := builder.AddContainer(`queue`, "rabbitmq")
                notes.WaitForResourceHealthy("queu")
            }
            """;
        AppHostCode code = AppHostScripts.Read(AppHostLanguage.Go, Host, AppHostScripts.Sdk(AppHostLanguage.Go, GoSdk));
        Assert.Equal(["cache", "queue"], code.Resources.Select(r => r.Name));
        Assert.Equal([("queu", "queue")], AppHostScripts.Findings(code).Select(f => (Of(Host, f.At), string.Join(",", f.Near))));
    }

    private void Only_a_whole_apphost_is_checked_for_names_none_has()
    {
        AppHostSdk sdk = AppHostScripts.Sdk(AppHostLanguage.TypeScript, TypeScriptSdk);
        foreach (string added in (string[])["builder.addContainer(name, \"redis\");", "builder.addContainer(`${name}`, \"redis\");", "builder.addContainer(\"ca\\u0063he\", \"redis\");"])
        {
            AppHostCode code = AppHostScripts.Read(AppHostLanguage.TypeScript, added + "\nawait notes.waitForResourceHealthy(\"cache\");", sdk);
            Assert.False(code.Whole, $"{added} was read as naming its resource plainly");
            Assert.Empty(AppHostScripts.Findings(code));
        }
    }

    private void Only_a_straight_apphost_is_checked_for_names_added_twice()
    {
        const string Host = """
            if (publishing) {
                await builder.addContainer("cache", "redis");
            } else {
                await builder.addContainer("cache", "valkey");
            }
            """;
        AppHostCode code = AppHostScripts.Read(AppHostLanguage.TypeScript, Host, AppHostScripts.Sdk(AppHostLanguage.TypeScript, TypeScriptSdk));
        Assert.False(code.Straight, "An AppHost that branches was read as running straight through");
        Assert.Empty(AppHostScripts.Findings(code));
    }

    private void A_name_is_found_where_the_caret_is_in_a_string_a_resource_name_goes_in((string Text, bool Found, bool Adds) row)
    {
        int caret = row.Text.IndexOf('|', StringComparison.Ordinal);
        string text = row.Text.Remove(caret, 1);
        (TextRange Content, bool Adds)? found = AppHostScripts.NameAt(AppHostLanguage.TypeScript, text, AppHostScripts.Sdk(AppHostLanguage.TypeScript, TypeScriptSdk), caret);
        Assert.True(found.HasValue == row.Found, $"{row.Text}: a name was {(found.HasValue ? string.Empty : "not ")}found at the caret");
        if (found is { } name)
        {
            Assert.Equal(row.Adds, name.Adds);
            int quote = text.LastIndexOfAny(['"', '\''], caret - 1);
            Assert.Equal(quote + 1, name.Content.Start);
        }
    }

    private static string Of(string text, TextRange range) => text.Substring(range.Start, range.Length);
}
