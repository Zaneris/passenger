using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Aspire;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.Aspire;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>Aspire's help in C#, from Passenger's extension in the server, asked only in an AppHost's file or a service's
/// (<see cref="AspireRole"/>): any other file's completion, actions and declarations are the server's alone, and cost it
/// no round trip.</summary>
internal sealed partial class CSharpAssist
{
    /// <summary>The file shown's role, when it is a C# file of the server's.</summary>
    internal AspireRole AspireRoleOfShown => context.Editors.Active is { } shown ? AspireRoleOf(shown) : AspireRole.None;

    /// <summary>What a C# file is to Aspire: an AppHost's, a service's, or neither.</summary>
    private AspireRole AspireRoleOf(OpenDocument document) =>
        document.Syntax is not null && context.CSharp?.For(document) is { } features ? features.AspireRole : AspireRole.None;

    /// <summary>A resource's names where one is typed in an AppHost or a service: true once they are listed, or the list was
    /// asked for again meanwhile; false for the server's own list, also when the text changed while the extension answered.</summary>
    private async Task<bool> StartAspireCompletion(LspDocument lsp, CancellationToken cancel)
    {
        int caret = context.Caret;
        if (AspireRoleOfShown == AspireRole.None || context.Editors.Active is not { } document || !MayNameResource(caret))
        {
            return false;
        }
        int version = document.Text.Version;
        AspireHelp help;
        try
        {
            AspireGivenGraph? given = await GivenAsync(document);
            help = await lsp.ExtensionAsync<AspireHelp>(Handlers.AspireCodeHelp, new AspireHelpRequest(lsp.PlaceOf(caret), Given: given), cancel);
        }
        catch (LanguageServerFailed)
        {
            return false;
        }
        if (cancel.IsCancellationRequested)
        {
            return true;
        }
        // Typed on meanwhile: the server's list for the text as it stands, rather than none.
        if (context.Editors.Active != document || document.Text.Version != version
            || help.Names.Count == 0 || help.Start is not { } start || help.End is not { } end)
        {
            return false;
        }
        LspRange range = new(new LspPosition(start.Line, start.Character), new LspPosition(end.Line, end.Character));
        completion.Open(new CodeCompletion.Completion([.. help.Names.Select(name => new CompletionItem
        {
            Label = name,
            Kind = CompletionItemKind.Value,
            Detail = "Aspire resource",
            TextEdit = new LspTextEdit(range, System.Text.Json.JsonSerializer.Serialize(name)[1..^1]),
        })], lsp.OffsetOf(range.Start), [], false)
        {
            ResourceNames = true,
            Tail = document.Text.Snapshot.GetText(caret, Math.Max(0, lsp.OffsetOf(range.End) - caret)),
        });
        return true;
    }

    /// <summary>The graph a service's file is given by its AppHost of another language (<see cref="CSharpService.AspireGraphOf"/>);
    /// null for a C# AppHost's file or service, whose graph the extension reads.</summary>
    private async Task<AspireGivenGraph?> GivenAsync(OpenDocument document) =>
        context.CSharp?.AspireGraphOf is { } graphOf ? await graphOf(document.Path) : null;

    /// <summary>Whether the caret may be in a resource's name, which is a string literal's: as the parse of the text as it stands
    /// has it, or anywhere while the parse is behind.</summary>
    internal bool MayNameResource(int caret)
    {
        if (context.Syntax is not { } parsed || !ReferenceEquals(parsed.Text, context.Editor.Document.Snapshot))
        {
            return true;
        }
        SyntaxToken token = parsed.Root.FindToken(Math.Max(0, caret - 1));
        return token.IsKind(SyntaxKind.StringLiteralToken) && token.SpanStart < caret && caret <= token.Span.End;
    }

