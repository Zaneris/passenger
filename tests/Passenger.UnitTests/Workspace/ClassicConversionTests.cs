using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A classic project's text written in the SDK's format (<see cref="ClassicConversion"/>), over what evaluations of it
/// and of an empty SDK project in its place would say, given here: what the SDK gives by itself goes, everything else stays as
/// a person wrote it, what a build would take differently is written, and what isn't sure leaves the project whole.</summary>
public class ClassicConversionTests
{
    private static readonly string Folder = Path.GetFullPath(OperatingSystem.IsWindows() ? @"C:\work\Shop" : "/work/Shop");

    private const string Head = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<Project ToolsVersion=\"15.0\" DefaultTargets=\"Build\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\r\n"
        + "  <Import Project=\"$(MSBuildExtensionsPath)\\$(MSBuildToolsVersion)\\Microsoft.Common.props\" Condition=\"Exists('$(MSBuildExtensionsPath)\\$(MSBuildToolsVersion)\\Microsoft.Common.props')\" />\r\n"
        + "  <PropertyGroup>\r\n    <Configuration Condition=\" '$(Configuration)' == '' \">Debug</Configuration>\r\n    <Platform Condition=\" '$(Platform)' == '' \">AnyCPU</Platform>\r\n"
        + "    <ProjectGuid>{0B6E1E4B-29E5-4D2A-9B0C-2B1F0E7C6D11}</ProjectGuid>\r\n    <OutputType>WinExe</OutputType>\r\n    <RootNamespace>Shop</RootNamespace>\r\n"
        + "    <AssemblyName>Shop</AssemblyName>\r\n    <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>\r\n    <FileAlignment>512</FileAlignment>\r\n  </PropertyGroup>\r\n";

    private const string Builds = "  <PropertyGroup Condition=\" '$(Configuration)|$(Platform)' == 'Debug|AnyCPU' \">\r\n    <DebugSymbols>true</DebugSymbols>\r\n    <DebugType>full</DebugType>\r\n"
        + "    <Optimize>false</Optimize>\r\n    <OutputPath>bin\\Debug\\</OutputPath>\r\n    <DefineConstants>DEBUG;TRACE</DefineConstants>\r\n    <WarningLevel>4</WarningLevel>\r\n  </PropertyGroup>\r\n"
        + "  <PropertyGroup Condition=\" '$(Configuration)|$(Platform)' == 'Release|AnyCPU' \">\r\n    <DebugType>pdbonly</DebugType>\r\n    <Optimize>true</Optimize>\r\n"
        + "    <OutputPath>bin\\Release\\</OutputPath>\r\n    <DefineConstants>TRACE</DefineConstants>\r\n    <WarningLevel>4</WarningLevel>\r\n  </PropertyGroup>\r\n";

    private const string End = "  <Import Project=\"$(MSBuildToolsPath)\\Microsoft.CSharp.targets\" />\r\n</Project>";

    /// <summary>The properties a converted project always gives itself, after its framework.</summary>
    private const string Given = "    <UseWindowsForms>true</UseWindowsForms>\r\n    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>\r\n    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>\r\n";

    private const string Forms = "    <Reference Include=\"System.Windows.Forms\" />\r\n";

