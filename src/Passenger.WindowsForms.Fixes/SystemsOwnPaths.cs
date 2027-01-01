using System;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Resources;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Simplification;

namespace Passenger.WindowsForms.Fixes;

/// <summary>What a path cut at <c>\\</c> by hand can become (PWF1301), with the same outcome on Windows: the file's name or the folder by .NET's own functions, where that
/// is what is cut out, or else a cut at the separator of the system the program runs on.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, LanguageNames.VisualBasic)]
[Shared]
public sealed class SystemsOwnPaths : CodeFixProvider
{
    private static readonly ResourceManager Names = new("Passenger.WindowsForms.Fixes.Titles", typeof(SystemsOwnPaths).Assembly);

    public override ImmutableArray<string> FixableDiagnosticIds => ["PWF1301"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SemanticModel? model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        SyntaxNode? root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(context.Span, getInnermostNodeForTie: true) is not { } at || model is null || Places.Asked(model, at, context.CancellationToken) is not IInvocationOperation { Instance: { } text } cut
            || model.Compilation.GetTypeByMetadataName("System.IO.Path") is not { } path)
        {
            return;
        }
        // One after a question mark (dialog?.FileName) can't be handed over by itself.
        bool isWhole = !Needed.IsBound(text);
        if (isWhole && Name(cut, text) is { } name)
        {
            Offer("Name", name.Syntax, made => made.InvocationExpression(made.MemberAccessExpression(Path(made), "GetFileName"), text.Syntax.WithoutTrivia()));
        }
        else if (isWhole && Folder(cut, text) is { } folder)
        {
            Offer("Folder", folder.Syntax, made => made.InvocationExpression(made.MemberAccessExpression(Path(made), "GetDirectoryName"), text.Syntax.WithoutTrivia()));
        }
        // Where a text is looked for in one of several ways, or among several, it stays a text.
        SyntaxNode[] signs = [.. cut.Arguments[0].Descendants().Where(each => each is ILiteralOperation { ConstantValue: { HasValue: true, Value: '\\' or "\\" } }).Select(each => each.Syntax)];
        bool isText = cut.Arguments.Length > 1 || signs.Any(each => each != cut.Arguments[0].Value.Syntax);
        if (signs.Length > 0)
        {
            Offer("Separator", cut.Arguments[0].Syntax, made => cut.Arguments[0].Syntax.ReplaceNodes(signs, (sign, _) =>
            {
                SyntaxNode separator = made.MemberAccessExpression(Path(made), "DirectorySeparatorChar");
                return model.GetConstantValue(sign).Value is string && isText ? made.InvocationExpression(made.MemberAccessExpression(separator, "ToString")) : separator;
            }));
        }

        SyntaxNode Path(SyntaxGenerator made) => made.TypeExpression(path).WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation);

        void Offer(string words, SyntaxNode old, Func<SyntaxGenerator, SyntaxNode> become) => context.RegisterCodeFix(CodeAction.Create(new LocalizableResourceString(words, Names, typeof(SystemsOwnPaths)).ToString(),
            _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(old, become(SyntaxGenerator.GetGenerator(context.Document)).WithTriviaFrom(old)))), equivalenceKey: words), context.Diagnostics);
    }

    /// <summary>What takes all after the last separator: <c>path.Substring(path.LastIndexOf('\\') + 1)</c>, <c>path.Remove(0, path.LastIndexOf('\\') + 1)</c> or <c>path.Split('\\').Last()</c>.</summary>
    private static IOperation? Name(IInvocationOperation cut, IOperation text) => !IsWhole(cut) ? null : cut.TargetMethod.Name == "Split" ? Holder(cut) is IInvocationOperation { TargetMethod.Name: "Last", Arguments.Length: 1 } last ? last : null
        : cut.TargetMethod.Name == "LastIndexOf" && Holder(cut) is IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, RightOperand.ConstantValue: { HasValue: true, Value: 1 } } after
            && Holder(after) is IInvocationOperation name && IsOf(name, text) && (name.TargetMethod.Name == "Substring" && name.Arguments.Length == 1 || name.TargetMethod.Name == "Remove" && IsFromStart(name)) ? name : null;

    /// <summary>What takes all before the last separator: <c>path.Substring(0, path.LastIndexOf('\\'))</c> or <c>path.Remove(path.LastIndexOf('\\'))</c>.</summary>
    private static IOperation? Folder(IInvocationOperation cut, IOperation text) => IsWhole(cut) && cut.TargetMethod.Name == "LastIndexOf" && Holder(cut) is IInvocationOperation folder && IsOf(folder, text)
        && (folder.TargetMethod.Name == "Remove" && folder.Arguments.Length == 1 || folder.TargetMethod.Name == "Substring" && IsFromStart(folder)) ? folder : null;

    /// <summary>Whether all of a text is looked through and all it is cut into is kept: no place to begin at, no count, and no parts left out, as an empty one behind a folder's last separator.</summary>
    private static bool IsWhole(IInvocationOperation cut) => cut.Arguments.Skip(1).All(each => each.Value.Type is { TypeKind: TypeKind.Enum, Name: var kind }
        && (kind != nameof(StringSplitOptions) || each.Value.ConstantValue is { HasValue: true, Value: (int)StringSplitOptions.None }));

    private static bool IsFromStart(IInvocationOperation call) => call.Arguments.Length == 2 && call.Arguments[0].Value.ConstantValue is { HasValue: true, Value: 0 };

    private static IOperation? Holder(IOperation value)
    {
        IOperation? each = value.Parent;
        while (each is IArgumentOperation or IConversionOperation or IParenthesizedOperation)
        {
            each = each.Parent;
        }
        return each;
    }

    /// <summary>Whether a text is cut by a place found in that very text.</summary>
    private static bool IsOf(IInvocationOperation call, IOperation text) => call.Instance is { } cut && cut.Syntax.IsEquivalentTo(text.Syntax, topLevel: false);
}
