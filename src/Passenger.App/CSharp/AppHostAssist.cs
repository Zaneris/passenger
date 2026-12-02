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
/// declares it and from a .NET project's path to the project, a name no resource has is changed to one near it, and a
/// resource is renamed where the AppHost writes its name and wherever its .NET services read it.
/// Anywhere else, and in any other file, its language server answers.</summary>
internal sealed class AppHostAssist(AssistContext context, PopupPlacement popups, CodeCompletion completion, CodeNavigation navigation, CodeActions actions) : LanguageAssist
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
    /// chosen and refused once the name is no longer written there. On a parameter with no value: its value asked for and
    /// kept in the AppHost's Aspire secrets (<see cref="SetParameterAsync"/>).</summary>
    public override IReadOnlyList<EditorFix> Fixes(OpenDocument document, int offset)
    {
        if (Checks?.Invoke() is not { } checks || checks.Last(document) is not { } read)
        {
            return [];
        }
        TextSnapshot text = document.Text.Snapshot;
        int line = text.GetLineFromOffset(Math.Min(offset, text.Length));
        return [.. AppHostScripts.Findings(read.Code).Where(f => f.Near.Count > 0 && text.GetLineFromOffset(f.At.Start) == line)
            .SelectMany(f => f.Near.Select(near => Change(f.At, f.Name, near))),
            .. checks.Unset(document).Where(p => text.GetLineFromOffset(p.At.Start) == line).DistinctBy(p => p.Name).Select(p => ParameterFix(document, p))];
    }

    /// <summary>The fix of a parameter with no value: its value asked for (masked for a secret) and kept in the AppHost's Aspire
    /// secrets, refused once the AppHost no longer marks it.</summary>
    private EditorFix ParameterFix(OpenDocument document, AppHostParameter parameter) =>
        new(AssistWords.SetParameterIn(name: Words.Verbatim(parameter.Name), where: "aspire"), AssistWords.AppHostParameter, parameter.At, string.Empty)
        {
            Again = _ => Checks?.Invoke()?.Unset(document).FirstOrDefault(p => p.Name == parameter.Name) is { Name: not null } now ? ParameterFix(document, now) : null,
            Asks = new ValueAsked(AssistWords.ParameterValueKept(name: Words.Verbatim(parameter.Name), where: "aspire"), parameter.Secret,
                (value, _) => SetParameterAsync(document.Path, parameter.Name, value)),
        };

    /// <summary>A parameter's value kept where the aspire CLI keeps an AppHost of another language's secrets for the environment
    /// it runs in (<see cref="AspireSecrets.FileOf"/>), as <c>aspire secret set</c> writes it, as one command of global undo;
    /// refused where they give it one already. What it says never holds the value; the AppHost's marks follow.</summary>
    internal async Task<RefactorOutcome> SetParameterAsync(string appHost, string name, string value)
    {
        Func<string, string?> text = context.Editors.Texts().Text;
        (string path, bool valued) = await BackgroundWork.Run(() =>
            (AspireSecrets.FileOf(appHost, AspireSecrets.EnvironmentOf(appHost)), AspireParameters.ScriptHasValue(appHost, name, text)));
        if (valued)
        {
            return RefactorOutcome.Refused(AssistWords.NotSet(Words.Verbatim(name), AssistWords.AppHostHasValue));
        }
        (string? changed, Words? problem) = AspireSecrets.Setting(path, text(path), name, value);
        if (changed is null)
        {
            return RefactorOutcome.Refused(problem ?? AssistWords.WasNotSet(Words.Verbatim(name)));
        }
        bool made = !File.Exists(path) && text(path) is null;
        if (made)
        {
            try
            {
                // Only the person's to enter, so the secrets file made in it is only theirs to read.
                Containers.OwnFiles.Made(Path.GetDirectoryName(path)!);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return RefactorOutcome.Refused(AssistWords.NotSet(Words.Verbatim(name), RefusedException.Of(error)));
            }
        }
        Passenger.Xaml.Features.XamlFileChange change = made ? new(path, null, changed) : new(path, now =>
            AspireSecrets.Setting(path, now, name, value) is { Text: { } then } ? [TextEdit.Between(now, then)] : []);
        if (await actions.ApplyFileChangesAsync(AssistWords.SetName(Words.Verbatim(name)), [change]) is { } refused)
        {
            return RefactorOutcome.Refused(refused);
        }
        Checks?.Invoke()?.SecretsChanged(appHost);
        return new RefactorOutcome(AssistWords.SetInAspireSecrets(name: Words.Verbatim(name), environment: Words.Verbatim(Path.GetFileNameWithoutExtension(path))), null,
            [new RefactoredFile(path, made ? RefactoredChange.Created : RefactoredChange.Changed, [])], []);
    }

    /// <summary>Rename's box for the resource whose name the caret is on in an AppHost, where it adds it or names it; else
    /// its language server's rename.</summary>
    public override bool Rename(int caret)
    {
        if (context.Editors.Active is not { } document || Checks?.Invoke() is not { } checks || !checks.IsAppHost(document.Path))
        {
            return false;
        }
        IdeErrors.Observe(popups.Carried(ActionTitles.Rename.TrimmedEnd('…'), async () =>
        {
            if (!await ShowRename(document, caret) && context.Editors.Active == document)
            {
                actions.ShowServerRename();
            }
        }, closeModal: false));
        return true;
    }

    /// <summary>The box placed at the resource's name at the caret; false where none is, or the text moved on as it was read.</summary>
    private async Task<bool> ShowRename(OpenDocument document, int caret)
    {
        int version = document.Text.Version;
        if (await ReadAsync(document) is not { } read || document.Text.Version != version || context.Editors.Active != document
            || NameAt(read.Code, caret) is not { } named)
        {
            return false;
        }
        string old = read.Code.Resources.First(r => string.Equals(r.Name, named.Name, StringComparison.OrdinalIgnoreCase)).Name;
        actions.AskRename(document, named.At.Start, named.Name, (_, name, _) => RenameResourceAsync(document.Path, old, name));
        return true;
    }

    /// <summary>The resource whose name an offset of an AppHost of another language is on, by its name; null elsewhere.</summary>
    internal async Task<string?> ResourceAtAsync(OpenDocument document, int offset) =>
        await ReadAsync(document) is { } read && NameAt(read.Code, offset) is { } named
            ? read.Code.Resources.FirstOrDefault(r => string.Equals(r.Name, named.Name, StringComparison.OrdinalIgnoreCase))?.Name : null;

    /// <summary>The resource's name an offset of an AppHost is on, where it adds it or names it to a call, with its stretch.</summary>
    private static AppHostUse? NameAt(AppHostCode code, int offset) =>
        code.Resources.Select(r => new AppHostUse(r.Name, r.At)).Concat(code.Uses)
            .Where(u => u.At.Start <= offset && offset <= u.At.End && code.Resources.Any(r => string.Equals(r.Name, u.Name, StringComparison.OrdinalIgnoreCase)))
            .Cast<AppHostUse?>().FirstOrDefault();

    /// <summary>A resource of an AppHost of another language renamed, worked out on the files as they stand, open or not:
    /// where the AppHost adds it and names it (<see cref="AppHostScripts.NamePlaces"/>), and wherever its .NET services read it,
    /// as the extension finds them by the AppHost's graph (<see cref="Handlers.AspireRenameReads"/>), as one command of global
    /// undo; refused for a name Aspire's rule refuses or another resource's, or once no resource has the old name. Shared with
    /// a service's rename and an agent's.</summary>
    internal async Task<RefactorOutcome> RenameResourceAsync(string appHost, string old, string name)
    {
        string text = context.ReadOpenOrDisk(appHost);
        if (AppHostScripts.LanguageOf(appHost) is not { } language
            || await BackgroundWork.Run(() => (Sdk: AppHostChecks.SdkOf(appHost, language), Graph: AppHostChecks.GraphOf(appHost, text, whole: false))) is not
                ({ } sdk, { } graph)
            || AppHostScripts.Read(language, text, sdk) is not { } code || !code.Resources.Any(r => r.Name == old))
        {
            return RefactorOutcome.Refused(Refusals.NotRenamed(Words.Verbatim(old), AssistWords.NoResourceNamedThere));
        }
        if (AspireServices.ResourceNameProblem(name) is { } wrong)
        {
            return RefactorOutcome.Refused(wrong.Said);
        }
        if (code.Resources.Any(r => r.Name != old && string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return RefactorOutcome.Refused(Wordings.ResourceNamedAlready(name).Said);
        }
        PlacedRename placed = new(old, name);
        placed.Add(appHost, text, [.. AppHostScripts.NamePlaces(code, old).Select(at => new TextEdit(at.Start, at.Length, name))]);
        if (graph.Resources.Any(r => r.Project is not null) && context.CSharp?.Session is { } roslyn)
        {
            Refactored reads;
            try
            {
                reads = await roslyn.ExtensionAsync<Refactored>(Handlers.AspireRenameReads, new AspireRenameReadsRequest(graph, old, name));
            }
            catch (LanguageServerFailed failed)
            {
                return RefactorOutcome.Refused(Refusals.NotRenamed(Words.Verbatim(old), failed.Why));
            }
            if (reads.Problem is { } problem)
            {
                return RefactorOutcome.Refused(problem.Said);
            }
            foreach (FileChange change in reads.Changes)
            {
                string path = PathNames.Canonical(change.Path);
                string read = context.ReadOpenOrDisk(path);
                ServerLines lines = ServerLines.Of(TextSnapshot.From(read));
                placed.Add(path, read, [.. change.Edits.Select(e => (Start: lines.OffsetOf(new LspPosition(e.Start.Line, e.Start.Character)),
                    End: lines.OffsetOf(new LspPosition(e.End.Line, e.End.Character)), e.Text)).Select(e => new TextEdit(e.Start, e.End - e.Start, e.Text))]);
            }
        }
        if (await placed.LandAsync(actions, AssistWords.NoFileWritesIt) is { } refused)
        {
            return RefactorOutcome.Refused(refused);
        }
        return placed.Outcome(AssistWords.RenamedInPlaced(Words.Verbatim(old), Words.Verbatim(name), placed.Count));
    }

    private static EditorFix Change(TextRange at, string name, string near) =>
        new(AssistWords.ChangeToResource(Words.Verbatim(near)), AssistWords.AppHostDeclaresResource, at, near)
        {
            Again = now => at.End <= now.Length && now.GetText(at.Start, at.Length) == name ? Change(at, name, near) : null,
        };
}