    [Fact]
    public void A_project_visual_studio_made_keeps_only_what_the_sdk_does_not_give()
    {
        Project made = new(Head + Builds + "  <ItemGroup>\r\n    <Reference Include=\"System\">\r\n      <HintPath>C:\\Program Files (x86)\\Reference Assemblies\\Microsoft\\Framework\\.NETFramework\\v4.8\\System.dll</HintPath>\r\n    </Reference>\r\n    <Reference Include=\"System.Deployment\" />\r\n" + Forms + "  </ItemGroup>\r\n"
            + "  <ItemGroup>\r\n    <Compile Include=\"Form1.cs\">\r\n      <SubType>Form</SubType>\r\n    </Compile>\r\n    <Compile Include=\"Form1.Designer.cs\">\r\n      <DependentUpon>Form1.cs</DependentUpon>\r\n    </Compile>\r\n"
            + "    <EmbeddedResource Include=\"Form1.resx\">\r\n      <DependentUpon>Form1.cs</DependentUpon>\r\n    </EmbeddedResource>\r\n"
            + "    <EmbeddedResource Include=\"Properties\\Resources.resx\">\r\n      <Generator>ResXFileCodeGenerator</Generator>\r\n      <SubType>Designer</SubType>\r\n    </EmbeddedResource>\r\n"
            + "    <None Include=\"App.config\" />\r\n    <None Include=\"packages.config\" />\r\n  </ItemGroup>\r\n"
            + "  <ItemGroup>\r\n    <Reference Include=\"Newtonsoft.Json, Version=13.0.0.0\">\r\n      <HintPath>..\\packages\\Newtonsoft.Json.13.0.4\\lib\\net45\\Newtonsoft.Json.dll</HintPath>\r\n    </Reference>\r\n"
            + "    <ProjectReference Include=\"..\\Core\\Core.csproj\">\r\n      <Project>{5a}</Project>\r\n      <Name>Core</Name>\r\n    </ProjectReference>\r\n  </ItemGroup>\r\n" + End)
        {
            Files =
            {
                ["Form1.cs"] = "class Form1 { }", ["Form1.Designer.cs"] = "", ["Form1.resx"] = "<root />", ["Properties/Resources.resx"] = "<root />", ["App.config"] = "<configuration />",
                ["packages.config"] = "<packages><package id=\"Newtonsoft.Json\" version=\"13.0.4\" targetFramework=\"net48\" /></packages>",
            },
        };
        Converted converted = made.Convert();
        Assert.Null(converted.Left?.Why.English);
        Assert.Equal("<Project Sdk=\"Microsoft.NET.Sdk\">\r\n  <PropertyGroup>\r\n    <OutputType>WinExe</OutputType>\r\n    <TargetFramework>net48</TargetFramework>\r\n" + Given
            + "    <EmbeddedResourceUseDependentUponConvention>true</EmbeddedResourceUseDependentUponConvention>\r\n    <DebugType>full</DebugType>\r\n  </PropertyGroup>\r\n"
            + "  <ItemGroup>\r\n    <PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.4\" />\r\n  </ItemGroup>\r\n"
            + "  <ItemGroup>\r\n    <Reference Include=\"System.Deployment\" />\r\n  </ItemGroup>\r\n"
            + "  <ItemGroup>\r\n    <EmbeddedResource Update=\"Properties\\Resources.resx\">\r\n      <Generator>ResXFileCodeGenerator</Generator>\r\n    </EmbeddedResource>\r\n  </ItemGroup>\r\n"
            + "  <ItemGroup>\r\n    <ProjectReference Include=\"..\\Core\\Core.csproj\" />\r\n  </ItemGroup>\r\n</Project>", converted.Text);
        Assert.True(converted.TakesPackages, "packages.config would stay beside the package references made of it");
        Assert.Empty(converted.Notes);
    }

