using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>What of a Windows Forms app won't work on macOS or Linux, before it has the package it runs with there: told by the package's own analyzers, carried beside this
/// extension, over the projects as they are open, so what is said is what the app's build says once it has it.</summary>
public sealed class OffWindowsPlaces : IExtensionWorkspaceMessageHandler<OffWindowsAsked, OffWindowsFound>
{
    /// <summary>The longest code a place is named by.</summary>
    private const int Longest = 80;

    /// <summary>What the compiler says of a type or a namespace it doesn't find, as in a project whose packages aren't there: what the code asks of one is then not known.</summary>
    private static readonly HashSet<string> MissingTypes = ["CS0246", "CS0234", "CS0012", "CS1069"];

    private static readonly Lazy<ImmutableArray<DiagnosticAnalyzer>> Analyzers = new(() =>
    {
        Assembly own = typeof(OffWindowsPlaces).Assembly;
        Assembly carried = AssemblyLoadContext.GetLoadContext(own)!.LoadFromAssemblyPath(Path.Combine(Path.GetDirectoryName(own.Location)!, "Passenger.WindowsForms.Analyzers.dll"));
        return [.. carried.GetTypes().Where(type => type is { IsAbstract: false } && type.IsSubclassOf(typeof(DiagnosticAnalyzer))).Select(type => (DiagnosticAnalyzer)Activator.CreateInstance(type)!)];
    });

    public async Task<OffWindowsFound> ExecuteAsync(OffWindowsAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        CultureInfo language = CultureInfo.GetCultureInfo(message.Language);
        List<OffWindowsPlace> places = [];
        List<string> unread = [];
        HashSet<(string, int, string)> seen = [];
        foreach (string path in message.Projects.Distinct(PathNames.Comparer))
        {
            if (await CompiledAsync(context.Solution, path, cancellationToken).ConfigureAwait(false) is not (Project project, Compilation compilation))
            {
                unread.Add(path);
                continue;
            }
            if (compilation.GetDeclarationDiagnostics(cancellationToken).Any(each => MissingTypes.Contains(each.Id)))
            {
                unread.Add(path);
            }
            CompilationWithAnalyzers analyzed = compilation.WithAnalyzers(Analyzers.Value, new CompilationWithAnalyzersOptions(project.AnalyzerOptions, onAnalyzerException: null, concurrentAnalysis: true, logAnalyzerExecutionTime: false));
            foreach (Diagnostic found in await analyzed.GetAnalyzerDiagnosticsAsync(cancellationToken).ConfigureAwait(false))
            {
                // A file linked in several projects is told of once.
                if (found.Location is { IsInSource: true, SourceTree: { FilePath: { Length: > 0 } file } tree } at && seen.Add((file, at.SourceSpan.Start, found.Id)))
                {
                    LinePosition start = at.GetLineSpan().StartLinePosition;
                    string code = tree.GetText(cancellationToken).ToString(at.SourceSpan);
                    places.Add(new OffWindowsPlace(path, file, new Place(start.Line, start.Character), found.Id, code.Length > Longest || code.Contains('\n', StringComparison.Ordinal) ? null : code,
                        found.GetMessage(language), found.GetMessage(CultureInfo.InvariantCulture)));
                }
            }
        }
        return new OffWindowsFound([.. places.OrderBy(each => each.Path, StringComparer.Ordinal).ThenBy(each => each.At.Line).ThenBy(each => each.At.Character)], unread);
    }

    /// <summary>A project's code as it is built for Windows' desktop where it is built for several frameworks, else for its first.</summary>
    private static async Task<(Project, Compilation)?> CompiledAsync(Solution solution, string path, CancellationToken cancel)
    {
        (Project, Compilation)? first = null;
        foreach (Project project in solution.Projects.Where(each => each.FilePath is { } file && PathNames.Same(file, path)))
        {
            if (await project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation)
            {
                continue;
            }
            if (compilation.GetTypeByMetadataName("System.Windows.Forms.Control") is not null)
            {
                return (project, compilation);
            }
            first ??= (project, compilation);
        }
        return first;
    }
}
