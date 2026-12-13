using System.Globalization;
using System.Text.Json.Nodes;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>How Passenger's package sets one property of a GameObject's in Play mode, through its SerializedObject: the
/// component's place on the GameObject (-1 for the GameObject's own Active, Tag and Layer), the property's path there,
/// the kind of value it holds (Unity's SerializedPropertyType, Tag or Layer, or Array), the names it is chosen among (a
/// reference's type), and the value it holds as the package read it (a bool, a whole number, a number, text, a vector's or
/// color's numbers, a rotation's Euler angles, a <see cref="UnityReference"/>, a list's items), where it gave it.</summary>
public sealed record UnitySetting(int Component, string Path, string Kind, IReadOnlyList<string> Choices, object? Held = null)
{
    /// <summary>A list's items' kind, as <see cref="Kind"/> names one; null for any other value.</summary>
    public string? Element { get; init; }

    /// <summary>What names the property among its GameObject's: its component's place and its path, as names repeat across components.</summary>
    public string Key => $"{Component.ToString(CultureInfo.InvariantCulture)}:{Path}";
}

/// <summary>Text typed for a GameObject's property, read as its kind takes it into the value the package sets: a whole number,
/// a number, true or false, text, one of its names (a layer's number too), or a vector's or a color's numbers as Unity
/// writes them (<c>(0.00, 1.00, 0.00)</c>, <c>RGBA(1.000, 0.000, 0.000, 1.000)</c>, a color's alpha left out).</summary>
public static class UnityValues
{
    /// <summary>The kinds read from text.</summary>
    private static readonly HashSet<string> Kinds = new(StringComparer.Ordinal)
    {
        "String", "Boolean", "Integer", "Float", "Enum", "Tag", "Layer", "Vector2", "Vector3", "Vector4", "Color", "Vector2Int", "Vector3Int", "Quaternion",
    };

    /// <summary>Whether a value of <paramref name="kind"/> is read from text.</summary>
    public static bool Reads(string kind) => Kinds.Contains(kind);

