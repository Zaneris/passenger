using System.Text.Json.Serialization;

namespace Passenger.Roslyn.Extension;

/// <summary>Where these projects' code does its work on Windows alone (<see cref="Handlers.OffWindowsPlaces"/>), said in the language named as in English.</summary>
public sealed record OffWindowsAsked(
    [property: JsonPropertyName("projects")] IReadOnlyList<string> Projects,
    [property: JsonPropertyName("language")] string Language);

/// <summary>A place that won't work on macOS or Linux: its project and file, where it begins in the server's lines, the rule that finds it, the code it is, on one line and null where
/// that is long, and what is said of it.</summary>
public sealed record OffWindowsPlace(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("rule")] string Rule,
    [property: JsonPropertyName("code")] string? Code,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("english")] string English);

/// <summary>The places, in their files' order, and the projects the server hasn't loaded, whose code was not looked at.</summary>
public sealed record OffWindowsFound(
    [property: JsonPropertyName("places")] IReadOnlyList<OffWindowsPlace> Places,
    [property: JsonPropertyName("unread")] IReadOnlyList<string> Unread);
