using System.Text;
using System.Text.Json;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>The kinds of script New Item makes in a Unity project.</summary>
public enum UnityScriptKind
{
    MonoBehaviour,
    ScriptableObject,
    Editor,
    EditorWindow,
}

/// <summary>A Unity project's new scripts as Unity's Create menu writes them: from its script templates (a project's own in
/// Assets/ScriptTemplates over the editor's, each file named for its menu place and the script's default name), else from
/// Passenger's in the same form, written from Unity's documentation (a custom Editor and an EditorWindow, which the editor
/// carries none of); their markers filled as Unity fills them, the root namespace an assembly definition or the project's
/// Editor settings gives wrapping the code as Unity wraps it.</summary>
public static class UnityScripts
{
    /// <summary>A template's marker for the script's name.</summary>
    public const string ScriptName = "#SCRIPTNAME#";

    /// <summary>A template's marker of a line whose white space is kept.</summary>
    public const string NoTrim = "#NOTRIM#";

    /// <summary>The line a template opens the root namespace on, and the one it closes it on.</summary>
    public const string NamespaceBegin = "#ROOTNAMESPACEBEGIN#";

    public const string NamespaceEnd = "#ROOTNAMESPACEEND#";

    /// <summary>Passenger's marker for the type a custom Editor inspects: the script's name without Editor or Inspector.</summary>
    public const string Target = "#TARGET#";

    /// <summary>The folder of script templates, in an editor's Resources and a project's Assets.</summary>
    public const string TemplatesFolder = "ScriptTemplates";

    /// <summary>The name of a folder whose scripts Unity compiles for its editor alone, which a player build leaves out.</summary>
    [VerbatimWords("a folder's name")]
    public const string EditorFolder = "Editor";

    /// <summary>Whether a kind's script uses the editor's own code, which only an <see cref="EditorFolder"/> keeps out of a
    /// player build.</summary>
    public static bool ForEditorAlone(UnityScriptKind kind) => kind is UnityScriptKind.Editor or UnityScriptKind.EditorWindow;

    /// <summary>Whether <paramref name="folder"/> is an <see cref="EditorFolder"/> of <paramref name="project"/> or lies in one,
    /// by its path below the project, which need not be there yet.</summary>
    public static bool InEditorFolder(string project, string folder) =>
        PathNames.Relative(folder, project) is { } below && below.Split('/').Contains(EditorFolder, StringComparer.Ordinal);

    /// <summary>Where a script for the editor alone made in <paramref name="folder"/> goes: there where it is an Editor
    /// folder or lies in one, else an Editor folder inside it.</summary>
    public static string EditorFolderIn(string project, string folder) =>
        InEditorFolder(project, folder) ? folder : Path.Combine(folder, EditorFolder);

    /// <summary>The project's Editor settings, naming its root namespace.</summary>
    private const string EditorSettings = "ProjectSettings/EditorSettings.asset";

    private const string RootNamespaceKey = "m_ProjectGenerationRootNamespace:";

    /// <summary>The default name each kind's template file of Unity's ends with, null for a kind Unity carries none of.</summary>
    public static string? DefaultName(UnityScriptKind kind) => kind switch
    {
        UnityScriptKind.MonoBehaviour => "NewMonoBehaviourScript",
        UnityScriptKind.ScriptableObject => "NewScriptableObjectScript",
        _ => null,
    };

    /// <summary>A kind's template for a project: the project's own, else the editor's in <paramref name="resources"/> (null
    /// for none known), else Passenger's. It reads the disk.</summary>
    public static string TemplateOf(UnityScriptKind kind, string project, string? resources)
    {
        if (DefaultName(kind) is { } name)
        {
            foreach (string? folder in (string?[])[Path.Combine(project, UnityProject.Assets, TemplatesFolder), resources is null ? null : Path.Combine(resources, TemplatesFolder)])
            {
                if (folder is not null && Directory.Exists(folder) && Directory.EnumerateFiles(folder, $"*-{name}.cs.txt").Order(StringComparer.Ordinal).FirstOrDefault() is { } file
                    && FileText.Load(file) is { } text)
                {
                    return text.Text;
                }
            }
        }
        return Own(kind);
    }

    /// <summary>Passenger's template of a kind, in Unity's form.</summary>
    public static string Own(UnityScriptKind kind) => kind switch
    {
        UnityScriptKind.MonoBehaviour => MonoBehaviour,
        UnityScriptKind.ScriptableObject => ScriptableObject,
        UnityScriptKind.Editor => Editor,
        _ => EditorWindow,
    };

