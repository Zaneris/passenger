using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.Tests;

/// <summary>A site's pages in the window, over the types of its project and one it references: a server control is completed as it is
/// typed and written whole, what is wrong is marked and goes as the site's code and configuration change, and a page's code is
/// coloured in the language the configuration gives it.</summary>
public sealed class WebFormsControlsTests : FileColoursFolder
{
    /// <summary>What the pages here use of System.Web, and of the library under it.</summary>
    private const string SystemWeb = """
        namespace System { public class Object { } public struct Boolean { } public struct Int32 { } public class String { } public class Enum { } public delegate void EventHandler(object sender, object e); }
        namespace System.Collections { public interface ICollection { } }
        namespace System.Web.UI
        {
            public interface ITemplate { }
            public interface IAttributeAccessor { }
            public class Control : System.Object { public string ID { get; set; } public bool Visible { get; set; } public event System.EventHandler Load; [Browsable(false)] public string UniqueID { get; } }
            public class UserControl : Control, IAttributeAccessor { }
        }
        namespace System.Web.UI.WebControls
        {
            public enum Side { Left, Right }
            public class Font : System.Object { public bool Bold { get; set; } }
            public class Style : System.Object { public string CssClass { get; set; } }
            [ParseChildren(true)] public class WebControl : System.Web.UI.Control, System.Web.UI.IAttributeAccessor { public Font Font { get; } public Side Side { get; set; } }
            [ParseChildren(false)] public class Label : WebControl { public string Text { get; set; } }
            public class Button : WebControl { public string Text { get; set; } public event System.EventHandler Click; }
            public class Column : System.Object { public string Field { get; set; } }
            public class LinkColumn : Column { }
            public class Columns : System.Object, System.Collections.ICollection { public void Add(Column column) { } }
            public class Grid : WebControl
            {
                [PersistenceMode(PersistenceMode.InnerProperty)] public Columns Columns { get; }
                [PersistenceMode(PersistenceMode.InnerProperty)] public Style RowStyle { get; }
                public System.Web.UI.ITemplate Empty { get; set; }
                public Columns Shown { get; }
            }
            [ParseChildren(true, "Items")] public class Choice : WebControl { public Columns Items { get; } }
            public class Check : WebControl { [IDReferenceProperty] public string For { get; set; } }
            public class Bare : System.Web.UI.Control { public int Size { get; set; } }
            public abstract class Base : WebControl { }
        }
        """;

    private const string Star = "namespace Shop.Controls\n{\n    public class Star : System.Web.UI.Control\n    {\n        public int Points { get; set; }\n    }\n}\n";

    private const string Page = "<%@ Page Title=\"Orders\" %>\n<form runat=\"server\">\n  <asp:Label Side=\"Top\" runat=\"server\" />\n  <shop:Star Points=\"4\" Most=\"5\" runat=\"server\" />\n  \n</form>\n<% Dim a = 1 %>\n";

    private static string Config(string controls, string compilation = "") =>
        $"<configuration>\n  <system.web>\n    {compilation}\n    <pages><controls>{controls}</controls></pages>\n  </system.web>\n</configuration>\n";

