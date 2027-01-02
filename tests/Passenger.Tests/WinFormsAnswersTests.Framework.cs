using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What the designer says of a form of a .NET Framework project, whose Windows Forms it knows by its reference assembly alone where it runs on modern .NET.</summary>
public sealed partial class WinFormsAnswersTests
{
    /// <summary>A .NET Framework project is offered no value its code would not compile with, told the defaults its own Windows Forms has, and its .resx names a type by the assembly .NET Framework has
    /// it in (#4361).</summary>
    [Fact]
    public async Task A_net_framework_project_is_offered_the_values_and_told_the_defaults_of_its_own_windows_forms()
    {
        string assembly = await BuiltForFrameworkAsync(PathNames.Canonical(TestFolders.Create("of-framework-")), "AnyCPU", "namespace Old\n{\n    public class Plain : System.Windows.Forms.UserControl\n    {\n    }\n}\n");
        string forms = File.ReadAllText(Path.Combine(Path.GetDirectoryName(assembly)!, "forms.txt")).Trim();
        await using Designer designer = new(assembly: assembly, forms: forms), modern = new();
        Dictionary<string, DesignProperty> button = await PropertiesAsync(designer, "System.Windows.Forms.Button"), list = await PropertiesAsync(designer, "System.Windows.Forms.ListView");
        Assert.Contains("Retry", button["DialogResult"].Choices!);
        Assert.DoesNotContain("TryAgain", button["DialogResult"].Choices!);
        Assert.Contains("Red", button["BackColor"].Choices!);
        Assert.DoesNotContain("RebeccaPurple", button["BackColor"].Choices!);
        Assert.StartsWith("System.CodeDom.MemberAttributes, System, Version=4.0.0.0,", button["Modifiers"].Kept, StringComparison.Ordinal);
        Assert.Equal((bool.TrueString, bool.TrueString), (list["HideSelection"].Text, list["HideSelection"].Default));

        // A project on modern .NET has them all, and its own default.
        Dictionary<string, DesignProperty> its = await PropertiesAsync(modern, "System.Windows.Forms.Button");
        Assert.Contains("TryAgain", its["DialogResult"].Choices!);
        Assert.Contains("RebeccaPurple", its["BackColor"].Choices!);
        Assert.Equal(bool.FalseString, (await PropertiesAsync(modern, "System.Windows.Forms.ListView"))["HideSelection"].Default);

        static async Task<Dictionary<string, DesignProperty>> PropertiesAsync(Designer asked, string type) =>
            (await asked.AskAsync(Blank(ControlCode(type, [])) with { Inspect = "control1" })).Properties!.ToDictionary(p => p.Name, StringComparer.Ordinal);
    }

    /// <summary>A library for .NET Framework built for a platform into a folder of its own, beside which it says where its Windows Forms is; of the source given, else of what the folder holds.</summary>
    private static async Task<string> BuiltForFrameworkAsync(string folder, string platform, string? source = null)
    {
        if (source is not null)
        {
            TestFolders.Write(folder, "Old/Old.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n    <OutputType>Library</OutputType>\n    <UseWindowsForms>true</UseWindowsForms>\n"
                + "  </PropertyGroup>\n  <Target Name=\"TellForms\" AfterTargets=\"Build\">\n    <ItemGroup>\n      <_Forms Include=\"@(ReferencePath)\" Condition=\"'%(Filename)' == 'System.Windows.Forms'\" />\n    </ItemGroup>\n"
                + "    <WriteLinesToFile File=\"$(OutDir)forms.txt\" Lines=\"@(_Forms)\" Overwrite=\"true\" />\n  </Target>\n</Project>\n");
            TestFolders.Write(folder, "Old/Controls.cs", source);
        }
        string output = Path.Combine(folder, platform);
        ChildResult built = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", Path.Combine(folder, "Old", "Old.csproj"), "-nologo", "-o", output, $"-p:PlatformTarget={platform}"], folder),
            limit: Restore.Limit, cancel: TestContext.Current.CancellationToken);
        Assert.True(built.Succeeded, built.Output);
        return Path.Combine(output, "Old.dll");
    }
}
