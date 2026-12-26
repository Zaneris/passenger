using System.Text.Json.Serialization;

namespace Passenger.Roslyn.Extension;

/// <summary>A web program, by its project file, and the projects whose code its pages run in the browser, a client first, as
/// evaluated.</summary>
public sealed record BlazorProgram(
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("inBrowser")] IReadOnlyList<string> InBrowser);

/// <summary>A Razor component asked about, by its path, with the solution's web programs.</summary>
public sealed record BlazorAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("programs")] IReadOnlyList<BlazorProgram> Programs);

/// <summary>A place in a file, by its path.</summary>
public sealed record BlazorPlace(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At);

/// <summary>Where a component runs (<see cref="BlazorRuns"/>), and where that is set; no place for one nothing
/// makes interactive, nor for one that several places set alike.</summary>
public sealed record BlazorMode(
    [property: JsonPropertyName("runs")] string Runs,
    [property: JsonPropertyName("setBy")] BlazorPlace? SetBy);

/// <summary>Where a Blazor component runs.</summary>
public static class BlazorRuns
{
    public const string Server = "server";
    public const string Browser = "browser";

    /// <summary>On the server while the browser fetches its code, then in the browser.</summary>
    public const string Auto = "auto";

    /// <summary>Drawn on the server as its page is asked for, and never interactive.</summary>
    public const string Static = "static";
}

/// <summary>A component given a mode that runs it in the browser from a project whose code is never sent there: the mode's
/// place, the component, its project's name, its own Razor file (null for one written in C#) and the client it would be
/// sent by.</summary>
public sealed record BlazorNotSent(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("component")] string Component,
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("file")] string? File,
    [property: JsonPropertyName("client")] string Client);

/// <summary>A service a component run in the browser injects that nothing registers there: where it is injected, its type as
/// the code names it, the client whose program would register it, and the place in that program to do so.</summary>
public sealed record BlazorUnregistered(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("service")] string Service,
    [property: JsonPropertyName("client")] string Client,
    [property: JsonPropertyName("program")] BlazorPlace Program);

/// <summary>An event's handler in a component nothing makes interactive: where it is written, and the route of a page that
/// shows it so; null for one shown on none by name.</summary>
public sealed record BlazorDeadHandler(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("route")] string? Route);

/// <summary>An attribute a component's class has no parameter of, which is refused as the page runs: where its name is and how
/// many characters all of it is, the component, the name as written and the parameters the class takes.</summary>
public sealed record BlazorStranger(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("length")] int Length,
    [property: JsonPropertyName("component")] string Component,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("parameters")] IReadOnlyList<string> Parameters);

/// <summary>A form of a page nothing makes interactive that is refused as it is sent, for want of a name or for one another form
/// of the page has: the tag's name in the file, the attribute that names such a form (<c>FormName</c>, an element's
/// <c>@formname</c>), the name it shares (null for none given), where that name's attribute is, and a name no form has.</summary>
public sealed record BlazorForm(
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] Place End,
    [property: JsonPropertyName("attribute")] string Attribute,
    [property: JsonPropertyName("shared")] string? Shared,
    [property: JsonPropertyName("free")] string Free);

/// <summary>What is known of a component, nothing said where it is not sure: where it runs, whether it is a page, the mistakes
/// found in it, and the mode that would make it interactive as its code would name it (null where none would) with the line
/// that goes on.</summary>
public sealed record BlazorFound(
    [property: JsonPropertyName("mode")] BlazorMode? Mode,
    [property: JsonPropertyName("page")] bool Page,
    [property: JsonPropertyName("notSent")] IReadOnlyList<BlazorNotSent> NotSent,
    [property: JsonPropertyName("unregistered")] IReadOnlyList<BlazorUnregistered> Unregistered,
    [property: JsonPropertyName("dead")] IReadOnlyList<BlazorDeadHandler> Dead,
    [property: JsonPropertyName("wouldRun")] string? WouldRun,
    [property: JsonPropertyName("directives")] int Directives,
    [property: JsonPropertyName("strangers")] IReadOnlyList<BlazorStranger> Strangers,
    [property: JsonPropertyName("forms")] IReadOnlyList<BlazorForm> Forms)
{
    public static readonly BlazorFound Nothing = new(null, false, [], [], [], null, 0, [], []);
}

