using System.Globalization;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>A Unity shader's ShaderLab as Unity reads it (<see cref="ShaderLabFile"/>): completion lists the commands and blocks
/// the block at the caret takes, a command's values after it, the property types at a property's type, and the tags and their
/// values inside a Tags block's quotes; the card beside each, and the hover card over a command, say how it is written and
/// the blocks it goes in. Its programs' HLSL is left to HLSL's colours.</summary>
internal sealed class ShaderLabAssist(AssistContext context, CodeCompletion completion) : LanguageAssist
{
    /// <summary>The words each item says beside the list, by the item.</summary>
    private readonly DescribedItems<Words> described = new(completion);

    private static bool IsShaderLab(OpenDocument? document) => document?.Language == Language.ShaderLab;

    /// <summary>A name's first letter, or a tag's opening quote, opens the list where the place offers anything.</summary>
    public override bool Typed(string text)
    {
        if (!IsShaderLab(context.Editors.Active))
        {
            return false;
        }
        int caret = context.Caret;
        char last = text[^1];
        if ((context.StartsName(last, caret) || last == '"')
            && ShaderLabFile.Read(context.Editor.Document.Snapshot.ToString()).SpotAt(caret).Kind != ShaderLabSpotKind.None)
        {
            IdeErrors.Observe(completion.Start(null));
        }
        return true;
    }

    public override async Task<bool> CompleteAsync(string? trigger, bool incomplete)
    {
        if (context.Editors.Active is not { } shown || !IsShaderLab(shown))
        {
            return false;
        }
        CancellationTokenSource cancel = completion.Asking();
        TextSnapshot asked = shown.Text.Snapshot;
        int caret = context.Caret;
        ShaderLabSpot spot = await BackgroundWork.Run(() => ShaderLabFile.Read(asked.ToString()).SpotAt(caret));
        if (cancel.IsCancellationRequested || context.Editors.Active != shown || shown.Text.Snapshot != asked)
        {
            return true;
        }
        described.Show(Items(spot), listed => new CodeCompletion.Completion(listed, spot.Start, [], false) { Own = this });
        return true;
    }

    /// <summary>What completion offers at a spot, each with the words beside the list.</summary>
    private static List<(CompletionItem Item, Words Said)> Items(ShaderLabSpot spot)
    {
        List<(CompletionItem, Words)> items = [];
        void Add(string label, CompletionItemKind kind, Words detail, Words said) =>
            items.Add((new CompletionItem { Label = label, Kind = kind, Detail = detail.Shown, FilterText = label, SortText = string.Create(CultureInfo.InvariantCulture, $"{items.Count:D4}") }, said));
        switch (spot.Kind)
        {
            case ShaderLabSpotKind.Command:
                foreach (ShaderLabCommand command in ShaderLabCommands.All.Where(c => (c.Places & spot.Place) != 0))
                {
                    Add(command.Name, command.Shape is ShaderLabShape.Block or ShaderLabShape.Named ? CompletionItemKind.Module : CompletionItemKind.Keyword,
                        command.Shape switch
                        {
                            ShaderLabShape.Block or ShaderLabShape.Named => ShaderLabWords.BlockDetail,
                            ShaderLabShape.Program => ShaderLabWords.ProgramDetail,
                            _ => ShaderLabWords.CommandDetail,
                        }, Said(command));
                }
                break;
            case ShaderLabSpotKind.Value when spot.Command is { } command:
                foreach (string value in command.Values)
                {
                    Add(value, CompletionItemKind.EnumMember, ShaderLabWords.ValueDetail, Words.Code(command.Form));
                }
                break;
            case ShaderLabSpotKind.PropertyType:
                foreach (string type in ShaderLabCommands.PropertyTypes)
                {
                    Add(type, CompletionItemKind.TypeParameter, ShaderLabWords.PropertyTypeDetail, Words.Code("_Name (\"Shown name\", Type) = default"));
                }
                break;
            case ShaderLabSpotKind.TagKey:
                foreach (ShaderLabTag tag in ShaderLabCommands.Tags)
                {
                    Add(tag.Key, CompletionItemKind.Property, ShaderLabWords.TagDetail, Words.Code($"\"{tag.Key}\" = \"{string.Join(" | ", tag.Values)}\""));
                }
                break;
            case ShaderLabSpotKind.TagValue when ShaderLabCommands.Tags.FirstOrDefault(t => t.Key.Equals(spot.Tag, StringComparison.OrdinalIgnoreCase)) is { } tag:
                foreach (string value in tag.Values)
                {
                    Add(value, CompletionItemKind.EnumMember, ShaderLabWords.ValueDetail, Words.Code($"\"{tag.Key}\" = \"{value}\""));
                }
                break;
        }
        return items;
    }

    /// <summary>How a command is written, and the blocks it goes in where it goes in any.</summary>
    private static Words Said(ShaderLabCommand command) =>
        ShaderLabCommands.BlocksOf(command.Places) is { Count: > 0 } blocks
            ? Clauses.Below(Words.Code(command.Form), ShaderLabWords.GoesIn(Plural.Either([.. blocks.Select(Words.Code)])))
            : Words.Code(command.Form);

    /// <summary>The item written over what was typed from <paramref name="start"/> and the rest of its word after the caret.</summary>
    public override void Commit(CompletionItem item, int start)
    {
        TextSnapshot text = context.Editor.Document.Snapshot;
        int end = context.Caret;
        while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] == '_'))
        {
            end++;
        }
        WriteOver(context, item.Label, start, end);
    }

    public override Words? Describe(CompletionItem item) => described.TryGet(item, out Words? said) ? said : null;

    /// <summary>How a command under the pointer is written, and the blocks it goes in.</summary>
    public override async Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel)
    {
        if (!IsShaderLab(document))
        {
            return false;
        }
        TextSnapshot text = document.Text.Snapshot;
        ShaderLabCommand? command = await BackgroundWork.Run(() => CommandAt(ShaderLabFile.Read(text.ToString()), text, offset), cancel);
        cancel.ThrowIfCancellationRequested();
        if (command is not null)
        {
            card.AddCode(Words.Code(command.Form), Language.ShaderLab);
            if (ShaderLabCommands.BlocksOf(command.Places) is { Count: > 0 } blocks)
            {
                card.AddText(ShaderLabWords.GoesIn(Plural.Either([.. blocks.Select(Words.Code)])));
            }
        }
        return true;
    }

    /// <summary>The command whose word an offset is in, where the file reads the word as one; null elsewhere.</summary>
    private static ShaderLabCommand? CommandAt(ShaderLabFile file, TextSnapshot text, int offset)
    {
        int start = offset;
        while (start > 0 && (char.IsAsciiLetterOrDigit(text[start - 1]) || text[start - 1] == '_'))
        {
            start--;
        }
        int end = offset;
        while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] == '_'))
        {
            end++;
        }
        ShaderLabSpot spot = file.SpotAt(start);
        return end > start && spot.Kind == ShaderLabSpotKind.Command ? ShaderLabCommands.In(text.GetText(start, end - start), spot.Place) : null;
    }
}
