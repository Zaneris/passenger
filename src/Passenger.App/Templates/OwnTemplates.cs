using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Templates;

/// <summary>How a folder's C# is written, as Passenger's own templates write it: the namespace its code takes, whether
/// a namespace is file-scoped (C# 10 and later, unless its .editorconfig asks for braces), and whether the SDK's implicit
/// usings bring a UI's namespaces in (<c>ImplicitUsings</c>).</summary>
public sealed record OwnStyle(string Namespace, bool FileScoped, bool ImplicitUsings)
{
    /// <summary>One indent, as its .editorconfig asks for it, else four spaces.</summary>
    public string Indent { get; init; } = "    ";
}

/// <summary>An item template of Passenger's own: a file of the name given with this extension, its text made from that
/// name and the folder's style (<see cref="Text"/>), the files made beside it (<see cref="Beside"/>: a form's designer
/// file, a window's code-behind), and whether it declares a C# type of that name, which a C# name and a namespace are
/// asked for (<see cref="DeclaresType"/>).</summary>
public sealed record OwnTemplate(string Extension, Func<string, OwnStyle, string> Text, bool DeclaresType)
{
    /// <summary>The files it makes beside its own, each by what follows the name and its text.</summary>
    public IReadOnlyList<(string Extension, Func<string, OwnStyle, string> Text)> Beside { get; init; } = [];

    /// <summary>Where in its text the caret stands as the file opens, for what is typed next; null for its start.</summary>
    public Func<string, int>? Caret { get; init; }

    /// <summary>Where the caret stands in a file of <paramref name="text"/> as it opens (<see cref="Caret"/>); null for its start.</summary>
    public TextPosition? CaretIn(string text) => Caret is { } at ? TextSnapshot.From(text).GetPosition(at(text)) : null;

    /// <summary>Whether only a project of a kind takes it, which lists it first (<see cref="ItemKinds.FirstOf"/>), and no other.</summary>
    public bool OfKind { get; init; }

    /// <summary>Itself with its options as chosen, each value by the option's name; null for one of none.</summary>
    public Func<Func<string, string>, OwnTemplate>? Chosen { get; init; }

    /// <summary>Whether its file's name is a type's, though its text declares none (a Razor component's).</summary>
    public bool NamesType { get; init; }

    /// <summary>The name given without the extension, where it was written with it ("notes.txt" for "notes").</summary>
    public string Bare(string name) => name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name[..^Extension.Length] : name;

    /// <summary>The namespace a file of it takes in a folder in place of the folder's C# namespace (a Unity script's root
    /// namespace, empty for none), read from the disk; null to take the folder's.</summary>
    public Func<string, string>? NamespaceIn { get; init; }

    /// <summary>Whether a Unity .meta is made beside the file, an id of its own in it (<see cref="Companions"/>).</summary>
    public bool MakesMeta { get; init; }

    /// <summary>The folder a file of it chosen for a folder goes in (a Unity script for the editor alone, an Editor folder in
    /// it, <see cref="UnityScripts.EditorFolderIn"/>); null for the folder chosen.</summary>
    public Func<string, string>? FolderIn { get; init; }

    /// <summary>The folder a file of it chosen for a folder goes in (<see cref="FolderIn"/>).</summary>
    public string PlacedIn(string folder) => FolderIn?.Invoke(folder) ?? folder;

    /// <summary>The files it makes of a name in a folder, each with its text: its own first, then those beside it.</summary>
    public IReadOnlyList<(string Path, string Text)> Files(string folder, string name, OwnStyle style)
    {
        OwnStyle own = NamespaceIn is { } of ? style with { Namespace = of(folder) } : style;
        return [(Path.Combine(folder, name + Extension), Text(name, own)), .. Beside.Select(b => (Path.Combine(folder, name + b.Extension), b.Text(name, own)))];
    }

    /// <summary>What its game engine keeps beside a file of it, made with it: a Unity script's .meta
    /// (<see cref="CompanionFiles.UnityMade"/>); none for any other.</summary>
    public IReadOnlyList<(string Path, string Text)> Companions(string file) => MakesMeta ? [(file + ".meta", CompanionFiles.UnityMade(Random.Shared))] : [];
}

