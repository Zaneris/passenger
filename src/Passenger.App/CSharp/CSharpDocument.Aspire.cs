using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.Aspire;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>What an Aspire warning of a reference an AppHost lacks carries for its fix: the service and the resource, and
/// the AppHost of another language whose graph it was read by, which Passenger writes the reference into; null for a C#
/// AppHost's, which the extension writes.</summary>
internal sealed record AspireReferenceMark(string Service, string Resource, string? AppHost = null);

/// <summary>What an Aspire warning of a connection string no resource names carries for its fix: the name read and the
/// resources' names near it, nearest first (none where the name is not written plainly, so cannot be changed).</summary>
internal sealed record AspireConnectionMark(string Connection, IReadOnlyList<string> Near);

/// <summary>What an Aspire warning of a parameter with no value carries for its fix: its name and whether it is a secret.</summary>
internal sealed record AspireParameterMark(string Parameter, bool Secret);

public sealed partial class CSharpDocument
{
    private const string AspireDiagnosticSource = "Passenger.Aspire";

    /// <summary>What the file is to Aspire now: only an AppHost's and a service's ask Passenger's extension for its help.</summary>
    internal Aspire.AspireRole AspireRole => service.AspireRoleOf?.Invoke(document.Path) ?? Aspire.AspireRole.None;

    /// <summary>What the file was to Aspire as its last pull asked for Aspire's findings; null before one has.</summary>
    private Aspire.AspireRole? pulledAs;

    /// <summary>The AppHost it is a service of changed: its Aspire warnings go at once and the file's diagnostics are pulled again.</summary>
    internal void AspireChanged()
    {
        ClearAspireDiagnostics();
        Pull(pause);
    }

    /// <summary>The folder's projects as MSBuild evaluated them changed what the file is to Aspire since its last pull asked
    /// (its AppHost evaluated after the file was shown, a reference to its project added or taken out): pulled again as
    /// that role's, as an AppHost's edit pulls its services' files.</summary>
    internal void AspireRoleChanged()
    {
        if (pulledAs is { } asked && asked != AspireRole)
        {
            AspireChanged();
        }
    }

    /// <summary>The references the file's Aspire warnings say its AppHost lacks, on a server's line of the text as it stands
    /// (any line for null): each with the place it is warned at, the service and the resource, from which the WithReference
    /// fix is worked out as it is chosen.</summary>
    internal IReadOnlyList<(TextRange Range, string Service, string Resource, string? AppHost)> AspireMissingOn(int? line) =>
        [.. OwnOn<AspireReferenceMark>(AspireDiagnosticSource, line).Select(m => (m.Range, m.Data.Service, m.Data.Resource, m.Data.AppHost))];

    /// <summary>The connection strings the file's Aspire warnings say it reads by a name no resource of its AppHost has, on a
    /// server's line of the text as it stands (any line for null): each with where its name is, the name and the names of the
    /// AppHost's resources near it, nearest first (none where the name is not written plainly, so cannot be changed).</summary>
    internal IReadOnlyList<(TextRange Range, string Name, IReadOnlyList<string> Near)> AspireUnknownOn(int? line) =>
        [.. OwnOn<AspireConnectionMark>(AspireDiagnosticSource, line).Select(u => (u.Range, u.Data.Connection, u.Data.Near))];

    /// <summary>The parameters the file's Aspire warnings say have no value in its AppHost's configuration, on a server's line
    /// of the text as it stands (any line for null): each with where its name is, its name and whether it is a secret.</summary>
    internal IReadOnlyList<(TextRange Range, string Name, bool Secret)> AspireUnsetOn(int? line) =>
        [.. OwnOn<AspireParameterMark>(AspireDiagnosticSource, line).Select(p => (p.Range, p.Data.Parameter, p.Data.Secret))];

    /// <summary>An AppHost's parameters that take their value from its configuration alone and have none there (the settings
    /// files of the environments it runs in, its user secrets, as the editor has them when open), each a warning on its name;
    /// the files are read off the UI thread, values never.</summary>
    private async Task<IReadOnlyList<Diagnostic>> AspireUnsetParametersAsync(LspDocument lsp, CancellationToken cancel)
    {
        if (service.AspireAppHostOf?.Invoke(document.Path) is not { } host)
        {
            return [];
        }
        try
        {
            AspireParametersFound found = await lsp.ExtensionAsync<AspireParametersFound>(Handlers.AspireParameters, new AspireParametersRequest(), cancel);
            if (found.Parameters.Count == 0)
            {
                return [];
            }
            Editors.OpenTexts texts = service.OpenTexts();
            AspireParameter[] unset = await BackgroundWork.Run(() => found.Parameters.Where(p => !Aspire.AspireParameters.HasValue(host, p.Name, texts.Text)).ToArray());
            return [.. unset.Select(p =>
            {
                Words said = p.Secret ? AssistWords.ParameterUnsetSecret(Words.Verbatim(p.Name)) : AssistWords.ParameterUnsetSettings(Words.Verbatim(p.Name));
                return Own(AspireDiagnosticSource, said, new LspRange(new LspPosition(p.Start.Line, p.Start.Character), new LspPosition(p.End.Line, p.End.Character)),
                    new AspireParameterMark(p.Name, p.Secret));
            })];
        }
        catch (LanguageServerFailed)
        {
            return [];
        }
    }

