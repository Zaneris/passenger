using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Features;
using Passenger.Xaml.Localization;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;
using Avalonia.Media;

namespace Passenger.App.CSharp;

/// <summary>The same popups and commands over a XAML file, answered by Passenger's own XAML (<see cref="XamlService"/>)
/// rather than a language server: completion as it is typed, after a tag's <c>&lt;</c>, a name's <c>.</c> or
/// <c>:</c>, a value's quotes and a markup extension's brace.</summary>
internal sealed partial class XamlAssist : LanguageAssist
{
    private readonly AssistContext context;
    private readonly PopupPlacement popups;
    private readonly CodeCompletion completion;
    private readonly ParameterInfo parameters;
    private readonly CodeActions actions;
    /// <summary>The XAML items of the last list made, by its rows' items, which a commit and a badge look up.</summary>
    private readonly Dictionary<CompletionItem, XamlItem> xamlOffered = [];

    /// <summary>The XAML file, its text's version and the caret its last list was asked at, until that list closes (one that
    /// found nothing stays), so a list made from the project as it was is asked again once the project is read anew.</summary>
    private (XamlDocument Xaml, int Version, int Caret)? xamlAsked;

    public XamlAssist(AssistContext context, PopupPlacement popups, CodeCompletion completion, ParameterInfo parameters, CodeActions actions)
    {
        this.context = context;
        this.popups = popups;
        this.completion = completion;
        this.parameters = parameters;
        this.actions = actions;
        completion.Closed += (_, _) => xamlAsked = null;
    }

    private Passenger.Editor.CodeEditor Editor => context.Editor;

    /// <summary>The XAML code style as Settings leaves it, which a file's .editorconfig overrides.</summary>
    public XamlFormatSettings XamlFormat { get; set; } = new();

    /// <summary>Enter between an attribute's empty quotes in a file of a project, where it may write a property element (<see cref="PropertyElementTyping"/>).</summary>
    public override bool FormatsTyped(string typed) => typed == "\n" && context.Editors.Active?.Language == Passenger.Languages.Language.Xaml && context.XamlCurrent is not null
        && Editor.Selections is { HasMultiple: false, Primary: { IsEmpty: true, Caret: int caret } } && PropertyElementTyping.Takes(Editor.Document.Snapshot, caret);

    /// <summary>The attribute Enter broke the line in between its empty quotes written as a property element where the file's
    /// types read it as a property's, joined to Enter's step of Undo, the caret inside it.</summary>
    public override void FormatLineBreak()
    {
        if (context.Editors.Active is { } shown && shown.Language == Passenger.Languages.Language.Xaml && context.XamlOf(shown) is { } xaml
            && Editor.Selections is { HasMultiple: false, Primary: { IsEmpty: true, Caret: int caret } })
        {
            IdeErrors.Observe(PropertyElementAsync(Editor, shown, xaml, caret));
        }
    }

    /// <summary>The property element for the attribute Enter broke the line in at <paramref name="caret"/>, read against the
    /// file's types as the text stands, made only where it still stands so. Held as the window's work until made or let go.</summary>
    private static async Task PropertyElementAsync(Passenger.Editor.CodeEditor editor, OpenDocument shown, XamlDocument xaml, int caret)
    {
        using (BackgroundWork.Scope())
        {
            TextSnapshot asked = shown.Text.Snapshot;
            if (await xaml.FileAsync() is { } file && ReferenceEquals(shown.Text.Snapshot, asked)
                && PropertyElementTyping.Written(file, asked, caret, shown.LineEnding, shown.Indentation.Options.Unit) is ({ } edits, int at))
            {
                editor.FormatKeyAt(asked, edits, at);
            }
        }
    }

    public override bool Typed(string text)
    {
        if (context.XamlCurrent is null)
        {
            return false;
        }
        char last = OpenOnName(context, completion, text, XamlTrigger(text));
        // A call's bracket or comma typed in x:Code shows its signatures, as in a C# file.
        parameters.AfterTyped(last);
        return true;
    }

    public override async Task<bool> CompleteAsync(string? trigger, bool incomplete)
    {
        if (context.XamlCurrent is not { } xaml)
        {
            return false;
        }
        await StartXamlCompletion(xaml);
        return true;
    }

    public override void Commit(CompletionItem item, int start)
    {
        if (xamlOffered.TryGetValue(item, out XamlItem? offered))
        {
            CommitXaml(offered, start);
        }
    }

    /// <summary>A XAML colour's badge, the colour itself; null for any other item.</summary>
    public override IBrush? Swatch(CompletionItem item) =>
        xamlOffered.TryGetValue(item, out XamlItem? offered) ? CodeAssist.Swatch(offered.Colour) : null;

