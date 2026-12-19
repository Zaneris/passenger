using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Localization;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

public enum XamlSeverity
{
    Error,
    Warning,

    /// <summary>Nothing wrong with the file, said for what it means to the reader of it.</summary>
    Note,
}

/// <summary>A problem in a XAML file, where it is and in a person's words, and the fixes it offers.</summary>
public sealed record XamlDiagnostic(TextRange Range, XamlSeverity Severity, Words Message)
{
    /// <summary>What puts it right (a theme variant's missing key added), each a quick fix.</summary>
    public IReadOnlyList<XamlFix> Fixes { get; init; } = [];

    /// <summary>For a localized string a language lacks (<see cref="XamlLocalization"/>), the key and the file to give it in,
    /// whose fix asks its value.</summary>
    public ResourceGap? Gap { get; init; }
}

/// <summary>A quick fix: its title in each reader's language, the file it changes, and its edits made from that file's text
/// as it is when the fix is chosen; with what its list says beside its title, and the other files it changes or makes with it.</summary>
public sealed record XamlFix(Words Worded, string Path, Func<string, IReadOnlyList<TextEdit>> Edits)
{
    /// <summary>Its title in English, as an agent names it.</summary>
    public string Title => Worded.English;

    /// <summary>What the list of fixes says beside it; the file it changes when null.</summary>
    public Words? Detail { get; init; }

    /// <summary>The files it changes or makes beyond <see cref="Path"/>, made with it as one command.</summary>
    public IReadOnlyList<XamlFileChange> Others { get; init; } = [];
}

/// <summary>The problems Avalonia's XAML compiler would find, found as the file is typed: markup that is not
/// well-formed, an undeclared prefix, a type, property, event handler, markup extension or directive nothing resolves, a
/// value its property's type does not take (an enum's member, a boolean, a colour), a resource no scope defines, a
/// compiled binding's path its <c>x:DataType</c> does not have or one with no data type to start from, a setter's
/// property its style's target does not have, and a name given twice. A project whose assemblies are not read yet (not
/// restored) is checked for its markup only.</summary>
public static class XamlDiagnostics
{
    private static readonly HashSet<string> KnownDirectives = new(StringComparer.Ordinal)
    {
        "Class", "ClassModifier", "Name", "Key", "DataType", "CompileBindings", "FieldModifier", "Shared", "Arguments", "TypeArguments", "Uid",
        "Subclass", "Code",
    };

    public static IReadOnlyList<XamlDiagnostic> Of(XamlFile file)
    {
        List<XamlDiagnostic> found = [.. file.Tree.Problems.Select(p => new XamlDiagnostic(p.Range, XamlSeverity.Error, p.Message))];
        if (file.Tree.Stopped is { } stopped)
        {
            // What the unread text declares would read as missing, so nothing is said of what was read but its markup.
            found.Add(new XamlDiagnostic(stopped, XamlSeverity.Note, XmlTree.TooDeep));
            return found;
        }
        if (!file.Types.XmlnsDefinitions.Any(d => d.Uri == file.Dialect.PresentationUri))
        {
            return found;
        }
        int shortfalls = StackLeft.Shortfalls;
        int markup = found.Count;
        found.AddRange(ThemeVariants.Of(file));
        Dictionary<string, XmlAttribute> named = new(StringComparer.Ordinal);
        bool islands = file.Tree.Elements.Any(e => e.LocalName == "XData");
        foreach (XmlElement element in file.Tree.Elements)
        {
            if (element.Name.Length == 0 || element.Prefix == "xml")
            {
                continue;
            }
            if (element.Prefix.Length > 0 && file.UriOf(element, element.Prefix) is null)
            {
                found.Add(new XamlDiagnostic(TextRange.FromBounds(element.NameStart, element.NameStart + element.Prefix.Length), XamlSeverity.Error,
                    XamlDiagnosticWords.PrefixNotDeclared(element.Prefix)));
                continue;
            }
            if (element.Prefix.Length > 0 && (file.KindOf(file.UriOf(element, element.Prefix)) == XamlNamespaceKind.Ignorable || file.IsIgnored(element, element.Prefix)))
            {
                continue;
            }
            // XAML's own elements (x:Array, x:Static, x:Code), and the XML an x:XData island holds, are no types of the project's.
            if ((element.LocalName is "Array" or "Static" or "Type" or "Null" or "Reference" or "Code" or "XData" && IsLanguage(file, element))
                || (islands && element.Ancestors().Any(a => a.LocalName == "XData" && IsLanguage(file, a))))
            {
                continue;
            }
            if (element.IsPropertyElement)
            {
                PropertyElement(file, element, found);
            }
            else if (file.TypeOf(element) is null)
            {
                found.Add(new XamlDiagnostic(element.NameRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveSymbol(element.Name)));
                continue;
            }
            foreach (XmlAttribute attribute in element.Attributes)
            {
                Attribute(file, attribute, found);
            }
            if (file.IsBindingElement(element))
            {
                BindingElement(file, element, found);
            }
            if (XamlFile.NameAttribute(element) is { Value.Length: > 0 } name && !InTemplate(element) && !InStyle(element))
            {
                if (named.TryGetValue(name.Value, out XmlAttribute? first))
                {
                    found.Add(new XamlDiagnostic(name.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.NameTaken(name.Value, (Line(file, first.ValueStart) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))));
                }
                else
                {
                    named[name.Value] = name;
                }
            }
        }
        if (StackLeft.Shortfalls != shortfalls)
        {
            // A walk short of stack knew less than it would have, so its markup alone is said, as of a file read in part.
            found.RemoveRange(markup, found.Count - markup);
            found.Add(new XamlDiagnostic(file.Tree.Root?.NameRange ?? new TextRange(0, 0), XamlSeverity.Note, XmlTree.CheckedInPart));
        }
        return found;
    }

