using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Languages.CSharp;

/// <summary>The WPF theme a class's own code sets (its <c>ThemeMode</c>), read from its syntax, none of it run.</summary>
/// <param name="Mode">The one constant it sets: None, Light, Dark or System; null where it sets several, or one no reading tells.</param>
/// <param name="AfterXaml">Whether it is set once the class's XAML was read, so over what that asks for; set in the constructor
/// before InitializeComponent, the XAML's word comes after it.</param>
public sealed record ThemesSet(string? Mode, bool AfterXaml)
{
    private const string Property = "ThemeMode";

    private static readonly string[] Constants = ["None", "Light", "Dark", "System"];

    /// <summary>What a class sets in the files it is written in; null where it sets none.</summary>
    /// <param name="codes">The files' text.</param>
    /// <param name="name">The class's name, its namespace aside.</param>
    /// <param name="ofApplication">Whether the class is the application's, whose code may name itself Application.Current too.</param>
    public static ThemesSet? In(IEnumerable<string> codes, string name, bool ofApplication)
    {
        List<AssignmentExpressionSyntax> sets = [.. codes.Where(code => code.Contains(Property, StringComparison.Ordinal))
            .SelectMany(code => CSharpParsing.Parse(code).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
            .Where(type => type.Identifier.ValueText == name)
            .SelectMany(type => type.DescendantNodes(n => n == type || n is not TypeDeclarationSyntax).OfType<AssignmentExpressionSyntax>())
            .Where(set => set.IsKind(SyntaxKind.SimpleAssignmentExpression) && set.Parent is not InitializerExpressionSyntax && IsOwn(set.Left, ofApplication))];
        if (sets.Count == 0)
        {
            return null;
        }
        List<string?> modes = [.. sets.Select(set => ConstantOf(set.Right)).Distinct()];
        return new ThemesSet(modes is [{ } only] ? only : null, sets.Any(IsAfterXaml));
    }

    private static bool IsOwn(ExpressionSyntax set, bool ofApplication) => set switch
    {
        IdentifierNameSyntax { Identifier.ValueText: Property } => true,
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: Property } member => Bare(member.Expression) switch
        {
            ThisExpressionSyntax or BaseExpressionSyntax => true,
            IdentifierNameSyntax { Identifier.ValueText: "Current" } or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Current" } => ofApplication,
            _ => false,
        },
        _ => false,
    };

    /// <summary>An expression without what is only written round it: its parentheses, a cast, a '!'.</summary>
    private static ExpressionSyntax Bare(ExpressionSyntax of) => of switch
    {
        ParenthesizedExpressionSyntax inside => Bare(inside.Expression),
        CastExpressionSyntax cast => Bare(cast.Expression),
        PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } sure => Bare(sure.Operand),
        _ => of,
    };

    private static string? ConstantOf(ExpressionSyntax value) =>
        Bare(value) is MemberAccessExpressionSyntax { Name.Identifier.ValueText: { } mode, Expression: { } type } && Constants.Contains(mode)
        && type is IdentifierNameSyntax { Identifier.ValueText: Property } or MemberAccessExpressionSyntax { Name.Identifier.ValueText: Property } ? mode : null;

    /// <summary>Whether an assignment runs once the class's XAML was read: anywhere but in its constructor, or there in what runs
    /// later, or past InitializeComponent.</summary>
    private static bool IsAfterXaml(AssignmentExpressionSyntax set)
    {
        SyntaxNode? runs = set.Ancestors().FirstOrDefault(n => n is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax);
        return runs is not ConstructorDeclarationSyntax made || made.Initializer is { RawKind: (int)SyntaxKind.ThisConstructorInitializer }
            || made.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call => call.SpanStart < set.SpanStart
                && call.Expression is IdentifierNameSyntax { Identifier.ValueText: "InitializeComponent" } or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "InitializeComponent" });
    }
}
