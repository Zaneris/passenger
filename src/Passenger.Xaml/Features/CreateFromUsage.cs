using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>Create from usage in XAML: a binding path its data context's type lacks creates the property there (a
/// command for a <c>Command</c>), in the view model's file as its C# is written; and a converter's
/// <c>{StaticResource}</c> nothing defines creates the converter's class, in a file of its own, and its resource. With
/// the MVVM Toolkit in the project (its <c>[ObservableProperty]</c> attribute known), a property is a field it generates
/// one from and a command a <c>[RelayCommand]</c> method, the class made partial; in a class that notifies its changes,
/// a property with a field that raises them through the class's own helper; else an automatic property.</summary>
public static class CreateFromUsage
{
    private const string Unit = "    ";

    /// <summary>The namespaces the SDK uses in every file of a project with ImplicitUsings on, before a build has written
    /// them out.</summary>
    private static readonly HashSet<string> ImplicitUsings = new(SdkUsings.Every, StringComparer.Ordinal);

    /// <summary>The setter the change-notifying bases of the MVVM libraries give their properties, by base.</summary>
    private static readonly Dictionary<string, string> KnownSetters = new(StringComparer.Ordinal)
    {
        ["CommunityToolkit.Mvvm.ComponentModel.ObservableObject"] = "SetProperty",
        ["Prism.Mvvm.BindableBase"] = "SetProperty",
        ["GalaSoft.MvvmLight.ObservableObject"] = "Set",
        ["ReactiveUI.ReactiveObject"] = "this.RaiseAndSetIfChanged",
    };

    /// <summary>The fix that creates a property a binding names on the type that lacks it; null for a type not written in
    /// the project's C#, or a name that cannot be a member's.</summary>
    public static XamlFix? Property(XamlFile file, ClrType owner, string name, XmlAttribute attribute, bool last)
    {
        if (!owner.IsFromSource || owner.Kind is not (ClrTypeKind.Class or ClrTypeKind.Struct) || !SyntaxFacts.IsValidIdentifier(name)
            || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SourceFile(file.Types, owner) is not { } path
            || file.Types.ParsingOf(path) is not { } parsing)
        {
            return null;
        }
        Planned member = Plan(file, owner, name, attribute, last);
        HashSet<string> used = Global(file);
        member = member with { Usings = [.. member.Usings.Where(u => !used.Contains(u))] };
        return new XamlFix(XamlDiagnosticWords.CreatePropertyFix(name), path, text => Edits(text, owner, member, parsing))
        {
            Detail = XamlDiagnosticWords.MadeIn(member.Said, Path.GetFileName(path)),
        };
    }

    /// <summary>The fix that creates a converter a binding's <c>Converter={StaticResource key}</c> names: its class in a
    /// file of its own (the project's Converters folder, else beside the XAML), implementing the dialect's
    /// <c>IValueConverter</c>, and its resource in the file's resources, its namespace declared on the root.</summary>
    public static XamlFix? Converter(XamlFile file, string key)
    {
        string name = Identifier(key);
        if (name.Length == 0)
        {
            return null;
        }
        string folder = Directory.Exists(Path.Combine(file.Project.Folder, "Converters")) ? Path.Combine(file.Project.Folder, "Converters") : Path.GetDirectoryName(file.Path)!;
        string path = Path.Combine(folder, name + ".cs");
        if (File.Exists(path))
        {
            return null;
        }
        string space = NamespaceOf(file, folder);
        bool avalonia = file.Dialect is AvaloniaDialect;
        string uri = file.Dialect.ClrNamespaceUri(space, null);
        string wanted = space.EndsWith(".Converters", StringComparison.Ordinal) || space == "Converters" ? "converters" : "local";
        string made = ConverterText(file, space, name, avalonia);
        return new XamlFix(XamlDiagnosticWords.CreateConverterFix(key), file.Path, text =>
        {
            XmlTree tree = XmlTree.Parse(text);
            List<TextEdit> declared = [];
            string prefix = XamlRefactorings.Prefix(text, tree, uri, wanted, declared);
            string x = XamlRefactorings.Prefix(text, tree, file.Dialect.LanguageUri, "x", declared);
            return XamlRefactorings.AddResource(text, $"<{XamlRefactorings.Qualified(prefix, name)} {x}:Key=\"{key}\" />", declared);
        })
        {
            Detail = Words.Verbatim($"{name}.cs, IValueConverter"),
            Others = [new XamlFileChange(path, null, made)],
        };
    }

