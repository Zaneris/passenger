using System.CodeDom.Compiler;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.CSharp;
using Microsoft.VisualBasic;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace.CustomTools;

/// <summary>The class a project's code takes its resources from, written of its .resx file as Visual Studio writes it, letter for
/// letter: one property a resource, over .NET's ResourceManager. What a class made before says of itself stays as it stands, and a
/// resource is spoken of in the language it was, so a resource added is all that changes in it. C#'s and Visual Basic's are kept apart:
/// each reads as the file it writes, whose words no line shares.</summary>
public static partial class ResourcesCode
{
    private const int LongestSaid = 512;

    /// <summary>The class's name and namespace, the name its resources have in the program (<paramref name="Resources"/>), whether code
    /// outside the project sees it, and whether it is Visual Basic's My.Resources, a module.</summary>
    public sealed record Shape(string Named, string Space, string Resources, bool IsPublic, bool IsModule = false);

    public static string CSharp(IReadOnlyList<ResourceEntry> resources, Shape shape, string? before)
    {
        using CSharpCodeProvider language = new();
        CodeWriter code = new(language, "//");
        string type = language.CreateEscapedIdentifier(shape.Named), seen = shape.IsPublic ? "public" : "internal";
        const string Manager = "global::System.Resources.ResourceManager", Culture = "global::System.Globalization.CultureInfo";
        const string Hidden = "[global::System.ComponentModel.EditorBrowsableAttribute(global::System.ComponentModel.EditorBrowsableState.Advanced)]";
        code.Header(before);
        code.Line();
        code.Line($"namespace {string.Join('.', shape.Space.Split('.').Select(language.CreateEscapedIdentifier))} {{");
        code.Depth++;
        code.Line("using System;");
        code.Line();
        code.Line();
        Said(code, "/// ", "  A strongly-typed resource class, for looking up localized strings, etc.");
        foreach (string line in About)
        {
            code.Line($"// {line}");
        }
        code.Line($"[global::System.CodeDom.Compiler.GeneratedCodeAttribute({MadeBy(before)})]");
        code.Line("[global::System.Diagnostics.DebuggerNonUserCodeAttribute()]");
        code.Line("[global::System.Runtime.CompilerServices.CompilerGeneratedAttribute()]");
        code.Line($"{seen} class {type} {{");
        code.Depth++;
        code.Line();
        code.Line($"private static {Manager} resourceMan;");
        code.Line();
        code.Line($"private static {Culture} resourceCulture;");
        code.Line();
        code.Line("[global::System.Diagnostics.CodeAnalysis.SuppressMessageAttribute(\"Microsoft.Performance\", \"CA1811:AvoidUncalledPrivateCode\")]");
        code.Line($"internal {type}() {{");
        code.Line("}");
        code.Line();
        Said(code, "/// ", ManagerSaid);
        code.Line(Hidden);
        code.Line($"{seen} static {Manager} ResourceManager {{");
        code.Within("get {", "}", () =>
        {
            code.Line("if (object.ReferenceEquals(resourceMan, null)) {");
            code.Line($"    {Manager} temp = new {Manager}({code.Text(shape.Resources)}, typeof({type}).Assembly);");
            code.Line("    resourceMan = temp;");
            code.Line("}");
            code.Line("return resourceMan;");
        });
        code.Line("}");
        code.Line();
        Said(code, "/// ", CultureSaid);
        code.Line(Hidden);
        code.Line($"{seen} static {Culture} Culture {{");
        code.Within("get {", "}", () => code.Line("return resourceCulture;"));
        code.Within("set {", "}", () => code.Line("resourceCulture = value;"));
        code.Line("}");
        Phrases phrases = Kept(code, resources, language, before, $"class {type} {{");
        foreach ((string name, ResourceEntry resource) in Properties(resources, language))
        {
            string its = code.TypeNamed(resource.Type, global: false), asked = $"{code.Text(resource.Name)}, resourceCulture)";
            code.Line();
            Said(code, "/// ", phrases.Of(resource));
            code.Line($"{seen} static {its} {name} {{");
            code.Within("get {", "}", () =>
            {
                if (resource.Type is ResourceEntry.Text or ResourceEntry.Stream)
                {
                    code.Line($"return ResourceManager.{(resource.Type == ResourceEntry.Text ? "GetString" : "GetStream")}({asked};");
                    return;
                }
                code.Line($"object obj = ResourceManager.GetObject({asked};");
                code.Line($"return (({its})(obj));");
            });
            code.Line("}");
        }
        code.Depth--;
        code.Line("}");
        code.Depth--;
        code.Line("}");
        return code.ToString();
    }

