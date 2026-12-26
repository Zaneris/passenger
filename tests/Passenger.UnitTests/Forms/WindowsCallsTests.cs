using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.VisualBasic;
using Passenger.Core;
using Passenger.WindowsForms.Analyzers;

namespace Passenger.UnitTests.Forms;

/// <summary>What is told of the calls an app makes to Windows by hand: each that isn't there on macOS or Linux, at the call, and none that isn't reached there.</summary>
public sealed class WindowsCallsTests
{
    /// <summary>What an app may write around such a call, a call marked "// !" where it is reached off Windows.</summary>
    private static readonly (string Shape, string Code)[] Shapes =
    [
        ("alone", "Call(); // !"),
        ("asked for", "if (OperatingSystem.IsWindows())\n{\n    Call();\n}\nelse\n{\n    Call(); // !\n}"),
        ("asked for otherwise", "if (!OperatingSystem.IsWindows())\n{\n    Call(); // !\n}\nCall(); // !"),
        ("left before", "if (!OperatingSystem.IsWindows())\n{\n    return;\n}\nCall();"),
        ("thrown before", "if (!OperatingSystem.IsWindows())\n{\n    throw new PlatformNotSupportedException();\n}\nCall();"),
        ("by a version", "if (OperatingSystem.IsWindowsVersionAtLeast(10))\n{\n    Call();\n}"),
        ("by a name", "if (OperatingSystem.IsOSPlatform(\"Windows\") && text.Length > 0)\n{\n    Call();\n}"),
        ("by the runtime's word", "if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))\n{\n    Call();\n}"),
        ("of another system", "if (OperatingSystem.IsMacOS())\n{\n    Call(); // !\n}"),
        ("one of two", "if (OperatingSystem.IsWindows() || text.Length > 0)\n{\n    Call(); // !\n}"),
        ("in an expression", "int made = OperatingSystem.IsWindows() ? Call() : 0;"),
        ("after an and", "bool made = OperatingSystem.IsWindows() && Call() == 0;"),
        ("after an or", "bool made = !OperatingSystem.IsWindows() || Call() == 0;"),
        ("kept in a variable", "bool here = OperatingSystem.IsWindows();\nif (here)\n{\n    Call();\n}"),
        ("kept in one changed later", "bool here = OperatingSystem.IsWindows();\nhere = text.Length > 0;\nif (here)\n{\n    Call(); // !\n}"),
        ("in a loop", "while (OperatingSystem.IsWindows())\n{\n    Call();\n}\nforeach (char each in text)\n{\n    Call(); // !\n}"),
        ("in a try", "try\n{\n    Call(); // !\n}\ncatch (Exception)\n{\n    Call(); // !\n}\nfinally\n{\n    Call(); // !\n}"),
        ("in a handler of what is asked", "try\n{\n    if (!OperatingSystem.IsWindows())\n    {\n        return;\n    }\n    Call();\n}\ncatch (Exception)\n{\n    Call(); // !\n}"),
        ("in a lambda", "Action later = () => Call(); // !\nlater();"),
        ("in a lambda made on Windows", "if (OperatingSystem.IsWindows())\n{\n    Action later = () => Call();\n    later();\n}"),
        ("in a lambda in a try", "try\n{\n    if (text.Length > 0)\n    {\n        return;\n    }\n    Action later = () => Call(); // !\n    later();\n}\ncatch (Exception)\n{\n    Call(); // !\n}"),
        ("in a local function", "Later();\nvoid Later() => Call(); // !"),
        ("in a local function named on Windows", "if (OperatingSystem.IsWindows())\n{\n    Later();\n}\nvoid Later() => Call();"),
        ("handed over", "Func<int> kept = Call; // !"),
        ("left out of the build", "#if NEVER\nCall();\n#endif"),
        ("by a switch", "switch (OperatingSystem.IsWindows())\n{\n    case true:\n        Call();\n        break;\n    default:\n        Call(); // !\n        break;\n}"),
    ];