    /// <summary>The fix that makes a method of a page's class for an event a control gives it, as Visual Studio writes one; null for a
    /// class whose code isn't read, a name that can't be a method's or an event of a type not known.</summary>
    /// <param name="title">The fix's own, given the file the method goes in.</param>
    public static XamlFix? Handler(TypeSystem types, ClrType owner, string name, ClrMember given, Func<string, Words> title)
    {
        if (!owner.IsFromSource || !SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SourceFile(types, owner) is not { } path
            || types.ParsingOf(path) is not { } parsing || types.Resolve(given.Type)?.Members.FirstOrDefault(m => m.Name == "Invoke") is not { Type.Name: "System.Void" } called)
        {
            return null;
        }
        List<string> usings = [];
        IEnumerable<string> takes = called.Parameters.Select((p, i) => $"{CSharp(types, p, usings, nullable: false)} {(i == 0 ? "sender" : i == 1 ? "e" : "arg" + i.ToString(CultureInfo.InvariantCulture))}");
        string signature = $"protected void {name}({string.Join(", ", takes)})";
        Planned method = new($"{signature}\n{{\n\n}}", Placement.Method, [.. usings.Distinct(StringComparer.Ordinal).Where(u => !types.GlobalUsings.Contains(u))], false, Words.Verbatim(name));
        return new XamlFix(title(Path.GetFileName(path)), path, text => Edits(text, owner, method, parsing)) { Detail = Words.Code(signature) };
    }

    /// <summary>What a new member is written as, where in its type it goes, what it needs (usings, a partial class), and
    /// what the fix's list says of it.</summary>
    private sealed record Planned(string Code, Placement Place, IReadOnlyList<string> Usings, bool Partial, Words Said);

    private enum Placement
    {
        Field,
        Property,
        Method,
    }