    /// <summary>A script's text from a template, as Unity writes it: the name in place of its markers, each line kept but the
    /// namespace markers', its trailing white space taken off but where <see cref="NoTrim"/> was; in <paramref name="space"/>
    /// (none where empty) the namespace's lines in place of its markers and each line between that holds more than white space
    /// indented, in "\n" lines.</summary>
    public static string Text(string template, string name, string space)
    {
        string target = name.EndsWith("Inspector", StringComparison.Ordinal) && name.Length > "Inspector".Length ? name[..^"Inspector".Length]
            : name.EndsWith("Editor", StringComparison.Ordinal) && name.Length > "Editor".Length ? name[..^"Editor".Length]
            : "MonoBehaviour";
        StringBuilder written = new();
        bool inside = false;
        string[] lines = template.ReplaceLineEndings("\n").Split('\n');
        for (int at = 0; at < lines.Length; at++)
        {
            string line = lines[at];
            if (line.Trim() == NamespaceBegin)
            {
                if (space.Length > 0)
                {
                    written.Append("namespace ").Append(space).Append("\n{\n");
                    inside = true;
                }
                continue;
            }
            if (line.Trim() == NamespaceEnd)
            {
                if (inside)
                {
                    written.Append("}\n");
                    inside = false;
                }
                continue;
            }
            string filled = line.Replace(ScriptName, name, StringComparison.Ordinal).Replace(Target, target, StringComparison.Ordinal);
            filled = filled.Contains(NoTrim, StringComparison.Ordinal) ? filled.Replace(NoTrim, string.Empty, StringComparison.Ordinal) : filled.TrimEnd();
            written.Append(inside && filled.Trim().Length > 0 ? "    " + filled : filled);
            if (at < lines.Length - 1)
            {
                written.Append('\n');
            }
        }
        return written.ToString();
    }

    /// <summary>The root namespace a new script in <paramref name="folder"/> of <paramref name="project"/> takes: the nearest
    /// assembly definition's above it within the project, else the project's Editor settings'; empty for none. It reads the disk.</summary>
    public static string RootNamespace(string project, string folder)
    {
        foreach (string up in FoldersUp.From(folder).TakeWhile(f => PathNames.IsUnder(f, project)))
        {
            string? definition = Directory.Exists(up) ? Directory.EnumerateFiles(up, "*.asmdef").Order(StringComparer.Ordinal).FirstOrDefault() : null;
            if (definition is not null)
            {
                return DefinitionNamespace(definition);
            }
        }
        string settings = Path.Combine(project, EditorSettings);
        return File.Exists(settings) && FileText.Load(settings) is { } read ? SettingsNamespace(read.Text) : string.Empty;
    }

    /// <summary>The root namespace an Editor settings asset's text names; empty for none.</summary>
    public static string SettingsNamespace(string text)
    {
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith(RootNamespaceKey, StringComparison.Ordinal))
            {
                return trimmed[RootNamespaceKey.Length..].Trim();
            }
        }
        return string.Empty;
    }

    private static string DefinitionNamespace(string file)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(FileText.Load(file)?.Text ?? "{}");
            return read.RootElement.ValueKind == JsonValueKind.Object ? JsonMembers.Text(read.RootElement, "rootNamespace")?.Trim() ?? string.Empty : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private const string MonoBehaviour = """
        using UnityEngine;

            #ROOTNAMESPACEBEGIN#
        public class #SCRIPTNAME# : MonoBehaviour
        {
            // Called once, before the first Update.
            void Start()
            {
                #NOTRIM#
            }

            // Called every frame.
            void Update()
            {
                #NOTRIM#
            }
        }
        #ROOTNAMESPACEEND#

        """;

    private const string ScriptableObject = """
        using UnityEngine;

            #ROOTNAMESPACEBEGIN#
        [CreateAssetMenu(fileName = "#SCRIPTNAME#", menuName = "Scriptable Objects/#SCRIPTNAME#")]
        public class #SCRIPTNAME# : ScriptableObject
        {
            #NOTRIM#
        }
        #ROOTNAMESPACEEND#

        """;

    private const string Editor = """
        using UnityEditor;
        using UnityEditor.UIElements;
        using UnityEngine;
        using UnityEngine.UIElements;

            #ROOTNAMESPACEBEGIN#
        [CustomEditor(typeof(#TARGET#))]
        public class #SCRIPTNAME# : Editor
        {
            public override VisualElement CreateInspectorGUI()
            {
                VisualElement inspector = new VisualElement();
                InspectorElement.FillDefaultInspector(inspector, serializedObject, this);
                return inspector;
            }
        }
        #ROOTNAMESPACEEND#

        """;

    private const string EditorWindow = """
        using UnityEditor;
        using UnityEngine.UIElements;

            #ROOTNAMESPACEBEGIN#
        public class #SCRIPTNAME# : EditorWindow
        {
            [MenuItem("Window/#SCRIPTNAME#")]
            public static void ShowWindow()
            {
                GetWindow<#SCRIPTNAME#>("#SCRIPTNAME#");
            }

            public void CreateGUI()
            {
                rootVisualElement.Add(new Label("#SCRIPTNAME#"));
            }
        }
        #ROOTNAMESPACEEND#

        """;
}
