using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.VisualBasic;
using Passenger.WindowsForms.Analyzers;
using Passenger.WindowsForms.Fixes;

namespace Passenger.UnitTests.Forms;

/// <summary>What is offered at a call only Windows has (<see cref="OnlyOnWindows"/>), in C# and Visual Basic: each leaves code that compiles and of which nothing is told any more.</summary>
public sealed class WindowsFixesTests
{
    private const string Statement = "Statement", Otherwise = "Otherwise", Leave = "Leave", Value = "Value", Method = "Method";

    /// <summary>A method's body, and what each change offered makes of it. One not named is not offered, but for the method itself, which can always be marked, and for
    /// another way elsewhere with nothing in it.</summary>
    private static readonly (string Code, (string What, string Becomes)[] Offered)[] CSharp =
    [
        ("// Why.\nCall(1); // So.", [(Statement, "// Why.\nif (OperatingSystem.IsWindows())\n{\n    Call(1);\n} // So."), (Otherwise, "// Why.\nif (OperatingSystem.IsWindows())\n{\n    Call(1);\n}\nelse\n{\n} // So.")]),
        ("Call();\nUse(2);", [(Statement, "if (OperatingSystem.IsWindows())\n{\n    Call();\n}\nUse(2);"), (Leave, "if (!OperatingSystem.IsWindows())\n{\n    return;\n}\n\nCall();\nUse(2);")]),
        ("int made = Call();\nUse(made);", [(Value, "int made = OperatingSystem.IsWindows() ? Call() : 0;\nUse(made);"),
            (Otherwise, "int made;\nif (OperatingSystem.IsWindows())\n{\n    made = Call();\n}\nelse\n{\n    made = 0;\n}\nUse(made);"), (Leave, "if (!OperatingSystem.IsWindows())\n{\n    return;\n}\n\nint made = Call();\nUse(made);")]),
        ("Use(Call());", [(Value, "Use(OperatingSystem.IsWindows() ? Call() : 0);"), (Statement, "if (OperatingSystem.IsWindows())\n{\n    Use(Call());\n}")]),
        ("if (text.Length > 0 || text == \"\") Call();", [(Statement, "if ((text.Length > 0 || text == \"\") && OperatingSystem.IsWindows()) Call();")]),
        ("if (text.Length > 0) Call(); else Use(1);", []),
        ("if (!Get(out int on))\n{\n    Use(1);\n}", [(Value, "if (!(OperatingSystem.IsWindows() && Get(out int on)))\n{\n    Use(1);\n}")]),
        // What the call gives besides has a value where the call was made and said yes, and nowhere else.
        ("if (Get(out int on))\n{\n    Use(on);\n}", [(Value, "if (OperatingSystem.IsWindows() && Get(out int on))\n{\n    Use(on);\n}")]),
        ("if (!Get(out int on))\n{\n    return;\n}\nUse(on);", [(Value, "if (!(OperatingSystem.IsWindows() && Get(out int on)))\n{\n    return;\n}\nUse(on);")]),
        ("if (!Get(out int on))\n{\n    Use(1);\n}\nUse(on);", []),
        ("bool made = Get(out int on);\nUse(on);", [(Otherwise, "bool made;\nint on;\nif (OperatingSystem.IsWindows())\n{\n    made = Get(out on);\n}\nelse\n{\n    made = false;\n    on = 0;\n}\nUse(on);")]),
        ("int made = Ask(out int on);\nUse(made + on);", [(Otherwise, "int made;\nint on;\nif (OperatingSystem.IsWindows())\n{\n    made = Ask(out on);\n}\nelse\n{\n    made = 0;\n    on = 0;\n}\nUse(made + on);")]),
        ("Own(out int here);\nvoid Own(out int on)\n{\n    int made = Ask(out on);\n    Use(made);\n}", []),
        ("int on = 1;\nint made = Ask(out on);\nUse(made + on);", [(Value, "int on = 1;\nint made = OperatingSystem.IsWindows() ? Ask(out on) : 0;\nUse(made + on);")]),
        ("int on;\nGet(out on);\nUse(on);", [(Statement, "int on;\non = 0;\nif (OperatingSystem.IsWindows())\n{\n    Get(out on);\n}\nUse(on);"),
            (Otherwise, "int on;\nif (OperatingSystem.IsWindows())\n{\n    Get(out on);\n}\nelse\n{\n    on = 0;\n}\nUse(on);")]),
        ("int on = 1;\nGet(out on);\nUse(on);", [(Statement, "int on = 1;\nif (OperatingSystem.IsWindows())\n{\n    Get(out on);\n}\nUse(on);")]),
        ("Use(1);\nGet(out int on);\nUse(on);", [(Statement, "Use(1);\nint on = 0;\nif (OperatingSystem.IsWindows())\n{\n    Get(out on);\n}\nUse(on);"),
            (Otherwise, "Use(1);\nint on;\nif (OperatingSystem.IsWindows())\n{\n    Get(out on);\n}\nelse\n{\n    on = 0;\n}\nUse(on);")]),
        ("Func<int> later = () =>\n{\n    return Call();\n};", [(Value, "Func<int> later = () =>\n{\n    return OperatingSystem.IsWindows() ? Call() : 0;\n};"),
            (Otherwise, "Func<int> later = () =>\n{\n    if (OperatingSystem.IsWindows())\n    {\n        return Call();\n    }\n    else\n    {\n        return 0;\n    }\n};")]),
        ("using (IDisposable held = Hold(Call()))\n{\n    Use(1);\n}", [(Value, "using (IDisposable held = Hold(OperatingSystem.IsWindows() ? Call() : 0))\n{\n    Use(1);\n}"),
            (Statement, "if (OperatingSystem.IsWindows())\n{\n    using (IDisposable held = Hold(Call()))\n    {\n        Use(1);\n    }\n}")]),
        ("using IDisposable held = Hold(Call());\nUse(1);", [(Value, "using IDisposable held = Hold(OperatingSystem.IsWindows() ? Call() : 0);\nUse(1);")]),
        ("Func<Task> later = async () =>\n{\n    await Task.Delay(Call());\n};", [(Value, "Func<Task> later = async () =>\n{\n    await Task.Delay(OperatingSystem.IsWindows() ? Call() : 0);\n};"),
            (Statement, "Func<Task> later = async () =>\n{\n    if (OperatingSystem.IsWindows())\n    {\n        await Task.Delay(Call());\n    }\n};")]),
        ("Action later = () => Call();", []),
        ("Func<int> later = () => 1 + Call() * 2;", [(Value, "Func<int> later = () => 1 + (OperatingSystem.IsWindows() ? Call() : 0) * 2;")]),
        ("Func<int, int> later = Call;", []),
        // What is awaited, gone through or asked for a member is no default by itself, which would throw there (#4039); a task given on is one that is done.
        ("Func<Task> later = async () =>\n{\n    int on = await Later();\n    Use(on);\n};", [(Value, "Func<Task> later = async () =>\n{\n    int on = OperatingSystem.IsWindows() ? await Later() : 0;\n    Use(on);\n};"), (Otherwise, "Func<Task> later = async () =>\n{\n    int on;\n    if (OperatingSystem.IsWindows())\n    {\n        on = await Later();\n    }\n    else\n    {\n        on = 0;\n    }\n    Use(on);\n};")]),
        ("Func<Task> later = async () => Use(await Later().ConfigureAwait(false));", [(Value, "Func<Task> later = async () => Use(OperatingSystem.IsWindows() ? await Later().ConfigureAwait(false) : 0);")]),
        ("Func<Task> later = async () =>\n{\n    await Wait();\n};", [(Statement, "Func<Task> later = async () =>\n{\n    if (OperatingSystem.IsWindows())\n    {\n        await Wait();\n    }\n};")]),
        ("Func<Task> later = () => Wait();", [(Value, "Func<Task> later = () => OperatingSystem.IsWindows() ? Wait() : Task.CompletedTask;")]),
        ("Func<Task<int>> later = () =>\n{\n    return Later();\n};", [(Value, "Func<Task<int>> later = () =>\n{\n    return OperatingSystem.IsWindows() ? Later() : Task.FromResult(0);\n};"), (Otherwise, "Func<Task<int>> later = () =>\n{\n    if (OperatingSystem.IsWindows())\n    {\n        return Later();\n    }\n    else\n    {\n        return Task.FromResult(0);\n    }\n};")]),
        ("foreach (char each in Named())\n{\n    Use(each);\n}", [(Statement, "if (OperatingSystem.IsWindows())\n{\n    foreach (char each in Named())\n    {\n        Use(each);\n    }\n}")]),
        ("Use(Named().Length);", [(Value, "Use(OperatingSystem.IsWindows() ? Named().Length : 0);"), (Statement, "if (OperatingSystem.IsWindows())\n{\n    Use(Named().Length);\n}")]),
        ("int? size = Named()?.Length;", [(Value, "int? size = (OperatingSystem.IsWindows() ? Named() : null)?.Length;"), (Otherwise, "int? size;\nif (OperatingSystem.IsWindows())\n{\n    size = (Named()?.Length);\n}\nelse\n{\n    size = null;\n}")]),
        ("Func<int> later = () =>\n{\n    using (Hold(Call()))\n    {\n        return 1;\n    }\n};", [(Value, "Func<int> later = () =>\n{\n    using (Hold(OperatingSystem.IsWindows() ? Call() : 0))\n    {\n        return 1;\n    }\n};"), (Otherwise, "Func<int> later = () =>\n{\n    if (OperatingSystem.IsWindows())\n    {\n        using (Hold(Call()))\n        {\n            return 1;\n        }\n    }\n    else\n    {\n        return 0;\n    }\n};")]),
        ("Action later = () =>\n{\n    using (Hold(Call()))\n    {\n        return;\n    }\n};", [(Value, "Action later = () =>\n{\n    using (Hold(OperatingSystem.IsWindows() ? Call() : 0))\n    {\n        return;\n    }\n};"), (Statement, "Action later = () =>\n{\n    if (OperatingSystem.IsWindows())\n    {\n        using (Hold(Call()))\n        {\n            return;\n        }\n    }\n};")]),
    ];

