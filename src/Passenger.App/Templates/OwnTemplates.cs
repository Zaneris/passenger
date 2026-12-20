using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Templates;

/// <summary>How a folder's C# is written, as Passenger's own templates write it: the namespace its code takes, whether
/// a namespace is file-scoped (C# 10 and later, unless its .editorconfig asks for braces), and whether the SDK's implicit
/// usings bring a UI's namespaces in (<c>ImplicitUsings</c>).</summary>
public sealed record OwnStyle(string Namespace, bool FileScoped, bool ImplicitUsings);

/// <summary>An item template of Passenger's own: a file of the name given with this extension, its text made from that
/// name and the folder's style (<see cref="Text"/>), the files made beside it (<see cref="Beside"/>: a form's designer
/// file, a window's code-behind), and whether it declares a C# type of that name, which a C# name and a namespace are
/// asked for (<see cref="DeclaresType"/>).</summary>
public sealed record OwnTemplate(string Extension, Func<string, OwnStyle, string> Text, bool DeclaresType)
{
    /// <summary>The files it makes beside its own, each by what follows the name and its text.</summary>
    public IReadOnlyList<(string Extension, Func<string, OwnStyle, string> Text)> Beside { get; init; } = [];

    /// <summary>Whether only a project of a kind takes it, which lists it first (<see cref="ItemKinds.FirstOf"/>), and no other.</summary>
    public bool OfKind { get; init; }

    /// <summary>The name given without the extension, where it was written with it ("notes.txt" for "notes").</summary>
    public string Bare(string name) => name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name[..^Extension.Length] : name;

    /// <summary>The files it makes of a name in a folder, each with its text: its own first, then those beside it.</summary>
    public IReadOnlyList<(string Path, string Text)> Files(string folder, string name, OwnStyle style) =>
        [(Path.Combine(folder, name + Extension), Text(name, style)), .. Beside.Select(b => (Path.Combine(folder, name + b.Extension), b.Text(name, style)))];
}

/// <summary>Passenger's own templates, a source beside dotnet new's: its item templates, which New Item lists and searches
/// as it does dotnet new's and Add's New offers where they fit, one more being one more entry in <see cref="All"/>, those
/// of Windows Forms and WPF, which dotnet new has none of, in their projects alone; and its Godot 4 game and WinUI app,
/// which New Project lists beside dotnet new's project templates (<see cref="GodotGame"/>, <see cref="WinUIApp"/>).</summary>
public static class OwnTemplates
{
    /// <summary>The C# types Class/Interface makes, in the order its popup lists them.</summary>
    public static IReadOnlyList<string> TypeKinds { get; } = ["Class", "Interface", "Record", "Struct", "Enum"];

    /// <summary>The short names of a Windows Forms project's own items, in the order it lists them first.</summary>
    public static IReadOnlyList<string> WindowsFormsItems { get; } = ["winforms-form", "winforms-usercontrol"];

    /// <summary>The short names of a WPF project's own items, in the order it lists them first.</summary>
    public static IReadOnlyList<string> WpfItems { get; } = ["wpf-window", "wpf-page", "wpf-usercontrol", "wpf-resourcedictionary"];

    /// <summary>Those Class/Interface makes, a C# type of each kind (<see cref="TypeKinds"/>), each a file of its own alone.</summary>
    public static IReadOnlyList<ProjectTemplate> Types { get; } = [.. TypeKinds.Select(Type)];

    /// <summary>Every one, as New Item lists it, with no options: each C# type, a text file of no language, then the
    /// items of a Windows Forms project and of a WPF one (<see cref="DesktopItems"/>).</summary>
    public static IReadOnlyList<ProjectTemplate> All { get; } = [.. Types, TextFile(), .. DesktopItems()];

    /// <summary>A C# file declaring a type of a kind (<see cref="TypeKinds"/>), in its folder's namespace as its style writes one.</summary>
    public static string TypeText(string kind, string name, OwnStyle style)
    {
        string declaration = kind switch
        {
            "Interface" => $"public interface {name}\n{{\n}}\n",
            "Record" => $"public record {name}();\n",
            "Struct" => $"public struct {name}\n{{\n}}\n",
            "Enum" => $"public enum {name}\n{{\n}}\n",
            _ => $"public class {name}\n{{\n}}\n",
        };
        return InNamespace(style, [], declaration);
    }

    /// <summary>C# code in a namespace as a style writes it, after its usings: file-scoped, or the code indented in braces.</summary>
    private static string InNamespace(OwnStyle style, IReadOnlyList<string> usings, string code)
    {
        string head = usings.Count == 0 ? string.Empty : string.Concat(usings.Select(u => $"using {u};\n")) + "\n";
        if (style.FileScoped)
        {
            return $"{head}namespace {style.Namespace};\n\n{code}";
        }
        string indented = string.Concat(code.Split('\n').SkipLast(1).Select(line => line.Length == 0 ? "\n" : $"    {line}\n"));
        return $"{head}namespace {style.Namespace}\n{{\n{indented}}}\n";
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
            [new(Packaged, "Packaged (MSIX)", "Registered from its build as a development package and started by Windows, as a Store app is"),
                new("None", "Unpackaged", "Run as a plain program, the Windows App SDK carried in its output")], Inverted: false, Required: false, EnabledWhen: null)
        {
            Picked = true,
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
            Own = new OwnTemplate(".cs", (name, style) => TypeText(kind, name, style), DeclaresType: true),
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

    private static ProjectTemplate Desktop(string kind, string shortName, string ui, string extension, Func<string, OwnStyle, string> text,
        IReadOnlyList<(string Extension, Func<string, OwnStyle, string> Text)> beside, bool declares = true)
    {
        TemplateVariant variant = new($"Passenger.{kind}.CSharp", "C#", 0, TemplateWords.DesktopItemDescription(kind), null, [], null, []);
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
}