    /// <summary>The names an AppHost's file adds resources by that Aspire refuses, each a warning on the name in the words of
    /// the check every AppHost's language takes.</summary>
    private static async Task<IReadOnlyList<Diagnostic>> AspireNameProblemsAsync(LspDocument lsp, CancellationToken cancel)
    {
        try
        {
            AspireNamesFound found = await lsp.ExtensionAsync<AspireNamesFound>(Handlers.AspireNames, new AspireNamesRequest(), cancel);
            return [.. found.Problems.Select(p => new Diagnostic
            {
                Range = new LspRange(new LspPosition(p.Start.Line, p.Start.Character), new LspPosition(p.End.Line, p.End.Character)),
                Severity = DiagnosticSeverity.Warning,
                Source = AspireDiagnosticSource,
                Message = p.Problem.Said.English,
                Worded = p.Problem.Said,
            })];
        }
        catch (LanguageServerFailed)
        {
            return [];
        }
    }

    private void ClearAspireDiagnostics()
    {
        if (diagnostics.Drop(d => d.Source == AspireDiagnosticSource, DiagnosticMarks.Marker) is { } markers)
        {
            document.Markers = markers;
            service.FileProblemsChanged(document);
        }
    }

    /// <summary>A service's Aspire warnings, by its C# AppHost's graph or the one its AppHost of another language gives it
    /// (<see cref="CSharpService.AspireGraphOf"/>): the references its AppHost lacks, said with the call that gives one in the
    /// AppHost's language, and the connection strings it reads by a name no resource has and nothing it runs with gives.</summary>
    private async Task<IReadOnlyList<Diagnostic>> AspireDiagnosticsAsync(LspDocument lsp, CancellationToken cancel)
    {
        try
        {
            AspireGivenGraph? given = service.AspireGraphOf is { } graphOf ? await graphOf(document.Path) : null;
            AspireHelp help = await lsp.ExtensionAsync<AspireHelp>(Handlers.AspireCodeHelp, new AspireHelpRequest(null, Given: given), cancel);
            Words call = Words.Verbatim(AppHostScripts.ReferenceCallOf(given?.AppHost));
            AspireUnknownConnection[] unknown = help.Unknown is { Count: > 0 } named ? await UngivenAsync(named) : [];
            return [.. unknown.Select(Unknown), .. help.Missing.Select(m => Own(AspireDiagnosticSource,
                AssistWords.AppHostLacksReference(service: Words.Verbatim(m.Service), resource: Words.Verbatim(m.Resource), call: call),
                new LspRange(new LspPosition(m.Start.Line, m.Start.Character), new LspPosition(m.End.Line, m.End.Character)),
                new AspireReferenceMark(m.Service, m.Resource, given?.AppHost)))];
        }
        catch (LanguageServerFailed)
        {
            return [];
        }
    }

    /// <summary>The connection strings read by a name no resource has that nothing the programs running the file's code run
    /// with gives either, read as its warnings of configuration keys read what gives one (<see cref="ConfiguredCode.Given"/>):
    /// their settings files, launch profiles, user secrets, compose files and AppHosts, the files open as they stand.</summary>
    private async Task<AspireUnknownConnection[]> UngivenAsync(IReadOnlyList<AspireUnknownConnection> named)
    {
        if (service.ConfiguredCodeOf?.Invoke(document.Path) is not { } code)
        {
            return [.. named];
        }
        Func<string, string?> text = service.OpenTexts().Text;
        return await BackgroundWork.Run(() =>
        {
            GivenKey[] given = [.. code.Given(text).Select(g => g.Given)];
            return named.Where(u => !ConfigurationFiles.Gives(given, $"ConnectionStrings:{u.Name}", section: false)).ToArray();
        });
    }

    /// <summary>The warning of a connection string a service reads by a name no resource of its AppHost has and nothing it
    /// runs with gives, with the declared names near it, which its fix changes it to (<see cref="Spelling.Near"/>).</summary>
    private static Diagnostic Unknown(AspireUnknownConnection read)
    {
        IReadOnlyList<string> near = Spelling.Near(read.Name, read.Declared);
        Words said = near.Count > 0 ? AssistWords.NoResourceNamedNear(Words.Verbatim(read.Name), Words.Verbatim(near[0])) : AssistWords.NoResourceNamed(Words.Verbatim(read.Name));
        return Own(AspireDiagnosticSource, said, new LspRange(new LspPosition(read.Start.Line, read.Start.Character), new LspPosition(read.End.Line, read.End.Character)),
            new AspireConnectionMark(read.Name, read.Exact ? near : []));
    }
}
