using System.Text.Json.Serialization;

namespace Passenger.Roslyn.Extension;

/// <summary>A property that is to be renamed, by its documentation id and the file that declares it: where the folder's C# names it for
/// ASP.NET's model binding is asked for.</summary>
public sealed record BoundNamesAsked([property: JsonPropertyName("path")] string Path, [property: JsonPropertyName("id")] string Id);

/// <summary>Where a <c>[Bind]</c>'s strings name the property, each name alone between its commas.</summary>
public sealed record BoundNamesFound([property: JsonPropertyName("places")] IReadOnlyList<CodePlace> Places);

/// <summary>Asks a document which names in its <c>[Bind]</c>s the model has no property of.</summary>
public sealed record BoundChecksAsked;

public sealed record BoundChecksFound([property: JsonPropertyName("missing")] IReadOnlyList<BoundMissing> Missing);

/// <summary>A name the model has no property of, and where the document gives it; <paramref name="Cased"/> is the property it differs from
/// in letter case alone, where ASP.NET tells that apart.</summary>
public sealed record BoundMissing(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("cased")] string? Cased,
    [property: JsonPropertyName("start")] Place Start,
    [property: JsonPropertyName("end")] Place End);
