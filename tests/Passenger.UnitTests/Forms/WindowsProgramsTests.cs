using Microsoft.CodeAnalysis;
using Passenger.WindowsForms;
using Passenger.WindowsForms.Analyzers;
using Passenger.WindowsForms.Fixes;

namespace Passenger.UnitTests.Forms;

/// <summary>A program of Windows' started by its name (<see cref="WindowsPrograms"/>), and the check it can be put into.</summary>
public sealed class WindowsProgramsTests
{
    private static readonly (string Code, bool IsTold)[] Rows =
    [
        ("Process.Start(\"cmd.exe\", \"/c dir\");", true),
        ("Process.Start(@\"C:\\Windows\\System32\\Control.exe\");", true),
        ("Process.Start(Environment.SystemDirectory + \"\\\\regedit\");", true),
        ("Process.Start(Path.Combine(Environment.SystemDirectory, \"taskkill.exe\"), text);", true),
        ("ProcessStartInfo made = new(\"powershell\");", true),
        ("ProcessStartInfo made = new() { FileName = \"mspaint.exe\", Arguments = text };", true),
        ("Process one = new();\none.StartInfo.FileName = \"cmd\";", true),
        // Each opens what it is given off Windows too, and has nothing to do there without.
        ("Process.Start(\"explorer.exe\", text);", false),
        ("Process.Start(\"notepad.exe\");", true),
        ("Process.Start(new ProcessStartInfo(\"explorer.exe\") { Arguments = text });", false),
        ("Process.Start(\"git\", \"status\");", false),
        ("Process.Start(\"https://example.org/cmd\");", false),
        ("Process.Start(text);", false),
        ("if (OperatingSystem.IsWindows())\n{\n    Process.Start(\"cmd.exe\");\n}", false),
    ];

    [Fact]
    public Task A_program_only_Windows_has_is_told_where_it_is_started() => Cases.EachAsync(Rows, async row =>
    {
        using AdhocWorkspace workspace = WindowsFixesTests.Workspace();
        Document document = WindowsFixesTests.Added(workspace, Written(row.Code), isCSharp: true);
        Diagnostic[] told = [.. await WindowsFixesTests.ToldAsync(document, new WindowsPrograms())];
        Assert.Equal(row.IsTold ? 1 : 0, told.Length);
        if (row.IsTold)
        {
            Assert.NotEmpty(await WindowsFixesTests.MadeAsync(document, told[0], new OnlyOnWindows(), new WindowsPrograms()));
        }
    }, row => row.Code);

    /// <summary>What the layer refuses to start by a name another system has too is told here as well.</summary>
    [Fact]
    public void Each_program_the_layer_takes_for_Windows_alone_is_told() => Assert.Empty(ProgramPlan.OthersHere.Except(WindowsPrograms.Names, StringComparer.OrdinalIgnoreCase));

    private static string Written(string code) => $"using System;\nusing System.Diagnostics;\nusing System.IO;\nclass C\n{{\n    static void M(string text)\n    {{\n        {code.Replace("\n", "\n        ", StringComparison.Ordinal)}\n    }}\n}}\n";
}
