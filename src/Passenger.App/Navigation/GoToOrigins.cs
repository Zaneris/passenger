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
}