    /// <summary>The fixes of a service's Aspire warnings on an offset's line, Passenger's own (<see cref="EditorFixes"/>), listed
    /// before the server's: a WithReference added in the AppHost, worked out again by the extension as it is chosen, at the
    /// warning's place as it then stands, as one command of global undo, written by Passenger in an AppHost of another
    /// language (<see cref="ScriptReferenceAsync"/>); and a connection string read by a name no resource has changed to a
    /// declared name near it (<see cref="ConnectionFix"/>). An AppHost's: a parameter's value set.</summary>
    public IReadOnlyList<EditorFix> AspireFixes(OpenDocument file, int offset)
    {
        if (context.CSharp?.For(file) is not { Lsp: { } lsp } features)
        {
            return [];
        }
        if (features.AspireRole == AspireRole.AppHost)
        {
            return [.. features.AspireUnsetOn(lsp.PositionOf(offset).Line).DistinctBy(p => p.Name).Select(p => ParameterFix(file, p.Range, p.Name, p.Secret))];
        }
        if (features.AspireRole != AspireRole.Service)
        {
            return [];
        }
        int line = lsp.PositionOf(offset).Line;
        return [.. features.AspireUnknownOn(line).DistinctBy(u => u.Range).SelectMany(u => u.Near.Select(near => ConnectionFix(file, u.Range, u.Name, near))),
            .. features.AspireMissingOn(line).DistinctBy(m => (m.Service, m.Resource)).Select(m => Fix(m.Range, m.Service, m.Resource, m.AppHost))];

        EditorFix Fix(TextRange range, string named, string resource, string? appHost) =>
            new(AssistWords.AddWithReference(call: Words.Verbatim(CallOf(appHost)), resource: Words.Verbatim(resource), service: Words.Verbatim(named)), AssistWords.AppHostReference, range, string.Empty)
        {
            // Where its warning stands as it is chosen, while it does; the extension says when the reference is no longer missing.
            Again = _ => context.CSharp?.For(file)?.AspireMissingOn(null).FirstOrDefault(m => m.Service == named && m.Resource == resource) is { } now
                ? Fix(now.Range, named, resource, now.AppHost) : Fix(range, named, resource, appHost),
            Elsewhere = appHost is not null ? (_, _) => ScriptReferenceAsync(file, appHost, named, resource)
                : (at, patience) => actions.MakeAsync(AssistWords.AddAspireReference, file, at.Start,
                    current => current.ExtensionAsync<Refactored>(Handlers.AspireReferenceFix,
                        new AspireFixRequest(current.PlaceOf(at.Start), named, resource)),
                    _ => AssistWords.AddedWithReference(call: Words.Verbatim(CallOf(null)), resource: Words.Verbatim(resource), service: Words.Verbatim(named)), patience),
        };
    }

    /// <summary>The call that gives a resource a reference in an AppHost: in its language for one of another language, else C#'s.</summary>
    private static string CallOf(string? appHost) =>
        appHost is not null && AppHostScripts.LanguageOf(appHost) is { } language ? AppHostScripts.ReferenceCall(language) : "WithReference";

    /// <summary>A reference an AppHost of another language lacks given in its own language: a line after the later of the
    /// statements that keep the two resources (<see cref="AppHostScripts.ReferenceLine"/>), worked out on the AppHost's text
    /// as it stands, open or not, as one command of global undo; refused where the AppHost gives it already or keeps either
    /// resource in no name. The service's warnings are pulled again.</summary>
    private async Task<RefactorOutcome> ScriptReferenceAsync(OpenDocument file, string appHost, string service, string resource)
    {
        Words call = Words.Verbatim(CallOf(appHost));
        Words refused = Wordings.AspireFixStale.Said;
        if (AppHostScripts.LanguageOf(appHost) is not { } language || await BackgroundWork.Run(() => AppHostChecks.SdkOf(appHost, language)) is not { } sdk)
        {
            return RefactorOutcome.Refused(refused);
        }
        (int At, string Text)? Line(string text) => AppHostScripts.Read(language, text, sdk) is { } code && !code.References.Contains(new AppHostReference(service, resource))
            ? AppHostScripts.ReferenceLine(language, text, code, service, resource) : null;
        if (context.Editors.Texts().Text(appHost) is not { } now || Line(now) is null)
        {
            return RefactorOutcome.Refused(refused);
        }
        if (await actions.ApplyFileChangesAsync(AssistWords.AddAspireReference, [new(appHost, text => Line(text) is ({ } at, { } line) ? [new TextEdit(at, 0, line)] : [])]) is { } failed)
        {
            return RefactorOutcome.Refused(failed);
        }
        context.CSharp?.For(file)?.RefreshDiagnostics();
        return new RefactorOutcome(AssistWords.AddedWithReference(call: call, resource: Words.Verbatim(resource), service: Words.Verbatim(service)), null,
            [new RefactoredFile(appHost, RefactoredChange.Changed, [])], []);
    }

    /// <summary>Change to a resource the AppHost declares near the name a service reads a connection string by, which
    /// no resource has (<see cref="Passenger.Core.Spelling.Near"/>): one edit of the name in its string, worked out
    /// again as it is chosen at its warning as it then stands, and refused once the name is no longer written
    /// there.</summary>
    private EditorFix ConnectionFix(OpenDocument file, TextRange range, string name, string near) =>
        new(AssistWords.ChangeToResource(Words.Verbatim(near)), AssistWords.AppHostDeclaresResource, range, near)
        {
            Again = now => context.CSharp?.For(file)?.AspireUnknownOn(null).Where(u => u.Name == name && u.Near.Contains(near))
                .OrderBy(u => Math.Abs(u.Range.Start - range.Start)).Select(u => u.Range).FirstOrDefault() is { Length: > 0 } current
                && current.End <= now.Length && now.GetText(current.Start, current.Length) == name
                ? ConnectionFix(file, current, name, near) : null,
        };

