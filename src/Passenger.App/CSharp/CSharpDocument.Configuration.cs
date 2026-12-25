using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;
using static Microsoft.CodeAnalysis.CSharpExtensions;

namespace Passenger.App.CSharp;

/// <summary>What a warning of a configuration key nothing gives carries for its fix: the key and whether it is a secret's; for
/// a section, <paramref name="Names"/> is the object its fix adds, as JSON (<see cref="SettingsAssist.SectionOf"/>), none
/// where the code names nothing under it.</summary>
internal sealed record ConfigurationKeyMark(string Key, bool Secret, bool Section = false, string? Names = null);

public sealed partial class CSharpDocument
{
    private const string ConfigurationDiagnosticSource = "Passenger.Configuration";

    /// <summary>The names of configuration's API a file holds for its reads to be asked for: a cheap look at its text, so a
    /// file that reads none asks Passenger's extension nothing. A read's receiver declared in the file is configuration by
    /// one of these.</summary>
    private static readonly string[] ConfigurationWords = ["Configuration", "GetSection", "GetRequiredSection"];

    /// <summary>The calls a read of configuration is made with, by name, as the extension looks for them.</summary>
    private static readonly HashSet<string> ConfigurationCalls = new(StringComparer.Ordinal)
    {
        "GetSection", "GetRequiredSection", "GetValue", "GetConnectionString", "Configure", "Bind", "BindConfiguration", "Get",
    };

    /// <summary>Whether the file may read a key nothing gives: its text names configuration's API, or a type it declares
    /// takes members from another file (a partial type's other parts, a base type) and reads as the API is read.</summary>
    internal bool MayReadConfiguration => Holds(ConfigurationWords) || ReadsThroughItsType();

