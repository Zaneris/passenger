using System.Text.Json.Serialization;

namespace Passenger.Roslyn.Extension;

// The dependency map's messages to Passenger's extension in Roslyn's server, compiled into both.

/// <summary>A level of the dependency map asked for: the children of a node (<see cref="DependencyIds"/>), the solution's
/// projects for none, each multi-targeted project read in the framework chosen for it, by its file, and the folder's layer
/// rules its edges are judged by (none for a folder with none).</summary>
public sealed record DependenciesAsked(
    [property: JsonPropertyName("of")] string? Of,
    [property: JsonPropertyName("frameworks")] IReadOnlyDictionary<string, string> Frameworks,
    [property: JsonPropertyName("rules")] LayerRules? Rules = null);

/// <summary>A level of the map: its nodes, and what each of them depends on, every edge from one of them (or, for a type's
/// members, from the type itself) to the path of ids of what it depends on, from its project down as far as the level reads
/// (a namespace's level to namespaces, a type's and a member's to members).</summary>
public sealed record DependenciesFound(
    [property: JsonPropertyName("nodes")] IReadOnlyList<DependencyNode> Nodes,
    [property: JsonPropertyName("edges")] IReadOnlyList<DependencyEdge> Edges);

/// <summary>A node of the map: its id, its name as C# shows it, its kind (project, namespace, or a type's or member's as a
/// symbol's kind is named), where it is written (its first declaration's file and the server's line and character), and
/// whether it has a level below it.</summary>
public sealed record DependencyNode(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("at")] Place? At,
    [property: JsonPropertyName("expands")] bool Expands);

/// <summary>What one node depends on: the ids from the project down of what it uses, how many times by each kind
/// (<see cref="DependencyKinds"/>), and whether any of those uses breaks the layer rules asked with.</summary>
public sealed record DependencyEdge(
    [property: JsonPropertyName("from")] string From,
    [property: JsonPropertyName("to")] IReadOnlyList<string> To,
    [property: JsonPropertyName("kinds")] IReadOnlyDictionary<string, int> Kinds,
    [property: JsonPropertyName("broken")] bool Broken = false);

/// <summary>A place's node on the map asked for (<see cref="Caret"/>): the ids from the project down of the symbol at the
/// caret, else of the declaration around it, else of the document's first type; none in a document of no project's.</summary>
public sealed record DependencyPlace([property: JsonPropertyName("path")] IReadOnlyList<string> Path);

/// <summary>How one node depends on another, as an edge's kinds name it.</summary>
public static class DependencyKinds
{
    /// <summary>A project's reference to another.</summary>
    public const string References = "references";

    /// <summary>A class's or an interface's base.</summary>
    public const string Inherits = "inherits";

    /// <summary>An interface a class or struct implements.</summary>
    public const string Implements = "implements";

    /// <summary>A method or constructor called, an operator used.</summary>
    public const string Calls = "calls";

    /// <summary>A type a field, property or event is of.</summary>
    public const string FieldType = "fieldType";

    /// <summary>A type a method, constructor, indexer or delegate takes or returns.</summary>
    public const string ParameterType = "parameterType";

    /// <summary>An attribute a declaration carries.</summary>
    public const string Attribute = "attribute";

    /// <summary>Any other use: a field or property read or written, a type named in code, a method passed as a value.</summary>
    public const string Uses = "uses";

    /// <summary>Every kind, in the order the map offers them.</summary>
    public static readonly IReadOnlyList<string> All = [References, Inherits, Implements, Calls, FieldType, ParameterType, Attribute, Uses];
}

/// <summary>The ids of the map's nodes: a project by its file; a namespace, a type and a member each by its project's file
/// and its own name or documentation id, so a node is known again however the code was read.</summary>
public static class DependencyIds
{
    private const char Apart = '|';

    public static string Project(string path) => $"p{Apart}{path}";

    public static string Namespace(string project, string name) => $"n{Apart}{project}{Apart}{name}";

    public static string Type(string project, string id) => $"t{Apart}{project}{Apart}{id}";

    public static string Member(string project, string id) => $"m{Apart}{project}{Apart}{id}";

    /// <summary>An id's level (0 a project's, 1 a namespace's, 2 a type's, 3 a member's), its project's file and its own part
    /// (none for a project); null for no id of the map's.</summary>
    public static (int Level, string Project, string? Own)? Read(string id)
    {
        if (id.Length < 3 || id[1] != Apart || "pntm".IndexOf(id[0], StringComparison.Ordinal) is not (>= 0 and int level))
        {
            return null;
        }
        if (level == 0)
        {
            return (0, id[2..], null);
        }
        // A namespace's name and a documentation id hold no '|', where a file's path may: the own part follows the last.
        int apart = id.LastIndexOf(Apart);
        return apart < 2 ? null : (level, id[2..apart], id[(apart + 1)..]);
    }
}

/// <summary>A class diagram's types asked for (a view of the map, as a .cd file keeps it): each by the name the file writes
/// it with and the file it names, or by its map id, each multi-targeted project read in the framework chosen for it; and
/// the types deriving from one of them where <see cref="DerivedOf"/> names it.</summary>
public sealed record DiagramAsked(
    [property: JsonPropertyName("types")] IReadOnlyList<DiagramTypeAsked> Types,
    [property: JsonPropertyName("frameworks")] IReadOnlyDictionary<string, string> Frameworks,
    [property: JsonPropertyName("derivedOf")] string? DerivedOf = null);