    /// <summary>The fix of an AppHost's warning that a parameter has no value in its configuration: its value asked for (masked
    /// for a secret) and set in the AppHost's user secrets for a secret, else in its appsettings.json, as one command of global
    /// undo; worked out again as it is chosen, refused once the parameter has a value or is gone.</summary>
    private EditorFix ParameterFix(OpenDocument file, TextRange range, string name, bool secret) =>
        new(AssistWords.SetParameterIn(name: Words.Verbatim(name), where: secret ? "secrets" : "settings"), AssistWords.AppHostParameter, range, string.Empty)
        {
            Again = _ => context.CSharp?.For(file)?.AspireUnsetOn(null).FirstOrDefault(p => p.Name == name) is { } now ? ParameterFix(file, now.Range, name, secret) : null,
            Asks = new ValueAsked(AssistWords.ParameterValueKept(name: Words.Verbatim(name), where: secret ? "secrets" : "settings"), secret, (value, _) => SetParameterAsync(file, name, secret, value)),
        };

    /// <summary>A parameter's value set in its AppHost's configuration (<see cref="AspireParameters.Setting"/>) as one command,
    /// a secret giving the AppHost a UserSecretsId first where it has none; its files' texts as the editor has them when open,
    /// said once those not open have landed, the AppHost's warnings pulled again; what it says never holds the value.</summary>
    private async Task<RefactorOutcome> SetParameterAsync(OpenDocument file, string name, bool secret, string value)
    {
        if (context.CSharp is not { } csharp || csharp.AspireAppHostOf?.Invoke(file.Path) is not { } host)
        {
            return RefactorOutcome.Refused(AssistWords.NotSet(Words.Verbatim(name), AssistWords.NoLongerAppHosts(Words.Verbatim(file.Name))));
        }
        Func<string, string?> text = context.Editors.Texts().Text;
        if (AspireParameters.HasValue(host, name, text))
        {
            return RefactorOutcome.Refused(AssistWords.NotSet(Words.Verbatim(name), AssistWords.AppHostHasValue));
        }
        List<Passenger.Xaml.Features.XamlFileChange> changes = [];
        string path = host.Settings;
        if (secret)
        {
            (UserSecretsFile? secrets, Words? unkept) = UserSecrets.Ensure(host.AppHost, host.UserSecretsId, text);
            if (secrets is null)
            {
                return RefactorOutcome.Refused(AssistWords.NotSet(Words.Verbatim(name), unkept ?? Words.Verbatim(string.Empty)));
            }
            path = secrets.File;
            if (secrets.Given is { } given)
            {
                changes.Add(given);
            }
        }
        (string? changed, Words? problem) = AspireParameters.Setting(path, text(path), name, secret, value);
        if (changed is null)
        {
            return RefactorOutcome.Refused(problem ?? AssistWords.WasNotSet(Words.Verbatim(name)));
        }
        bool made = !File.Exists(path) && text(path) is null;
        changes.Add(made ? new(path, null, changed) : new(path, now =>
            AspireParameters.Setting(path, now, name, secret, value) is { Text: { } then } ? [TextEdit.Between(now, then)] : []));
        if (made)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        }
        if (await actions.ApplyFileChangesAsync(AssistWords.SetName(Words.Verbatim(name)), changes) is { } refused)
        {
            return RefactorOutcome.Refused(refused);
        }
        csharp.For(file)?.RefreshDiagnostics();

