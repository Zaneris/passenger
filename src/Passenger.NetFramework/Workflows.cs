using System.Diagnostics;
using System.Xml.Linq;

namespace Passenger.NetFramework;

/// <summary>The classes of a project's workflows (.xaml), which Visual Studio's build has made by a step that .NET Framework
/// brings with every Windows: run by Windows' own MSBuild over a project of Passenger's own in the build's folder, holding
/// what the step reads. The code around them is compiled for it by the compiler the project's own build uses.</summary>
internal static class Workflows
{
    /// <summary>Names the program and the compiler's library that a start of this program as the step's compiler runs.</summary>
    public const string Compiler = "PASSENGER_STEP_COMPILER";

    /// <summary>The step's targets: the classes alone, or with their expressions compiled and each workflow validated.</summary>
    private const string Types = "XamlMarkupCompilePass1", Whole = "ValidationExtension;ExpressionBuildExtension;XamlMarkupCompilePass1;XamlMarkupCompilePass2";

    private static readonly XNamespace Build = "http://schemas.microsoft.com/developer/msbuild/2003";

    /// <summary>Makes the classes in <paramref name="folder"/>, which is this step's alone, and writes the list
    /// <paramref name="made"/>: code|FILE for each to compile, xaml|FILE|PLACE for each to embed. False where the step failed, its
    /// errors said at the project's own files.</summary>
    public static bool Make(string project, string folder, string made, bool whole, string[][] lines, string compiler)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
        XElement properties = new(Build + "PropertyGroup", Of(lines, "set", 3).Select(l => new XElement(Build + l[1], l[2])),
            new XElement(Build + "IntermediateOutputPath", @"made\"));
        XElement items = new(Build + "ItemGroup",
            Of(lines, "reference", 2).Select(l => Item("ReferencePath", l[1])),
            Of(lines, "compile", 2).Select(l => Item("Compile", l[1])),
            Of(lines, "import", 2).Select(l => Item("Import", l[1])),
            Of(lines, "xaml", 3).Select(l => Item("XamlAppDef", l[2])));
        foreach (string[] xaml in Of(lines, "xaml", 3))
        {
            string copy = Path.Combine(folder, xaml[2]);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, "made", xaml[2]))!);
            File.Copy(xaml[1], copy);
        }
        bool basic = Path.GetExtension(project).Equals(".vbproj", StringComparison.OrdinalIgnoreCase);
        string own = Path.Combine(folder, Path.GetFileName(project));
        new XDocument(new XElement(Build + "Project", new XAttribute("ToolsVersion", "4.0"), properties, items,
            new XElement(Build + "Import", new XAttribute("Project", basic ? @"$(MSBuildToolsPath)\Microsoft.VisualBasic.targets" : @"$(MSBuildToolsPath)\Microsoft.CSharp.targets")))).Save(own);
        if (!Run(own, whole, compiler, said => Told(said, folder, lines)))
        {
            return false;
        }
        List<string> list = [];
        list.AddRange(Listed(own, "XamlGeneratedCodeFileListAbsolute.txt").Select(file => $"code|{file}"));
        list.AddRange(Listed(own, "XamlGeneratedXamlFileListAbsolute.txt").Select(file => $"xaml|{file}|{file.Substring(Path.Combine(folder, "made").Length + 1)}"));
        File.WriteAllLines(made, list);
        return true;
    }

    /// <summary>This program started as the step's compiler: the build's own compiler run with what it was given.</summary>
    public static int Compile(string compiler)
    {
        string[] named = compiler.Split('|');
        // What follows this program's own name on its command line, quoted as it came.
        string line = Environment.CommandLine;
        int from = line.StartsWith("\"", StringComparison.Ordinal) ? line.IndexOf('"', 1) + 1 : line.IndexOf(' ') is var space && space >= 0 ? space : line.Length;
        using Process run = Process.Start(new ProcessStartInfo(named[0], $"\"{named[1]}\"{line.Substring(from)}") { UseShellExecute = false })!;
        run.WaitForExit();
        return run.ExitCode;
    }

    private static IEnumerable<string[]> Of(string[][] lines, string kind, int parts) => lines.Where(l => l.Length == parts && l[0] == kind);

    /// <summary>An item, what MSBuild reads as its own in a file's name written as its code.</summary>
    private static XElement Item(string kind, string file) => new(Build + kind, new XAttribute("Include", string.Concat(file.Select(c => "%$@';?*".IndexOf(c) >= 0 ? $"%{(int)c:x2}" : c.ToString()))));

    private static bool Run(string project, bool whole, string compiler, Action<string> told)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string[] places = [.. ((string[])["Framework64", "Framework"]).Select(bits => Path.Combine(windows, "Microsoft.NET", bits, "v4.0.30319", "MSBuild.exe"))];
        ProcessStartInfo start = new(places.FirstOrDefault(File.Exists) ?? places[0],
            $"\"{project}\" /nologo /verbosity:quiet /clp:NoSummary /nodeReuse:false /target:{(whole ? Whole : Types)}")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(project),
        };
        // A build of .NET's MSBuild names its own files by variables, which this one would read for its own.
        foreach (string name in start.EnvironmentVariables.Keys.Cast<string>().Where(IsMSBuilds).ToArray())
        {
            start.EnvironmentVariables.Remove(name);
        }
        start.EnvironmentVariables[Compiler] = compiler;
        using Process run = Process.Start(start)!;
        // A workflow that isn't valid is an error the step says and still ends well with.
        bool failed = false;
        while (run.StandardOutput.ReadLine() is { } line)
        {
            failed |= line.Contains(": error");
            told(line);
        }
        run.WaitForExit();
        return run.ExitCode == 0 && !failed;
    }

    private static bool IsMSBuilds(string name) => name.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Custom", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Platform", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Roslyn", StringComparison.OrdinalIgnoreCase);

    /// <summary>A line the step said, its files the person's own, and without its project, which the build that hears it adds.</summary>
    private static void Told(string said, string folder, string[][] lines)
    {
        foreach (string[] xaml in Of(lines, "xaml", 3))
        {
            said = said.Replace(Path.Combine(folder, xaml[2]), xaml[1]);
            said = said.StartsWith(xaml[2] + "(", StringComparison.OrdinalIgnoreCase) ? xaml[1] + said.Substring(xaml[2].Length) : said;
        }
        int own = said.LastIndexOf(" [" + folder, StringComparison.OrdinalIgnoreCase);
        Console.WriteLine(own < 0 ? said : said.Substring(0, own));
    }

    private static IEnumerable<string> Listed(string own, string list)
    {
        string folder = Path.GetDirectoryName(own)!;
        string file = Path.Combine(folder, "made", $"{Path.GetFileName(own)}.{list}");
        return File.Exists(file) ? File.ReadAllLines(file).Where(l => l.Length > 0).Select(l => Path.GetFullPath(Path.Combine(folder, l))).Distinct(StringComparer.OrdinalIgnoreCase) : [];
    }
}
