using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A project moved from .NET Framework to modern .NET: its text on the new framework, the releases offered, and its C#
/// read for what isn't there, where only what is sure is said.</summary>
public class ModernProjectTests
{
    private const string Net48 = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>WinExe</OutputType>\n    <TargetFramework>net48</TargetFramework>\n    <DebugType>full</DebugType>\n"
        + "    <Prefer32Bit>true</Prefer32Bit>\n    <Ours>1</Ours>\n  </PropertyGroup>\n  <ItemGroup>\n    <Reference Include=\"System.Deployment\" />\n  </ItemGroup>\n"
        + "  <ItemGroup>\n    <PackageReference Include=\"One\" Version=\"1.0.0\" />\n    <PackageReference Include=\"Two\" Version=\"2.0.0\" />\n    <PackageReference Include=\"Three\" Version=\"3.0.0\" />\n  </ItemGroup>\n</Project>\n";

    [Fact]
    public void The_release_in_long_term_support_is_offered_first_and_only_what_the_sdk_builds() => Cases.All(
        ("10 while it is supported", () => Assert.Equal([10, 11], ModernProject.Offered(11, new DateTime(2026, 12, 1)))),
        ("not one whose missing types no table holds, though the SDK builds it", () => Assert.DoesNotContain(99, ModernProject.Offered(99, new DateTime(2026, 12, 1)))),
        ("the newest where none is supported long", () => Assert.Equal([11, 10], ModernProject.Offered(11, new DateTime(2029, 1, 1)))),
        ("none for an older SDK", () => Assert.Empty(ModernProject.Offered(9, new DateTime(2026, 12, 1)))));

    private static readonly (int Major, bool Supported)[] InDecember2026 = [(3, false), (5, false), (8, false), (9, false), (10, true), (11, true), (12, true)];

    [Fact]
    public void A_release_is_supported_three_years_where_that_is_long_and_two_elsewhere() => Cases.All([.. InDecember2026.Select(row => ($".NET {row.Major}", (Action)(() =>
        Assert.Equal(row.Supported, ModernProject.IsSupported(row.Major, new DateTime(2026, 12, 29))))))]);

    [Fact]
    public void A_com_component_is_seen_however_a_project_refers_to_it() => Cases.All(
        ("by its registration", () => Assert.Equal("WMPLib", ModernProject.ComComponent(Net48.Replace("<Reference Include=\"System.Deployment\"", "<COMReference Include=\"WMPLib\"", StringComparison.Ordinal)))),
        ("by its file", () => Assert.Equal("Ledger.tlb", ModernProject.ComComponent(Net48.Replace("<Reference Include=\"System.Deployment\"", "<COMFileReference Include=\"Ledger.tlb\"", StringComparison.Ordinal)))),
        ("none", () => Assert.Null(ModernProject.ComComponent(Net48))));

