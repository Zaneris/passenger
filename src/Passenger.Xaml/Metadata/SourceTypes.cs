using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Metadata;

/// <summary>The types one C# file of a project declares, read from its syntax alone (Roslyn's parser, no compilation):
/// what XAML in the same project names before any build, its view models' properties, its own controls' Avalonia or
/// WPF properties, a code-behind's handlers, each with the place it is declared. Names in signatures stay as written,
/// with the scope they are read in, for the type system to resolve.</summary>
public sealed class SourceTypes
{
    /// <summary>How deep a type's arguments are read, past what any type is written to.</summary>
    private const int DeepestType = 64;

    private SourceTypes(string path, IReadOnlyList<ClrType> types, IReadOnlyList<string> globalUsings, IReadOnlyList<ClrAttribute> attributes, CSharpParseOptions? parsing,
        string? assemblyName = null)
    {
        Path = path;
        Types = types;
        GlobalUsings = globalUsings;
        Attributes = attributes;
        Parsing = parsing;
        AssemblyName = assemblyName;
    }

    public string Path { get; }

    /// <summary>The assembly its project compiles it into, whose attributes <see cref="Attributes"/> are (a referenced
    /// project's file's, its own); null for what is read as the type system's own assembly's.</summary>
    public string? AssemblyName { get; }

    /// <summary>What the file was parsed with: its project's preprocessor symbols and C# version. Null for types declared
    /// other than in C#.</summary>
    public CSharpParseOptions? Parsing { get; }

    /// <summary>Every type the file declares, nested ones included, each part of a partial type on its own.</summary>
    public IReadOnlyList<ClrType> Types { get; }

    /// <summary>The <c>global using</c>s it declares, which hold in every file of the project.</summary>
    public IReadOnlyList<string> GlobalUsings { get; }

    /// <summary>Its assembly attributes a dialect reads (<c>[assembly: XmlnsDefinition(...)]</c>).</summary>
    public IReadOnlyList<ClrAttribute> Attributes { get; }

    /// <summary>Types a file declares other than in C#: the class a XAML file's <c>x:Class</c> names, which its XAML compiler
    /// makes when no C# does.</summary>
    public static SourceTypes Declaring(string path, IReadOnlyList<ClrType> types) => new(path, types, [], [], null);

    /// <summary>A C# file's, parsed with what its project compiles it with (<paramref name="parsing"/>), its documentation
    /// comments passed over.</summary>
    public static SourceTypes Read(string path, string text, string assemblyName, CSharpParseOptions parsing)
    {
        SyntaxTree tree = CodeBrackets.Parse(SourceText.From(text), parsing.WithDocumentationMode(DocumentationMode.None), path);
        CompilationUnitSyntax root = tree.GetCompilationUnitRoot();
        Reader reader = new(path, tree, assemblyName);
        reader.Unit(root);
        return new SourceTypes(path, reader.Types, reader.GlobalUsings, reader.AssemblyAttributes, parsing, assemblyName);
    }

    /// <summary>Only the assembly attributes a C# text declares (a source generator's code a build embeds), read as
    /// <see cref="Read"/> reads a file's: none for a text that never writes <c>assembly</c>, left unparsed.</summary>
    public static IReadOnlyList<ClrAttribute> AssemblyAttributesOf(string path, string text, CSharpParseOptions parsing)
    {
        if (!text.Contains("assembly", StringComparison.Ordinal))
        {
            return [];
        }
        SyntaxTree tree = CodeBrackets.Parse(SourceText.From(text), parsing.WithDocumentationMode(DocumentationMode.None), path);
        Reader reader = new(path, tree, string.Empty);
        reader.Attributes(tree.GetCompilationUnitRoot());
        return reader.AssemblyAttributes;
    }

