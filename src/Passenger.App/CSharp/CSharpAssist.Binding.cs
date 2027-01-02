using System.Globalization;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

internal sealed partial class CSharpAssist
{
    /// <summary>The model's property that the member at an offset holds the attributes of (<c>[MetadataType]</c>'s class); null for any other.</summary>
    internal async Task<NamedSymbol?> TwinModelAsync(LspDocument lsp, int offset) =>
        (await lsp.SymbolAtAsync(offset))?.Renamed is { Id: ['P' or 'F', ':', ..] id, Path: { } path } && context.CSharp?.Session is { IsLoaded: true } session ? await session.TwinModelAsync(path, id) : null;

    /// <summary>The edits of what names a property for ASP.NET's model binding as it is renamed: strings (<c>[Bind(Include = "Title,Price")]</c>)
    /// and the member that holds its attributes, with which of them stay as another class goes by them too; none for any other symbol. A server
    /// that fails to say fails the rename, which would leave them behind unsaid.</summary>
    internal async Task<(IReadOnlyList<PlacedEdits> Edits, Words? Left)> BoundRenameAsync(NamedSymbol symbol, string name)
    {
        if (symbol is not { Id: ['P' or 'F', ':', ..] id, Path: { } path } || context.CSharp?.Session is not { IsLoaded: true } session)
        {
            return ([], null);
        }
        BoundNamesFound found = await session.BoundNamesAsync(path, id);
        return ([.. found.Places.GroupBy(p => PathNames.Canonical(p.Path), PathNames.Comparer).Select(file => new PlacedEdits(file.Key,
            [.. file.Select(p => new LspTextEdit(new LspRange(new LspPosition(p.Start.Line, p.Start.Character), new LspPosition(p.End.Line, p.End.Character)), name.TrimStart('@')))]))],
            found.Left.Count == 0 ? null : AssistWords.BoundNameShared(name: Words.Verbatim(symbol.Name),
                places: Plural.Listed([.. found.Left.Select(l => Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(l.Place.Path)}:{l.Place.Start.Line + 1}")))]),
                models: Plural.Listed([.. found.Left.Select(l => l.Model).Distinct(StringComparer.Ordinal).Select(Words.Verbatim)])));
    }
}