/// <summary>A type of a diagram asked for: by its name as a .cd writes it (Shop.Orders.Order, Shop.Box&lt;T&gt;) and the file
/// the .cd names for it, by which one renamed or moved is still found; or by its node's id on the map.</summary>
public sealed record DiagramTypeAsked(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("file")] string? File = null,
    [property: JsonPropertyName("id")] string? Id = null);

/// <summary>A diagram's types as the code stands, one for each asked in its order, none where the code no longer declares it;
/// and the names of the types deriving from, or implementing, the one asked for.</summary>
public sealed record DiagramFound(
    [property: JsonPropertyName("types")] IReadOnlyList<DiagramType?> Types,
    [property: JsonPropertyName("derived")] IReadOnlyList<string> Derived);

/// <summary>A type as a diagram shows it: its name as a .cd writes it, its node's id on the map, its name as C# shows it, its
/// kind and access, where it is written and its file from its project's folder as a .cd names it, the names of its base
/// class and the interfaces it lists that the solution declares (the base first), and its members.</summary>
public sealed record DiagramType(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("shown")] string Shown,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("access")] string Access,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("at")] Place? At,
    [property: JsonPropertyName("file")] string? File,
    [property: JsonPropertyName("bases")] IReadOnlyList<string> Bases,
    [property: JsonPropertyName("members")] IReadOnlyList<DiagramMember> Members);

/// <summary>A member as a diagram lists it: its name as a .cd writes it, its node's id on the map, its name as C# lists it,
/// its kind and access, its type (a method's return type; none for a constructor or an enum's member), where it is
/// written, and, for a field or property, the name of a type of the solution's it holds, of several where it is a
/// collection of them.</summary>
public sealed record DiagramMember(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("shown")] string Shown,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("access")] string Access,
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("at")] Place? At,
    [property: JsonPropertyName("holds")] string? Holds = null,
    [property: JsonPropertyName("many")] bool Many = false);

/// <summary>What the code's uses of each other reach from a symbol, or from lines changed (<see cref="ReachFound"/>): the
/// callers as many <paramref name="Levels"/> up as asked, what it calls, and the tests by whatever way up, a test being a
/// method with one of the attributes of <paramref name="Tests"/> (their names, without "Attribute"; none looks for no
/// tests), until <paramref name="Enough"/> are found. It climbs no longer than <paramref name="Seconds"/>, and goes on from there as it is asked again, as what it read is kept.</summary>
public sealed record ReachAsked(
    [property: JsonPropertyName("of")] PathPlace? Of,
    [property: JsonPropertyName("changed")] IReadOnlyList<LinesTouched> Changed,
    [property: JsonPropertyName("levels")] int Levels,
    [property: JsonPropertyName("tests")] IReadOnlyList<string> Tests,
    [property: JsonPropertyName("seconds")] int Seconds,
    [property: JsonPropertyName("frameworks")] IReadOnlyDictionary<string, string> Frameworks,
    [property: JsonPropertyName("enough")] int Enough = int.MaxValue);

/// <summary>A place in a file, by its path.</summary>
public sealed record PathPlace([property: JsonPropertyName("path")] string Path, [property: JsonPropertyName("at")] Place At);

/// <summary>Lines of a file that changed, from the first to the last, from zero; where only lines went
/// (<paramref name="Gone"/>), the two lines they stood between.</summary>
public sealed record LinesTouched(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("first")] int First,
    [property: JsonPropertyName("last")] int Last,
    [property: JsonPropertyName("gone")] bool Gone = false);

/// <summary>What a symbol or a change reaches: the members it began from, each level's callers after those of the level
/// below, what those it began from call, and the tests, the nearest first. Where it stopped with more to climb,
/// <paramref name="Whole"/> is how many levels it climbed whole, as its time ran out (<paramref name="Timed"/>) or as there
/// were too many to go on.</summary>
public sealed record ReachFound(
    [property: JsonPropertyName("from")] IReadOnlyList<ReachedMember> From,
    [property: JsonPropertyName("callers")] IReadOnlyList<ReachedMember> Callers,
    [property: JsonPropertyName("calls")] IReadOnlyList<ReachedMember> Calls,
    [property: JsonPropertyName("tests")] IReadOnlyList<ReachedMember> Tests,
    [property: JsonPropertyName("whole")] int? Whole = null,
    [property: JsonPropertyName("timed")] bool Timed = false);

/// <summary>A type or member reached: its name with its type's, its kind, its file, where its name is written and its last
/// line; of a caller, where in it the one below is first used, how many times, how many levels up it is, and the names of
/// those between, the nearest to it first (the last of them the one begun from); of a test whose type runs none itself (an
/// abstract or generic one), the types deriving from it that run it; and the one between (<paramref name="By"/>) whose code
/// only hands the next one down on to run later, as a window's constructor does its actions, where there is one.</summary>
public sealed record ReachedMember(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("path")] string? Path,
    [property: JsonPropertyName("at")] Place At,
    [property: JsonPropertyName("end")] int End,
    [property: JsonPropertyName("use")] Place? Use = null,
    [property: JsonPropertyName("times")] int Times = 0,
    [property: JsonPropertyName("level")] int Level = 0,
    [property: JsonPropertyName("through")] IReadOnlyList<string>? Through = null,
    [property: JsonPropertyName("runsIn")] IReadOnlyList<string>? RunsIn = null,
    [property: JsonPropertyName("by")] string? By = null);