    [Fact]
    public void What_a_build_would_take_differently_is_written_and_what_a_person_wrote_stays() => Cases.All(
        ("a build event stays where it reads what the build's import set, the SDK imported around it by name", () =>
        {
            string text = new Project(Head + Builds + Items(Forms) + End.Replace("</Project>", "  <PropertyGroup>\r\n    <PostBuildEvent>copy \"$(TargetPath)\" ..\\out</PostBuildEvent>\r\n  </PropertyGroup>\r\n</Project>", StringComparison.Ordinal)).Text();
            Assert.StartsWith("<Project>\r\n  <Import Project=\"Sdk.props\" Sdk=\"Microsoft.NET.Sdk\" />\r\n", text, StringComparison.Ordinal);
            Assert.EndsWith("  <Import Project=\"Sdk.targets\" Sdk=\"Microsoft.NET.Sdk\" />\r\n  <PropertyGroup>\r\n    <PostBuildEvent>copy \"$(TargetPath)\" ..\\out</PostBuildEvent>\r\n  </PropertyGroup>\r\n</Project>", text, StringComparison.Ordinal);
        }),
        ("files on disk the project left out stay out, a folder of nothing else as one", () =>
        {
            Project project = new(Head + Items(Forms + "    <Compile Include=\"Form1.cs\" />\r\n    <Compile Include=\"A.cs\" />\r\n    <Compile Include=\"B.cs\" />\r\n    <Compile Include=\"C.cs\" />\r\n") + End)
                { Files = { ["Form1.cs"] = "", ["A.cs"] = "", ["B.cs"] = "", ["C.cs"] = "", ["Form1 - Copy.cs"] = "", ["Old/One.cs"] = "", ["Old/Deep/Two.cs"] = "" } };
            Assert.Contains("<DefaultItemExcludes>$(DefaultItemExcludes);Form1 - Copy.cs;Old\\**</DefaultItemExcludes>", project.Text(), StringComparison.Ordinal);
        }),
        ("a file from elsewhere and one under a condition stay as written", () =>
        {
            const string linked = "    <Compile Include=\"..\\Shared\\Tools.cs\">\r\n      <Link>Tools.cs</Link>\r\n    </Compile>\r\n";
            Project project = new(Head + Items(Forms + linked) + End) { Files = { ["../Shared/Tools.cs"] = "" } };
            Assert.Contains(linked, project.Text(), StringComparison.Ordinal);
        }),
        ("a comment, a property and a condition of the person's own stay, in their order", () =>
        {
            const string own = "  <!-- Ours: the build server sets Channel. -->\r\n  <PropertyGroup Condition=\"'$(Channel)' == 'beta'\">\r\n    <DefineConstants>$(DefineConstants);BETA</DefineConstants>\r\n    <Ours>1</Ours>\r\n  </PropertyGroup>\r\n";
            Assert.Contains(own, new Project(Head + own + Items(Forms) + End).Text(), StringComparison.Ordinal);
        }),
        ("a platform of its own is the one taken where none is given, and is declared", () =>
        {
            string text = new Project((Head + Builds + Items(Forms) + End).Replace("AnyCPU", "x86", StringComparison.Ordinal)).Text();
            Assert.Contains("<Platform Condition=\"'$(Platform)' == '' Or '$(Platform)' == 'AnyCPU'\">x86</Platform>", text, StringComparison.Ordinal);
            Assert.Contains("<Platforms>x86</Platforms>", text, StringComparison.Ordinal);
        }),
        ("code asking for a symbol the SDK would define keeps it undefined", () =>
        {
            Project project = new(Head + Items(Forms + "    <Compile Include=\"Form1.cs\" />\r\n") + End) { Files = { ["Form1.cs"] = "#if NET48 && !DEBUG\r\nclass New { }\r\n#endif" } };
            Assert.Contains("<DisableImplicitFrameworkDefines>true</DisableImplicitFrameworkDefines>", project.Text(), StringComparison.Ordinal);
        }),
        ("a version numbered by the build keeps its build from being deterministic", () =>
        {
            Project project = new(Head + Items(Forms + "    <Compile Include=\"Info.cs\" />\r\n") + End) { Files = { ["Info.cs"] = "[assembly: AssemblyVersion(\"1.0.*\")]" } };
            Assert.Contains("<Deterministic>false</Deterministic>", project.Text(), StringComparison.Ordinal);
        }),
        ("one numbered so in a comment alone changes nothing, nor does one in a project that says it itself", () =>
        {
            Project project = new(Head + Items(Forms + "    <Compile Include=\"Info.cs\" />\r\n") + End) { Files = { ["Info.cs"] = "// Or let the build number it:\r\n// [assembly: AssemblyVersion(\"1.0.*\")]\r\n[assembly: AssemblyVersion(\"1.0.0.0\")]" } };
            Assert.DoesNotContain("Deterministic", project.Text(), StringComparison.Ordinal);
            Project own = new((Head + Items(Forms + "    <Compile Include=\"Info.cs\" />\r\n") + End).Replace("<FileAlignment>", "<Deterministic>true</Deterministic>\r\n    <FileAlignment>", StringComparison.Ordinal)) { Files = { ["Info.cs"] = "[assembly: AssemblyVersion(\"1.0.*\")]" } };
            Assert.DoesNotContain("<Deterministic>false", own.Text(), StringComparison.Ordinal);
        }),
        ("a program named as its file but for the case of its letters keeps its name", () =>
            Assert.Contains("<AssemblyName>shop</AssemblyName>", new Project((Head + Items(Forms) + End).Replace("<AssemblyName>Shop<", "<AssemblyName>shop<", StringComparison.Ordinal)).Text(), StringComparison.Ordinal)),
        ("pictures bring the package that builds them, and raise the packages it needs newer", () =>
        {
            Project project = new(Head + Items(Forms + "    <EmbeddedResource Include=\"Form1.resx\" />\r\n") + End)
            {
                Files =
                {
                    ["Form1.resx"] = "<root><data name=\"p.Image\" type=\"System.Drawing.Bitmap, System.Drawing\" mimetype=\"application/x-microsoft.net.object.bytearray.base64\"><value>AA==</value></data></root>",
                    ["packages.config"] = "<packages><package id=\"System.Memory\" version=\"4.5.4\" /><package id=\"Tool\" version=\"1.0.0\" developmentDependency=\"true\" /></packages>",
                },
            };
            Converted converted = project.Convert();
            Assert.Contains("    <PackageReference Include=\"System.Memory\" Version=\"4.6.3\" />\r\n    <PackageReference Include=\"Tool\" Version=\"1.0.0\" PrivateAssets=\"all\" />\r\n"
                + $"    <PackageReference Include=\"{ClassicConversion.PicturesPackage}\" Version=\"{ClassicConversion.PicturesVersion}\" />\r\n", converted.Text, StringComparison.Ordinal);
            Assert.Contains(converted.Changes, c => c.What == ConversionWords.PackageRaised(package: "System.Memory", from: "4.5.4", to: "4.6.3"));
        }),
        ("ClickOnce's settings go where nobody changed them, unless left out, and stay with a note where somebody did", () =>
        {
            string untouched = Head.Replace("  </PropertyGroup>\r\n", "    <PublishUrl>publish\\</PublishUrl>\r\n    <Install>true</Install>\r\n  </PropertyGroup>\r\n", StringComparison.Ordinal) + Items(Forms) + End;
            Assert.DoesNotContain("PublishUrl", new Project(untouched).Text(), StringComparison.Ordinal);
            PlanChoices kept = PlanChoices.Proposed with { Changes = new Dictionary<(string, string), bool> { [(Path.Combine(Folder, "Shop.csproj"), ClassicConversion.ClickOnceChange)] = false } };
            Assert.Contains("<PublishUrl>publish\\</PublishUrl>", new Project(untouched).Convert(kept).Text, StringComparison.Ordinal);
            Converted own = new Project(untouched.Replace("publish\\<", "\\\\server\\apps\\<", StringComparison.Ordinal)).Convert();
            Assert.Contains("<PublishUrl>\\\\server\\apps\\</PublishUrl>", own.Text, StringComparison.Ordinal);
            Assert.Equal([ConversionWords.ClickOnceKept], own.Notes.Select(n => n.What));
        }));