    [Fact]
    public Task A_call_is_told_where_it_is_reached_off_Windows() => Cases.EachAsync(Shapes, async shape =>
    {
        string text = Written(shape.Code, attribute: string.Empty);
        Assert.Equal(Marked(text), await Told(text, new WindowsCalls()));
    }, shape => shape.Shape);

    /// <summary>.NET's own analyzer follows the same questions for its own members (CA1416): of each shape it tells the same calls, where the function says it is Windows' alone.</summary>
    [Fact]
    public Task What_is_reached_is_what_NETs_own_analyzer_finds_reached() => Cases.EachAsync(Shapes.Where(shape => !Unlike.Contains(shape.Shape)), async shape =>
    {
        string text = Written(shape.Code, attribute: "[System.Runtime.Versioning.SupportedOSPlatform(\"windows\")]");
        Assert.Equal(Marked(text), await Told(text, Platforms.Value));
    }, shape => shape.Shape);

    /// <summary>Where .NET's tells more: it takes no answer to the question from the cases of a switch.</summary>
    private static readonly string[] Unlike = ["by a switch"];

    private static readonly Lazy<DiagnosticAnalyzer> Platforms = new(() => (DiagnosticAnalyzer)Activator.CreateInstance(Assembly.LoadFrom(Path.Combine(Dotnet.Root(), "sdk", VersionOrder.Newest(Directory.GetDirectories(Path.Combine(Dotnet.Root(), "sdk")).Select(Path.GetFileName).OfType<string>())!,
        "Sdks", "Microsoft.NET.Sdk", "analyzers", "Microsoft.CodeAnalysis.NetAnalyzers.dll")).GetType("Microsoft.NetCore.Analyzers.InteropServices.PlatformCompatibilityAnalyzer", throwOnError: true)!)!);

    [Fact]
    public Task Only_a_function_that_is_not_there_is_told() => Cases.EachAsync(((string What, Func<Task> Check)[])[
        ("one answered", () => None("[DllImport(\"user32.dll\")] static extern int GetWindowRect(int window, int place);")),
        ("one answered by its letters' name", () => None("[DllImport(\"user32.dll\", CharSet = CharSet.Auto)] static extern int SendMessage(int window, int message, int one, int two);")),
        ("one answered of a [LibraryImport]", () => None("[LibraryImport(\"user32.dll\", EntryPoint = \"SendMessageW\")] private static partial int Send(int window, int message, int one, int two); private static partial int Send(int window, int message, int one, int two) => 0;", "Send")),
        ("one nobody answers", () => Is("[DllImport(\"user32.dll\")] static extern bool UnloadKeyboardLayout(bool on);", "PWF1001")),
        ("one by another name", () => Is("[DllImport(\"kernel32\", EntryPoint = \"SetSuspendState\")] static extern int Sleep();", "PWF1001")),
        ("one of a library of Windows' nobody answers", () => Is("[DllImport(\"setupapi.dll\")] static extern int SetupDiGetClassDevs();", "PWF1001")),
        ("one of a library made for Windows", () => Is("[DllImport(\"Scale.dll\")] static extern int Weigh();", "PWF1002")),
        ("one of a library each system has its own of", () => None("[DllImport(\"scale\")] static extern int Weigh();")),
        ("a method that says it is Windows' alone", () => None("[DllImport(\"user32.dll\")] static extern bool UnloadKeyboardLayout(bool on); [System.Runtime.Versioning.SupportedOSPlatform(\"windows\")]")),
        ("a class that says it is Windows' alone, as the rule's help tells", async () => Assert.Empty(await Of(Compiled(
            "using System.Runtime.InteropServices;\n[System.Runtime.Versioning.SupportedOSPlatform(\"windows\")] class C { [DllImport(\"user32.dll\")] static extern bool UnloadKeyboardLayout(bool on); static void M() => UnloadKeyboardLayout(true); }"), new WindowsCalls()))),
        ("a function that says it is Windows' alone", () => None("[System.Runtime.Versioning.SupportedOSPlatform(\"windows\")] [DllImport(\"user32.dll\")] static extern bool UnloadKeyboardLayout(bool on);")),
        ("Visual Basic's", async () => Assert.Equal(["PWF1001 5"], await Of(VisualBasicCompilation.Create("App", [VisualBasicSyntaxTree.ParseText(Visual, cancellationToken: TestContext.Current.CancellationToken)], References,
            new VisualBasicCompilationOptions(OutputKind.DynamicallyLinkedLibrary)), new WindowsCalls())))], row => row.Check(), row => row.What);

