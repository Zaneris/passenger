using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Roslyn;

/// <summary>What a Blazor client's program registers, as its code is read: a service is said to be missing only where every
/// call given the services is known not to register it. Another library's call, a type found as the program runs and a
/// method a generator writes may register anything, so nothing is said there.</summary>
public sealed class BlazorServicesTests
{
    private enum Read
    {
        Registered,
        Missing,

        /// <summary>Something may register it that is not written there.</summary>
        Unsure,
    }

    private const string Services = """
        namespace Microsoft.Extensions.DependencyInjection
        {
            public class ServiceDescriptor { }
            public interface IServiceCollection : System.Collections.Generic.IList<ServiceDescriptor> { }
            public static class Registering
            {
                public static IServiceCollection AddScoped<T>(this IServiceCollection services) => services;
                public static IServiceCollection AddScoped<T, TMade>(this IServiceCollection services) => services;
                public static IServiceCollection AddScoped(this IServiceCollection services, System.Type type, System.Type made) => services;
                public static IServiceCollection AddSingleton<T>(this IServiceCollection services, System.Func<object, T> made) => services;
                public static IServiceCollection AddLocalization(this IServiceCollection services) => services;
            }
        }
        """;

    private const string Scanning = """
        using Microsoft.Extensions.DependencyInjection;
        namespace Scanning
        {
            public static class Scans { public static IServiceCollection Scan(this IServiceCollection services) => services; }
            public class Module { public Module(IServiceCollection services) { } }
        }
        """;

    private static readonly (string Calls, Read Expected)[] Programs =
    [
        ("services.AddScoped<IHarvest, Harvest>();", Read.Registered),
        ("services.AddScoped(typeof(IHarvest), typeof(Harvest));", Read.Registered),
        ("services.AddSingleton(_ => (IHarvest)new Harvest());", Read.Registered),
        ("services.AddLocalization().AddScoped<IHarvest, Harvest>();", Read.Registered),
        ("Own.AddOrchard(services);", Read.Registered),
        ("services.AddLocalization();", Read.Missing),
        ("services.AddScoped<Harvest>();", Read.Missing),
        ("services.Scan();", Read.Unsure),
        ("new Module(services);", Read.Unsure),
        ("services.Add(new ServiceDescriptor());", Read.Unsure),
        ("foreach (System.Type type in typeof(Own).Assembly.GetTypes()) { services.AddScoped(type, type); }", Read.Unsure),
        ("services.AddMissing();", Read.Unsure),
    ];

    [Fact]
    public async Task A_service_is_missing_only_where_nothing_may_register_it()
    {
        List<string> wrong = [];
        foreach ((string calls, Read expected) in Programs)
        {
            Read read = await ReadOfAsync(calls);
            if (read != expected)
            {
                wrong.Add($"{calls} reads as {read}, not {expected}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>A component named by <c>typeof</c> may be shown in a way not read, one named for its assembly, as a router names
    /// a WebAssembly app's own, is not.</summary>
    [Fact]
    public void A_component_named_for_its_assembly_alone_is_not_one_shown_some_other_way()
    {
        ComponentReading read = ComponentReading.Of(CSharpSyntaxTree.ParseText("""
            namespace Orchard
            {
                public partial class App
                {
                    private object[] Named() => [typeof(App).Assembly, typeof(Crate)];
                }
            }
            """, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken))!;
        Assert.Equal(["Crate"], read.Mentions);
    }

    private static async Task<Read> ReadOfAsync(string calls)
    {
        MetadataReference[] runtime = [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)];
        MetadataReference services = Built("Microsoft.Extensions.DependencyInjection.Abstractions", Services, runtime);
        MetadataReference scanning = Built("Scanning", Scanning, [.. runtime, services]);
        using AdhocWorkspace workspace = new();
        Project project = workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Default, "Client", "Client", LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary), metadataReferences: [.. runtime, services, scanning]));
        Document document = project.AddDocument("Program.cs", $$"""
            using Microsoft.Extensions.DependencyInjection;
            using Scanning;
            public interface IHarvest { }
            public class Harvest : IHarvest { }
            public static class Own
            {
                public static void Register(IServiceCollection services) { {{calls}} }
                {{(calls.StartsWith("Own.", StringComparison.Ordinal) ? "public static void AddOrchard(IServiceCollection services) => services.AddScoped<IHarvest, Harvest>();" : string.Empty)}}
            }
            """);
        RegisteredServices registered = new();
        if (!await registered.AddAsync(document, document.Project.Solution, TestContext.Current.CancellationToken))
        {
            return Read.Unsure;
        }
        Compilation compilation = (await document.Project.GetCompilationAsync(TestContext.Current.CancellationToken))!;
        return registered.Has(compilation.GetTypeByMetadataName("IHarvest")!) ? Read.Registered : Read.Missing;
    }

    private static MetadataReference Built(string name, string code, MetadataReference[] references)
    {
        using MemoryStream image = new();
        Assert.True(CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(code)], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).Emit(image).Success, $"{name} does not compile");
        return MetadataReference.CreateFromImage(image.ToArray());
    }
}
