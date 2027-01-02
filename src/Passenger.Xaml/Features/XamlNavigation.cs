using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>What a XAML name leads to.</summary>
public enum XamlTargetKind
{
    /// <summary>A type: its declaration in the project's C#, or a library's (its source, or decompiled).</summary>
    Type,

    /// <summary>A member: a property, an event, a field, a handler.</summary>
    Member,

    /// <summary>A resource's definition, in this file or another.</summary>
    Resource,

    /// <summary>An element named with <c>x:Name</c>, in this file.</summary>
    Element,

    /// <summary>A file an asset path names.</summary>
    File,

    /// <summary>The control theme a theme library gives a type (Fluent's Button.xaml), or a part of its template.</summary>
    Theme,
}

/// <summary>A place a name leads to: what it is, its name, and where (a source place, a type and member of a library, a
/// resource, a file and range).</summary>
public sealed record XamlTarget(XamlTargetKind Kind, string Name)
{
    public SourcePlace? Place { get; init; }

    public ClrType? Type { get; init; }

    public ClrMember? Member { get; init; }

    public ResourceDefinition? Resource { get; init; }

    public string? Path { get; init; }

    public TextRange? Range { get; init; }

    /// <summary>For a theme's part (<c>PART_ContentPresenter</c>), the name inside the template to find.</summary>
    public string? Part { get; init; }

    /// <summary>For a library's file not kept here yet, which its Source Link gives (<see cref="XamlProject.LibraryFileOf"/>).</summary>
    public LibraryFile? Library { get; init; }
}

/// <summary>The name at a caret: where it is written, what it is, and where it leads; for an element's name
/// (<c>x:Name</c>, the elements a binding names), the attribute that names it, which rename changes.</summary>
public sealed record XamlSymbol(TextRange Range, string Name, IReadOnlyList<XamlTarget> Targets)
{
    /// <summary>The <c>x:Name</c> or <c>Name</c> attribute of the element the name is, for rename and its uses.</summary>
    public XmlAttribute? Named { get; init; }
}

/// <summary>What a name in a XAML file is: a tag's type (and the control theme a theme gives it), a property's
/// declaration, an attached property's, an event's handler, a resource key's definitions, a type in a value, a binding
/// path's property, a markup extension, an element's name, a selector's type or template part, an asset's file.</summary>
public static class XamlNavigation
{
    public static XamlSymbol? At(XamlFile file, int offset)
    {
        if (file.Tree.InComment(offset))
        {
            return null;
        }
        XmlPlace place = file.Tree.PlaceAt(offset);
        XmlElement? element = place.Element;
        if (element is null)
        {
            return null;
        }
        switch (place.Kind)
        {
            case XmlPlaceKind.StartTagName:
                return Tag(file, element, element.NameRange, offset);
            case XmlPlaceKind.EndTagName when element.EndTagNameRange is { } end:
                return Tag(file, element, end, offset);
            case XmlPlaceKind.AttributeName when place.Attribute is { } attribute:
                return AttributeName(file, attribute, offset);
            case XmlPlaceKind.AttributeValue when place.Attribute is { } attribute:
                return Value(file, attribute, offset);
            case XmlPlaceKind.Content when element.IsPropertyElement && element.LocalName.EndsWith(".Path", StringComparison.Ordinal) && element.Parent is { } binding
                && IsBinding(file, binding):
                return BindingElementStep(file, binding, offset);
        }
        return null;
    }

    /// <summary>Whether an element is one of the framework's bindings written as an element (<c>&lt;Binding Path="Name"/&gt;</c>).</summary>
    private static bool IsBinding(XamlFile file, XmlElement element) =>
        !element.IsPropertyElement && element.LocalName is "Binding" or "CompiledBinding" or "ReflectionBinding" && file.UriOf(element, element.Prefix) == file.Dialect.PresentationUri;

