using Passenger.App.Aspire;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.Aspire;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>Aspire's code help in an AppHost of another language than C# (TypeScript, JavaScript, Python, Go), from Passenger's
/// own reading of it (<see cref="AppHostChecks"/>) where a C# AppHost's is the extension's: completion lists the AppHost's
/// resources in a string a call takes a resource's name by, Go to Declaration goes from such a name to the resource that
/// declares it and from a .NET project's path to the project, and a name no resource has is changed to one near it.
/// Anywhere else, and in any other file, its language server answers.</summary>
internal sealed class AppHostAssist(AssistContext context, CodeCompletion completion, CodeNavigation navigation) : LanguageAssist
{
    /// <summary>The session's AppHost checks, which read each open AppHost; null with no session.</summary>
    public Func<AppHostChecks?>? Checks { get; set; }

    /// <summary>The AppHost an open file is, read as its text stands; null where it is none of another language.</summary>
    private async Task<AppHostRead?> ReadAsync(OpenDocument document) =>
        Checks?.Invoke() is { } checks && checks.IsAppHost(document.Path) ? await checks.ReadAsync(document) : null;

    /// <summary>A quote typed in an AppHost no language server serves (Python's, Go's) opens the list where a resource's name
    /// goes, as a TypeScript AppHost's server opens it on a quote.</summary>
    public override bool Typed(string text)
    {
        if (context.Editors.Active is not { } document || context.WebCurrent is not null || Checks?.Invoke() is not { } checks || !checks.IsAppHost(document.Path))
        {
            return false;
        }
        if (text.Length > 0 && text[^1] is '"' or '\'' or '`')
        {
            IdeErrors.Observe(completion.Start(null));
        }
        return true;
    }

    /// <summary>The AppHost's resources, where the caret is in a string a call takes a resource's name by.</summary>
    public override async Task<bool> CompleteAsync(string? trigger, bool incomplete)
    {
        if (context.Editors.Active is not { } document || await ReadAsync(document) is not { Sdk: { } sdk } read)
        {
            return false;
        }
        int caret = context.Caret;
        if (context.Editors.Active != document || document.Text.Version != read.Version
            || AppHostScripts.NameAt(read.Language, read.Text, sdk, caret) is not ({ } content, false))
        {
            return false;
        }
        string[] names = [.. read.Code.Resources.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)];
        if (names.Length == 0)
        {
            return false;
        }
        completion.Open(new CodeCompletion.Completion([.. names.Select(name => new CompletionItem { Label = name, Kind = CompletionItemKind.Value, Detail = "Aspire resource" })],
            content.Start, [], false) { Own = this, ResourceNames = true, WordCharacters = "-" });
        return true;
    }

    /// <summary>A resource's name written over the name typed, up to the string's closing quote or the name's end.</summary>
    public override void Commit(CompletionItem item, int start)
    {
        TextSnapshot text = context.Editor.Document.Snapshot;
        int end = context.Caret;
        while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] is '-' or '_'))
        {
            end++;
        }
        WriteOver(context, item.Label, start, end);
    }

    public override Task<bool> DefinitionAsync(int offset) => GoToDeclarationAsync(context, navigation, offset);

    /// <summary>From a resource's name the AppHost gives a call, where it adds that resource; from a .NET project's path, the
    /// project as Aspire takes the path (<see cref="AspireServices.ProjectOf"/>); null elsewhere, for its language server's.</summary>
    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (await ReadAsync(document) is not { } read)
        {
            return null;
        }
        Func<string, TextSnapshot?> texts = ServerPlaces.Texts(context.Editors);
        TextSnapshot snapshot = TextSnapshot.From(read.Text);
        if (read.Code.Uses.FirstOrDefault(u => u.At.Start <= offset && offset <= u.At.End) is { Name: { } used }
            && read.Code.Resources.FirstOrDefault(r => string.Equals(r.Name, used, StringComparison.OrdinalIgnoreCase)) is { } declared)
        {
            return new Declared(Declared.Served([(document.Path, snapshot.GetPosition(declared.At.Start))], texts), Refusals.NoDeclaration);
        }
        if (read.Code.Resources.FirstOrDefault(r => r.Project is not null && r.ProjectAt.Start <= offset && offset <= r.ProjectAt.End) is { Project: { } path }
            && AspireServices.ProjectOf(path, Path.GetDirectoryName(document.Path)) is { } project && File.Exists(project))
        {
            return new Declared(Declared.Served([(PathNames.Canonical(project), new TextPosition(0, 0))], texts), Refusals.NoDeclaration);
        }
        return null;
    }

    public override async Task ReadyAsync(OpenDocument document) => await ReadAsync(document);

    /// <summary>On a name no resource has, on an offset's line: a change to each resource near it, worked out again as it is
    /// chosen and refused once the name is no longer written there.</summary>
    public override IReadOnlyList<EditorFix> Fixes(OpenDocument document, int offset)
    {
        if (Checks?.Invoke()?.Last(document) is not { } read)
        {
            return [];
        }
        TextSnapshot text = document.Text.Snapshot;
        int line = text.GetLineFromOffset(Math.Min(offset, text.Length));
        return [.. AppHostScripts.Findings(read.Code).Where(f => f.Near.Count > 0 && text.GetLineFromOffset(f.At.Start) == line)
            .SelectMany(f => f.Near.Select(near => Change(f.At, f.Name, near)))];
    }

    private static EditorFix Change(TextRange at, string name, string near) =>
        new(AssistWords.ChangeToResource(Words.Verbatim(near)), AssistWords.AppHostDeclaresResource, at, near)
        {
            Again = now => at.End <= now.Length && now.GetText(at.Start, at.Length) == name ? Change(at, name, near) : null,
        };
}
