using Passenger.App.Navigation;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>C#'s and Razor's answers, through their language server and Passenger's extension in it (Aspire's resources,
/// the configuration the code reads, localized strings), and the language server's own for any file the ladder leaves (a
/// web language's whose server answers it); the last on the ladder, so it answers every command.</summary>
internal sealed partial class CSharpAssist(AssistContext context, PopupPlacement popups, CodeCompletion completion, ParameterInfo parameters,
    CodeNavigation navigation, CodeActions actions, XamlAssist xaml) : LanguageAssist
{
    /// <summary>A member's dot, and in a Razor file a tag's '&lt;' (the elements and components) and '@' (Razor's directives
    /// and the C#), list what may follow; so do a name's first letter and a space after a member's override. A call's
    /// bracket or comma shows its signature, a Razor file's '>' and "&lt;/" close their tags, and C#'s ';' and '}' format
    /// what they end (<see cref="FormatTyped"/>).</summary>
    public override bool Typed(string text)
    {
        char last = text[^1];
        int caret = context.Caret;
        if (last == '.' || (context.InRazor && last is '<' or '@'))
        {
            IdeErrors.Observe(completion.Start(last.ToString()));
        }
        else if (last is '"' or '/' or '%' && !context.InRazor && InGodotPath(caret) || last == '"' && !context.InRazor && (InGodotFile() && InGodotKind(caret) || InUnityName(caret)))
        {
            IdeErrors.Observe(completion.Start(null));
        }
        else if (context.StartsName(last, caret))
        {
            IdeErrors.Observe(completion.Start(null));
        }
        else if (last == ' ' && !context.InRazor && context.Syntax is { } syntax && CompletionTriggers.AfterOverride(syntax, caret))
        {
            IdeErrors.Observe(completion.Start(" "));
        }
        CloseRazorTag(text);
        parameters.AfterTyped(last);
        FormatTyped(text);
        return true;
    }

    /// <summary>An AppHost's or a service's resource names where one is typed, alone; else a localizer's keys, or a Godot
    /// path's nodes or files, ahead of the server's items.</summary>
    public override async Task<bool> CompleteAsync(string? trigger, bool incomplete)
    {
        if (context.Current?.Lsp is not { } lsp)
        {
            return true;
        }
        await completion.ServerListAsync(lsp, trigger, incomplete, null,
            async (text, caret, cancel) => await LocalizedCompletionAsync(lsp, text, caret, cancel) is { } keys ? new CodeCompletion.OwnItems(keys.Start, keys.Items, keys.Tail)
                : await GodotCompletionAsync(lsp, text, caret, cancel) ?? await UnityCompletionAsync(lsp, text, caret, cancel),
            cancel => StartAspireCompletion(lsp, cancel));
        return true;
    }

    /// <summary>The server's description of the symbol, then a configuration key's values, a localized key's languages and
    /// what a Godot project's scenes say of a node path or an exported member; on a string naming what a Godot project
    /// declares (a GDScript member, a node, a res:// path's file), that in place of the server's description of a string.</summary>
    public override async Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel)
    {
        (Words? godot, FilePreview? preview, bool ofString) = await GodotHoverAsync(document, offset, cancel);
        // What a string names is what it says; the server would describe System.String.
        if (preview is null && !(ofString && godot is not null) && context.ServerOf(document)?.Lsp is { } lsp)
        {
            await QuickInfo.ServerHoverAsync(lsp, card, offset, cancel);
        }
        if (await ConfigurationHoverAsync(document, offset, cancel) is { } configured)
        {
            cancel.ThrowIfCancellationRequested();
            card.AddText(configured);
        }
        if (await LocalizationHoverAsync(document, offset, cancel) is { } localized)
        {
            cancel.ThrowIfCancellationRequested();
            card.AddText(localized);
        }
        cancel.ThrowIfCancellationRequested();
        if (godot is not null)
        {
            card.AddText(godot);
        }
        if (preview is not null)
        {
            card.AddPreview(preview);
        }
        return true;
    }

    /// <summary>Go to Declaration for the part of a hover signature the person clicked, while the file is shown as it was
    /// when its card was asked for.</summary>
    public async Task OpenHoverDeclarationAsync(OpenDocument document, TextSnapshot snapshot, int offset, string name, string symbolKey)
    {
        if (document.Text.Snapshot == snapshot)
        {
            await GoAsAskedAsync(document, () => GoingAsync(offset, () => KeyDeclaredAsync(document, symbolKey, AssistWords.DeclarationsOf(Words.Verbatim(name)), Refusals.NoDeclaration)));
        }
    }

    /// <summary>Go to Interceptor: from the call whose name an offset is in or ends at to the interceptor a source generator
    /// writes in its place, asked of the server for the text as it stands, so a mark an edit left behind never misleads; an
    /// agent's ide_action hears where it went once it has.</summary>
    public async Task GoToInterceptorAsync(int offset)
    {
        using Working? working = context.Work?.Unseen(AppActions.GoToInterceptor);
        if (context.Ask(ActionTitles.GoToInterceptor) is not { } lsp || context.Editors.Active is not { } shown)
        {
            return;
        }
        await GoAsAskedAsync(shown, () => GoingAsync(offset, async () => await lsp.InterceptorAtAsync(offset) is { } interceptor
            ? await KeyDeclaredAsync(shown, interceptor.Key, ActionTitles.GoToInterceptor, AssistWords.NoInterceptor)
            : new Declared([], AssistWords.NoInterceptor), ActionTitles.GoToInterceptor, working,
            went: place =>
            {
                string path = DocumentUris.ToPath(place.Uri);
                return AssistWords.WentToInterceptor(FilePlace.Of(path, ServerPlaces.PositionOf(context.Editors, path, place.Range.Start).Line));
            }));
    }

    /// <summary>Goes where a file's ask leads, as long as the file is still the one shown and its text as it was asked.</summary>
    private async Task GoAsAskedAsync(OpenDocument document, Func<Task<Action?>> going)
    {
        using IDisposable held = BackgroundWork.Scope();
        if (await AssistContext.AsAskedAsync(document, going) is { } go && context.Editors.Active == document)
        {
            go();
        }
    }

    /// <summary>Where a symbol a key names is declared: in its own source, else a generator's code's copy.</summary>
    private async Task<Declared?> KeyDeclaredAsync(OpenDocument document, string symbolKey, Words title, Words none)
    {
        if (context.ServerOf(document)?.Lsp is not { } lsp)
        {
            return null;
        }
        IReadOnlyList<LspLocation> places = await lsp.HoverDeclarationAsync(symbolKey);
        if (context.CSharp is { } csharp)
        {
            (places, _) = await UnloadedSources.OfAsync(places, csharp.UnloadedNow?.Invoke() ?? []);
            places = await csharp.Generated.CopiedAsync(places);
        }
        return new Declared(places, none) { Title = title };
    }

    /// <summary>Go to Declaration from the file shown, where <see cref="DeclaredAsync"/> leads.</summary>
    public override async Task<Action?> DefinitionAsync(int offset)
    {
        if (context.Editors.Active is not { } shown)
        {
            return null;
        }
        if (!(GeneratedCode.IsCopy(shown.Path) && context.CSharp is not null) && context.Current?.Lsp is null)
        {
            return context.Unready(ActionTitles.GoToDeclaration) is { } unready ? () => context.Say(unready) : null;
        }
        return await GoingAsync(offset, () => DeclaredAsync(shown, offset), onItself: true);
    }

    /// <summary>What goes where a declaration is found, what is to be said of the places after it, or says that the server
    /// failed; null where none is. Going tells <paramref name="working"/> where none was found or the server failed, and,
    /// given <paramref name="went"/>, its words for the one place it went to.</summary>
    private async Task<Action?> GoingAsync(int offset, Func<Task<Declared?>> find, Words? what = null, Working? working = null, Func<LspLocation, Words>? went = null,
        bool onItself = false)
    {
        try
        {
            return await find() is { } declared ? () =>
            {
                navigation.Go(declared, offset, onItself);
                if (declared.Note is { } note)
                {
                    context.Say(note);
                }
                if (declared.Places.Count == 0 && declared.Page is null)
                {
                    working?.Tell(false, declared.None);
                }
                else if (declared.Places is [{ } place] && went is not null)
                {
                    // A generator's document with no copy to open was not gone to.
                    if (DocumentUris.GeneratedName(place.Uri) is { } generated)
                    {
                        working?.Tell(false, AssistWords.GeneratedNotGiven(Words.Verbatim(generated)));
                    }
                    else
                    {
                        working?.Tell(true, went(place));
                    }
                }
            } : null;
        }
        catch (LanguageServerFailed failed)
        {
            return () =>
            {
                context.Failed(what ?? ActionTitles.GoToDeclaration, failed);
                working?.Tell(false, SharedWords.Failed(what ?? ActionTitles.GoToDeclaration, failed.Why));
            };
        }
    }

    /// <summary>Aspire's, a configuration read's, a localized key's, a JS interop call's and a Godot path's places first; then the server's, a Godot
    /// script's generated member going to the code's (<see cref="GodotGeneratedDeclaredAsync"/>), where a Dockerfile's
    /// FROM that names no stage goes to its image's registry page, a XAML element's generated field to its name, and any other
    /// place in a source generator's code, a type's generated parts among them, to its copy (<see cref="GeneratedCode"/>),
    /// from which the server is asked of the document it is copied from (<see cref="GeneratedCode.AskableAsync"/>).</summary>
    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (GeneratedCode.IsCopy(document.Path) && context.CSharp is { } service)
        {
            if (!service.IsReady)
            {
                return new Declared([], service.Unready(ActionTitles.GoToDeclaration, document));
            }
            TextSnapshot snapshot = document.Text.Snapshot;
            (LspDocument? generated, Words? why) = await service.Generated.AskableAsync(document);
            if (generated is null)
            {
                return new Declared([], why ?? Refusals.NoDeclaration);
            }
            // A generator running again may have moved the name since the offset was asked.
            return document.Text.Snapshot == snapshot ? await DeclaredAsync(document, offset, generated) : null;
        }
        return context.ServerOf(document)?.Lsp is { } lsp ? await DeclaredAsync(document, offset, lsp) : null;
    }

    /// <summary>Where Go to Declaration goes from an offset of a file as the server's document for it says: the file's own,
    /// or for a generator's code copied the document it is copied from, never opened in the server.</summary>
    internal async Task<Declared?> DeclaredAsync(OpenDocument document, int offset, LspDocument lsp)
    {
        if ((await AspireDeclaredAsync(lsp, document, offset) ?? await ConfigurationDeclaredAsync(lsp, document, offset) ?? await LocalizationDeclaredAsync(lsp, document, offset)
            ?? await JsInteropDeclaredAsync(lsp, document, offset) ?? await GodotDeclaredAsync(lsp, document, offset)) is { } own)
        {
            return own;
        }
        IReadOnlyList<LspLocation> found = await lsp.DefinitionAsync(offset);
        if (await GodotGeneratedDeclaredAsync(lsp, document, offset, found) is { } script)
        {
            return script;
        }
        if (found.Count == 0 && context.WebOf(document) is { Kind: WebServerKind.Dockerfile } && WebAssist.FromImageAt(document.Text.Snapshot, offset) is ({ } image, { } page))
        {
            return new Declared([], AssistWords.TheImage(Words.Verbatim(image))) { Page = page };
        }
        if (await xaml.NamedElementOfAsync(document, found, offset) is { } element && await xaml.XamlPlaceAsync(element, null) is ({ } place, _))
        {
            return new Declared(Declared.Served([place], ServerPlaces.Texts(context.Editors)), Refusals.NoDeclaration);
        }
        if (context.CSharp is not { } csharp)
        {
            return new Declared(found, Refusals.NoDeclaration);
        }
        // A project the folder has but C# does not load is declared in its own source, never its assembly's metadata stub.
        (found, bool onlyByName) = await UnloadedSources.OfAsync(found, csharp.UnloadedNow?.Invoke() ?? []);
        // One place of the person's is gone to straight, but from that place, where a generator's parts are all that's left to go to.
        IReadOnlyList<LspLocation> parts = found is [{ } only] && !(DocumentUris.Same(only.Uri, lsp.Uri) && only.Range.Holds(lsp.PositionOf(offset)))
            ? [] : await lsp.GeneratedPartsAsync(offset);
        return new Declared(await csharp.Generated.CopiedAsync([.. found.Union(parts)]), Refusals.NoDeclaration) { Note = onlyByName ? Refusals.OverloadNotInSource : null };
    }

    public override async Task<bool> UsagesAsync(int offset, bool inPopup)
    {
        await navigation.ServerUsagesAsync(offset, inPopup);
        return true;
    }

    /// <summary>A Godot name of a kind in a string (<see cref="ShowKindRename"/>) or a node a GetNode path names
    /// (<see cref="ShowNodeRename"/>), an Aspire resource's name in a string (the AppHost's declaration and its services'
    /// reads), else the server's rename.</summary>
    public override bool Rename(int caret)
    {
        if (context.Editors.Active is { } shown && InGodotFile() && (InGodotPath(caret) || InString(shown.Text.Snapshot, caret)))
        {
            bool path = InGodotPath(caret);
            IdeErrors.Observe(popups.Carried(ActionTitles.Rename.TrimmedEnd('…'), async () =>
            {
                if (!await ShowKindRename(shown, caret) && !(path && await ShowNodeRename(shown, caret)) && context.Editors.Active == shown)
                {
                    actions.ShowServerRename();
                }
            }, closeModal: false));
            return true;
        }
        if (AspireRoleOfShown != Aspire.AspireRole.None && context.Editors.Active is { } aspire && MayNameResource(caret))
        {
            IdeErrors.Observe(popups.Carried(ActionTitles.Rename.TrimmedEnd('…'), async () =>
            {
                if (!await ShowAspireRename(aspire, caret) && context.Editors.Active == aspire)
                {
                    actions.ShowServerRename();
                }
            }, closeModal: false));
            return true;
        }
        actions.ShowServerRename();
        return true;
    }
}