    public static string VisualBasic(IReadOnlyList<ResourceEntry> resources, Shape shape, string? before)
    {
        using VBCodeProvider language = new();
        CodeWriter code = new(language, "'");
        string type = language.CreateEscapedIdentifier(shape.Named), seen = shape.IsPublic ? "Public" : "Friend", shared = shape.IsModule ? string.Empty : "Shared ";
        const string Manager = "Global.System.Resources.ResourceManager", Culture = "Global.System.Globalization.CultureInfo";
        const string Hidden = "Global.System.ComponentModel.EditorBrowsableAttribute(Global.System.ComponentModel.EditorBrowsableState.Advanced)";
        code.Header(before);
        code.Line();
        code.Line("Option Strict On");
        code.Line("Option Explicit On");
        code.Line();
        code.Line("Imports System");
        code.Line();
        if (shape.Space.Length > 0)
        {
            code.Line($"Namespace {string.Join('.', shape.Space.Split('.').Select(language.CreateEscapedIdentifier))}");
            code.Depth++;
            code.Line();
        }
        foreach (string line in About)
        {
            code.Line($"'{line}");
        }
        Said(code, "'''", "  A strongly-typed resource class, for looking up localized strings, etc.");
        code.Attributes([$"Global.System.CodeDom.Compiler.GeneratedCodeAttribute({MadeBy(before)})", "Global.System.Diagnostics.DebuggerNonUserCodeAttribute()",
            "Global.System.Runtime.CompilerServices.CompilerGeneratedAttribute()", .. shape.IsModule ? ["Global.Microsoft.VisualBasic.HideModuleNameAttribute()"] : (string[])[]]);
        code.Line($"{seen} {(shape.IsModule ? "Module" : "Class")} {type}");
        code.Depth++;
        code.Line();
        code.Line($"Private {shared}resourceMan As {Manager}");
        code.Line();
        code.Line($"Private {shared}resourceCulture As {Culture}");
        code.Line();
        if (!shape.IsModule)
        {
            code.Attributes(["Global.System.Diagnostics.CodeAnalysis.SuppressMessageAttribute(\"Microsoft.Performance\", \"CA1811:AvoidUncalledPrivateCode\")"]);
            code.Line("Friend Sub New()");
            code.Line("    MyBase.New");
            code.Line("End Sub");
            code.Line();
        }
        Said(code, "'''", ManagerSaid);
        code.Attributes([Hidden]);
        code.Line($"{seen} {shared}ReadOnly Property ResourceManager() As {Manager}");
        code.Within("Get", "End Get", () =>
        {
            code.Line("If Object.ReferenceEquals(resourceMan, Nothing) Then");
            code.Line($"    Dim temp As {Manager} = New {Manager}({code.Text(shape.Resources)}, GetType({type}).Assembly)");
            code.Line("    resourceMan = temp");
            code.Line("End If");
            code.Line("Return resourceMan");
        });
        code.Line("End Property");
        code.Line();
        Said(code, "'''", CultureSaid);
        code.Attributes([Hidden]);
        code.Line($"{seen} {shared}Property Culture() As {Culture}");
        code.Within("Get", "End Get", () => code.Line("Return resourceCulture"));
        code.Within("Set", "End Set", () => code.Line("resourceCulture = value"));
        code.Line("End Property");
        Phrases phrases = Kept(code, resources, language, before, $"{(shape.IsModule ? "Module" : "Class")} {type}\n");
        foreach ((string name, ResourceEntry resource) in Properties(resources, language))
        {
            string its = code.TypeNamed(resource.Type, global: false), asked = $"{code.Text(resource.Name)}, resourceCulture)";
            code.Line();
            Said(code, "'''", phrases.Of(resource));
            code.Line($"{seen} {shared}ReadOnly Property {name}() As {its}");
            code.Within("Get", "End Get", () =>
            {
                if (resource.Type is ResourceEntry.Text or ResourceEntry.Stream)
                {
                    code.Line($"Return ResourceManager.{(resource.Type == ResourceEntry.Text ? "GetString" : "GetStream")}({asked}");
                    return;
                }
                code.Line($"Dim obj As Object = ResourceManager.GetObject({asked}");
                code.Line($"Return CType(obj,{its})");
            });
            code.Line("End Property");
        }
        code.Depth--;
        code.Line($"End {(shape.IsModule ? "Module" : "Class")}");
        if (shape.Space.Length > 0)
        {
            code.Depth--;
            code.Line("End Namespace");
        }
        return code.ToString();
    }