    private static Planned Plan(XamlFile file, ClrType owner, string name, XmlAttribute attribute, bool last)
    {
        TypeSystem types = file.Types;
        bool nullable = string.Equals(file.Project.Inputs.PropertyValue(MSBuildNames.Nullable), "enable", StringComparison.OrdinalIgnoreCase);
        XamlProperty? target = last ? TargetOf(file, attribute) : null;
        bool command = target is { } set && (set.Name == "Command" || types.Resolve(file.Dialect.ValueTypeOf(set.ValueType))?.FullName == "System.Windows.Input.ICommand");
        // The toolkit in the project, and the class one of its: an ObservableObject, marked as one, or with members it generates from.
        bool observable = types.IsA(owner, "CommunityToolkit.Mvvm.ComponentModel.ObservableObject") || owner.Has("INotifyPropertyChanged") || owner.Has("ObservableObject");
        bool uses = observable || types.SelfAndBases(owner).SelectMany(t => t.Members).Any(m => m.Has("ObservableProperty") || m.Has("RelayCommand"));
        bool toolkit = observable && types.Find("CommunityToolkit.Mvvm.ComponentModel.ObservablePropertyAttribute") is not null;
        bool relay = uses && types.Find("CommunityToolkit.Mvvm.Input.RelayCommandAttribute") is not null;
        string field = "_" + char.ToLowerInvariant(name[0]) + name[1..];
        if (command && relay && ToolkitNames.MethodFor(string.Empty, name, task: false) is { } method)
        {
            return new Planned($"[RelayCommand]\nprivate void {method}()\n{{\n}}", Placement.Method, ["CommunityToolkit.Mvvm.Input"], true, Words.Verbatim("[RelayCommand]"));
        }
        List<string> usings = [];
        string type = command ? Nullable("ICommand", true, nullable) : target is null ? Nullable("object", true, nullable) : CSharp(types, file.Dialect.ValueTypeOf(target.ValueType), usings, nullable);
        if (command)
        {
            usings.Add("System.Windows.Input");
            return new Planned($"public {type} {name} {{ get; set; }}", Placement.Property, usings, false, XamlDiagnosticWords.CommandProperty);
        }
        if (toolkit)
        {
            usings.Add("CommunityToolkit.Mvvm.ComponentModel");
            // Partial properties where the class has them (toolkit 8.4's, which flags a marked field, and Avalonia's template's).
            List<ClrMember> marked = [.. types.SelfAndBases(owner).SelectMany(t => t.Members).Where(m => m.Has("ObservableProperty"))];
            bool partialProperties = marked.Any(p => p.Kind == MemberKind.Property && !marked.Any(f => f.Kind == MemberKind.Field && f.Place == p.Place));
            return partialProperties
                ? new Planned($"[ObservableProperty]\npublic partial {type} {name} {{ get; set; }}", Placement.Property, usings, true, Words.Verbatim("[ObservableProperty]"))
                : new Planned($"[ObservableProperty]\nprivate {type} {field};", Placement.Field, usings, true, Words.Verbatim("[ObservableProperty]"));
        }
        if (!types.IsA(owner, "System.ComponentModel.INotifyPropertyChanged"))
        {
            return new Planned($"public {type} {name} {{ get; set; }}", Placement.Property, usings, false, XamlDiagnosticWords.PlainProperty);
        }
        // A library's base keeps its helpers protected, which its metadata as read here leaves out: those are known by name.
        IReadOnlyList<ClrType> bases = [.. types.SelfAndBases(owner)];
        IReadOnlyList<ClrMember> members = [.. types.MembersOf(owner).Where(m => m.Kind == MemberKind.Method && !m.IsStatic)];
        string backing = $"private {type} {field};\n\npublic {type} {name}\n{{\n{Unit}get => {field};\n";
        string? setter = bases.Select(b => b.FullName).FirstOrDefault(KnownSetters.ContainsKey) is { } known ? KnownSetters[known]
            : members.FirstOrDefault(m => m.Name is "SetProperty" or "SetField" or "Set" && m.Parameters.Count >= 2)?.Name;
        if (setter is not null)
        {
            if (setter.StartsWith("this.", StringComparison.Ordinal))
            {
                usings.Add("ReactiveUI");
            }
            return new Planned($"{backing}{Unit}set => {setter}(ref {field}, value);\n}}", Placement.Property, usings, false, XamlDiagnosticWords.NotifyingProperty);
        }
        string raise;
        if (members.FirstOrDefault(m => m.Name is "OnPropertyChanged" or "RaisePropertyChanged" or "NotifyPropertyChanged" or "NotifyOfPropertyChange"
            && m.Parameters.Count == 1 && m.Parameters[0].Name == "System.String") is { } notify)
        {
            raise = $"{notify.Name}(nameof({name}));";
        }
        else if (owner.Members.Any(m => m.Kind == MemberKind.Event && m.Name == "PropertyChanged"))
        {
            usings.Add("System.ComponentModel");
            raise = $"PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof({name})));";
        }
        else
        {
            return new Planned($"public {type} {name} {{ get; set; }}", Placement.Property, usings, false, XamlDiagnosticWords.PlainProperty);
        }
        string body = $"{Unit}set\n{Unit}{{\n{Unit}{Unit}if (Equals({field}, value))\n{Unit}{Unit}{{\n{Unit}{Unit}{Unit}return;\n{Unit}{Unit}}}\n"
            + $"{Unit}{Unit}{field} = value;\n{Unit}{Unit}{raise}\n{Unit}}}\n}}";
        return new Planned(backing + body, Placement.Property, usings, false, XamlDiagnosticWords.NotifyingProperty);
    }

    /// <summary>The property a binding's attribute sets: the attribute's own, or a setter's <c>Property</c>'s.</summary>
    private static XamlProperty? TargetOf(XamlFile file, XmlAttribute attribute)
    {
        if (attribute.Name == "Value" && XamlCompletion.IsSetterOrTrigger(attribute.Owner))
        {
            return XamlCompletion.SetterProperty(file, attribute.Owner);
        }
        return file.MeaningOf(attribute) is { Kind: XamlAttributeKind.Property or XamlAttributeKind.Attached, Property: { } property } ? property : null;
    }