    private static readonly (string Code, (string What, string Becomes)[] Offered)[] VisualBasic =
    [
        ("Ask(True) ' So.", [(Statement, "If OperatingSystem.IsWindows() Then\n    Ask(True)\nEnd If ' So.")]),
        ("If text.Length > 0 Then Ask(True)", [(Statement, "If text.Length > 0 AndAlso OperatingSystem.IsWindows() Then Ask(True)")]),
        ("If text.Length > 0 Then Ask(True) : Use(1)", []),
        ("If Not Ask(True) Then Use(1)", [(Value, "If Not (OperatingSystem.IsWindows() AndAlso Ask(True)) Then Use(1)")]),
        ("Dim made As Boolean = Ask(True)", [(Value, "Dim made As Boolean = OperatingSystem.IsWindows() AndAlso Ask(True)"),
            (Otherwise, "Dim made As Boolean\n\nIf OperatingSystem.IsWindows() Then\n    made = Ask(True)\nElse\n    made = Nothing\nEnd If")]),
        // A number has a value by itself, a text has none.
        ("Dim place As Integer\nDim made As Boolean = Find(place)\nUse(place)", [(Value, "Dim place As Integer\nDim made As Boolean = OperatingSystem.IsWindows() AndAlso Find(place)\nUse(place)")]),
        ("Dim name As String\nDim made As Boolean = Tell(name)\nUse(name.Length)", []),
        ("Dim later = Sub() Ask(True)", []),
    ];