    private static readonly string[] About =
    [
        "This class was auto-generated by the StronglyTypedResourceBuilder", "class via a tool like ResGen or Visual Studio.",
        "To add or remove a member, edit your .ResX file then rerun ResGen", "with the /str option, or rebuild your VS project.",
    ];

    private const string ManagerSaid = "  Returns the cached ResourceManager instance used by this class.";
    private const string CultureSaid = "  Overrides the current thread's CurrentUICulture property for all\n  resource lookups using this strongly typed resource class.";

    /// <summary>The resources by the names their properties have, in those names' order: a character no name may hold an underscore, and
    /// neither of two that come to one name, nor one of the class's own two properties'.</summary>
    private static IEnumerable<(string Name, ResourceEntry Resource)> Properties(IReadOnlyList<ResourceEntry> resources, CodeDomProvider language) => resources
        .Where(r => r.Name is not ("ResourceManager" or "Culture"))
        .Select(r => (Name: Property(r.Name, language), Resource: r))
        .Where(r => r.Name is not null)
        .GroupBy(r => r.Name!, StringComparer.InvariantCultureIgnoreCase).Where(g => g.Count() == 1).Select(g => g.First())
        .OrderBy(r => r.Name, StringComparer.InvariantCultureIgnoreCase)
        .Select(r => (language.CreateEscapedIdentifier(r.Name!), r.Resource));

    private static string? Property(string name, CodeDomProvider language)
    {
        if (language.IsValidIdentifier(name))
        {
            return name;
        }
        string even = string.Concat(name.Select(c => " \u00A0.,;|~@#%^&*+-/\\<>?[](){}\"'!:`".Contains(c, StringComparison.Ordinal) ? '_' : c));
        return new[] { even, language.CreateValidIdentifier(even), "_" + even }.FirstOrDefault(language.IsValidIdentifier);
    }

    /// <summary>The documentation of a member, each line of it after the language's mark; a text's own lines as they are.</summary>
    private static void Said(CodeWriter code, string mark, string words)
    {
        code.Line($"{mark}<summary>");
        bool first = true;
        foreach (string line in words.ReplaceLineEndings("\n").Split('\n'))
        {
            code.Line((first || words == CultureSaid ? mark : mark.TrimEnd()) + line);
            first = false;
        }
        code.Line($"{mark}</summary>");
    }

    private static string MadeBy(string? before) =>
        $"\"System.Resources.Tools.StronglyTypedResourceBuilder\", \"{(before is not null && ToolVersion().Match(before) is { Success: true } said ? said.Groups[1].Value : "17.0.0.0")}\"";