    /// <summary>Whether a type the file declares can reach configuration by a member declared elsewhere, which its text then
    /// never names: one partial or deriving from another, holding a string indexer or a call of the API's names.</summary>
    private bool ReadsThroughItsType()
    {
        if (document.Syntax?.Current is not { } parsed)
        {
            return false;
        }
        IEnumerable<TypeDeclarationSyntax> types = parsed.Root
            .DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
            .OfType<TypeDeclarationSyntax>();
        return types.Any(type => (type.Modifiers.Any(SyntaxKind.PartialKeyword) || type.BaseList is not null) && type.Members.Any(ReadsAsConfiguration));

        static bool ReadsAsConfiguration(MemberDeclarationSyntax member) => member is not BaseTypeDeclarationSyntax && member.DescendantNodes().Any(node => node switch
        {
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: var name } } => ConfigurationCalls.Contains(name.Identifier.ValueText),
            InvocationExpressionSyntax { Expression: SimpleNameSyntax name } => ConfigurationCalls.Contains(name.Identifier.ValueText),
            ElementAccessExpressionSyntax access => access.ArgumentList.Arguments is [{ Expression: LiteralExpressionSyntax literal }]
                && literal.IsKind(SyntaxKind.StringLiteralExpression),
            _ => false,
        });
    }

    /// <summary>A settings file, user secrets or launch profile changed: pulled again when the file was warned of a key or of
    /// Aspire's, or may read a key, or is an AppHost's, whose parameters' values are read there.</summary>
    internal void ConfigurationChanged()
    {
        if (diagnostics.Placed.Any(d => d.Source is ConfigurationDiagnosticSource or AspireDiagnosticSource) || MayReadConfiguration
            || AspireRole == Aspire.AspireRole.AppHost)
        {
            Pull(TimeSpan.Zero);
        }
    }

    /// <summary>The keys the file's warnings say nothing gives, on a server's line of the text as it stands (any line for
    /// null): each with where it is read and what its fix is made from.</summary>
    internal IReadOnlyList<(TextRange Range, ConfigurationKeyMark Mark)> ConfigurationMissingOn(int? line) =>
        [.. OwnOn<ConfigurationKeyMark>(ConfigurationDiagnosticSource, line).Select(m => (m.Range, m.Data))];

    /// <summary>Whether a configuration key is a secret's by Passenger's one rule (<see cref="Containers.ContainerSecrets.Secret(string)"/>),
    /// its sections read as the words of one name (Payments:ApiKey as Payments_ApiKey).</summary>
    internal static bool SecretKey(string key) => Containers.ContainerSecrets.Secret(key.Replace(':', '_'));

    /// <summary>The file's reads of keys nothing the programs running its code run with gives (<see cref="ConfiguredCode"/>),
    /// each a warning on its key: a value read (an indexer, GetValue, GetConnectionString, a section's Value) with no
    /// default and its result never checked for null, or a section GetRequiredSection wants; but those
    /// <paramref name="beside"/> warns of and an Aspire service's connection strings. None where that code gives configuration
    /// its files do not show (<see cref="ConnectionReadsFound.Unseen"/>), which is asked only once a key is missing.</summary>
    internal async Task<IReadOnlyList<Diagnostic>> ConfigurationFindingsAsync(IReadOnlyList<Diagnostic> beside, CancellationToken cancel)
    {
        // Its types are read below, as soon as the file opens: its first parse is awaited, never waited for on the window's thread.
        if (document.Syntax is { } parsing)
        {
            await parsing.CurrentAsync();
        }
        if (service.Session is not { } roslyn || !MayReadConfiguration || service.ConfiguredCodeOf?.Invoke(document.Path) is not { } code)
        {
            return [];
        }
        ConnectionReadsFound found;
        try
        {
            found = await roslyn.ExtensionAsync<ConnectionReadsFound>(Handlers.ConnectionReads, new ConnectionReadsRequest([code.Project], Keys: true, File: document.Path), cancel);
        }
        catch (LanguageServerFailed)
        {
            return [];
        }
        bool aspire = AspireRole == Aspire.AspireRole.Service || code.Programs.Any(p => p.AppHostFolders.Count > 0);
        ConfigurationKey[] reads = [.. (found.Keys ?? [])
            .Where(k => !k.Guarded && k.Kind is ConfigurationKinds.Read or ConfigurationKinds.Section && k.Key.Length > 0 && k.At is not null && k.End is not null
                && k.Path is { } path && PathNames.Same(path, document.Path)
                && !(aspire && ConfigurationKeys.ConnectionStringOf(k.Key) is not null)
                && !beside.Any(d => d.Range.Start.Line == k.At.Line && d.Range.Start.Character <= k.End!.Character && k.At.Character <= d.Range.End.Character))
            // A required section's own read is the value's where both read the same string.
            .GroupBy(k => (k.At!.Line, k.At.Character)).Select(g => g.FirstOrDefault(k => k.Kind == ConfigurationKinds.Read) ?? g.First())];
        if (reads.Length == 0)
        {
            return [];
        }
        Func<string, string?> text = service.OpenTexts().Text;
        (IReadOnlyList<GivenKey> given, IReadOnlyList<string> environments) = await BackgroundWork.Run(() =>
            ((IReadOnlyList<GivenKey>)[.. code.Given(text).Select(g => g.Given)], code.Environments(text)));
        ConfigurationKey[] missing = [.. reads.Where(r => !ConfigurationFiles.Gives(given, r.Key, r.Kind == ConfigurationKinds.Section))];
        if (missing.Length == 0 || await SettingsAssist.WholeOfAsync(service, code, cancel) is not { Unseen: null or [] } whole)
        {
            return [];
        }
        Words sources = Plural.Either([.. Words.Names(AppSettingsFiles.Read(environments)), AssistWords.ALaunchProfile, AssistWords.UserSecretsOf(code.Programs.Count),
            AssistWords.ADotEnvFile, AssistWords.AComposeFile, AssistWords.AnAppHost]);
        return [.. missing.Select(r =>
        {
            bool section = r.Kind == ConfigurationKinds.Section;
            Words said = section ? AssistWords.ConfigurationSectionUngiven(code.Names, Words.Verbatim(r.Key), sources)
                : AssistWords.ConfigurationKeyUngiven(code.Names, Words.Verbatim(r.Key), sources);
            return Own(ConfigurationDiagnosticSource, said, new LspRange(new LspPosition(r.At!.Line, r.At.Character), new LspPosition(r.End!.Line, r.End.Character)),
                section ? new ConfigurationKeyMark(r.Key, false, Section: true, SettingsAssist.SectionOf(whole.Keys ?? [], r.Key)?.ToJsonString())
                    : new ConfigurationKeyMark(r.Key, SecretKey(r.Key)));
        })];
    }
}
