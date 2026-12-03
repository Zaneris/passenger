using System.Text.Json.Serialization;

namespace Passenger.Roslyn.Extension;

/// <summary>The project files to measure in their chosen frameworks.</summary>
public sealed record CodeMetricsRequest(
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects,
    [property: JsonPropertyName("frameworks")] IReadOnlyDictionary<string, string> Frameworks);

/// <summary>The projects read, their solution aggregate and the project files the server could not read.</summary>
public sealed record CodeMetricsReport(
    [property: JsonPropertyName("projects")] IReadOnlyList<CodeMetricsProject> Projects,
    [property: JsonPropertyName("solution")] CodeMetricsValues? Solution,
    [property: JsonPropertyName("skipped")] IReadOnlyList<string> Skipped);

public sealed record CodeMetricsProject(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("values")] CodeMetricsValues Values,
    [property: JsonPropertyName("children")] IReadOnlyList<CodeMetricsNode> Children);

public sealed record CodeMetricsNode(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("values")] CodeMetricsValues Values,
    [property: JsonPropertyName("source")] CodeMetricsSource? Source,
    [property: JsonPropertyName("children")] IReadOnlyList<CodeMetricsNode> Children);

public sealed record CodeMetricsSource(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At);

public sealed record CodeMetricsValues(
    [property: JsonPropertyName("maintainability")] int Maintainability,
    [property: JsonPropertyName("complexity")] int Complexity,
    [property: JsonPropertyName("inheritance")] int? Inheritance,
    [property: JsonPropertyName("coupling")] int Coupling,
    [property: JsonPropertyName("sourceLines")] long SourceLines,
    [property: JsonPropertyName("executableLines")] long ExecutableLines,
    [property: JsonPropertyName("physical")] PhysicalLines? Physical);

public readonly record struct PhysicalLines(
    [property: JsonPropertyName("code")] long Code,
    [property: JsonPropertyName("comments")] long Comments,
    [property: JsonPropertyName("blank")] long Blank)
{
    [JsonIgnore]
    public long Total => Code + Comments + Blank;

    public PhysicalLines Plus(PhysicalLines other) => new(Code + other.Code, Comments + other.Comments, Blank + other.Blank);
}
