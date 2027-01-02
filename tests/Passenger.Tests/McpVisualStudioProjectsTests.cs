using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A solution that holds an Office add-in, an extension for Visual Studio, a SharePoint project and a setup project, whose packages only
/// Visual Studio's own steps make: the first three load, have their help and are built as libraries, the last is passed over, and each is
/// said once in Problems and once by a build, the solution's other projects as they would be without them.</summary>
public sealed class McpVisualStudioProjectsTests : McpRig
{
    private const string CSharp = "{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}";

    [Fact]
    public async Task What_only_visual_studio_packages_loads_and_is_built_as_its_code_and_said_once()
    {
        string folder = PathNames.Canonical(TestFolders.Create("studios-projects-"));
        try
        {
            TestFolders.Write(folder, "Lib/Words.cs", "namespace Lib\n{\n    public static class Words\n    {\n        public static string Said() { return \"said\"; }\n    }\n}\n");
            TestFolders.Write(folder, "Lib/Lib.csproj", Project("Lib", null, null, "Words.cs"));
            (string Name, string Kinds, string Targets)[] theirs =
            [
                ("Addin", "{BAA0C2D2-18E2-41B9-852F-F413020CAA33}", "OfficeTools\\Microsoft.VisualStudio.Tools.Office.targets"),
                ("Ext", "{82b43b9b-a64c-4715-b499-d71e9ca2bd60}", "VSSDK\\Microsoft.VsSDK.targets"),
                // SharePoint's templates name the kind of Workflow 3 too, which the project holds nothing of.
                ("Points", "{C1CDDADD-2546-481F-9697-4EA41081F2FC};{14822709-B5A1-4724-98CA-57A101D1B079}", "SharePointTools\\Microsoft.VisualStudio.SharePoint.targets"),
            ];
            foreach ((string name, string kinds, string targets) in theirs)
            {
                TestFolders.Write(folder, $"{name}/Uses.cs", $"namespace {name}\n{{\n    public static class Uses\n    {{\n        public static string It() {{ return Lib.Words.Said(); }}\n    }}\n}}\n");
                TestFolders.Write(folder, $"{name}/{name}.csproj", Project(name, kinds, targets, "Uses.cs"));
            }
            TestFolders.Write(folder, "Setup/Setup.vdproj", "\"DeployProject\"\n{\n\"VSVersion\" = \"3:800\"\n\"ProjectName\" = \"8:Setup\"\n}\n");
            TestFolders.Write(folder, "All.sln", Solution());
            await using McpClient client = await Start(["--mcp", folder]);

            string used = Text(await Call(client, McpTools.CodeUsages, new() { ["symbol"] = "Words.Said" }));
            // Its folder's name as the answer writes it, between whichever slashes.
            Assert.All(theirs, project => Assert.True(used.Contains($"\"path\":\"{project.Name}", StringComparison.Ordinal), $"{project.Name} has no help, as it didn't load: {used}"));

            string built = Text(await Call(client, McpTools.ProjectBuild, new()));
            Assert.True(built.Contains("\"succeeded\":true", StringComparison.Ordinal), $"The solution isn't built for what only Visual Studio packages: {built}");
            Assert.All((string[])["Addin", "Ext", "Points", "Lib"], name => Assert.True(File.Exists(Path.Combine(folder, name, "bin", "Debug", name + ".dll")), $"{name}'s code wasn't built: {built}"));

            // Read as JSON writes them, an apostrophe among them.
            string listed = Text(await Call(client, McpTools.CodeProblems, new()));
            foreach (Words said in (Words[])[ProjectWords.OfficeAddInUnmade("Addin"), ProjectWords.ExtensionUnmade("Ext"), ProjectWords.SharePointUnmade("Points"), ProjectWords.SetupUnbuilt("Setup")])
            {
                Assert.Equal(1, Times(built, said.English));
                // Once among the projects' own problems, once among the last build's.
                Assert.Equal(2, Times(listed, said.English));
            }
            Assert.Equal(0, Times(listed, ProjectWords.WorkflowsUnbuilt("Points").English));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    private static int Times(string json, string said) => json.Split($"\"message\":{System.Text.Json.JsonSerializer.Serialize(said, Unescaped)}").Length - 1;

    private static readonly System.Text.Json.JsonSerializerOptions Unescaped = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Project(string name, string? kinds, string? targets, string file) =>
        "<Project ToolsVersion=\"15.0\" DefaultTargets=\"Build\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n"
        + "  <Import Project=\"$(MSBuildExtensionsPath)\\$(MSBuildToolsVersion)\\Microsoft.Common.props\" Condition=\"Exists('$(MSBuildExtensionsPath)\\$(MSBuildToolsVersion)\\Microsoft.Common.props')\" />\n"
        + "  <PropertyGroup>\n    <Configuration Condition=\" '$(Configuration)' == '' \">Debug</Configuration>\n    <Platform Condition=\" '$(Platform)' == '' \">AnyCPU</Platform>\n"
        + (kinds is null ? string.Empty : $"    <ProjectTypeGuids>{kinds};{CSharp}</ProjectTypeGuids>\n")
        + $"    <OutputType>Library</OutputType>\n    <RootNamespace>{name}</RootNamespace>\n    <AssemblyName>{name}</AssemblyName>\n    <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>\n    <OutputPath>bin\\$(Configuration)\\</OutputPath>\n  </PropertyGroup>\n"
        + $"  <ItemGroup>\n    <Reference Include=\"System\" />\n    <Compile Include=\"{file}\" />\n  </ItemGroup>\n"
        + (targets is null ? string.Empty : "  <ItemGroup>\n    <ProjectReference Include=\"..\\Lib\\Lib.csproj\" />\n  </ItemGroup>\n")
        + "  <Import Project=\"$(MSBuildToolsPath)\\Microsoft.CSharp.targets\" />\n"
        + (targets is null ? string.Empty : $"  <Import Project=\"$(VSToolsPath)\\{targets}\" Condition=\"'$(VSToolsPath)' != ''\" />\n") + "</Project>\n";

    private static string Solution()
    {
        (string Kind, string Name, string File, string Platform)[] projects =
        [
            (CSharp, "Lib", "Lib\\Lib.csproj", "|Any CPU"), (CSharp, "Addin", "Addin\\Addin.csproj", "|Any CPU"), (CSharp, "Ext", "Ext\\Ext.csproj", "|Any CPU"), (CSharp, "Points", "Points\\Points.csproj", "|Any CPU"),
            ("{54435603-DBB4-11D2-8724-00A0C9A8B90C}", "Setup", "Setup\\Setup.vdproj", string.Empty),
        ];
        return "Microsoft Visual Studio Solution File, Format Version 12.00\n" + string.Concat(projects.Select((p, at) => $"Project(\"{p.Kind}\") = \"{p.Name}\", \"{p.File}\", \"{Id(at)}\"\nEndProject\n"))
            + "Global\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\n\t\tDebug|Any CPU = Debug|Any CPU\n\tEndGlobalSection\n\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\n"
            + string.Concat(projects.Select((p, at) => $"\t\t{Id(at)}.Debug|Any CPU.ActiveCfg = Debug{p.Platform}\n\t\t{Id(at)}.Debug|Any CPU.Build.0 = Debug{p.Platform}\n")) + "\tEndGlobalSection\nEndGlobal\n";

        static string Id(int at) => $"{{{at + 1}1111111-1111-1111-1111-111111111111}}";
    }
}
