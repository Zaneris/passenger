using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Options;
using Microsoft.CodeAnalysis.Tags;
using Microsoft.CodeAnalysis.Text;
using Passenger.Unity.Analyzers;

namespace Passenger.Roslyn.Extension;

/// <summary>Unity's messages in completion where a script declares a member (<see cref="UnityMessagePlaces"/>), each by its
/// name and parameters, ranked as the server's own items are, and written whole as chosen: its declaration, private unless
/// the file's style leaves the default out or a modifier was typed, with its body formatted as the file formats code and
/// the caret on its first line.</summary>
[ExportCompletionProvider(nameof(UnityMessageCompletion), LanguageNames.CSharp)]
[Shared]
internal sealed class UnityMessageCompletion : CompletionProvider
{
    private const string MessageKey = "UnityMessage";

    /// <summary>A body's statement standing for the caret while it is formatted, which no script holds.</summary>
    private const string Caret = "__PassengerCaret__();";

    /// <summary>Committed by Enter and Tab alone: a bracket typed after the name is the person's own.</summary>
    private static readonly CompletionItemRules Rules = CompletionItemRules.Default
        .WithCommitCharacterRules([CharacterSetModificationRule.Create(CharacterSetModificationKind.Replace)]);

    private static readonly ImmutableArray<string> Tags = [WellKnownTags.Method, WellKnownTags.Private];

    [ImportingConstructor]
    public UnityMessageCompletion()
    {
    }

    public override bool ShouldTriggerCompletion(SourceText text, int caretPosition, CompletionTrigger trigger, OptionSet options) =>
        trigger.Kind == CompletionTriggerKind.Invoke || trigger.Kind == CompletionTriggerKind.Insertion && SyntaxFacts.IsIdentifierStartCharacter(trigger.Character);

    public override async Task ProvideCompletionsAsync(CompletionContext context)
    {
        Document document = context.Document;
        CancellationToken cancel = context.CancellationToken;
        if (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root
            || await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } model
            || UnityMessagePlaces.At(root, model, context.Position, cancel) is not { } place)
        {
            return;
        }
        foreach (UnityScriptMessage message in place.Messages)
        {
            string shown = $"{message.Name}({string.Join(", ", message.Parameters.Select(p => $"{p.Type} {p.Name}"))})";
            context.AddItem(CompletionItem.Create(shown, filterText: message.Name, sortText: message.Name,
                properties: ImmutableDictionary<string, string>.Empty.Add(MessageKey, message.Name), tags: Tags, rules: Rules, isComplexTextEdit: true));
        }
    }

    public override Task<CompletionDescription?> GetDescriptionAsync(Document document, CompletionItem item, CancellationToken cancellationToken) =>
        Task.FromResult<CompletionDescription?>(CompletionDescription.FromText($"void {item.DisplayText}: a message Unity calls on the script by its name"));

    public override async Task<CompletionChange> GetChangeAsync(Document document, CompletionItem item, char? commitKey, CancellationToken cancellationToken)
    {
        SyntaxNode root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException($"{document.FilePath} has no syntax tree");
        SemanticModel model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException($"{document.FilePath} has no semantic model");
        if (UnityMessagePlaces.At(root, model, item.Span.End, cancellationToken) is not { } place
            || !item.TryGetProperty(MessageKey, out string? name) || place.Messages.FirstOrDefault(m => m.Name == name) is not { } message)
        {
            return CompletionChange.Create(new TextChange(item.Span, item.DisplayText));
        }
        SourceText text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        string declared = $"{UnityMessagePlaces.Signature(message, place, Access(document, root.SyntaxTree), model)}\n{{\n{Caret}\n}}";
        TextSpan replaced = TextSpan.FromBounds(place.Start, item.Span.End);
        Document written = document.WithText(text.WithChanges(new TextChange(replaced, declared)));
        Document formatted = await Formatter.FormatAsync(written, new TextSpan(place.Start, declared.Length), cancellationToken: cancellationToken).ConfigureAwait(false);
        SourceText after = await formatted.GetTextAsync(cancellationToken).ConfigureAwait(false);
        // The formatting's changes and the declaration as one change of the text as it was, the caret where its stand-in was.
        TextChange[] changes = [.. after.GetTextChanges(text)];
        int from = changes.Min(c => c.Span.Start);
        int to = changes.Max(c => c.Span.End);
        int grown = changes.Sum(c => (c.NewText?.Length ?? 0) - c.Span.Length);
        string made = after.ToString(TextSpan.FromBounds(from, to + grown));
        int caret = made.IndexOf(Caret, StringComparison.Ordinal);
        return CompletionChange.Create(new TextChange(TextSpan.FromBounds(from, to), made.Remove(caret, Caret.Length)), newPosition: from + caret);
    }

    /// <summary>The access a message is declared with where none is typed: private, or none where the file's style asks for
    /// no modifier that only says the default.</summary>
    private static string Access(Document document, SyntaxTree tree) =>
        document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GetOptions(tree).TryGetValue("dotnet_style_require_accessibility_modifiers", out string? style)
        && (style.StartsWith("never", StringComparison.Ordinal) || style.StartsWith("omit_if_default", StringComparison.Ordinal))
            ? string.Empty
            : "private";
}
