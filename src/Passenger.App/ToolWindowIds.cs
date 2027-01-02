namespace Passenger.App;

/// <summary>Each tool window's id, named once: what its <see cref="Docking.ToolWindow"/> is made with, what shows, hides
/// and asks after it, and what the kept layout (layout.json) records it by, so a value here never changes.</summary>
[IdentifierHome]
public static class ToolWindowIds
{
    public const string Explorer = "explorer";
    public const string Structure = "structure";
    public const string SyntaxTree = "syntaxTree";
    public const string Bookmarks = "bookmarks";
    public const string Commit = "commit";
    public const string Run = "run";
    public const string Debug = "debug";
    public const string Tests = "tests";
    public const string Build = "build";
    public const string Problems = "problems";
    public const string Find = "find";
    public const string Git = "git";
    public const string NuGet = "nuget";
    public const string UnityPackages = "unityPackages";
    public const string Terminal = "terminal";
    public const string LocalHistory = "localHistory";
    public const string Containers = "containers";
    public const string Profiler = "profiler";
    public const string Hierarchy = "hierarchy";
    public const string Endpoints = "endpoints";
    public const string Requests = "requests";
    public const string LiveTree = "liveTree";
    public const string Game = "game";
    public const string Aspire = "aspire";
    public const string Migrations = "migrations";
    public const string StepLibrary = "stepLibrary";
    public const string Coverage = "coverage";
    public const string Modules = "modules";
    public const string IlViewer = "ilViewer";
    public const string Database = "database";
    public const string CodeQuality = "codeQuality";
    public const string Toolbox = "toolbox";
    public const string Properties = "properties";

    /// <summary>Every id above, which a theme's layout names windows by.</summary>
    public static IReadOnlySet<string> All { get; } = typeof(ToolWindowIds).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet(StringComparer.Ordinal);

    /// <summary>The windows an earlier version had that are tabs of another now, by the ids its layouts and themes name them
    /// by, each with the window that has it: the first of a window's stands for it where several could.</summary>
    public static IReadOnlyList<(string Former, string Now)> Joined { get; } =
        [("clones", CodeQuality), ("codeMetrics", CodeQuality), ("dependencyMap", CodeQuality)];
}