    private const string Xaml = "<ResourceDictionary />";

    /// <summary>A WPF app as Visual Studio wrote one: its XAML and the code beside it are the SDK's to find, its pictures stay its own to
    /// name, and Windows Forms beside it is said too.</summary>
    [Fact]
    public void A_wpf_project_visual_studio_made_keeps_only_what_the_sdk_does_not_give()
    {
        static string Compiled(string type, string file, string rest = "") => $"    <{type} Include=\"{file}\">\r\n{rest}      <Generator>MSBuild:Compile</Generator>\r\n      <SubType>Designer</SubType>\r\n    </{type}>\r\n";
        static string Beside(string file) => $"    <Compile Include=\"{file}.cs\">\r\n      <DependentUpon>{file.Split('\\')[^1]}</DependentUpon>\r\n      <SubType>Code</SubType>\r\n    </Compile>\r\n";
        Project made = new(Head.Replace("    <FileAlignment>", "    <ProjectTypeGuids>{60dc8134-eba5-43b8-bcc9-bb4bc16c2548};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids>\r\n    <FileAlignment>", StringComparison.Ordinal) + Builds
            + "  <ItemGroup>\r\n    <Reference Include=\"System.Xaml\">\r\n      <RequiredTargetFramework>4.0</RequiredTargetFramework>\r\n    </Reference>\r\n    <Reference Include=\"WindowsBase\" />\r\n    <Reference Include=\"PresentationFramework\" />\r\n"
            + "    <Reference Include=\"WindowsFormsIntegration\" />\r\n    <Reference Include=\"System.Speech\" />\r\n" + Forms + "  </ItemGroup>\r\n"
            + Items(Compiled("ApplicationDefinition", "App.xaml") + Compiled("Page", @"Views\Main.xaml") + Compiled("Page", @"Views\Copied.xaml", "      <CopyToOutputDirectory>Always</CopyToOutputDirectory>\r\n") + Compiled("Page", @"..\Shared\Look.xaml", "      <Link>Look.xaml</Link>\r\n")
                + Beside("App.xaml") + Beside(@"Views\Main.xaml"))
            + Items("    <Resource Include=\"Images\\logo.png\" />\r\n    <SplashScreen Include=\"splash.png\" />\r\n")
            + "  <Import Project=\"$(MSBuildBinPath)\\Microsoft.WinFX.targets\" />\r\n" + End)
        {
            Files = { ["App.xaml"] = Xaml, ["App.xaml.cs"] = "", ["Views/Main.xaml"] = Xaml, ["Views/Main.xaml.cs"] = "", ["Views/Copied.xaml"] = Xaml, ["../Shared/Look.xaml"] = Xaml, ["Images/logo.png"] = "", ["splash.png"] = "" },
        };
        Converted converted = made.Convert();
        Assert.Null(converted.Left?.Why.English);
        Assert.Equal("<Project Sdk=\"Microsoft.NET.Sdk\">\r\n  <PropertyGroup>\r\n    <OutputType>WinExe</OutputType>\r\n    <TargetFramework>net48</TargetFramework>\r\n"
            + Given.Replace("    <GenerateAssemblyInfo>", "    <UseWPF>true</UseWPF>\r\n    <GenerateAssemblyInfo>", StringComparison.Ordinal) + "    <DebugType>full</DebugType>\r\n  </PropertyGroup>\r\n"
            + Items("    <Reference Include=\"System.Speech\" />\r\n")
            + Items("    <Page Update=\"Views\\Copied.xaml\">\r\n      <CopyToOutputDirectory>Always</CopyToOutputDirectory>\r\n    </Page>\r\n    <Page Include=\"..\\Shared\\Look.xaml\">\r\n      <Link>Look.xaml</Link>\r\n    </Page>\r\n")
            + Items("    <Resource Include=\"Images\\logo.png\" />\r\n    <SplashScreen Include=\"splash.png\" />\r\n") + "</Project>", converted.Text);
        Assert.Empty(converted.Notes);
    }

