using Microsoft.CodeAnalysis;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Debugger;

/// <summary>The runtime of the program debugged, told by what it was reached through: .NET's, by dbgshim or a device's relay,
/// or .NET Framework's, which the metahost Windows carries names by its version (<see cref="FrameworkDebugging"/>). Whatever
/// the two do otherwise is a member here, asked where it matters: never a module's name, nor the framework a project
/// names.</summary>
internal sealed record DebuggedRuntime
{
    /// <summary>.NET's own runtime.</summary>
    public static DebuggedRuntime Dotnet { get; } = new();

    /// <summary>.NET Framework's, of the version the metahost gives (v4.0.30319).</summary>
    public static DebuggedRuntime NetFramework(string version) => new() { FrameworkVersion = version };

    /// <summary>The version of .NET Framework's runtime; null for .NET's.</summary>
    public string? FrameworkVersion { get; private init; }

    private bool IsFramework => FrameworkVersion is not null;

    /// <summary>The module that defines the primitives, tasks and cultures.</summary>
    public string CoreLibrary => IsFramework ? "mscorlib.dll" : "System.Private.CoreLib.dll";

    /// <summary>The module System.Console is in.</summary>
    public string ConsoleLibrary => IsFramework ? CoreLibrary : "System.Console.dll";

    /// <summary>The assembly System.Linq's Enumerable is in, by its simple name.</summary>
    public string LinqAssembly => IsFramework ? "System.Core" : "System.Linq";

    /// <summary>What the program loads an assembly an expression lacks by: .NET Framework finds its own only by the whole
    /// identity, and has System.Linq's names in another.</summary>
    public string LoadedBy(AssemblyIdentity assembly) => !IsFramework ? assembly.Name
        : assembly.Name is "System.Linq" or "System.Core" ? "System.Core, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089"
        : assembly.GetDisplayName();

    /// <summary>Whether the code of an expression's lambdas is loaded into a load context of its own, let go of after it;
    /// without them it stays loaded in the program.</summary>
    public bool HasLoadContexts => !IsFramework;

    /// <summary>The modules its collections are compiled into.</summary>
    public IReadOnlyList<string> CollectionLibraries => IsFramework ? ["mscorlib.dll", "System.dll", "System.Core.dll"] : ["System.Private.CoreLib.dll", "System.Collections.dll"];

    /// <summary>How a Dictionary keeps its entries, or a HashSet its values.</summary>
    public EntriesLayout Entries(bool dictionary) => (IsFramework, dictionary) switch
    {
        (true, true) => new("entries", "count", "freeCount", null, "hashCode", 0, "value"),
        (true, false) => new("m_slots", "m_lastIndex", null, "m_count", "hashCode", 0, "value"),
        (false, true) => new("_entries", "_count", "_freeCount", null, "next", -1, "value"),
        (false, false) => new("_entries", "_count", "_freeCount", null, "Next", -1, "Value"),
    };

    /// <summary>Whether a Dictionary's own debugger view shows its entries by their keys: .NET Framework's lists
    /// KeyValuePairs, so Passenger reads the entries from what it stores instead.</summary>
    public bool ViewsEntriesByKey => !IsFramework;

    /// <summary>Whether an exception's trace and ToString are written as Passenger writes them from what it stores: .NET
    /// Framework writes async methods and inner exceptions otherwise, which only its own code gives.</summary>
    public bool WritesExceptionsAlike => !IsFramework;

    /// <summary>The field of CoreLib's own a value is held in, by .NET's name for it: .NET Framework names a
    /// culture's otherwise.</summary>
    public string Field(string dotnets) => !IsFramework ? dotnets : dotnets switch
    {
        "_name" => "m_name",
        "_cultureData" => "m_cultureData",
        _ => dotnets.TrimStart('_'),
    };

    /// <summary>The field of a Thread that holds the name the program gave it.</summary>
    public string ThreadName => IsFramework ? "m_Name" : "_name";

    /// <summary>The field of a Thread that holds the culture set for it; null where a static of CultureInfo's does.</summary>
    public string? ThreadCulture => IsFramework ? "m_CurrentCulture" : null;

    /// <summary>Why it watches no memory for a debugger's data breakpoints; null where it can.</summary>
    public Words? WatchesNoData => IsFramework ? DebuggerWords.NetFrameworkWatchesNoData : null;

    /// <summary>Why its programs' calls are not recorded; null where they can be.</summary>
    public Words? RecordsNoCalls => IsFramework ? DebuggerWords.RecorderNetFramework : null;

    /// <summary>The edits it takes as it runs where its CoreLib doesn't name them (MetadataUpdater), by .NET's names for them; null
    /// for .NET's, which does.</summary>
    public IReadOnlyList<string>? TakesEdits => !IsFramework ? null
        : ["Baseline", "AddMethodToExistingType", "AddStaticFieldToExistingType", "AddInstanceFieldToExistingType", "NewTypeDefinition"];

    /// <summary>Whether what the process is told only once it has announced itself (exceptions outside the user's code) is told
    /// then: a process its debugging interface started itself refuses it before.</summary>
    public bool TellsAtItsStart => IsFramework;
}

/// <summary>The fields a Dictionary or a HashSet keeps its entries in: the array, how many of its slots were ever used, and
/// how many of those are free, or how many are held; and an entry's own that tells a held one, at least
/// <paramref name="Least"/> there, and its value.</summary>
internal sealed record EntriesLayout(string Array, string Used, string? Free, string? Held, string Mark, int Least, string Value);
