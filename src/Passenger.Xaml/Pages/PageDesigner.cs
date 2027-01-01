using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>A page's designer file (<c>Orders.aspx.designer.cs</c>): the fields its class reaches its controls by, one for each with an
/// ID that stands in no template, in the page's order. Written as Visual Studio writes it, over the file as it is, in whose
/// own style, so either may write it and only what changed in the page changes in it.</summary>
public static partial class PageDesigner
{
    /// <summary>A control's field: its name, and its type by its full name.</summary>
    public sealed record Field(string Name, string Type)
    {
        /// <summary>Its declaration, its name as the language writes one that is a word of its own (<c>@continue</c>, <c>[Next]</c>).</summary>
        public string Declared(bool basic) => basic ? $"{BasicDeclared}{VisualBasicNames.Written(Name)} As Global.{Type}" : $"protected global::{Type} {CSharpNames.Written(Name)};";

        /// <summary>Where the name a declaration gives its field is on its line, without what the language writes around it; null for a line that
        /// declares none.</summary>
        public static TextRange? NamedOn(string line)
        {
            int start = line.StartsWith(BasicDeclared, StringComparison.Ordinal) ? BasicDeclared.Length : line.StartsWith("protected ", StringComparison.Ordinal) && line.EndsWith(';') ? line.LastIndexOf(' ') + 1 : -1;
            if (start < 0)
            {
                return null;
            }
            start += line[start] is '@' or '[' ? 1 : 0;
            int end = line.AsSpan(start).IndexOfAny(" ;]");
            return end <= 0 ? null : new TextRange(start, end);
        }

        private const string BasicDeclared = "Protected WithEvents ";
    }

    /// <summary>What a designer file holds of its page: its controls' fields, and its Master and PreviousPage as its MasterType and
    /// PreviousPageType directives type them.</summary>
    public sealed record Members(IReadOnlyList<Field> Fields, IReadOnlyList<Field> Properties);

    /// <summary>The directives that type a property of the page, and the property each types.</summary>
    private static readonly (string Directive, string Property)[] Typing = [("MasterType", "Master"), ("PreviousPageType", "PreviousPage")];

    /// <summary>A page's designer file, C#'s or Visual Basic's; null for a page of none, as those of a web site of no project file are.</summary>
    public static string? FileOf(string page) => ((string[])[".cs", ".vb"]).Select(e => page + ".designer" + e).FirstOrDefault(File.Exists);

    /// <summary>A page's designer file as the page has it to be, with the text it was made from; null where that is what it is, or where
    /// not all it holds is known.</summary>
    public static (string From, string Text)? Made(PageFile page, PageControls controls, string path, string root, string designer, Func<string, string?> read)
    {
        if (read(designer) is not { } text || page.Main?["Inherits"]?.Split(',')[0].Trim() is not { Length: > 0 } className || MembersOf(page, controls, ClassOf) is not { } members)
        {
            return null;
        }
        bool basic = designer.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        // Visual Basic's code isn't read as it stands: its own file says which fields it has taken over.
        string? own = basic ? read(path + ".vb") : null;
        IReadOnlyList<ClrType> classes = PageNavigation.ClassOf(page, controls) is { } type ? [.. controls.Types.SelfAndBases(type)] : [];
        return Written(text, className, members, Declared, basic) is { } made && made != text ? (text, made) : null;

        bool Declared(string name) => own is not null && BasicOwn().Matches(own).Any(m => m.Groups["name"].Value.Equals(name, StringComparison.OrdinalIgnoreCase))
            || classes.Skip(basic ? 1 : 0).SelectMany(c => c.Members).Any(m => m.Kind is MemberKind.Field or MemberKind.Property && m.Name == name && (m.Place is not { } place || !PathNames.Same(place.Path, designer)));

        string? ClassOf(string address) => PageConfig.Mapped(address, Path.GetDirectoryName(path)!, root) is { } file && read(file) is { } named ? PageFile.Read(named).Main?["Inherits"] : null;
    }