    /// <summary>A type as C# writes it: its keyword, else its name with its namespace used, generic arguments and
    /// <c>Nullable&lt;T&gt;</c> as <c>T?</c>, a reference type nullable where the project's nullable context is on.</summary>
    private static string CSharp(TypeSystem types, TypeRef type, List<string> usings, bool nullable)
    {
        if (type.Name == "System.Nullable`1" && type.Arguments.Count == 1)
        {
            return CSharp(types, type.Arguments[0], usings, nullable: false).TrimEnd('?') + "?";
        }
        if (TypeNames.Keyword(type.Name) is { } keyword)
        {
            return Nullable(type.IsArray ? keyword + "[]" : keyword, keyword is "string" or "object" || type.IsArray, nullable);
        }
        if (types.Resolve(type) is not { } resolved || resolved.IsNested || type.IsGenericParameter)
        {
            return Nullable("object", true, nullable);
        }
        if (resolved.Namespace.Length > 0)
        {
            usings.Add(resolved.Namespace);
        }
        string written = resolved.Name;
        if (type.Arguments.Count > 0)
        {
            written += "<" + string.Join(", ", type.Arguments.Select(a => CSharp(types, a, usings, nullable: false))) + ">";
        }
        bool reference = resolved.Kind is ClrTypeKind.Class or ClrTypeKind.Interface or ClrTypeKind.Delegate || type.IsArray;
        return Nullable(type.IsArray ? written + "[]" : written, reference, nullable);
    }

    private static string Nullable(string type, bool reference, bool nullable) => reference && nullable ? type + "?" : type;

    /// <summary>The file a type is written in that a new member goes in: the one named after it, else its first part's,
    /// never what a build or a designer writes.</summary>
    private static string? SourceFile(TypeSystem types, ClrType owner)
    {
        List<string> paths = [.. types.PlacesOf(owner.FullName).Select(p => p.Path)
            .Where(p => !p.Replace('\\', '/').Contains("/obj/", StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".designer.cs", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal)];
        if (paths.Count == 0 && owner.Origin.Place is { } place && !place.Path.EndsWith(".designer.cs", StringComparison.OrdinalIgnoreCase))
        {
            paths.Add(place.Path);
        }
        return paths.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == owner.Name) ?? paths.FirstOrDefault();
    }

    /// <summary>The member put in its type's file as it is now, read as its project compiles it (<paramref name="parsing"/>):
    /// after the type's last field, property or member (a property after the properties, a field after the fields), a
    /// blank line between, indented as the type's members are; the class made partial and the usings added that it needs.</summary>
    private static IReadOnlyList<TextEdit> Edits(string text, ClrType owner, Planned member, CSharpParseOptions parsing)
    {
        SyntaxNode root = CodeBrackets.Parse(Microsoft.CodeAnalysis.Text.SourceText.From(text), parsing).GetRoot();
        TypeDeclarationSyntax? type = root.DescendantNodes().OfType<TypeDeclarationSyntax>().FirstOrDefault(t => FullName(t) == owner.FullName);
        if (type is null || type.OpenBraceToken.IsMissing)
        {
            return [];
        }
        string unit = (Indentation.Detect(text, 4) ?? new IndentOptions()).Unit;
        string typeIndent = TextNavigation.IndentBefore(text, type.SpanStart);
        string inside = type.Members.Count > 0 ? TextNavigation.IndentBefore(text, type.Members[0].SpanStart) : typeIndent + unit;
        string code = Indent(member.Code.Replace(Unit, unit, StringComparison.Ordinal), inside);
        List<TextEdit> edits = [];
        MemberDeclarationSyntax? after = member.Place switch
        {
            Placement.Field => type.Members.OfType<FieldDeclarationSyntax>().LastOrDefault(),
            Placement.Property => (MemberDeclarationSyntax?)type.Members.OfType<PropertyDeclarationSyntax>().LastOrDefault()
                ?? type.Members.OfType<FieldDeclarationSyntax>().LastOrDefault() ?? type.Members.LastOrDefault(),
            _ => type.Members.LastOrDefault(),
        };
        if (after is not null)
        {
            edits.Add(new TextEdit(EndOf(after), 0, "\n\n" + inside + code));
        }
        else if (type.Members.Count > 0)
        {
            // A field goes first, before the first member and what its leading lines say of it.
            edits.Add(new TextEdit(type.Members[0].FullSpan.Start, 0, inside + code + "\n\n"));
        }
        else
        {
            edits.Add(new TextEdit(type.OpenBraceToken.Span.End, type.CloseBraceToken.SpanStart - type.OpenBraceToken.Span.End, "\n" + inside + code + "\n" + typeIndent));
        }
        if (member.Partial && !type.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            edits.Add(new TextEdit(type.Keyword.SpanStart, 0, "partial "));
        }
        if (Usings(root, member.Usings, owner.Namespace) is { } usings)
        {
            edits.Add(usings);
        }
        return edits;
    }