/// <summary>Passenger's own templates, a source beside dotnet new's: its item templates, which New Item lists and searches
/// as it does dotnet new's and Add offers where they fit, one more being one more entry in <see cref="All"/>, those
/// of Windows Forms and WPF, which dotnet new has none of, in their projects alone; a Unity project's scripts
/// (<see cref="UnityScriptsIn"/>); and its Godot 4 game, Unity project and WinUI app, which New Project lists beside dotnet
/// new's project templates (<see cref="GodotGame"/>, <see cref="UnityProject"/>, <see cref="WinUIApp"/>).</summary>
public static class OwnTemplates
{
    /// <summary>The C# types Class/Interface makes, in the order its popup lists them.</summary>
    public static IReadOnlyList<string> TypeKinds { get; } = ["Class", "Interface", "Record", "Struct", "Enum"];

    /// <summary>The short names of a Windows Forms project's own items, in the order it lists them first.</summary>
    public static IReadOnlyList<string> WindowsFormsItems { get; } = ["winforms-form", "winforms-usercontrol"];

    /// <summary>The short names of a WPF project's own items, in the order it lists them first.</summary>
    public static IReadOnlyList<string> WpfItems { get; } = ["wpf-window", "wpf-page", "wpf-usercontrol", "wpf-resourcedictionary"];

    /// <summary>The short names of a Unity project's scripts, in the order it lists them first, before its project's kind's own.</summary>
    public static IReadOnlyList<string> UnityItems { get; } = [.. Enum.GetValues<UnityScriptKind>().Select(ShortNameOf)];

    /// <summary>Those Class/Interface makes, a C# type of each kind (<see cref="TypeKinds"/>), each a file of its own alone.</summary>
    public static IReadOnlyList<ProjectTemplate> Types { get; } = [.. TypeKinds.Select(Type)];

    /// <summary>Every one, as New Item lists it, with no options: each C# type, a text file of no language, then the
    /// items of a Windows Forms project and of a WPF one (<see cref="DesktopItems"/>), and a database project's.</summary>
    public static IReadOnlyList<ProjectTemplate> All { get; } = [.. Types, TextFile(), .. DesktopItems(), SqlFile()];

    /// <summary>The short name of a database project's SQL file.</summary>
    public const string SqlFileName = "sqlfile";

    /// <summary>A C# file declaring a type of a kind (<see cref="TypeKinds"/>), in its folder's namespace as its style writes
    /// one, its body an indented empty line to type in (<see cref="TypeCaret"/>), a record's its parameters' brackets.</summary>
    public static string TypeText(string kind, string name, OwnStyle style)
    {
        const string body = "\n{\n    \n}\n";
        string declaration = kind switch
        {
            "Interface" => $"public interface {name}{body}",
            "Record" => $"public record {name}();\n",
            "Struct" => $"public struct {name}{body}",
            "Enum" => $"public enum {name}{body}",
            _ => $"public class {name}{body}",
        };
        return InNamespace(style, [], declaration);
    }

    /// <summary>Where what a new type holds is typed first (<see cref="TypeText"/>): the end of its body's line, the one line
    /// that ends in its indent, or between a record's brackets.</summary>
    private static int TypeCaret(string text) => text.IndexOf("();", StringComparison.Ordinal) is >= 0 and int brackets ? brackets + 1
        : Math.Max(text.IndexOf(" \n", StringComparison.Ordinal), text.IndexOf("\t\n", StringComparison.Ordinal)) + 1;

    /// <summary>C# code, its indents written as four spaces, in a namespace as a style writes it, after its usings:
    /// file-scoped, or the code indented in braces.</summary>
    private static string InNamespace(OwnStyle style, IReadOnlyList<string> usings, string code)
    {
        code = string.Join('\n', code.Split('\n').Select(line =>
        {
            int depth = (line.Length - line.TrimStart(' ').Length) / 4;
            return string.Concat(Enumerable.Repeat(style.Indent, depth)) + line[(depth * 4)..];
        }));
        string head = usings.Count == 0 ? string.Empty : string.Concat(usings.Select(u => $"using {u};\n")) + "\n";
        if (style.FileScoped)
        {
            return $"{head}namespace {style.Namespace};\n\n{code}";
        }
        string indented = string.Concat(code.Split('\n').SkipLast(1).Select(line => line.Length == 0 ? "\n" : $"{style.Indent}{line}\n"));
        return $"{head}namespace {style.Namespace}\n{{\n{indented}}}\n";
    }