    /// <summary>The designer file a page of a web application project lacks, as Visual Studio makes it (Convert to Web Application), to be
    /// made where asked for; null for a page that has one or needs none (a web site's), one whose class isn't C#'s or isn't
    /// partial, or whose controls aren't all known.</summary>
    public static (string Path, string Text)? Lacking(PageFile page, PageControls controls, string path, string root, Func<string, string?> read)
    {
        if (FileOf(path) is not null || page.Main?["CodeBehind"] is not { Length: > 0 } || PageNavigation.ClassOf(page, controls) is not { IsFromSource: true } type
            || type.Origin.Place is not { } place || read(place.Path) is not { } code || !IsPartial(code, type.FullName))
        {
            return null;
        }
        string designer = path + ".designer.cs", eol = code.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string made = type.Namespace.Length == 0 ? $"{Head}\n\n\n\npublic partial class {type.Name}\n{{\n}}\n" : $"{Head}\n\nnamespace {type.Namespace}\n{{\n\n\n    public partial class {type.Name}\n    {{\n    }}\n}}\n";
        made = made.Replace("\n", eol, StringComparison.Ordinal);
        return Made(page, controls, path, root, designer, p => PathNames.Same(p, designer) ? made : read(p)) is { } written ? (designer, written.Text) : null;
    }

    /// <summary>What a designer file begins with, a blank at the end of its sixth line as Visual Studio leaves one.</summary>
    private static readonly string Head = """
        //------------------------------------------------------------------------------
        // <auto-generated>
        //     This code was generated by a tool.
        //
        //     Changes to this file may cause incorrect behavior and will be lost if
        //     the code is regenerated.
        // </auto-generated>
        //------------------------------------------------------------------------------
        """.ReplaceLineEndings("\n").Replace("regenerated.", "regenerated. ", StringComparison.Ordinal);

    private static bool IsPartial(string code, string className) => CodeBrackets.Parse(SourceText.From(code), null).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
        .Any(c => FullName(c) == className && c.Modifiers.Any(SyntaxKind.PartialKeyword));

    /// <summary>What a page's designer file holds (<see cref="FieldsOf"/>); null where any of it isn't known.</summary>
    /// <param name="classOf">The class a page of the site names, by its address.</param>
    public static Members? MembersOf(PageFile page, PageControls controls, Func<string, string?> classOf)
    {
        List<Field> properties = [];
        foreach ((string named, string property) in Typing)
        {
            if (page.Directives.FirstOrDefault(d => d.Name.Equals(named, StringComparison.OrdinalIgnoreCase)) is not { } directive)
            {
                continue;
            }
            if ((directive["TypeName"] ?? (directive["VirtualPath"] is { } address ? classOf(address) : null)) is not { Length: > 0 } type)
            {
                return null;
            }
            properties.Add(new Field(property, type.Split(',')[0].Trim()));
        }
        // A tag not ended yet may hide those after it; a '<' with no name after it is a page's text, and hides none.
        return page.Tags.All(t => t.Ended || t.Name.Length == 0) && FieldsOf(page, controls) is { } fields ? new Members(fields, properties) : null;
    }

    private const string ContentType = "System.Web.UI.WebControls.Content";

