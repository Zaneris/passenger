using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A C# file read for what modern .NET hasn't (<see cref="ICodeReading"/>): the types it uses that aren't in every
/// project there, the calls that fail there, the changes sure to keep a call working, and where the program begins.</summary>
public sealed record CodeRead(string Path)
{
    public IReadOnlyList<FrameworkUse> Uses { get; init; } = [];

    public IReadOnlyList<CodeNote> Notes { get; init; } = [];

    public IReadOnlyList<CodeFix> Fixes { get; init; } = [];

    /// <summary>Names it takes from Windows Forms by a using that WPF's own would answer to as well, said of a project that uses both.</summary>
    public IReadOnlyList<CodeNote> Shared { get; init; } = [];

    /// <summary>The usings of namespaces modern .NET hasn't in every project (<see cref="ModernTypes.IsAbsent"/>).</summary>
    public IReadOnlyList<AbsentUsing> Usings { get; init; } = [];

    /// <summary>Where a statement goes to run before all others of the program's Main, and the indent it takes; null in a file
    /// with none.</summary>
    public (int At, string Indent)? Entry { get; init; }

    /// <summary>Whether it asks for an encoding .NET Framework had and modern .NET has only once it is registered.</summary>
    public bool AsksCodePage { get; init; }
}

/// <summary>A type of .NET Framework's a file uses, at its line and column from 1, that modern .NET has elsewhere or not at all.</summary>
public sealed record FrameworkUse(string Namespace, string Name, TypePlace Place, int Line, int Column);

/// <summary>What a person has to look at in code, at its line and column from 1, with the words of the code it is about.</summary>
public sealed record CodeNote(int Line, int Column, string Named, Words What)
{
    /// <summary>Whether the code surely doesn't compile, rather than fail as it runs.</summary>
    public bool Breaks { get; init; }
}

/// <summary>A using of a namespace not in every project, its line from 1 and where its line stands in the text, and whether the
/// file names a type of it, or one of the same name.</summary>
public sealed record AbsentUsing(string Namespace, int Line, int Start, int Length, bool Named);

/// <summary>A change of code sure to keep it working as it did, one of a kind (<see cref="CodeFixes"/>).</summary>
public sealed record CodeFix(string Kind, int Start, int Length, string With);

/// <summary>The kinds of change code takes as it moves to modern .NET, by which a person leaves each out.</summary>
public static class CodeFixes
{
    /// <summary>Process.Start of a page or a document goes through Windows, as .NET Framework had it.</summary>
    public const string ProcessStart = "processStart";

    /// <summary>A using of a namespace modern .NET hasn't, which the file takes nothing from, goes.</summary>
    public const string Usings = "usings";

    /// <summary>The program registers the code pages it asks for.</summary>
    public const string CodePages = "codePages";

    /// <summary>A component's property says the designer saves it, which .NET Framework took for granted and Windows Forms on
    /// modern .NET doesn't build without (WFO1000).</summary>
    public const string DesignerSaves = "designerSaves";

    /// <summary>What such a property then says.</summary>
    public const string DesignerSavesMark = "DesignerSerializationVisibility.Visible";

    /// <summary>Forms keep the font they were laid out in.</summary>
    public const string DefaultFont = "defaultFont";
}

/// <summary>A class or other type the solution's code declares: the names it derives from, and whether one of them is a component of
/// .NET's own.</summary>
public sealed record DeclaredType(string Name, IReadOnlyList<string> Bases, bool Component);

/// <summary>What a file is read by: the .NET it is to compile on, its project's symbols, whether the project may
/// use WPF, and the names the solution's own types have, those that are components apart.</summary>
public sealed record CodeContext(ModernTypes There, IReadOnlyList<string> Symbols, IReadOnlySet<string> Declared, IReadOnlySet<string> Components)
{
    public bool Wpf { get; init; }

    /// <summary>The namespaces every file of the project names types of without a using of its own.</summary>
    public IReadOnlyList<string> Usings { get; init; } = [];

    /// <summary>What a solution's types make of these names: every one, and those that are components by themselves or by the
    /// solution's own types they derive from.</summary>
    public static (IReadOnlySet<string> Declared, IReadOnlySet<string> Components) Of(IReadOnlyCollection<DeclaredType> types)
    {
        HashSet<string> components = [.. types.Where(t => t.Component).Select(t => t.Name)];
        while (types.Where(t => !components.Contains(t.Name) && t.Bases.Any(components.Contains)).Select(t => t.Name).ToList() is { Count: > 0 } derived)
        {
            components.UnionWith(derived);
        }
        return (types.Select(t => t.Name).ToHashSet(), components);
    }
}

/// <summary>C# read by its syntax for a step (Passenger.Languages reads it).</summary>
public interface ICodeReading
{
    /// <summary>The types a file declares.</summary>
    /// <param name="usings">The project's own (<see cref="CodeContext.Usings"/>).</param>
    IReadOnlyList<DeclaredType> Declared(string text, IReadOnlyList<string> symbols, IReadOnlyList<string> usings, ModernTypes there);

    /// <summary>The namespaces a file uses for its whole project (global using).</summary>
    IReadOnlyList<string> GlobalUsings(string text);

    /// <summary>A file read; a name the solution declares is its own, never taken for .NET Framework's.</summary>
    CodeRead Read(string path, string text, CodeContext context);
}

/// <summary>What the package feeds say, for a step.</summary>
public interface IPackageLook
{
    /// <summary>A package's versions that may be chosen, newest first; none where no feed has it, null where none could say.</summary>
    Task<IReadOnlyList<string>?> VersionsAsync(string id, CancellationToken cancel);

    /// <summary>The target frameworks a version serves, as its feed or its folder says; null where neither does.</summary>
    Task<IReadOnlyList<string>?> FrameworksAsync(string id, string version, CancellationToken cancel);
}