    private static bool IsLanguage(XamlFile file, XmlElement element) =>
        element.Prefix.Length > 0 && file.KindOf(file.UriOf(element, element.Prefix)) == XamlNamespaceKind.Language;

    private static int Line(XamlFile file, int offset)
    {
        int line = 0;
        string text = file.Text;
        for (int i = 0; i < offset && i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                line++;
            }
        }
        return line;
    }

    /// <summary>Whether an element is inside a template, whose names are a namescope of their own.</summary>
    private static bool InTemplate(XmlElement element) => XamlNavigation.NameScopeOf(element) is not null;

    /// <summary>Whether an element is a style's setter's value (MAUI's visual states), made again for each element styled.</summary>
    private static bool InStyle(XmlElement element) => element.Ancestors().Any(a => !a.IsPropertyElement && a.LocalName == "Style");

    private static void PropertyElement(XamlFile file, XmlElement element, List<XamlDiagnostic> found)
    {
        (ClrType? owner, XamlProperty? property) = file.PropertyElement(element);
        string local = element.LocalName;
        int dot = local.LastIndexOf('.');
        int ownerEnd = element.NameStart + element.Name.Length - (local.Length - dot);
        if (owner is null)
        {
            found.Add(new XamlDiagnostic(TextRange.FromBounds(element.NameStart, ownerEnd), XamlSeverity.Error, XamlDiagnosticWords.CannotResolveSymbol(element.Name[..(element.Name.Length - (local.Length - dot))])));
        }
        else if (property is null)
        {
            found.Add(new XamlDiagnostic(TextRange.FromBounds(ownerEnd + 1, element.NameEnd), XamlSeverity.Error, XamlDiagnosticWords.CannotResolveProperty(local[(dot + 1)..], owner.Name)));
        }
        else if (element.Children.Count == 0 && file.Text[element.Content.Start..element.Content.End] is var content && content.Trim().Length > 0
            && CompiledBindings.PathAsText(file, element, property, new TextRange(element.Content.Start + content.Length - content.TrimStart().Length, content.Trim().Length)) is { } path)
        {
            found.Add(path);
        }
    }

    private static void Attribute(XamlFile file, XmlAttribute attribute, List<XamlDiagnostic> found)
    {
        if (attribute.Prefix is "xml" || attribute.Name.Length == 0)
        {
            return;
        }
        XmlElement element = attribute.Owner;
        if (attribute.Prefix.Length > 0 && attribute.Prefix != "xmlns" && file.UriOf(element, attribute.Prefix) is null)
        {
            found.Add(new XamlDiagnostic(TextRange.FromBounds(attribute.NameStart, attribute.NameStart + attribute.Prefix.Length), XamlSeverity.Error,
                XamlDiagnosticWords.PrefixNotDeclared(attribute.Prefix)));
            return;
        }
        XamlAttributeMeaning meaning = file.MeaningOf(attribute);
        switch (meaning.Kind)
        {
            case XamlAttributeKind.Ignorable:
                return;
            case XamlAttributeKind.Namespace:
                Namespace(file, attribute, found);
                return;
            case XamlAttributeKind.Directive:
                Directive(file, attribute, found);
                return;
            case XamlAttributeKind.Event when MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd) is { } handler:
                // WinUI's x:Bind to a method, compiled as a handler.
                Extension(file, attribute, handler, found);
                return;
            case XamlAttributeKind.Event:
                Handler(file, attribute, found);
                return;
            case XamlAttributeKind.Unknown:
                if (file.ObjectOf(element) is { } type)
                {
                    int dot = attribute.LocalName.LastIndexOf('.');
                    found.Add(dot > 0 && meaning.Owner is null
                        ? new XamlDiagnostic(TextRange.FromBounds(attribute.NameStart, attribute.NameStart + attribute.Name.Length - (attribute.LocalName.Length - dot)),
                            XamlSeverity.Error, XamlDiagnosticWords.CannotResolveSymbol(attribute.Name[..(attribute.Name.Length - (attribute.LocalName.Length - dot))]))
                        : new XamlDiagnostic(attribute.NameRange, XamlSeverity.Error,
                            XamlDiagnosticWords.CannotResolveProperty(dot > 0 ? attribute.LocalName[(dot + 1)..] : attribute.LocalName, (meaning.Owner ?? type).Name)));
                }
                return;
        }
        if (!attribute.HasValue)
        {
            return;
        }
        if (XamlExpressions.Is(file, attribute))
        {
            return;
        }
        if (MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd) is { } extension)
        {
            Extension(file, attribute, extension, found);
            if (meaning.Property is { } set)
            {
                StaticConverter(file, element, extension, XamlValues.ReadAs(file.Types, file.Dialect.ValueTypeOf(set.ValueType)), found);
            }
            return;
        }
        if (meaning.Property is { } property)
        {
            Value(file, attribute, property, found);
        }
        Asset(file, attribute, found);
        if (attribute.Name == "Property" && XamlCompletion.IsSetterOrTrigger(element) && file.SetterTargetAt(element) is { } target
            && XamlCompletion.SetterProperty(file, element) is null)
        {
            found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveProperty(attribute.Value, target.Name)));
        }
        if (attribute.Name is "TargetName" or "SourceName" && XamlCompletion.IsSetterOrTrigger(element) && attribute.Value.Length > 0
            && file.ElementNamed(element, attribute.Value) is null)
        {
            found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveElement(attribute.Value)));
        }
        if (element.LocalName == "Style" && attribute.Name == "Selector")
        {
            Selector(file, attribute, found);
        }
    }

    /// <summary>An asset a value names that is not there: an avares:// path of this project or one it references, or a
    /// path from its folder or the file's, where an include, an image or an icon is read from (a font's family after
    /// its #).</summary>
    private static void Asset(XamlFile file, XmlAttribute attribute, List<XamlDiagnostic> found)
    {
        if (!file.Dialect.NamesFile(attribute))
        {
            return;
        }
        string value = attribute.Value.Trim();
        bool named = value.StartsWith("avares://", StringComparison.Ordinal) || value.StartsWith("pack://application:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith(WinUIDialect.AppScheme, StringComparison.OrdinalIgnoreCase)
            || (attribute.Name is "Source" or "Icon" && value.Length > 0 && !value.Contains("://", StringComparison.Ordinal));
        if (!named)
        {
            return;
        }
        int hash = value.IndexOf('#');
        string path = hash < 0 ? value : value[..hash];
        if (file.Project.ResolveSource(path, file.Path) is { } local && !File.Exists(local) && !Directory.Exists(local))
        {
            found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Warning, XamlDiagnosticWords.PathNotFound(path)));
        }
    }

    private static void Namespace(XamlFile file, XmlAttribute attribute, List<XamlDiagnostic> found)
    {
        string uri = attribute.Value;
        // A namespace for another platform than the project builds for is passed over, its types not referenced.
        if (file.KindOf(uri) != XamlNamespaceKind.Clr
            || (file.Dialect.TargetPlatformOf(uri) is { } platform && !file.Dialect.BuildsFor(file.Project.Inputs.TargetFramework, platform)))
        {
            return;
        }
        string clr = file.ClrNamespacesOf(uri).FirstOrDefault() ?? string.Empty;
        if (clr.Length > 0 && !file.Types.Namespaces.Contains(clr, StringComparer.Ordinal) && !file.Types.Namespaces.Any(n => n.StartsWith(clr + ".", StringComparison.Ordinal)))
        {
            found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Warning, XamlDiagnosticWords.NamespaceEmpty(clr)));
        }
    }

    private static void Directive(XamlFile file, XmlAttribute attribute, List<XamlDiagnostic> found)
    {
        XmlElement element = attribute.Owner;
        if (!KnownDirectives.Contains(attribute.LocalName) && !file.Dialect.OwnDirectives.Any(d => d.Name == attribute.LocalName))
        {
            found.Add(new XamlDiagnostic(attribute.NameRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveDirective(attribute.Name)));
            return;
        }
        switch (attribute.LocalName)
        {
            case "Class" when element.Parent is not null:
                found.Add(new XamlDiagnostic(attribute.NameRange, XamlSeverity.Error, XamlDiagnosticWords.ClassOnRoot));
                break;
            case "Class" when attribute.Value.Length > 0 && file.Types.Find(attribute.Value) is null:
                found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveClass(attribute.Value)));
                break;
            case "DataType" when attribute.Value.Length > 0 && file.TypeFromValue(element, attribute.Value) is null:
                found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveSymbol(attribute.Value)));
                break;
            case "CompileBindings" or "Shared" when !bool.TryParse(attribute.Value, out _):
                found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.NotTrueOrFalse(attribute.Value)));
                break;
            // WinUI's: whether an element is made as it loads, which an x:Bind may say as the app runs.
            case "Load" when !bool.TryParse(attribute.Value, out _) && MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd) is null:
                found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.NotTrueOrFalse(attribute.Value)));
                break;
            case "Load" when MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd) is { } loaded:
                Extension(file, attribute, loaded, found);
                break;
            // An element made later is found by its name, as WinUI's compiler requires (WMC0907).
            case "Load" when XamlFile.NameAttribute(element) is not { Value.Length: > 0 }:
                found.Add(new XamlDiagnostic(attribute.NameRange, XamlSeverity.Error, XamlDiagnosticWords.LoadNeedsName));
                break;
            case "Phase" when XamlValues.PhaseRefused(attribute.Value) is { } refused:
                found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, NotRead(refused)));
                break;
            case "Phase" when !InDataTemplate(element):
                found.Add(new XamlDiagnostic(attribute.NameRange, XamlSeverity.Warning, XamlDiagnosticWords.PhaseInTemplate));
                break;
            case "DefaultBindMode" when XBind.Modes(file).Count > 0 && !XBind.Modes(file).Contains(attribute.Value.Trim(), StringComparer.Ordinal):
                found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.NotOneOf(attribute.Value, Plural.Either(Words.Names(XBind.Modes(file))))));
                break;
            case "DeferLoadStrategy" when attribute.Value.Trim() != "Lazy":
                found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.NotLazy(attribute.Value)));
                break;
        }
    }

    /// <summary>Whether an element is inside a data template, whose items' elements x:Phase draws in turn.</summary>
    private static bool InDataTemplate(XmlElement element) => element.Ancestors().Any(a => !a.IsPropertyElement && a.LocalName == "DataTemplate");

    /// <summary>An event's handler: a method of the code-behind's class, private ones included.</summary>
    private static void Handler(XamlFile file, XmlAttribute attribute, List<XamlDiagnostic> found)
    {
        if (file.ClassType is not { IsFromSource: true } owner || attribute.Value.Length == 0 || attribute.Value.StartsWith('{'))
        {
            return;
        }
        if (!file.Types.SelfAndBases(owner).Any(t => t.Members.Any(m => m.Kind == MemberKind.Method && m.Name == attribute.Value)))
        {
            found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveMethod(attribute.Value, owner.Name)));
        }
    }

    /// <summary>A value as its property's type reads it: an enum's members (flags joined by commas), a boolean, a number or
    /// another value written as text, a colour, a compiled binding's path; read after a <c>{}</c> escape, as its framework
    /// reads it.</summary>
    private static void Value(XamlFile file, XmlAttribute attribute, XamlProperty property, List<XamlDiagnostic> found)
    {
        TypeRef type = file.Dialect.ValueTypeOf(property.ValueType);
        string value = MarkupExtension.Unescaped(attribute.Value).Trim();
        if (value.Length == 0)
        {
            return;
        }
        if (CompiledBindings.PathAsText(file, attribute.Owner, property, attribute.ValueRange) is { } path)
        {
            found.Add(path);
            return;
        }
        if (type.Name == "System.Boolean")
        {
            if (!bool.TryParse(value, out _))
            {
                found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.NotTrueOrFalse(value)));
            }
            return;
        }
        if (XamlValues.Refused(file.Dialect, XamlValues.ReadAs(file.Types, type), attribute.Value, XamlValues.ConverterOf(property)) is { } refused)
        {
            found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, NotRead(refused)));
            return;
        }
        if (type.Name is "Avalonia.Media.IBrush" or "Avalonia.Media.Brush" or "Avalonia.Media.ISolidColorBrush" or "Avalonia.Media.SolidColorBrush" or "Avalonia.Media.Color"
            or "System.Windows.Media.Brush" or "System.Windows.Media.SolidColorBrush" or "System.Windows.Media.Color")
        {
            // rgb(), hsl() and hsv() are Avalonia's too, left to its own parser, as are WPF's sc# and ContextColor.
            if (KnownColours.Parse(value) is null && !value.Contains('(', StringComparison.Ordinal) && !value.StartsWith("sc#", StringComparison.OrdinalIgnoreCase)
                && !value.StartsWith("ContextColor", StringComparison.OrdinalIgnoreCase))
            {
                found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.NotColour(value)));
            }
            return;
        }
        if (file.Types.Resolve(type) is { Kind: ClrTypeKind.Enum } @enum)
        {
            HashSet<string> members = new(@enum.Members.Where(m => m.Kind == MemberKind.Field && m.IsStatic).Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
            foreach (string part in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (!members.Contains(part) && !int.TryParse(part, System.Globalization.CultureInfo.InvariantCulture, out _))
                {
                    found.Add(new XamlDiagnostic(attribute.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.NotEnumValue(part, @enum.Name)));
                    return;
                }
            }
        }
    }

    private static Words NotRead(XamlRefusal refused) => refused.Kind switch
    {
        _ when refused.Range is { } range => XamlDiagnosticWords.WholeNumberOutOfRange(value: refused.Text,
            least: Words.Code(range.Least.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            most: Words.Code(range.Most.ToString(System.Globalization.CultureInfo.InvariantCulture))),
        XamlTextKind.Number => XamlDiagnosticWords.NotNumber(refused.Text),
        XamlTextKind.WholeNumber => XamlDiagnosticWords.NotWholeNumber(refused.Text),
        XamlTextKind.Phase => XamlDiagnosticWords.NotPhase(refused.Text),
        XamlTextKind.Thickness => XamlDiagnosticWords.NotThickness(refused.Text),
        XamlTextKind.CornerRadius => XamlDiagnosticWords.NotCornerRadius(refused.Text),
        XamlTextKind.CornerRadiusOneOrFour => XamlDiagnosticWords.NotCornerRadiusOneOrFour(refused.Text),
        XamlTextKind.GridLength => XamlDiagnosticWords.NotGridLength(refused.Text),
        XamlTextKind.Point => XamlDiagnosticWords.NotPoint(refused.Text),
        XamlTextKind.RelativePoint => XamlDiagnosticWords.NotRelativePoint(refused.Text),
        XamlTextKind.Size => XamlDiagnosticWords.NotSize(refused.Text),
        XamlTextKind.SizeOrEmpty => XamlDiagnosticWords.NotSizeOrEmpty(refused.Text),
        XamlTextKind.Rect => XamlDiagnosticWords.NotRect(refused.Text),
        XamlTextKind.RectOrEmpty => XamlDiagnosticWords.NotRectOrEmpty(refused.Text),
        XamlTextKind.Matrix => XamlDiagnosticWords.NotMatrix(refused.Text),
        XamlTextKind.MatrixOrIdentity => XamlDiagnosticWords.NotMatrixOrIdentity(refused.Text),
        XamlTextKind.TimeSpan => XamlDiagnosticWords.NotTimeSpan(refused.Text),
        XamlTextKind.Duration => XamlDiagnosticWords.NotDuration(refused.Text),
        _ => XamlDiagnosticWords.NotVector(refused.Text),
    };

    private const string ValueConverter = "Avalonia.Data.Converters.IValueConverter";

    /// <summary>An <c>{x:Static}</c> given where Avalonia takes a converter (a binding's <c>Converter</c>, a multi-binding's)
    /// whose member's type is no such converter, which its compiler can't assign (AVLN3000); a member of type object is
    /// cast as the app runs, so it is left alone.</summary>
    private static void StaticConverter(XamlFile file, XmlElement element, MarkupExtension given, string converter, List<XamlDiagnostic> found)
    {
        if (file.Dialect is not AvaloniaDialect || converter is not (ValueConverter or "Avalonia.Data.Converters.IMultiValueConverter") || given.LocalName != "Static"
            || !IsLanguagePrefix(file, element, given.Prefix) || given.Argument(null) is not { Nested: null, Value.Length: > 0 } member
            || member.Value.LastIndexOf('.') is not (> 0 and var dot) || file.ResolveType(element, member.Value[..dot]) is not { } owner)
        {
            return;
        }
        string name = member.Value[(dot + 1)..];
        if (file.Types.SelfAndBases(owner).SelectMany(t => t.Members).FirstOrDefault(m => m.IsStatic && m.Kind is MemberKind.Field or MemberKind.Property && m.Name == name) is { } held
            && file.Types.Resolve(held.Type) is { } type && type.FullName != "System.Object" && !file.Types.IsA(type, converter))
        {
            found.Add(new XamlDiagnostic(member.ValueRange, XamlSeverity.Error,
                XamlDiagnosticWords.NotConverter(member: member.Value, converter: converter[(converter.LastIndexOf('.') + 1)..], type: type.Name)));
        }
    }

    private static bool IsLanguagePrefix(XamlFile file, XmlElement element, string prefix) =>
        prefix.Length > 0 && file.KindOf(file.UriOf(element, prefix)) == XamlNamespaceKind.Language;

    private static void Extension(XamlFile file, XmlAttribute attribute, MarkupExtension extension, List<XamlDiagnostic> found, string? within = null)
    {
        XmlElement element = attribute.Owner;
        if (extension.Name.Length == 0 || !StackLeft.Enough())
        {
            return;
        }
        // The designer's own (d:DesignInstance) are read at design time only.
        if (extension.Prefix.Length > 0 && (file.KindOf(file.UriOf(element, extension.Prefix)) == XamlNamespaceKind.Ignorable || file.IsIgnored(element, extension.Prefix)))
        {
            return;
        }
        ClrType? type = file.ResolveType(element, extension.Name, extension: true);
        bool language = extension.Prefix.Length > 0 && file.KindOf(file.UriOf(element, extension.Prefix)) == XamlNamespaceKind.Language;
        bool intrinsic = !language && file.Dialect.IntrinsicExtensions.Contains(extension.LocalName) && file.UriOf(element, extension.Prefix) == file.Dialect.PresentationUri;
        if (type is null && !intrinsic && !(language && (extension.LocalName is "Static" or "Type" or "Null" or "True" or "False" or "Reference" or "Array"
            || file.Dialect.LanguageExtensions.Contains(extension.LocalName))))
        {
            found.Add(new XamlDiagnostic(extension.NameRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveExtension(extension.Name)));
            return;
        }
        foreach (MarkupArgument argument in extension.Arguments)
        {
            if (argument.Nested is { } nested)
            {
                Extension(file, attribute, nested, found, argument.Key);
                if (argument.Key == "Converter" && !language && extension.LocalName is "Binding" or "CompiledBinding" or "ReflectionBinding")
                {
                    StaticConverter(file, element, nested, ValueConverter, found);
                }
            }
        }
        switch (extension.LocalName)
        {
            case "StaticResource" or "DynamicResource" or "ThemeResource" when extension.Argument(null) is { Nested: null, Value.Length: > 0 } key:
                Resource(file, key, dynamic: extension.LocalName == "DynamicResource", found, converter: within == "Converter");
                break;
            case "Binding" or "CompiledBinding" when !language:
                Binding(file, attribute, extension, found, nested: within is not null);
                break;
            case WinUIDialect.Bind when XBind.Is(file, element, extension):
                Bind(file, attribute, extension, found);
                break;
            case "Type" when language && extension.Argument(null) is { Nested: null, Value.Length: > 0 } named && file.ResolveType(element, named.Value) is null:
                found.Add(new XamlDiagnostic(named.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveSymbol(named.Value)));
                break;
            case "Static" when language && extension.Argument(null) is { Nested: null, Value.Length: > 0 } member:
                int dot = member.Value.LastIndexOf('.');
                ClrType? owner = dot > 0 ? file.ResolveType(element, member.Value[..dot]) : null;
                if (owner is null)
                {
                    found.Add(new XamlDiagnostic(member.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveSymbol(dot > 0 ? member.Value[..dot] : member.Value)));
                }
                else if (!file.Types.SelfAndBases(owner).Any(t => t.Members.Any(m => m.IsStatic && m.Name == member.Value[(dot + 1)..])))
                {
                    found.Add(new XamlDiagnostic(member.ValueRange, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveMember(member.Value[(dot + 1)..], owner.Name)));
                }
                break;
        }
    }

    /// <summary>A resource key nothing the file reaches defines: an error for a static resource, which Avalonia looks up
    /// once and must find; a warning for a dynamic one, which may come later (a theme the app loads). A binding's
    /// converter nothing defines offers to create its class and resource.</summary>
    private static void Resource(XamlFile file, MarkupArgument key, bool dynamic, List<XamlDiagnostic> found, bool converter = false)
    {
        XamlProject project = file.Project;
        XamlFileSummary own = project.Files.TryGetValue(file.Path, out XamlFileSummary? summary) ? summary : XamlFileSummary.Of(file.Path, file.Tree, project.ResolveSource);
        if (project.Definitions(own, key.Value).Count > 0)
        {
            if (ThemeVariants.Use(file, own, key.ValueRange, key.Value) is { } missing)
            {
                found.Add(missing);
            }
            return;
        }
        if (project.ThemeKeys.Contains(key.Value) || ReferencedKey(project, key.Value))
        {
            return;
        }
        // A library's merged dictionary may define it unread, and a WPF or MAUI library takes its resources from its application.
        if (project.ResourceScopes(own).Any(s => s.ForeignIncludes) || (file.Dialect.ResourcesFromApplication && project.Application is null))
        {
            return;
        }
        found.Add(new XamlDiagnostic(key.ValueRange, dynamic ? XamlSeverity.Warning : XamlSeverity.Error, XamlDiagnosticWords.ResourceNotFound(key.Value))
        {
            Fixes = converter && CreateFromUsage.Converter(file, key.Value) is { } create ? [create] : [],
        });
    }

    /// <summary>Whether any of the project's XAML files defines a key, where a file this one reaches only through code
    /// (a dictionary loaded by the app at run time) does.</summary>
    private static bool ReferencedKey(XamlProject project, string key) =>
        project.Files.Values.Any(f => f.Resources.Any(r => r.Key == key));

    /// <summary>A compiled binding's path, read against the data type it names or the one in scope: each step a property
    /// of the one before, a cast's type the step after it; one starting at a data context the compiler has no type for is
    /// marked (<see cref="CompiledBindings"/>). A path from another source (an element, a relative source but the data
    /// context's, a converter's own) is the compiler's to judge. In a dialect that compiles no binding (WPF's), a path its
    /// data context's known type lacks is warned of: it fails only as the app runs.</summary>
    private static void Binding(XamlFile file, XmlAttribute attribute, MarkupExtension binding, List<XamlDiagnostic> found, bool nested)
    {
        XmlElement element = attribute.Owner;
        bool compiled = file.Dialect.CompilesBindings;
        if (compiled && binding.LocalName == "Binding" && !file.CompilesBindingsAt(element))
        {
            return;
        }
        bool dataContext = compiled && attribute.Name == "DataContext";
        MarkupArgument? path = binding.Argument(null) ?? binding.Argument("Path");
        if (compiled && path is { Nested: null, Value.Length: > 0 })
        {
            AttachedSteps(file, element, path.Value, path.ValueStart, found);
        }
        if (file.DataTypeNamedBy(element, binding, dataContext) is { } named)
        {
            if (path is { Nested: null, Value.Length: > 0 })
            {
                Steps(file, element, named, path.Value, path.ValueStart, compiled, attribute, binding.Argument("Converter") is not null, found);
            }
            return;
        }
        if (XamlFile.NamesSource(binding, dataContext))
        {
            return;
        }
        if (compiled && path?.Nested is null && CompiledBindings.StartsAtDataContext(path?.Value)
            && CompiledBindings.ContextOf(file, attribute, nested) is var context && CompiledBindings.Refused(context.Context, path?.Value))
        {
            found.Add(new XamlDiagnostic(binding.NameRange, XamlSeverity.Error, CompiledBindings.NoDataType)
            {
                Fixes = CompiledBindings.Fixes(file, attribute, binding, path?.Value, context.At),
            });
            return;
        }
        if (path is null || path.Nested is not null || path.Value.Length == 0 || file.DataTypeOf(attribute, stopAtTemplates: true) is not { } type)
        {
            return;
        }
        Steps(file, element, type, path.Value, path.ValueStart, compiled, attribute, binding.Argument("Converter") is not null, found);
    }

    /// <summary>WinUI's <c>{x:Bind}</c>, compiled into the page's class: one where nothing gives it a start (a data template
    /// with no <c>x:DataType</c>, whose fixes give it one as a compiled binding's do, a file with no class) is refused, and its
    /// path is read from where it starts (<see cref="XBind"/>), the step its start lacks marked, with a fix creating it where
    /// it is the path's last.</summary>
    private static void Bind(XamlFile file, XmlAttribute attribute, MarkupExtension bind, List<XamlDiagnostic> found)
    {
        (XBindRoot? root, Words? why) = XBind.RootAt(file, attribute.Owner);
        if (why is not null)
        {
            found.Add(new XamlDiagnostic(bind.NameRange, XamlSeverity.Error, why)
            {
                Fixes = XBind.TemplateAt(attribute.Owner) is { } template
                    ? CompiledBindings.DataTypeFixes(file, template, XBind.PathOf(bind)?.Value, (type, step) => XBind.Names(file, type, step))
                    : [],
            });
            return;
        }
        if (root is null || XBind.PathOf(bind) is not { Nested: null } path)
        {
            return;
        }
        BindingPath read = XBind.Read(file, attribute.Owner, root, path.Value, path.ValueStart);
        if (Unresolved(read, found) is not { } stop)
        {
            return;
        }
        found.Add(new XamlDiagnostic(stop.Range, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveProperty(stop.Name, stop.On.Name))
        {
            Fixes = CreateFromUsage.Property(file, stop.On, stop.Name, attribute, last: read.StopsLast && bind.Argument("Converter") is null) is { } create ? [create] : [],
        });
    }

    /// <summary>A <c>&lt;Binding&gt;</c> element, which compiles as a <c>{Binding}</c> does where bindings compile: one
    /// with no type to start from is marked, else its <c>Path</c>, or its <c>&lt;Binding.Path&gt;</c> text, is read
    /// against the data type it names or the one in scope.</summary>
    private static void BindingElement(XamlFile file, XmlElement binding, List<XamlDiagnostic> found)
    {
        bool dataContext = binding.Parent is { } holder && CompiledBindings.IsDataContextOf(holder);
        XmlAttribute? path = binding.Attribute("Path");
        (string Text, int Start)? written = file.PathOf(binding);
        bool compiles = file.CompilesBindingsAt(binding);
        if (compiles && written is { } attached)
        {
            AttachedSteps(file, binding, attached.Text, attached.Start, found);
        }
        if (file.DataTypeNamedBy(binding, dataContext) is { } named)
        {
            if (written is { } typed)
            {
                Steps(file, binding, named, typed.Text, typed.Start, compiled: true, attribute: null, converted: false, found);
            }
            return;
        }
        if (!compiles || file.NamesSource(binding, dataContext))
        {
            return;
        }
        XmlElement? given = binding.Children.FirstOrDefault(c => c.IsPropertyElement && c.LocalName.EndsWith(".Path", StringComparison.Ordinal));
        if ((path is not null && MarkupExtension.Parse(file.Text, path.ValueStart, path.ValueEnd) is not null) || given is { Children.Count: > 0 })
        {
            return;
        }
        string? value = path?.Value ?? (given is null ? null : XmlEntities.DecodeText(file.Text[given.Content.Start..given.Content.End]));
        if (CompiledBindings.StartsAtDataContext(value) && CompiledBindings.ContextOf(file, binding) is var context && CompiledBindings.Refused(context.Context, value))
        {
            found.Add(new XamlDiagnostic(binding.NameRange, XamlSeverity.Error, CompiledBindings.NoDataType)
            {
                Fixes = CompiledBindings.Fixes(file, binding, value, context.At),
            });
            return;
        }
        if (written is { } read && file.DataTypeOf(binding, stopAtTemplates: true) is { } type)
        {
            Steps(file, binding, type, read.Text, read.Start, compiled: true, attribute: null, converted: false, found);
        }
    }

    /// <summary>Each attached property a compiled binding's path names (<c>(Grid.Row)</c>, after a source too) whose owner
    /// Avalonia's compiler resolves to no type, or to one where neither it nor a base has the public static field that
    /// registers it (<c>RowProperty</c>), as the compiler looks it up as it reads the path.</summary>
    private static void AttachedSteps(XamlFile file, XmlElement scope, string path, int start, List<XamlDiagnostic> found)
    {
        if (file.Dialect is not AvaloniaDialect)
        {
            return;
        }
        for (int i = 0; i < path.Length; i++)
        {
            int end = path[i] switch
            {
                '[' => path.IndexOf(']', i),
                '(' => path.IndexOf(')', i),
                _ => i,
            };
            if (end < 0)
            {
                return;
            }
            string named = path[i] == '(' ? path[(i + 1)..end] : string.Empty;
            int dot = named.IndexOf('.');
            if (dot > 0 && dot == named.LastIndexOf('.') && dot < named.Length - 1 && !named.Any(c => c == '(' || char.IsWhiteSpace(c)))
            {
                string owner = named[..dot];
                string property = named[(dot + 1)..];
                if (file.ResolveType(scope, owner) is not { } type)
                {
                    found.Add(new XamlDiagnostic(new TextRange(start + i + 1, owner.Length), XamlSeverity.Error, XamlDiagnosticWords.CannotResolveSymbol(owner)));
                }
                else if (!file.Types.SelfAndBases(type).Any(t => t.Members.Any(m => m.Kind == MemberKind.Field && m.IsStatic && m.IsPublic && m.Name == property + "Property")))
                {
                    found.Add(new XamlDiagnostic(new TextRange(start + i + 2 + dot, property.Length), XamlSeverity.Error, XamlDiagnosticWords.CannotResolveProperty(property, type.Name)));
                }
            }
            i = end;
        }
    }

    /// <summary>The step of a path read whole but for a member its type lacks; null where it reads whole, or where it stops
    /// at a cast nothing resolves, which is marked.</summary>
    private static PathStep? Unresolved(BindingPath read, List<XamlDiagnostic> found)
    {
        if (read.Stop is { } stop && read.End == PathEnd.UnknownCast)
        {
            found.Add(new XamlDiagnostic(stop.Range, XamlSeverity.Error, XamlDiagnosticWords.CannotResolveSymbol(stop.Name)));
            return null;
        }
        return read.Stop;
    }

    /// <summary>A path read from a type (<see cref="XamlFile.Walk"/>): the step its type lacks, or the cast nothing
    /// resolves, is marked, with a fix creating the step where the binding is an attribute's; a path not read whole
    /// otherwise is left to the compiler. A compiled binding's step is an error where its compiler refuses it, else (MAUI's,
    /// which binds it as the app runs instead) a warning.</summary>
    private static void Steps(XamlFile file, XmlElement scope, ClrType type, string path, int start, bool compiled, XmlAttribute? attribute, bool converted, List<XamlDiagnostic> found)
    {
        BindingPath read = file.Walk(scope, type, path, start);
        if (Unresolved(read, found) is not { } stop)
        {
            return;
        }
        IReadOnlyList<XamlFix> fixes = attribute is not null && CreateFromUsage.Property(file, stop.On, stop.Name, attribute, last: read.StopsLast && !converted) is { } create
            ? [create]
            : [];
        found.Add(compiled
            ? new XamlDiagnostic(stop.Range, file.Dialect.RefusesUnknownPaths ? XamlSeverity.Error : XamlSeverity.Warning, XamlDiagnosticWords.CannotResolveProperty(stop.Name, stop.On.Name))
            {
                Fixes = fixes,
            }
            : new XamlDiagnostic(stop.Range, XamlSeverity.Warning, XamlDiagnosticWords.CannotResolveInDataContext(stop.Name, stop.On.Name)) { Fixes = fixes });
    }

    private static void Selector(XamlFile file, XmlAttribute attribute, List<XamlDiagnostic> found)
    {
        // A selector written with character references (&gt;) is placed as a whole, its pieces' places being the read text's.
        bool exact = attribute.Value == attribute.RawValue;
        IReadOnlyList<SelectorToken> tokens = Selectors.Tokenize(attribute.Value);
        if (tokens.FirstOrDefault(t => t.Kind == SelectorPart.Nesting) is { } nesting && !Nests(attribute.Owner))
        {
            found.Add(new XamlDiagnostic(exact ? new TextRange(attribute.ValueStart + nesting.Start, nesting.End - nesting.Start) : attribute.ValueRange, XamlSeverity.Error,
                XamlDiagnosticWords.NestingWithoutParent));
        }
        foreach (SelectorToken token in tokens)
        {
            if (token.Kind == SelectorPart.Type && token.Text.Length > 0 && file.ResolveType(attribute.Owner, token.Text.Replace('|', ':')) is null)
            {
                found.Add(new XamlDiagnostic(exact ? new TextRange(attribute.ValueStart + token.Start, token.End - token.Start) : attribute.ValueRange, XamlSeverity.Error,
                    XamlDiagnosticWords.CannotResolveSymbol(token.Text)));
            }
        }
    }

    /// <summary>Whether a style's <c>^</c> has a type to nest in, as Avalonia's compiler finds one above it: a style, a control
    /// theme, a template or an element setting <c>x:SetterTargetType</c>.</summary>
    private static bool Nests(XmlElement style) => style.Ancestors().Any(a => !a.IsPropertyElement
        && (a.LocalName is "Style" or "ControlTheme" || a.LocalName.EndsWith("Template", StringComparison.Ordinal) || a.Attributes.Any(x => x.LocalName == "SetterTargetType")));
}
