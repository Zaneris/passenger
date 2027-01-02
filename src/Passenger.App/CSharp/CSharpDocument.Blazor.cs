using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What a warning of a component not sent to the browser carries for its fix: the component, its file and the
/// client's project.</summary>
internal sealed record UnsentMark(string Component, string File, string Client);

/// <summary>What a warning of a service the browser's program does not register carries: the service, and where to register it.</summary>
internal sealed record UnregisteredMark(string Service, BlazorPlace Program);

/// <summary>What the mark of a parameter a component doesn't have carries: its name, how many characters all of it is, and the
/// parameter probably meant, if one is near.</summary>
internal sealed record StrangerMark(string Name, int Length, string? Meant);

/// <summary>What the mark of a form refused as it is sent carries: the attribute that names a form there, whether the form has a
/// name, another's, and one no form of the page has.</summary>
internal sealed record FormMark(string Attribute, bool Shared, string Free);

/// <summary>What the mark of a handler nothing runs carries: the mode that would run it, and the line its directive goes on.</summary>
internal sealed record StaticMark(string Mode, int Line);

/// <summary>A Razor component's mistakes of where it runs, which build and fail only as its page does.</summary>
public sealed partial class CSharpDocument
{
    public const string BlazorDiagnosticSource = "Passenger.Blazor";

    /// <summary>The component's mistakes Passenger's extension is sure of, for the code as the server holds it: a component run in
    /// the browser from a project not sent there and a service nothing registers there, each a warning, and an event's
    /// handler in a component nothing makes interactive, faded. Where it runs is told for the row above it
    /// (<see cref="CSharpService.ComponentPlaced"/>). None for any other file.</summary>
    internal async Task<IReadOnlyList<Diagnostic>> BlazorFindingsAsync(LspDocument lsp, CancellationToken cancel)
    {
        if (!lsp.IsRazor || !document.Path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }
        BlazorFound? found = await service.BlazorAsync(document.Path, cancel);
        if (cancel.IsCancellationRequested || found is null)
        {
            return [];
        }
        service.ComponentPlaced?.Invoke(document, found.Mode);
        List<Diagnostic> marks = [];
        foreach (BlazorNotSent unsent in found.NotSent)
        {
            Words said = AssistWords.ComponentNotSent(component: Words.Code(unsent.Component), project: Words.Verbatim(unsent.Project), client: Words.Verbatim(NameOf(unsent.Client)));
            LspRange range = Range(unsent.At, unsent.End);
            marks.Add(unsent.File is { } file
                ? Own(BlazorDiagnosticSource, said, range, new UnsentMark(unsent.Component, file, unsent.Client))
                : new Diagnostic { Range = range, Severity = DiagnosticSeverity.Warning, Source = BlazorDiagnosticSource, Message = said.English, Worded = said });
        }
        foreach (BlazorUnregistered lacks in found.Unregistered)
        {
            marks.Add(Own(BlazorDiagnosticSource, AssistWords.ServiceNotRegistered(client: Words.Verbatim(NameOf(lacks.Client)), program: Words.Verbatim(Path.GetFileName(lacks.Program.Path)),
                service: Words.Code(lacks.Service), kind: found.Page ? "page" : "component"), Range(lacks.At, lacks.End), new UnregisteredMark(lacks.Service, lacks.Program)));
        }
        foreach (BlazorDeadHandler dead in found.Dead)
        {
            Words said = dead.Route is { } route ? AssistWords.NothingInteractiveOn(Words.Verbatim(route)) : AssistWords.NothingInteractive;
            marks.Add(new Diagnostic
            {
                Range = Range(dead.At, dead.End),
                Severity = DiagnosticSeverity.Hint,
                Source = BlazorDiagnosticSource,
                Message = said.English,
                Worded = said,
                Tags = [DiagnosticTag.Unnecessary],
                Data = found.WouldRun is { } mode ? DataOf(new StaticMark(mode, found.Directives)) : null,
            });
        }
        foreach (BlazorStranger stranger in found.Strangers)
        {
            marks.Add(Own(BlazorDiagnosticSource, AssistWords.ParameterUnknown(component: Words.Code(stranger.Component), name: Words.Code(stranger.Name)), Range(stranger.At, stranger.End),
                new StrangerMark(stranger.Name, stranger.Length, Spelling.Near(stranger.Name.TrimStart('@'), stranger.Parameters).FirstOrDefault())));
        }
        foreach (BlazorForm form in found.Forms)
        {
            Words said = form.Shared is { } shared ? AssistWords.FormNameShared(Words.Code(shared)) : AssistWords.FormNameless(Words.Code(form.Attribute));
            marks.Add(Own(BlazorDiagnosticSource, said, Range(form.At, form.End), new FormMark(form.Attribute, form.Shared is not null, form.Free)));
        }
        return marks;

        static string NameOf(string project) => Path.GetFileNameWithoutExtension(project);

        static LspRange Range(Place at, Place end) => new(new LspPosition(at.Line, at.Character), new LspPosition(end.Line, end.Character));
    }

    /// <summary>What the file's marks of one kind of those mistakes carry for their fixes, on a server's line (any line for null).</summary>
    internal IReadOnlyList<(TextRange Range, T Mark)> BlazorMarksOn<T>(int? line) where T : class =>
        [.. OwnOn<T>(BlazorDiagnosticSource, line).Select(m => (m.Range, m.Data))];
}