    [Fact]
    public void Xaml_the_sdk_would_compile_differently_is_said() => Cases.All(
        ("a file the project leaves out, or takes as another kind, is no page", () =>
        {
            string text = new Project(Head + Items("    <ApplicationDefinition Include=\"App.xaml\" />\r\n    <Page Include=\"Main.xaml\" />\r\n    <Page Include=\"Look.xaml\" />\r\n    <Resource Include=\"Loose.xaml\" />\r\n    <EmbeddedResource Include=\"Kept.xaml\" />\r\n") + End)
                { Files = { ["App.xaml"] = Xaml, ["Main.xaml"] = Xaml, ["Look.xaml"] = Xaml, ["Loose.xaml"] = Xaml, ["Kept.xaml"] = Xaml, ["Old/Main.xaml"] = Xaml } }.Text();
            Assert.Contains("<DefaultItemExcludes>$(DefaultItemExcludes);Kept.xaml;Old\\**</DefaultItemExcludes>", text, StringComparison.Ordinal);
            Assert.Contains("<Resource Include=\"Loose.xaml\" />\r\n    <EmbeddedResource Include=\"Kept.xaml\" />", text, StringComparison.Ordinal);
        }),
        ("the application's own XAML by another name keeps an App.xaml beside it a page", () =>
        {
            string text = new Project(Head + Items("    <ApplicationDefinition Include=\"Start.xaml\" />\r\n    <Page Include=\"App.xaml\" />\r\n") + End) { Files = { ["App.xaml"] = Xaml, ["Start.xaml"] = Xaml } }.Text();
            Assert.Contains("<EnableDefaultApplicationDefinition>false</EnableDefaultApplicationDefinition>", text, StringComparison.Ordinal);
            Assert.Contains("  <ItemGroup>\r\n    <ApplicationDefinition Include=\"Start.xaml\" />\r\n  </ItemGroup>\r\n", text, StringComparison.Ordinal);
        }),
        ("a file beside the program is named to WPF, and to nothing else", () =>
        {
            const string content = "    <Content Include=\"media\\day.wmv\" />\r\n";
            Assert.Contains(content, new Project(Head + Items("    <Page Include=\"Main.xaml\" />\r\n" + content) + End) { Files = { ["Main.xaml"] = Xaml, ["media/day.wmv"] = "" } }.Text(), StringComparison.Ordinal);
            Assert.DoesNotContain("<Content", new Project(Head + Items(Forms + content) + End) { Files = { ["media/day.wmv"] = "" } }.Text(), StringComparison.Ordinal);
        }),
        ("a COM component is carried as it is, and what builds it is said at its line", () =>
        {
            const string com = "    <COMReference Include=\"WMPLib\">\r\n      <Guid>{6BF52A50-394A-11D3-B153-00C04F79FAA6}</Guid>\r\n      <EmbedInteropTypes>True</EmbedInteropTypes>\r\n    </COMReference>\r\n";
            Converted converted = new Project(Head + Items(com) + End).Convert();
            Assert.Contains(com, converted.Text, StringComparison.Ordinal);
            Assert.Equal([(15, ConversionWords.ComCarried("WMPLib"))], converted.Notes.Select(n => (n.Line, n.What)));
            Converted named = new Project(Head + Items("    <COMFileReference Include=\"Ledger.tlb\" />\r\n") + End).Convert();
            Assert.Equal([(15, ConversionWords.ComCarried("Ledger.tlb"))], named.Notes.Select(n => (n.Line, n.What)));
        }),
        ("a file ClickOnce publishes is named to it, and not where its settings are only those Visual Studio first writes", () =>
        {
            const string help = "    <Content Include=\"help.chm\" />\r\n";
            string Converted(string url) => new Project(Head + $"  <PropertyGroup>\r\n    <PublishUrl>{url}</PublishUrl>\r\n  </PropertyGroup>\r\n" + Items(Forms + help) + End) { Files = { ["help.chm"] = "" } }.Text();
            Assert.Contains(help, Converted("\\\\shop\\apps\\"), StringComparison.Ordinal);
            Assert.DoesNotContain("<Content", Converted("publish\\"), StringComparison.Ordinal);
        }),
        ("a rule set of the project's own stays, however it is named, and Visual Studio's goes", () =>
        {
            string Converted(string rules) => new Project(Head + $"  <PropertyGroup>\r\n    <CodeAnalysisRuleSet>{rules}</CodeAnalysisRuleSet>\r\n  </PropertyGroup>\r\n" + Items(Forms) + End) { Files = { ["Own.ruleset"] = "" } }.Text();
            Assert.All((string[])["$(SolutionDir)StyleCop.ruleset", "$(MSBuildThisFileDirectory)Own.ruleset", "Own.ruleset"], rules => Assert.Contains($"<CodeAnalysisRuleSet>{rules}<", Converted(rules), StringComparison.Ordinal));
            Assert.All((string[])["MinimumRecommendedRules.ruleset", "C:\\Program Files (x86)\\Microsoft Visual Studio 10.0\\Team Tools\\Static Analysis Tools\\\\Rule Sets\\AllRules.ruleset"],
                rules => Assert.DoesNotContain("CodeAnalysisRuleSet", Converted(rules), StringComparison.Ordinal));
        }),
        ("pages named by a wildcard stay the project's own list", () =>
        {
            string text = new Project(Head + Items("    <Page Include=\"Look*.xaml\" />\r\n") + End) { Files = { ["Look1.xaml"] = Xaml } }.Text();
            Assert.Contains("<EnableDefaultPageItems>false</EnableDefaultPageItems>", text, StringComparison.Ordinal);
            Assert.Contains("<Page Include=\"Look*.xaml\" />", text, StringComparison.Ordinal);
        }),
        ("a file under a condition is the project's alone to take", () =>
        {
            string text = new Project(Head + Items("    <Page Include=\"Main.xaml\" />\r\n    <Page Include=\"Trial.xaml\" Condition=\"'$(Channel)' == 'trial'\" />\r\n    <Compile Include=\"Trial.cs\" Condition=\"'$(Channel)' == 'trial'\" />\r\n") + End)
                { Files = { ["Main.xaml"] = Xaml, ["Trial.xaml"] = Xaml, ["Trial.cs"] = "" } }.Text();
            Assert.Contains("<DefaultItemExcludes>$(DefaultItemExcludes);Trial.xaml;Trial.cs</DefaultItemExcludes>", text, StringComparison.Ordinal);
            Assert.Contains("<Compile Include=\"Trial.cs\" Condition=\"'$(Channel)' == 'trial'\" />", text, StringComparison.Ordinal);
        }));