    /// <summary>Assembly attributes a project's C# files do not declare (what its source generators do), at
    /// <paramref name="path"/>, to be read as those its files declare are: those of <paramref name="assemblyName"/>'s files
    /// where named, else of the type system's own assembly.</summary>
    public static SourceTypes Attributing(string path, IReadOnlyList<ClrAttribute> attributes, string? assemblyName = null) => new(path, [], [], attributes, null, assemblyName);

    private sealed class Reader(string path, SyntaxTree tree, string assemblyName)
    {
        public List<ClrType> Types { get; } = [];

        public List<string> GlobalUsings { get; } = [];

        public List<ClrAttribute> AssemblyAttributes { get; } = [];

        public void Unit(CompilationUnitSyntax root)
        {
            List<string> usings = [];
            Dictionary<string, string> aliases = new(StringComparer.Ordinal);
            Usings(root.Usings, usings, aliases);
            Attributes(root);
            string? fileNamespace = root.Members.OfType<FileScopedNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString() is { } named ? Strip(named) : null;
            Members(root.Members, fileNamespace, usings, aliases, []);
        }

        /// <summary>The assembly attributes a file declares, which stand before any namespace or type it declares.</summary>
        public void Attributes(CompilationUnitSyntax root)
        {
            foreach (AttributeListSyntax list in root.AttributeLists)
            {
                if (list.Target?.Identifier.Text == "assembly")
                {
                    AssemblyAttributes.AddRange(list.Attributes.Select(Attribute));
                }
            }
        }

