using System.Collections.Frozen;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>The namespaces C# code is known to name, by which what its compiler and analyzers say is shown to the person with its types
/// written short (<see cref="ShortNames"/>), in the editor, its cards and Problems alike. What was said stays whole beside it
/// (<see cref="Marker.Message"/>, <see cref="Problem.Message"/>) for a copy, a filter and an agent. Never changed: one that
/// knows more is another (<see cref="With"/>), so marks drawn by it are drawn anew.</summary>
public sealed class KnownNamespaces
{
    public static KnownNamespaces None { get; } = new(FrozenSet<string>.Empty);

    private static readonly Lazy<Task<IReadOnlyList<string>>> OfRuntime = new(static () => BackgroundWork.Run(ReadRuntime));

    private readonly FrozenSet<string> names;

    private KnownNamespaces(FrozenSet<string> names)
    {
        this.names = names;
        Mark = (diagnostic, range) => DiagnosticMarks.Marker(diagnostic, range) is { } mark
            ? mark.Worded is null && Worded(diagnostic) is { } said ? mark with { Worded = said } : mark : null;
    }

    /// <summary>What a diagnostic of C# code draws as (<see cref="DiagnosticMarks.Marker"/>), one and the same while the names are.</summary>
    public Func<Diagnostic, TextRange, Marker?> Mark { get; }

    /// <summary>These and more, each with the namespaces it lies in; the very same where none is new.</summary>
    public KnownNamespaces With(IEnumerable<string> more)
    {
        HashSet<string> added = new(StringComparer.Ordinal);
        foreach (string name in more)
        {
            for (string held = name; held.Length > 0 && !names.Contains(held) && added.Add(held);)
            {
                held = held.LastIndexOf('.') is > 0 and int dot ? held[..dot] : string.Empty;
            }
        }
        return added.Count == 0 ? this : new KnownNamespaces(names.Concat(added).ToFrozenSet(StringComparer.Ordinal));
    }

    /// <summary>A compiler's or an analyzer's message with its types written short; null where nothing in it is.</summary>
    public Words? Short(string message) => ShortNames.Of(message, names.Contains) is string said && said != message ? Words.Verbatim(said) : null;

    /// <summary>What a diagnostic says to the person: Passenger's own words as they are, else the server's, short.</summary>
    public Words? Worded(Diagnostic diagnostic) => diagnostic.Worded ?? (IsOfNamespaces(diagnostic.Code) ? null : Short(MessageFlow.Of(diagnostic.Message)));

    /// <summary>Whether a problem is about a namespace and its folder: both it names are whole, the one expected known
    /// to no code yet.</summary>
    private static bool IsOfNamespaces(string? code) => code == RoslynNames.NamespaceOfFolder;

    /// <summary>A build's problem as it is shown: one of C# code with its types short, any other as it is.</summary>
    public Problem Told(Problem problem) =>
        problem.Worded is null or { IsVerbatim: true } && IsOfCode(problem) && !IsOfNamespaces(problem.Code) ? problem with { Worded = Short(problem.Message) } : problem;

    private static bool IsOfCode(Problem problem) => problem.Code is ['C', 'S', >= '0' and <= '9', ..]
        || RazorFiles.Is(problem.Path) || ".cs".Equals(Path.GetExtension(problem.Path), StringComparison.OrdinalIgnoreCase);

    /// <summary>The namespaces of the .NET Passenger runs on, which every project's code names, read once.</summary>
    public static Task<IReadOnlyList<string>> OfRuntimeAsync() => OfRuntime.Value;

    private static IReadOnlyList<string> ReadRuntime()
    {
        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (string assembly in StartupHooks.TrustedAssemblies().Where(a => IsNetsOwn(Path.GetFileName(a))))
        {
            try
            {
                using FileStream file = File.OpenRead(assembly);
                using PEReader image = new(file);
                if (!image.HasMetadata)
                {
                    continue;
                }
                MetadataReader read = image.GetMetadataReader();
                foreach (TypeDefinitionHandle handle in read.TypeDefinitions)
                {
                    TypeDefinition type = read.GetTypeDefinition(handle);
                    if ((type.Attributes & System.Reflection.TypeAttributes.VisibilityMask) == System.Reflection.TypeAttributes.Public && !type.Namespace.IsNil)
                    {
                        found.Add(read.GetString(type.Namespace));
                    }
                }
            }
            catch (Exception failed) when (failed is BadImageFormatException or IOException or UnauthorizedAccessException)
            {
                // Its names come with the first project's that is compiled.
            }
        }
        return [.. found];
    }

    private static bool IsNetsOwn(string file) => file.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
        || file.StartsWith("Microsoft.Extensions.", StringComparison.OrdinalIgnoreCase) || file.StartsWith("Microsoft.Win32.", StringComparison.OrdinalIgnoreCase);
}