    /// <summary>A web site of no project file, as many old ones are, on every system: .NET Framework's controls are known, its App_Code's,
    /// its user controls' and those of its Bin, each as it comes, and nothing of what isn't there.</summary>
    [AvaloniaFact]
    public void A_web_site_of_no_project_file_knows_its_own_controls_and_the_frameworks()
    {
        const string Controls = "<add tagPrefix=\"own\" namespace=\"Shop.Controls\" /><add tagPrefix=\"own\" tagName=\"Total\" src=\"~/Total.ascx\" /><add tagPrefix=\"out\" namespace=\"Vendor\" assembly=\"Vendor\" />";
        TestFolders.Write(folder, "Web.config", Config(Controls, "<compilation targetFramework=\"4.7.2\" />"));
        TestFolders.Write(folder, "App_Code/Star.cs", Star);
        TestFolders.Write(folder, "Total.ascx", "<%@ Control Language=\"C#\" CodeFile=\"Total.ascx.cs\" Inherits=\"Total\" %>\n<p>Total</p>\n");
        TestFolders.Write(folder, "Total.ascx.cs", "public partial class Total : System.Web.UI.UserControl\n{\n    public int Days { get; set; }\n}\n");
        TestFolders.Write(folder, "Default.aspx", """
            <%@ Page Language="C#" %>
            <form runat="server">
              <asp:Label Visible="maybe" runat="server" />
              <asp:Labl runat="server" />
              <own:Star Points="4" Most="5" runat="server" />
              <own:Total Days="soon" runat="server" />
              <out:Rating Stars="many" Of="5" runat="server" />
            </form>

            """);
        MainWindow window = Ui.OpenFolder(PathNames.Canonical(folder), languageServer: false, autosaves: false);
        try
        {
            window.OpenFile(PathNames.Canonical(Path.Combine(folder, "Default.aspx")));
            Ui.Settle();
            OpenDocument page = window.EditorArea.Active!;
            Flow.Step("what is wrong in the framework's controls and the site's own is marked, and nothing of an assembly that isn't there", () =>
                Ui.WaitFor(() => Marked().SequenceEqual(["maybe", "asp:Labl", "Most", "soon"]), () => $"the page's mistakes: {string.Join(", ", page.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1)));
            Flow.Step("an assembly put into the Bin is read as the page is typed in", () =>
            {
                Directory.CreateDirectory(Path.Combine(folder, "Bin"));
                TestProjects.CompileNetFramework(Path.Combine(folder, "Bin", "Vendor.dll"), "namespace Vendor { public class Rating : System.Web.UI.Control { public int Stars { get; set; } } }", "the vendor's control");
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "</form>");
                window.KeyTextInput(" ");
                Ui.WaitFor(() => Marked().SequenceEqual(["maybe", "asp:Labl", "Most", "soon", "many", "Of"]), () => $"the control known: {string.Join(", ", page.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1));
            });

            string[] Marked() => [.. page.Markers.OrderBy(m => m.Range.Start).Select(m => page.Text.Snapshot.GetText(m.Range.Start, m.Range.Length))];
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A web site whose machine has no reference assemblies yet, as a Mac's: they come by a restore from the folder's own feeds as
    /// its page opens, and its controls are known; where the feeds don't have them the page says so, once.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_site_is_brought_the_reference_assemblies_its_controls_are_known_by_or_says_why_not(bool fed)
    {
        const string Package = "microsoft.netframework.referenceassemblies.net48";
        TestFolders.Write(folder, "nuget.config", "<configuration>\n  <config><add key=\"globalPackagesFolder\" value=\"cache\" /></config>\n  <packageSources><clear /><add key=\"feed\" value=\"feed\" /></packageSources>\n</configuration>\n");
        string feed = Directory.CreateDirectory(Path.Combine(folder, "feed")).FullName;
        if (fed)
        {
            string held = Directory.EnumerateFiles(Path.GetFullPath(Path.Combine(WebFormsFrameworkTests.ReferenceAssemblies(), "..", "..", "..")), "*.nupkg").Single();
            File.Copy(held, Path.Combine(feed, Path.GetFileName(held)));
        }
        TestFolders.Write(folder, "Site/Web.config", Config(string.Empty, "<compilation targetFramework=\"4.8\" />"));
        TestFolders.Write(folder, "Site/Default.aspx", "<%@ Page Language=\"C#\" %>\n<asp:Labl runat=\"server\" />\n");
        MainWindow window = Ui.OpenFolder(PathNames.Canonical(folder), languageServer: false, autosaves: false);
        try
        {
            window.OpenFile(PathNames.Canonical(Path.Combine(folder, "Site", "Default.aspx")));
            Ui.Settle();
            OpenDocument page = window.EditorArea.Active!;
            // Windows' own .NET Framework knows the control meanwhile, and where no package comes.
            string[] expected = [.. fed ? [] : (string[])["Page"], .. fed || OperatingSystem.IsWindows() ? (string[])["asp:Labl"] : []];
            Ui.WaitFor(() => Directory.Exists(Path.Combine(folder, "cache", Package)) == fed && Marked().SequenceEqual(expected),
                () => $"the page marked at {string.Join(", ", expected)}: {string.Join("; ", page.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(3));
            Assert.Equal(fed ? 0 : 1, page.Markers.Count(m => m.Kind == MarkerKind.Info));

            string[] Marked() => [.. page.Markers.OrderBy(m => m.Range.Start).Select(m => page.Text.Snapshot.GetText(m.Range.Start, m.Range.Length))];
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A Visual Basic site of the format from before the SDK, whose code Passenger doesn't read: its own controls are known from
    /// its last build, which their card says, and before one nothing of them is marked, .NET Framework's own being known.</summary>
    [AvaloniaFact]
    public void On_windows_a_visual_basic_sites_own_controls_are_known_from_its_last_build()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework's projects are built on Windows");
        TestFolders.Write(folder, "Shop/Shop.vbproj", """
            <?xml version="1.0" encoding="utf-8"?>
            <Project ToolsVersion="15.0" DefaultTargets="Build" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <PropertyGroup>
                <Configuration Condition=" '$(Configuration)' == '' ">Debug</Configuration>
                <Platform Condition=" '$(Platform)' == '' ">AnyCPU</Platform>
                <ProjectTypeGuids>{349c5851-65df-11da-9384-00065b846f21};{F184B08F-C81C-45F6-A57F-5ABD9991F28F}</ProjectTypeGuids>
                <OutputType>Library</OutputType>
                <RootNamespace>Shop</RootNamespace>
                <AssemblyName>Shop</AssemblyName>
                <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>
                <DebugSymbols>true</DebugSymbols>
                <OutputPath>bin\</OutputPath>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="System" />
                <Reference Include="System.Web" />
                <Content Include="Web.config" />
                <Content Include="Orders.aspx" />
                <Compile Include="Star.vb" />
              </ItemGroup>
              <Import Project="$(MSBuildToolsPath)\Microsoft.VisualBasic.targets" />
            </Project>

            """);
        TestFolders.Write(folder, "Shop/Star.vb", "Public Class Star\n    Inherits System.Web.UI.Control\n    Public Property Points As Integer\nEnd Class\n");
        TestFolders.Write(folder, "Shop/Web.config", Config("<add tagPrefix=\"shop\" namespace=\"Shop\" assembly=\"Shop\" />"));
        TestFolders.Write(folder, "Shop/Orders.aspx", "<%@ Page Language=\"VB\" %>\n<asp:Label Visible=\"maybe\" runat=\"server\" />\n<shop:Star Points=\"4\" Most=\"5\" runat=\"server\" />\n");
        MainWindow window = Ui.OpenFolder(PathNames.Canonical(Path.Combine(folder, "Shop")), languageServer: false, autosaves: false);
        try
        {
            window.OpenFile(PathNames.Canonical(Path.Combine(folder, "Shop", "Orders.aspx")));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            OpenDocument page = window.EditorArea.Active!;
            Flow.Step("before a build nothing of its own control is marked, and its card says it isn't known", () =>
            {
                Assert.DoesNotContain(page.Markers, m => m.Range.Start > page.Text.Snapshot.GetLineStart(2));
                Assert.Contains(PageWords.ControlUnbuilt(name: "shop:Star").Shown, Card("shop:St")!, StringComparison.Ordinal);
            });
            Flow.Step("once built it is known: the attribute it lacks is marked, and its card says as of when", () =>
            {
                Ui.Await(window.BuildAsync(), "the build", TimeSpan.FromMinutes(4));
                Ui.WaitFor(() => page.Markers.Select(m => page.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)).SequenceEqual(["maybe", "Most"]),
                    () => $"the page's two mistakes: {string.Join(", ", page.Markers.Select(m => m.Message))}; {Ui.Said(window)}", TimeSpan.FromMinutes(2));
                string card = Card("shop:St")!;
                Assert.Contains("class Shop.Star", card, StringComparison.Ordinal);
                string built = PageWords.AsLastBuilt(assembly: "Shop", when: Moments.Words(File.GetLastWriteTime(Path.Combine(folder, "Shop", "bin", "Shop.dll")))).Shown;
                Assert.Contains(built, card, StringComparison.Ordinal);
            });

            string? Card(string at)
            {
                Ui.PlaceAfter(editor, at);
                Ui.Run(window, AppActions.QuickDocumentation);
                Ui.WaitFor(() => window.Assist.HoverText is not null, "the control's card");
                string? said = window.Assist.HoverText;
                Ui.Press(window, "ESCAPE");
                Ui.WaitFor(() => window.Assist.HoverText is null, "the card to close");
                return said;
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_sites_controls_are_completed_marked_and_told_by_its_projects_types()
    {
        const string Asp = "<add tagPrefix=\"asp\" namespace=\"System.Web.UI.WebControls\" assembly=\"System.Web\" />";
        TestFolders.Write(folder, "Web/System.Web.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Web/Web.cs", SystemWeb);
        TestFolders.Write(folder, "Shop/Shop.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <ProjectReference Include=\"../Web/System.Web.csproj\" />\n  </ItemGroup>\n</Project>\n");
        TestFolders.Write(folder, "Shop/Star.cs", Star);
        TestFolders.Write(folder, "Shop/Web.config", Config(Asp));
        TestFolders.Write(folder, "Shop/Orders.aspx", Page);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
        try
        {
            window.OpenFile(PathNames.Canonical(Path.Combine(folder, "Shop", "Orders.aspx")));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            OpenDocument page = window.EditorArea.Active!;
            Flow.Step("a value its property doesn't take is marked, and a prefix nothing names", () =>
                Ui.WaitFor(() => Marked().SequenceEqual(["Top", "shop"]), () => $"the page's two mistakes: {string.Join(", ", page.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1)));
            Flow.Step("the prefix written in the Web.config, its control is known, and an attribute it lacks marked in its place", () =>
            {
                File.WriteAllText(Path.Combine(folder, "Shop", "Web.config"), Config(Asp + "<add tagPrefix=\"shop\" namespace=\"Shop.Controls\" assembly=\"Shop\" />"));
                Ui.WaitFor(() => Marked().SequenceEqual(["Top", "Most"]), () => $"the control known: {string.Join(", ", page.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1));
            });
            Flow.Step("the attribute's property written in the control's own code, unsaved, it is marked no more", () =>
            {
                window.OpenFile(PathNames.Canonical(Path.Combine(folder, "Shop", "Star.cs")));
                Ui.Settle();
                Typing.Replace(window, "public int Points", "public int Most { get; set; }\n        public int Points");
                window.OpenFile(page.Path);
                Ui.WaitFor(() => Marked().SequenceEqual(["Top"]), () => $"the property known: {string.Join(", ", page.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1));
            });
            Flow.Step("a control typed is offered and written with its ID and runat, the caret in the ID", () =>
            {
                Ui.PlaceAfter(editor, "Most=\"5\" runat=\"server\" />\n  ");
                Typed("<asp:La");
                Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "asp:Label", () => $"the control offered first: {string.Join(", ", window.Assist.CompletionLabels)}");
                Ui.Press(window, "ENTER");
                Typed("total");
                Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("  <asp:Label ID=\"total\" runat=\"server\"\n", StringComparison.Ordinal), () => $"the control written: {editor.Document.Snapshot}");
            });
            Flow.Step("its attributes and their values are offered as each is typed", () =>
            {
                Ui.PlaceAfter(editor, "ID=\"total\" runat=\"server\"");
                Typed(" Si");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Side"), () => $"the property: {string.Join(", ", window.Assist.CompletionLabels)}");
                Ui.Press(window, "ENTER");
                Typed("L");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Left"), () => $"its values: {string.Join(", ", window.Assist.CompletionLabels)}");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("runat=\"server\" Side=\"Left\"", StringComparison.Ordinal), () => $"the value written: {editor.Document.Snapshot}");
            });
            Flow.Step("the configuration's Visual Basic colours the code of a page that says none", () =>
            {
                Assert.NotEqual(TokenKind.Keyword, KindOf(editor, "Dim"));
                File.WriteAllText(Path.Combine(folder, "Shop", "Web.config"), Config(Asp, "<compilation defaultLanguage=\"vb\" />"));
                Ui.WaitFor(() => page.BasicByDefault && KindOf(editor, "Dim") == TokenKind.Keyword, "the page's code to be Visual Basic's");
            });

            string[] Marked() => [.. page.Markers.OrderBy(m => m.Range.Start).Select(m => page.Text.Snapshot.GetText(m.Range.Start, m.Range.Length))];
        }
        finally
        {
            window.Close();
        }

        void Typed(string keys)
        {
            foreach (char key in keys)
            {
                window.KeyTextInput(key.ToString());
            }
        }
    }
}