        private void Usings(SyntaxList<UsingDirectiveSyntax> directives, List<string> usings, Dictionary<string, string> aliases)
        {
            foreach (UsingDirectiveSyntax directive in directives)
            {
                if (directive.NamespaceOrType is not { } named || directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword))
                {
                    continue;
                }
                string name = Strip(named.ToString());
                if (directive.Alias is { } alias)
                {
                    aliases[alias.Name.Identifier.ValueText] = name;
                }
                else if (directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword))
                {
                    GlobalUsings.Add(name);
                }
                else
                {
                    usings.Add(name);
                }
            }
        }

        private void Members(SyntaxList<MemberDeclarationSyntax> members, string? @namespace, List<string> usings, Dictionary<string, string> aliases, List<string> enclosing)
        {
            foreach (MemberDeclarationSyntax member in members)
            {
                switch (member)
                {
                    case FileScopedNamespaceDeclarationSyntax file:
                        Members(file.Members, Strip(file.Name.ToString()), usings, aliases, enclosing);
                        break;
                    case NamespaceDeclarationSyntax block:
                        List<string> innerUsings = [.. usings];
                        Dictionary<string, string> innerAliases = new(aliases, StringComparer.Ordinal);
                        Usings(block.Usings, innerUsings, innerAliases);
                        string name = Strip(block.Name.ToString());
                        Members(block.Members, @namespace is null ? name : $"{@namespace}.{name}", innerUsings, innerAliases, enclosing);
                        break;
                    case BaseTypeDeclarationSyntax type:
                        Type(type, @namespace ?? string.Empty, new SourceScope(@namespace, usings, aliases, enclosing), enclosing);
                        break;
                    case DelegateDeclarationSyntax @delegate:
                        string delegateName = Arity(@delegate.Identifier.ValueText, @delegate.TypeParameterList?.Parameters.Count ?? 0);
                        Types.Add(new ClrType(@namespace ?? string.Empty, delegateName, ClrTypeKind.Delegate, Origin(@delegate.Identifier), t => Called(t, @delegate, new SourceScope(@namespace, usings, aliases, enclosing)),
                            enclosing.Count > 0 ? enclosing[^1] : null));
                        break;
                }
            }
        }

        /// <summary>A delegate by its Invoke, as metadata has it: what a method given to an event of it takes.</summary>
        private static ClrTypeDetails Called(ClrType type, DelegateDeclarationSyntax declaration, SourceScope scope) => ClrTypeDetails.None with
        {
            Members = [new ClrMember(type, "Invoke", MemberKind.Method, Reference(declaration.ReturnType, scope), false, true, false,
                [.. declaration.ParameterList.Parameters.Select(p => p.Type is { } t ? Reference(t, scope) : TypeRef.Named("System.Object"))], [.. declaration.ParameterList.Parameters.Select(p => p.Identifier.ValueText)])],
        };

        private void Type(BaseTypeDeclarationSyntax declaration, string @namespace, SourceScope scope, List<string> enclosing)
        {
            int arity = declaration is TypeDeclarationSyntax { TypeParameterList: { } parameters } ? parameters.Parameters.Count : 0;
            string name = Arity(declaration.Identifier.ValueText, arity);
            ClrTypeKind kind = declaration switch
            {
                InterfaceDeclarationSyntax => ClrTypeKind.Interface,
                EnumDeclarationSyntax => ClrTypeKind.Enum,
                StructDeclarationSyntax => ClrTypeKind.Struct,
                RecordDeclarationSyntax record when record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) => ClrTypeKind.Struct,
                _ => ClrTypeKind.Class,
            };
            string? declaringName = enclosing.Count > 0 ? enclosing[^1] : null;
            ClrType type = new(@namespace, name, kind, Origin(declaration.Identifier), t => Details(t, declaration, scope), declaringName);
            // Read now, so the type holds what it declares and not the file's whole syntax tree.
            _ = type.Members;
            Types.Add(type);
            if (declaration is TypeDeclarationSyntax withMembers)
            {
                List<string> inner = [.. enclosing, type.FullName];
                SourceScope innerScope = scope with { Enclosing = inner };
                // An extension block is no type XAML names: what it declares is its class's.
                foreach (BaseTypeDeclarationSyntax nested in withMembers.Members.OfType<BaseTypeDeclarationSyntax>().Where(n => n is not ExtensionBlockDeclarationSyntax))
                {
                    Type(nested, @namespace, innerScope, inner);
                }
            }
        }

        private ClrTypeDetails Details(ClrType type, BaseTypeDeclarationSyntax declaration, SourceScope scope)
        {
            SourceScope inside = scope with { Enclosing = [.. scope.Enclosing, type.FullName] };
            List<TypeRef> bases = declaration.BaseList?.Types.Select(b => Reference(b.Type, inside)).ToList() ?? [];
            List<ClrAttribute> attributes = [.. declaration.AttributeLists.SelectMany(l => l.Attributes).Select(Attribute)];
            List<ClrMember> members = [];
            List<ClrMember> extensions = [];
            bool anyConstructor = false;
            bool defaultConstructor = false;
            if (declaration is EnumDeclarationSyntax @enum)
            {
                TypeRef self = new(type.FullName, []);
                foreach (EnumMemberDeclarationSyntax member in @enum.Members)
                {
                    members.Add(new ClrMember(type, member.Identifier.ValueText, MemberKind.Field, self, true, true, false, place: Place(member.Identifier)));
                }
                return new ClrTypeDetails(TypeRef.Named("System.Enum"), [], attributes, members, false, false, IsVisible(declaration.Modifiers, type.IsNested), false, []);
            }
            TypeDeclarationSyntax typed = (TypeDeclarationSyntax)declaration;
            // A primary constructor stands in the default one's place.
            if (typed.ParameterList is { } primary)
            {
                anyConstructor = true;
                defaultConstructor = primary.Parameters.Count == 0;
            }
            // A record's positional parameters are its properties.
            if (typed is RecordDeclarationSyntax { ParameterList: { } positional })
            {
                foreach (ParameterSyntax parameter in positional.Parameters)
                {
                    if (parameter.Type is { } parameterType)
                    {
                        members.Add(new ClrMember(type, parameter.Identifier.ValueText, MemberKind.Property, Reference(parameterType, inside), false, true, false,
                            place: Place(parameter.Identifier)));
                    }
                }
            }
            bool isInterface = typed is InterfaceDeclarationSyntax;
            foreach (MemberDeclarationSyntax member in typed.Members)
            {
                bool isStatic = member.Modifiers.Any(SyntaxKind.StaticKeyword) || member.Modifiers.Any(SyntaxKind.ConstKeyword);
                bool visible = isInterface || IsAccessible(member.Modifiers);
                IReadOnlyList<ClrAttribute> memberAttributes = [.. member.AttributeLists.SelectMany(l => l.Attributes).Select(Attribute)];
                switch (member)
                {
                    case PropertyDeclarationSyntax property:
                        bool writable = property.AccessorList?.Accessors.Any(a => (a.IsKind(SyntaxKind.SetAccessorDeclaration) || a.IsKind(SyntaxKind.InitAccessorDeclaration)) && IsAccessible(a.Modifiers, inherit: true)) == true;
                        members.Add(new ClrMember(type, property.Identifier.ValueText, MemberKind.Property, Reference(property.Type, inside), isStatic, visible, writable,
                            attributes: memberAttributes, place: Place(property.Identifier), constant: isStatic ? Given(property) : null));
                        break;
                    case ExtensionBlockDeclarationSyntax block:
                        Extensions(type, block, inside, extensions);
                        break;
                    case FieldDeclarationSyntax field:
                        bool readOnly = field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || field.Modifiers.Any(SyntaxKind.ConstKeyword);
                        TypeRef fieldType = Reference(field.Declaration.Type, inside);
                        foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables)
                        {
                            members.Add(new ClrMember(type, variable.Identifier.ValueText, MemberKind.Field, Registered(fieldType, variable, inside), isStatic, visible, !readOnly,
                                attributes: memberAttributes, place: Place(variable.Identifier)));
                            // The MVVM Toolkit's generator makes a property of a field marked [ObservableProperty]: name from _name.
                            if (!isStatic && memberAttributes.Any(a => a.ShortName == "ObservableProperty") && ToolkitNames.PropertyOf(variable.Identifier.ValueText) is { } property)
                            {
                                members.Add(new ClrMember(type, property, MemberKind.Property, fieldType, false, true, true, attributes: memberAttributes, place: Place(variable.Identifier)));
                            }
                        }
                        break;
                    case MethodDeclarationSyntax method:
                        members.Add(new ClrMember(type, method.Identifier.ValueText, MemberKind.Method, Reference(method.ReturnType, inside), isStatic, visible, false,
                            [.. method.ParameterList.Parameters.Select(p => p.Type is { } t ? Reference(t, inside) : TypeRef.Named("System.Object"))],
                            [.. method.ParameterList.Parameters.Select(p => p.Identifier.ValueText)], memberAttributes, Place(method.Identifier)));
                        // And a command of a method marked [RelayCommand]: SaveCommand from Save or a Task's SaveAsync, with SaveCancelCommand where it asks for one.
                        if (memberAttributes.FirstOrDefault(a => a.ShortName == "RelayCommand") is { } relayed)
                        {
                            bool task = IsTask(method.ReturnType);
                            members.Add(new ClrMember(type, ToolkitNames.CommandOf(method.Identifier.ValueText, task), MemberKind.Property, TypeRef.Named(ToolkitNames.CommandTypeOf(task)), false, true, false,
                                attributes: memberAttributes, place: Place(method.Identifier)));
                            if (relayed.Named.Any(n => n is { Key: "IncludeCancelCommand", Value: true }))
                            {
                                members.Add(new ClrMember(type, ToolkitNames.CancelCommandOf(method.Identifier.ValueText), MemberKind.Property, TypeRef.Named("System.Windows.Input.ICommand"), false, true, false,
                                    attributes: memberAttributes, place: Place(method.Identifier)));
                            }
                        }
                        break;
                    case ConstructorDeclarationSyntax constructor when !isStatic:
                        anyConstructor = true;
                        defaultConstructor |= constructor.ParameterList.Parameters.Count == 0 && IsAccessible(constructor.Modifiers);
                        members.Add(new ClrMember(type, ".ctor", MemberKind.Constructor, TypeRef.Named("System.Void"), false, IsAccessible(constructor.Modifiers), false,
                            [.. constructor.ParameterList.Parameters.Select(p => p.Type is { } t ? Reference(t, inside) : TypeRef.Named("System.Object"))],
                            [.. constructor.ParameterList.Parameters.Select(p => p.Identifier.ValueText)], memberAttributes, Place(constructor.Identifier)));
                        break;
                    case EventFieldDeclarationSyntax eventField:
                        TypeRef handler = Reference(eventField.Declaration.Type, inside);
                        foreach (VariableDeclaratorSyntax variable in eventField.Declaration.Variables)
                        {
                            members.Add(new ClrMember(type, variable.Identifier.ValueText, MemberKind.Event, handler, isStatic, visible, true, place: Place(variable.Identifier)));
                        }
                        break;
                    case EventDeclarationSyntax @event:
                        members.Add(new ClrMember(type, @event.Identifier.ValueText, MemberKind.Event, Reference(@event.Type, inside), isStatic, visible, true, place: Place(@event.Identifier)));
                        break;
                }
            }
            bool isStaticType = typed.Modifiers.Any(SyntaxKind.StaticKeyword);
            bool isAbstract = typed.Modifiers.Any(SyntaxKind.AbstractKeyword);
            string[] generics = typed.TypeParameterList is { } list ? [.. list.Parameters.Select(p => p.Identifier.ValueText)] : [];
            TypeRef? baseType = bases.Count > 0 ? bases[0] : type.Kind == ClrTypeKind.Struct ? TypeRef.Named("System.ValueType") : null;
            return new ClrTypeDetails(baseType, [.. bases.Skip(1)], attributes, members, isAbstract, isStaticType, IsVisible(typed.Modifiers, type.IsNested),
                !anyConstructor || defaultConstructor, generics, extensions.Count > 0 ? extensions : null);
        }

        /// <summary>The properties an extension block declares, each with the type it extends; none of a generic block or of
        /// one taking its receiver by reference, which no element is. Each is public where declared so, and written where its
        /// setter is public too, as the class's static method a setter compiles to is called with the element.</summary>
        private void Extensions(ClrType type, ExtensionBlockDeclarationSyntax block, SourceScope inside, List<ClrMember> extensions)
        {
            if (block is not { TypeParameterList: null, ParameterList.Parameters: [{ Type: { } receiver } parameter] }
                || parameter.Modifiers.Any(m => m.IsKind(SyntaxKind.RefKeyword) || m.IsKind(SyntaxKind.InKeyword) || m.IsKind(SyntaxKind.OutKeyword)))
            {
                return;
            }
            TypeRef extended = Reference(receiver, inside);
            foreach (PropertyDeclarationSyntax property in block.Members.OfType<PropertyDeclarationSyntax>())
            {
                bool isPublic = property.Modifiers.Any(SyntaxKind.PublicKeyword);
                bool written = isPublic && property.AccessorList?.Accessors.Any(a => a.IsKind(SyntaxKind.SetAccessorDeclaration) && a.Modifiers.Count == 0) == true;
                extensions.Add(new ClrMember(type, property.Identifier.ValueText, MemberKind.Property, Reference(property.Type, inside), property.Modifiers.Any(SyntaxKind.StaticKeyword),
                    isPublic, written, attributes: [.. property.AttributeLists.SelectMany(l => l.Attributes).Select(Attribute)], place: Place(property.Identifier), receiver: extended));
            }
        }

        /// <summary>The string a static property's getter first gives a call or a constructor, as a class a .resx generates
        /// writes its key (<c>ResourceManager.GetString("Welcome", …)</c>, Arcade's <c>GetResourceString("Welcome")</c>) and its
        /// ResourceManager's name (<c>new ResourceManager("App.Properties.Resources", …)</c>); null for none.</summary>
        private static string? Given(PropertyDeclarationSyntax property)
        {
            SyntaxNode? getter = (SyntaxNode?)property.ExpressionBody ?? property.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
            foreach (SyntaxNode node in getter?.DescendantNodesAndSelf() ?? [])
            {
                ArgumentListSyntax? arguments = node switch
                {
                    InvocationExpressionSyntax call => call.ArgumentList,
                    BaseObjectCreationExpressionSyntax made => made.ArgumentList,
                    _ => null,
                };
                if (arguments?.Arguments is [{ Expression: LiteralExpressionSyntax literal }, ..] && literal.IsKind(SyntaxKind.StringLiteralExpression))
                {
                    return literal.Token.ValueText;
                }
            }
            return null;
        }

        /// <summary>An Avalonia property's field declared by its untyped base (<c>AvaloniaProperty</c>) takes the property
        /// type its registration makes, whose value type a XAML value is read as.</summary>
        private static TypeRef Registered(TypeRef declared, VariableDeclaratorSyntax variable, SourceScope scope)
        {
            if (declared.Arguments.Count > 0 || variable.Initializer?.Value is not InvocationExpressionSyntax call)
            {
                return declared;
            }
            if (call.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "AvaloniaProperty" }, Name: GenericNameSyntax generic }
                && generic.TypeArgumentList.Arguments.Count > 0)
            {
                string method = generic.Identifier.Text;
                TypeRef value = Reference(generic.TypeArgumentList.Arguments[^1], scope);
                string? made = method switch
                {
                    "Register" or "RegisterAttached" => method == "RegisterAttached" ? "Avalonia.AttachedProperty`1" : "Avalonia.StyledProperty`1",
                    "RegisterDirect" => "Avalonia.DirectProperty`2",
                    _ => null,
                };
                if (made is not null)
                {
                    return new TypeRef(made, made.EndsWith("`2", StringComparison.Ordinal) ? [Reference(generic.TypeArgumentList.Arguments[0], scope), value] : [value]);
                }
            }
            return declared;
        }

        private ClrAttribute Attribute(AttributeSyntax attribute)
        {
            string name = Strip(attribute.Name.ToString());
            if (!name.EndsWith("Attribute", StringComparison.Ordinal))
            {
                name += "Attribute";
            }
            List<object?> positional = [];
            List<KeyValuePair<string, object?>> named = [];
            foreach (AttributeArgumentSyntax argument in attribute.ArgumentList?.Arguments ?? [])
            {
                object? value = argument.Expression switch
                {
                    LiteralExpressionSyntax literal => literal.Token.Value,
                    TypeOfExpressionSyntax typeOf => Strip(typeOf.Type.ToString()),
                    InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "nameof" } } nameOf
                        => nameOf.ArgumentList.Arguments.FirstOrDefault()?.Expression.ToString().Split('.')[^1],
                    _ => argument.Expression.ToString(),
                };
                if (argument.NameEquals is { } equals)
                {
                    named.Add(new KeyValuePair<string, object?>(equals.Name.Identifier.ValueText, value));
                }
                else
                {
                    positional.Add(value);
                }
            }
            return new ClrAttribute(name, positional, named);
        }

        private TypeOrigin Origin(SyntaxToken identifier) => new(assemblyName, null, Place(identifier));

        private SourcePlace Place(SyntaxToken identifier)
        {
            Microsoft.CodeAnalysis.Text.LinePosition start = tree.GetLineSpan(identifier.Span).StartLinePosition;
            return new SourcePlace(path, start.Line, start.Character);
        }
    }

    /// <summary>Whether a type written in source is a Task, of a result or not, however its name is qualified.</summary>
    private static bool IsTask(TypeSyntax syntax) => syntax switch
    {
        QualifiedNameSyntax qualified => IsTask(qualified.Right),
        AliasQualifiedNameSyntax aliased => IsTask(aliased.Name),
        SimpleNameSyntax name => name.Identifier.ValueText == "Task",
        _ => false,
    };

    /// <summary>A type written in source as a reference to resolve in its scope; one nested past <see cref="DeepestType"/>,
    /// which a walk of a reference could not follow on a thread's stack, an object.</summary>
    public static TypeRef Reference(TypeSyntax syntax, SourceScope scope) => Reference(syntax, scope, 0);

    private static TypeRef Reference(TypeSyntax syntax, SourceScope scope, int depth)
    {
        if (depth > DeepestType || !StackLeft.Enough())
        {
            return TypeRef.Named("System.Object");
        }
        switch (syntax)
        {
            case PredefinedTypeSyntax predefined:
                return TypeRef.Named(TypeNames.FromKeyword(predefined.Keyword.Text) ?? "System.Object");
            case NullableTypeSyntax nullable:
                TypeRef element = Reference(nullable.ElementType, scope, depth + 1);
                // An array's ? is a reference's, never a Nullable<T>'s.
                return element.IsArray ? element : element with { Nullable = true };
            case ArrayTypeSyntax array:
                return Reference(array.ElementType, scope, depth + 1) with { IsArray = true };
            case GenericNameSyntax generic:
                return new TypeRef(Arity(generic.Identifier.ValueText, generic.TypeArgumentList.Arguments.Count),
                    [.. generic.TypeArgumentList.Arguments.Select(a => Reference(a, scope, depth + 1))], Scope: scope);
            case QualifiedNameSyntax qualified:
                TypeRef right = Reference(qualified.Right, scope, depth + 1);
                return right with { Name = $"{Strip(qualified.Left.ToString())}.{right.Name}" };
            case AliasQualifiedNameSyntax aliased:
                return Reference(aliased.Name, scope, depth + 1);
            case IdentifierNameSyntax identifier:
                return identifier.Identifier.Text == "var" ? TypeRef.Named("System.Object") : new TypeRef(identifier.Identifier.ValueText, [], Scope: scope);
            case TupleTypeSyntax tuple:
                return new TypeRef(string.Create(CultureInfo.InvariantCulture, $"System.ValueTuple`{tuple.Elements.Count}"), [.. tuple.Elements.Select(e => Reference(e.Type, scope, depth + 1))]);
            default:
                return TypeRef.Named("System.Object");
        }
    }

    private static string Arity(string name, int arity) => arity == 0 ? name : string.Create(CultureInfo.InvariantCulture, $"{name}`{arity}");

    /// <summary>A name as metadata has it: without the <c>global::</c> it may be written with, the <c>@</c> that escapes a
    /// keyword among its parts, or the generic arguments of a written one.</summary>
    private static string Strip(string name)
    {
        string bare = name.StartsWith("global::", StringComparison.Ordinal) ? name["global::".Length..] : name;
        int angle = bare.IndexOf('<');
        return (angle < 0 ? bare : bare[..angle]).Replace("@", string.Empty, StringComparison.Ordinal);
    }

    /// <summary>Whether a member is reachable from the project's own XAML: anything but private (a code-behind's private
    /// handlers are, since the generated code is the same class's, which <see cref="ClrMember.IsPublic"/> leaves to the
    /// dialect to decide).</summary>
    private static bool IsAccessible(SyntaxTokenList modifiers, bool inherit = false)
    {
        if (modifiers.Any(SyntaxKind.PrivateKeyword) && !modifiers.Any(SyntaxKind.ProtectedKeyword))
        {
            return false;
        }
        return inherit || modifiers.Any(SyntaxKind.PublicKeyword) || modifiers.Any(SyntaxKind.InternalKeyword) || modifiers.Any(SyntaxKind.ProtectedKeyword);
    }

    private static bool IsVisible(SyntaxTokenList modifiers, bool nested) =>
        !modifiers.Any(SyntaxKind.PrivateKeyword) || !nested;
}
