using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;

namespace Passenger.UnitTests.Forms;

/// <summary>What stands in for WebView2's browser off Windows (src/Passenger.WebView2), beside the public members of Microsoft's own, which tools/webview2-face.py lists.</summary>
public sealed class WebView2FaceTests
{
    private const string Space = "Microsoft.Web.WebView2.Core";

    /// <summary>The assembly as it is built beside the tests, which are compiled against none of it.</summary>
    internal static string Built => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "Passenger.WebView2", Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)), $"{Space}.dll"));

    private static readonly Lazy<Assembly> Ours = new(() => new AssemblyLoadContext("Passenger's WebView2").LoadFromAssemblyPath(Built));

    /// <summary>Microsoft's control, and a program, were compiled against Microsoft's own: one member less is a MissingMethodException as they call it.</summary>
    [Fact]
    public void It_has_every_public_member_of_Microsofts()
    {
        string[] theirs = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "webview2-members.txt"));
        HashSet<string> ours = [.. Ours.Value.GetExportedTypes().Where(type => type.Namespace == Space).SelectMany(Members)];
        Assert.True(theirs.Length > 900, $"only {theirs.Length} members of Microsoft's were read");
        Assert.True(theirs.Except(ours).ToArray() is [] && ours.Except(theirs).ToArray() is [], $"lacks\n{string.Join('\n', theirs.Except(ours))}\nand has besides\n{string.Join('\n', ours.Except(theirs))}");
    }

    /// <summary>By which a program finds it in the place of Microsoft's: the same name and key, and a version past any it was compiled with.</summary>
    [Fact]
    public void It_is_found_by_Microsofts_name()
    {
        AssemblyName name = Ours.Value.GetName();
        Assert.Equal("2a8ab48044d2601e", Convert.ToHexStringLower(name.GetPublicKeyToken()!));
        Assert.True(name.Version!.Major > 1000, $"its version is {name.Version}");
    }

    private static IEnumerable<string> Members(Type type)
    {
        if (type.IsEnum)
        {
            return type.GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => string.Create(CultureInfo.InvariantCulture, $"{type.Name}.{field.Name} = {Convert.ToInt64(field.GetRawConstantValue(), CultureInfo.InvariantCulture)}"));
        }
        const BindingFlags Own = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        return type.GetProperties(Own).Select(each => $"{type.Name}.{each.Name}: {Named(each.PropertyType)}{(each.GetMethod is { IsPublic: true } ? " get" : "")}{(each.SetMethod is { IsPublic: true } ? " set" : "")}")
            .Concat(type.GetEvents(Own).Select(each => $"{type.Name}.{each.Name}: {Named(each.EventHandlerType!)} event"))
            .Concat(type.GetFields(Own).Select(each => $"{type.Name}.{each.Name}: {Named(each.FieldType)}"))
            .Concat(type.GetConstructors(Own).Select(each => $"{type.Name}..ctor({Taken(each)}): void"))
            .Concat(type.GetMethods(Own).Where(each => !each.IsSpecialName).Select(each => $"{type.Name}.{each.Name}({Taken(each)}): {Named(each.ReturnType)}"));
    }

    private static string Taken(MethodBase method) => string.Join(", ", method.GetParameters().Select(each => (each.IsOut ? "out " : each.ParameterType.IsByRef ? "ref " : "") + Named(each.ParameterType)));

    private static readonly Dictionary<Type, string> Plain = new()
    {
        [typeof(void)] = "void", [typeof(bool)] = "bool", [typeof(byte)] = "byte", [typeof(int)] = "int", [typeof(uint)] = "uint", [typeof(long)] = "long", [typeof(ulong)] = "ulong",
        [typeof(double)] = "double", [typeof(string)] = "string", [typeof(nint)] = "nint", [typeof(object)] = "object",
    };

    /// <summary>A type as the list has it: C#'s own word, or its whole name, less the space all of them are in.</summary>
    private static string Named(Type type) => type.IsByRef ? Named(type.GetElementType()!)
        : type.IsArray ? $"{Named(type.GetElementType()!)}[]"
        : Nullable.GetUnderlyingType(type) is { } held ? $"{Named(held)}?"
        : type.IsGenericType ? $"{type.GetGenericTypeDefinition().FullName!.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(Named))}>"
        : Plain.GetValueOrDefault(type) ?? type.FullName!.Replace($"{Space}.", "", StringComparison.Ordinal);
}
