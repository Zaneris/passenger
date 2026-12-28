using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Database;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>DB Deck's engines, each one registration, and their catalog queries, including those several engines share.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed partial class DatabaseRulesTests
{
    [Fact]
    public void Sql_Server_is_asked_for_INFORMATION_SCHEMA_views_by_their_exact_names()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Regex view = new(@"\bINFORMATION_SCHEMA\s*\.\s*\w+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        List<string> found = [];
        foreach ((string relative, string file) in SourceFiles.CSharp())
        {
            string text = File.ReadAllText(file);
            if (!view.IsMatch(text))
            {
                continue;
            }
            SyntaxNode root = CSharpSyntaxTree.ParseText(text, cancellationToken: cancel).GetRoot(cancel);
            foreach (SyntaxToken token in root.DescendantTokens(node => !OtherEngine(node)))
            {
                foreach (Match match in view.Matches(token.ValueText))
                {
                    if (match.Value != match.Value.ToUpperInvariant())
                    {
                        found.Add($"{relative} (line {token.GetLocation().GetLineSpan().StartLinePosition.Line + 1}) {match.Value}");
                    }
                }
            }
        }
        Assert.True(found.Count == 0, "SQL Server cannot find these views under Turkish_CI_AS, where i and I differ, so each is written in capitals, "
            + $"or, where no SQL Server reads it, in another engine's class or a member {nameof(OtherEngine)} names:\n{string.Join('\n', found)}");
    }

    /// <summary>Whatever differs by kind of database is read off its engine (src/Passenger.App/Database/Engines), so one more
    /// engine is its class, its driver, notice and words: a kind named in a pattern, a case, a comparison or a table's key
    /// anywhere else fails here, naming its line; a kind named as a value (a connection made of it) passes.</summary>
    [Fact]
    public void Every_difference_between_database_kinds_is_its_engines()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        List<string> found = [];
        foreach ((string relative, string file) in SourceFiles.CSharp())
        {
            if (!relative.StartsWith("src/", StringComparison.Ordinal) || relative.StartsWith(Engines, StringComparison.Ordinal))
            {
                continue;
            }
            string text = File.ReadAllText(file);
            if (!text.Contains("DatabaseKind.", StringComparison.Ordinal))
            {
                continue;
            }
            SyntaxNode root = CSharpSyntaxTree.ParseText(text, cancellationToken: cancel).GetRoot(cancel);
            found.AddRange(root.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                .Where(named => named.Expression is IdentifierNameSyntax { Identifier.ValueText: "DatabaseKind" } && Branches(named))
                .Select(named => $"{relative} (line {named.GetLocation().GetLineSpan().StartLinePosition.Line + 1}) {named.Parent}"));
        }
        Assert.True(found.Count == 0, $"These branch on a kind of database outside its engine, so one more engine would need them changed too: read what differs "
            + $"off the kind's engine (DatabaseKind.Engine) in place of each:\n{string.Join('\n', found)}");
    }

    /// <summary>Several connections may have one name, so a connection's bare name is read only where it is made, kept, changed or
    /// looked for: anywhere else it is said by <see cref="DatabaseSource.Named"/>, told apart, chosen from a list by
    /// <see cref="DatabaseSource.Choice"/>, with its engine, and found by its id or through <see cref="ConnectionNames.By"/>.</summary>
    [Fact]
    public void A_connection_is_named_told_apart_and_never_looked_for_by_its_name_alone()
    {
        MethodInfo name = typeof(DatabaseSource).GetProperty(nameof(DatabaseSource.Name))!.GetMethod!;
        MethodInfo choice = typeof(DatabaseWords).GetMethod(nameof(DatabaseWords.ConnectionChoice))!;
        HashSet<string> reads =
        [
            "ConnectionNames.By", "ConnectionNames.ToldApart", "DatabaseConnectionDialog..ctor", "DatabaseController.Keep", "DatabaseController.OpenConsoleAsync",
            "DatabaseController.Replace", "DatabaseDdl.CopyOf", "DatabaseExplorer.Show", "MainWindow.RenameDatabaseConnectionAsync", "SqlConsole.IsNamedFor",
        ];
        List<string> found = [];
        foreach (Type type in typeof(DatabaseSource).Assembly.GetTypes().Where(t => BuiltCalls.Outermost(t) != typeof(DatabaseSource)))
        {
            foreach (MethodBase method in BuiltCalls.Declared(type))
            {
                foreach (MethodBase called in BuiltCalls.Of(method).Select(c => c.Called).Where(c => c.Equals(name) || c.Equals(choice)))
                {
                    // A lambda's and a state machine's code is that of the method it is written in, which their names hold.
                    string written = WrittenIn().Match(type.Name + "+" + method.Name) is { Success: true } of ? of.Groups[1].Value : method.Name;
                    string member = $"{BuiltCalls.Outermost(type).Name}.{written}";
                    if (called.Equals(choice) || !reads.Contains(member))
                    {
                        found.Add($"{member} calls {called.Name}");
                    }
                }
            }
        }
        Assert.True(found.Count == 0, $"These say or look for a database connection by its bare name, which another may have, so a statement may reach another database than the one named: "
            + $"say {nameof(DatabaseSource.Named)}, list {nameof(DatabaseSource.Choice)}, and find one by its id or {nameof(ConnectionNames)}.{nameof(ConnectionNames.By)}:\n{string.Join('\n', found.Distinct())}");
    }

    [GeneratedRegex(@"<(\.?\w+)>")]
    private static partial Regex WrittenIn();

    /// <summary>A connection's kept secret is read only where <see cref="LoginServers.Check"/> let its login go, or by what keeps it.</summary>
    [Fact]
    public void A_connections_kept_secret_is_read_only_once_its_login_belongs_where_it_goes()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string read = $"{nameof(Passenger.Core.SystemCredentials)}.{nameof(Passenger.Core.SystemCredentials.Read)}(";
        // Each asks whether one is kept, keeps one, or lays what is kept under what the person typed into the connection's own settings.
        HashSet<string> keeping = ["LoginServers.IsKept", "DatabaseController.KeepSecret", "DatabaseController.AsGiven", "DatabaseController.WithStored", "DatabaseConnectionDialog.DatabaseConnectionDialog"];
        List<string> found = [];
        foreach ((string relative, string file) in SourceFiles.CSharp())
        {
            string text = File.ReadAllText(file);
            if (!relative.StartsWith("src/Passenger.App/Database/", StringComparison.Ordinal) || !text.Contains(read, StringComparison.Ordinal))
            {
                continue;
            }
            foreach (InvocationExpressionSyntax call in CSharpSyntaxTree.ParseText(text, cancellationToken: cancel).GetRoot(cancel).DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Where(c => c.ToString().StartsWith(read, StringComparison.Ordinal) && c.ArgumentList.Arguments[0].ToString() is var service
                    && (service.StartsWith(nameof(DatabaseController), StringComparison.Ordinal) || Path.GetFileName(file).StartsWith(nameof(DatabaseController), StringComparison.Ordinal))))
            {
                MemberDeclarationSyntax member = call.Ancestors().OfType<MemberDeclarationSyntax>().First();
                string name = $"{call.Ancestors().OfType<TypeDeclarationSyntax>().First().Identifier.ValueText}."
                    + (member is MethodDeclarationSyntax method ? method.Identifier.ValueText : member is ConstructorDeclarationSyntax made ? made.Identifier.ValueText : member.Kind().ToString());
                bool checkedFirst = member.DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Any(c => c.Expression.ToString() == $"{nameof(LoginServers)}.{nameof(LoginServers.Check)}" && c.SpanStart < call.SpanStart);
                if (!checkedFirst && !keeping.Contains(name))
                {
                    found.Add($"{relative} (line {call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}) {name}");
                }
            }
        }
        Assert.True(found.Count == 0, $"A connection's kept password is read without {nameof(LoginServers)}.{nameof(LoginServers.Check)} before it, so a shared file may have it sent anywhere:\n{string.Join('\n', found)}");
    }

    /// <summary>Every kind has its engine, in <see cref="DatabaseKind"/>'s order, which kept connections and the connection
    /// dialog's list both name it by.</summary>
    [Fact]
    public void Every_database_kind_is_one_engine_in_its_place()
    {
        DatabaseKind[] kinds = Enum.GetValues<DatabaseKind>();
        Assert.Equal(kinds.Length, DatabaseEngines.All.Count);
        Assert.All(kinds, kind => Assert.Equal(kind, kind.Engine.Kind));
    }

    /// <summary>An agent's read leans on what each driver HeldReads names does with a text of two statements, proven in one
    /// version: its pin in Directory.Packages.props is that version, so a move of it proves it again first.</summary>
    [Fact]
    public void Every_driver_an_agents_read_leans_on_is_pinned_where_it_was_proven()
    {
        XDocument pins = XDocument.Load(Path.Combine(Debuggees.Root, "Directory.Packages.props"));
        Dictionary<string, string?> pinned = pins.Descendants("PackageVersion").Where(p => p.Attribute("Include") is not null)
            .ToDictionary(p => (string)p.Attribute("Include")!, p => (string?)p.Attribute("Version"), StringComparer.OrdinalIgnoreCase);
        Assert.All(Passenger.App.Mcp.HeldReads.Drivers, driver => Assert.True(pinned.GetValueOrDefault(driver.Key) == driver.Value,
            $"{driver.Key} is pinned at {pinned.GetValueOrDefault(driver.Key) ?? "nothing"}, and {driver.Value} is the one proven: prove how it sends a text with two statements "
            + "in it (an agent's read leans on it sending it whole, as one), then write its version in HeldReads.Drivers"));
    }

    private const string Engines = "src/Passenger.App/Database/Engines/";

    /// <summary>Whether a kind named here decides a branch: it stands in a pattern or a case, is compared, or keys a table.</summary>
    private static bool Branches(SyntaxNode named) => named.Ancestors().TakeWhile(node => node is ExpressionSyntax or PatternSyntax or CaseSwitchLabelSyntax
        or SwitchExpressionArmSyntax or SubpatternSyntax or PropertyPatternClauseSyntax or ImplicitElementAccessSyntax or BracketedArgumentListSyntax or ArgumentSyntax)
        .Any(node => node is PatternSyntax or CaseSwitchLabelSyntax or ImplicitElementAccessSyntax
            || node is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression });

    /// <summary>Whether no SQL Server reads what a node holds: another engine's class, an arm or section of a switch on another
    /// kind, a default arm of one with an arm for SQL Server, or a member only another engine's queries reach, each named here.</summary>
    private static bool OtherEngine(SyntaxNode node) => node switch
    {
        SwitchExpressionArmSyntax { Pattern: DiscardPatternSyntax, Parent: SwitchExpressionSyntax choice } => choice.Arms.Any(a => Names(a.Pattern) is true),
        SwitchExpressionArmSyntax arm => Names(arm.Pattern) is false,
        SwitchSectionSyntax { Labels: var labels } => labels.Count > 0 && labels.All(l => l is CaseSwitchLabelSyntax named && Names(named.Value) is false),
        ClassDeclarationSyntax engine => engine.Identifier.ValueText.EndsWith("Engine", StringComparison.Ordinal)
            && engine.Identifier.ValueText is not ("SqlServerEngine" or "SqlEngine" or "DatabaseEngine"),
        MethodDeclarationSyntax method => method.Identifier.ValueText is "AnalyticalSchemaAsync" or "MySqlAsync" or "ReadsExpressionsAsync" or "MySqlRoutinesAsync" or "MySqlSequencesAsync",
        VariableDeclaratorSyntax variable => variable.Identifier.ValueText == "MySqlExpressionIndexes",
        _ => false,
    };

    /// <summary>Whether a pattern or label naming kinds of database names SQL Server's; null for one naming no kind.</summary>
    private static bool? Names(SyntaxNode kinds) => kinds.ToString() is var written && written.Contains("DatabaseKind.", StringComparison.Ordinal)
        ? written.Contains("DatabaseKind.SqlServer", StringComparison.Ordinal) : null;
}
