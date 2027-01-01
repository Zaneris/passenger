using Microsoft.CodeAnalysis;
using Passenger.WindowsForms.Analyzers;
using Passenger.WindowsForms.Fixes;

namespace Passenger.UnitTests.Forms;

/// <summary>A path cut at <c>\</c> by hand (<see cref="CutPaths"/>), told only of what is surely a path, and what is offered there (<see cref="SystemsOwnPaths"/>).</summary>
public sealed class CutPathsTests
{
    private const string Name = "Name", Folder = "Folder", Separator = "Separator";

    /// <summary>A method's body with one path cut in it, and what each change offered makes of the line.</summary>
    private static readonly (string Code, (string What, string Becomes)[] Offered)[] Told =
    [
        (@"string cut = dialog.FileName.Substring(dialog.FileName.LastIndexOf('\\') + 1);",
            [(Name, "string cut = Path.GetFileName(dialog.FileName);"), (Separator, "string cut = dialog.FileName.Substring(dialog.FileName.LastIndexOf(Path.DirectorySeparatorChar) + 1);")]),
        (@"string cut = dialog.FileName.Substring(0, dialog.FileName.LastIndexOf(""\\""));",
            [(Folder, "string cut = Path.GetDirectoryName(dialog.FileName);"), (Separator, "string cut = dialog.FileName.Substring(0, dialog.FileName.LastIndexOf(Path.DirectorySeparatorChar));")]),
        ("string chosen = dialog.FileName;\n" + @"string cut = chosen.Remove(chosen.LastIndexOf(@""\""));", [(Folder, "string chosen = dialog.FileName;\nstring cut = Path.GetDirectoryName(chosen);"),
            (Separator, "string chosen = dialog.FileName;\nstring cut = chosen.Remove(chosen.LastIndexOf(Path.DirectorySeparatorChar));")]),
        ("string chosen = dialog.FileName;\n" + @"chosen = chosen.Remove(0, chosen.LastIndexOf(""\\"") + 1);", [(Name, "string chosen = dialog.FileName;\nchosen = Path.GetFileName(chosen);"),
            (Separator, "string chosen = dialog.FileName;\nchosen = chosen.Remove(0, chosen.LastIndexOf(Path.DirectorySeparatorChar) + 1);")]),
        (@"string cut = Directory.GetCurrentDirectory().Split('\\').Last();",
            [(Name, "string cut = Path.GetFileName(Directory.GetCurrentDirectory());"), (Separator, "string cut = Directory.GetCurrentDirectory().Split(Path.DirectorySeparatorChar).Last();")]),
        (@"string cut = dialog?.FileName.Split('\\').Last();", [(Separator, "string cut = dialog?.FileName.Split(Path.DirectorySeparatorChar).Last();")]),
        (@"foreach (string each in Directory.GetFiles(text)) { string[] cut = each.Split(new char[] { '\\' }); }", [(Separator, "foreach (string each in Directory.GetFiles(text)) { string[] cut = each.Split(new char[] { Path.DirectorySeparatorChar }); }")]),
        (@"string[] cut = Directory.GetFiles(text).Select(each => each.Split(new[] { ""\\"" }, StringSplitOptions.None)[0]).ToArray();",
            [(Separator, "string[] cut = Directory.GetFiles(text).Select(each => each.Split(new[] { Path.DirectorySeparatorChar.ToString() }, StringSplitOptions.None)[0]).ToArray();")]),
        // Looked through from a place on, or with its empty parts left out, it is cut elsewhere than .NET cuts it.
        ("string chosen = dialog.FileName;\n" + @"string cut = chosen.Substring(0, chosen.LastIndexOf('\\', chosen.Length - 2));", [(Separator, "string chosen = dialog.FileName;\nstring cut = chosen.Substring(0, chosen.LastIndexOf(Path.DirectorySeparatorChar, chosen.Length - 2));")]),
        ("string chosen = dialog.FileName;\n" + @"string cut = chosen.Substring(chosen.LastIndexOf('\\', chosen.Length - 2) + 1);", [(Separator, "string chosen = dialog.FileName;\nstring cut = chosen.Substring(chosen.LastIndexOf(Path.DirectorySeparatorChar, chosen.Length - 2) + 1);")]),
        ("string chosen = dialog.FileName;\n" + @"string cut = chosen.Remove(chosen.LastIndexOf('\\', chosen.Length - 1, 5));", [(Separator, "string chosen = dialog.FileName;\nstring cut = chosen.Remove(chosen.LastIndexOf(Path.DirectorySeparatorChar, chosen.Length - 1, 5));")]),
        (@"string cut = Directory.GetCurrentDirectory().Split('\\', StringSplitOptions.RemoveEmptyEntries).Last();", [(Separator, "string cut = Directory.GetCurrentDirectory().Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Last();")]),
        (@"string cut = Directory.GetCurrentDirectory().Split('\\', 2).Last();", [(Separator, "string cut = Directory.GetCurrentDirectory().Split(Path.DirectorySeparatorChar, 2).Last();")]),
        (@"string cut = Directory.GetCurrentDirectory().Split('\\', StringSplitOptions.None).Last();",
            [(Name, "string cut = Path.GetFileName(Directory.GetCurrentDirectory());"), (Separator, "string cut = Directory.GetCurrentDirectory().Split(Path.DirectorySeparatorChar, StringSplitOptions.None).Last();")]),
        (@"string cut = dialog.FileName.Substring(dialog.FileName.LastIndexOf(""\\"", StringComparison.Ordinal) + 1);", [(Name, "string cut = Path.GetFileName(dialog.FileName);"),
            (Separator, "string cut = dialog.FileName.Substring(dialog.FileName.LastIndexOf(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) + 1);")]),
        ("byte[] read = File.ReadAllBytes(text);\n" + @"int cut = text.IndexOf('\\');", [(Separator, "byte[] read = File.ReadAllBytes(text);\nint cut = text.IndexOf(Path.DirectorySeparatorChar);")]),
    ];

    private static readonly string[] Untold =
    [
        // What it is of is not known, as a registry key or a person's account.
        @"string cut = text.Substring(text.LastIndexOf('\\') + 1);",
        @"string[] cut = Environment.UserName.Split('\\');",
        // Looked through for either.
        @"string chosen = dialog.FileName; int cut = Math.Max(chosen.LastIndexOf('\\'), chosen.LastIndexOf('/'));",
        @"string[] cut = dialog.FileName.Split('\\', '/');",
        // Given its separators by the program.
        @"string own = Directory.GetCurrentDirectory() + ""\\data\\list.csv""; File.Delete(own); int cut = own.LastIndexOf('\\');",
        @"string own = dialog.FileName.Replace('/', '\\'); int cut = own.LastIndexOf('\\');",
        @"if (OperatingSystem.IsWindows()) { int cut = dialog.FileName.LastIndexOf('\\'); }",
        @"int cut = dialog.FileName.LastIndexOf('.');",
    ];

    [Fact]
    public Task A_path_cut_by_hand_is_told_and_can_be_cut_on_every_system() => Cases.EachAsync(Told, async row =>
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Document document = WindowsFixesTests.Added(workspace, Written(row.Code), isCSharp: true);
        Dictionary<string, string> made = await WindowsFixesTests.MadeAsync(document, Assert.Single(await WindowsFixesTests.ToldAsync(document, new CutPaths())), new SystemsOwnPaths(), new CutPaths());
        Assert.Equal(row.Offered.Select(offer => offer.What), made.Keys);
        Assert.All(row.Offered, offer => Assert.Equal(Written(offer.Becomes), made[offer.What]));
    }, row => row.Code);

    [Fact]
    public Task A_text_that_may_be_no_path_is_left_alone() => Cases.EachAsync(Untold, async code =>
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Assert.Empty(await WindowsFixesTests.ToldAsync(WindowsFixesTests.Added(workspace, Written(code), isCSharp: true), new CutPaths()));
    });

    private static string Written(string code) => "using System;\nusing System.IO;\nusing System.Linq;\nusing System.Windows.Forms;\nclass C\n{\n    static void M(string text, OpenFileDialog dialog)\n    {\n        "
        + $"{code.Replace("\n", "\n        ", StringComparison.Ordinal)}\n    }}\n}}\nnamespace System.Windows.Forms\n{{\n    class FileDialog {{ public string FileName => string.Empty; }}\n    class OpenFileDialog : FileDialog {{ }}\n}}\n";
}
