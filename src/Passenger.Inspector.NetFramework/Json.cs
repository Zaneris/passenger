using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Passenger.Inspector.NetFramework;

/// <summary>The wire's JSON where there is no System.Text.Json: .NET Framework, whose apps may carry one of their own that ours would
/// meet. Records alone, as the wire is made of: a property by its name in camel case, left out where it is null, an enum's value
/// by its name, bytes in base64; read back through the constructor whose parameters the properties are, then those set as it
/// is made. An app's tree goes flat, as <see cref="AppTree"/>'s other writer has it. A unit test holds it to System.Text.Json
/// both ways.</summary>
internal static class Json
{
    private static readonly Dictionary<Type, PropertyInfo[]> Known = [];

    public static string Write(object? value)
    {
        StringBuilder written = new();
        Write(written, value);
        return written.ToString();
    }

    private static PropertyInfo[] Of(Type type)
    {
        lock (Known)
        {
            return Known.TryGetValue(type, out PropertyInfo[]? known) ? known : Known[type] = [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<JsonIgnoreAttribute>() is null)];
        }
    }

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name.Substring(1);

    private static void Write(StringBuilder written, object? value)
    {
        switch (value)
        {
            case null:
                written.Append("null");
                break;
#if NETFRAMEWORK
            case System.Text.Json.JsonElement element:
                Write(written, element.Held);
                break;
#endif
            case string text:
                Write(written, text);
                break;
            case bool said:
                written.Append(said ? "true" : "false");
                break;
            case double number when double.IsNaN(number) || double.IsInfinity(number):
                throw new ArgumentException("JSON has no word for a number that is not finite");
            case double number:
                written.Append(number.ToString("G17", CultureInfo.InvariantCulture));
                break;
            case Enum named:
                Write(written, named.ToString());
                break;
            case IFormattable number:
                written.Append(number.ToString(null, CultureInfo.InvariantCulture));
                break;
            case byte[] bytes:
                written.Append('"').Append(Convert.ToBase64String(bytes)).Append('"');
                break;
            case AppTree tree:
                Write(written, Flat.Of(tree));
                break;
            case IEnumerable list when Entries(value) is { } entries:
                char before = '{';
                foreach ((object key, object? held) in entries)
                {
                    written.Append(before);
                    Write(written, Convert.ToString(key, CultureInfo.InvariantCulture)!);
                    written.Append(':');
                    Write(written, held);
                    before = ',';
                }
                written.Append(before == '{' ? "{}" : "}");
                break;
            case IEnumerable list:
                char first = '[';
                foreach (object? each in list)
                {
                    written.Append(first);
                    Write(written, each);
                    first = ',';
                }
                written.Append(first == '[' ? "[]" : "]");
                break;
            default:
                char open = '{';
                foreach (PropertyInfo property in Of(value.GetType()))
                {
                    if (property.GetValue(value) is { } held)
                    {
                        written.Append(open).Append('"').Append(Camel(property.Name)).Append("\":");
                        Write(written, held);
                        open = ',';
                    }
                }
                written.Append(open == '{' ? "{}" : "}");
                break;
        }
    }

    /// <summary>An app's tree as the wire carries it: its elements in tree order, each without what it holds, how many each holds, and
    /// the types it names by those they derive from.</summary>
    private sealed record Flat(IReadOnlyList<Element> Elements, IReadOnlyList<int> Held, IReadOnlyDictionary<string, IReadOnlyList<string>>? Bases)
    {
        public static Flat Of(AppTree tree) => new([.. AppTree.Walk(tree.Roots).Select(w => w.Element.Children.Count == 0 ? w.Element : w.Element with { Children = [] })],
            [.. AppTree.Walk(tree.Roots).Select(w => w.Element.Children.Count)], tree.Bases);

        public AppTree Tree() => AppTree.Flat(Elements, Held) with { Bases = Bases };
    }

    /// <summary>A dictionary's entries; null for any other list.</summary>
    private static IEnumerable<(object Key, object? Value)>? Entries(object value) =>
        value.GetType().GetInterfaces().Append(value.GetType()).Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>))
            ? ((IEnumerable)value).Cast<object>().Select(pair => ((object Key, object? Value))(pair.GetType().GetProperty("Key")!.GetValue(pair)!, pair.GetType().GetProperty("Value")!.GetValue(pair))) : null;

    private static void Write(StringBuilder written, string text)
    {
        written.Append('"');
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '"' or '\\')
            {
                written.Append('\\').Append(c);
            }
            else if (char.IsSurrogate(c) && !(char.IsHighSurrogate(c) ? i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) : i > 0 && char.IsHighSurrogate(text[i - 1])))
            {
                // Half a character is no text: the replacement character, as System.Text.Json writes it.
                written.Append("\\ufffd");
            }
            else if (c < ' ')
            {
                written.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                written.Append(c);
            }
        }
        written.Append('"');
    }

    public static object? Read(string text, Type type)
    {
        int at = 0;
        object? read = Made(Value(text, ref at, 0), type);
        Space(text, ref at);
        return at == text.Length ? read : throw Wrong(text, at);
    }

    private static JsonException Wrong(string text, int at) => new($"No JSON at {at.ToString(CultureInfo.InvariantCulture)} of {text.Length.ToString(CultureInfo.InvariantCulture)}");

    private static void Space(string text, ref int at)
    {
        while (at < text.Length && text[at] is ' ' or '\t' or '\r' or '\n')
        {
            at++;
        }
    }

    /// <summary>A value as it is written: a dictionary, a list, a string, a bool, a number as its text, or null.</summary>
    private static object? Value(string text, ref int at, int depth)
    {
        Space(text, ref at);
        if (at >= text.Length || depth > 64)
        {
            throw Wrong(text, at);
        }
        switch (text[at])
        {
            case '{':
                Dictionary<string, object?> held = new(StringComparer.Ordinal);
                at++;
                while (Next(text, ref at, '}', held.Count == 0))
                {
                    string name = Text(text, ref at);
                    Space(text, ref at);
                    if (at >= text.Length || text[at++] != ':')
                    {
                        throw Wrong(text, at);
                    }
                    held[name] = Value(text, ref at, depth + 1);
                }
                return held;
            case '[':
                List<object?> list = [];
                at++;
                while (Next(text, ref at, ']', list.Count == 0))
                {
                    list.Add(Value(text, ref at, depth + 1));
                }
                return list;
            case '"':
                return Text(text, ref at);
            default:
                int from = at;
                while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] is '-' or '+' or '.'))
                {
                    at++;
                }
                return text.Substring(from, at - from) switch
                {
                    "true" => true,
                    "false" => false,
                    "null" => null,
                    "" => throw Wrong(text, at),
                    string number => new Number(number),
                };
        }
    }

    private sealed class Number(string written)
    {
        public override string ToString() => written;
    }

    /// <summary>Whether another value stands before the end of a list or an object, the comma before it passed.</summary>
    private static bool Next(string text, ref int at, char end, bool first)
    {
        Space(text, ref at);
        if (at < text.Length && text[at] == end)
        {
            at++;
            return false;
        }
        if (!first)
        {
            if (at >= text.Length || text[at++] != ',')
            {
                throw Wrong(text, at);
            }
            Space(text, ref at);
        }
        return true;
    }

    private static string Text(string text, ref int at)
    {
        if (at >= text.Length || text[at++] != '"')
        {
            throw Wrong(text, at);
        }
        StringBuilder read = new();
        while (at < text.Length && text[at] != '"')
        {
            char c = text[at++];
            if (c != '\\')
            {
                read.Append(c);
                continue;
            }
            char escaped = at < text.Length ? text[at++] : throw Wrong(text, at);
            if (escaped == 'u')
            {
                read.Append(at + 4 <= text.Length && ushort.TryParse(text.Substring(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code) ? (char)code : throw Wrong(text, at));
                at += 4;
                continue;
            }
            read.Append(escaped switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', '"' or '\\' or '/' => escaped, _ => throw Wrong(text, at) });
        }
        return at++ < text.Length ? read.ToString() : throw Wrong(text, at);
    }

    /// <summary>A value as it was written made one of a type of the wire's.</summary>
    private static object? Made(object? value, Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        switch (value)
        {
            case null:
                return null;
            case string text when type == typeof(string):
                return text;
            case string text when type.IsEnum:
                return Enum.Parse(type, text, ignoreCase: true);
            case string text when type == typeof(byte[]):
                return Convert.FromBase64String(text);
            case bool said when type == typeof(bool):
                return said;
            case Number number when type.IsPrimitive:
                return Convert.ChangeType(number.ToString(), type, CultureInfo.InvariantCulture);
            case List<object?> list when type.IsGenericType:
                Type of = type.GetGenericArguments()[0];
                Array made = Array.CreateInstance(of, list.Count);
                for (int i = 0; i < list.Count; i++)
                {
                    made.SetValue(Made(list[i], of), i);
                }
                return made;
            case Dictionary<string, object?> when type == typeof(AppTree):
                return ((Flat)Made(value, typeof(Flat))!).Tree();
            case Dictionary<string, object?> entries when type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>):
                Type[] kinds = type.GetGenericArguments();
                IDictionary filled = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(kinds))!;
                foreach (KeyValuePair<string, object?> each in entries)
                {
                    filled.Add(Convert.ChangeType(each.Key, kinds[0], CultureInfo.InvariantCulture), Made(each.Value, kinds[1]));
                }
                return filled;
            case Dictionary<string, object?> held:
                ConstructorInfo constructor = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).OrderByDescending(c => c.GetParameters().Length).First();
                object?[] given = [.. constructor.GetParameters().Select(p => held.TryGetValue(Camel(p.Name!), out object? one) ? Made(one, p.ParameterType)
                    : p.HasDefaultValue ? p.DefaultValue : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null)];
                object whole = constructor.Invoke(given);
                foreach (PropertyInfo property in Of(type).Where(p => p.CanWrite && !constructor.GetParameters().Any(g => g.Name == p.Name)))
                {
                    if (held.TryGetValue(Camel(property.Name), out object? one))
                    {
                        property.SetValue(whole, Made(one, property.PropertyType));
                    }
                }
                return whole;
            default:
                throw new JsonException($"{value.GetType().Name} where {type.Name} belonged");
        }
    }
}