    /// <summary>The hover card's words for a XAML name, then each language's value of a localized string; in a C#
    /// expression or x:Code, C#'s card of what its name reads.</summary>
    public override async Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel)
    {
        if (context.XamlOf(document) is not { } xaml)
        {
            return false;
        }
        if ((await ExpressionCardAsync(xaml, offset) ?? await CodeCardAsync(xaml, offset)) is { } read)
        {
            if (!cancel.IsCancellationRequested)
            {
                card.AddHover(new Hover { Contents = JsonSerializer.SerializeToElement(new { kind = "markdown", value = read }) });
            }
            return true;
        }
        if (await XamlDescription(xaml, offset) is { } described && !cancel.IsCancellationRequested)
        {
            card.AddCode(Words.Verbatim(described));
        }
        if (await XamlLocalizationHoverAsync(xaml, offset) is { } languages && !cancel.IsCancellationRequested)
        {
            card.AddText(languages);
        }
        return true;
    }

    public override async Task<Action?> DefinitionAsync(int offset) => context.XamlCurrent is { } xaml ? await XamlGoTo(xaml, offset) : null;

    /// <summary>Where Go to Declaration goes from a XAML name, every place had at once: the project's source or XAML, a
    /// library's type decompiled (read only), the theme's XAML from its Source Link, a localized string's entry in each
    /// language's file; why not, where none of them can be had.</summary>
    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (context.XamlOf(document) is not { } xaml)
        {
            return null;
        }
        if ((await ExpressionPlaceAsync(xaml, offset) ?? await CodePlaceAsync(xaml, offset)) is { } expression)
        {
            return expression.Place is { } reached
                ? new Declared(Declared.Served([reached], ServerPlaces.Texts(context.Editors)), Refusals.NoDeclaration)
                : new Declared([], expression.Said ?? Refusals.NoDeclaration);
        }
        if (await XamlSymbolAt(xaml, offset, null) is not { } found)
        {
            return new Declared([], Refusals.NoDeclaration);
        }
        List<(string Path, TextPosition Position)> places = [];
        List<Words> unreached = [];
        foreach (XamlTarget target in (IReadOnlyList<XamlTarget>)[.. found.Symbol.Targets, .. await XamlLocalizedTargetsAsync(found.File, offset)])
        {
            ((string Path, TextPosition Position)? place, Words? said) = await XamlPlaceAsync(target, found.File);
            if (place is { } reached)
            {
                places.Add(reached);
            }
            else if (said is not null)
            {
                unreached.Add(said);
            }
        }
        return new Declared(Declared.Served(places, ServerPlaces.Texts(context.Editors)), places.Count == 0 && unreached.Count > 0
            ? AssistWords.DeclarationUnreached(Words.Verbatim(found.Symbol.Name), unreached.Aggregate(Clauses.Then)) : Refusals.NoDeclaration);
    }

    public override async Task<bool> UsagesAsync(int offset, bool inPopup)
    {
        if (context.XamlCurrent is not { } xaml)
        {
            return false;
        }
        await XamlUsages(xaml, offset, inPopup);
        return true;
    }

    public override bool Rename(int caret)
    {
        if (context.XamlCurrent is not { } xaml || context.Editors.Active is null)
        {
            return false;
        }
        IdeErrors.Observe(popups.Carried(ActionTitles.Rename.TrimmedEnd('…'), () => XamlRename(xaml), closeModal: false));
        return true;
    }

    /// <summary>Any XAML or XML file, of a project Passenger reads or not, by Passenger's own layout.</summary>
    public override async Task<CodeActions.Reformatted?> FormatAsync(OpenDocument document, TextRange? within) =>
        LaysOut(document.Path) ? await ReformatMarkupAsync(document, within, ActionTitles.Reformat) : null;

    /// <summary>Whether Reformat Code lays a file out by Passenger's own layout of XAML and XML: a file of a language read
    /// as XML (XAML, an MSBuild file, a NuGet.config, a .resx, an .xlf, any XML).</summary>
    public static bool LaysOut(string path) => Passenger.Languages.Language.ForPath(path).Markup == MarkupKind.Xml;

    /// <summary>Whether what was just typed in a XAML file opens completion: a tag's '&lt;' (or its end tag's '/'), a
    /// name's '.' or ':', a value's opening quote or a markup extension's brace or comma.</summary>
    private bool XamlTrigger(string typed)
    {
        if (typed.Length != 1)
        {
            return false;
        }
        TextSnapshot text = Editor.Document.Snapshot;
        int caret = Editor.Selections.Primary.Caret;
        char before = caret >= 2 ? text[caret - 2] : '\0';
        return typed[0] switch
        {
            '<' or '.' or ':' or '{' or '#' => true,
            '/' => before == '<',
            '"' or '\'' => before == '=',
            ' ' or ',' => InsideBraces(text, caret),
            _ => false,
        };
    }

    /// <summary>Whether the caret is between a value's markup extension braces, where a space or comma starts its next
    /// argument.</summary>
    private static bool InsideBraces(TextSnapshot text, int caret)
    {
        int open = 0;
        for (int at = caret - 1; at >= 0 && at > caret - 400; at--)
        {
            char c = text[at];
            if (c is '"' or '\'' or '\n' or '>' or '<')
            {
                return false;
            }
            if (c == '}')
            {
                open--;
            }
            else if (c == '{' && ++open > 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The XAML list for the caret, in place of the server's.</summary>
    private async Task StartXamlCompletion(XamlDocument xaml)
    {
        CancellationTokenSource cancel = completion.Asking();
        int caret = Editor.Selections.Primary.Caret;
        TextDocument asked = Editor.Document;
        (XamlDocument, int, int) at = (xaml, asked.Version, caret);
        xamlAsked = at;
        // The project's types still read for the list are said as completion's stage, gone as it comes.
        Action<Words?> stages = context.Work?.Waits(AppActions.Complete, context.Say) ?? (_ => { });
        if (xaml.Reading is { } reading)
        {
            stages(reading);
        }
        try
        {
            (int Start, IReadOnlyList<(CompletionItem Item, XamlItem Offered)> Items, bool Head)? code = await ExpressionItemsAsync(xaml, caret, cancel.Token)
                ?? await CodeItemsAsync(xaml, caret, cancel.Token);
            // In an expression's code the server's list stands alone; in the name it starts with, a markup extension's may still be meant.
            XamlCompletionList? list = code is { Head: false } ? null : await xaml.CompleteAsync(caret, cancel.Token);
            if (cancel.IsCancellationRequested || Editor.Document != asked)
            {
                return;
            }
            if ((list is null || list.Items.Count == 0) && (code is null || code.Value.Items.Count == 0))
            {
                completion.Close();
                // Nothing, perhaps for want of the types a restore landing now brings: asked again once the project is read anew.
                xamlAsked = at;
                return;
            }
            xamlOffered.Clear();
            List<CompletionItem> items = [];
            // Each attribute's kind, which the list's filters narrow by as a member list's after its dot.
            Dictionary<CompletionItem, MemberKinds> kinds = [];
            foreach (XamlItem offered in list?.Items ?? [])
            {
                // Beside an expression's code, the markup extensions its name may still become come first.
                CompletionItem item = new() { Label = offered.Label, Kind = KindOf(offered.Kind), Said = offered.Detail, SortText = code is null ? null : "!" + offered.Label };
                xamlOffered[item] = offered;
                items.Add(item);
                kinds[item] = MemberKindOf(offered.Kind);
            }
            foreach ((CompletionItem item, XamlItem offered) in code?.Items ?? [])
            {
                xamlOffered[item] = offered;
                items.Add(item);
            }
            int start = Math.Min(list?.Start ?? int.MaxValue, code?.Start ?? int.MaxValue);
            completion.Open(new CodeCompletion.Completion(items, Math.Min(start, Editor.Selections.Primary.Caret), [], false)
            {
                Own = this,
                WordCharacters = list?.WordCharacters ?? string.Empty,
                KindOf = item => kinds.GetValueOrDefault(item),
            });
        }
        catch (OperationCanceledException)
        {
            // Typed on: the list is asked for again.
        }
        finally
        {
            stages(null);
        }
    }

    /// <summary>A XAML project was read anew (its restore landed, a file it reads was written): a list shown in one of
    /// its files, or asked there and found empty at the caret as it still stands, was made from the project as it was,
    /// so it is asked again of the project as it is.</summary>
    public void ProjectRead(XamlProject project)
    {
        if (xamlAsked is not (XamlDocument xaml, int version, int caret) || context.XamlCurrent != xaml
            || !Passenger.Core.PathNames.Same(xaml.Loading.ProjectPath, project.Inputs.ProjectPath))
        {
            return;
        }
        if (completion.IsOpen || (Editor.Document.Version == version && Editor.Selections.Primary.Caret == caret))
        {
            IdeErrors.Observe(completion.Start(null));
        }
    }

    /// <summary>A XAML item put in place of what was typed from <paramref name="start"/>: a snippet's caret where its
    /// <c>$0</c> is, any other's after it, and completion opened again when the item says (a property's values once its
    /// quotes are in).</summary>
    private void CommitXaml(XamlItem item, int start)
    {
        int caret = Editor.Selections.Primary.Caret;
        TextRange replaced = TextRange.FromBounds(start, Math.Max(start, caret));
        WriteOver(context, completion, replaced, item.Insert, item.IsSnippet, item.Reopen);
    }

    /// <summary>The name at an offset and its file, read as the file stands; null where there is none, said in the status
    /// bar for a command (<paramref name="none"/>).</summary>
    private async Task<(XamlFile File, XamlSymbol Symbol)?> XamlSymbolAt(XamlDocument xaml, int offset, Words? none)
    {
        XamlFile? file = await xaml.FileAsync();
        XamlSymbol? symbol = file is null ? null : await BackgroundWork.Run(() => XamlNavigation.At(file, offset));
        if (file is null || symbol is null || symbol.Targets.Count == 0)
        {
            if (none is not null)
            {
                context.Say(none);
            }
            return null;
        }
        return (file, symbol);
    }

    /// <summary>Go to Declaration in XAML: straight to the one place a name leads, or the places to choose from (a localized
    /// string's generated property and each language's entry of its key).</summary>
    private async Task<Action> XamlGoTo(XamlDocument xaml, int offset)
    {
        if ((await ExpressionPlaceAsync(xaml, offset) ?? await CodePlaceAsync(xaml, offset)) is { } expression)
        {
            return () => ArriveAt(expression);
        }
        if (await XamlSymbolAt(xaml, offset, null) is not { } found)
        {
            return () => context.Say(Refusals.NoDeclaration);
        }
        IReadOnlyList<XamlTarget> targets = [.. found.Symbol.Targets, .. await XamlLocalizedTargetsAsync(found.File, offset)];
        if (targets.Count == 1)
        {
            ((string Path, TextPosition Position)? Place, Words? Said) only = await XamlPlaceAsync(targets[0], found.File);
            return () => ArriveAt(only);
        }
        List<Choice> choices = [.. targets.Select(t => new Choice(Words.Verbatim(t.Name), t.Path is { } path ? Words.Verbatim(Path.GetFileName(path))
            : t.Kind == XamlTargetKind.Theme ? AssistWords.Theme : Words.Verbatim(t.Type?.Origin.AssemblyName ?? string.Empty), t))];
        return () => popups.ShowModal(new ChoicePopup(AssistWords.DeclarationsOf(Words.Verbatim(found.Symbol.Name)), choices), offset, ActionTitles.GoToDeclaration,
            choice => choice?.Value is XamlTarget target ? Arrive(target, found.File) : Task.CompletedTask);
    }

    /// <summary>Where in the theme library's own XAML (Fluent's) a control's theme, a part of its template, or a
    /// resource the theme defines is written, its file had from the library's Source Link (to open read-only), and what
    /// to say of it; no place, and why, where it cannot be had: from the files compiled into the theme, then those its
    /// root (FluentTheme.xaml) and each control list it holds or merges in (FluentControls.xaml, holding Button.xaml)
    /// merge in, as their text says.</summary>
    internal async Task<((string Path, TextPosition Position)? Place, Words Said)> ThemePlaceAsync(XamlTarget target, XamlFile file)
    {
        if (context.Xaml?.Invoke() is not { } service)
        {
            return (null, Refusals.NoFolder);
        }
        Passenger.Xaml.Metadata.AssemblyTypes? theme = file.Types.Assemblies.Where(a => a.Name.Contains(".Themes.", StringComparison.Ordinal) && a.XamlFiles.Count > 0)
            .OrderBy(a => a.Name.EndsWith(".Fluent", StringComparison.Ordinal) ? 0 : 1).FirstOrDefault();
        if (theme is null)
        {
            return (null, AssistWords.NoThemeToRead);
        }
        Said said = new();
        string assembly = LibrarySources.Implementation(theme.Path);
        List<string> known = [.. theme.XamlFiles.Union(theme.ClassXamlFiles, StringComparer.Ordinal)];
        // What the theme's root merges in, where a resource the controls' files share is kept.
        List<string> merged = [];
        Task<string?> Fetch(string path) => LibraryFileAsync(service, new LibraryFile(theme.Name, assembly, path), said);
        IReadOnlyList<string> names = target.Type is { } type ? [.. file.Types.SelfAndBases(type).Select(t => t.Name)] : [];
        string? Named() => names.Select(n => known.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f) == n)).FirstOrDefault(f => f is not null);
        IEnumerable<string> Candidates()
        {
            if (target.Type is not null)
            {
                return Named() is { } named ? [named] : [];
            }
            if (target.Part is not { } key)
            {
                return [];
            }
            return known.Where(f => key.StartsWith(Path.GetFileNameWithoutExtension(f), StringComparison.Ordinal)).OrderByDescending(f => Path.GetFileNameWithoutExtension(f).Length)
                .Concat(merged).Concat(known.Where(f => f.Contains("/Accents/", StringComparison.Ordinal)));
        }
        HashSet<string> tried = new(StringComparer.Ordinal);
        async Task<(string Path, TextPosition Position, Words Said)?> FoundAsync()
        {
            foreach (string candidate in Candidates().Distinct(StringComparer.Ordinal).Where(c => !tried.Contains(c)).ToList())
            {
                if (tried.Count >= 12)
                {
                    break;
                }
                tried.Add(candidate);
                if (await Fetch(candidate) is { } local && EditorArea.ReadText(local) is { } text && XamlNavigation.ThemePlace(target, text) is { } at)
                {
                    return (local, TextSnapshot.From(text).GetPosition(at), AssistWords.FromSourceLink(Words.Verbatim(theme.Name), Words.Verbatim(candidate.TrimStart('/'))));
                }
            }
            return null;
        }
        bool namedFor = target.Type is not null ? Named() is not null
            : target.Part is { } part && known.Any(f => part.StartsWith(Path.GetFileNameWithoutExtension(f), StringComparison.Ordinal));
        (string Path, TextPosition Position, Words Said)? found = namedFor ? await FoundAsync() : null;
        if (found is null)
        {
            static bool ControlList(string path) => path.EndsWith("Controls.xaml", StringComparison.Ordinal);
            Queue<string> hubs = new(theme.ClassXamlFiles.Concat(theme.XamlFiles.Where(ControlList)).Distinct(StringComparer.Ordinal));
            HashSet<string> read = new(StringComparer.Ordinal);
            while (hubs.TryDequeue(out string? hub))
            {
                if (read.Add(hub) && await Fetch(hub) is { } local)
                {
                    List<string> included = [.. Included(EditorArea.ReadText(local) ?? string.Empty, hub, theme.Name)];
                    known.AddRange(included.Where(f => !known.Contains(f)));
                    merged.AddRange(theme.ClassXamlFiles.Contains(hub) ? included.Where(f => !merged.Contains(f)) : []);
                    foreach (string list in included.Where(ControlList))
                    {
                        hubs.Enqueue(list);
                    }
                }
            }
            found = await FoundAsync();
        }
        return found is { } place ? ((place.Path, place.Position), place.Said) : (null, said.Last ?? AssistWords.NotInThemeXaml(Words.Verbatim(target.Name), Words.Verbatim(theme.Name)));
    }

    /// <summary>A library's file had through its Source Link (<see cref="ILibraryFiles"/>), the one way XAML has one, said in
    /// the status bar as it is read; null where it cannot be had, with why in <paramref name="said"/>.</summary>
    private Task<string?> LibraryFileAsync(XamlService service, LibraryFile file, IProgress<Words> said)
    {
        context.Say(AssistWords.ReadingFromSourceLink(Words.Verbatim(file.AssemblyName), Words.Verbatim(file.Path.TrimStart('/'))));
        return service.LibraryFiles.FileAsync(file.Assembly, file.AssemblyName, file.Path, said, CancellationToken.None);
    }

    /// <summary>Where a library's file an include or asset path names is once had through its Source Link (to open
    /// read-only), and what to say of it; no place, and why, where it cannot be had.</summary>
    private async Task<((string Path, TextPosition Position)? Place, Words? Said)> LibraryFilePlaceAsync(LibraryFile file)
    {
        if (context.Xaml?.Invoke() is not { } service)
        {
            return (null, Refusals.NoFolder);
        }
        Said said = new();
        string assembly = await BackgroundWork.Run(() => LibrarySources.Implementation(file.Assembly));
        return await LibraryFileAsync(service, file with { Assembly = assembly }, said) is { } local
            ? ((local, new TextPosition(0, 0)), AssistWords.FromSourceLink(Words.Verbatim(file.AssemblyName), Words.Verbatim(file.Path.TrimStart('/'))))
            : (null, said.Last ?? Refusals.NoDeclaration);
    }

    /// <summary>The files a theme's XAML merges in, as paths in its project: avares:// ones of its own assembly, and those
    /// beside the file.</summary>
    private static IEnumerable<string> Included(string text, string from, string assembly)
    {
        string folder = from[..(from.LastIndexOf('/') + 1)];
        foreach (string source in XamlNavigation.ThemeIncludes(text))
        {
            string own = $"avares://{assembly}/";
            if (source.StartsWith(own, StringComparison.Ordinal))
            {
                yield return "/" + source[own.Length..];
            }
            else if (!source.Contains("://", StringComparison.Ordinal))
            {
                yield return source.StartsWith('/') ? source : folder + source;
            }
        }
    }

    /// <summary>The last reason a library file could not be had, kept as it is said.</summary>
    private sealed class Said : IProgress<Words>
    {
        public Words? Last { get; private set; }

        public void Report(Words value) => Last = value;
    }

    /// <summary>Goes where a XAML name leads (<see cref="XamlPlaceAsync"/>), saying in the status bar what there is to say.</summary>
    internal async Task Arrive(XamlTarget target, XamlFile? file = null) => ArriveAt(await XamlPlaceAsync(target, file));

    private void ArriveAt(((string Path, TextPosition Position)? Place, Words? Said) reached)
    {
        if (reached.Place is { } found)
        {
            context.Navigate(found);
        }
        if (reached.Said is { } said)
        {
            context.Say(said);
        }
    }

    /// <summary>Where a XAML name leads: a place in the project's source, a range of a file, a source generator's code (its
    /// read-only copy) for a type or member of the project's own that only generated code declares, a library's type or
    /// member as the C# language server declares it (<see cref="LibraryPlaceAsync"/>), else decompiled by Passenger (a file
    /// to open read-only), the theme's own XAML or a library's file an include names from its Source Link; with what to say of
    /// it, or why there is none.</summary>
    internal async Task<((string Path, TextPosition Position)? Place, Words? Said)> XamlPlaceAsync(XamlTarget target, XamlFile? file)
    {
        if (target.Kind == XamlTargetKind.Theme && file is not null)
        {
            return await ThemePlaceAsync(target, file);
        }
        if (target.Library is { } library)
        {
            return await LibraryFilePlaceAsync(library);
        }
        if (target.Place is { } place)
        {
            return ((place.Path, ServerPlaces.PositionOf(context.Editors, place.Path, new LspPosition(place.Line, place.Column))), null);
        }
        if (target.Path is { } path)
        {
            return ((path, target.Range is { } range ? PositionIn(path, range.Start) : new TextPosition(0, 0)), null);
        }
        if (target.Type is { } type)
        {
            // The project's own types: those its C# declares, those generated code alone declares, and its build's.
            if ((type.Origin.AssemblyPath is null || type.Origin.AssemblyName == file?.Types.AssemblyName) && await GeneratedPlaceAsync(type, target.Member) is { } generated)
            {
                return (generated, null);
            }
            if (type.Origin.Place is { } declared)
            {
                return ((declared.Path, ServerPlaces.PositionOf(context.Editors, declared.Path, new LspPosition(declared.Line, declared.Column))), null);
            }
            if (file is not null && await LibraryPlaceAsync(type, target.Member, file) is { } served)
            {
                return (served, null);
            }
            (string Path, TextPosition Position)? opened = await BackgroundWork.Run(() => LibrarySources.Decompile(type, target.Member));
            return opened is { } decompiled ? (decompiled, null) : (null, AssistWords.NotDecompiled(Words.Verbatim(type.FullName), Words.Verbatim(type.Origin.AssemblyName)));
        }
        return (null, null);
    }

    /// <summary>Whether a XAML name leads to a library's type or member, which <see cref="LibraryPlaceAsync"/> asks the C#
    /// language server for: one of an assembly that is not the file's project's own, with no source Passenger knows.</summary>
    internal static bool NamesLibrary(XamlTarget target, XamlFile file) => target is { Kind: XamlTargetKind.Type or XamlTargetKind.Member, Place: null }
        && target.Type?.Origin is { Place: null, AssemblyPath: not null } origin && origin.AssemblyName != file.Types.AssemblyName;

    /// <summary>Where the C# language server declares a library's type, or a member of it, that a XAML file names, as Go to
    /// Declaration finds it in C#: its source in the solution, else the code the server writes of its metadata, which the
    /// server reads on from as it reads C#. Null where no server can say (none runs, it has yet to load the folder, or it
    /// runs without Passenger's extension) or the compilation of the file's project has no such type: Passenger's own
    /// decompiled copy goes there in its place.</summary>
    private async Task<(string Path, TextPosition Position)?> LibraryPlaceAsync(ClrType type, ClrMember? member, XamlFile file)
    {
        if (await LibraryDeclaredAsync(type, member, file) is not { } place)
        {
            return null;
        }
        string path = DocumentUris.ToPath(place.Uri);
        return (path, ServerPlaces.PositionOf(context.Editors, path, place.Range.Start));
    }

    /// <summary>Where the C# language server declares a library's type or member a XAML file names (<see
    /// cref="LibraryPlaceAsync"/>), in the server's lines.</summary>
    private async Task<LspLocation?> LibraryDeclaredAsync(ClrType type, ClrMember? member, XamlFile file)
    {
        string? kind = member?.Kind switch
        {
            MemberKind.Property => "P",
            MemberKind.Field => "F",
            MemberKind.Method => "M",
            MemberKind.Event => "E",
            _ => null,
        };
        // A library's own XAML is asked of the project it is read for.
        return context.CSharp is { } csharp
            ? await csharp.LibraryDeclaredAsync(file.Project.Inputs.ReadFor ?? file.Path, type.FullName, kind is null ? null : member!.Name, kind)
            : null;
    }

    /// <summary>Where a source generator's code declares a type of the project's own, or a member of it (<paramref name="member"/>),
    /// as the server's compilation has it: in the code's read-only copy (<see cref="GeneratedCode"/>). Null where no generator
    /// declares it, or no server can say.</summary>
    private async Task<(string Path, TextPosition Position)?> GeneratedPlaceAsync(ClrType type, ClrMember? member)
    {
        if (context.CSharp is not { Session: { IsLoaded: true, Server.ExtensionProblem: null } session } csharp)
        {
            return null;
        }
        // A type and a property, field or event by their documentation ids; a method by its name, of whichever overload, and an extension property by its class's.
        string declaring = type.FullName.Replace('+', '.');
        string named = member switch
        {
            null or { Kind: MemberKind.Constructor } => $"T:{declaring}",
            { Receiver: not null } => $"{declaring}.{member.Name}",
            { Kind: MemberKind.Property } => $"P:{declaring}.{member.Name}",
            { Kind: MemberKind.Field } => $"F:{declaring}.{member.Name}",
            { Kind: MemberKind.Event } => $"E:{declaring}.{member.Name}",
            _ => $"{declaring}.{member.Name}",
        };
        try
        {
            if ((await session.SymbolsNamedAsync(named, 5)).Symbols.FirstOrDefault(s => s.Generated is not null && s.At is not null) is not { Generated: { } uri, At: { } at })
            {
                return null;
            }
            LspPosition start = new(at.Line, at.Character);
            LspLocation copied = (await csharp.Generated.CopiedAsync(await session.WrittenAsync([new LspLocation(uri, new LspRange(start, start))])))[0];
            if (DocumentUris.GeneratedName(copied.Uri) is not null)
            {
                return null;
            }
            string path = DocumentUris.ToPath(copied.Uri);
            return (path, ServerPlaces.PositionOf(context.Editors, path, copied.Range.Start));
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>Where an offset of a file is: in its open text, else its text on disk.</summary>
    private TextPosition PositionIn(string path, int offset)
    {
        TextSnapshot text = context.Editors.TextOf(path) ?? TextSnapshot.Empty;
        return text.GetPosition(Math.Min(offset, text.Length));
    }

    /// <summary>A range of a file as a place for the Find window, which reads it in the server's lines as the server's are.</summary>
    private LspLocation Location(string path, int start, int end) => Location(path, ServerPlaces.TextOf(context.Editors, path) ?? TextSnapshot.Empty, start, end);

    /// <summary>A range of a file's text as it was found in, in the server's lines.</summary>
    private static LspLocation Location(string path, TextSnapshot text, int start, int end) =>
        new(DocumentUris.FromPath(path), ServerLines.Of(text).RangeOf(TextRange.FromBounds(Math.Min(start, text.Length), Math.Min(end, text.Length))));

    /// <summary>Find Usages in XAML: from an expression or x:Code, where the folder's C# and XAML use the symbol it names
    /// (<see cref="ExpressionUsesAsync"/>, <see cref="CodeUsesAsync"/>); an element's name where the file names it and where
    /// its code-behind uses the field Avalonia or WPF makes for it; a resource key where any of the project's XAML uses it; a
    /// type or member of the folder's C# or a library's where its C# and XAML use it.</summary>
    private async Task XamlUsages(XamlDocument xaml, int offset, bool inPopup)
    {
        // The name asked of, wherever what is typed meanwhile moves it.
        using ChangeTracker asked = new(xaml.Document.Text);
        if ((await ExpressionUsesAsync(xaml, offset) ?? await CodeUsesAsync(xaml, asked.MapOffset(offset))) is { } coded)
        {
            if (coded.Uses.Count == 0)
            {
                context.Say(coded.None ?? AssistWords.NoUsagesFound);
            }
            else
            {
                context.ShowUsages(AssistWords.UsagesOf(Words.Verbatim(coded.Name)), coded.Uses, inPopup ? asked.MapOffset(offset) : null);
            }
            return;
        }
        if (await XamlSymbolAt(xaml, asked.MapOffset(offset), AssistWords.NoUsagesFound) is not { } found)
        {
            return;
        }
        (XamlFile file, XamlSymbol symbol) = found;
        if (await XamlUsesAsync(file, symbol) is not { } usages)
        {
            context.Say(XamlUsesWhat);
            return;
        }
        if (usages.Count == 0)
        {
            context.Say(AssistWords.NoUsagesFound);
            return;
        }
        context.ShowUsages(AssistWords.UsagesOf(Words.Verbatim(symbol.Name)), usages, inPopup ? asked.MapOffset(offset) : null);
    }

    /// <summary>What Find Usages finds in XAML, said where it finds nothing else.</summary>
    internal static Words XamlUsesWhat => AssistWords.XamlUsesWhat;

    /// <summary>Where a XAML name is used: an element's name where the file names it, where its code-behind uses its field
    /// and where a MAUI page's expressions read it; a resource key where any of the project's XAML uses it, its definitions
    /// included; a type or member the folder's C# declares, or a library's the C# language server declares (<see
    /// cref="LibraryDeclaredAsync"/>), where Find Usages from its declaration finds it. Null for any other name.</summary>
    internal async Task<IReadOnlyList<LspLocation>?> XamlUsesAsync(XamlFile file, XamlSymbol symbol)
    {
        List<LspLocation> usages = [];
        if (symbol.Named is { } named)
        {
            usages.AddRange(await ElementUsesAsync(file, named.Value));
        }
        else if (symbol.Targets.Count > 0 && symbol.Targets[0].Kind == XamlTargetKind.Resource)
        {
            string key = symbol.Name;
            OpenTexts texts = context.Editors.Texts();
            foreach (string path in file.Project.Files.Keys.Order(StringComparer.Ordinal))
            {
                string text = texts.Text(path) ?? string.Empty;
                if (!text.Contains(key, StringComparison.Ordinal))
                {
                    continue;
                }
                XmlTree tree = await BackgroundWork.Run(() => XmlTree.Parse(text));
                usages.AddRange(XamlNavigation.ResourceUses(tree, key).Select(r => Location(path, r.Start, r.End)));
            }
            usages.AddRange(symbol.Targets.Where(t => t.Path is not null && t.Range is not null).Select(t => Location(t.Path!, t.Range!.Value.Start, t.Range.Value.End)));
        }
        else if (symbol.Targets.FirstOrDefault(t => t.Kind is XamlTargetKind.Type or XamlTargetKind.Member && t.Place is not null) is { Place: { } declared })
        {
            usages.AddRange(await DeclaredUsesAsync(declared));
        }
        else if (symbol.Targets.FirstOrDefault(t => NamesLibrary(t, file)) is { Type: { } type } library && await LibraryDeclaredAsync(type, library.Member, file) is { } served)
        {
            usages.AddRange(await DeclaredUsesAsync(new SourcePlace(DocumentUris.ToPath(served.Uri), served.Range.Start.Line, served.Range.Start.Character)));
        }
        else
        {
            return null;
        }
        return usages;
    }

    /// <summary>Where an element's name is used: where its file names it, where its code-behind uses the field made for it,
    /// and where a MAUI page's C# expressions read it.</summary>
    private async Task<IReadOnlyList<LspLocation>> ElementUsesAsync(XamlFile file, string name) =>
    [
        .. XamlNavigation.NameUses(file, name).Select(r => Location(file.Path, r.Start, r.End)),
        .. (await CodeBehindUses(file, name)).Uses,
        .. await ElementReadsAsync(file, name, ServerPlaces.TextOf(context.Editors, file.Path) ?? TextSnapshot.Empty),
    ];

    /// <summary>The usages of the C# symbol declared at a place of the folder's code, as Find Usages finds them from its
    /// declaration: the server's, from the file as the editor has it, with XAML's; none from a server not loaded.</summary>
    private async Task<IReadOnlyList<LspLocation>> DeclaredUsesAsync(SourcePlace declared)
    {
        if (context.CSharp?.Session is not { IsLoaded: true } session || context.Editors.TextOf(declared.Path) is not { } text)
        {
            return [];
        }
        OpenDocument? open = context.Editors.Find(declared.Path);
        LspDocument? shown = null;
        try
        {
            LspDocument server = open is not null && context.CSharp?.For(open)?.Lsp is { } attached ? attached : shown = session.Open(declared.Path, new TextDocument(text.ToString()));
            int offset = server.OffsetOf(new LspPosition(declared.Line, declared.Column));
            return [.. await server.ReferencesAsync(offset), .. await CodeUsesAsync(await server.SymbolAtAsync(offset), declared.Path)];
        }
        catch (LanguageServerFailed)
        {
            return [];
        }
        finally
        {
            shown?.Dispose();
        }
    }

    /// <summary>Whether XAML may use what a C# file declares: a project holding or referencing the file's may hold XAML
    /// Passenger reads, as far as the projects' folders are known to.</summary>
    internal bool MayUseCodeOf(OpenDocument document) => document.Language == Languages.Language.CSharp && context.Xaml?.Invoke() is { } xaml
        && context.CSharp is { } csharp && xaml.MayHoldXaml(csharp.ProjectsUsing(document.Path));

    /// <summary>Whether XAML may use what a C# file declares (<see cref="MayUseCodeOf"/>), its projects' folders walked for
    /// XAML first where not yet known.</summary>
    internal async Task<bool> HoldsXamlUsingAsync(OpenDocument document) =>
        MayUseCodeOf(document) && await context.Xaml!.Invoke()!.HoldsXamlAsync(context.CSharp!.ProjectsUsing(document.Path));

    /// <summary>Where XAML uses the C# symbol at an offset of a C# file (<see cref="CodeUsesAsync(Roslyn.Extension.NamedSymbol?, string, Action{Words}?)"/>);
    /// none for any other file.</summary>
    internal async Task<IReadOnlyList<LspLocation>> CodeUsesAsync(OpenDocument document, LspDocument lsp, int offset, Action<Words>? reading = null) =>
        document.Language == Languages.Language.CSharp ? await CodeUsesAsync(await lsp.SymbolAtAsync(offset), document.Path, reading) : [];

    /// <summary>Where the XAML of the projects that can use it (<see cref="UsedAs"/>) uses a C# symbol the server named, as
    /// places for the Find window (<see cref="XamlService.UsesAsync"/>): a binding's path, a handler, a type in a tag or a
    /// value, <c>x:Static</c>'s member, an attribute's property or event, an element making one by its constructor; a field generated for an element, that element's
    /// name and reads (<see cref="ElementFieldUsesAsync"/>), its class's XAML found from <paramref name="near"/>, a file of
    /// its project, <paramref name="reading"/> told as it is read. None for a symbol XAML never names, or no XAML read.</summary>
    internal async Task<IReadOnlyList<LspLocation>> CodeUsesAsync(Roslyn.Extension.NamedSymbol? named, string near, Action<Words>? reading = null)
    {
        if (named is { Path: null, Id: { } field } && await ElementFieldUsesAsync(field, near) is { } element)
        {
            return element;
        }
        if (context.Xaml?.Invoke() is not { } xaml || context.CSharp is not { } csharp || UsedAs(named, csharp) is not ({ } symbol, { Count: > 0 } projects, { } id))
        {
            return [];
        }
        return [.. (await xaml.UsesAsync(projects, symbol, reading)).Concat(await xaml.ExpressionUsesAsync(projects, symbol, id)).Concat(await xaml.CodeBlockUsesAsync(projects, symbol, id))
            .SelectMany(file =>
        {
            ServerLines lines = ServerLines.Of(file.Text);
            string uri = DocumentUris.FromPath(file.Path);
            return file.Uses.Select(use => new LspLocation(uri, lines.RangeOf(use)));
        })];
    }

    /// <summary>A C# symbol the server named as XAML names it, with the projects that can use it and its documentation id:
    /// one the folder's code declares, by the project holding it and those referencing that one; a library's (a package's or
    /// the framework's), by every project. None for any other (a source generator's alone).</summary>
    private static (CodeSymbol Symbol, IReadOnlyList<string> Projects, string Id)? UsedAs(Roslyn.Extension.NamedSymbol? named, CSharpService csharp) => named switch
    {
        { Id: { } id, Path: { } declared, At: { } at } when CodeSymbol.Of(id, new SourcePlace(PathNames.Canonical(declared), at.Line, at.Character)) is { } symbol =>
            (symbol, csharp.ProjectsUsing(declared), id),
        { Id: { } id, Path: null, Generated: null } when CodeSymbol.Of(id, null) is { } symbol => (symbol, csharp.ProjectsUsingLibraries(), id),
        _ => null,
    };

    /// <summary>The edits the XAML of the projects that can use a C# symbol the server named takes as it is renamed to
    /// <paramref name="name"/> (<see cref="XamlService.RenamesAsync"/>, its read said through <paramref name="patience"/>), a
    /// MAUI page's C# expressions reading it among them (<see cref="XamlService.ExpressionUsesAsync"/>), each open file's in
    /// its text as the rename's request found it (<paramref name="asked"/>), by path; or why the rename cannot follow its
    /// uses. None for a symbol XAML never names, or with no XAML Passenger reads.</summary>
    internal async Task<(IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> Files, Words? Problem)> CodeRenameAsync(Roslyn.Extension.NamedSymbol? named,
        string name, Asked? asked, Patience? patience = null)
    {
        // Only what the folder's code declares is renamed: a library's symbol is the library's.
        if (named is not { Path: not null } || context.Xaml?.Invoke() is not { } xaml || context.CSharp is not { } csharp
            || UsedAs(named, csharp) is not ({ } symbol, { Count: > 0 } projects, { } id))
        {
            return ([], null);
        }
        Dictionary<string, TextSnapshot> held = new(PathNames.Comparer);
        foreach ((OpenDocument document, ChangeTracker tracker) in asked?.Trackers ?? new Dictionary<OpenDocument, ChangeTracker>())
        {
            held[document.Path] = tracker.Snapshot;
        }
        Func<string, TextSnapshot?> open = xaml.OpenSnapshots();
        TextSnapshot? Texts(string path) => held.TryGetValue(path, out TextSnapshot? text) ? text : open(path);
        IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits)> files;
        Words? problem;
        try
        {
            (files, problem) = await xaml.RenamesAsync(projects, symbol, name, Texts, patience is null ? null : patience.Say);
        }
        finally
        {
            patience?.Say(null);
        }
        if (problem is not null)
        {
            return ([], problem);
        }
        (IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits)> reads, Words? unfollowed) =
            ExpressionRenames(await xaml.ExpressionUsesAsync(projects, symbol, id, Texts), symbol, named.Name, name);
        if (unfollowed is not null)
        {
            return ([], unfollowed);
        }
        // An x:Code block's uses and declaration are C#'s own names, renamed as written.
        IEnumerable<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits)> blocks = (await xaml.CodeBlockUsesAsync(projects, symbol, id, Texts))
            .Select(f => (f.Path, f.Text, (IReadOnlyList<TextEdit>)[.. f.Uses.Select(u => new TextEdit(u.Start, u.Length, name))]));
        return ([.. files.Concat(reads).Concat(blocks).GroupBy(f => f.Path, PathNames.Comparer).Select(file =>
        {
            ServerLines lines = ServerLines.Of(file.First().Text);
            IEnumerable<TextEdit> edits = file.SelectMany(f => f.Edits).DistinctBy(e => e.Start);
            return (file.Key, (IReadOnlyList<LspTextEdit>)[.. edits.Select(e => new LspTextEdit(lines.RangeOf(new TextRange(e.Start, e.Length)), e.Text))]);
        })], null);
    }

    /// <summary>The edits XAML takes as a type is renamed by anything but Rename at its name, its file's rename or a code
    /// action's edit (<see cref="CodeRenameAsync(Roslyn.Extension.NamedSymbol?, string, Asked?, Patience?)"/>), asked before
    /// the C# changes; the server asked for the type only where a project that can use it holds XAML.</summary>
    internal async Task<(IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> Files, Words? Problem)> TypeRenameAsync(TypeRename.Named type,
        string name, Asked? asked, Patience? patience = null)
    {
        if (type.Id is not { } id || context.CSharp is not { Session: { IsLoaded: true } session } csharp || context.Xaml?.Invoke() is not { } xaml
            || csharp.ProjectsUsing(type.Declaring) is not [{ } project, ..] projects || !await xaml.HoldsXamlAsync(projects))
        {
            return ([], null);
        }
        return await CodeRenameAsync((await NamedInAsync(session, csharp, project, id)).FirstOrDefault(), name, asked, patience);
    }

    /// <summary>The symbols of a name a project declares, as another may declare one of the same name.</summary>
    private static async Task<IReadOnlyList<Roslyn.Extension.NamedSymbol>> NamedInAsync(RoslynSession session, CSharpService csharp, string project, string name) =>
        [.. (await session.SymbolsNamedAsync(name, 1000)).Symbols.Where(s => s.Path is { } path && csharp.ProjectsUsing(path) is [{ } holder, ..] && holder == project)];

    /// <summary>What follows members a code action's edit renames: their uses in XAML (<see cref="CodeRenameAsync(Roslyn.Extension.NamedSymbol?, string, Asked?, Patience?)"/>)
    /// and, in C#, those of what the MVVM Toolkit makes of one, asked before the C# changes. Passed over is a name that is no
    /// one member's: where its type, in any of its parts, goes on declaring the old one (an overload left as it was) or
    /// declared the new one before.</summary>
    internal async Task<(IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> Files, Words? Problem)> MembersRenameAsync(IReadOnlyList<TypeRename.Member> members, Asked? asked)
    {
        List<(string Path, IReadOnlyList<LspTextEdit> Edits)> files = [];
        if (context.CSharp is not { Session: { IsLoaded: true } session } csharp || context.Xaml?.Invoke() is not { } xaml)
        {
            return (files, null);
        }
        foreach (IGrouping<(string Holder, string Old), TypeRename.Member> renamed in members.GroupBy(m => (m.Holder, m.Old)))
        {
            TypeRename.Member member = renamed.First();
            if (renamed.Any(m => m.Name != member.Name) || csharp.ProjectsUsing(member.Path) is not [{ } project, ..] projects || !await xaml.HoldsXamlAsync(projects))
            {
                continue;
            }
            HashSet<(string, int, int)> places = [.. renamed.Select(m => (m.Path, At: Now(m))).Select(m => (PathNames.Canonical(m.Path), m.At.Line, m.At.Character))];
            bool IsRenamed(Roslyn.Extension.NamedSymbol named) => named is { Path: { } path, At: { } at } && places.Contains((PathNames.Canonical(path), at.Line, at.Character));
            IReadOnlyList<Roslyn.Extension.NamedSymbol> old = await NamedInAsync(session, csharp, project, $"{renamed.Key.Holder}.{renamed.Key.Old}");
            if (old.FirstOrDefault(IsRenamed) is not { } symbol || old.Any(s => s.Container == symbol.Container && !IsRenamed(s))
                || (await NamedInAsync(session, csharp, project, $"{renamed.Key.Holder}.{member.Name}")).Any(s => s.Container == symbol.Container))
            {
                continue;
            }
            (IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)> uses, Words? problem) = await CodeRenameAsync(symbol, member.Name, asked);
            Roslyn.Extension.ToolkitFound made = problem is null && member.Marked ? await ToolkitRenamesAsync(session, csharp, member.Path, Now(member), member.Name) : Roslyn.Extension.ToolkitFound.None;
            if ((problem ?? made.Problem?.Said) is { } unfollowed)
            {
                return ([], unfollowed);
            }
            files.AddRange(uses);
            files.AddRange(CodeActions.PlacedOf(made));
        }
        return (files, null);

        // In an open file, where what was typed since the edit was asked for has taken it.
        LspPosition Now(TypeRename.Member member) => context.Editors.Find(member.Path) is { } open && asked?.Trackers.GetValueOrDefault(open) is { } since
            ? ServerLines.Of(open.Text.Snapshot).PositionOf(since.MapOffset(member.Offset)) : member.At;
    }

    /// <summary>What the MVVM Toolkit makes of a field or method declared at a place of a file, open or not, as it is renamed.</summary>
    private async Task<Roslyn.Extension.ToolkitFound> ToolkitRenamesAsync(RoslynSession session, CSharpService csharp, string path, LspPosition at, string name)
    {
        if (context.Editors.Find(path) is { } open && csharp.For(open)?.Lsp is { } attached)
        {
            return await attached.ToolkitRenamesAsync(attached.OffsetOf(at), name);
        }
        using LspDocument shown = session.Open(path, new TextDocument(context.Editors.TextOf(path)?.ToString() ?? string.Empty));
        return await shown.ToolkitRenamesAsync(shown.OffsetOf(at), name);
    }

    /// <summary>The edits MAUI expressions take as a symbol they read, declared as <paramref name="old"/>, is renamed to
    /// <paramref name="name"/>: each use's name, a prefixed type's after its prefix, respelled as XAML's uses are
    /// (<see cref="CodeSymbol.Respells"/>: the property or command the MVVM Toolkit makes of a field or method by the new
    /// name's); or why a use written otherwise cannot follow.</summary>
    private static (IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits)> Files, Words? Problem) ExpressionRenames(
        IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextRange> Uses)> reads, CodeSymbol symbol, string old, string name)
    {
        List<(string, TextSnapshot, IReadOnlyList<TextEdit>)> files = [];
        foreach ((string path, TextSnapshot text, IReadOnlyList<TextRange> uses) in reads)
        {
            List<TextEdit> edits = [];
            foreach (TextRange use in uses)
            {
                string written = text.GetText(use);
                string part = written[(written.LastIndexOf(':') + 1)..];
                if (!symbol.Respells(part, name, out string? renamed))
                {
                    return ([], AssistWords.ExpressionUnfollowed(Words.Verbatim(Path.GetFileName(path)), Words.Verbatim(old), Words.Verbatim(written)));
                }
                if (renamed is null)
                {
                    return ([], AssistWords.ToolkitMakesNoPropertyRead(Words.Verbatim(name), Words.Verbatim(part), Words.Verbatim(Path.GetFileName(path)),
                        Words.Verbatim((text.GetLineFromOffset(use.Start) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))));
                }
                // C# reads a keyword as a name only after its @.
                string respelled = name.StartsWith('@') && renamed == name[1..] ? name : renamed;
                if (respelled != part)
                {
                    edits.Add(new TextEdit(use.End - part.Length, part.Length, respelled));
                }
            }
            files.Add((path, text, edits));
        }
        return (files, null);
    }

    /// <summary>The code-behind's uses of the field Avalonia's generator or WPF's MarkupCompile makes for a named element:
    /// the server's references from a mention of the name in a file of the <c>x:Class</c> whose definition is that
    /// generated field, its generated declaration and uses left out; with the version of the open file's text both
    /// questions were asked of, which the uses are in (null for a file not open).</summary>
    private async Task<(IReadOnlyList<LspLocation> Uses, int? Version)> CodeBehindUses(XamlFile file, string name)
    {
        if (context.CSharp?.Session is not { IsLoaded: true } session || file.ClassName is not { } className)
        {
            return ([], null);
        }
        IEnumerable<string> files = file.Types.PlacesOf(className).Select(p => p.Path).Append(file.Path + ".cs").Where(File.Exists).Distinct(StringComparer.Ordinal);
        // The name alone or after this. or base., the field's own; never another object's member of that name.
        Regex word = new($@"(?:(?<![\w.])|(?<=(?<![\w.])(?:this|base)\s*\.\s*)){Regex.Escape(name)}\b", RegexOptions.CultureInvariant);
        foreach (string path in files)
        {
            OpenDocument? open = context.Editors.Find(path);
            for (int tried = 0; tried < 5; tried++)
            {
                // Read again for each mention: an open file's text may have been typed in while the last was asked about.
                string text = context.Editors.TextOf(path)?.ToString() ?? string.Empty;
                int? version = open?.Text.Version;
                if (word.Matches(text).Skip(tried).FirstOrDefault() is not { } mention)
                {
                    break;
                }
                LspDocument? shown = null;
                try
                {
                    LspDocument server = open is not null && context.CSharp?.For(open)?.Lsp is { } attached ? attached : shown = session.Open(path, new TextDocument(text));
                    Task<IReadOnlyList<LspLocation>> definitions = server.DefinitionAsync(mention.Index);
                    Task<IReadOnlyList<LspLocation>> references = server.ReferencesAsync(mention.Index);
                    await Task.WhenAll(definitions, references);
                    if (!(await definitions).Any(d => IsGenerated(d, className, file.Path)))
                    {
                        continue;
                    }
                    return ([.. (await references).Where(r => !IsGenerated(r, className, file.Path))], version);
                }
                catch (LanguageServerFailed)
                {
                    return ([], null);
                }
                finally
                {
                    shown?.Dispose();
                }
            }
        }
        return ([], null);
    }

    /// <summary>Whether a place is in the C# made for a class's XAML: Avalonia's generator's <c>Class.g.cs</c>, MAUI's
    /// <c>File.xaml.sg.cs</c> and <c>File.xaml.xsg.cs</c>, or the <c>obj/…/File.g.cs</c> (<c>.g.i.cs</c> at design time) WPF's
    /// MarkupCompile writes for the XAML file.</summary>
    private static bool IsGenerated(LspLocation place, string className, string xamlPath)
    {
        if (!place.Uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return place.Uri.Contains(className + ".g.cs", StringComparison.Ordinal)
                || (DocumentUris.GeneratedName(place.Uri) is { } hint && MadeByMaui(hint, Path.GetFileName(xamlPath)));
        }
        string path = DocumentUris.ToPath(place.Uri);
        string stem = Path.GetFileNameWithoutExtension(xamlPath);
        return Path.GetFileName(path) is { } name && (name.Equals(stem + ".g.cs", StringComparison.OrdinalIgnoreCase) || name.Equals(stem + ".g.i.cs", StringComparison.OrdinalIgnoreCase))
            && path.Replace('\\', '/').Contains("/obj/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What Rename in XAML renames, said where the caret is on none of it.</summary>
    internal static Words XamlRenamesWhat => AssistWords.XamlRenamesWhat;

    /// <summary>Rename in XAML: an element's name, from it or an expression reading it, where the file names it or its
    /// expressions read it and where its code-behind uses its field; a type or member of the folder's C# a name leads to,
    /// from its declaration (<see cref="DeclaredRenameAsync"/>). One command undone whole, asked once the server holds the C#
    /// files come under the projects the page sees (<see cref="AssistContext.TakenInAsync(string)"/>).</summary>
    private async Task XamlRename(XamlDocument xaml)
    {
        int caret = Editor.Selections.Primary.Caret;
        // The C# the page sees may still be taking in a file a rename moved: waited for, the caret held.
        Anchor held = xaml.Document.Text.AnchorAt(caret, AnchorGravity.Before);
        try
        {
            if (await context.TakenInAsync(xaml.Document.Path) is { } unloaded)
            {
                context.Say(Refusals.NotApplied(ActionTitles.Rename.TrimmedEnd('…'), unloaded));
                return;
            }
            caret = held.Offset;
        }
        finally
        {
            held.Remove();
        }
        // Read against the C# as it stands: a rename a moment before may have written it.
        if (context.Xaml?.Invoke() is { } service)
        {
            await service.CurrentAsync();
        }
        if (await ExpressionRenamedAsync(xaml, caret) is ({ } read, var declared))
        {
            actions.AskRename(xaml.Document, context.WordStart(caret), read, async (_, name, patience) => declared is not null
                ? await actions.RenameDeclaredAsync(declared, read, name, actions.RenameSettings.RenameFiles, patience)
                : await XamlRenameAsync(xaml.Document.Path, read, name, patience) ?? RefactorOutcome.Refused(Unread(xaml.Document.Path)));
            return;
        }
        if (await CodeRenamedAsync(xaml, caret) is ({ } coded, var declaring))
        {
            actions.AskRename(xaml.Document, context.WordStart(caret), coded, async (at, name, patience) => declaring is not null
                ? await actions.RenameDeclaredAsync(declaring, coded, name, actions.RenameSettings.RenameFiles, patience)
                : await CodeRenameAsync(xaml, at.Offset, coded, name));
            return;
        }
        if (await XamlSymbolAt(xaml, caret, XamlRenamesWhat) is not { } found)
        {
            return;
        }
        if (found.Symbol.Named is { } named)
        {
            string old = named.Value;
            actions.AskRename(xaml.Document, named.ValueStart, old, async (_, name, patience) =>
                await XamlRenameAsync(xaml.Document.Path, old, name, patience) ?? RefactorOutcome.Refused(Unread(xaml.Document.Path)));
            return;
        }
        if (DeclarationOf(found.Symbol) is null)
        {
            context.Say(XamlRenamesWhat);
            return;
        }
        actions.AskRename(xaml.Document, found.Symbol.Range.Start, found.Symbol.Name, async (_, name, patience) =>
            await DeclaredRenameAsync(found.Symbol, name, actions.RenameSettings.RenameFiles, patience) ?? RefactorOutcome.Refused(XamlRenamesWhat));
    }

    /// <summary>Why an element of a XAML file was not renamed where the project's XAML is not read.</summary>
    internal static Words Unread(string path) => AssistWords.NotXamlRead(Words.Verbatim(Path.GetFileName(path)));

    /// <summary>Where the folder's C# declares the type or member a XAML name leads to; null for a name of none of it.</summary>
    internal static SourcePlace? DeclarationOf(XamlSymbol symbol) =>
        symbol.Targets.FirstOrDefault(t => t.Kind is XamlTargetKind.Type or XamlTargetKind.Member && t.Place is { } place && IsFolderCode(place.Path))?.Place;

    /// <summary>Whether a file declaring a name XAML reads is of the folder's C#, a generated file's read-only copy not.</summary>
    private static bool IsFolderCode(string path) =>
        Languages.Language.ForPath(path).Service == Languages.LanguageService.CSharp && !GeneratedCode.IsCopy(path);

    /// <summary>A type or member of the folder's C# a XAML name leads to, renamed from its declaration as C#'s Rename renames
    /// it (<see cref="CodeActions.RenameDeclaredAsync"/>), its C#, every XAML use and what the MVVM Toolkit makes of it following
    /// as one command of Undo; a property or command the toolkit makes renamed through its field or method, named so it makes
    /// <paramref name="name"/>; a type's files renamed with it when <paramref name="renameFiles"/>. Null for a name of none of
    /// the C#.</summary>
    internal async Task<RefactorOutcome?> DeclaredRenameAsync(XamlSymbol symbol, string name, bool renameFiles, Patience? patience) =>
        DeclarationOf(symbol) is { } declared ? await actions.RenameDeclaredAsync(declared, symbol.Name, name, renameFiles, patience) : null;

    /// <summary>An element's name renamed where its XAML file (<paramref name="path"/>, open or not) names it or a MAUI
    /// page's expressions read it, and where its code-behind uses its field, as one command undone whole: the files it
    /// changed, once written, and the words for it; refused where the name cannot be the field's (a C# keyword, another
    /// element's of its name scope, or what the code-behind's class declares), a file could not be written, or the server
    /// the <paramref name="patience"/> waits for may not know the field's uses yet; null when the project's XAML is not read.</summary>
    internal async Task<RefactorOutcome?> XamlRenameAsync(string path, string old, string name, Patience? patience)
    {
        if (!Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(name))
        {
            return RefactorOutcome.Refused(AssistWords.NotFieldName(Words.Verbatim(name)));
        }
        if (Microsoft.CodeAnalysis.CSharp.SyntaxFacts.GetKeywordKind(name) != Microsoft.CodeAnalysis.CSharp.SyntaxKind.None)
        {
            return RefactorOutcome.Refused(AssistWords.KeywordNotFieldName(Words.Verbatim(name)));
        }
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        if (context.Xaml?.Invoke() is not { } service || await service.FileAsync(path) is not { } file)
        {
            return null;
        }
        if (XamlRefactorings.ElementNameProblem(file, old, name) is { } taken)
        {
            return RefactorOutcome.Refused(taken);
        }
        Dictionary<string, (int? Version, List<LspTextEdit> Edits)> changes = new(StringComparer.Ordinal);
        void Add(LspLocation place, int? version)
        {
            if (!changes.TryGetValue(place.Uri, out (int? Version, List<LspTextEdit> Edits) entry))
            {
                changes[place.Uri] = entry = (version, []);
            }
            entry.Edits.Add(new LspTextEdit(place.Range, name));
        }
        // The uses are in the text as the rename began, from which what is typed meanwhile carries them on.
        TextSnapshot read = WorkspaceEdits.Answered(context.Editors, asked)(file.Path) ?? TextSnapshot.Empty;
        foreach (TextRange use in XamlNavigation.NameUses(file, old))
        {
            Add(Location(file.Path, read, use.Start, use.End), null);
        }
        foreach (LspLocation use in await ElementReadsAsync(file, old, read))
        {
            Add(use, null);
        }
        (IReadOnlyList<LspLocation> behind, int? answered) = await CodeBehindUses(file, old);
        // A server that has yet to read the XAML knows no field of this name, and so no use of it.
        if (behind.Count == 0 && await Unread(file.Path, asked, patience) is { } unread)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(ActionTitles.Rename.TrimmedEnd('…'), unread));
        }
        foreach (LspLocation use in behind)
        {
            Add(use, answered);
        }
        // Each file's edits name the text they were found in: carried on from it, else left out as edited meanwhile.
        JsonElement edit = JsonSerializer.SerializeToElement(new
        {
            documentChanges = changes.Select(c => new { textDocument = new { uri = c.Key, version = c.Value.Version }, edits = c.Value.Edits }),
        }, Json.Options);
        return await RenamedAsync(edit, old, name, asked,
            dropped => [.. changes.Keys.Select(DocumentUris.ToPath).Where(p => !(context.Editors.Find(p) is { } open && dropped.Contains(open.Name)))]);
    }

    /// <summary>A rename's edit of XAML and its code applied as one command of Undo and landed: what it came to, the files
    /// <paramref name="changed"/> names (given those edited meanwhile, left out) as changed.</summary>
    private async Task<RefactorOutcome> RenamedAsync(JsonElement edit, string old, string name, Asked asked, Func<List<string>, IReadOnlyList<string>> changed)
    {
        List<string> dropped = [];
        int files;
        Words named = AssistWords.RenameCommand(Words.Verbatim(old), Words.Verbatim(name));
        using CommandHistory.Recording recording = context.Editors.Commands.Record(named);
        try
        {
            files = TypeRename.Apply(context.Editors, edit, [], asked, dropped, recording).Files;
            await WorkspaceEdits.LandedAsync(recording, said => context.Say(said));
        }
        catch (WorkspaceEditFailed failed)
        {
            return RefactorOutcome.Refused(SharedWords.Failed(ActionTitles.Rename.TrimmedEnd('…'), failed.Why));
        }
        return new RefactorOutcome(dropped.Count > 0 ? Refusals.EditedMeanwhile(AssistWords.Renamed, dropped)
            : files > 1 ? AssistWords.RenamedInFiles(files) : AssistWords.Renamed, null, [.. changed(dropped).Select(p => new RefactoredFile(p, RefactoredChange.Changed, []))], dropped);
    }

    /// <summary>Why the C# server's word that it knows nothing may be from files as they were (<see cref="WorkspaceEdits.StaleAsync"/>),
    /// the XAML its field comes from (<paramref name="xaml"/>) judged by what the server holds of it, however long ago it was
    /// written and whatever the folder's watcher has heard; null with no server, or none of its files behind.</summary>
    private Task<Words?> Unread(string xaml, Asked asked, Patience? patience) => context.CSharp?.Session is { } session
        ? WorkspaceEdits.StaleAsync(context.Editors, paths => session.HeldTextsAsync(paths), NoEdit, asked.Since, patience, elsewhere: after => session.WrittenSinceAsync(after), read: [xaml])
        : Task.FromResult<Words?>(null);

    private static readonly JsonElement NoEdit = JsonSerializer.SerializeToElement(new { });

    /// <summary>What is offered at a place in XAML: a failed binding's fixes (<paramref name="own"/>, the running app's word)
    /// first, then those of the problems on the caret's line, nearest first, the file checked as it stands, then the
    /// refactorings there; for Refactor This, Rename where a name is, then those.</summary>
    internal async Task<Offers?> OffersAsync(CodeActions actions, XamlDocument xaml, OffersAsked asked, IReadOnlyList<Offer> own)
    {
        int caret = asked.At.Caret;
        bool refactor = asked.Only is not null;
        List<XamlFix> fixes = [];
        List<Choice> refactorings = [];
        // A file whose project could not be read still has the running app's fixes.
        if (await xaml.FileAsync() is { } file)
        {
            if (!refactor)
            {
                IReadOnlyList<XamlDiagnostic> found = await BackgroundWork.Run(() => XamlDiagnostics.Of(file));
                TextSnapshot text = TextSnapshot.From(file.Text);
                int line = text.GetLineFromOffset(Math.Min(caret, text.Length));
                fixes.AddRange(found.Where(d => text.GetLineFromOffset(Math.Min(d.Range.Start, text.Length)) == line)
                    .Select(d => (d.Fixes, Away: Math.Max(0, Math.Max(d.Range.Start - caret, caret - d.Range.End)))).Where(d => d.Away == 0 || !asked.AtPlace)
                    .OrderBy(d => d.Away).SelectMany(d => d.Fixes));
            }
            else if (await BackgroundWork.Run(() => XamlNavigation.At(file, caret)) is { Named: { } named })
            {
                refactorings.Add(new Choice(ActionTitles.Rename, Words.Verbatim(named.Value), CodeActions.XamlRefactoring.Rename));
            }
            refactorings.AddRange(await BackgroundWork.Run(() => CodeActions.XamlRefactoringsAt(file, caret)));
        }
        if (asked.Cancel.IsCancellationRequested)
        {
            return null;
        }
        OpenDocument document = asked.File;
        return new Offers(refactor ? ActionTitles.RefactorThis.TrimmedEnd('…') : AssistWords.FixesAndRefactorings,
            [.. own,
            .. fixes.Select(f => new Offer(new Choice(f.Worded, f.Detail ?? Words.Verbatim(Path.GetFileName(f.Path)), f), true, () => ApplyFixAsync(actions, f))),
            .. refactorings.Select(r => new Offer(r, false, () => Refactored((CodeActions.XamlRefactoring)r.Value)))],
            refactor ? AssistWords.NoRefactoringsHere : AssistWords.NoXamlFixesHere);

        Task Refactored(CodeActions.XamlRefactoring refactoring)
        {
            if (context.Editors.Active == document)
            {
                // Not awaited: its dialog waits for the person, which no screenshot or test should wait out.
                IdeErrors.Observe(actions.RunXamlRefactoring(refactoring));
            }
            return Task.CompletedTask;
        }
    }

    /// <summary>A XAML fix made against its files' texts as they are now (open, or on disk), the files it makes made, as one
    /// command, said once those not open have landed.</summary>
    private async Task ApplyFixAsync(CodeActions actions, XamlFix fix)
    {
        Words? refused = await actions.ApplyFileChangesAsync(fix.Worded, [new XamlFileChange(fix.Path, fix.Edits), .. fix.Others]);
        context.Say(refused is null ? fix.Worded : Refusals.NotApplied(fix.Worded, refused));
    }

    /// <summary>The hover card's words for a XAML name.</summary>
    private async Task<string?> XamlDescription(XamlDocument xaml, int offset)
    {
        if (await XamlSymbolAt(xaml, offset, null) is not { } found)
        {
            return null;
        }
        return XamlNavigation.Describe(found.File, found.Symbol);
    }

    /// <summary>A C# definition that lands in the field Avalonia's or MAUI's generator or WPF's MarkupCompile made for a
    /// named element goes to the element's name in its XAML instead; null for any other.</summary>
    internal async Task<XamlTarget?> NamedElementOfAsync(OpenDocument document, IReadOnlyList<LspLocation> definitions, int offset)
    {
        foreach (LspLocation place in definitions)
        {
            string? xaml;
            if (place.Uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                xaml = await MarkupCompiledAsync(DocumentUris.ToPath(place.Uri), place.Range.Start.Line);
            }
            else if (GeneratedFile().Match(Uri.UnescapeDataString(place.Uri)) is { Success: true } generated)
            {
                xaml = context.Xaml?.Invoke() is { } service ? await service.ClassFileAsync(generated.Groups["class"].Value, document.Path) : null;
            }
            else
            {
                // MAUI's generator names its files by the XAML's, so the class is the field's own.
                xaml = DocumentUris.GeneratedName(place.Uri) is { } hint && MadeByMaui(hint, ".xaml") && await FieldOwnerAsync(document, offset) is { } owner
                    && context.Xaml?.Invoke() is { } service ? await service.ClassFileAsync(owner, document.Path) : null;
            }
            string name = AssistContext.NameAt(document.Text.Snapshot, offset);
            if (xaml is not null && NameIn(context.ReadOpenOrDisk(xaml), name) is { } found)
            {
                return new XamlTarget(XamlTargetKind.Element, name) { Path = xaml, Range = found.ValueRange };
            }
        }
        return null;
    }

    /// <summary>The class whose field a C# file names at an offset, by the field's documentation id; null where no field is.</summary>
    private async Task<string?> FieldOwnerAsync(OpenDocument document, int offset)
    {
        if (context.CSharp?.For(document)?.Lsp is not { } lsp)
        {
            return null;
        }
        try
        {
            return await lsp.SymbolAtAsync(offset) is { Id: { } id } ? FieldOwner(id) : null;
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>The class a field's documentation id (<c>F:Namespace.Class.name</c>) names; null for any other id.</summary>
    private static string? FieldOwner(string id)
    {
        int dot = id.LastIndexOf('.');
        return id.StartsWith("F:", StringComparison.Ordinal) && dot > 2 ? id[2..dot] : null;
    }

    /// <summary>Where the XAML of a field's class names the element the field was made for, and where a MAUI page's
    /// expressions read it (<see cref="ElementReadsAsync"/>), the class's XAML found from <paramref name="near"/>; the
    /// field's C# uses are the server's to find. Null for a field made for no element.</summary>
    private async Task<IReadOnlyList<LspLocation>?> ElementFieldUsesAsync(string id, string near)
    {
        if (FieldOwner(id) is not { } owner || context.Xaml?.Invoke() is not { } service || await service.ClassFileAsync(owner, near) is not { } path
            || await service.FileAsync(path) is not { } file)
        {
            return null;
        }
        string name = id[(id.LastIndexOf('.') + 1)..];
        if (!file.Tree.Elements.Select(XamlFile.NameAttribute).Any(a => a is { IsValueClosed: true } && a.Value == name))
        {
            return null;
        }
        return [.. XamlNavigation.NameUses(file, name).Select(r => Location(file.Path, r.Start, r.End)),
            .. await ElementReadsAsync(file, name, ServerPlaces.TextOf(context.Editors, file.Path) ?? TextSnapshot.Empty)];
    }

    /// <summary>Whether a generated document's name is one MAUI's source generator gives the code it makes of a XAML file
    /// whose name ends in <paramref name="xaml"/> (<c>File.xaml.sg.cs</c>, <c>File.xaml.xsg.cs</c>).</summary>
    private static bool MadeByMaui(string hint, string xaml) =>
        hint.EndsWith(xaml + ".sg.cs", StringComparison.OrdinalIgnoreCase) || hint.EndsWith(xaml + ".xsg.cs", StringComparison.OrdinalIgnoreCase);

    /// <summary>The attribute naming the first element a XAML text names <paramref name="name"/>, however it is quoted or
    /// spaced, by <c>x:Name</c> under whatever prefix XAML's language has, or by <c>Name</c>; null for none.</summary>
    private static XmlAttribute? NameIn(string text, string name) =>
        XmlTree.Parse(text).Elements.Select(XamlFile.NameAttribute).FirstOrDefault(a => a is { IsValueClosed: true } && a.Value == name);

    /// <summary>The XAML file a line of the C# WPF's MarkupCompile or WinUI's XAML compiler wrote (<c>obj/…/MainWindow.g.cs</c>,
    /// or the design-time <c>.g.i.cs</c>) was made from, as the disk names it: the file its nearest <c>#line</c> above names,
    /// else the one its <c>#pragma checksum</c> does (WinUI's, which writes no <c>#line</c> before its fields), the C# read and
    /// the XAML asked of the disk off the window's thread, where it may be (<see cref="Passenger.Core.FoundPaths.FileAsync"/>);
    /// null for a file that is not one, or a XAML file not there.</summary>
    private static async Task<string?> MarkupCompiledAsync(string path, int line)
    {
        string name = Path.GetFileName(path);
        if (!(name.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase))
            || !path.Replace('\\', '/').Contains("/obj/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return await BackgroundWork.Run(() => MarkupSource(path, line)) is { } xaml ? await Passenger.Core.FoundPaths.FileAsync(xaml) : null;
    }

    /// <summary>The XAML path a markup compiler's C# names above a line, made whole from the C# file's folder; null for none.</summary>
    private static string? MarkupSource(string path, int line)
    {
        string[] lines = (EditorArea.ReadText(path) ?? string.Empty).Split('\n');
        for (int at = Math.Min(line, lines.Length - 1); at >= 0; at--)
        {
            Match directive = LineDirective().Match(lines[at]);
            if (!directive.Success && at == 0)
            {
                directive = ChecksumDirective().Match(lines[at]);
            }
            if (directive.Success)
            {
                return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, directive.Groups["file"].Value.Replace('\\', Path.DirectorySeparatorChar)));
            }
        }
        return null;
    }

    [GeneratedRegex(@"^\s*#line\s+\d+\s+""(?<file>[^""]+\.xaml)""")]
    private static partial Regex LineDirective();

    [GeneratedRegex(@"^\uFEFF?\s*#pragma\s+checksum\s+""(?<file>[^""]+\.xaml)""")]
    private static partial Regex ChecksumDirective();

    [GeneratedRegex(@"(?<class>[\w.]+)\.g\.cs")]
    private static partial Regex GeneratedFile();

    /// <summary>Reformat Code's edits for an open XAML or XML file as it stands, by its .editorconfig as last read over
    /// <paramref name="xaml"/> (XAML's code style; an XML file's are <see cref="XmlFormatter.XmlDefaults"/>), its own indent
    /// and line breaks; only those in the lines of <paramref name="within"/> when given. Where <paramref name="file"/>, a read
    /// begun in the same turn, is of the same text, the elements whose type keeps the white space between their children
    /// are left so (<see cref="XamlFile.KeepingWhitespace"/>). Worked out off the UI thread.</summary>
    public static async Task<XmlFormatted> FormatMarkupAsync(OpenDocument document, XamlFormatSettings xaml, TextRange? within = null, Task<XamlFile?>? file = null)
    {
        TextSnapshot text = document.Text.Snapshot;
        bool isXaml = XamlService.IsXaml(document.Path);
        EditorConfig config = document.Conventions;
        XamlFormatSettings settings = (isXaml ? xaml : XmlFormatter.XmlDefaults).Over(key => config[key]);
        IndentOptions indent = document.Indentation.Options;
        string eol = document.Text.LineEnding;
        XamlFile? typed = isXaml && file is not null ? await file : null;
        return await BackgroundWork.Run(() =>
        {
            string read = text.ToString();
            IReadOnlySet<int>? keeps = typed is not null && typed.Text == read ? typed.KeepingWhitespace() : null;
            return XmlFormatter.Format(read, settings, indent, eol, within, isXaml, keeps);
        });
    }

    /// <summary>A XAML or XML file reformatted by Passenger's own layout, only <paramref name="within"/> when given, as one
    /// undoable edit, by its conventions as they stand (<see cref="OpenDocument.ReadConventions"/>): what came of it.</summary>
    internal async Task<CodeActions.Reformatted> ReformatMarkupAsync(OpenDocument document, TextRange? within, Words what)
    {
        UiThread.Check();
        document.ReadConventions();
        using ChangeTracker asked = new(document.Text);
        // Begun before anything is awaited, so the file is read from the text the edits are made for.
        Task<XamlFile?>? file = context.XamlOf(document) is { IsLoaded: true } xaml ? xaml.FileAsync() : null;
        XmlFormatted formatted = await FormatMarkupAsync(document, XamlFormat, within, file);
        return formatted.Problem is { } problem
            ? CodeActions.Reformatted.Refused(what, problem)
            : CodeActions.Reformatted.Apply(context.Editors, document, asked, formatted.Edits, what);
    }

    /// <summary>The localized string a XAML file reads at an offset (an <c>{x:Static}</c> of a generated class's property), and its
    /// resource's files, read off the UI thread with the open ones as the editor has them; null elsewhere.</summary>
    private async Task<(LocalizedStatic Read, ResourceSet? Set)?> XamlLocalizedAtAsync(XamlFile file, int offset)
    {
        Func<string, TextSnapshot?> open = context.Editors.Texts().Open;
        return await BackgroundWork.Run(() => XamlLocalization.At(file, offset) is { } read ? (read, read.SetOf(open)) : ((LocalizedStatic, ResourceSet?)?)null);
    }

    /// <summary>What the hover card says of a XAML file's localized string, beside what the name is: each language's value, as
    /// C#'s card says it; that no file gives the resource where none is found.</summary>
    private async Task<Words?> XamlLocalizationHoverAsync(XamlDocument xaml, int offset)
    {
        if (await xaml.FileAsync() is not { } file || await XamlLocalizedAtAsync(file, offset) is not ({ } read, var set))
        {
            return null;
        }
        return set is null ? LocalizationWords.NoResource(Words.Verbatim(read.Key), Words.Verbatim(read.Type.Name), Words.Verbatim(read.Manager)) : set.Card(read.Key, read.Type.Name);
    }

    /// <summary>Where Go to Declaration goes from a XAML file's localized string beyond the generated property: each file's entry
    /// of its key, named by its language; none elsewhere. Shared with the agents' definition.</summary>
    internal async Task<IReadOnlyList<XamlTarget>> XamlLocalizedTargetsAsync(XamlFile file, int offset)
    {
        if (await XamlLocalizedAtAsync(file, offset) is not ({ } read, { } set))
        {
            return [];
        }
        return [.. set.Files.Select(f => (File: f, Entry: f.Entry(read.Key))).Where(f => f.Entry is not null)
            .Select(f => new XamlTarget(XamlTargetKind.File, $"{(f.File.Culture.Length == 0 ? "neutral" : f.File.Culture)}: {f.File.Name}")
            {
                Path = f.File.Path,
                Range = TextRange.FromBounds(f.Entry!.NameStart, f.Entry.NameEnd),
            })];
    }

    /// <summary>The kind of member a XAML item names, which completion's filters narrow by: a property, an attached property or
    /// an event; none for anything else (an element, a value).</summary>
    private static MemberKinds MemberKindOf(XamlItemKind kind) => kind switch
    {
        XamlItemKind.Property => MemberKinds.Properties,
        XamlItemKind.AttachedProperty => MemberKinds.AttachedProperties,
        XamlItemKind.Event => MemberKinds.Events,
        _ => MemberKinds.None,
    };

    /// <summary>The protocol's kind for a XAML item, which gives its badge its letter and colour.</summary>
    private static CompletionItemKind KindOf(XamlItemKind kind) => kind switch
    {
        XamlItemKind.Element or XamlItemKind.Type or XamlItemKind.ClosingTag => CompletionItemKind.Class,
        XamlItemKind.Property or XamlItemKind.AttachedProperty or XamlItemKind.Member => CompletionItemKind.Property,
        XamlItemKind.Event => CompletionItemKind.Event,
        XamlItemKind.Directive or XamlItemKind.Value => CompletionItemKind.Keyword,
        XamlItemKind.Namespace => CompletionItemKind.Module,
        XamlItemKind.EnumValue => CompletionItemKind.EnumMember,
        XamlItemKind.Colour => CompletionItemKind.Color,
        XamlItemKind.Resource => CompletionItemKind.Constant,
        XamlItemKind.Extension => CompletionItemKind.Class,
        XamlItemKind.Asset => CompletionItemKind.File,
        XamlItemKind.StyleClass or XamlItemKind.PseudoClass or XamlItemKind.ElementName => CompletionItemKind.Reference,
        _ => CompletionItemKind.Text,
    };
}
