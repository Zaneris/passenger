using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

internal sealed partial class CSharpAssist
{
    /// <summary>The edits of the strings that name a property for ASP.NET's model binding (<c>[Bind(Include = "Title,Price")]</c>) as it is
    /// renamed; none for any other symbol. A server that fails to say fails the rename, which would leave them behind unsaid.</summary>
    internal async Task<IReadOnlyList<PlacedEdits>> BoundRenameAsync(NamedSymbol symbol, string name) =>
        symbol is not { Id: ['P', ':', ..] id, Path: { } path } || context.CSharp?.Session is not { IsLoaded: true } session ? []
            : [.. (await session.BoundNamesAsync(path, id)).GroupBy(p => PathNames.Canonical(p.Path), PathNames.Comparer).Select(file => new PlacedEdits(file.Key,
                [.. file.Select(p => new LspTextEdit(new LspRange(new LspPosition(p.Start.Line, p.Start.Character), new LspPosition(p.End.Line, p.End.Character)), name.TrimStart('@')))]))];
}