    private static XamlSymbol? Tag(XamlFile file, XmlElement element, TextRange range, int offset)
    {
        string name = file.Text[range.Start..range.End];
        if (element.IsPropertyElement)
        {
            int dot = name.LastIndexOf('.');
            (ClrType? owner, XamlProperty? property) = file.PropertyElement(element);
            if (offset > range.Start + dot && property is not null)
            {
                return new XamlSymbol(TextRange.FromBounds(range.Start + dot + 1, range.End), property.Name, [MemberTarget(property)]);
            }
            return owner is null ? null : new XamlSymbol(TextRange.FromBounds(range.Start, range.Start + dot), owner.Name, [TypeTarget(owner)]);
        }
        if (file.TypeOf(element) is not { } type)
        {
            return null;
        }
        List<XamlTarget> targets = [TypeTarget(type)];
        if (!type.IsFromSource && file.Dialect is AvaloniaDialect && file.Types.IsA(type, "Avalonia.Controls.Primitives.TemplatedControl"))
        {
            targets.Add(new XamlTarget(XamlTargetKind.Theme, $"{type.Name}'s control theme") { Type = type });
        }
        int colon = name.IndexOf(':');
        return new XamlSymbol(colon < 0 ? range : TextRange.FromBounds(range.Start + colon + 1, range.End), type.Name, targets);
    }

    private static XamlSymbol? AttributeName(XamlFile file, XmlAttribute attribute, int offset)
    {
        XamlAttributeMeaning meaning = file.MeaningOf(attribute);
        string local = attribute.LocalName;
        int dot = local.LastIndexOf('.');
        int nameStart = attribute.NameStart + attribute.Name.Length - local.Length;
        if (dot > 0 && meaning.Owner is { } owner && offset <= nameStart + dot)
        {
            return new XamlSymbol(TextRange.FromBounds(nameStart, nameStart + dot), owner.Name, [TypeTarget(owner)]);
        }
        TextRange range = TextRange.FromBounds(dot > 0 ? nameStart + dot + 1 : nameStart, attribute.NameEnd);
        return meaning switch
        {
            { Property: { } property } => new XamlSymbol(range, property.Name, [MemberTarget(property)]),
            { Event: { } @event } => new XamlSymbol(range, @event.Name, [MemberTarget(@event)]),
            _ => null,
        };
    }

