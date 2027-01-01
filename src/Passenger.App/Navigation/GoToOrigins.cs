using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Navigation;

/// <summary>Where an entry a Go to list offers comes from (<see cref="CodeOrigin"/>), one way for every list: a file of a
/// package folder a project's evaluation names is a package's; a source generator's document, or a file in a build's output
/// under the open folder, generated; any other the person's own.</summary>
public static class GoToOrigins
{
    /// <summary>A file's origin, by its canonical path; <paramref name="generated"/> for a source generator's document.</summary>
    public static CodeOrigin Of(string path, string? root, bool generated = false) =>
        PackageFolders.Holds(path) ? CodeOrigin.Package
        : generated || root is { Length: > 0 } && PathNames.IsUnder(path, root) && IgnoredFolders.InBuildOutput(path, root) ? CodeOrigin.Generated
        : CodeOrigin.Own;

    /// <summary>A workspace symbol's origin, by its document.</summary>
    public static CodeOrigin Of(Lsp.SymbolInformation symbol, string? root) => Lsp.WorkspaceSymbols.Generated(symbol)
        ? CodeOrigin.Generated
        : Of(Lsp.DocumentUris.ToPath(symbol.Location.Uri), root);

    /// <summary>What a row of a symbol's kind is among those ranked alike: a type, a file (<see cref="SymbolRow.FileKind"/>)
    /// or a member.</summary>
    public static GoToKind KindOf(Lsp.SymbolKind kind) => kind switch
    {
        Lsp.SymbolKind.Class or Lsp.SymbolKind.Enum or Lsp.SymbolKind.Interface or Lsp.SymbolKind.Struct => GoToKind.Type,
        SymbolRow.FileKind => GoToKind.File,
        _ => GoToKind.Member,
    };

    /// <summary>Where the server puts a workspace symbol.</summary>
    public static GoToPlace PlaceOf(Lsp.SymbolInformation symbol) =>
        new(symbol.Location.Uri, symbol.Location.Range.Start.Line, symbol.Location.Range.Start.Character);

    /// <summary>The symbols a query found in the one order of Go to Symbol, Search Everywhere and an agent's code_find_symbol, each
    /// with its rank.</summary>
    public static IEnumerable<(Lsp.SymbolInformation Symbol, GoToRank? Rank)> Ordered(IEnumerable<Lsp.SymbolInformation> found, string query, string? root) =>
        GoToRank.Ordered(found.Select(symbol => (Symbol: symbol, Rank: GoToRank.OfName(query, symbol.Name, Of(symbol, root)))), s => s.Rank, s => KindOf(s.Symbol.Kind), s => PlaceOf(s.Symbol));
}