    /// <summary>The scripts New Item makes in the Unity project <paramref name="project"/>, each as Unity's own template for
    /// it writes it (<see cref="UnityScripts"/>), the project's editor's where it is installed, a .meta beside it.</summary>
    public static IReadOnlyList<ProjectTemplate> UnityScriptsIn(string project) =>
        [.. Enum.GetValues<UnityScriptKind>().Select(kind => UnityScript(kind, project))];

    /// <summary>A Unity script's kind by the Unity type it derives from.</summary>
    private static string NameOf(UnityScriptKind kind) => kind switch
    {
        UnityScriptKind.MonoBehaviour => "MonoBehaviour",
        UnityScriptKind.ScriptableObject => "ScriptableObject",
        UnityScriptKind.Editor => "Editor",
        _ => "EditorWindow",
    };

    private static string ShortNameOf(UnityScriptKind kind) => $"unity-{NameOf(kind).ToLowerInvariant()}";

    private static ProjectTemplate UnityScript(UnityScriptKind kind, string project)
    {
        string name = NameOf(kind);
        // Read once, as a name typed shows the code again.
        Lazy<string> written = new(() => UnityScripts.TemplateOf(kind, project, UnityEditors.For(project) is { } editor ? UnityEditors.ResourcesOf(editor) : null));
        TemplateVariant variant = new($"Passenger.Unity.{name}.CSharp", "C#", 0, TemplateWords.UnityScriptDescription(name), null, [], null, []);
        return new ProjectTemplate(name, [ShortNameOf(kind)], "Passenger", ["Unity", "Code"], $"New{name}", [variant])
        {
            Own = new OwnTemplate(".cs", (script, style) => UnityScripts.Text(written.Value, script, style.Namespace), DeclaresType: true)
            {
                OfKind = true,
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

    /// <summary>The short name dotnet new's Razor component goes by, which Passenger's own takes too.</summary>
    public const string RazorComponentName = "razorcomponent";

    /// <summary>A Razor component New Item makes: its route, where it is a page, one of the render modes its project allows
    /// (<paramref name="modes"/>, not asked where there is none), and the files beside it that are asked for.</summary>
    public static ProjectTemplate RazorComponent(IReadOnlyList<string> modes)
    {
        List<TemplateOption> options =
        [
            Asked(BlazorChoices.Route, TemplateWords.ComponentRoute, TemplateWords.ComponentRouteNote, TemplateOptionKind.Text, string.Empty, []),
            .. modes.Count == 0 ? [] : new[]
            {
                Asked(BlazorChoices.Mode, TemplateWords.ComponentMode, null, TemplateOptionKind.Choice, BlazorChoices.Inherited,
                    [new(BlazorChoices.Inherited, BlazorChoices.Inherited, null) { Worded = TemplateWords.ComponentModeOwnNone }, .. modes.Select(m => new TemplateChoice(m, m, null))]),
            },
            Beside(BlazorChoices.CodeBehind, TemplateWords.ComponentCodeBehind(Words.Code(".razor.cs"))),
            Beside(BlazorChoices.Styles, TemplateWords.ComponentStyles(Words.Code(".razor.css"))),
            Beside(BlazorChoices.Script, TemplateWords.ComponentScript(Words.Code(".razor.js"))),
        ];
        TemplateVariant variant = new("Razor.Component.CSharp", "C#", 0, TemplateWords.ComponentDescription, null, [], null, options);
        return new ProjectTemplate("Razor Component", [RazorComponentName], "Passenger", ["Web", "ASP.NET"], "Component1", [variant])
        {
            Own = Made(static _ => string.Empty) with { Chosen = Made },
            Titled = TemplateWords.ComponentTitle,
        };

        static TemplateOption Beside(string name, Words worded) => Asked(name, worded, null, TemplateOptionKind.Bool, "false", []);

        static TemplateOption Asked(string name, Words worded, Words? note, TemplateOptionKind kind, string value, IReadOnlyList<TemplateChoice> choices) =>
            new(name, name, name, note, kind, value, choices, Inverted: false, Required: false, EnabledWhen: null) { Picked = true, Worded = worded };

        static OwnTemplate Made(Func<string, string> value) => new(RazorFiles.Component, (name, _) => ComponentText(name, value), DeclaresType: false)
        {
            NamesType = true,
            Beside =
            [
                .. value(BlazorChoices.CodeBehind) == "true" ? new (string, Func<string, OwnStyle, string>)[] { (".razor.cs", (name, style) => InNamespace(style, [], $"public partial class {name}\n{{\n}}\n")) } : [],
                .. value(BlazorChoices.Styles) == "true" ? new (string, Func<string, OwnStyle, string>)[] { (".razor.css", (_, _) => string.Empty) } : [],
                .. value(BlazorChoices.Script) == "true" ? new (string, Func<string, OwnStyle, string>)[] { (".razor.js", (_, _) => string.Empty) } : [],
            ],
        };
    }

    private static string ComponentText(string name, Func<string, string> value)
    {
        string route = value(BlazorChoices.Route).Trim();
        string mode = value(BlazorChoices.Mode);
        string directives = (route.Length == 0 ? string.Empty : $"@page \"/{route.TrimStart('/')}\"\n") + (mode is "" or BlazorChoices.Inherited ? string.Empty : $"@rendermode {mode}\n");
        return (directives.Length == 0 ? string.Empty : directives + "\n") + $"<h3>{name}</h3>\n" + (value(BlazorChoices.CodeBehind) == "true" ? string.Empty : "\n@code {\n\n}\n");
    }

    private static ProjectTemplate Type(string kind)
    {
        string lower = kind.ToLowerInvariant();
        TemplateVariant variant = new($"Passenger.{kind}.CSharp", "C#", 0, TemplateWords.TypeDescription(kind), null, [], null, []);
        return new ProjectTemplate(kind, [lower], "Passenger", ["Common", "Code"], kind, [variant])
        {
            Own = new OwnTemplate(".cs", (name, style) => TypeText(kind, name, style), DeclaresType: true) { Caret = TypeCaret },
            Titled = TemplateWords.OwnItemName(kind),
        };
    }

    /// <summary>A Windows Forms project's form and user control (its code, and its designer's file as the designer writes
    /// one), and a WPF project's window, page and user control (its XAML and code-behind) and resource dictionary.</summary>
    private static IEnumerable<ProjectTemplate> DesktopItems() =>
    [
        Desktop("Form", WindowsFormsItems[0], "WinForms", ".cs", FormCode("Form"), [(".Designer.cs", FormDesign("Form"))]),
        Desktop("FormsUserControl", WindowsFormsItems[1], "WinForms", ".cs", FormCode("UserControl"), [(".Designer.cs", FormDesign("UserControl"))]),
        Desktop("Window", WpfItems[0], "WPF", ".xaml", (name, style) => Xaml("Window", name, style, $"Title=\"{name}\" Height=\"450\" Width=\"800\""), [(".xaml.cs", CodeBehind("Window", "System.Windows"))]),
        Desktop("Page", WpfItems[1], "WPF", ".xaml", (name, style) => Xaml("Page", name, style, $"d:DesignHeight=\"450\" d:DesignWidth=\"800\"\n      Title=\"{name}\""), [(".xaml.cs", CodeBehind("Page", "System.Windows.Controls"))]),
        Desktop("WpfUserControl", WpfItems[2], "WPF", ".xaml", (name, style) => Xaml("UserControl", name, style, "d:DesignHeight=\"450\" d:DesignWidth=\"800\""), [(".xaml.cs", CodeBehind("UserControl", "System.Windows.Controls"))]),
        Desktop("ResourceDictionary", WpfItems[3], "WPF", ".xaml", Dictionary, [], declares: false),
    ];

    /// <summary>A Visual Basic Windows Forms project's form and user control, each its code and its designer's file, in the project's
    /// own root namespace.</summary>
    public static IReadOnlyList<ProjectTemplate> BasicForms { get; } =
    [
        Desktop("Form", WindowsFormsItems[0], "WinForms", VisualBasicNames.Extension, BasicCode, [(".Designer" + VisualBasicNames.Extension, BasicDesign("Form"))], declares: false, language: "VB"),
        Desktop("FormsUserControl", WindowsFormsItems[1], "WinForms", VisualBasicNames.Extension, BasicCode, [(".Designer" + VisualBasicNames.Extension, BasicDesign("UserControl"))], declares: false, language: "VB"),
    ];

    private static ProjectTemplate Desktop(string kind, string shortName, string ui, string extension, Func<string, OwnStyle, string> text,
        IReadOnlyList<(string Extension, Func<string, OwnStyle, string> Text)> beside, bool declares = true, string language = "C#")
    {
        TemplateVariant variant = new($"Passenger.{kind}.{(language == "C#" ? "CSharp" : language)}", language, 0, TemplateWords.DesktopItemDescription(kind), null, [], null, []);
        string name = kind == "ResourceDictionary" ? "Dictionary1" : kind is "FormsUserControl" or "WpfUserControl" ? "UserControl1" : kind + "1";
        return new ProjectTemplate(kind, [shortName], "Passenger", ["Desktop", ui], name, [variant])
        {
            Own = new OwnTemplate(extension, text, declares) { Beside = beside, OfKind = true },
            Titled = TemplateWords.DesktopItemName(kind),
        };
    }

    /// <summary>A form's or user control's own code, whose constructor sets up what its designer file makes.</summary>
    private static Func<string, OwnStyle, string> FormCode(string type) => (name, style) =>
        InNamespace(style, style.ImplicitUsings ? [] : ["System.Windows.Forms"], $"public partial class {name} : {type}\n{{\n    public {name}()\n    {{\n        InitializeComponent();\n    }}\n}}\n");

    /// <summary>A form's or user control's designer file as the Windows Forms designer writes an empty one.</summary>
    private static Func<string, OwnStyle, string> FormDesign(string type) => (name, style) =>
    {
        string region = type == "Form" ? "Windows Form Designer generated code" : "Component Designer generated code";
        string text = type == "Form" ? $"\n        Text = \"{name}\";" : string.Empty;
        string code = $$"""
            partial class {{name}}
            {
                /// <summary>
                ///  Required designer variable.
                /// </summary>
                private System.ComponentModel.IContainer components = null;

                /// <summary>
                ///  Clean up any resources being used.
                /// </summary>
                /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
                protected override void Dispose(bool disposing)
                {
                    if (disposing && (components != null))
                    {
                        components.Dispose();
                    }
                    base.Dispose(disposing);
                }

                #region {{region}}

                /// <summary>
                ///  Required method for Designer support - do not modify
                ///  the contents of this method with the code editor.
                /// </summary>
                private void InitializeComponent()
                {
                    components = new System.ComponentModel.Container();
                    AutoScaleMode = AutoScaleMode.Font;
                    ClientSize = new Size(800, 450);{{text}}
                }

                #endregion
            }

            """;
        return InNamespace(style, style.ImplicitUsings ? [] : ["System.Drawing", "System.Windows.Forms"], code.ReplaceLineEndings("\n"));
    };

    /// <summary>A Visual Basic form's or user control's own code, whose constructor the compiler writes.</summary>
    private static string BasicCode(string name, OwnStyle style) => $"Public Class {BasicName(name)}\n\nEnd Class\n";

    /// <summary>A Visual Basic form's or user control's designer file as the Windows Forms designer writes an empty one.</summary>
    private static Func<string, OwnStyle, string> BasicDesign(string type) => (name, style) => $$"""
        <Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
        Partial Class {{BasicName(name)}}
            Inherits System.Windows.Forms.{{type}}

            '{{(type == "Form" ? type : name)}} overrides dispose to clean up the component list.
            <System.Diagnostics.DebuggerNonUserCode()>
            Protected Overrides Sub Dispose(ByVal disposing As Boolean)
                Try
                    If disposing AndAlso components IsNot Nothing Then
                        components.Dispose()
                    End If
                Finally
                    MyBase.Dispose(disposing)
                End Try
            End Sub

            'Required by the Windows Form Designer
            Private components As System.ComponentModel.IContainer

            'NOTE: The following procedure is required by the Windows Form Designer
            'It can be modified using the Windows Form Designer.
            'Do not modify it using the code editor.
            <System.Diagnostics.DebuggerStepThrough()>
            Private Sub InitializeComponent()
                {{(style.ImplicitUsings ? string.Empty : "Me.")}}components = New System.ComponentModel.Container()
                {{(style.ImplicitUsings ? "AutoScaleMode = AutoScaleMode.Font" : "Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font")}}
                {{(style.ImplicitUsings ? "ClientSize = New Size(800, 450)" : "Me.ClientSize = New System.Drawing.Size(800, 450)")}}{{(type == "Form" ? $"\n        {(style.ImplicitUsings ? string.Empty : "Me.")}Text = \"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : string.Empty)}}
            End Sub

        End Class

        """.ReplaceLineEndings("\n").Replace("    ", style.Indent, StringComparison.Ordinal);

    /// <summary>A file's name as a Visual Basic class's, as dotnet new makes one of a project's name.</summary>
    private static string BasicName(string name)
    {
        string word = new([.. name.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_')]);
        return char.IsDigit(word[0]) ? "_" + word : word;
    }

    /// <summary>A WPF element's XAML: its class in the folder's namespace, the designer's namespaces, its attributes, and a grid to lay out in.</summary>
    private static string Xaml(string element, string name, OwnStyle style, string attributes)
    {
        string pad = new(' ', element.Length + 2);
        return $"<{element} x:Class=\"{style.Namespace}.{name}\"\n"
            + $"{pad}xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\n"
            + $"{pad}xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n"
            + $"{pad}xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"\n"
            + $"{pad}xmlns:d=\"http://schemas.microsoft.com/expression/blend/2008\"\n"
            + $"{pad}xmlns:local=\"clr-namespace:{style.Namespace}\"\n"
            + $"{pad}mc:Ignorable=\"d\"\n"
            + $"{pad}{attributes.Replace("\n      ", "\n" + pad, StringComparison.Ordinal)}>\n"
            + "    <Grid>\n\n    </Grid>\n"
            + $"</{element}>\n";
    }

    /// <summary>A WPF element's code-behind, which loads its XAML, the type it derives from in <paramref name="space"/>,
    /// which WPF's implicit usings leave out.</summary>
    private static Func<string, OwnStyle, string> CodeBehind(string type, string space) => (name, style) =>
        InNamespace(style, [space], $"public partial class {name} : {type}\n{{\n    public {name}()\n    {{\n        InitializeComponent();\n    }}\n}}\n");

    /// <summary>A WPF resource dictionary, its folder's namespace named for the types it may use.</summary>
    private static string Dictionary(string name, OwnStyle style) =>
        "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\n"
        + "                    xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n"
        + $"                    xmlns:local=\"clr-namespace:{style.Namespace}\">\n\n"
        + "</ResourceDictionary>\n";

    private static ProjectTemplate TextFile()
    {
        TemplateVariant variant = new($"Passenger.{nameof(TextFile)}", null, 0, TemplateWords.TextFileDescription, null, [], null, []);
        return new ProjectTemplate("Text File", ["text", "txt"], "Passenger", ["Common", "Text"], nameof(TextFile), [variant])
        {
            Own = new OwnTemplate(".txt", (_, _) => string.Empty, DeclaresType: false),
            Titled = TemplateWords.OwnItemName(nameof(TextFile)),
        };
    }

    private static ProjectTemplate SqlFile()
    {
        TemplateVariant variant = new($"Passenger.{nameof(SqlFile)}", null, 0, TemplateWords.SqlFileDescription, null, [], null, []);
        return new ProjectTemplate("SQL File", [SqlFileName], "Passenger", ["Common", "Text"], nameof(SqlFile), [variant])
        {
            Own = new OwnTemplate(".sql", (_, _) => string.Empty, DeclaresType: false) { OfKind = true },
            Titled = TemplateWords.SqlFileTitle,
        };
    }
}
