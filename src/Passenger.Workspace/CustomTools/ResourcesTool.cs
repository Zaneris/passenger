using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Workspace.CustomTools;

/// <summary>What makes the class a project's code takes its resources from (<see cref="ResourcesCode"/>) as their .resx file is saved;
/// in Visual Basic a class too, or the module My.Resources is.</summary>
public sealed partial class ResourcesTool(string name, bool isPublic, bool isModule) : CustomTool(name)
{
    public override Task<ToolMade> MakeAsync(ToolAsk ask, CancellationToken stopping)
    {
        string folder = Path.GetDirectoryName(ask.Item.Path)!;
        IReadOnlyList<ResourceEntry> resources = ResourcesFile.Read(ask.Text, file =>
        {
            string path = Path.GetFullPath(Path.Combine(folder, file.Replace('\\', '/')));
            return FoundPaths.Askable(path) ? ask.Read(path) : null;
        });
        string output = ask.Output(ask.IsVisualBasic ? ".Designer.vb" : ".Designer.cs"), file = Path.GetFileNameWithoutExtension(ask.Item.Path);
        string? before = ask.Read(output);
        string space = ask.Namespace is { Length: 0 } && isModule ? "My.Resources" : ask.Namespace;
        ResourcesCode.Shape shape = new(file, space, Resources(ask, file, space, before), isPublic, isModule && ask.IsVisualBasic);
        return Task.FromResult(new ToolMade([new ToolFile(output, ask.IsVisualBasic ? ResourcesCode.VisualBasic(resources, shape, before) : ResourcesCode.CSharp(resources, shape, before))]));
    }

    /// <summary>The name the resources have in the program: after the project's namespace and the file's folders, or, where the project
    /// names them itself, as the class made before asks for them.</summary>
    private static string Resources(ToolAsk ask, string file, string space, string? before) =>
        before is not null && Asked().Match(before) is { Success: true } said && Declared().Match(before) is { Success: true } declared && declared.Groups[1].Value == space
            && (said.Groups[1].Value == file || said.Groups[1].Value.EndsWith("." + file, StringComparison.Ordinal)) ? said.Groups[1].Value
        : string.Join('.', ((string[])[ask.IsVisualBasic ? ask.RootNamespace : ask.Placed, file]).Where(p => p.Length > 0));

    [GeneratedRegex("ResourceManager\\(\"([^\"]+)\", ", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Asked();

    [GeneratedRegex("\n[Nn]amespace ([^\\s{]+)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Declared();
}
