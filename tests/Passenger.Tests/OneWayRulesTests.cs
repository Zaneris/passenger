using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>A project builds one way on every machine: nothing of Passenger looks whether Visual Studio's files are there to
/// choose what it does, its C++ tools for a publish with native AOT included, so what a person sees with Visual Studio is what they have
/// without it.</summary>
[Collection(Beside.Name)]
public sealed class OneWayRulesTests
{
    /// <summary>The places, variables and calls by which Visual Studio's files, its build tools', its C++ tools' and the wrappers and
    /// reference assemblies they put on a machine are found.</summary>
    private static readonly Regex Looks = new(@"Reference Assemblies[\\/""]|Primary ?Interop ?Assembl|MSBuildProgramFiles32|Microsoft SDKs|Windows Kits|\bvswhere\b|\bVSINSTALLDIR\b|\bDevEnvDir\b|\bVSAPPIDDIR\b"
        + @"|Program Files[^""']*Microsoft Visual Studio|AssemblyFoldersEx|Microsoft\.VisualStudio\.Setup"
        + @"|vcvars|\bVC[\\/]+(Tools|Auxiliary)\b|\bVCINSTALLDIR\b|\bVCTools(InstallDir|Version)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Whether a file or folder is there, asked of a place a build names for Visual Studio's own files.</summary>
    private static readonly Regex Asks = new(@"\bExists\s*\(\s*'[^']*\$\((VSToolsPath|MSBuildExtensionsPath(32|64)|MSBuildProgramFiles32|VisualStudioVersion|FrameworkSDKRoot|SDK\d+ToolsPath)\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What reads these names in a project's own text, by file and why it looks at no machine.</summary>
    private static readonly Dictionary<string, string> Read = new(StringComparer.Ordinal)
    {
        ["src/Passenger.Workspace/Conversion/ClassicProject.cs"] = "tells the imports of Visual Studio's targets a project being upgraded has",
        ["src/Passenger.Workspace/Conversion/FrameworkAssemblies.cs"] = "tells a hint path to .NET Framework's own assemblies in a project being upgraded, whose file is never asked for",
        ["src/Passenger.NetFramework/InstalledLibraries.cs"] = "tells what Visual Studio put among a machine's installed libraries, to leave it out",
        ["src/Passenger.Host/AotTools.cs"] = "reads what the .NET SDK's own search for the C++ tools ended with, to say what a publish that failed lacks",
        ["src/Passenger.NetFramework/build/Passenger.VisualStudio.targets"] = "tells a hint path that leads to Visual Studio's folders, whose file is never asked for",
    };

    /// <summary>The step that the package linking native AOT runs within a person's build, which stands outside src.</summary>
    private static IEnumerable<(string Relative, string Path)> LinkerStep() =>
        Directory.EnumerateFiles(Path.Combine(Debuggees.Root, "tools", "Passenger.AotLinker.Build"), "*.cs").Order(StringComparer.Ordinal).Select(f => (PathNames.Relative(f, Debuggees.Root)!, f));

    [Fact]
    public void Nothing_looks_for_visual_studios_files()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        List<string> found = [];
        HashSet<string> read = [];
        foreach ((string relative, string file) in SourceFiles.CSharp().Concat(LinkerStep()))
        {
            string text = File.ReadAllText(file);
            if (!Looks.IsMatch(text))
            {
                continue;
            }
            foreach (SyntaxToken token in CSharpSyntaxTree.ParseText(text, cancellationToken: cancel).GetRoot(cancel).DescendantTokens().Where(t => Looks.IsMatch(t.ValueText) || Looks.IsMatch(t.Text)))
            {
                Tell(relative, token.GetLocation().GetLineSpan().StartLinePosition.Line + 1, token.Text);
            }
        }
        string sources = Path.Combine(Debuggees.Root, "src");
        foreach (string file in Directory.EnumerateFiles(sources, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f) is ".targets" or ".props" or ".proj" or ".csproj" or ".Targets"))
        {
            XDocument build = XDocument.Load(file, LoadOptions.SetLineInfo);
            foreach (XObject part in build.Descendants().SelectMany(e => e.Attributes().Cast<XObject>().Concat(e.Nodes().OfType<XText>())))
            {
                string text = part is XAttribute attribute ? attribute.Value : ((XText)part).Value;
                if (Looks.IsMatch(text) || Asks.IsMatch(text))
                {
                    Tell(PathNames.Relative(file, Debuggees.Root)!, ((System.Xml.IXmlLineInfo)part).LineNumber, text.Trim());
                }
            }
        }
        Assert.True(found.Count == 0, "A project builds one way on every machine, so nothing looks whether Visual Studio's files, or the wrappers and reference assemblies it "
            + $"put there, are there to choose what it does: Passenger brings or makes its own, always, as the package Passenger.AotLinker links a publish with native AOT, "
            + $"offered alike everywhere (AotLinkerPackage).\n{string.Join('\n', found)}");
        Assert.True(read.SetEquals(Read.Keys), $"What only reads these names in a project's text no longer does, and leaves the list: {string.Join(", ", Read.Keys.Except(read))}");

        void Tell(string relative, int line, string text)
        {
            if (Read.ContainsKey(relative) && !Asks.IsMatch(text))
            {
                read.Add(relative);
            }
            else
            {
                found.Add($"{relative} (line {line}) {text}");
            }
        }
    }

    /// <summary>The looks Passenger once had, each of which the rule tells.</summary>
    [Fact]
    public void Each_look_there_once_was_is_told()
    {
        Assert.All((string[])
        [
            @"!Exists('$(MSBuildProgramFiles32)\Reference Assemblies\Microsoft\Framework\.NETFramework\$(TargetFrameworkVersion)\RedistList\FrameworkList.xml')",
            @"!Exists('$(VSToolsPath)\WebApplications\Microsoft.WebApplication.targets')",
            @"!Exists('$(MSBuildExtensionsPath32)\Microsoft\VisualStudio\v$(VisualStudioVersion)\FSharp\Microsoft.FSharp.Targets')",
            "GetPrimaryInteropAssembly", "\"Reference Assemblies\"",
        ], look => Assert.True(Looks.IsMatch(look) || Asks.IsMatch(look), look));
    }
}