    [Fact]
    public void What_only_visual_studio_builds_or_nothing_says_leaves_the_project_whole() => Cases.All(
        ("a workflow's XAML, which WPF's build doesn't compile", () => Left(Items("    <XamlAppDef Include=\"Steps.xaml\" />\r\n"), ConversionWords.LeftKind, 15)),
        ("a WPF app run in a browser", () => Left("  <PropertyGroup>\r\n    <HostInBrowser>true</HostInBrowser>\r\n  </PropertyGroup>\r\n", ConversionWords.LeftKind, 15)),
        ("a web project's targets", () => Left("  <Import Project=\"$(VSToolsPath)\\WebApplications\\Microsoft.WebApplication.targets\" />\r\n", ConversionWords.LeftWeb, 14)),
        ("an assembly nothing says the file of", () => Left(Items("    <Reference Include=\"CrystalDecisions.Shared, Version=13.0\" />\r\n"), ConversionWords.LeftAssembly("CrystalDecisions.Shared"), 15)),
        ("a .pfx it is signed with", () => Left("  <PropertyGroup>\r\n    <SignAssembly>true</SignAssembly>\r\n    <AssemblyOriginatorKeyFile>shop.pfx</AssemblyOriginatorKeyFile>\r\n  </PropertyGroup>\r\n", ConversionWords.LeftKey("shop.pfx"), 16)),
        ("licensed controls, where an empty list goes", () =>
        {
            Project project = new(Head + Items(Forms + "    <EmbeddedResource Include=\"licenses.licx\" />\r\n") + End) { Files = { ["licenses.licx"] = "\r\n" } };
            Assert.DoesNotContain("licx", project.Text(), StringComparison.Ordinal);
            project.Files["licenses.licx"] = "Vendor.Grid, Vendor";
            Assert.Equal(ConversionWords.LeftLicenses("licenses.licx"), project.Convert().Left?.Why);
        }),
        ("a target taking one of the SDK's places", () => Left("  <Target Name=\"CoreCompile\" />\r\n", ConversionWords.LeftTarget("CoreCompile"), 14)));