    private static XamlSymbol? Value(XamlFile file, XmlAttribute attribute, int offset)
    {
        XmlElement element = attribute.Owner;
        if (MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd) is { } root)
        {
            return Extension(file, attribute, root.InnermostAt(offset), offset);
        }
        if (attribute.Name == "Path" && IsBinding(file, element))
        {
            return BindingElementStep(file, element, offset);
        }
        XamlAttributeMeaning meaning = file.MeaningOf(attribute);
        TextRange whole = attribute.ValueRange;
        string value = attribute.Value;
        if (meaning.Kind == XamlAttributeKind.Directive)
        {
            switch (attribute.LocalName)
            {
                case "Class" when file.Types.Find(value) is { } owner:
                    return new XamlSymbol(whole, owner.Name, [TypeTarget(owner)]);
                case "DataType" when file.TypeFromValue(element, value) is { } dataType:
                    return new XamlSymbol(whole, dataType.Name, [TypeTarget(dataType)]);
                case "Name":
                    return Named(file, attribute);
                case "Key" when value.Length > 0:
                    return new XamlSymbol(whole, value, [new XamlTarget(XamlTargetKind.Resource, value) { Path = file.Path, Range = whole }]);
            }
            return null;
        }
        if (attribute.Name == "Name" && !element.IsPropertyElement && XamlFile.NameAttribute(element) == attribute)
        {
            return Named(file, attribute);
        }
        if (meaning.Kind == XamlAttributeKind.Event && file.ClassType is { } code
            && file.Types.SelfAndBases(code).SelectMany(t => t.Members).FirstOrDefault(m => m.Kind == MemberKind.Method && m.Name == value) is { } handler)
        {
            return new XamlSymbol(whole, value, [MemberTarget(handler)]);
        }
        if (attribute.Name == "Property" && XamlCompletion.IsSetterOrTrigger(element) && XamlCompletion.SetterProperty(file, element) is { } set)
        {
            return new XamlSymbol(whole, set.Name, [MemberTarget(set)]);
        }
        if (IsNameReference(file, attribute) && file.ElementNamed(element, value) is { } target && XamlFile.NameAttribute(target) is { } targetName)
        {
            return new XamlSymbol(whole, value, [new XamlTarget(XamlTargetKind.Element, value) { Path = file.Path, Range = targetName.ValueRange }]) { Named = targetName };
        }
        if (element.LocalName == "Style" && attribute.Name == "Selector")
        {
            return Selector(file, attribute, offset);
        }
        if ((attribute.Name is "TargetType" or "DataType" || meaning.Property?.ValueType.Name == "System.Type") && file.TypeFromValue(element, value) is { } named)
        {
            return new XamlSymbol(whole, named.Name, [TypeTarget(named)]);
        }
        if (attribute.Name is "Source" or "Icon" && SourceTarget(file, value) is { } source)
        {
            return new XamlSymbol(whole, source.Name, [source]);
        }
        if (meaning.Property is { } property && file.Types.Resolve(file.Dialect.ValueTypeOf(property.ValueType)) is { Kind: ClrTypeKind.Enum } @enum
            && ListedAt(file.Text, whole, offset) is var listed
            && @enum.Members.FirstOrDefault(m => m.Kind == MemberKind.Field && file.Text.AsSpan(listed.Start, listed.Length).Equals(m.Name, StringComparison.OrdinalIgnoreCase)) is { } member)
        {
            return new XamlSymbol(listed, member.Name, [MemberTarget(member)]);
        }
        return null;
    }

    /// <summary>The file an include's or asset's <c>Source</c> names: one on disk (the project's, a referenced project's, a
    /// library's file kept already), else a library's file to be had through its Source Link (<see cref="XamlProject.LibraryFileOf"/>).</summary>
    private static XamlTarget? SourceTarget(XamlFile file, string value)
    {
        if (file.Project.ResolveSource(value, file.Path) is { } path && File.Exists(path))
        {
            return new XamlTarget(XamlTargetKind.File, Path.GetFileName(path)) { Path = path };
        }
        return file.Project.LibraryFileOf(value, file.Path) is { } library
            ? new XamlTarget(XamlTargetKind.File, library.Path[(library.Path.LastIndexOf('/') + 1)..]) { Library = library }
            : null;
    }

    /// <summary>The one of a value's comma-separated parts an offset is in, as flags list an enum's members, its spaces left out.</summary>
    private static TextRange ListedAt(string text, TextRange value, int offset)
    {
        int start = offset;
        while (start > value.Start && text[start - 1] != ',')
        {
            start--;
        }
        int end = offset;
        while (end < value.End && text[end] != ',')
        {
            end++;
        }
        ReadOnlySpan<char> part = text.AsSpan(start, end - start);
        return new TextRange(start + (part.Length - part.TrimStart().Length), part.Trim().Length);
    }

    /// <summary>An element's name, which leads to itself and is what rename and its uses work from.</summary>
    private static XamlSymbol Named(XamlFile file, XmlAttribute attribute) =>
        new(attribute.ValueRange, attribute.Value, [new XamlTarget(XamlTargetKind.Element, attribute.Value) { Path = file.Path, Range = attribute.ValueRange }])
        {
            Named = attribute,
        };

    private static XamlSymbol? Extension(XamlFile file, XmlAttribute attribute, MarkupExtension extension, int offset)
    {
        XmlElement element = attribute.Owner;
        if (offset >= extension.NameStart && offset <= extension.NameEnd)
        {
            return file.ResolveType(element, extension.Name, extension: true) is { } type
                ? new XamlSymbol(extension.NameRange, extension.Name, [TypeTarget(type)])
                : null;
        }
        MarkupArgument? argument = extension.ArgumentAt(offset);
        if (argument is null || argument.Nested is not null)
        {
            return null;
        }
        if (XBind.Is(file, element, extension))
        {
            return argument.Key is null or "Path" or "BindBack" && XBind.RootAt(file, element).Root is { } root
                ? StepSymbol(file, XBind.Read(file, element, root, argument.Value, argument.ValueStart).At(offset))
                : null;
        }
        switch (extension.LocalName)
        {
            case "StaticResource" or "DynamicResource" or "ThemeResource" when argument.Key is null:
                return Resource(file, argument);
            case "Binding" or "CompiledBinding" or "ReflectionBinding" or "TemplateBinding" when argument.Key is null or "Path":
                return BindingStep(file, attribute, extension, argument, offset);
            case "Binding" or "CompiledBinding" or "ReflectionBinding" when argument.Key == "ElementName":
                return ElementNamed(file, argument.Value, argument.ValueRange);
            case "Reference" when argument.Key is null or "Name" && extension.Prefix.Length > 0 && file.KindOf(file.UriOf(element, extension.Prefix)) == XamlNamespaceKind.Language:
                return ElementNamed(file, argument.Value, argument.ValueRange);
            case "Type" when argument.Key is null && file.ResolveType(element, argument.Value) is { } type:
                return new XamlSymbol(argument.ValueRange, type.Name, [TypeTarget(type)]);
            case "Static" when argument.Key is null or "Member":
                int dot = argument.Value.LastIndexOf('.');
                if (dot > 0 && file.ResolveType(element, argument.Value[..dot]) is { } owner)
                {
                    if (offset <= argument.ValueStart + dot)
                    {
                        return new XamlSymbol(new TextRange(argument.ValueStart, dot), owner.Name, [TypeTarget(owner)]);
                    }
                    string memberName = argument.Value[(dot + 1)..];
                    if (file.Types.SelfAndBases(owner).SelectMany(t => t.Members).FirstOrDefault(m => m.IsStatic && m.Name == memberName) is { } member)
                    {
                        return new XamlSymbol(TextRange.FromBounds(argument.ValueStart + dot + 1, argument.ValueEnd), memberName, [MemberTarget(member)]);
                    }
                }
                return null;
        }
        return null;
    }

    /// <summary>A resource key: every definition the file can reach, the nearest first, a theme's own key from the theme.</summary>
    private static XamlSymbol? Resource(XamlFile file, MarkupArgument key)
    {
        XamlProject project = file.Project;
        XamlFileSummary own = project.Files.TryGetValue(file.Path, out XamlFileSummary? summary) ? summary : XamlFileSummary.Of(file.Path, file.Tree, project.ResolveSource);
        List<XamlTarget> targets = [.. project.Definitions(own, key.Value).Select(d => new XamlTarget(XamlTargetKind.Resource,
            d.Variant is null ? $"{d.Key} in {Path.GetFileName(d.Path)}" : $"{d.Key} ({d.Variant}) in {Path.GetFileName(d.Path)}")
        {
            Resource = d,
            Path = d.Path,
            Range = d.KeyRange,
        })];
        if (targets.Count == 0)
        {
            targets.AddRange(project.Files.Values.SelectMany(f => f.Resources).Where(r => r.Key == key.Value)
                .Select(d => new XamlTarget(XamlTargetKind.Resource, $"{d.Key} in {Path.GetFileName(d.Path)}") { Resource = d, Path = d.Path, Range = d.KeyRange }));
        }
        if (targets.Count == 0 && project.ThemeKeys.Contains(key.Value))
        {
            targets.Add(new XamlTarget(XamlTargetKind.Theme, $"{key.Value} in the theme") { Part = key.Value });
        }
        return targets.Count == 0 ? null : new XamlSymbol(key.ValueRange, key.Value, targets);
    }

    /// <summary>The step of a binding's path the caret is on, read from the data type through the steps before it
    /// (<see cref="XamlFile.Walk"/>): a member, or a cast's type; a <c>#name</c> step, the element named so.</summary>
    private static XamlSymbol? BindingStep(XamlFile file, XmlAttribute attribute, MarkupExtension binding, MarkupArgument path, int offset) =>
        PathStepAt(file, attribute.Owner, binding.LocalName == "TemplateBinding" ? file.StyleTargetAt(attribute.Owner) : file.DataTypeOf(attribute, binding),
            path.Value, path.ValueStart, offset);

    /// <summary>The step of a binding element's path, its <c>Path</c> attribute's or its <c>&lt;Binding.Path&gt;</c>
    /// text's, the caret is on: read as <c>{Binding}</c>'s from the data type it names or the one in scope.</summary>
    private static XamlSymbol? BindingElementStep(XamlFile file, XmlElement binding, int offset) =>
        file.PathOf(binding) is { } path
            ? PathStepAt(file, binding, file.DataTypeNamedBy(binding, binding.Parent is { } holder && CompiledBindings.IsDataContextOf(holder)) ?? file.DataTypeOf(binding),
                path.Text, path.Start, offset)
            : null;

    private static XamlSymbol? PathStepAt(XamlFile file, XmlElement scope, ClrType? type, string text, int start, int offset)
    {
        int at = 0;
        while (at < text.Length && text[at] == '!')
        {
            at++;
        }
        if (at < text.Length && text[at] == '#')
        {
            int end = text.IndexOf('.', at);
            string name = end < 0 ? text[(at + 1)..] : text[(at + 1)..end];
            TextRange range = new(start + at + 1, name.Length);
            if (end < 0 || offset <= start + end)
            {
                return ElementNamed(file, name, range);
            }
            type = file.Names.Where(n => n.Name == name).Select(n => file.ObjectOf(n.Attribute.Owner)).FirstOrDefault();
            at = end + 1;
        }
        return type is null ? null : StepSymbol(file, file.Walk(scope, type, text[at..], start + at).At(offset));
    }

    /// <summary>What a path's step leads to: a cast's type, a member, or an element the file names.</summary>
    private static XamlSymbol? StepSymbol(XamlFile file, PathStep? step)
    {
        if (step?.Cast is { } cast)
        {
            int colon = file.Text.IndexOf(':', step.Range.Start, step.Range.Length);
            return new XamlSymbol(colon < 0 ? step.Range : TextRange.FromBounds(colon + 1, step.Range.End), cast.Name, [TypeTarget(cast)]);
        }
        if (step?.Named is { } named)
        {
            return ElementNamed(file, named.Value, step.Range);
        }
        return step?.Member is { } member ? new XamlSymbol(step.Range, step.Name, [MemberTarget(member)]) : null;
    }

    private static XamlSymbol? ElementNamed(XamlFile file, string name, TextRange range)
    {
        XmlAttribute? named = file.Names.Where(n => n.Name == name).Select(n => n.Attribute).FirstOrDefault();
        return named is null ? null : new XamlSymbol(range, name, [new XamlTarget(XamlTargetKind.Element, name) { Path = file.Path, Range = named.ValueRange }])
        {
            Named = named,
        };
    }

    /// <summary>A selector's type, or a template part's name after <c>/template/</c>, which leads into the theme's template
    /// of the type it is in.</summary>
    private static XamlSymbol? Selector(XamlFile file, XmlAttribute attribute, int offset)
    {
        if (attribute.Value != attribute.RawValue)
        {
            return null;
        }
        IReadOnlyList<SelectorToken> tokens = Selectors.Tokenize(attribute.Value);
        int at = offset - attribute.ValueStart;
        string? templated = null;
        string? lastType = null;
        bool inTemplate = false;
        foreach (SelectorToken token in tokens)
        {
            if (token.Kind == SelectorPart.Template)
            {
                templated = lastType;
                inTemplate = true;
            }
            if (at >= token.Start && at <= token.End)
            {
                TextRange range = new(attribute.ValueStart + token.Start, token.End - token.Start);
                if (token.Kind == SelectorPart.Type && file.ResolveType(attribute.Owner, token.Text.Replace('|', ':')) is { } type)
                {
                    return new XamlSymbol(range, type.Name, [TypeTarget(type)]);
                }
                if (token.Kind == SelectorPart.Name && inTemplate && templated is not null && file.ResolveType(attribute.Owner, templated.Replace('|', ':')) is { } owner)
                {
                    return new XamlSymbol(TextRange.FromBounds(range.Start + 1, range.End), token.Text,
                        [new XamlTarget(XamlTargetKind.Theme, $"{token.Text} in {owner.Name}'s template") { Type = owner, Part = token.Text }]);
                }
                return null;
            }
            if (token.Kind == SelectorPart.Type)
            {
                lastType = token.Text;
            }
        }
        return null;
    }

    /// <summary>Where a file names what <paramref name="isIt"/> picks out of what a name leads to, written as one of
    /// <paramref name="names"/>: each whole word of one resolved as <see cref="At"/> resolves it, so a use is a place Go to
    /// Declaration goes from to it.</summary>
    public static IReadOnlyList<TextRange> Uses(XamlFile file, IReadOnlyCollection<string> names, Func<XamlTarget, bool> isIt)
    {
        string text = file.Text;
        SortedDictionary<int, TextRange> uses = [];
        foreach (string name in names.Where(n => n.Length > 0))
        {
            for (int at = text.IndexOf(name, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(name, at + name.Length, StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWordPart(text, at - 1) && !IsWordPart(text, at + name.Length) && At(file, at) is { } symbol && symbol.Targets.Any(isIt))
                {
                    uses.TryAdd(symbol.Range.Start, symbol.Range);
                }
            }
        }
        return [.. uses.Values];
    }

    /// <summary>Those of a type's uses in a file (<see cref="Uses"/>) that make one by its constructor without parameters: an
    /// element's name, but a root's whose <c>x:Class</c> derives from it and one given <c>x:Arguments</c> or a factory method,
    /// and a markup extension's given no positional argument. A type named in a value alone makes nothing.</summary>
    public static IReadOnlyList<TextRange> Creations(XamlFile file, IReadOnlyList<TextRange> uses) => [.. uses.Where(use =>
    {
        if (file.Tree.ElementAt(use.Start) is not { } element)
        {
            return false;
        }
        if (use.Start >= element.NameStart && use.End <= element.NameEnd)
        {
            return !element.IsPropertyElement && !(element.Parent is null && file.ClassName is not null)
                && XamlFile.Directive(element, "Arguments") is null && XamlFile.Directive(element, "FactoryMethod") is null
                && !element.Children.Any(c => c.LocalName == "Arguments" && c.Prefix.Length > 0 && XamlDialect.IsLanguageUri(file.UriOf(c, c.Prefix)));
        }
        return element.Attributes.FirstOrDefault(a => a.HasValue && a.ValueStart <= use.Start && use.End <= a.ValueEnd) is { } attribute
            && MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd)?.InnermostAt(use.Start) is { } extension
            && use.Start >= extension.NameStart && use.End <= extension.NameEnd && extension.Argument(null) is null;
    })];

    private static bool IsWordPart(string text, int at) => at >= 0 && at < text.Length && Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsIdentifierPartCharacter(text[at]);

    /// <summary>Where a file names an element: its <c>x:Name</c> (or <c>Name</c>) value, a binding's
    /// <c>ElementName</c> and <c>#name</c>, an <c>{x:Bind}</c>'s step, and a selector's <c>#name</c>; what renaming the
    /// element changes.</summary>
    public static IReadOnlyList<TextRange> NameUses(XamlFile file, string name)
    {
        List<TextRange> uses = [];
        foreach (XmlElement element in file.Tree.Elements)
        {
            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (!attribute.HasValue)
                {
                    continue;
                }
                if (attribute == XamlFile.NameAttribute(element) || IsNameReference(file, attribute))
                {
                    if (attribute.Value == name)
                    {
                        uses.Add(attribute.ValueRange);
                    }
                    continue;
                }
                if (MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd) is { } extension)
                {
                    Uses(extension, name, uses);
                    BindUses(file, element, extension, name, uses);
                }
                else if (attribute.Name == "Path" && attribute.Value == attribute.RawValue && IsBinding(file, element))
                {
                    PathUse(attribute.Value, attribute.ValueStart, name, uses);
                }
                else if (element.LocalName == "Style" && attribute.Name == "Selector" && attribute.Value == attribute.RawValue)
                {
                    uses.AddRange(Selectors.Tokenize(attribute.Value).Where(t => t.Kind == SelectorPart.Name && t.Text == name)
                        .Select(t => new TextRange(attribute.ValueStart + t.Start + 1, name.Length)));
                }
            }
        }
        return [.. uses.OrderBy(u => u.Start)];
    }

    /// <summary>The steps of an <c>{x:Bind}</c> (one nested in another extension's arguments too) that name the element.</summary>
    private static void BindUses(XamlFile file, XmlElement element, MarkupExtension extension, string name, List<TextRange> uses)
    {
        if (!StackLeft.Enough())
        {
            return;
        }
        if (XBind.Is(file, element, extension))
        {
            if (XBind.PathOf(extension) is { Nested: null } path && XBind.RootAt(file, element).Root is { Own: true } root)
            {
                uses.AddRange(XBind.Read(file, element, root, path.Value, path.ValueStart).Steps.Where(s => s.Named?.Value == name).Select(s => s.Range));
            }
            return;
        }
        foreach (MarkupArgument argument in extension.Arguments)
        {
            if (argument.Nested is { } nested)
            {
                BindUses(file, element, nested, name, uses);
            }
        }
    }

    private static void Uses(MarkupExtension extension, string name, List<TextRange> uses)
    {
        // Short of stack, what is nested deeper goes unread, as what is nested past what is read does.
        if (!StackLeft.Enough())
        {
            return;
        }
        foreach (MarkupArgument argument in extension.Arguments)
        {
            if (argument.Nested is { } nested)
            {
                Uses(nested, name, uses);
                continue;
            }
            if ((argument.Key == "ElementName" || (extension.LocalName == "Reference" && argument.Key is null or "Name")) && argument.Value == name)
            {
                uses.Add(argument.ValueRange);
            }
            else if (argument.Key is null or "Path" && extension.LocalName is "Binding" or "CompiledBinding" or "ReflectionBinding")
            {
                PathUse(argument.Value, argument.ValueStart, name, uses);
            }
        }
    }

    /// <summary>The element a binding's path begins at, where it is the one named: <c>#name.Value</c>.</summary>
    private static void PathUse(string written, int start, string name, List<TextRange> uses)
    {
        string path = written.TrimStart('!');
        if (path.Length > name.Length && path[0] == '#' && path.AsSpan(1).StartsWith(name, StringComparison.Ordinal)
            && (path.Length == name.Length + 1 || path[name.Length + 1] == '.'))
        {
            uses.Add(new TextRange(start + (written.Length - path.Length) + 1, name.Length));
        }
    }

    /// <summary>The template whose name scope an element's name is in: the nearest it is inside; null for the file's own.</summary>
    public static XmlElement? NameScopeOf(XmlElement element) =>
        element.Ancestors().FirstOrDefault(a => !a.IsPropertyElement && a.LocalName.EndsWith("Template", StringComparison.Ordinal));

    /// <summary>Whether an attribute's value is an element's name: WPF's setter <c>TargetName</c>, a trigger's
    /// <c>SourceName</c>, an animation's <c>Storyboard.TargetName</c>, a binding element's <c>ElementName</c>.</summary>
    private static bool IsNameReference(XamlFile file, XmlAttribute attribute) =>
        attribute.Name is "Storyboard.TargetName" || (attribute.Name == "ElementName" && IsBinding(file, attribute.Owner)) || (attribute.Name is "TargetName" or "SourceName" && XamlCompletion.IsSetterOrTrigger(attribute.Owner));

    /// <summary>Where a XAML text uses a resource key, in a <c>StaticResource</c> or <c>DynamicResource</c>.</summary>
    public static IReadOnlyList<TextRange> ResourceUses(XmlTree tree, string key)
    {
        List<TextRange> uses = [];
        foreach (XmlElement element in tree.Elements)
        {
            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (attribute.HasValue && attribute.RawValue.Contains(key, StringComparison.Ordinal)
                    && MarkupExtension.Parse(tree.Text, attribute.ValueStart, attribute.ValueEnd) is { } extension)
                {
                    ResourceUses(extension, key, uses);
                }
            }
        }
        return uses;
    }

    private static void ResourceUses(MarkupExtension extension, string key, List<TextRange> uses)
    {
        if (!StackLeft.Enough())
        {
            return;
        }
        if (extension.TakesResource && extension.Argument(null) is { Nested: null } argument && argument.Value == key)
        {
            uses.Add(argument.ValueRange);
        }
        foreach (MarkupArgument nested in extension.Arguments)
        {
            if (nested.Nested is { } inner)
            {
                ResourceUses(inner, key, uses);
            }
        }
    }

    /// <summary>Where a theme library's XAML text writes what a theme target names, read from its markup however its values
    /// are quoted or spaced: a template part's name (<c>x:Name</c> or <c>Name</c>), the tag of the <c>ControlTheme</c> a
    /// type is given (keyed or targeted <c>{x:Type Button}</c>, or targeted <c>Button</c>), a resource's <c>x:Key</c>; null
    /// where the text writes none.</summary>
    public static int? ThemePlace(XamlTarget target, string text)
    {
        IReadOnlyList<XmlElement> elements = XmlTree.Parse(text).Elements;
        return target switch
        {
            { Part: { } part, Type: not null } => elements.Select(XamlFile.NameAttribute).FirstOrDefault(a => a is { IsValueClosed: true } && a.Value == part)?.ValueStart,
            { Type: { } shown } => elements.FirstOrDefault(e => IsThemeOf(e, shown.Name))?.NameStart,
            { Part: { } key } => elements.Select(e => XamlFile.Directive(e, "Key")).FirstOrDefault(a => a is { IsValueClosed: true } && a.Value == key)?.ValueStart,
            _ => null,
        };
    }

    /// <summary>The files a theme library's XAML text merges in, as its <c>ResourceInclude</c>s and
    /// <c>MergeResourceInclude</c>s write their <c>Source</c>, however it is quoted or spaced.</summary>
    public static IEnumerable<string> ThemeIncludes(string text) =>
        XmlTree.Parse(text).Elements.Where(e => e.LocalName is "ResourceInclude" or "MergeResourceInclude")
            .Select(e => e.Attribute("Source")).OfType<XmlAttribute>().Where(a => a is { IsValueClosed: true, Value.Length: > 0 }).Select(a => a.Value);

    /// <summary>Whether an element is the control theme a theme gives a type, by the type's name: keyed or targeted
    /// <c>{x:Type Button}</c>, or targeted <c>Button</c>.</summary>
    private static bool IsThemeOf(XmlElement element, string type) =>
        element.LocalName == "ControlTheme"
        && (TypeExtension(XamlFile.Directive(element, "Key")?.Value) == type
            || element.Attribute("TargetType")?.Value is { } target && (TypeExtension(target) ?? target.Trim()) == type);

    /// <summary>The type an <c>{x:Type}</c> value names, as written; null for another value.</summary>
    private static string? TypeExtension(string? value) =>
        value?.Trim() is { } trimmed && MarkupExtension.Parse(trimmed, 0, trimmed.Length) is { LocalName: "Type" } extension
        && extension.Argument(null) is { Nested: null } argument ? argument.Value.Trim() : null;

    /// <summary>What a name is, in words: a type with its base, a member with its type and declaring type, a resource with
    /// what makes it (and its colour), an element with its type.</summary>
    public static string Describe(XamlFile file, XamlSymbol symbol)
    {
        XamlTarget target = symbol.Targets[0];
        switch (target.Kind)
        {
            case XamlTargetKind.Type when target.Type is { } type:
                string kind = type.Kind switch { ClrTypeKind.Struct => "struct", ClrTypeKind.Enum => "enum", ClrTypeKind.Interface => "interface", _ => "class" };
                ClrType? baseType = file.Types.BaseOf(type);
                return $"{kind} {type.FullName}{(baseType is null || baseType.FullName == "System.Object" ? string.Empty : $" : {baseType.Name}")}";
            case XamlTargetKind.Member when target.Member is { } member:
                return member.Kind switch
                {
                    MemberKind.Method => $"{member.Type.Display} {member.DeclaringType.Name}.{member.Name}({string.Join(", ", member.Parameters.Select(p => p.Display))})",
                    MemberKind.Event => $"event {member.Type.Display} {member.DeclaringType.Name}.{member.Name}",
                    _ when member.Receiver is { } receiver => $"{member.Type.Display} {member.DeclaringType.Name}.extension({receiver.Display}).{member.Name}",
                    _ => $"{file.Dialect.ValueTypeOf(member.Type).Display} {member.DeclaringType.Name}.{member.Name}",
                };
            case XamlTargetKind.Resource when target.Resource is { } resource:
                return string.Join('\n', symbol.Targets.Select(t => t.Resource).OfType<ResourceDefinition>().Select(r =>
                    $"{r.ElementName} {r.Key}{(r.Variant is null ? string.Empty : $" ({r.Variant})")}{(r.Colour is null ? string.Empty : $" = {r.Colour}")} in {Path.GetFileName(r.Path)}"));
            case XamlTargetKind.Element when symbol.Named is { } named && file.ObjectOf(named.Owner) is { } element:
                return $"{element.Name} {symbol.Name}";
        }
        return target.Name;
    }

    internal static XamlTarget TypeTarget(ClrType type) => new(XamlTargetKind.Type, type.FullName) { Type = type, Place = type.Origin.Place };

    private static XamlTarget MemberTarget(XamlProperty property) =>
        property.Declaration is { } member ? MemberTarget(member) : new XamlTarget(XamlTargetKind.Type, property.Owner.FullName) { Type = property.Owner, Place = property.Owner.Origin.Place };

    internal static XamlTarget MemberTarget(ClrMember member) =>
        new(XamlTargetKind.Member, $"{member.DeclaringType.Name}.{member.Name}") { Type = member.DeclaringType, Member = member, Place = member.Place };
}
