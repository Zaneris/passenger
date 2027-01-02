using Microsoft.CodeAnalysis;
using Passenger.WindowsForms.Analyzers;
using Passenger.WindowsForms.Fixes;

namespace Passenger.UnitTests.Forms;

/// <summary>What of .NET's works on Windows alone (<see cref="WindowsMembers"/>), told by .NET's own marks and by what Passenger answers elsewhere (Areas.txt).</summary>
public sealed class WindowsMembersTests
{
    private static readonly (string Code, string? Told)[] Rows =
    [
        ("Console.Beep(500, 1);", "Console.Beep"),
        ("string title = Console.Title;", "Console.Title"),
        // Its other half works everywhere.
        ("Console.Title = text;", null),
        ("File.Encrypt(text);", "File.Encrypt"),
        ("Action<string> later = File.Encrypt;", "File.Encrypt"),
        ("ProcessStartInfo made = new() { Domain = text };", "ProcessStartInfo.Domain"),
        ("Type? made = Type.GetTypeFromProgID(text);", "Type.GetTypeFromProgID"),
        // Marked as Windows' own, and answered elsewhere by Passenger.
        ("new Thread(() => { }).SetApartmentState(ApartmentState.STA);", null),
        ("if (OperatingSystem.IsWindows())\n{\n    Console.Beep(500, 1);\n}", null),
        ("Console.WriteLine(text);", null),
        // Of a type that works but for a few members, those alone.
        ("RSACryptoServiceProvider kept = new(new CspParameters());", "RSACryptoServiceProvider"),
        ("RSACryptoServiceProvider made = new();", null),
        // Somebody else's, or the app's: the SDK marks whatever is built for Windows.
        ("Own.Works();", null),
    ];