/// <summary>A place in a Razor file whose component's parameters are asked for.</summary>
public sealed record ComponentTakesAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("at")] Place At);

/// <summary>What a component's tag may be given: whether that is known, the parameters its class takes, which are then all, and
/// the attributes the tag has already.</summary>
public sealed record ComponentTaken(
    [property: JsonPropertyName("known")] bool Known,
    [property: JsonPropertyName("parameters")] IReadOnlyList<string> Parameters,
    [property: JsonPropertyName("given")] IReadOnlyList<string> Given)
{
    public static readonly ComponentTaken Unknown = new(false, [], []);
}

/// <summary>A file or folder about to move, and where to.</summary>
public sealed record FileMoving(
    [property: JsonPropertyName("from")] string From,
    [property: JsonPropertyName("to")] string To);

/// <summary>Files and folders about to move, or be copied, Razor components among them, asked about while they are where they
/// were.</summary>
public sealed record ComponentsMoving(
    [property: JsonPropertyName("moves")] IReadOnlyList<FileMoving> Moves,
    [property: JsonPropertyName("copies")] bool Copies);

/// <summary>What follows Razor components moved: the changes to files, by their paths before the move, with the text each was
/// worked out from; the uses left wrong; what a component names that the project it comes to does not reach; the lines of its
/// old folder's _Imports.razor a component now has itself; and what a person must be warned of.</summary>
public sealed record ComponentsFollow(
    [property: JsonPropertyName("changes")] IReadOnlyList<FileChange> Changes,
    [property: JsonPropertyName("texts")] IReadOnlyList<TextHeld> Texts,
    [property: JsonPropertyName("left")] IReadOnlyList<UseLeft> Left,
    [property: JsonPropertyName("lacks")] IReadOnlyList<ComponentLacks> Lacks,
    [property: JsonPropertyName("gave")] IReadOnlyList<ImportsGave> Gave,
    [property: JsonPropertyName("warned")] IReadOnlyList<UseLeft> Warned)
{
    public static readonly ComponentsFollow Nothing = new([], [], [], [], [], []);
}

/// <summary>A component given lines its old folder's _Imports.razor gave it, each as written.</summary>
public sealed record ImportsGave(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("lines")] IReadOnlyList<string> Lines);

/// <summary>A component moved to a project that does not reach types it names, by their names.</summary>
public sealed record ComponentLacks(
    [property: JsonPropertyName("component")] string Component,
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("names")] IReadOnlyList<string> Names);

/// <summary>A component whose <c>@code</c> goes to its code-behind: its Razor file, its text with the block out of it, and the
/// C# file Razor's server would make of the block.</summary>
public sealed record CodeToBehindAsked(
    [property: JsonPropertyName("razor")] string Razor,
    [property: JsonPropertyName("markup")] string Markup,
    [property: JsonPropertyName("code")] string Code);

/// <summary>A code-behind whose members go into its component's <c>@code</c>, by its path, and how the component's file is
/// indented.</summary>
public sealed record BehindToCodeAsked(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("indent")] IndentedBy Indent);

/// <summary>How a file is indented: the columns of a level, written as spaces or as tabs of a width.</summary>
public sealed record IndentedBy(
    [property: JsonPropertyName("size")] int Size,
    [property: JsonPropertyName("tabs")] bool Tabs,
    [property: JsonPropertyName("tabWidth")] int TabWidth)
{
    /// <summary>The whitespace that reaches a column, as the file writes it.</summary>
    public string Whitespace(int columns) => Tabs ? new string('\t', columns / TabWidth) + new string(' ', columns % TabWidth) : new string(' ', columns);

    /// <summary>The column whitespace of this file's reaches.</summary>
    public int WidthOf(string lead) => lead.Aggregate(0, (at, c) => c == '\t' ? (at / TabWidth + 1) * TabWidth : at + 1);

    /// <summary>The column whitespace of another file's reaches here, a tab of its being a level.</summary>
    public int LevelsOf(string lead) => lead.Sum(c => c == '\t' ? Size : 1);
}

/// <summary>A component's members moved: the files changed, or why not, and where the first of them is now.</summary>
public sealed record CodeMoved(
    [property: JsonPropertyName("made")] Refactored Made,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("at")] Place? At)
{
    public static CodeMoved Refused(Wording why) => new(new Refactored(why, []), null, null);
}
