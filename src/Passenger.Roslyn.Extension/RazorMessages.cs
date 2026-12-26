using System.Text.Json.Serialization;

namespace Passenger.Roslyn.Extension;

/// <summary>A Razor file's text whose parts are asked for, a component's or a page's or view's.</summary>
public sealed record RazorPartsAsked(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("component")] bool Component);

/// <summary>What a part of a Razor file is.</summary>
public enum RazorPartKind
{
    /// <summary>A directive that says what the page is (<c>@page</c>, <c>@rendermode</c>), its value its detail.</summary>
    Directive,
    Element,
    Component,

    /// <summary>A C# statement around markup (<c>if (…)</c>, <c>foreach (…)</c>, a case), or a page's section.</summary>
    Statement,
}

/// <summary>A part of a Razor file, by offsets in the text sent: what it is, its name and what follows it, where it starts and
/// ends, where its name is, and the parts in it.</summary>
public sealed record RazorPart(
    [property: JsonPropertyName("kind")] RazorPartKind Kind,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("detail")] string? Detail,
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("end")] int End,
    [property: JsonPropertyName("at")] int At,
    [property: JsonPropertyName("children")] IReadOnlyList<RazorPart> Children);

/// <summary>An <c>@code</c> or <c>@functions</c> block: where it starts, and where the C# within its braces starts and ends.</summary>
public sealed record RazorStretch(
    [property: JsonPropertyName("start")] int Start,
    [property: JsonPropertyName("from")] int From,
    [property: JsonPropertyName("to")] int To);

/// <summary>A Razor file's parts at its top, in the order written, and its blocks of C#.</summary>
public sealed record RazorPartsRead(
    [property: JsonPropertyName("parts")] IReadOnlyList<RazorPart> Parts,
    [property: JsonPropertyName("code")] IReadOnlyList<RazorStretch> Code);