    [Fact]
    public Task What_is_offered_compiles_and_is_told_of_no_more() => Cases.EachAsync(CSharp.Select(row => (Row: row, IsCSharp: true)).Concat(VisualBasic.Select(row => (Row: row, IsCSharp: false))), async each =>
    {
        ((string code, (string What, string Becomes)[] expected), bool isCSharp) = each;
        using AdhocWorkspace workspace = Workspace();
        Document document = Added(workspace, Written(code, isCSharp), isCSharp);
        Dictionary<string, string> made = await MadeAsync(document, Assert.Single(await ToldAsync(document, new WindowsCalls())), new OnlyOnWindows(), new WindowsCalls());
        foreach ((string what, string becomes) in expected)
        {
            Assert.Equal(Written(becomes, isCSharp), made.GetValueOrDefault(what));
        }
        Assert.Equal([Method], made.Keys.Except(expected.Select(offer => offer.What)).Except([Otherwise, Leave]));
    }, each => each.Row.Code);

    /// <summary>A program left where it starts would end before it has begun, and a form left before its controls are made is an empty one.</summary>
    [Fact]
    public Task No_way_out_is_offered_where_a_program_starts_or_an_object_is_made() => Cases.EachAsync(((string Holder, bool IsOffered)[])[("void Show(string text)", true), ("static void Main(string text)", false), ("public C(string text)", false)], async row =>
    {
        using AdhocWorkspace workspace = Workspace();
        Document document = Added(workspace, Written("Call();\nUse(2);", isCSharp: true).Replace("static void M(string text)", row.Holder, StringComparison.Ordinal), isCSharp: true);
        Assert.Equal(row.IsOffered, (await MadeAsync(document, Assert.Single(await ToldAsync(document, new WindowsCalls())), new OnlyOnWindows(), new WindowsCalls())).ContainsKey(Leave));
    }, row => row.Holder);

