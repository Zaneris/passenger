using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Passenger.UnitTests.Unity;
using Passenger.Unity.Analyzers;

namespace Passenger.UnitTests.Web;

/// <summary>The methods .NET Framework's ASP.NET calls by their names alone, which the server would call unused and offer to delete.</summary>
public sealed class AspNetMethodsTests
{
    [Fact]
    public async Task What_aspnet_calls_by_its_name_is_never_said_unused_and_nothing_else_is_kept_from_it()
    {
        const string Code = """
            namespace System.Web { public class HttpApplication { } }
            namespace System.Web.UI
            {
                public class TemplateControl { }
                public class Page : TemplateControl { }
                public class UserControl : TemplateControl { }
            }

            public class Base : System.Web.UI.Page { }

            public class Orders : Base
            {
                private void Page_Load() { }
                private void page_prerender() { }
                private void Page_Other() { }
                private void Application_Start() { }
            }

            public class Menu : System.Web.UI.UserControl
            {
                private void Page_Init() { }
            }

            public class Global : System.Web.HttpApplication
            {
                private void Application_Start() { }
                private void Session_End() { }
                private void Page_Load() { }
            }

            public class Plain
            {
                private void Page_Load() { }
            }
            """;
        CSharpCompilation compilation = CSharpCompilation.Create("Pages", [CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers([UnityTests.Unused.Value, new AspNetMethods()],
            new CompilationWithAnalyzersOptions(new AnalyzerOptions([]), null, concurrentAnalysis: false, logAnalyzerExecutionTime: false, reportSuppressedDiagnostics: true))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Global.Application_Start", "Global.Session_End", "Menu.Page_Init", "Orders.Page_Load", "Orders.page_prerender"], Said(suppressed: true));
        Assert.Equal(["Global.Page_Load", "Orders.Application_Start", "Orders.Page_Other", "Plain.Page_Load"], Said(suppressed: false));

        IEnumerable<string> Said(bool suppressed) => found.Where(d => d.IsSuppressed == suppressed).Select(d => d.GetMessage(CultureInfo.InvariantCulture)).Order(StringComparer.Ordinal);
    }
}
