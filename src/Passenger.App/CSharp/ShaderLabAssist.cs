using System.Globalization;
using Passenger.App.Unity;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>A Unity shader's ShaderLab as Unity reads it (<see cref="ShaderLabFile"/>): completion, asked by a key or typed, lists
/// the commands and blocks the block at the caret takes, a command's values after it, the property types at a property's type,
/// and the tags and their values inside a Tags block's quotes. The card beside each item and the hover card over each word
/// are one card (<see cref="Card"/>): how it is written as code and, for a command, the blocks it goes in. A block's kind is
/// the outline's (<see cref="ShaderLabOutline.KindOf"/>). Its programs' HLSL is left to HLSL's colours.</summary>
internal sealed partial class ShaderLabAssist(AssistContext context, CodeCompletion completion, CodeNavigation navigation) : LanguageAssist
{
    /// <summary>How a property is written, its type in place of <c>{0}</c> and its default in place of <c>{1}</c>.</summary>
    private const string PropertyForm = "_Name (\"Shown name\", {0}) = {1}";

    /// <summary>What each item's card shows, by the item.</summary>
    private readonly DescribedItems<Said> described = new(completion);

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
        if (await OvertakenAsync(context, shown, asked, cancel, trigger, incomplete) is { } answered)
        {
            return answered;
        }
        described.Show(Items(spot), listed => new CodeCompletion.Completion(listed, spot.Start, [], false) { Own = this });
        return true;
    }

    /// <summary>What completion offers at a spot, each with what its card shows.</summary>
    private static List<(CompletionItem Item, Said Said)> Items(ShaderLabSpot spot)
    {
        List<(CompletionItem, Said)> items = [];
        void Add(string label, CompletionItemKind kind, Words detail, Said said) =>
            items.Add((new CompletionItem { Label = label, Kind = kind, Said = detail, FilterText = label, SortText = string.Create(CultureInfo.InvariantCulture, $"{items.Count:D4}") }, said));
        switch (spot.Kind)
        {
            case ShaderLabSpotKind.Command:
                foreach (ShaderLabCommand command in ShaderLabCommands.All.Where(c => (c.Places & spot.Place) != 0 && !c.Legacy))
                {
                    Add(command.Name, KindOf(command), command.Shape switch
                    {
                        ShaderLabShape.Block or ShaderLabShape.Named => ShaderLabWords.BlockDetail,
                        ShaderLabShape.Program => ShaderLabWords.ProgramDetail,
                        _ => ShaderLabWords.CommandDetail,
                    }, new Said(command, null, null));
                }
                break;
            case ShaderLabSpotKind.Value when spot.Command is { } command:
                foreach (string value in command.Values)
                {
                    Add(value, CompletionItemKind.EnumMember, ShaderLabWords.ValueDetail, new Said(command, null, null));
                }
                break;
            case ShaderLabSpotKind.PropertyType:
                foreach (string type in ShaderLabCommands.PropertyTypes)
                {
                    Add(type, CompletionItemKind.TypeParameter, ShaderLabWords.PropertyTypeDetail, new Said(null, type, null));
                }
                break;
            case ShaderLabSpotKind.TagKey:
                foreach (ShaderLabTag tag in ShaderLabCommands.Tags)
                {
                    Add(tag.Key, CompletionItemKind.Property, ShaderLabWords.TagDetail, new Said(null, null, tag));
                }
                break;
            case ShaderLabSpotKind.TagValue when TagNamed(spot.Tag) is { } tag:
                foreach (string value in tag.Values)
                {
                    Add(value, CompletionItemKind.EnumMember, ShaderLabWords.ValueDetail, new Said(null, null, tag));
                }
                break;
        }
        return items;
    }

    /// <summary>A command's item kind: a block the outline shows by its kind there, any other a keyword.</summary>
    private static CompletionItemKind KindOf(ShaderLabCommand command) => ShaderLabOutline.KindOf(command.Name) switch
    {
        SymbolKind.Class => CompletionItemKind.Class,
        SymbolKind.Struct => CompletionItemKind.Struct,
        SymbolKind.Method => CompletionItemKind.Method,
        SymbolKind.Namespace => CompletionItemKind.Module,
        _ => CompletionItemKind.Keyword,
    };

    private static ShaderLabTag? TagNamed(string? key) => ShaderLabCommands.Tags.FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    /// <summary>The card of a command, a property type or a tag (a tag's value's too): how it is written, as code, a tag with
    /// the values it takes, and the blocks a command goes in. The list's card and the hover card both show it.</summary>
    private static void Card(IHoverCard card, Said said)
    {
        if (said.Command is { } command)
        {
            card.AddCode(Words.Code(command.Form), Language.ShaderLab);
            if (ShaderLabCommands.BlocksOf(command.Places) is { Count: > 0 } blocks)
            {
                card.AddText(ShaderLabWords.GoesIn(Plural.Either([.. blocks.Select(Words.Code)])));
            }
        }
        else if (said.Type is { } type)
        {
            string written = type.Equals("Range", StringComparison.OrdinalIgnoreCase) ? $"{type}(0, 1)" : type;
            card.AddCode(Words.Code(string.Format(CultureInfo.InvariantCulture, PropertyForm, written, ShaderLabCommands.DefaultOf(type))), Language.ShaderLab);
        }
        else if (said.Tag is { } tag)
        {
            card.AddCode(Words.Code($"\"{tag.Key}\" = \"{string.Join(" | ", tag.Values)}\""), Language.ShaderLab);
        }
    }

    /// <summary>The item written over what was typed from <paramref name="start"/> and the rest of its word after the caret, a
    /// block's or a program's with what closes it (<see cref="WriteBlock"/>).</summary>
    public override void Commit(CompletionItem item, int start)
    {
        int end = WordEnd(context.Editor.Document.Snapshot, context.Caret);
        if (!(described.TryGet(item, out Said? said) && said.Command is { } command && command.Name == item.Label && WriteBlock(command, start, end)))
        {
            WriteOver(context, item.Label, start, end);
        }
    }

    public override bool Describe(CompletionItem item, IHoverCard card)
    {
        if (!described.TryGet(item, out Said? said))
        {
            return false;
        }
        Card(card, said);
        return true;
    }

    /// <summary>The card of the word under the pointer: a command's (in its place or out of it), a value's command's, a property
    /// type's, a tag's or a tag's value's.</summary>
    public override async Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel)
    {
        if (!IsShaderLab(document))
        {
            return false;
        }
        TextSnapshot text = document.Text.Snapshot;
        Said? said = await BackgroundWork.Run(() => SaidAt(ShaderLabFile.Read(text.ToString()), text, offset), cancel);
        cancel.ThrowIfCancellationRequested();
        if (said is not null)
        {
            Card(card, said);
        }
        return true;
    }

    /// <summary>What the word an offset is in is to the file's reading; null for a word it reads as none of its own.</summary>
    private static Said? SaidAt(ShaderLabFile file, TextSnapshot text, int offset)
    {
        int start = offset;
        while (start > 0 && ShaderLabFile.IsWordChar(text[start - 1]))
        {
            start--;
        }
        int end = WordEnd(text, offset);
        if (end == start)
        {
            return null;
        }
        string word = text.GetText(start, end - start);
        ShaderLabSpot spot = file.SpotAt(start);
        return spot.Kind switch
        {
            ShaderLabSpotKind.Command when (ShaderLabCommands.In(word, spot.Place) ?? ShaderLabCommands.Named(word)) is { } command => new Said(command, null, null),
            ShaderLabSpotKind.Value when spot.Command is { } command => new Said(command, null, null),
            ShaderLabSpotKind.PropertyType when ShaderLabCommands.PropertyTypes.FirstOrDefault(t => t.Equals(word, StringComparison.OrdinalIgnoreCase)) is { } type =>
                new Said(null, type, null),
            ShaderLabSpotKind.TagKey when TagNamed(word) is { } tag => new Said(null, null, tag),
            ShaderLabSpotKind.TagValue when TagNamed(spot.Tag) is { } tag => new Said(null, null, tag),
            _ => null,
        };
    }

    private static int WordEnd(TextSnapshot text, int offset)
    {
        int end = offset;
        while (end < text.Length && ShaderLabFile.IsWordChar(text[end]))
        {
            end++;
        }
        return end;
    }

    /// <summary>What a card shows: a command, a property type, or a tag with every value it takes, a value's own card its key's.</summary>
    private sealed record Said(ShaderLabCommand? Command, string? Type, ShaderLabTag? Tag);
}