    /// <summary>The value, or what the property takes where the text does not read as one.</summary>
    public static (JsonNode? Value, Words? Wanted) Read(UnitySetting setting, string text)
    {
        string trimmed = text.Trim();
        switch (setting.Kind)
        {
            case "String":
                return (JsonValue.Create(text), null);
            case "Boolean":
                return bool.TryParse(trimmed, out bool flag) ? (JsonValue.Create(flag), null) : (null, LiveTreeWords.TrueOrFalse);
            case "Integer":
                return long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out long whole) ? (JsonValue.Create(whole), null) : (null, LiveTreeWords.AWholeNumber);
            case "Float":
                return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double real) && double.IsFinite(real)
                    ? (JsonValue.Create(real), null) : (null, LiveTreeWords.ANumber);
            case "Enum" or "Tag" or "Layer":
                return Chosen(setting, trimmed);
        }
        (int count, bool integers) = setting.Kind switch
        {
            "Vector2" => (2, false),
            "Vector3" or "Quaternion" => (3, false),
            "Vector4" or "Color" => (4, false),
            "Vector2Int" => (2, true),
            "Vector3Int" => (3, true),
            _ => (0, false),
        };
        if (count == 0 || TypedNumbers.Of(trimmed) is not { } numbers || (integers && numbers.Any(n => n != Math.Floor(n))))
        {
            return (null, LiveTreeWords.NumbersApart(count, integers ? "true" : "false"));
        }
        if (setting.Kind == "Color" && numbers.Count == 3)
        {
            numbers.Add(1);
        }
        return numbers.Count == count ? (new JsonArray([.. numbers.Select(n => (JsonNode?)JsonValue.Create(n))]), null)
            : (null, LiveTreeWords.NumbersApart(count, integers ? "true" : "false"));
    }

    /// <summary>A property as the Live Visual Tree's typed editors take it, the one way both engines' values are edited
    /// (<see cref="Godot.GodotValueCells"/>): a bool's check box, a whole number's or number's scrubbed field, an enum's,
    /// tag's or layer's choice of names, a color's swatch, a vector's axes, a rotation's Euler angles as axes, a reference's
    /// name that opens what it may name, a list's items; null where the package gave no value of it, and text where none of
    /// these fits (a name holding a comma, which a choice can't list).</summary>
    public static Godot.GodotProperty? Typed(UnitySetting setting)
    {
        if (setting.Held is not { } held)
        {
            return null;
        }
        (GodotType type, long hint, string named, object? value) = (setting.Kind, held) switch
        {
            ("ObjectReference", UnityReference reference) => (GodotType.Object, Godot.GodotHints.ResourceType, setting.Choices.FirstOrDefault() ?? "Object", reference.IsNone ? null : reference),
            ("Array", IReadOnlyList<object?> items) when TypeOf(setting.Element) is { } element => (GodotType.Array, Godot.GodotHints.ArrayType, Godot.GodotVariant.TypeName(element),
                (object?)new Godot.GodotArray(items.Select(i => Of(setting.Element!, i, []).Value)) { Element = Godot.GodotElement.Of(element) }),
            _ => Of(setting.Kind, held, setting.Choices),
        };
        return new Godot.GodotProperty(setting.Key, type, hint, named, 0, value, string.Empty);
    }

    /// <summary>A value of a kind as the typed editors take it, its type, hint and hint's names; text where none fits.</summary>
    private static (GodotType Type, long Hint, string Named, object? Value) Of(string kind, object? held, IReadOnlyList<string> choices) => (kind, held) switch
    {
        ("Boolean", bool flag) => (GodotType.Bool, 0L, string.Empty, (object?)flag),
        ("Integer", long whole) => (GodotType.Int, 0L, string.Empty, whole),
        ("Float", double real) => (GodotType.Float, 0L, string.Empty, real),
        ("Float", long whole) => (GodotType.Float, 0L, string.Empty, (double)whole),
        ("Enum", long at) when Listed(choices.Select((c, i) => (c, (long)i))) is { } names => (GodotType.Int, Godot.GodotHints.Enum, names, at),
        ("Layer", long layer) when Listed(choices.Select((c, i) => (c, (long)i)).Where(c => c.c.Length > 0)) is { } layers => (GodotType.Int, Godot.GodotHints.Enum, layers, layer),
        ("Tag", string tag) when choices.All(c => !c.Contains(',', StringComparison.Ordinal)) => (GodotType.String, Godot.GodotHints.Enum, string.Join(',', choices), tag),
        ("Color", double[] { Length: 4 } rgba) => (GodotType.Color, 0L, string.Empty, new Godot.GodotMath(GodotType.Color, rgba)),
        ("Vector2", double[] { Length: 2 } xy) => (GodotType.Vector2, 0L, string.Empty, new Godot.GodotMath(GodotType.Vector2, xy)),
        ("Vector3" or "Quaternion", double[] { Length: 3 } xyz) => (GodotType.Vector3, 0L, string.Empty, new Godot.GodotMath(GodotType.Vector3, xyz)),
        ("Vector4", double[] { Length: 4 } xyzw) => (GodotType.Vector4, 0L, string.Empty, new Godot.GodotMath(GodotType.Vector4, xyzw)),
        ("Vector2Int", double[] { Length: 2 } xy) => (GodotType.Vector2I, 0L, string.Empty, new Godot.GodotMath(GodotType.Vector2I, xy)),
        ("Vector3Int", double[] { Length: 3 } xyz) => (GodotType.Vector3I, 0L, string.Empty, new Godot.GodotMath(GodotType.Vector3I, xyz)),
        _ => (GodotType.String, 0L, string.Empty, held as string ?? held?.ToString()),
    };

    /// <summary>The type a list's items of a kind are edited as; null for a kind no list takes.</summary>
    private static GodotType? TypeOf(string? element) => element switch
    {
        "Integer" => GodotType.Int,
        "Float" => GodotType.Float,
        "Boolean" => GodotType.Bool,
        "String" => GodotType.String,
        "Vector2" => GodotType.Vector2,
        "Vector3" => GodotType.Vector3,
        "Vector4" => GodotType.Vector4,
        "Vector2Int" => GodotType.Vector2I,
        "Vector3Int" => GodotType.Vector3I,
        "Color" => GodotType.Color,
        _ => null,
    };

    /// <summary>Choices as an enum's names each with its number, as the typed editors read them; null where a name holds a comma.</summary>
    private static string? Listed(IEnumerable<(string Name, long At)> choices)
    {
        List<(string Name, long At)> all = [.. choices];
        return all.Any(c => c.Name.Contains(',', StringComparison.Ordinal)) ? null
            : string.Join(',', all.Select(c => $"{c.Name}:{c.At.ToString(CultureInfo.InvariantCulture)}"));
    }

    /// <summary>A value a typed editor gave, as the package sets it: true or false, an enum's or layer's number, a tag's name,
    /// a whole number (given as a number too), a number, a vector's or color's numbers, a rotation's Euler angles, a reference
    /// (an empty object for none), a list's items each so; null for one of no kind it takes.</summary>
    public static JsonNode? Given(UnitySetting setting, object? value) => (setting.Kind, value) switch
    {
        ("Boolean", bool flag) => JsonValue.Create(flag),
        ("Integer" or "Enum" or "Layer", long whole) => JsonValue.Create(whole),
        // A whole number's field gives it as a number with nothing after the point.
        ("Integer", double real) when double.IsFinite(real) && real == Math.Floor(real) && Math.Abs(real) <= long.MaxValue => JsonValue.Create((long)real),
        ("Float", double real) when double.IsFinite(real) => JsonValue.Create(real),
        ("Float", long whole) => JsonValue.Create((double)whole),
        ("Tag" or "String", string text) => JsonValue.Create(text),
        ("Color" or "Vector2" or "Vector3" or "Vector4" or "Vector2Int" or "Vector3Int" or "Quaternion", Godot.GodotMath math) when math.Values.All(double.IsFinite)
            => new JsonArray([.. math.Values.Select(n => (JsonNode?)JsonValue.Create(n))]),
        ("ObjectReference", null) => new JsonObject(),
        ("ObjectReference", UnityReference reference) => reference.Given(),
        ("Array", IReadOnlyList<object?> items) when setting.Element is { } element && items.Select(i => Given(setting with { Kind = element, Element = null }, i)).ToList() is { } given
            && given.All(g => g is not null) => new JsonArray([.. given]),
        _ => null,
    };

    /// <summary>A value as the package gives it read, the kind its property holds: a bool, a whole number, a number, text,
    /// a vector's or color's numbers, a reference (<see cref="UnityReference"/>), a list's items each as its kind is read;
    /// null for none.</summary>
    public static object? Held(System.Text.Json.JsonElement? held, string kind = "", string? element = null) => (kind, held) switch
    {
        ("Array", { ValueKind: System.Text.Json.JsonValueKind.Array } items) => (object?)items.EnumerateArray().Select(i => Held(i, element ?? string.Empty)).ToList(),
        ("ObjectReference", { ValueKind: System.Text.Json.JsonValueKind.Object } named) => UnityReference.Read(named),
        (_, { ValueKind: System.Text.Json.JsonValueKind.True }) => true,
        (_, { ValueKind: System.Text.Json.JsonValueKind.False }) => false,
        (_, { ValueKind: System.Text.Json.JsonValueKind.Number } number) when number.TryGetInt64(out long whole) && !number.GetRawText().Contains('.') && !number.GetRawText().Contains('e')
            && !number.GetRawText().Contains('E') && kind is not ("Float" or "Vector2" or "Vector3" or "Vector4" or "Color" or "Quaternion") => whole,
        (_, { ValueKind: System.Text.Json.JsonValueKind.Number } number) => number.GetDouble(),
        (_, { ValueKind: System.Text.Json.JsonValueKind.String } text) => text.GetString(),
        (_, { ValueKind: System.Text.Json.JsonValueKind.Array } numbers) when numbers.EnumerateArray().All(n => n.ValueKind == System.Text.Json.JsonValueKind.Number)
            => numbers.EnumerateArray().Select(n => n.GetDouble()).ToArray(),
        _ => null,
    };

    /// <summary>One of a property's names, any letter case: an enum's place among them, a tag itself, a layer's number (its
    /// number typed too, whatever its name).</summary>
    private static (JsonNode? Value, Words? Wanted) Chosen(UnitySetting setting, string text)
    {
        int at = setting.Choices.ToList().FindIndex(c => c.Length > 0 && c.Equals(text, StringComparison.Ordinal));
        at = at >= 0 ? at : setting.Choices.ToList().FindIndex(c => c.Length > 0 && c.Equals(text, StringComparison.OrdinalIgnoreCase));
        if (at < 0 && setting.Kind == "Layer" && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int layer) && layer < setting.Choices.Count)
        {
            at = layer;
        }
        if (at < 0)
        {
            return (null, Plural.Either(Words.Names(setting.Choices.Where(c => c.Length > 0))));
        }
        return (setting.Kind == "Tag" ? JsonValue.Create(setting.Choices[at]) : JsonValue.Create(at), null);
    }
}

