namespace Passenger.App.CSharp;

/// <summary>The words Roslyn's language server gives the code actions and diagnostics Passenger's own actions run (Extract
/// Method's, Introduce Variable's, Optimize Imports' and the rest), by which they are found among all it offers: each
/// spelled once here, in English, so a server that words one otherwise is mended in one place. A title is matched only
/// through <see cref="ServerTitles"/>, which takes the server's own wording of it in the language it speaks.</summary>
internal static class RoslynNames
{
    /// <summary>Extract Method's action, the whole title.</summary>
    public const string ExtractMethod = "Extract method";

    /// <summary>How the server's own Extract Interface's title begins, its dialog's three dots after it.</summary>
    public const string ExtractInterface = "Extract interface";

    /// <summary>How Introduce Variable's actions begin: "Introduce local for 'x'" and "for all occurrences of 'x'".</summary>
    public const string IntroduceLocal = "Introduce local";

    /// <summary>How Inline's actions begin: Inline temporary variable, Inline 'Half(int value)'.</summary>
    public const string Inline = "Inline";

    /// <summary>The kind the server gives most of Inline's actions.</summary>
    public const string InlineKind = "refactor.inline";

    /// <summary>How Introduce Field's action for a field initializer's value begins.</summary>
    public const string IntroduceField = "Introduce field";

    /// <summary>How Introduce Field's action for a constant begins.</summary>
    public const string IntroduceConstant = "Introduce constant";

    /// <summary>How Introduce Parameter's actions begin.</summary>
    public const string IntroduceParameter = "Introduce parameter";

    /// <summary>How Encapsulate Field's actions begin.</summary>
    public const string EncapsulateField = "Encapsulate field";

    /// <summary>How the actions begin that leave a diagnostic unsaid: a suppression's, and those of its severity.</summary>
    public const string Suppress = "Suppress";

    public const string Configure = "Configure";

    /// <summary>What .NET's trim and AOT analyzers offer that leaves their warning unsaid, whatever it warns of still so.</summary>
    [VerbatimWords("the analyzers' own code action title, by which its action is found")]
    public const string SuppressTrimming = "Add UnconditionalSuppressMessage attribute to parent method";

    /// <summary>How the ones begin that hand the warning on to a member's callers.</summary>
    [VerbatimWords("the analyzers' own code action title, by which its action is found")]
    public const string Requires = "Add Requires";

    /// <summary>A fix-all's title around its fix's.</summary>
    [VerbatimWords("Roslyn's own code action title, by which its action is found")]
    public const string FixAll = "Fix All: {0}";

    /// <summary>The diagnostic of a using nothing needs.</summary>
    public const string UnnecessaryUsing = "IDE0005";

    /// <summary>A namespace that is not the one its file's folder asks for.</summary>
    public const string NamespaceOfFolder = "IDE0130";

    /// <summary>The compiler's warnings of a local never used and of a local function never called, which it gives no
    /// unnecessary tag.</summary>
    public static readonly IReadOnlyList<string> UnusedLocals = ["CS0168", "CS8321"];

    /// <summary>The compiler's error of a type every C# program is built on that no reference holds, and those a project with
    /// no reference assemblies at all lacks: a newer type an older framework never had (IsExternalInit) is none of them.</summary>
    public const string PredefinedTypeMissing = "CS0518";

    public static readonly IReadOnlyList<string> FoundationTypes = ["System.Object", "System.Void", "System.String", "System.Int32", "System.Boolean", "System.Enum", "System.MulticastDelegate"];

    /// <summary>The fix that removes the usings nothing needs, the whole title.</summary>
    [VerbatimWords("Roslyn's own code action title, by which its action is found")]
    public const string RemoveUnnecessaryUsings = "Remove unnecessary usings";

    /// <summary>The refactoring that names a file after its type, the whole title.</summary>
    [VerbatimWords("Roslyn's own code action title, by which its action is found")]
    public const string RenameFile = "Rename file to {0}";

    /// <summary>Sort Usings' action, the whole title.</summary>
    [VerbatimWords("Roslyn's own code action title, by which its action is found")]
    public const string SortUsings = "Sort Usings";

    /// <summary>How the actions that write code for a type begin, which Generate lists: constructors, equality, members,
    /// overrides, parameters and null checks.</summary>
    public static readonly IReadOnlyList<string> Generate = ["Generate", "Implement", "Override", "Add parameter", "Add null check", "Create and assign"];

    /// <summary>A symbol's container where it is in a type: "in Greeter (project Hello (net11.0))".</summary>
    public const string InProject = "in {0} (project {1})";

    /// <summary>A partial member's container: its type, then the file and project its part is in.</summary>
    public const string InFile = "in {0} ({1} - {2})";

    /// <summary>A type's container, which names its project alone: "project Hello (net11.0)".</summary>
    public const string Project = "project {0}";
}
