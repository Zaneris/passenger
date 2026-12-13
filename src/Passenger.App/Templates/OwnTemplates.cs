using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Templates;

/// <summary>An item template of Passenger's own: a file of the name given with this extension, its text made from that
/// name and the folder's namespace (<see cref="Text"/>, given them in that order), and whether it declares a C# type of
/// that name, which a C# name and a namespace are asked for (<see cref="DeclaresType"/>).</summary>
public sealed record OwnTemplate(string Extension, Func<string, string, string> Text, bool DeclaresType)
{
    /// <summary>The name given without the extension, where it was written with it ("notes.txt" for "notes").</summary>
    public string Bare(string name) => name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name[..^Extension.Length] : name;

    /// <summary>The namespace a file of it takes in a folder in place of the folder's C# namespace (a Unity script's root
    /// namespace, empty for none), read from the disk; null to take the folder's.</summary>
    public Func<string, string>? NamespaceIn { get; init; }

    /// <summary>Whether a Unity .meta is made beside the file, an id of its own in it (<see cref="CompanionFiles.UnityMade"/>).</summary>
    public bool MakesMeta { get; init; }

    /// <summary>The folder a file of it chosen for a folder goes in (a Unity script for the editor alone, an Editor folder in
    /// it, <see cref="UnityScripts.EditorFolderIn"/>); null for the folder chosen.</summary>
    public Func<string, string>? FolderIn { get; init; }
}

/// <summary>Passenger's own templates, a source beside dotnet new's: its item templates, which New Item lists and searches
/// as it does dotnet new's and Add's New offers where they fit, one more being one more entry in <see cref="All"/>;
/// and its Godot 4 game, Unity project and WinUI app, which New Project lists beside dotnet new's project templates
/// (<see cref="GodotGame"/>, <see cref="UnityProject"/>, <see cref="WinUIApp"/>), and a Unity project's scripts
/// (<see cref="UnityScriptsIn"/>).</summary>
public static class OwnTemplates
{
    /// <summary>The C# types Class/Interface makes, in the order its popup lists them.</summary>
    public static IReadOnlyList<string> TypeKinds { get; } = ["Class", "Interface", "Record", "Struct", "Enum"];

    /// <summary>Every one, as New Item lists it, with no options: each C# type, then a text file of no language.</summary>
    public static IReadOnlyList<ProjectTemplate> All { get; } = [.. TypeKinds.Select(Type), TextFile()];

    /// <summary>A C# file declaring a type of a kind (<see cref="TypeKinds"/>), in a file-scoped namespace.</summary>
    public static string TypeText(string kind, string name, string space)
    {
        string declaration = kind switch
        {
            "Interface" => $"public interface {name}\n{{\n}}\n",
            "Record" => $"public record {name}();\n",
            "Struct" => $"public struct {name}\n{{\n}}\n",
            "Enum" => $"public enum {name}\n{{\n}}\n",
            _ => $"public class {name}\n{{\n}}\n",
        };
        return $"namespace {space};\n\n{declaration}";
    }

    /// <summary>The scripts New Item makes in the Unity project <paramref name="project"/>, each as Unity's own template for
    /// it writes it (<see cref="UnityScripts"/>), the project's editor's where it is installed, a .meta beside it.</summary>
    public static IReadOnlyList<ProjectTemplate> UnityScriptsIn(string project) =>
        [.. Enum.GetValues<UnityScriptKind>().Select(kind => UnityScript(kind, project))];

    private static ProjectTemplate UnityScript(UnityScriptKind kind, string project)
    {
        string name = kind switch
        {
            UnityScriptKind.MonoBehaviour => "MonoBehaviour",
            UnityScriptKind.ScriptableObject => "ScriptableObject",
            UnityScriptKind.Editor => "Editor",
            _ => "EditorWindow",
        };
        TemplateVariant variant = new($"Passenger.Unity.{name}.CSharp", "C#", 0, TemplateWords.UnityScriptDescription(name), null, [], null, []);
        return new ProjectTemplate(name, [$"unity-{name.ToLowerInvariant()}"], "Passenger", ["Unity", "Code"], $"New{name}", [variant])
        {
            Own = new OwnTemplate(".cs", (script, space) => UnityScripts.Text(UnityScripts.TemplateOf(kind, project,
                UnityEditors.For(project) is { } editor ? UnityEditors.ResourcesOf(editor) : null), script, space), DeclaresType: true)
            {
                NamespaceIn = folder => UnityScripts.RootNamespace(project, folder),
                MakesMeta = true,
                FolderIn = UnityScripts.ForEditorAlone(kind) ? folder => UnityScripts.EditorFolderIn(project, folder) : null,
            },
            Titled = TemplateWords.UnityScriptName(name),
        };
    }

    /// <summary>The language of a Godot game whose scripts are GDScript, which no .NET project builds.</summary>
    public const string GDScript = "GDScript";