    /// <summary>By the version its tag has, so not where the tag has none or the image isn't .NET's own.</summary>
    [Fact]
    public void A_dockerfile_tells_the_images_of_an_older_dotnet_with_their_lines()
    {
        string folder = Directory.CreateTempSubdirectory("images-").FullName;
        try
        {
            Dictionary<string, string> files = new()
            {
                ["Dockerfile"] = "FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS run\nFROM mcr.microsoft.com/dotnet/sdk:12.0 AS build\nFROM mcr.microsoft.com/dotnet/sdk:latest\nFROM example.com/dotnet/sdk:8.0\n",
                ["Dockerfile.dev"] = "# Tools\r\nFROM mcr.microsoft.com/dotnet/sdk:9.0\r\n", ["Program.cs"] = "// mcr.microsoft.com/dotnet/sdk:8.0",
            };
            foreach ((string name, string text) in files)
            {
                File.WriteAllText(Path.Combine(folder, name), text);
            }
            Assert.Equal([("Dockerfile", 1, "mcr.microsoft.com/dotnet/aspnet:8.0-alpine"), ("Dockerfile.dev", 2, "mcr.microsoft.com/dotnet/sdk:9.0")],
                ContainerImages.Before(10, folder, File.ReadAllText).Select(n => (Path.GetFileName(n.Path), n.Line, n.Named)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_project_takes_its_new_framework_and_packages_and_keeps_what_is_its_own() => Assert.Equal(
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>WinExe</OutputType>\n    <TargetFramework>net10.0-windows</TargetFramework>\n    <UseWindowsForms>true</UseWindowsForms>\n    <Ours>1</Ours>\n  </PropertyGroup>\n"
            + "  <ItemGroup>\n    <PackageReference Include=\"One\" Version=\"1.0.0\" />\n    <PackageReference Include=\"Three\" Version=\"3.1.0\" />\n    <PackageReference Include=\"Four\" Version=\"10.0.0\" />\n  </ItemGroup>\n</Project>\n",
        ModernProject.Written(Net48, ModernProject.TargetOf(10, forms: true), forms: true, wpf: false, [new MovedPackage("Two", "2.0.0", null), new MovedPackage("Three", "3.0.0", "3.1.0")], [("Four", "10.0.0")]));

    /// <summary>So the SDK says of the app that it is Windows' own, and nothing else that AssemblyInfo.cs says or leaves unsaid.</summary>
    [Fact]
    public void A_desktop_project_that_keeps_its_own_attributes_has_the_sdk_write_the_others()
    {
        const string own = "    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>\n";
        string had = Net48.Replace("    <Ours>", own + "    <Ours>", StringComparison.Ordinal), moved = ModernProject.Written(had, "net10.0-windows", forms: true, wpf: false, [], []);
        Assert.DoesNotContain("GenerateAssemblyInfo>", moved, StringComparison.Ordinal);
        Assert.Contains("\n    <GenerateAssemblyTitleAttribute>false</GenerateAssemblyTitleAttribute>\n    <GenerateAssemblyVersionAttribute>false</GenerateAssemblyVersionAttribute>\n    <Ours>", moved, StringComparison.Ordinal);
        Assert.Contains(own, ModernProject.Written(had, "net10.0", forms: false, wpf: false, [], []), StringComparison.Ordinal);
        string older = ModernProject.Written(had.Replace("net48", "net6.0-windows", StringComparison.Ordinal), "net10.0-windows", forms: false, wpf: false, [], []);
        Assert.DoesNotContain("GenerateAssemblyInfo>", older, StringComparison.Ordinal);
        Assert.Contains("<GenerateAssemblyTitleAttribute>false<", older, StringComparison.Ordinal);
        Assert.Contains("<GenerateAssemblyCopyrightAttribute>false<", older, StringComparison.Ordinal);
    }

    private static readonly (string From, string? To)[] Older =
    [
        ("net8.0-windows", "net10.0-windows"), ("net6.0-windows10.0.19041.0", "net10.0-windows10.0.19041.0"), ("netcoreapp3.1", "net10.0-windows"), ("net10.0-windows", null), ("net8.0-android", null), ("netstandard2.0", null),
    ];

    /// <summary>One for an older .NET takes the new one and keeps the Windows it names, and all else it says.</summary>
    [Fact]
    public void A_project_of_an_older_dotnet_changes_its_framework_alone() => Cases.All([.. Older.Select(row => (row.From, (Action)(() =>
    {
        string had = Net48.Replace("net48", row.From, StringComparison.Ordinal);
        Assert.Equal(row.To is null ? null : row.From, ModernProject.From(had));
        if (row.To is not null)
        {
            string to = ModernProject.TargetOf(10, forms: true, row.From);
            Assert.Equal(row.To, to);
            Assert.Equal(Net48.Replace("net48", to, StringComparison.Ordinal), ModernProject.Written(had, to, forms: false, wpf: false, [], []));
        }
    })))]);

    [Fact]
    public void A_project_naming_its_framework_twice_says_where() => Cases.All(
        ("once alone", () => Assert.Null(ModernProject.NamedAgain(Net48))),
        ("in a condition", () => Assert.Equal(9, ModernProject.NamedAgain(Net48.Replace("  <ItemGroup>\n    <Reference", "  <ItemGroup Condition=\"'$(TargetFramework)' == 'net48'\">\n    <Reference", StringComparison.Ordinal)))),
        ("a project of two frameworks is none of this", () => Assert.Null(ModernProject.Read(Net48.Replace("<TargetFramework>net48<", "<TargetFramework>net10.0<", StringComparison.Ordinal)))));

    [Fact]
    public void Code_is_told_only_what_is_surely_not_there() => Cases.All(
        ("an old control under its using, at its place", () =>
        {
            FrameworkUse use = Assert.Single(Read("using System.Windows.Forms;\nclass F : Form\n{\n    DataGrid grid;\n}\n").Uses, u => u.Place.IsGone);
            Assert.Equal(("System.Windows.Forms", "DataGrid", 4, 5), (use.Namespace, use.Name, use.Line, use.Column));
        }),
        ("a type of the solution's own by that name is its own", () => Assert.DoesNotContain(Read("using System.Windows.Forms;\nclass F { DataGrid grid; }\n", "DataGrid").Uses, u => u.Name == "DataGrid")),
        ("a name with no using of its namespace says nothing", () => Assert.Empty(Read("class F { DataGrid grid; }\n").Uses)),
        ("a type in a package names it", () => Assert.Contains(Read("using System.Data.SqlClient;\nclass F { SqlConnection c; }\n").Uses, u => u.Place.Package is not null)),
        ("a using nothing is taken from can go, one that is taken from can't", () =>
        {
            Assert.False(Assert.Single(Read("using System.Web.UI;\nclass F { }\n").Usings).Named);
            Assert.True(Assert.Single(Read("using System.Web.UI;\nclass F { Page page; }\n").Usings).Named);
        }));

    [Fact]
    public void A_name_wpf_has_too_is_another_in_a_project_that_never_referenced_wpf()
    {
        const string code = "using System.Drawing;\nnamespace System.Windows.Forms\n{\n    static class Extra { static Point At() { return new Point(3, 3); } }\n}\n";
        CodeContext context = new(ModernTypes.For(10), [], new HashSet<string>(), new HashSet<string>());
        Assert.Empty(new FrameworkUses().Read("F.cs", code, context).Uses);
        Assert.Contains(new FrameworkUses().Read("F.cs", code, context with { Wpf = true }).Uses, u => u.Place.Desktop == TypePlace.Wpf);
    }

    [Fact]
    public void A_name_of_windows_forms_that_wpf_answers_to_as_well_is_said_and_not_taken_for_wpfs()
    {
        static CodeRead Of(string usings, string body = "void M() { Application.Exit(); }") =>
            new FrameworkUses().Read("F.cs", $"{usings}\nclass F {{ {body} }}\n", new CodeContext(ModernTypes.For(10), [], new HashSet<string>(), new HashSet<string>()) { Wpf = true });
        const string both = "using System.Windows;\nusing System.Windows.Forms;";
        Cases.All(
            ("both usings", () =>
            {
                CodeRead read = Of(both);
                Assert.Equal(ConversionWords.NameShared(type: "Application", first: "System.Windows.Forms.Application", second: "System.Windows.Application"), Assert.Single(read.Shared).What);
                Assert.All(read.Uses, u => Assert.Equal(TypePlace.Forms, u.Place.Desktop));
            }),
            ("as a type", () => Assert.Single(Of(both, "Application app;").Shared)),
            ("written whole", () => Assert.Empty(Of(both, "void M() { System.Windows.Forms.Application.Exit(); }").Shared)),
            ("said by an alias", () => Assert.Empty(Of(both + "\nusing Application = System.Windows.Forms.Application;").Shared)),
            ("one using", () => Assert.Empty(Of("using System.Windows.Forms;").Shared)),
            ("a using nearer than the other", () => Assert.Empty(Of("using System.Windows;\nnamespace N { using System.Windows.Forms; class G { Application app; } }", string.Empty).Shared)));
    }

    [Fact]
    public void What_windows_forms_and_wpf_both_bring_asks_for_no_package_in_either() => Cases.All(
        ("settings' classes", () => Assert.Equal((true, true, false), In("System.Configuration", "ApplicationSettingsBase"))),
        ("UI Automation, which WPF alone has", () => Assert.Equal((false, true, false), In("System.Windows.Automation", "AutomationElement"))),
        ("a form", () => Assert.Equal((true, false, false), In("System.Windows.Forms", "Form"))));

    /// <summary>Whether a type is there for a project of Windows Forms, of WPF, and of neither.</summary>
    private static (bool Forms, bool Wpf, bool Neither) In(string space, string name) =>
        ModernTypes.For(10).Of(space, name) is { } place ? (place.IsIn(true, false), place.IsIn(false, true), place.IsIn(false, false)) : throw new InvalidOperationException($"{name} isn't in the table");

    [Fact]
    public void A_controls_property_is_marked_as_the_designer_took_it_where_windows_forms_would_not_build_it()
    {
        const string marked = "[DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]";
        string Of(string members, string bases = "UserControl") => Fixed($"using System.ComponentModel;\nusing System.Windows.Forms;\nclass Base : {bases} {{ }}\nclass Gauge : Base\n{{\n    {members}\n}}\n", CodeFixes.DesignerSaves);
        void Stays(string members, string bases = "UserControl") => Assert.DoesNotContain(marked, Of(members, bases), StringComparison.Ordinal);
        Cases.All(
            ("a property others set, before what stands on it already", () =>
                Assert.Contains($"    /// <summary>Its top.</summary>\n    {marked}\n    [Category(\"Look\")]\n    public int Top2 {{ get; set; }}", Of("/// <summary>Its top.</summary>\n    [Category(\"Look\")]\n    public int Top2 { get; set; }"), StringComparison.Ordinal)),
            ("an internal one, and one set by those deriving", () =>
            {
                Assert.Contains(marked, Of("internal int A { get; set; }"), StringComparison.Ordinal);
                Assert.Contains(marked, Of("public int A { get; protected set; }"), StringComparison.Ordinal);
            }),
            ("whole where the file has no using of the attribute's namespace", () =>
                Assert.Contains("[System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Visible)] public", Fixed("class G : System.Windows.Forms.Form { public int A { get; set; } }", CodeFixes.DesignerSaves), StringComparison.Ordinal)),
            ("one nobody else sets, or of the class", () => { Stays("public int A { get; private set; }"); Stays("public int A { get { return 1; } }"); Stays("int A { get; set; }"); Stays("protected int A { get; set; }"); Stays("public static int A { get; set; }"); }),
            ("one that says so already", () => { Stays("[DefaultValue(1)] public int A { get; set; }"); Stays("public int A { get; set; } bool ShouldSerializeA() { return false; }"); Stays("public override string Text { get; set; }"); }),
            ("a control under the usings its whole project has", () =>
            {
                Assert.Contains(marked.Replace("(", "(System.ComponentModel.", StringComparison.Ordinal).Replace("[", "[System.ComponentModel.", StringComparison.Ordinal), Fixed("class G : UserControl { public int A { get; set; } }", CodeFixes.DesignerSaves, "System.Windows.Forms"), StringComparison.Ordinal);
                Assert.Equal(["System.Windows.Forms"], new FrameworkUses().GlobalUsings("global using System.Windows.Forms;\nglobal using static System.Math;\nusing System.IO;\n"));
            }),
            ("a class that is no component", () => Stays("public int A { get; set; }", "System.Exception")));
    }

    [Fact]
    public void A_start_of_a_page_keeps_going_through_windows() => Cases.All(
        ("text opened", () => Assert.Equal("using System.Diagnostics;\nclass F { void M() { Process.Start(new ProcessStartInfo(\"https://example.com\") { UseShellExecute = true }); } }",
            Fixed("using System.Diagnostics;\nclass F { void M() { Process.Start(\"https://example.com\"); } }"))),
        ("a program with arguments", () => Assert.Contains("Process.Start(new ProcessStartInfo(\"a.exe\", args) { UseShellExecute = true })",
            Fixed("using System.Diagnostics;\nclass F { void M(string args) { Process.Start(\"a.exe\", args); } }"), StringComparison.Ordinal)),
        ("what it starts unknown is said, not changed", () =>
        {
            CodeRead read = Read("using System.Diagnostics;\nclass F { void M(object o) { Process.Start(Make(o)); } }");
            Assert.Empty(read.Fixes);
            Assert.Equal([ConversionWords.CodeProcessStart], read.Notes.Select(n => n.What));
        }),
        ("a file that says so itself stays", () => Assert.Empty(Read("using System.Diagnostics;\nclass F { void M() { var i = new ProcessStartInfo(\"a\"); i.UseShellExecute = false; } }").Fixes)));

    [Fact]
    public void Where_a_program_starts_is_its_one_main_or_its_first_statement() => Cases.All(
        ("in Main", () => Assert.Equal("Run();", From("class P\n{\n    static void Main()\n    {\n        Run();\n    }\n}\n"))),
        ("a program of statements alone", () => Assert.Equal("Run();\nEnd();\n", From("using System;\n\nRun();\nEnd();\n"))),
        ("nowhere in two", () => Assert.Null(From("class P\n{\n    static void Main()\n    {\n        Run();\n    }\n}\nclass Q\n{\n    static void Main()\n    {\n        Run();\n    }\n}\n"))));

    /// <summary>What a file holds from where its program starts to that statement's line, to the file's end where no brace follows.</summary>
    private static string? From(string text) => Read(text).Entry is { } entry ? text[entry.At..].Split("\n    }", 2)[0] : null;

    [Fact]
    public void A_kept_note_is_found_again_by_its_words_the_nearest_to_its_line()
    {
        Assert.Equal((4, 3), PlannedNote.PlaceOf("DataGrid\nb\nc DataGridView\n  DataGrid x\n", "DataGrid", 3));
        Assert.Null(PlannedNote.PlaceOf("DataGridView x\n_DataGrid\n", "DataGrid", 1));
    }

    [Fact]
    public void Each_release_offered_holds_a_table_of_its_own_that_finds_what_is_gone() => Cases.All([.. ModernProject.Offered(99, new DateTime(2026, 12, 1)).Select(major => ($".NET {major}", (Action)(() =>
    {
        ModernTypes there = ModernTypes.For(major);
        Assert.Contains($"Microsoft.NETCore.App.Ref {major}.", there.MadeFrom, StringComparison.Ordinal);
        Assert.Contains("tools/framework-types.py", there.MadeFrom, StringComparison.Ordinal);
        Assert.True(there.Of("System.Runtime.Remoting.Channels", "ChannelServices") is { IsGone: true, Hollow: false }, "Remoting is found");
        Assert.True(there.Of("System.Windows.Forms", "DataGrid") is { IsGone: true }, "a control that only throws is taken for one that works");
        Assert.Equal(TypePlace.Forms, there.Of("System.Windows.Forms", "Button")?.Desktop);
        Assert.Equal(TypePlace.Wpf, there.Of("System.Windows.Controls", "Button")?.Desktop);
        Assert.Equal("System.Data.SqlClient", there.Of("System.Data.SqlClient", "SqlConnection")?.Package);
        Assert.Null(there.Of("System", "String"));
        Assert.True(there.IsAbsent("System.Web.UI") && !there.IsAbsent("System.Collections"), "a using of a namespace that is gone is taken for one that is there");
        FrameworkUse use = Assert.Single(new FrameworkUses().Read("F.cs", "using System.Runtime.Remoting.Channels;\nclass F { void M(IChannel c) { ChannelServices.UnregisterChannel(c); } }", new CodeContext(there, [], new HashSet<string>(), new HashSet<string>())).Uses, u => u.Name == "IChannel");
        Assert.True(use.Place.IsGone);
    })))]);

    /// <summary>A package its types come from is added at a version the feeds offer; where they say none, at the one the types were read
    /// from, which each has, as not every maker numbers a package as .NET.</summary>
    [Fact]
    public void A_package_is_added_at_a_version_there_is_and_one_not_looked_up_is_told() => Cases.All(
        ("the newest for the .NET", () => Assert.Equal(("10.0.3", true), Added("11.0.1", "10.1.0-preview.1", "10.0.3", "9.0.1"))),
        ("the newest before it", () => Assert.Equal(("4.9.0", true), Added("11.0.1", "4.9.0", "4.8.6"))),
        ("none that serves it", () => Assert.False(Added("11.0.1").IsLookedUp)),
        ("no feed that answers", () => Assert.Equal((ModernTypes.For(10).Packages["System.Data.SqlClient"], false), ModernPackages.Added("System.Data.SqlClient", 10, ModernTypes.For(10), null))),
        ("each package of a table", () => Assert.All(ModernProject.Offered(99, new DateTime(2026, 12, 1)), major =>
        {
            using StreamReader table = new(typeof(ModernTypes).Assembly.GetManifestResourceStream($"Passenger.Workspace.NetFrameworkTypes.{major}.txt")!);
            string[] named = [.. table.ReadToEnd().Split('\n').Where(line => line.StartsWith("# ", StringComparison.Ordinal)).Select(line => line.TrimEnd().Split(' ')[^1]).Where(name => name.Contains('.', StringComparison.Ordinal)).Distinct()];
            string[] without = [.. named.Where(name => !ModernTypes.For(major).Packages.TryGetValue(name, out string? version) || !Version.TryParse(version, out _))];
            Assert.True(named.Length > 10 && without.Length == 0, $".NET {major}'s table names no version of {string.Join(", ", without)}, so one would be made up without a feed");
        })));

    private static (string Version, bool IsLookedUp) Added(params string[] offered) => ModernPackages.Added("System.Data.SqlClient", 10, ModernTypes.For(10), offered);

    [Fact]
    public void A_release_without_a_table_says_so_rather_than_find_nothing() => Assert.Throws<ArgumentOutOfRangeException>(() => ModernTypes.For(99));

    private static CodeRead Read(string text, params string[] declared) => new FrameworkUses().Read("F.cs", text, new CodeContext(ModernTypes.For(10), [], declared.ToHashSet(), new HashSet<string>()));

    /// <summary>A file on its own, read with the types it declares, the changes made that are of one kind.</summary>
    private static string Fixed(string text, string kind, params string[] usings)
    {
        FrameworkUses reader = new();
        (IReadOnlySet<string> declared, IReadOnlySet<string> components) = CodeContext.Of(reader.Declared(text, [], usings, ModernTypes.For(10)));
        return reader.Read("F.cs", text, new CodeContext(ModernTypes.For(10), [], declared, components) { Usings = usings }).Fixes.Where(f => f.Kind == kind).OrderByDescending(f => f.Start)
            .Aggregate(text, (made, fix) => made.Remove(fix.Start, fix.Length).Insert(fix.Start, fix.With));
    }

    private static string Fixed(string text) => Read(text).Fixes.OrderByDescending(f => f.Start).Aggregate(text, (made, fix) => made.Remove(fix.Start, fix.Length).Insert(fix.Start, fix.With));
}