    [Fact]
    public void A_converted_build_that_would_differ_is_told_with_what_mends_it()
    {
        Project project = new(Head + Builds + Items(Forms) + End);
        ConversionInput input = project.Input();
        Assert.Null(ClassicConversion.Differs(input, input.Now, out _));
        IReadOnlyList<ProjectMakes> prefers = [.. input.Now.Select((n, i) => n with { Properties = new Dictionary<string, string>(n.Properties) { ["Prefer32Bit"] = i == 0 ? "true" : "false" } })];
        Assert.Equal("Prefer32Bit", ClassicConversion.Differs(input with { Now = prefers }, input.Now, out IReadOnlyList<(string Name, string Value, string? Condition)> wanted));
        Assert.Equal([("Prefer32Bit", "true", "'$(Configuration)|$(Platform)' == 'Debug|AnyCPU'")], wanted);
        // Passenger's own build says it of a project once restored, which is no word of the project's.
        IReadOnlyList<ProjectMakes> restored = [.. input.Now.Select(n => n with { Properties = new Dictionary<string, string>(n.Properties) { ["NoStdLib"] = "true" } })];
        Assert.Null(ClassicConversion.Differs(input with { Now = restored }, input.Now, out _));
        IReadOnlyList<ProjectMakes> more = [.. input.Now.Select(n => n with { Items = [.. n.Items, new MadeItem(MSBuildNames.Compile, "Stray.cs", Path.Combine(Folder, "Stray.cs"), new Dictionary<string, string>(), true)] })];
        Assert.Equal(MSBuildNames.Compile, ClassicConversion.Differs(input, more, out wanted));
        Assert.Empty(wanted);
        // Once more what is there already, which the SDK refuses to build.
        MadeItem page = new(MSBuildNames.Page, "Main.xaml", Path.Combine(Folder, "Main.xaml"), new Dictionary<string, string>(), true);
        IReadOnlyList<ProjectMakes> once = [.. input.Now.Select(n => n with { Items = [.. n.Items, page] })];
        Assert.Equal(MSBuildNames.Page, ClassicConversion.Differs(input with { Now = once }, [.. once.Select(n => n with { Items = [.. n.Items, page] })], out _));
    }

    [Fact]
    public void An_app_configs_one_runtime_follows_the_framework_and_its_other_words_stay()
    {
        const string config = "<configuration>\r\n  <!-- ours -->\r\n  <startup><supportedRuntime version=\"v2.0.50727\"/></startup>\r\n</configuration>";
        Assert.Equal("<configuration>\r\n  <!-- ours -->\r\n  <startup><supportedRuntime version=\"v4.0\" sku=\".NETFramework,Version=v4.6.2\"/></startup>\r\n</configuration>", StartupRuntime.Written(config, "4.6.2"));
        Assert.Null(StartupRuntime.Written("<configuration />", "4.6.2"));
        // 3.5 runs on the runtime of 2.0, as what it was raised from.
        Assert.Null(StartupRuntime.Written(config, "3.5"));
    }

    private static string Items(string items) => "  <ItemGroup>\r\n" + items + "  </ItemGroup>\r\n";