    /// <summary>A workspace of both languages: Visual Basic's part is another version than the rest, by which Roslyn doesn't find it by itself.</summary>
    internal static AdhocWorkspace Workspace() => new(MefHostServices.Create(MefHostServices.DefaultAssemblies.Append(Assembly.Load("Microsoft.CodeAnalysis.VisualBasic.Workspaces")).Distinct()));

    internal static Document Added(AdhocWorkspace workspace, string text, bool isCSharp)
    {
        Project project = workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Default, "App", "App", isCSharp ? LanguageNames.CSharp : LanguageNames.VisualBasic, metadataReferences: WindowsCallsTests.References,
            compilationOptions: isCSharp ? new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary) : new VisualBasicCompilationOptions(OutputKind.DynamicallyLinkedLibrary)));
        return workspace.AddDocument(project.Id, isCSharp ? "App.cs" : "App.vb", SourceText.From(text));
    }

    /// <summary>What each change offered at a place makes of a file, by the change's key: of none is anything told any more.</summary>
    internal static async Task<Dictionary<string, string>> MadeAsync(Document document, Diagnostic told, CodeFixProvider offers, DiagnosticAnalyzer analyzer)
    {
        List<CodeAction> offered = [];
        await offers.RegisterCodeFixesAsync(new CodeFixContext(document, told, (action, _) => offered.Add(action), TestContext.Current.CancellationToken));
        Dictionary<string, string> made = [];
        foreach (CodeAction action in offered)
        {
            ApplyChangesOperation change = Assert.IsType<ApplyChangesOperation>(Assert.Single(await action.GetOperationsAsync(TestContext.Current.CancellationToken)));
            string text = (await change.ChangedSolution.GetDocument(document.Id)!.GetTextAsync(TestContext.Current.CancellationToken)).ToString().ReplaceLineEndings("\n");
            made.Add(action.EquivalenceKey!, text);
            // Read anew, as a tree put together by hand may say what its text doesn't.
            Assert.Empty(await ToldAsync(document.WithText(SourceText.From(text)), analyzer));
        }
        return made;
    }

    /// <summary>What an analyzer tells of a file that compiles.</summary>
    internal static async Task<ImmutableArray<Diagnostic>> ToldAsync(Document document, DiagnosticAnalyzer analyzer)
    {
        Compilation app = (await document.Project.GetCompilationAsync(TestContext.Current.CancellationToken))!;
        Assert.Empty(app.GetDiagnostics(TestContext.Current.CancellationToken).Where(each => each.Severity == DiagnosticSeverity.Error));
        return await app.WithAnalyzers([analyzer]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }

    private static string Written(string code, bool isCSharp) => isCSharp
        ? "using System;\nusing System.Runtime.InteropServices;\nusing System.Threading.Tasks;\nclass C\n{\n    [DllImport(\"user32.dll\", EntryPoint = \"PassengerAnswersNoSuchFunction\")] static extern int Call(int on = 0);\n    [DllImport(\"user32.dll\", EntryPoint = \"PassengerAnswersNoSuchFunction\")] static extern bool Get(out int on);\n    [DllImport(\"user32.dll\", EntryPoint = \"PassengerAnswersNoSuchFunction\")] static extern int Ask(out int on);\n"
            + string.Concat(((string[])["Task<int> Later()", "Task Wait()", "string Named()"]).Select(each => $"    [DllImport(\"user32.dll\", EntryPoint = \"PassengerAnswersNoSuchFunction\")] static extern {each};\n"))
            + $"    static void Use(int on) {{ }}\n    static IDisposable Hold(int on) => null!;\n    static void M(string text)\n    {{\n        {Indented(code)}\n    }}\n}}\n"
        : "Imports System\nClass C\n    Declare Auto Function Ask Lib \"user32\" Alias \"PassengerAnswersNoSuchFunction\" (ByVal flag As Boolean) As Boolean\n    Declare Auto Function Find Lib \"user32\" Alias \"PassengerAnswersNoSuchFunction\" (ByRef place As Integer) As Boolean\n    Declare Auto Function Tell Lib \"user32\" Alias \"PassengerAnswersNoSuchFunction\" (ByRef name As String) As Boolean\n    Shared Sub Use(flag As Integer)\n    End Sub\n    Shared Sub M(text As String)\n        "
            + $"{Indented(code)}\n    End Sub\nEnd Class\n";

    private static string Indented(string code) => code.Replace("\n", "\n        ", StringComparison.Ordinal).Replace("        \n", "\n", StringComparison.Ordinal);
}
