using System.Globalization;
using System.Text.Json.Nodes;
using Passenger.App.LiveTree;
using Passenger.Core;

namespace Passenger.App.Unity;

/// <summary>How Passenger's package sets one property of a GameObject's in Play mode, through its SerializedObject: the
/// component's place on the GameObject (-1 for the GameObject's own Active, Tag and Layer), the property's path there,
/// the kind of value it holds (Unity's SerializedPropertyType, or Tag or Layer), and the names it is chosen among.</summary>
public sealed record UnitySetting(int Component, string Path, string Kind, IReadOnlyList<string> Choices);

/// <summary>Text typed for a GameObject's property, read as its kind takes it into the value the package sets: a whole number,
/// a number, true or false, text, one of its names (a layer's number too), or a vector's or a color's numbers as Unity
/// writes them (<c>(0.00, 1.00, 0.00)</c>, <c>RGBA(1.000, 0.000, 0.000, 1.000)</c>, a color's alpha left out).</summary>
public static class UnityValues
{
    /// <summary>The kinds read from text.</summary>
    private static readonly HashSet<string> Kinds = new(StringComparer.Ordinal)
    {
        "String", "Boolean", "Integer", "Float", "Enum", "Tag", "Layer", "Vector2", "Vector3", "Vector4", "Color", "Vector2Int", "Vector3Int",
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
            "Vector3" => (3, false),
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
