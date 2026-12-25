using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

internal static partial class ConfigurationSource
{
    private const string ConfigurationBuilder = "Microsoft.Extensions.Configuration.IConfigurationBuilder";

    /// <summary>What can give configuration in a document, by its syntax alone: a source added where the document names
    /// configuration, a loader called where it names an env file's, a setting or an environment variable set by its
    /// method's name, and an indexer written to with a string.</summary>
    private static IEnumerable<ExpressionSyntax> MayGive(SyntaxNode root)
    {
        List<ExpressionSyntax> given = [];
        List<ExpressionSyntax> adding = [];
        List<ExpressionSyntax> loading = [];
        bool configures = false;
        bool env = false;
        foreach (SyntaxNode node in root.DescendantNodes())
        {
            switch (node)
            {
                case InvocationExpressionSyntax call when CalledBy(call) is { } name:
                    if (name is "SetEnvironmentVariable" or "UseSetting" or "UseConfiguration")
                    {
                        given.Add(call);
                    }
                    else if (name.StartsWith("Add", StringComparison.Ordinal) || name == "Insert")
                    {
                        adding.Add(call);
                    }
                    else if (name.StartsWith("Load", StringComparison.Ordinal))
                    {
                        loading.Add(call);
                    }
                    break;
                case AssignmentExpressionSyntax { Left: ElementAccessExpressionSyntax { ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax literal }] } written }
                    when literal.IsKind(SyntaxKind.StringLiteralExpression):
                    given.Add(written);
                    break;
                case SimpleNameSyntax { Identifier.ValueText: { } identifier }:
                    configures |= identifier.Contains("Configuration", StringComparison.Ordinal);
                    env |= identifier.Contains("Env", StringComparison.Ordinal);
                    break;
            }
        }
        return [.. given, .. configures ? adding : [], .. env ? loading : []];
    }

    /// <summary>Whether what can give configuration (<see cref="MayGive"/>) does, as bound: a source on a configuration's
    /// builder other than user secrets and a JSON file read here, a loader of a library for .env files, a host's setting, an
    /// environment variable, or a key set on the configuration itself.</summary>
    private static bool Gives(ExpressionSyntax given, SemanticModel model, CancellationToken cancel)
    {
        ISymbol? symbol = model.GetSymbolInfo(given, cancel).Symbol;
        if (symbol is IPropertySymbol { IsIndexer: true } indexer)
        {
            return Is(indexer.ContainingType, Configuration);
        }
        if (given is not InvocationExpressionSyntax call || symbol is not IMethodSymbol method)
        {
            return false;
        }
        IMethodSymbol whole = method.ReducedFrom ?? method;
        string type = whole.ContainingType.ToDisplayString();
        return whole.Name switch
        {
            "SetEnvironmentVariable" => type == "System.Environment",
            "UseSetting" or "UseConfiguration" => type.StartsWith("Microsoft.AspNetCore.Hosting.", StringComparison.Ordinal),
            _ when whole.Name.StartsWith("Load", StringComparison.Ordinal) => whole.ContainingAssembly.Name.Contains("dotenv", StringComparison.OrdinalIgnoreCase)
                || whole.ContainingAssembly.Name.Contains("DotNetEnv", StringComparison.OrdinalIgnoreCase),
            "AddUserSecrets" => false,
            "AddJsonFile" when type == JsonFiles => whole.Parameters.Any(p => p.Name == "provider") || Argument(call, method, "path") is not { } named
                || FileWritten(named, model, cancel) is not { Length: > 0 } file || Path.GetDirectoryName(file)?.Contains('*', StringComparison.Ordinal) == true,
            // One added to the list of sources, or to the builder by itself or through an extension.
            _ => whole.ContainingType.TypeArguments is [{ } item] && item.ToDisplayString() == "Microsoft.Extensions.Configuration.IConfigurationSource"
                || Is(whole.IsExtensionMethod ? whole.Parameters[0].Type : whole.ContainingType, ConfigurationBuilder),
        };
    }
}