    /// <summary>A component an app makes, by its class, by the interface that names it, or as a control on a form, in a designer's code too.</summary>
    [Fact]
    public Task A_component_of_Windows_is_told_where_it_is_made() => Cases.EachAsync(((string What, string Made, string[] Told)[])
        [
            ("by its class", "new Player()", ["PWF1003 4"]),
            ("by its interface", "new Sheet()", ["PWF1003 4"]),
            ("a control on a form", "new AxPlayer()", ["PWF1003 4"]),
            ("one that is made elsewhere too", "new OpenDialog()", []),
            ("a class of the app's own", "new Plain()", []),
            ("asked for first", "OperatingSystem.IsWindows() ? new Player() : null", []),
        ], async row => Assert.Equal(row.Told, await Of(Compiled("// <auto-generated/>\nusing System; using System.Runtime.InteropServices;\nclass C\n{ " + $"object made = {row.Made}; }}\n" + Components), new WindowsComponents())), row => row.What);

    /// <summary>The components said to be made off Windows are, asked of what makes them.</summary>
    [Fact]
    public unsafe void Each_component_left_untold_is_made()
    {
        Guid unknown = new("00000000-0000-0000-C000-000000000046");
        foreach (Guid id in WindowsComponents.Made)
        {
            nint made = 0;
            Assert.True(Win32.ComCalls.CoCreateInstance(&id, 0, 1, &unknown, &made) == 0 && made != 0, $"{id} isn't made, so an app that makes it is told nothing");
            System.Runtime.InteropServices.Marshal.Release(made);
        }
    }