    /// <summary>A Godot 4 game New Project makes itself (<see cref="Passenger.Workspace.GodotGames"/>): in C#, its project
    /// targeting the frameworks given, the default first chosen, or in GDScript where the game is no project of a solution's
    /// (<paramref name="scripts"/>).</summary>
    public static ProjectTemplate GodotGame(IReadOnlyList<string> frameworks, string? framework, bool scripts)
    {
        TemplateVariant csharp = new("Godot.Game.CSharp", "C#", 0, TemplateWords.GodotCSharpDescription, null, frameworks, framework, []);
        TemplateVariant gdscript = new("Godot.Game.GDScript", GDScript, 0, TemplateWords.GodotScriptDescription, null, [], null, []);
        return new ProjectTemplate("Godot 4 Game", ["godot"], "Passenger", ["Game", "Godot"], "Game", scripts ? [csharp, gdscript] : [csharp]) { GodotGame = true };
    }

    /// <summary>The option of Passenger's Unity project that names the editor's template it is cloned from (<see cref="UnityProject"/>).</summary>
    public const string UnityTemplate = "template";

    /// <summary>Its value for an empty project, cloned from none.</summary>
    public const string EmptyUnityProject = "empty";

    /// <summary>A Unity 7 project New Project has the person's Unity editor make (<see cref="UnityNewProjects"/>), from one of the
    /// templates the editor carries (<paramref name="carried"/>, its first by default) or empty, with Passenger's package.</summary>
    public static ProjectTemplate UnityProject(IReadOnlyList<UnityProjectTemplate> carried)
    {
        TemplateOption template = new(UnityTemplate, UnityTemplate, "Template", TemplateWords.UnityTemplateDescription, TemplateOptionKind.Choice,
            carried.FirstOrDefault()?.Name ?? EmptyUnityProject,
            [.. carried.Select(t => new TemplateChoice(t.Name, t.DisplayName, t.Description)), new(EmptyUnityProject, "Empty", null) { Worded = TemplateWords.UnityEmptyTemplate }],
            Inverted: false, Required: false, EnabledWhen: null)
        {
            Picked = true,
            Worded = TemplateWords.UnityTemplateLabel,
        };
        TemplateVariant csharp = new("Unity.Project.CSharp", "C#", 0, TemplateWords.UnityProjectDescription, null, [], null, [template]);
        return new ProjectTemplate("Unity 7 Project", ["unity"], "Passenger", ["Game", "Unity"], "UnityProject", [csharp]) { UnityProject = true };
    }

    /// <summary>The option of Passenger's WinUI app that says how it is packaged (<see cref="WinUIApp"/>).</summary>
    public const string Packaging = "packaging";

    /// <summary>Its value for an app run as an MSIX package, registered from its build.</summary>
    public const string Packaged = "MSIX";

    /// <summary>A WinUI app New Project makes itself (<see cref="WinUIApps"/>), as Visual Studio's template lays one out, on
    /// the frameworks given, the default first chosen; packaged as an MSIX by default, as that template is, or unpackaged.
    /// Made on Windows alone, where it runs.</summary>
    public static ProjectTemplate WinUIApp(IReadOnlyList<string> frameworks, string? framework)
    {
        TemplateOption packaging = new(Packaging, Packaging, "Packaging", TemplateWords.WinUIPackagingDescription, TemplateOptionKind.Choice, Packaged,
            [new(Packaged, "Packaged (MSIX)", null) { Worded = TemplateWords.WinUIPackaged }, new("None", "Unpackaged", null) { Worded = TemplateWords.WinUIUnpackaged }],
            Inverted: false, Required: false, EnabledWhen: null)
        {
            Picked = true,
            Worded = TemplateWords.WinUIPackagingLabel,
        };
        TemplateVariant csharp = new("WinUI.App.CSharp", "C#", 0, TemplateWords.WinUIDescription(WinUIApps.WindowsAppSdk), null, frameworks, framework, [packaging])
        {
            OutputType = "WinExe",
        };
        return new ProjectTemplate("WinUI App", ["winui"], "Passenger", ["Desktop", "WinUI"], "App", [csharp]) { OwnProject = true, Systems = ["Windows"] };
    }

    private static ProjectTemplate Type(string kind)
    {
        string lower = kind.ToLowerInvariant();
        TemplateVariant variant = new($"Passenger.{kind}.CSharp", "C#", 0, TemplateWords.TypeDescription(kind), null, [], null, []);
        return new ProjectTemplate(kind, [lower], "Passenger", ["Common", "Code"], kind, [variant])
        {
            Own = new OwnTemplate(".cs", (name, space) => TypeText(kind, name, space), DeclaresType: true),
            Titled = TemplateWords.OwnItemName(kind),
        };
    }

    private static ProjectTemplate TextFile()
    {
        TemplateVariant variant = new($"Passenger.{nameof(TextFile)}", null, 0, TemplateWords.TextFileDescription, null, [], null, []);
        return new ProjectTemplate("Text File", ["text", "txt"], "Passenger", ["Common", "Text"], nameof(TextFile), [variant])
        {
            Own = new OwnTemplate(".txt", (_, _) => string.Empty, DeclaresType: false),
            Titled = TemplateWords.OwnItemName(nameof(TextFile)),
        };
    }
}