    [GeneratedRegex("StronglyTypedResourceBuilder\", \"([0-9.]{1,40})\"", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex ToolVersion();

    /// <summary>The words a resource is spoken of in, around its type and its value.</summary>
    private sealed record Phrases((string Before, string After) Text, (string Before, string After) Typed, (string Before, string Between, string After) Valued)
    {
        public static Phrases English { get; } = new(("  Looks up a localized string similar to ", "."), ("  Looks up a localized resource of type ", "."), ("  Looks up a localized resource of type ", " similar to ", "."));

        public string Of(ResourceEntry resource) => resource.Type == ResourceEntry.Text ? Text.Before + Short(resource.Value!) + Text.After
            : resource.Value is { } value ? Valued.Before + SecurityElement.Escape(resource.Type) + Valued.Between + Short(value) + Valued.After
            : Typed.Before + SecurityElement.Escape(resource.Type) + Typed.After;

        public static string Short(string value) => SecurityElement.Escape(value.Length > LongestSaid ? TextCuts.To(value, LongestSaid, string.Empty) + " [rest of string was truncated]\";" : value);
    }

    /// <summary>The class as it was up to its resources put in the place of what is written so far, where it is the same class of the same
    /// resources; and the words its resources were spoken of in, read off one of each kind.</summary>
    private static Phrases Kept(CodeWriter code, IReadOnlyList<ResourceEntry> resources, CodeDomProvider language, string? before, string declared)
    {
        const string Between = "\n        \n";
        if (before is null)
        {
            return Phrases.English;
        }
        string[] members = LineEndings.In(before.TrimStart('\uFEFF'), "\n").Split(Between);
        int first = Array.FindIndex(members, m => m.Contains("ResourceManager.Get", StringComparison.Ordinal));
        string head = string.Join(Between, first < 0 ? members[..^1] : members[..first]);
        if (first > 0 && head.Contains(declared, StringComparison.Ordinal) && Lines(head).SequenceEqual(Lines(code.ToString())))
        {
            code.Begin(head + "\n");
        }
        Phrases phrases = Phrases.English;
        foreach (string member in members.Skip(Math.Max(first, 0)))
        {
            string[] said = [.. member.Split('\n').Select(l => l.TrimStart()).TakeWhile(l => l.StartsWith("///", StringComparison.Ordinal) || l.StartsWith("'''", StringComparison.Ordinal))];
            if (said.Length != 3 || resources.FirstOrDefault(r => member.Contains($"(\"{r.Name}\", resourceCulture)", StringComparison.Ordinal)) is not { } resource)
            {
                continue;
            }
            string line = said[1][(said[1].StartsWith("/// ", StringComparison.Ordinal) ? 4 : 3)..];
            if (resource.Type == ResourceEntry.Text)
            {
                phrases = resource.Value!.Length > 3 && Around(line, SecurityElement.Escape(resource.Value)) is { } text ? phrases with { Text = text } : phrases;
            }
            else if (Around(line, SecurityElement.Escape(resource.Type)) is { } typed)
            {
                phrases = resource.Value is null ? phrases with { Typed = typed }
                    : Around(typed.After, SecurityElement.Escape(resource.Value)) is { } valued ? phrases with { Valued = (typed.Before, valued.Before, valued.After) } : phrases;
            }
        }
        return phrases;

        static (string Before, string After)? Around(string line, string part) => line.IndexOf(part, StringComparison.Ordinal) is >= 0 and int at && line.LastIndexOf(part, StringComparison.Ordinal) == at
            ? (line[..at], line[(at + part.Length)..]) : null;

        // What the compiler reads of it, the tool's version left out.
        static IEnumerable<string> Lines(string text) => text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '\'' && !l.StartsWith("//", StringComparison.Ordinal));
    }
}
