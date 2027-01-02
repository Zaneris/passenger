namespace Passenger.Xaml.Pages;

/// <summary>The directives ASP.NET reads and the attributes each takes, with the values of those that take one of a few. A page's
/// class adds its own properties to its Page or Control directive's, so an attribute not listed is none known here, never wrong.</summary>
public static class PageDirectives
{
    private static readonly string[] Bools = ["true", "false"];
    private static readonly string[] Languages = ["C#", "VB"];
    private static readonly string[] SessionStates = ["true", "false", "ReadOnly"];

    /// <summary>What a control's directive takes, which a page's and a master page's take too.</summary>
    private static readonly (string Name, string[] Values)[] Shared =
    [
        ("Language", Languages), ("AutoEventWireup", Bools), ("CodeBehind", []), ("CodeFile", []), ("CodeFileBaseClass", []), ("Inherits", []), ("ClassName", []), ("ClientIDMode", ["AutoID", "Inherit", "Predictable", "Static"]),
        ("CompilationMode", ["Always", "Auto", "Never"]), ("CompilerOptions", []), ("Debug", Bools), ("Description", []), ("EnableTheming", Bools), ("EnableViewState", Bools), ("Explicit", Bools),
        ("LinePragmas", Bools), ("Src", []), ("Strict", Bools), ("TargetSchema", []), ("ViewStateMode", ["Disabled", "Enabled", "Inherit"]), ("WarningLevel", ["0", "1", "2", "3", "4"]),
    ];

    private static readonly (string Name, string[] Values)[] OfHandler = [("Class", []), ("Language", Languages), ("CodeBehind", []), ("Debug", Bools), ("WarningLevel", ["0", "1", "2", "3", "4"]), ("CompilerOptions", [])];

    /// <summary>Each directive by its name, with what it takes, and whether it says what the file is.</summary>
    private static readonly (string Name, bool Main, (string Name, string[] Values)[] Takes)[] All =
    [
        ("Page", true, [.. Shared, ("Async", Bools), ("AsyncTimeout", []), ("AspCompat", Bools), ("Buffer", Bools), ("CodePage", []), ("ContentType", []), ("Culture", []), ("EnableEventValidation", Bools),
            ("EnableSessionState", SessionStates), ("EnableViewStateMac", Bools), ("ErrorPage", []), ("LCID", []), ("MaintainScrollPositionOnPostback", Bools), ("MasterPageFile", []), ("MetaDescription", []), ("MetaKeywords", []),
            ("ResponseEncoding", []), ("SmartNavigation", Bools), ("StyleSheetTheme", []), ("Theme", []), ("Title", []), ("Trace", Bools), ("TraceMode", ["SortByTime", "SortByCategory"]),
            ("Transaction", ["Disabled", "NotSupported", "Supported", "Required", "RequiresNew"]), ("UICulture", []), ("UnobtrusiveValidationMode", ["None", "WebForms"]), ("ValidateRequest", Bools),
            ("ViewStateEncryptionMode", ["Auto", "Always", "Never"])]),
        ("Control", true, Shared),
        ("Master", true, [.. Shared, ("MasterPageFile", [])]),
        ("Application", true, [("CodeBehind", []), ("Inherits", []), ("Language", Languages), ("Description", []), ("Src", [])]),
        ("WebHandler", true, OfHandler),
        ("WebService", true, OfHandler),
        ("ServiceHost", true, [("Service", []), ("Factory", []), ("Language", Languages), ("CodeBehind", []), ("Debug", Bools), ("WarningLevel", ["0", "1", "2", "3", "4"]), ("CompilerOptions", [])]),
        ("Register", false, [("TagPrefix", []), ("TagName", []), ("Src", []), ("Namespace", []), ("Assembly", [])]),
        ("Import", false, [("Namespace", [])]),
        ("Assembly", false, [("Name", []), ("Src", [])]),
        ("Implements", false, [("Interface", [])]),
        ("Reference", false, [("Page", []), ("Control", []), ("VirtualPath", [])]),
        ("MasterType", false, [("VirtualPath", []), ("TypeName", [])]),
        ("PreviousPageType", false, [("VirtualPath", []), ("TypeName", [])]),
        ("OutputCache", false, [("Duration", []), ("VaryByParam", ["none", "*"]), ("Location", ["Any", "Client", "Downstream", "Server", "None", "ServerAndClient"]), ("CacheProfile", []), ("NoStore", Bools), ("Shared", Bools),
            ("SqlDependency", []), ("VaryByContentEncoding", []), ("VaryByControl", []), ("VaryByCustom", []), ("VaryByHeader", []), ("ProviderName", [])]),
    ];

    public static IReadOnlyList<string> Names { get; } = [.. All.Select(d => d.Name)];

    /// <summary>Whether a directive says what the file is, a file having one such at most.</summary>
    public static bool IsMain(string name) => All.Any(d => d.Main && d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static bool IsKnown(string name) => All.Any(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>What a directive takes, each attribute with the values it takes where they are a few; none of one not known.</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<string> Values)> TakenBy(string directive) =>
        [.. All.Where(d => d.Name.Equals(directive, StringComparison.OrdinalIgnoreCase)).SelectMany(d => d.Takes).Select(t => (t.Name, (IReadOnlyList<string>)t.Values))];
}
