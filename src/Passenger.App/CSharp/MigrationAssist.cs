using Microsoft.CodeAnalysis;
using Passenger.App.Editors;
using Passenger.App.Migrations;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>Go to Declaration in an EF Core migration, from a table or column its steps name to the entity or property
/// mapped to it, as the migration's designer file has the model; any other place there is C#'s.</summary>
internal sealed class MigrationAssist(AssistContext context, CodeNavigation navigation) : LanguageAssist
{
    public override Task<Action?> DefinitionAsync(int offset) => GoToDeclarationAsync(context, navigation, offset);

    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (EfMigrationFile.DesignerOf(document.Path) is not { } designer || document.Syntax is not { } syntax || context.CSharp?.Session is not { } session
            || await syntax.ParsedAsync(document.Text.Snapshot) is not { } parsed || EfEntities.NamedAt(parsed.Root, offset) is not (EfTable table, var column))
        {
            return null;
        }
        (string Entity, string? Property)? mapped = await BackgroundWork.Run(() =>
            EditorArea.ReadText(designer) is { } model ? EfEntities.Mapped(CSharpParsing.Parse(model).GetRoot(), table, column) : null);
        if (mapped is not (string entity, var property))
        {
            return null;
        }
        foreach (string name in property is null ? (string[])[entity] : [$"{entity}.{property}", entity])
        {
            SymbolsFound found = await session.SymbolsNamedAsync(name, 5);
            if (found.Symbols.FirstOrDefault(s => s.Path is not null && s.At is not null) is { Path: { } path, At: { } at })
            {
                LspPosition start = new(at.Line, at.Character);
                return new Declared([new LspLocation(DocumentUris.FromPath(path), new LspRange(start, start))], Refusals.NoDeclaration);
            }
        }
        return null;
    }
}