    /// <summary>Where a declaration ends with what its last line says of it: a comment after it there stays its own.</summary>
    private static int EndOf(SyntaxNode declared) =>
        declared.GetTrailingTrivia().LastOrDefault(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia) || t.IsKind(SyntaxKind.MultiLineCommentTrivia)) is { RawKind: not 0 } comment
            ? comment.Span.End : declared.Span.End;

    /// <summary>The full name a declared type has in metadata, as <see cref="ClrType.FullName"/> gives it: its namespaces,
    /// and the types it is nested in each before a <c>+</c>, each name with its arity and without an <c>@</c> that escapes it.</summary>
    private static string FullName(BaseTypeDeclarationSyntax type)
    {
        string name = MetadataName(type);
        for (SyntaxNode? at = type.Parent; at is not null; at = at.Parent)
        {
            if (at is BaseTypeDeclarationSyntax outer)
            {
                name = $"{MetadataName(outer)}+{name}";
            }
            else if (at is BaseNamespaceDeclarationSyntax space)
            {
                name = $"{Dotted(space.Name)}.{name}";
            }
        }
        return name;
    }

    private static string MetadataName(BaseTypeDeclarationSyntax type) =>
        type is TypeDeclarationSyntax { TypeParameterList.Parameters.Count: > 0 and int arity } ? string.Create(CultureInfo.InvariantCulture, $"{type.Identifier.ValueText}`{arity}") : type.Identifier.ValueText;

    /// <summary>A namespace's name as metadata has it, each part without an <c>@</c> that escapes it, a <c>global::</c> left out.</summary>
    private static string Dotted(NameSyntax name)
    {
        Stack<string> parts = new();
        for (; name is QualifiedNameSyntax qualified; name = qualified.Left)
        {
            parts.Push(qualified.Right.Identifier.ValueText);
        }
        parts.Push(name switch
        {
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => name.ToString(),
        });
        return string.Join('.', parts);
    }

    /// <summary>The using directives a file lacks of those a member needs, after its last one (or at its top).</summary>
    private static TextEdit? Usings(SyntaxNode root, IReadOnlyList<string> needed, string own)
    {
        if (root is not CompilationUnitSyntax unit)
        {
            return null;
        }
        HashSet<string> present = [.. unit.Usings.Select(u => u.NamespaceOrType?.ToString() ?? string.Empty)];
        List<string> missing = [.. needed.Distinct(StringComparer.Ordinal).Where(n => !present.Contains(n) && n != own && !own.StartsWith(n + ".", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];
        if (missing.Count == 0)
        {
            return null;
        }
        string lines = string.Concat(missing.Select(n => $"using {n};\n"));
        return unit.Usings.Count > 0
            ? new TextEdit(EndOf(unit.Usings[^1]), 0, "\n" + lines.TrimEnd('\n'))
            : new TextEdit(unit.SpanStart, 0, lines + "\n");
    }

    /// <summary>The namespaces every C# file of the project uses already, which no file it makes needs to write: its global
    /// usings, in its files and the SDK's, and with ImplicitUsings on the SDK's own before a build wrote them out.</summary>
    private static HashSet<string> Global(XamlFile file)
    {
        HashSet<string> used = new(file.Types.GlobalUsings, StringComparer.Ordinal);
        if (string.Equals(file.Project.Inputs.PropertyValue(MSBuildNames.ImplicitUsings), "enable", StringComparison.OrdinalIgnoreCase))
        {
            used.UnionWith(ImplicitUsings);
        }
        return used;
    }

    /// <summary>A member's lines after its first indented as the type's members are.</summary>
    private static string Indent(string code, string inside) =>
        string.Join('\n', code.Split('\n').Select((line, i) => i == 0 || line.Length == 0 ? line : inside + line));

    /// <summary>A key as a class's name: its characters a C# name may hold, starting as one may.</summary>
    private static string Identifier(string key)
    {
        StringBuilder name = new();
        foreach (char c in key)
        {
            if (SyntaxFacts.IsIdentifierPartCharacter(c))
            {
                name.Append(c);
            }
        }
        string made = name.ToString();
        return made.Length > 0 && !SyntaxFacts.IsIdentifierStartCharacter(made[0]) ? "_" + made : made;
    }

    /// <summary>The namespace a new type in a folder goes in: that of the project's types already there, else the
    /// project's root namespace with the folder's path after it.</summary>
    private static string NamespaceOf(XamlFile file, string folder)
    {
        string? there = file.Types.All.Where(t => t.IsFromSource && !t.IsNested && t.Origin.Place is { } place && Path.GetDirectoryName(place.Path) == folder && t.Namespace.Length > 0)
            .GroupBy(t => t.Namespace).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        if (there is not null)
        {
            return there;
        }
        string root = file.Project.Inputs.PropertyValue(MSBuildNames.RootNamespace) is { Length: > 0 } named ? named : file.Project.AssemblyName;
        string relative = Path.GetRelativePath(file.Project.Folder, folder);
        return relative == "." ? root : root + "." + relative.Replace(Path.DirectorySeparatorChar, '.').Replace('/', '.');
    }

    /// <summary>A converter's file: its class implementing the dialect's IValueConverter (a name that is a C# keyword
    /// escaped, as the compiler takes it), each method left to write, the namespace written as the project's other C#
    /// writes it.</summary>
    private static string ConverterText(XamlFile file, string space, string name, bool avalonia)
    {
        bool nullable = string.Equals(file.Project.Inputs.PropertyValue(MSBuildNames.Nullable), "enable", StringComparison.OrdinalIgnoreCase);
        HashSet<string> used = Global(file);
        string q = nullable ? "?" : string.Empty;
        // Avalonia's and MAUI's converters are annotated for nullable values; WPF's are not.
        bool annotated = avalonia || file.Dialect is MauiDialect;
        string ret = annotated ? $"object{q}" : "object";
        string value = annotated ? $"object{q}" : "object";
        bool scoped = FileScoped(file);
        StringBuilder made = new();
        string converters = avalonia ? "Avalonia.Data.Converters" : file.Dialect is MauiDialect ? "Microsoft.Maui.Controls" : "System.Windows.Data";
        foreach (string needed in (string[])["System", "System.Globalization", converters])
        {
            if (!used.Contains(needed))
            {
                made.Append($"using {needed};\n");
            }
        }
        if (made.Length > 0)
        {
            made.Append('\n');
        }
        string indent = scoped ? string.Empty : Unit;
        made.Append(scoped ? $"namespace {space};\n\n" : $"namespace {space}\n{{\n");
        made.Append($"{indent}public class {CSharpNames.Written(name)} : IValueConverter\n{indent}{{\n");
        foreach (string method in (string[])["Convert", "ConvertBack"])
        {
            made.Append($"{indent}{Unit}public {ret} {method}({value} value, Type targetType, {value} parameter, CultureInfo culture)\n")
                .Append($"{indent}{Unit}{{\n{indent}{Unit}{Unit}throw new NotImplementedException();\n{indent}{Unit}}}\n");
            if (method == "Convert")
            {
                made.Append('\n');
            }
        }
        made.Append($"{indent}}}\n");
        if (!scoped)
        {
            made.Append("}\n");
        }
        return made.ToString();
    }

    /// <summary>Whether the project's C# writes file-scoped namespaces: as the code-behind of the file does, else yes.</summary>
    private static bool FileScoped(XamlFile file)
    {
        string? behind = File.Exists(file.Path + ".cs") ? file.Path + ".cs" : file.Types.All.FirstOrDefault(t => t.IsFromSource && t.Origin.Place is not null)?.Origin.Place?.Path;
        try
        {
            if (behind is not null && File.Exists(behind))
            {
                SyntaxList<MemberDeclarationSyntax> members = CodeBrackets.Parse(SourceText.From(File.ReadAllText(behind))).GetCompilationUnitRoot().Members;
                return members.Any(m => m is FileScopedNamespaceDeclarationSyntax) || !members.Any(m => m is NamespaceDeclarationSyntax);
            }
        }
        catch (IOException)
        {
            // Unread, the newer form is written.
        }
        return true;
    }
}