        List<RefactoredFile> files = [new RefactoredFile(path, made ? RefactoredChange.Created : RefactoredChange.Changed, [])];
        if (changes.Count > 1)
        {
            files.Add(new RefactoredFile(host.AppHost, RefactoredChange.Changed, []));
        }
        Words set = secret ? AssistWords.SetInSecrets(name: Words.Verbatim(name), made: changes.Count > 1 ? "given" : "had")
            : AssistWords.SetInSettings(Words.Verbatim(name), Words.Verbatim(Path.GetFileName(path)));
        return new RefactorOutcome(set, null, files, []);
    }

    /// <summary>Rename's box for the resource whose name the caret is on in an AppHost's or a service's string, placed at the
    /// name; once a new one is typed, <see cref="RenameResourceAsync"/>. False where no resource's name is, or the text moved
    /// on as the extension answered, for the server's rename.</summary>
    private async Task<bool> ShowAspireRename(OpenDocument document, int caret)
    {
        LspDocument lsp = context.Now(document);
        int version = document.Text.Version;
        AspireRenaming described;
        try
        {
            AspireGivenGraph? given = await GivenAsync(document);
            described = await lsp.ExtensionAsync<AspireRenaming>(Handlers.AspireRename, new AspireRenameRequest(lsp.PlaceOf(caret), Given: given));
        }
        catch (LanguageServerFailed)
        {
            return false;
        }
        if (described is not { Name: { } old, Start: { } start } || context.Editors.Active != document || document.Text.Version != version)
        {
            return false;
        }
        actions.AskRename(document, lsp.OffsetOf(new LspPosition(start.Line, start.Character)), old,
            (held, name, patience) => RenameResourceAsync(document, held.Offset, old, name, patience));
        return true;
    }

    /// <summary>The name of the resource whose name is at an offset of an AppHost's or a service's file; null where none is.</summary>
    internal async Task<string?> AspireResourceAtAsync(OpenDocument document, LspDocument lsp, int offset)
    {
        try
        {
            AspireGivenGraph? given = await GivenAsync(document);
            return (await lsp.ExtensionAsync<AspireRenaming>(Handlers.AspireRename, new AspireRenameRequest(lsp.PlaceOf(offset), Given: given))).Name;
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>A resource renamed from its name at an offset: where its AppHost declares it and wherever its services read it,
    /// worked out again by the extension as it is made, one command of global undo; by its AppHost of another language where
    /// that runs the file's project (<see cref="AppHostAssist.RenameResourceAsync"/>); shared with the agents' rename.</summary>
    internal async Task<RefactorOutcome> RenameResourceAsync(OpenDocument document, int offset, string old, string name, Patience? patience) =>
        await GivenAsync(document) is { } given ? await context.Languages.AppHosts.RenameResourceAsync(given.AppHost, old, name) : await actions.MakeAsync(AssistWords.RenameCommand(Words.Verbatim(old), Words.Verbatim(name)), document, offset,
            async current => (await current.ExtensionAsync<AspireRenaming>(Handlers.AspireRename, new AspireRenameRequest(current.PlaceOf(offset), name))).Made
                ?? new Refactored(Wording.Of(Refusals.NotRenamed(Words.Verbatim(old), AssistWords.NoResourceNamedThere)), []),
            files => AssistWords.RenamedInPlaced(Words.Verbatim(old), Words.Verbatim(name), files), patience);

    /// <summary>From a service's read of a resource (a connection string, a service it discovers) to where its AppHost of
    /// another language adds that resource, by the graph that AppHost gives it; null where the offset reads none of it.</summary>
    private async Task<Declared?> ScriptDeclaredAsync(LspDocument lsp, int offset, AspireGivenGraph given)
    {
        string? name;
        try
        {
            name = (await lsp.ExtensionAsync<AspireRenaming>(Handlers.AspireRename, new AspireRenameRequest(lsp.PlaceOf(offset), Given: given))).Name;
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
        if (name is null || AppHostScripts.LanguageOf(given.AppHost) is not { } language || context.Editors.Texts().Text(given.AppHost) is not { } text
            || await BackgroundWork.Run(() => AppHostChecks.SdkOf(given.AppHost, language)) is not { } sdk
            || AppHostScripts.Read(language, text, sdk).Resources.FirstOrDefault(r => r.Name == name) is not { } declared)
        {
            return null;
        }
        return new Declared(Declared.Served([(given.AppHost, TextSnapshot.From(text).GetPosition(declared.At.Start))], ServerPlaces.Texts(context.Editors)),
            Refusals.NoDeclaration);
    }

    /// <summary>Aspire's Go to Declaration, in an AppHost's or a service's file: the project file a service is added by (its
    /// path, or its generated metadata type), and from a service's connection string or service-discovery name the AppHost's line that declares the
    /// resource; null elsewhere, or without Passenger's extension, for the server's own.</summary>
    private async Task<Declared?> AspireDeclaredAsync(LspDocument lsp, OpenDocument document, int offset)
    {
        if (AspireRoleOf(document) == AspireRole.None)
        {
            return null;
        }
        AspireProjectTarget target;
        try
        {
            target = await lsp.ExtensionAsync<AspireProjectTarget>(Handlers.AspireProjectDeclaration, new Caret(lsp.PlaceOf(offset)));
        }
        catch (LanguageServerFailed)
        {
            // Ordinary declaration navigation still works without Passenger's extension.
            return null;
        }
        if (target.Path is null && await GivenAsync(document) is { } given)
        {
            return await ScriptDeclaredAsync(lsp, offset, given);
        }
        if (target.Path is not { } found || !File.Exists(found))
        {
            return null;
        }
        LspPosition at = target.At is { } place ? new LspPosition(place.Line, place.Character) : new LspPosition(0, 0);
        return new Declared([new LspLocation(DocumentUris.FromPath(Passenger.Core.PathNames.Canonical(found)), new LspRange(at, at))], Refusals.NoDeclaration);
    }
}