    /// <summary>What is told names the function and its library in whichever language it is asked for, with nothing left unfilled.</summary>
    [Fact]
    public async Task What_is_told_is_said_in_each_language_with_its_names_in_place()
    {
        ImmutableArray<Diagnostic> found = await Compiled(Written("Call();", string.Empty)).WithAnalyzers([new WindowsCalls()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        Diagnostic told = Assert.Single(found);
        string[] said = [.. ((string[])["en", "de", "ja", "pa"]).Select(language => told.GetMessage(System.Globalization.CultureInfo.GetCultureInfo(language)))];
        Assert.All(said, words => Assert.True(words.Contains("UnloadKeyboardLayout", StringComparison.Ordinal) && words.Contains("user32.dll", StringComparison.Ordinal) && !words.Contains('{'), words));
        Assert.Equal(said.Length, said.Distinct().Count());
    }

    private const string Components = """
        [ComImport, Guid("6BF52A52-394A-11D3-B153-00C04F79FAA6")] class Player { }
        [ComImport, Guid("00020819-0000-0000-C000-000000000046")] class SheetClass { }
        [ComImport, Guid("000208D8-0000-0000-C000-000000000046"), CoClass(typeof(SheetClass))] interface Sheet { }
        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class OpenDialog { }
        class Plain { }
        class AxPlayer : System.Windows.Forms.AxHost { }
        namespace System.Windows.Forms { public class AxHost { } }
        """;

    private const string Visual = """
        Imports System
        Class C
            Declare Auto Function UnloadKeyboardLayout Lib "user32" (ByVal flag As Boolean) As Boolean
            Shared Sub M()
                UnloadKeyboardLayout(True)
                If OperatingSystem.IsWindows() Then UnloadKeyboardLayout(False)
            End Sub
        End Class
        """;

    private static Task None(string declared, string? called = null) => Declared(declared, [], called);

    private static Task Is(string declared, string id) => Declared(declared, [id], null);

    private static async Task Declared(string declared, string[] ids, string? called)
    {
        string name = called ?? declared[..declared.LastIndexOf('(')].Split("static extern ")[^1].Split('(')[0].Split(' ')[^1];
        string arguments = string.Join(", ", Enumerable.Repeat("default", declared.Split(name + "(")[1].Split(')')[0].Split(',', StringSplitOptions.RemoveEmptyEntries).Length));
        string text = $"using System.Runtime.InteropServices;\npartial class C\n{{\n    {declared}\n    static void M() => {name}({arguments});\n}}\n";
        Assert.Equal(ids.Select(id => $"{id} 5"), await Of(Compiled(text), new WindowsCalls()));
    }

    private static string Written(string code, string attribute) => "using System;\nusing System.Runtime.InteropServices;\nclass C\n{\n    " + attribute + "[DllImport(\"user32.dll\", EntryPoint = \"UnloadKeyboardLayout\")] static extern int Call();\n    static void M(string text)\n    {\n"
        + code + "\n    }\n}\n";

    private static int[] Marked(string text) => [.. text.Split('\n').Index().Where(line => line.Item.EndsWith("// !", StringComparison.Ordinal)).Select(line => line.Index + 1)];

    private static async Task<int[]> Told(string text, DiagnosticAnalyzer analyzer) => [.. (await Of(Compiled(text), analyzer)).Select(said => int.Parse(said.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture))];

    internal static readonly MetadataReference[] References = [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Where(path => Path.GetFileName(path) is "System.Private.CoreLib.dll" or "System.Runtime.dll" or "System.Runtime.InteropServices.dll" or "System.Linq.dll" or "System.Diagnostics.Process.dll" or "System.ComponentModel.Primitives.dll" or "System.Console.dll" or "System.Security.Cryptography.dll" or "System.Threading.Thread.dll" or "Microsoft.VisualBasic.Core.dll").Select(path => MetadataReference.CreateFromFile(path))];

    private static CSharpCompilation Compiled(string text) => CSharpCompilation.Create("App", [CSharpSyntaxTree.ParseText(text, cancellationToken: TestContext.Current.CancellationToken)], References,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

    /// <summary>What an analyzer tells of code that compiles: the id and the line of each, in their order.</summary>
    private static async Task<string[]> Of(Compilation app, DiagnosticAnalyzer analyzer)
    {
        Assert.Empty(app.GetDiagnostics(TestContext.Current.CancellationToken).Where(each => each.Severity == DiagnosticSeverity.Error));
        ImmutableArray<Diagnostic> found = await app.WithAnalyzers([analyzer], new AnalyzerOptions([], new Newest())).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return [.. found.OrderBy(each => each.Location.SourceSpan.Start).Select(each => $"{each.Id} {each.Location.GetLineSpan().StartLinePosition.Line + 1}")];
    }

    /// <summary>What a build says of an app for the newest .NET, without which .NET's own analyzer tells nothing.</summary>
    private sealed class Newest : AnalyzerConfigOptionsProvider
    {
        private static readonly Said Every = new();

        public override AnalyzerConfigOptions GlobalOptions => Every;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Every;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Every;

        private sealed class Said : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value)
            {
                value = key switch { "build_property.TargetFramework" => "net11.0", "build_property.TargetFrameworkIdentifier" => FrameworkNames.NetCoreApp, "build_property.TargetFrameworkVersion" => "v11.0", _ => null };
                return value is not null;
            }
        }
    }
}
