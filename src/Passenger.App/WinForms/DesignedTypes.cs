using System.Globalization;
using Passenger.Core;
using Passenger.Xaml;
using Passenger.Xaml.Metadata;

namespace Passenger.App.WinForms;

/// <summary>The types a form's request carries for the designer's stand-ins (<see cref="FormDesignRequest.Types"/>), read of
/// its project's types as their code and assemblies declare them: each its code names that is none of Windows Forms' own,
/// resolved as the compiler resolves it in the form's class, and for a Toolbox ask each component the project and its
/// packages offer.</summary>
internal static class DesignedTypes
{
    /// <summary>The assembly whose kinds the stand-ins carry facts of.</summary>
    private const string FormsAssembly = "System.Windows.Forms";

    private const string Component = "System.ComponentModel.IComponent";

    private const string Form = "System.Windows.Forms.Form";

    /// <summary>The types <paramref name="written"/> names (each as code writes it in the class <paramref name="type"/>, with
    /// <paramref name="usings"/>) and, with <paramref name="toolbox"/>, those the Toolbox offers, the class itself left out.</summary>
    public static IReadOnlyList<DesignedType> Of(XamlProject project, string type, IEnumerable<string> written, IReadOnlyList<string> usings, bool toolbox)
    {
        TypeSystem types = project.Types;
        int dot = type.LastIndexOf('.');
        SourceScope scope = new(dot < 0 ? null : type[..dot], usings, new Dictionary<string, string>(), []);
        Dictionary<string, DesignedType> found = new(StringComparer.Ordinal);
        foreach (string name in written.Distinct(StringComparer.Ordinal))
        {
            if (types.Resolve(name, scope) is { } named && named.Origin.AssemblyName != FormsAssembly)
            {
                DesignedType designed = found.GetValueOrDefault(named.FullName) ?? Designed(types, named);
                found[named.FullName] = designed with { Written = [.. designed.Written, name] };
            }
        }
        if (toolbox)
        {
            foreach (ClrType offered in types.All.Where(t => t.FullName != type && Builds(project, t) && Offered(types, t)))
            {
                found.TryAdd(offered.FullName, Designed(types, offered));
            }
        }
        return [.. found.Values];
    }

    /// <summary>Whether a type is the project's own (its C#, its build, a project it references) or a package's, rather than
    /// .NET's.</summary>
    private static bool Builds(XamlProject project, ClrType type) =>
        type.IsFromSource || type.Origin.AssemblyName == project.AssemblyName
        || type.Origin.AssemblyPath is { } path && project.Inputs.PackageFolders.Values.Any(folder => PathNames.IsUnder(path, folder));

    /// <summary>Whether the Toolbox offers a type: a component, not a form, made by a public constructor of no arguments,
    /// neither abstract nor generic nor nested, its attributes leaving it to be placed, as Windows Forms' designer offers one.</summary>
    private static bool Offered(TypeSystem types, ClrType type) =>
        type is { IsPublic: true, IsNested: false, Arity: 0, HasDefaultConstructor: true } && types.IsA(type, Component) && !types.IsA(type, Form)
        && !Says(type.Attribute("ToolboxItem"), "False") && !Says(type.Attribute("DesignTimeVisible"), "False") && !Says(type.Attribute("Browsable"), "False");

    private static bool Says(ClrAttribute? attribute, string first) => attribute is not null && Text(attribute.Arguments.FirstOrDefault()) == first;

    private static DesignedType Designed(TypeSystem types, ClrType type) =>
        new(type.FullName, [.. types.SelfAndBases(type).Skip(1).Select(b => b.FullName)], type.Origin.AssemblyName)
        {
            Offered = Offered(types, type),
            Attributes = [.. type.Attributes.Select(Attribute)],
            Members = [.. type.Members.Where(m => m is { IsStatic: false, IsPublic: true, Kind: MemberKind.Property or MemberKind.Event }).Select(m => Member(types, m))],
        };

    private static DesignedMember Member(TypeSystem types, ClrMember member)
    {
        ClrType? valued = member.Kind == MemberKind.Property ? types.Resolve(member.Type) : null;
        IReadOnlyList<ClrMember>? members = valued is { Kind: ClrTypeKind.Enum } ? [.. valued.Members.Where(m => m is { Kind: MemberKind.Field, IsStatic: true })] : null;
        DesignedMember designed = new(member.Name, Written(member.Type), member.Kind == MemberKind.Event)
        {
            CanWrite = member.CanWrite,
            Attributes = [.. member.Attributes.Select(Attribute)],
            Choices = members?.Select(m => m.Name).ToList(),
            Default = Text(member.Attributes.FirstOrDefault(a => a.ShortName == "DefaultValue")?.Arguments.LastOrDefault())
                ?? (members is not null ? members.FirstOrDefault(m => m.Constant is not null && Convert.ToInt64(m.Constant, CultureInfo.InvariantCulture) == 0)?.Name ?? string.Empty : DefaultOf(member.Type.Name)),
        };
        if (member.Kind != MemberKind.Event || types.Resolve(member.Type) is not { } handler
            || handler.Members.FirstOrDefault(m => m is { Kind: MemberKind.Method, Name: "Invoke" }) is not { } invoke)
        {
            return designed;
        }
        // A generic handler's own parameters stand for the arguments its event gives it (EventHandler<TEventArgs>).
        Dictionary<string, TypeRef> given = handler.GenericParameters.Zip(member.Type.Arguments).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal);
        return designed with
        {
            Parameters = [.. invoke.Parameters.Select((p, i) => new ParameterFacts(Written(Given(p, given)), i < invoke.ParameterNames.Count ? invoke.ParameterNames[i] : string.Create(CultureInfo.InvariantCulture, $"arg{i}"), p.Nullable))],
            Returns = Written(invoke.Type),
        };
    }

    /// <summary>A type's default as the grid writes it: a truth's False, a number's 0; empty for a reference.</summary>
    private static string DefaultOf(string type) => type switch
    {
        "System.Boolean" => "False",
        "System.Byte" or "System.SByte" or "System.Int16" or "System.UInt16" or "System.Int32" or "System.UInt32" or "System.Int64" or "System.UInt64"
            or "System.Single" or "System.Double" or "System.Decimal" => "0",
        _ => string.Empty,
    };

    private static TypeRef Given(TypeRef parameter, IReadOnlyDictionary<string, TypeRef> given) =>
        parameter.IsGenericParameter && given.TryGetValue(parameter.Name, out TypeRef? argument) ? argument : parameter;

    /// <summary>A type's full name, its arguments' in brackets as metadata writes a constructed type's.</summary>
    private static string Written(TypeRef type) =>
        type.Arguments.Count == 0 ? type.Name + (type.IsArray ? "[]" : string.Empty)
            : $"{type.Name}[{string.Join(',', type.Arguments.Select(a => $"[{Written(a)}]"))}]" + (type.IsArray ? "[]" : string.Empty);

    private static DesignedAttribute Attribute(ClrAttribute attribute) => new(attribute.ShortName, [.. attribute.Arguments.Select(Text)]);

    /// <summary>An argument's value as invariant text: a source's expression as written, a constant as .NET writes it.</summary>
    private static string? Text(object? value) => value switch
    {
        null => null,
        string text => text,
        object[] items => string.Join(',', items.Select(Text)),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };
}
