using System.CodeDom.Compiler;
using System.Globalization;
using System.Text;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace.CustomTools;

/// <summary>What makes a file's code as it is saved, by the name a project's item gives it (its Generator), as Visual Studio's
/// custom tool of that name does. Every one Passenger has is in <see cref="All"/>; an item naming another is left alone.</summary>
public abstract class CustomTool(string name)
{
    public static IReadOnlyList<CustomTool> All { get; } =
    [
        new SettingsTool("SettingsSingleFileGenerator", isPublic: false),
        new SettingsTool("PublicSettingsSingleFileGenerator", isPublic: true),
        new ResourcesTool("ResXFileCodeGenerator", isPublic: false, isModule: false),
        new ResourcesTool("PublicResXFileCodeGenerator", isPublic: true, isModule: false),
        new ResourcesTool("VbMyResourcesResXFileCodeGenerator", isPublic: false, isModule: true),
        new ResourcesTool("PublicVbMyResourcesResXFileCodeGenerator", isPublic: true, isModule: true),
        new DataSetTool(),
        new TemplateTool("TextTemplatingFileGenerator", isClass: false),
        new TemplateTool("TextTemplatingFilePreprocessor", isClass: true),
    ];

    private static readonly ProjectFact<IReadOnlyDictionary<string, EvaluatedItem>> Items = new(project => (project.Evaluated?.Items ?? [])
        .Where(i => i.Tool is not null && Of(i) is not null).DistinctBy(i => i.Path, PathNames.Comparer).ToDictionary(i => i.Path, PathNames.Comparer));

    public string Name { get; } = name;

    /// <summary>The tool an item names; null for none Passenger has.</summary>
    public static CustomTool? Of(EvaluatedItem item) => item.Tool is { } named ? All.FirstOrDefault(t => t.Name.Equals(named.Name, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>A project's templates, which a file they include has run again.</summary>
    public static IEnumerable<EvaluatedItem> TemplatesOf(ProjectModel project) => Items.Of(project).Values.Where(i => Of(i) is TemplateTool);

    /// <summary>A project's item of a file one of the tools makes code of; null for any other file.</summary>
    public static EvaluatedItem? ItemOf(ProjectModel project, string file) => Items.Of(project).GetValueOrDefault(file);

    /// <summary>Whether it runs code of the folder's, which a folder not trusted has none run of.</summary>
    public virtual bool RunsCode => false;

    /// <summary>What the tool makes of a file as it stands. Throws a <see cref="CustomToolFailure"/> where it makes nothing, whose
    /// code then stays as it was.</summary>
    public abstract Task<ToolMade> MakeAsync(ToolAsk ask, CancellationToken stopping);
}

/// <summary>What a custom tool made of a file, and what a person is told besides.</summary>
public sealed record ToolMade(IReadOnlyList<ToolFile> Files, Words? Note = null)
{
    /// <summary>The warnings said on the way, each at its place.</summary>
    public IReadOnlyList<ToolSaid> Said { get; init; } = [];

    /// <summary>For a tool whose files come and go with what it reads, those it made before and makes no more; null for any other.</summary>
    public IReadOnlyList<string>? Gone { get; init; }
}

/// <summary>A file a custom tool makes or changes, whole.</summary>
public sealed record ToolFile(string Path, string Text)
{
    /// <summary>The encoding asked for it by name; null for the file's own, or for one made anew that of the file it is made of.</summary>
    public string? Encoding { get; init; }
}

/// <summary>What a custom tool is asked: the item, its project and its text as it is stored, and how any other file's text is read
/// (null for one not there).</summary>
public sealed record ToolAsk(ProjectModel Project, EvaluatedItem Item, string Text, Func<string, string?> Read)
{
    /// <summary>The solution open, which a template may name files by; null for none.</summary>
    public string? Solution { get; init; }

    public bool IsVisualBasic => System.IO.Path.GetExtension(Project.Path).Equals(".vbproj", StringComparison.OrdinalIgnoreCase);

    public string RootNamespace => Project.Property(CarriedProperties.RootNamespace) ?? string.Empty;

    /// <summary>The file the code goes to, always beside the item: of the name the tool last wrote, as the item says, else of the item's
    /// with this ending.</summary>
    public string Output(string ending) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Item.Path)!,
        Item.Tool?.Output is { } last ? System.IO.Path.GetFileName(last.Replace('\\', '/')) : System.IO.Path.GetFileNameWithoutExtension(Item.Path) + ending);

    /// <summary>The namespace of the code: the one the item asks for, else in C# <see cref="Placed"/>. Empty for none: Visual Basic's
    /// compiler puts the project's own over it.</summary>
    public string Namespace => Item.Tool?.Namespace is { } asked ? Valid(asked) : IsVisualBasic ? string.Empty : Placed;

    /// <summary>The project's namespace and the folders the file shows in.</summary>
    public string Placed
    {
        get
        {
            string shown = Item.Link ?? PathNames.Relative(Item.Path, Project.Folder) ?? System.IO.Path.GetFileName(Item.Path);
            string[] folders = shown.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)[..^1];
            return Valid(string.Join('.', [.. RootNamespace.Split('.', StringSplitOptions.RemoveEmptyEntries), .. folders]));
        }
    }

    private static string Valid(string dotted) => string.Join('.', dotted.Split('.', StringSplitOptions.RemoveEmptyEntries).Select(Identifier));

    /// <summary>A file's or folder's name as an identifier: one that begins with a digit after an underscore, each character no name may
    /// hold one.</summary>
    public static string Identifier(string name)
    {
        if (CodeGenerator.IsValidLanguageIndependentIdentifier(name))
        {
            return name;
        }
        StringBuilder made = new(name.Length > 0 && char.IsAsciiDigit(name[0]) ? "_" : string.Empty);
        foreach (char each in name)
        {
            made.Append(CharUnicodeInfo.GetUnicodeCategory(each) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter
                or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.ConnectorPunctuation ? each : '_');
        }
        return made.ToString();
    }
}