    /// <summary>The fields a page's controls take; null where the type of one, or of what one stands in, isn't known: what the file has
    /// of it is then its own to keep.</summary>
    public static IReadOnlyList<Field>? FieldsOf(PageFile page, PageControls controls)
    {
        List<Field> fields = [];
        foreach (PageTag tag in page.Tags.Where(t => t.RunsAtServer))
        {
            if (tag.Attributes.FirstOrDefault(a => a.Name.Equals("ID", StringComparison.OrdinalIgnoreCase)) is not { HasCode: false, Value: { } id } || !SyntaxFacts.IsValidIdentifier(id.Trim()))
            {
                continue;
            }
            if (InTemplate(tag, controls) is not { } within)
            {
                return null;
            }
            if (within)
            {
                continue;
            }
            string? type;
            if (tag.Prefix is null)
            {
                type = PageElements.ClassOf(tag);
            }
            else if (controls.Of(tag)?.Type is { } known)
            {
                type = known.FullName.Replace('+', '.');
            }
            else
            {
                return null;
            }
            if (type != ContentType && fields.All(f => !f.Name.Equals(id.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                fields.Add(new Field(id.Trim(), type));
            }
        }
        return fields;
    }

    /// <summary>Whether a tag stands in a template, whose controls are made anew each time it is and are no fields, but for one made
    /// once (<c>[TemplateInstance(TemplateInstance.Single)]</c>, an UpdatePanel's); null where what it stands in isn't known.</summary>
    private static bool? InTemplate(PageTag tag, PageControls controls)
    {
        for (PageTag? at = tag.Parent; at is not null; at = at.Parent)
        {
            if (at.Prefix is not null)
            {
                if (controls.Of(at)?.Type is not { } type || !controls.IsWhole(type))
                {
                    return null;
                }
            }
            else if (PageItems.PropertyOf(controls, at) is { } property && controls.IsTemplate(property) && !IsMadeOnce(property))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a template is made once: a number of metadata's, its name of source's.</summary>
    private static bool IsMadeOnce(ClrMember template) => template.Attributes.FirstOrDefault(a => a.ShortName == "TemplateInstance")?.Arguments.FirstOrDefault() switch
    {
        int instance => instance == 1,
        string said => said.EndsWith(".Single", StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>A designer file with a page's members in place of those it has; the file itself where it has them already, and null where
    /// it isn't one its class is told in, or holds what no designer writes. Fields <paramref name="declared"/> by the class's own
    /// code or its base's are left to them.</summary>
    public static string? Written(string text, string className, Members members, Func<string, bool> declared, bool basic)
    {
        if ((basic ? BasicBody(text, className) : SharpBody(text, className)) is not { } body)
        {
            return null;
        }
        List<Field> wanted = [.. members.Fields.Where(f => !declared(f.Name))];
        if (!body.Stale && body.Fields.SequenceEqual(wanted) && body.Properties.SequenceEqual(members.Properties))
        {
            return text;
        }
        string eol = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string inner = body.Indent + "    ";
        // Older Visual Studios indent their empty lines and end a line with a brace, newer ones neither: as the file's first empty line is.
        int line = text.IndexOf('\n', body.Start) + 1;
        bool old = line > 0 && LineAt(text, line).TrimEnd('\r') is { Length: > 0 } first && string.IsNullOrWhiteSpace(first);
        StringBuilder made = new();
        foreach (Field field in wanted)
        {
            Member([$"{field.Name} control."], ["Auto-generated field.", "To modify move field declaration from designer file to code-behind file."],
                [field.Declared(basic)]);
        }
        foreach (Field property in members.Properties)
        {
            Member([$"{property.Name} property."], ["Auto-generated property."], (basic, old) switch
            {
                (true, _) => [$"Public Shadows ReadOnly Property {property.Name}() As {property.Type}", "    Get", $"        Return CType(MyBase.{property.Name}, {property.Type})", "    End Get", "End Property"],
                (_, true) => [$"public new {property.Type} {property.Name} {{", "    get {", $"        return (({property.Type})(base.{property.Name}));", "    }", "}"],
                _ => [$"public new {property.Type} {property.Name}", "{", "    get", "    {", $"        return (({property.Type})(base.{property.Name}));", "    }", "}"],
            });
        }
        foreach (string kept in body.Others)
        {
            made.Append(old ? inner : string.Empty).Append(eol).Append(inner).Append(kept).Append(eol);
        }
        return text[..body.Start] + eol + made + body.Indent + text[body.End..];

        void Member(IEnumerable<string> summary, IEnumerable<string> remarks, IEnumerable<string> code)
        {
            string mark = basic ? "'''" : "/// ";
            made.Append(old ? inner : string.Empty).Append(eol);
            foreach (string written in ((IEnumerable<string>)["<summary>", .. summary, "</summary>", "<remarks>", .. remarks, "</remarks>"]).Select(w => mark + w).Concat(code))
            {
                made.Append(inner).Append(written).Append(eol);
            }
        }
    }

    /// <summary>A designer file's class: where what it holds begins and ends, its indent, and what that is, <paramref name="Others"/> being
    /// what is no page's.</summary>
    private sealed record Body(int Start, int End, string Indent, IReadOnlyList<Field> Fields, IReadOnlyList<Field> Properties, IReadOnlyList<string> Others)
    {
        /// <summary>Whether a field's comment names another, as a rename leaves it.</summary>
        public bool Stale { get; init; }
    }

    private static Body? SharpBody(string text, string className)
    {
        CompilationUnitSyntax root = (CompilationUnitSyntax)CodeBrackets.Parse(SourceText.From(text), null).GetRoot();
        if (root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c => FullName(c) == className).ToList() is not [{ OpenBraceToken.IsMissing: false, CloseBraceToken.IsMissing: false } type])
        {
            return null;
        }
        IEnumerable<PropertyDeclarationSyntax> typed = type.Members.OfType<PropertyDeclarationSyntax>().Where(p => Typing.Any(t => t.Property == p.Identifier.ValueText));
        return new Body(type.OpenBraceToken.Span.End, type.CloseBraceToken.SpanStart, TextNavigation.IndentBefore(text, type.SpanStart),
            [.. type.Members.OfType<FieldDeclarationSyntax>().SelectMany(f => f.Declaration.Variables.Select(v => new Field(v.Identifier.ValueText, Plain(f.Declaration.Type.ToString()))))],
            [.. typed.Select(p => new Field(p.Identifier.ValueText, p.Type.ToString()))],
            [.. type.Members.Where(m => m is not FieldDeclarationSyntax && !typed.Contains(m)).Select(m => text[m.FullSpan.Start..m.Span.End].Trim())])
        {
            Stale = type.Members.OfType<FieldDeclarationSyntax>().Any(f => Told().Match(f.GetLeadingTrivia().ToFullString()) is { Success: true } told && told.Groups["name"].Value != f.Declaration.Variables[0].Identifier.ValueText),
        };
    }

    /// <summary>Visual Basic's, read line by line: null where a line is none a designer writes.</summary>
    private static Body? BasicBody(string text, string className)
    {
        Match begins = BasicClass().Match(text);
        // Its namespace may be the project's root one, which the file doesn't name.
        if (!begins.Success || begins.NextMatch().Success || !className.Split('.')[^1].Equals(begins.Groups["name"].Value, StringComparison.OrdinalIgnoreCase)
            || BasicEnd().Match(text, begins.Index) is not { Success: true } ends)
        {
            return null;
        }
        List<Field> fields = [], properties = [];
        int start = begins.Groups["name"].Index + begins.Groups["name"].Length;
        bool inProperty = false;
        foreach (string line in text[start..ends.Index].Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '\''))
        {
            if (inProperty)
            {
                inProperty = !line.Equals("End Property", StringComparison.OrdinalIgnoreCase);
            }
            else if (BasicField().Match(line) is { Success: true } field)
            {
                fields.Add(new Field(field.Groups["name"].Value, field.Groups["type"].Value));
            }
            else if (BasicProperty().Match(line) is { Success: true } property && Typing.Any(t => t.Property == property.Groups["name"].Value))
            {
                properties.Add(new Field(property.Groups["name"].Value, property.Groups["type"].Value));
                inProperty = true;
            }
            else
            {
                return null;
            }
        }
        return new Body(start, ends.Groups["end"].Index, begins.Groups["indent"].Value, fields, properties, []);
    }

    [GeneratedRegex("^\\s*///\\s*(?<name>\\w+) control\\.\\s*$", OfBasic)]
    private static partial Regex Told();

    private const RegexOptions OfBasic = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Multiline;

    [GeneratedRegex("^(?<indent>[ \t]*)Partial +(Public +|Friend +)?Class +(?<name>\\w+)", OfBasic)]
    private static partial Regex BasicClass();

    [GeneratedRegex("^[ \t]*(?<end>End +Class)", OfBasic)]
    private static partial Regex BasicEnd();

    [GeneratedRegex("^[ \t]*(Protected|Public|Friend|Private)( +Friend)?( +WithEvents)? +\\[?(?<name>\\w+)\\]? +As ", OfBasic)]
    private static partial Regex BasicOwn();

    [GeneratedRegex("^(Protected|Public|Friend|Private) +WithEvents +\\[?(?<name>\\w+)\\]? +As +(Global\\.)?(?<type>[\\w.]+)$", OfBasic)]
    private static partial Regex BasicField();

    [GeneratedRegex("^Public +Shadows +ReadOnly +Property +(?<name>\\w+)\\(\\) +As +(?<type>[\\w.]+)$", OfBasic)]
    private static partial Regex BasicProperty();

    private static string Plain(string type) => type.StartsWith("global::", StringComparison.Ordinal) ? type["global::".Length..] : type;

    private static string FullName(ClassDeclarationSyntax type) =>
        string.Join('.', type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()).Append(type.Identifier.ValueText));

    private static string LineAt(string text, int start) => text[start..(text.IndexOf('\n', start) is var end and >= 0 ? end : text.Length)];
}
