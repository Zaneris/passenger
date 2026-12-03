using Passenger.Languages.CSharp;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>The connection a context connects with, by its name in configuration (ConnectionStrings:NAME): where the code
/// has a design-time factory of the context (<c>IDesignTimeDbContextFactory&lt;ShopContext&gt;</c>), which dotnet ef makes it
/// by before any registration, the one that factory reads alone; else the one its registration in code reads
/// (<c>AddDbContext&lt;ShopContext&gt;(… GetConnectionString("Shop") …)</c>, through a local it is read into too, or an
/// Aspire integration's connection name), else the one the context reads itself, else the one configured under the
/// context's own name ("ShopContext" or "Shop"). Never the first one configured: where none of these tells, there is no
/// name.</summary>
public static class EfConnections
{
    /// <summary>The connection's name, and where it was told; null where nothing tells it.</summary>
    public static (string Name, string Told)? NameOf(string context, IEnumerable<(string Path, string Text)> code, CSharpParseOptions options, IReadOnlyList<string> configured)
    {
        List<SyntaxNode> roots = [.. code.Select(c => CSharpParsing.Parse(c.Text, options, c.Path).GetRoot())];
        if (Factory(context, roots) is { } factory)
        {
            return Read(factory, factory.SyntaxTree.GetRoot()) is { } read ? (read, $"its design-time factory, {factory.Identifier.ValueText}") : null;
        }
        foreach (SyntaxNode root in roots)
        {
            foreach (InvocationExpressionSyntax registration in root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => Registers(i, context)))
            {
                if ((Read(registration, root) ?? Named(registration)) is { } name)
                {
                    return (name, $"its registration in {Path.GetFileName(root.SyntaxTree.FilePath)}");
                }
            }
        }
        foreach (SyntaxNode root in roots)
        {
            foreach (ClassDeclarationSyntax declared in root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c => c.Identifier.ValueText == context))
            {
                if (Read(declared, root) is { } name)
                {
                    return (name, $"{context} itself");
                }
            }
        }
        string bare = Assumed(context);
        return configured.FirstOrDefault(c => c.Equals(context, StringComparison.OrdinalIgnoreCase) || c.Equals(bare, StringComparison.OrdinalIgnoreCase)) is { } own
            ? (own, "the configuration's name for it")
            : null;
    }

    /// <summary>The connection string a context's registration or the context itself writes whole, given to its provider
    /// (<c>options.UseSqlite("Data Source=shop.db")</c>); null where none is written.</summary>
    public static string? WrittenOf(string context, IEnumerable<(string Path, string Text)> code, CSharpParseOptions options) => WrittenIn(context, code, options)?.Value;

    /// <summary><see cref="WrittenOf"/>'s connection string, with the path of the code that writes it.</summary>
    public static (string Value, string File)? WrittenIn(string context, IEnumerable<(string Path, string Text)> code, CSharpParseOptions options)
    {
        List<SyntaxNode> roots = [.. code.Select(c => CSharpParsing.Parse(c.Text, options, c.Path).GetRoot())];
        IEnumerable<SyntaxNode> places = Factory(context, roots) is { } factory ? [factory] : roots.SelectMany(root => root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => Registers(i, context)).Cast<SyntaxNode>())
            .Concat(roots.SelectMany(root => root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c => c.Identifier.ValueText == context)));
        return places.SelectMany(place => place.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
            .Select(call => Written(call) is { } value ? (value, call.SyntaxTree.FilePath) : ((string, string)?)null).FirstOrDefault(found => found is not null);
    }

    /// <summary>The name of the code's design-time factory of a context, which dotnet ef makes the context by; null where it
    /// has none.</summary>
    public static string? FactoryOf(string context, IEnumerable<(string Path, string Text)> code, CSharpParseOptions options) =>
        Factory(context, [.. code.Select(c => CSharpParsing.Parse(c.Text, options, c.Path).GetRoot())])?.Identifier.ValueText;

    /// <summary>A class implementing <c>IDesignTimeDbContextFactory&lt;context&gt;</c>.</summary>
    private static ClassDeclarationSyntax? Factory(string context, IReadOnlyList<SyntaxNode> roots) =>
        roots.SelectMany(root => root.DescendantNodes().OfType<ClassDeclarationSyntax>()).FirstOrDefault(c => c.BaseList?.Types.Any(t => (t.Type switch
        {
            QualifiedNameSyntax { Right: GenericNameSyntax right } => right,
            GenericNameSyntax named => named,
            _ => null,
        }) is { Identifier.ValueText: "IDesignTimeDbContextFactory", TypeArgumentList.Arguments: [var type] } && Bare(type) == context) == true);

    /// <summary>A type's name without its namespace.</summary>
    private static string? Bare(TypeSyntax type) => type is QualifiedNameSyntax { Right.Identifier.ValueText: var right } ? right : (type as IdentifierNameSyntax)?.Identifier.ValueText;

    /// <summary>The connection string a provider's Use… call is given as a literal.</summary>
    private static string? Written(InvocationExpressionSyntax call) =>
        call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: var method } && method.StartsWith("Use", StringComparison.Ordinal)
        && call.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } given
        && given.Token.ValueText.Contains('=', StringComparison.Ordinal)
            ? given.Token.ValueText : null;

    /// <summary>The name a context's connection takes where nothing tells it: the context's name without "Context".</summary>
    public static string Assumed(string context) =>
        context.EndsWith("DbContext", StringComparison.Ordinal) && context.Length > 9 ? context[..^9]
        : context.EndsWith("Context", StringComparison.Ordinal) && context.Length > 7 ? context[..^7] : context;

    /// <summary>The names under ConnectionStrings in the settings files a project reads running in an environment, its
    /// appsettings.json's then the environment's, in order.</summary>
    public static IReadOnlyList<string> Configured(string folder, string environment)
    {
        List<string> names = [];
        foreach (string file in AppSettingsFiles.Read([environment]))
        {
            try
            {
                if (FileText.Load(Path.Combine(folder, file)) is not { } settings)
                {
                    continue;
                }
                using JsonDocument read = JsonDocument.Parse(settings.Text, LenientJson.Document);
                names.AddRange(JsonMembers.Properties(read.RootElement, "ConnectionStrings").Select(s => s.Name).Where(n => !names.Contains(n, StringComparer.OrdinalIgnoreCase)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                // A settings file that cannot be read names no connection.
            }
        }
        return names;
    }

    /// <summary>Whether a call registers the context: an Add… method given it as its one type argument.</summary>
    private static bool Registers(InvocationExpressionSyntax call, string context) =>
        (call.Expression switch
        {
            MemberAccessExpressionSyntax { Name: GenericNameSyntax named } => named,
            GenericNameSyntax named => named,
            _ => null,
        }) is { Identifier.ValueText: { } method, TypeArgumentList.Arguments: [var type] }
        && method.StartsWith("Add", StringComparison.Ordinal)
        && Bare(type) == context;

    /// <summary>The name a node's GetConnectionString("NAME") reads, directly or through a local or field read into it.</summary>
    private static string? Read(SyntaxNode node, SyntaxNode root)
    {
        if (node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Select(Literal).FirstOrDefault(n => n is not null) is { } direct)
        {
            return direct;
        }
        HashSet<string> used = [.. node.DescendantNodes().OfType<IdentifierNameSyntax>().Select(i => i.Identifier.ValueText)];
        return root.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .Where(v => used.Contains(v.Identifier.ValueText) && v.Initializer is not null)
            .SelectMany(v => v.Initializer!.DescendantNodes().OfType<InvocationExpressionSyntax>())
            .Select(Literal).FirstOrDefault(n => n is not null);
    }

    /// <summary>The literal name a GetConnectionString call reads; null for another call.</summary>
    private static string? Literal(InvocationExpressionSyntax call) =>
        call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetConnectionString" } or IdentifierNameSyntax { Identifier.ValueText: "GetConnectionString" }
        && call.ArgumentList.Arguments is [{ Expression: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } name }]
            ? name.Token.ValueText : null;

    /// <summary>The connection name an Aspire integration's registration gives (AddNpgsqlDbContext&lt;T&gt;("shop")).</summary>
    private static string? Named(InvocationExpressionSyntax registration) =>
        registration.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: var method }
        && method.EndsWith("DbContext", StringComparison.Ordinal) && method != "AddDbContext"
        && registration.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } name
            ? name.Token.ValueText : null;
}