/// <summary>What a reference of a GameObject's names in Play mode, as Passenger's package gives it: its name and type, and an
/// asset's path (a part of one as path#name) or a scene object's entity id, with where Keep finds it outside Play mode
/// (none for one made as the game ran); none at all for a reference to nothing.</summary>
public sealed record UnityReference(string Name, string Type, string? Asset, string? Id, string? Keep)
{
    /// <summary>A reference to nothing.</summary>
    public bool IsNone => Asset is null && Id is null;

    /// <summary>As a row shows it: its name and type, as Unity's Inspector names an object.</summary>
    public string Shown => $"{Name} ({Type})";

    public static UnityReference Read(System.Text.Json.JsonElement named) => new(JsonMembers.Text(named, "name") ?? string.Empty, JsonMembers.Text(named, "type") ?? string.Empty,
        JsonMembers.Text(named, "asset"), JsonMembers.Text(named, "id"), JsonMembers.Text(named, "keep"));

    /// <summary>As the package sets a reference to it.</summary>
    public JsonObject Given()
    {
        JsonObject given = new() { ["name"] = Name };
        if (Asset is not null)
        {
            given["asset"] = Asset;
        }
        if (Id is not null)
        {
            given["id"] = Id;
        }
        if (Keep is not null)
        {
            given["keep"] = Keep;
        }
        return given;
    }

    public override string ToString() => Shown;
}