    private static void Left(string part, Words why, int line)
    {
        Converted converted = new Project(Head + part + End).Convert();
        Assert.Equal((why, line), (converted.Left?.Why, converted.Left?.Line));
        Assert.Null(converted.Text);
    }

    /// <summary>A classic project's text with its folder's files, evaluated as MSBuild would evaluate it and an empty project of
    /// the SDK's in its place.</summary>
    private sealed class Project(string text)
    {
        private static string PathOf(string relative) => Path.GetFullPath(Path.Combine(Folder, relative.Replace('\\', '/')));

        public Dictionary<string, string> Files { get; } = [];

        public Converted Convert(PlanChoices? choices = null) => ClassicConversion.Of(Input(), choices ?? PlanChoices.Proposed);

        public string Text() => Convert() is { Text: { } converted } ? converted : throw new InvalidOperationException(Convert().Left?.Why.English);

        public ConversionInput Input()
        {
            Dictionary<string, string> files = Files.ToDictionary(f => PathOf(f.Key), f => f.Value, PathNames.Comparer);
            XElement root = XDocument.Parse(text).Root!;
            List<MadeItem> items = [.. root.Elements().Where(e => e.Name.LocalName == "ItemGroup").Elements().Select(i => new MadeItem(i.Name.LocalName, (string)i.Attribute("Include")!,
                PathOf((string)i.Attribute("Include")!), i.Elements().ToDictionary(m => m.Name.LocalName, m => m.Value), true))];
            bool wpf = ClassicConversion.UsesWpf("4.8", text, new ProjectMakes(new Dictionary<string, string>(), items, []));
            List<MadeItem> given = [.. ((string[])["System", "System.Windows.Forms", .. wpf ? (string[])["WindowsBase", "PresentationFramework", "System.Xaml", "WindowsFormsIntegration"] : []])
                    .Select(r => new MadeItem(MSBuildNames.Reference, r, string.Empty, new Dictionary<string, string>(), false)),
                .. files.Keys.Where(f => PathNames.IsUnder(f, Folder)).Select(f => new MadeItem(Path.GetExtension(f) switch { ".cs" => MSBuildNames.Compile, ".resx" => MSBuildNames.EmbeddedResource,
                        ".xaml" when wpf => PathNames.Same(f, PathOf("App.xaml")) ? MSBuildNames.ApplicationDefinition : MSBuildNames.Page, _ => MSBuildNames.None },
                    Path.GetRelativePath(Folder, f), f, new Dictionary<string, string>(), false))];
            string platform = text.Contains("|x86'", StringComparison.Ordinal) ? "x86" : "AnyCPU";
            string name = root.Descendants().First(e => e.Name.LocalName == MSBuildNames.AssemblyName).Value;
            return new ConversionInput(Path.Combine(Folder, "Shop.csproj"), text,
                [new ProjectMakes(Properties("Debug", platform, "full", name), items, []), new ProjectMakes(Properties("Release", platform, "pdbonly", name), items, [])],
                [new ProjectMakes(Properties("Debug", platform, "portable"), given, ["CoreCompile", "AfterBuild"]), new ProjectMakes(Properties("Release", platform, "portable"), given, ["CoreCompile", "AfterBuild"])])
            {
                Framework = "4.8",
                Read = files.GetValueOrDefault,
                Exists = files.ContainsKey,
            };
        }

        private static Dictionary<string, string> Properties(string configuration, string platform, string symbols, string name = "Shop")
        {
            Dictionary<string, string> properties = ClassicConversion.Asked.ToDictionary(n => n, _ => string.Empty);
            bool debug = configuration == "Debug";
            properties[MSBuildNames.AssemblyName] = name;
            properties["RootNamespace"] = "Shop";
            properties[MSBuildNames.OutputType] = "WinExe";
            properties[MSBuildNames.OutputPath] = $"bin\\{configuration}\\";
            properties["DebugSymbols"] = debug ? "true" : "false";
            properties["DebugType"] = symbols;
            properties["Optimize"] = debug ? "false" : "true";
            properties[MSBuildNames.DefineConstants] = debug ? "DEBUG;TRACE" : "TRACE";
            properties["WarningLevel"] = "4";
            properties["FileAlignment"] = "512";
            properties["Prefer32Bit"] = "false";
            properties[MSBuildNames.PlatformTarget] = platform == "x86" ? "x86" : string.Empty;
            return properties;
        }
    }
}