    [Fact]
    public Task What_works_on_Windows_alone_is_told_where_it_is_asked() => Cases.EachAsync(Rows, async row =>
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Document document = WindowsFixesTests.Added(workspace, Written(row.Code), isCSharp: true);
        Diagnostic[] told = [.. await WindowsFixesTests.ToldAsync(document, new WindowsMembers())];
        Assert.Equal(row.Told is null ? 0 : 1, told.Length);
        if (row.Told is not null)
        {
            Assert.Contains(row.Told, told[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            Assert.NotEmpty(await WindowsFixesTests.MadeAsync(document, told[0], new OnlyOnWindows(), new WindowsMembers()));
        }
    }, row => row.Code);

    /// <summary>What an app with a WebView2 asks of it, over what stands in for its browser off Windows.</summary>
    [Fact]
    public async Task A_member_of_WebView2s_that_nobody_answers_is_told_and_no_other()
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Document document = WindowsFixesTests.Added(workspace, "using Microsoft.Web.WebView2.Core;\nclass C\n{\n    static void M(CoreWebView2 core)\n    {\n        core.Navigate(core.Source);\n        core.OpenDevToolsWindow();\n    }\n}\n", isCSharp: true);
        document = document.Project.AddMetadataReference(MetadataReference.CreateFromFile(WebView2FaceTests.Built)).GetDocument(document.Id)!;
        Assert.Contains("CoreWebView2.OpenDevToolsWindow", Assert.Single(await WindowsFixesTests.ToldAsync(document, new WindowsMembers())).GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>Most of its members are awaited, where nothing throws: the value taken elsewhere is of what is awaited, and of all that is written after a question mark (#4039).</summary>
    [Fact]
    public Task A_member_of_WebView2s_that_is_awaited_has_its_value_elsewhere() => Cases.EachAsync(((string Code, string? Becomes)[])
    [
        ("await core.PrintToPdfAsync(text);", null),
        ("bool made = await core.PrintToPdfAsync(text);", "bool made = OperatingSystem.IsWindows() && await core.PrintToPdfAsync(text);"),
        ("Task<bool> later = core.PrintToPdfAsync(text);", "Task<bool> later = OperatingSystem.IsWindows() ? core.PrintToPdfAsync(text) : Task.FromResult(false);"),
        ("bool? made = core?.PrintToPdfAsync(text).Result;", "bool? made = OperatingSystem.IsWindows() ? (core?.PrintToPdfAsync(text).Result) : null;"),
    ], async row =>
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Document document = WindowsFixesTests.Added(workspace, InPage(row.Code), isCSharp: true);
        document = document.Project.AddMetadataReference(MetadataReference.CreateFromFile(WebView2FaceTests.Built)).GetDocument(document.Id)!;
        Diagnostic told = Assert.Single(await WindowsFixesTests.ToldAsync(document, new WindowsMembers()));
        Assert.Equal(row.Becomes is null ? null : InPage(row.Becomes), (await WindowsFixesTests.MadeAsync(document, told, new OnlyOnWindows(), new WindowsMembers())).GetValueOrDefault("Value"));

        static string InPage(string code) => "using System;\nusing System.Threading.Tasks;\nusing Microsoft.Web.WebView2.Core;\nclass C\n{\n    static async Task M(CoreWebView2 core, string text)\n    {\n        await Task.Yield();\n        "
            + $"{code}\n    }}\n}}\n";
    }, row => row.Code);

    private static readonly (string Code, string? Told)[] OfPages =
    [
        ("shown.Navigate(shown.Document);", null), ("shown.Print();", "WebBrowser.Print"), ("shown.ProgressChanged += (_, _) => { };", null),
        ("shown.FileDownload += (_, _) => { };", "WebBrowser.FileDownload"),
        // One half of it is answered.
        ("string large = page.Size;", null), ("page.Size = string.Empty;", "HtmlWindow.Size"),
    ];

    /// <summary>What an app with a WebBrowser asks of it and of its page, over what stands in for Internet Explorer off Windows.</summary>
    [Fact]
    public Task A_member_of_WebBrowsers_that_nobody_answers_is_told_and_no_other() => Cases.EachAsync(OfPages, async row =>
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Document forms = WindowsFixesTests.Added(workspace, "namespace System.Windows.Forms;\npublic class HtmlWindow { public string Size { get; set; } = string.Empty; }\n"
            + "public class WebBrowser\n{\n    public string Document => string.Empty;\n    public void Navigate(string to) { }\n    public void Print() { }\n    public event EventHandler? ProgressChanged;\n    public event EventHandler? FileDownload;\n}\n", isCSharp: true);
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using MemoryStream made = new();
        Assert.True((await forms.Project.WithAssemblyName("System.Windows.Forms").GetCompilationAsync(cancel))!.Emit(made, cancellationToken: cancel).Success);
        Document document = WindowsFixesTests.Added(workspace, $"using System.Windows.Forms;\nclass C\n{{\n    static void M(WebBrowser shown, HtmlWindow page)\n    {{\n        {row.Code}\n    }}\n}}\n", isCSharp: true);
        document = document.Project.AddMetadataReference(MetadataReference.CreateFromImage(made.ToArray())).GetDocument(document.Id)!;
        Diagnostic[] told = [.. await WindowsFixesTests.ToldAsync(document, new WindowsMembers())];
        Assert.Equal(row.Told is null ? 0 : 1, told.Length);
        Assert.All(told, each => Assert.Contains(row.Told!, each.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }, row => row.Code);

    /// <summary>What .NET has for Windows alone in a package of its own, as an app moved on from .NET Framework is given for its Access database, marked as a whole.</summary>
    [Fact]
    public async Task A_package_of_dotnets_own_that_is_for_Windows_alone_is_told_where_it_is_asked()
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        const string Databases = "System.Data.OleDb";
        Document package = WindowsFixesTests.Added(workspace, "[assembly: System.Runtime.Versioning.SupportedOSPlatform(\"windows\")]\nnamespace System.Data.OleDb;\npublic class OleDbConnection(string text)\n{\n    public string Text => text;\n}\n", isCSharp: true);
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using MemoryStream made = new();
        Assert.True((await package.Project.WithAssemblyName(Databases).GetCompilationAsync(cancel))!.Emit(made, cancellationToken: cancel).Success);
        Document document = WindowsFixesTests.Added(workspace, $"class C\n{{\n    static object M(string text) => new {Databases}.OleDbConnection(text);\n}}\n", isCSharp: true);
        document = document.Project.AddMetadataReference(MetadataReference.CreateFromImage(made.ToArray())).GetDocument(document.Id)!;
        Assert.Contains("OleDbConnection", Assert.Single(await WindowsFixesTests.ToldAsync(document, new WindowsMembers())).GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>A page the program answers for itself is told of by what is different there, not as lacking.</summary>
    [Theory]
    [InlineData("core.WebResourceRequested += (_, _) => { };")]
    [InlineData("core.SetVirtualHostNameToFolderMapping(\"app.example\", \"pages\", CoreWebView2HostResourceAccessKind.Allow);")]
    public async Task A_page_the_program_answers_for_is_told_to_be_another_elsewhere(string code)
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Document document = WindowsFixesTests.Added(workspace, $"using Microsoft.Web.WebView2.Core;\nclass C\n{{\n    static void M(CoreWebView2 core)\n    {{\n        {code}\n    }}\n}}\n", isCSharp: true);
        document = document.Project.AddMetadataReference(MetadataReference.CreateFromFile(WebView2FaceTests.Built)).GetDocument(document.Id)!;
        Assert.Equal("PWF1102", Assert.Single(await WindowsFixesTests.ToldAsync(document, new WindowsMembers())).Id);
    }

    private static string Written(string code) => "using System;\nusing System.Diagnostics;\nusing System.IO;\nusing System.Security.Cryptography;\nusing System.Threading;\nclass C\n{\n    static void M(string text)\n    {\n        "
        + $"{code.Replace("\n", "\n        ", StringComparison.Ordinal)}\n    }}\n}}\n[System.Runtime.Versioning.SupportedOSPlatform(\"windows\")]\nstatic class Own\n{{\n    public static void Works() {{ }}\n}}\n";
}
