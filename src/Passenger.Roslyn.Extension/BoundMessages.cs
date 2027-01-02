using System.Text.Json.Serialization;

namespace Passenger.Roslyn.Extension;

/// <summary>A property that is to be renamed, by its documentation id and the file that declares it: where the folder's C# names it for
/// ASP.NET's model binding is asked for.</summary>
public sealed record BoundNamesAsked([property: JsonPropertyName("path")] string Path, [property: JsonPropertyName("id")] string Id);

/// <summary>Where strings name the property, each name alone between its commas, and the class that holds its model's attributes has it again.</summary>
public sealed record BoundNamesFound([property: JsonPropertyName("places")] IReadOnlyList<CodePlace> Places, [property: JsonPropertyName("left")] IReadOnlyList<BoundLeft> Left);

/// <summary>A name of the property that another class goes by too (<paramref name="Model"/>), which its rename leaves.</summary>
public sealed record BoundLeft([property: JsonPropertyName("place")] CodePlace Place, [property: JsonPropertyName("model")] string Model);

/// <summary>A member of a class that holds a model's attributes (<c>[MetadataType]</c>), by its documentation id and the file that declares it:
/// the model's property it speaks for is asked for.</summary>
public sealed record TwinModelAsked([property: JsonPropertyName("path")] string Path, [property: JsonPropertyName("id")] string Id);

/// <summary>That property; null for a member of any other class, where more than one model takes its attributes there, and where the class is used
/// for itself.</summary>
public sealed record TwinModelFound([property: JsonPropertyName("property")] NamedSymbol? Property);

/// <summary>Asks a document which names it gives for a model the model has no property of.</summary>
public sealed record BoundChecksAsked;

public sealed record BoundChecksFound([property: JsonPropertyName("missing")] IReadOnlyList<BoundMissing> Missing);

/// <summary>A name the model has no property of, and where the document gives it; <paramref name="Cased"/> is the property it differs from
/// in letter case alone, where ASP.NET tells that apart.</summary>
public sealed record BoundMissing(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("cased")] string? Cased,
    [property: JsonPropertyName("start")] Place Start,
    [property: JsonPropertyName("end")] Place End)
{
    /// <summary>The class that holds the model's attributes, where it is the one that has the name.</summary>
    [JsonPropertyName("metadata")]
    public string? Metadata { get; init; }
}
