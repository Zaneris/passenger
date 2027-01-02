using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.App.Editors;
using Passenger.App.MSBuild;
using Passenger.App.Settings;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Xaml;
using Passenger.Xaml.Features;

namespace Passenger.App.CSharp;

/// <summary>A fix Passenger offers itself at a place in a file, beside the language server's (a running app's failed binding's
/// nearest member, a compose file's undefined name): what Show Fixes and Refactorings lists, a quieter detail, and the text it puts
/// in place of a range.</summary>
public sealed record EditorFix(Words Title, Words Detail, TextRange Range, string Text)
{
    /// <summary>The fix worked out again on the file's text as it stands when it is chosen, null when that text no longer
    /// has what it fixes; none for a fix made as it was offered.</summary>
    public Func<TextSnapshot, EditorFix?>? Again { get; init; }

    /// <summary>Where the caret goes in <see cref="Text"/> once it is made: its end when none is given.</summary>
    public int? Caret { get; init; }

    /// <summary>Edits made together, as one, in place of <see cref="Text"/>'s (a name and its uses renamed), sorted and
    /// apart, in the file's text as it stands; the caret stays where it is.</summary>
    public IReadOnlyList<TextEdit>? Edits { get; init; }

    /// <summary>A fix made in another file than the one shown (an AppHost's WithReference, for its service's warning), in
    /// place of <see cref="Text"/>'s edit: made as it is chosen, given <see cref="Range"/> as it then stands and its
    /// command's patience, and saying what it came to.</summary>
    public Func<TextRange, Patience?, Task<RefactorOutcome>>? Elsewhere { get; init; }

    /// <summary>A fix that opens a chooser of its own (a colour's picker) or the place the person writes it at, in place of
    /// <see cref="Text"/>'s edit: listed last, as no answer to a problem, but where it <see cref="Answers"/> one.</summary>
    public Action? Opens { get; init; }

    /// <summary>Whether what a fix <see cref="Opens"/> is the way out of a problem shown there.</summary>
    public bool Answers { get; init; }

    /// <summary>A fix that asks for a value before it is made (an AppHost parameter's), in place of <see cref="Text"/>'s
    /// edit: what is asked, whether the answer is a secret (masked as it is typed, never said back), and the fix made from it.</summary>
    public ValueAsked? Asks { get; init; }

    /// <summary>A fix the person agrees to before it is made (a setting written into a Godot project's file), in place of
    /// <see cref="Text"/>'s edit: what it asks, the line it writes among it, then the fix made.</summary>
    public FixConfirmed? Confirms { get; init; }

    /// <summary>The fix to make on a text now, worked out again where it can be; null when it no longer fits.</summary>
    public EditorFix? On(TextSnapshot text) => Again is null ? this : Again(text);
}

/// <summary>What a fix asks before it is made: the question, whether the answer is a secret, and the fix made from the
/// answer, given an agent's call's patience, saying what it came to (never the answer).</summary>
public sealed record ValueAsked(Words Question, bool Secret, Func<string, Patience?, Task<RefactorOutcome>> Make)
{
    /// <summary>The fix made from an answer, a secret's known as one from then on, so wherever a program or a log says it
    /// again it is masked (<see cref="Containers.ContainerSecrets.Mark"/>).</summary>
    public Task<RefactorOutcome> MadeFrom(string answer, Patience? patience)
    {
        if (Secret)
        {
            Containers.ContainerSecrets.Mark(answer);
        }
        return Make(answer, patience);
    }
}

/// <summary>What a fix asks the person to agree to before it is made: the question as the files then stand (null once it
/// no longer fits), the button that agrees, and the fix made, given an agent's call's patience, saying what it came to.</summary>
public sealed record FixConfirmed(Func<Task<Words?>> Question, Words Yes, Func<Patience?, Task<RefactorOutcome>> Make);

/// <summary>What the language services add to the editor as you work, for the window to wire once: completion as you type
/// (<see cref="CodeCompletion"/>), a card when the pointer rests (<see cref="QuickInfo"/>), signature help after an opening
/// bracket or a comma, following the caret through the call (<see cref="ParameterInfo"/>), going to declarations and
/// usages (<see cref="CodeNavigation"/>), and the code actions and refactorings (<see cref="CodeActions"/>), their popups
/// placed at the caret (<see cref="PopupPlacement"/>); each file's language answers through the one ladder of
/// <see cref="LanguageAssists"/>.</summary>
public sealed class CodeAssist
{
    private readonly AssistContext context;
    private readonly PopupPlacement popups;
    private readonly QuickInfo quickInfo;
    private readonly ParameterInfo parameterInfo;
    private readonly CodeCompletion completion;
    private readonly CodeNavigation navigation;
    private readonly CodeActions actions;
    private readonly FixMarks fixMarks;

    public CodeAssist(EditorArea editors, Canvas layer, Func<CSharpService?> service, Func<Words> whyNoCSharp)
    {
        context = new AssistContext(editors, service, whyNoCSharp);
        popups = new PopupPlacement(context, layer);
        // The cards first, under the completion list and its item's card, as they always lie on the layer.
        quickInfo = new QuickInfo(context, popups, () => completion!.IsOpen);
        parameterInfo = new ParameterInfo(context, popups);
        completion = new CodeCompletion(context, popups);
        navigation = new CodeNavigation(context, popups, quickInfo);
        actions = new CodeActions(context, popups, navigation);
        XamlAssist xaml = new(context, popups, completion, parameterInfo, actions);
        CSharpAssist csharp = new(context, popups, completion, parameterInfo, navigation, actions, xaml);
        GDScriptAssist gdscript = new(context, completion, parameterInfo, navigation, actions);
        parameterInfo.Own = gdscript;
        PageAssist pages = new(context, completion, navigation, actions, xaml);
        ViewAssist views = new(context, completion, navigation, actions, xaml);
        parameterInfo.Served = [xaml, pages, views];
        context.Languages = new LanguageAssists(editors, new LinkAssist(context), new HttpAssist(context, navigation, completion), new EditorConfigAssist(context, completion, navigation),
            new GitAttributesAssist(context, completion), new GitIgnoreAssist(context, completion), new MSBuildAssist(context, popups, completion), xaml,
            new ComposeAssist(context, popups, completion, navigation, actions), new SettingsAssist(context, completion, navigation),
            new CssClassAssist(context, popups, completion, navigation, actions), pages, views, gdscript, new AppHostAssist(context, popups, completion, navigation, actions), new WebAssist(context, popups, completion, parameterInfo, actions),
            new GodotShaderAssist(context, completion, navigation, csharp), new ShaderLabAssist(context, completion, navigation), new GodotAssist(context, popups, completion, navigation, actions, csharp),
            new GherkinAssist(context, popups, completion, navigation, actions), new UnityAssetAssist(context, navigation), new SqlAssist(context, completion),
            new MigrationAssist(context, navigation), csharp);
        // Every editor a split makes is wired the same; what it asks is answered for the active one, which it is.
        editors.ForEachEditor(editor =>
        {
            editor.Hovered += (_, e) =>
            {
                // A value's card in use (its keys, its menu, a value being typed) stays over what else the pointer rests on.
                if (editor == Editor && !quickInfo.InUse)
                {
                    if (e.Annotation is { } annotation)
                    {
                        quickInfo.ShowAnnotation(annotation, e.Point);
                        return;
                    }
                    if (e.Above is { } above)
                    {
                        quickInfo.ShowAbove(above, e.Point);
                        return;
                    }
                    IdeErrors.Observe(e.Hint is { } hint ? quickInfo.ShowHint(hint, e.Point) : quickInfo.Show(e.Offset, e.Point));
                }
            };
            editor.GutterHovered += (_, e) =>
            {
                if (editor == Editor && !quickInfo.InUse)
                {
                    quickInfo.ShowGutter(e.Line, e.Position);
                }
            };
            editor.HoverEnded += (_, _) => quickInfo.PointerLeft();
            // An intercepted call's mark goes where Go to Interceptor goes from its call.
            editor.HintClicked += (_, hint) =>
            {
                if (editor == Editor && hint.Data is CSharpDocument.InterceptedCall)
                {
                    quickInfo.Hide();
                    IdeErrors.Observe(context.Languages.CSharp.GoToInterceptorAsync(hint.Offset));
                }
            };
            editor.ClickReach = (action, offset, cancel) => editor == Editor && action == AppActions.GoToDeclaration ? DeclaredFromAsync(offset, cancel) : NoReach;
            editor.FormatsTyped = typed => editor == Editor && context.Languages.FormatsTyped(typed);
            editor.LeftBlock += (_, closer) =>
            {
                if (editor == Editor)
                {
                    context.Languages.CSharp.FormatLeft(closer);
                }
            };
            editor.PastedFlat += (_, range) =>
            {
                if (editor == Editor)
                {
                    context.Languages.CSharp.FormatPasted(range);
                }
            };
            editor.OpenedBlock += (_, _) =>
            {
                if (editor == Editor)
                {
                    context.Languages.CSharp.FormatOpened();
                }
            };
            editor.LineBroken += (_, _) =>
            {
                if (editor == Editor)
                {
                    context.Languages.FormatLineBreak();
                }
            };
            editor.Typed += (_, text) =>
            {
                if (editor == Editor)
                {
                    quickInfo.Hide();
                    completion.Typed(text);
                }
            };
            editor.TypedOverEndTag += (_, _) =>
            {
                if (editor == Editor)
                {
                    quickInfo.Hide();
                    completion.Close();
                }
            };
            editor.SelectionChanged += (_, _) =>
            {
                if (editor == Editor)
                {
                    completion.CaretMoved();
                    parameterInfo.CaretMoved();
                    quickInfo.CaretMoved();
                    actions.CaretMoved();
                }
            };
            editor.LostFocus += (_, e) =>
            {
                if (editor == Editor && e.Source == editor && !completion.Holds(e.NewFocusedElement))
                {
                    completion.TypingLeft();
                }
            };
            VimMode? vimMode = editor.VimModeShown;
            editor.VimModeChanged += (_, _) =>
            {
                bool typed = vimMode is VimMode.Insert or VimMode.Replace;
                vimMode = editor.VimModeShown;
                // The list and the card are insert mode's: however Vim mode left it, a late answer opens neither.
                if (editor == Editor && typed && vimMode is not (null or VimMode.Insert or VimMode.Replace))
                {
                    completion.TypingLeft();
                    parameterInfo.Hide();
                }
            };
        });
        fixMarks = new FixMarks(context, actions);
        completion.Opened += (_, _) =>
        {
            fixMarks.Completing(open: true);
            parameterInfo.ListShown(true);
        };
        completion.Closed += (_, _) =>
        {
            fixMarks.Completing(open: false);
            parameterInfo.ListShown(false);
        };
        quickInfo.Actions = actions;
        editors.ActiveChanged += (_, _) =>
        {
            CloseAll();
            popups.FollowLayer();
            fixMarks.Switched();
        };
    }

    /// <summary>Where the mark beside the caret's line shows, of the lines Show Fixes and Refactorings lists something at, as
    /// Settings leaves it.</summary>
    public FixesMarked MarksFixes
    {
        get => fixMarks.Shown;
        set => fixMarks.Shown = value;
    }

    /// <summary>The mark of fixes while it stands in the active editor: its button, its line (from zero) and whether it is lit.</summary>
    public (Control Mark, int Line, bool Lit)? FixMark => fixMarks.Standing;

    /// <summary>What is offered at the caret may be more now, as its server started or loaded its projects.</summary>
    public void RefreshFixes() => fixMarks.Refresh();

    /// <summary>An action asked for where the code shows it, for the window to run: the mark of fixes clicked, a problem's card's
    /// list.</summary>
    public event EventHandler<string>? ActionRequested
    {
        add
        {
            fixMarks.Requested += value;
            quickInfo.Requested += value;
        }
        remove
        {
            fixMarks.Requested -= value;
            quickInfo.Requested -= value;
        }
    }

    /// <summary>A diff's side that is an open file's own text answers the pointer resting on it as the file's editor does,
    /// with the card of what is there and, under Go to Declaration's held gesture, what it would go from underlined, while
    /// <paramref name="worked"/> says its diff is the one worked in; on <paramref name="layer"/>, over the diff's own window,
    /// else over the editors. A side of another version is never given: no language server has read it.</summary>
    public void HoverIn(CodeEditor side, OpenDocument file, Func<bool> worked, Canvas? layer)
    {
        side.ClickReach = (action, offset, cancel) => worked() && action == AppActions.GoToDeclaration && ReferenceEquals(side.Document, file.Text)
            ? DeclaredFromAsync(file, side, offset, cancel) : NoReach;
        side.Hovered += (_, e) =>
        {
            if (worked() && !quickInfo.InUse && e.Annotation is null && e.Hint is null)
            {
                IdeErrors.Observe(quickInfo.ShowIn(side, file, layer, e.Offset, e.Point));
            }
        };
        side.HoverEnded += (_, _) => quickInfo.PointerLeft();
        side.Typed += (_, _) => quickInfo.LetGo(side, null);
        side.DetachedFromVisualTree += (_, _) => quickInfo.LetGo(side, layer);
    }

    /// <summary>An editor of the window's own that no language server reads (Compiled Code's) answers the pointer resting on
    /// it with the card <paramref name="words"/> fills for the offset, none where it fills nothing, placed on
    /// <paramref name="layer"/>, over the editor's own place, as every card is (<see cref="CardAtCaret"/> by a key).</summary>
    internal void CardsIn(CodeEditor editor, Canvas layer, Action<int, IHoverCard> words)
    {
        editor.Hovered += (_, e) =>
        {
            if (!quickInfo.InUse && e.Annotation is null && e.Hint is null)
            {
                quickInfo.ShowOwn(editor, layer, e.Offset, e.Point, card => words(e.Offset, card), byKey: false);
            }
        };
        editor.HoverEnded += (_, _) => quickInfo.PointerLeft();
        editor.ScrollChanged += (_, _) => quickInfo.LetGo(editor, null);
        editor.DetachedFromVisualTree += (_, _) => quickInfo.LetGo(editor, layer);
    }

    /// <summary>The card of <see cref="CardsIn"/> for the caret of that editor, told to a screen reader: its Quick Documentation.</summary>
    internal void CardAtCaret(CodeEditor editor, Canvas layer, Action<int, IHoverCard> words)
    {
        int offset = editor.Document.Snapshot.GetOffset(editor.CaretPosition);
        quickInfo.ShowOwn(editor, layer, offset, editor.PointOf(offset), card => words(offset, card), byKey: true);
    }

    /// <summary>A place to go: a file and a line and column (from zero).</summary>
    public event EventHandler<(string Path, TextPosition Position)>? Navigate
    {
        add => context.Navigated += value;
        remove => context.Navigated -= value;
    }

    /// <summary>Reformat Code laid out a whole file.</summary>
    public event EventHandler<OpenDocument>? ReformattedWhole
    {
        add => actions.ReformattedWhole += value;
        remove => actions.ReformattedWhole -= value;
    }

    /// <summary>The symbol named at an offset of a file, as a list keeps it (<see cref="AssistContext.Listed"/>).</summary>
    internal static ToolWindows.ListedSymbol? Listed(OpenDocument document, int offset) => AssistContext.Listed(document, offset);

    /// <summary>A name was renamed (<see cref="AssistContext.Renamed"/>).</summary>
    public event EventHandler<(string Old, string New)>? Renamed
    {
        add => context.Renamed += value;
        remove => context.Renamed -= value;
    }

    /// <summary>Find Usages' answer, for the Find window: what was searched for and where it is used.</summary>
    public event EventHandler<UsagesFound>? UsagesFound
    {
        add => context.UsagesFound += value;
        remove => context.UsagesFound -= value;
    }

    /// <summary>Something to say in the status bar ("No usages found").</summary>
    public event EventHandler<Words>? Message
    {
        add => context.Message += value;
        remove => context.Message -= value;
    }

    /// <summary>What the Explorer has chosen for Reformat Code, Code Cleanup and Optimize Imports to run over where one is
    /// asked of it; null where they act on the file shown.</summary>
    public Func<ActionContext, ChosenFiles?> Chosen
    {
        get => context.Chosen;
        set => context.Chosen = value;
    }

    /// <summary>The wait a run over many files takes for the C# language server (<see cref="AssistContext.WholeCode"/>).</summary>
    public Func<CancellationToken, Task<Func<string, string?>>>? WholeCode
    {
        get => context.WholeCode;
        set => context.WholeCode = value;
    }

    /// <summary>The open folder's Local History, which names a run over many files one change set.</summary>
    public Func<Passenger.App.History.LocalHistory?> History
    {
        get => context.History;
        set => context.History = value;
    }

    /// <summary>Whether places to choose from are kept in the Find window rather than chosen in a popup.</summary>
    public Func<bool> KeepsPlaces
    {
        get => context.KeepsPlaces;
        set => context.KeepsPlaces = value;
    }

    /// <summary>What a list of the uses of what a file declares went without (<see cref="AssistContext.UsesWithout"/>).</summary>
    public Func<string, NameReach, Words?> UsesWithout
    {
        get => context.UsesWithout;
        set => context.UsesWithout = value;
    }

    /// <summary>What a list of what implements, overrides or derives from what a file declares went without (<see
    /// cref="AssistContext.DeclaredWithout"/>).</summary>
    public Func<OpenDocument, Words?> DeclaredWithout
    {
        get => context.DeclaredWithout;
        set => context.DeclaredWithout = value;
    }

    /// <summary>How a refactoring's change of files beyond the open ones is run: the window runs it and follows what it made,
    /// moved or deleted among the paths given, and the projects that read a text it changed.</summary>
    public Func<IReadOnlyCollection<string>, CommandHistory.Recording, Action, Task>? FilesChanging
    {
        get => context.FilesChanging;
        set => context.FilesChanging = value;
    }

    /// <summary>Where the files nested under one go as it takes a new name.</summary>
    public Func<string, string, IEnumerable<(string From, string To)>> Nested
    {
        get => context.Nested;
        set => context.Nested = value;
    }

    /// <summary>What names files by their paths follows them within a command; why one could not, else null.</summary>
    public Func<IReadOnlyList<(string From, string To)>, CommandHistory.Recording, Words?> FollowMoved
    {
        get => context.FollowMoved;
        set => context.FollowMoved = value;
    }

    /// <summary>A change of the window's made of a server's edit, worked out again once the server has read a file not open
    /// written a moment before (<see cref="AssistContext.PatientlyAsync{T}"/>).</summary>
    public Task<(T Answer, Words? Unread)> PatientlyAsync<T>(string action, Func<Patience, Task<T>> attempt, Func<T, bool> refused) =>
        context.PatientlyAsync(action, attempt, refused);

    /// <summary>A page to open in the browser: an ESLint rule's, an image's registry page.</summary>
    public event EventHandler<Uri>? Browse
    {
        add => context.Browsed += value;
        remove => context.Browsed -= value;
    }

    /// <summary>A link to follow, an address written in a file's comment or string: what it opens, its target.</summary>
    public event EventHandler<object>? FollowLink
    {
        add => context.Followed += value;
        remove => context.Followed -= value;
    }

    /// <summary>The keys that follow a link (Go to Declaration's), as a tip shows them; null with none.</summary>
    public Func<Words?> FollowKeys
    {
        set => context.FollowKeys = value;
    }

    /// <summary>A sound a card's Play asks for.</summary>
    public event EventHandler<string>? Play
    {
        add => context.Played += value;
        remove => context.Played -= value;
    }

    /// <summary>An option of Rename's turned on or off, for the window to keep.</summary>
    public event EventHandler? RenameSettingsChanged
    {
        add => actions.RenameSettingsChanged += value;
        remove => actions.RenameSettingsChanged -= value;
    }

    /// <summary>The code actions and refactorings, which an agent's tools make as the window's commands do.</summary>
    internal CodeActions Actions => actions;

    /// <summary>The languages' own answers, which an agent's tools ask as the window's commands do.</summary>
    internal LanguageAssists Languages => context.Languages;

    /// <summary>Where Godot's shading reference describes what is at an offset of a shader (<see cref="GodotShaderAssist.HelpAsync"/>).</summary>
    internal Task<(Uri Page, string Name)?> ShaderHelpAsync(OpenDocument shader, int offset, string version) => context.Languages.Shaders.HelpAsync(shader, offset, version);

    /// <summary>The class reference's place of the engine's class or member a GDScript names at an offset (<see cref="GDScriptAssist.DocAtAsync"/>).</summary>
    internal Task<Godot.GodotDocItem?> GDScriptDocAtAsync(OpenDocument file, int offset) => context.Languages.GDScript.DocAtAsync(file, offset);

    /// <summary>The class reference's place of a theme item a Godot game's C# names at an offset (<see cref="CSharpAssist.GodotThemeDocAsync"/>).</summary>
    internal Task<Godot.GodotDocItem?> GodotThemeDocAsync(OpenDocument file, int offset) => context.Languages.CSharp.GodotThemeDocAsync(file, offset);

    public bool IsCompletionOpen => completion.IsOpen;

    /// <summary>The completion list closed, however it closed.</summary>
    public event EventHandler? CompletionClosed
    {
        add => completion.Closed += value;
        remove => completion.Closed -= value;
    }

    /// <summary>Whether a Tab is held for the completion list on its way.</summary>
    public bool HoldsTab => completion.HoldsTab;

    /// <summary>The completion list laid out once ahead of its first use (<see cref="CodeCompletion.LayOutAhead"/>).</summary>
    public void LayOutAhead() => completion.LayOutAhead();

    /// <summary>What the card beside the completion list says about the chosen item while it shows, null otherwise.</summary>
    public string? ItemDocumentation => completion.ItemDocumentation;

    /// <summary>The card beside the completion list while it shows.</summary>
    public Border? ItemCard => completion.ItemCard;

    /// <summary>Where the completion list and the card beside it lie in their window, as last laid out, while the card shows.</summary>
    public (Rect List, Rect Card)? ItemCardPlace => completion.ItemCardPlace;

    /// <summary>The room the card beside the completion list stands in, in its window, while the card shows: the editor's
    /// rows, or over the window, clear of its bars.</summary>
    public Rect? ItemCardRoom => completion.ItemCard is { } card ? popups.RoomOf(card) : null;

    /// <summary>Where the completion list lies in its window, as last laid out, while it shows.</summary>
    public Rect? CompletionPlace => completion.Place;

    /// <summary>The completion list's labels, in order, while it shows.</summary>
    public IReadOnlyList<string> CompletionLabels => completion.Labels;

    /// <summary>The completion list's rows, in order, each with the detail it shows on its right, while it shows.</summary>
    public IReadOnlyList<(string Label, string Detail)> CompletionDetails => completion.Details;

    /// <summary>The completion list's rows, in order, each with its badge's letter, while it shows.</summary>
    public IReadOnlyList<(string Label, string Letter)> CompletionBadges => completion.Badges;

    /// <summary>The completion list's filters by the kind of member, by their names, as shown under its rows while it shows.</summary>
    public IReadOnlyList<string> CompletionFilters => completion.FilterNames;

    /// <summary>The completion list's filter of the kind of member it names, shown or not.</summary>
    public Avalonia.Controls.Primitives.ToggleButton CompletionFilter(string named) => completion.Filter(named);

    /// <summary>What was typed of the name the completion list shows its rows for, while it shows.</summary>
    public string? CompletionNarrowedBy => completion.NarrowedBy;

    /// <summary>Holds the completion list's next rows, made and not yet shown (<see cref="CodeCompletion.HoldNextRows"/>).</summary>
    public Task HoldNextCompletionRows(Task until) => completion.HoldNextRows(until);

    /// <summary>The label of the completion list's chosen row, while it shows.</summary>
    public string? CompletionChosen => completion.Chosen;

    /// <summary>The controls showing the completion list's rows on screen, while it shows.</summary>
    public IReadOnlyList<Control> CompletionRowControls => completion.RowControls;

    /// <summary>The controls the completion list has made for its rows, shown or not.</summary>
    public IReadOnlyList<Control> CompletionRowsLaidOut => completion.RowsLaidOut;

    /// <summary>What the hover card says while it shows, null otherwise.</summary>
    public string? HoverText => quickInfo.Text;

    /// <summary>What is at the caret as plain text (Read as Text): the problems on its line and what the file's language
    /// says of it (<see cref="QuickInfo.WordsAtAsync"/>).</summary>
    public Task<string> WordsAtCaretAsync(CancellationToken cancel) => quickInfo.WordsAtAsync(context.Caret, cancel);

    /// <summary>The rows of a paused program's value the hover card shows, while it shows them.</summary>
    public Debugging.VariablesList? HoverValues => quickInfo.Values;

    /// <summary>The hover card while it shows, its frame the popups' (<c>Border.popup</c>).</summary>
    public Border? HoverCard => quickInfo.Card;

    /// <summary>The words of the link the keys stepped to in the hover card, while it has them; null otherwise.</summary>
    public string? HoverLink => quickInfo.SteppedLink;

    /// <summary>What Parameter Info's card says, while it shows.</summary>
    public string? SignatureText => parameterInfo.Text;

    /// <summary>Parameter Info's card while it shows, its frame the popups' (<c>Border.popup</c>).</summary>
    public Border? SignatureCard => parameterInfo.Card;

    /// <summary>Whether Parameter Info's card waits unseen under another popup at its line (<see cref="PopupPlacement.GivesWayAtLine"/>).</summary>
    public bool SignatureGivesWay => parameterInfo.Card is { } card && popups.GivesWay(card);

    /// <summary>The name in the rename box while it is open, null otherwise.</summary>
    public string? Renaming => popups.Modal is RenameBox box ? box.Text : null;

    /// <summary>The files the open rename box offers to rename with the type, none while it offers none.</summary>
    public IReadOnlyList<string> RenameOffersFiles => popups.Modal is RenameBox box ? box.Files : [];

    /// <summary>Rename's options as they were left: whether a type's files and a file's type are renamed with it.</summary>
    public RenameSettings RenameSettings
    {
        get => actions.RenameSettings;
        set => actions.RenameSettings = value;
    }

    /// <summary>What the open list of choices (fixes, refactorings, definitions) offers, by its words; empty with none open.</summary>
    public IReadOnlyList<string> Offered => popups.Offered;

    /// <summary>Whether part of what the server offers somewhere is still to come, which the next to ask there shares.</summary>
    public bool IsAskingOffers => actions.IsAsking;

    /// <summary>What the list of choices shown says beside each of <see cref="Offered"/>.</summary>
    public IReadOnlyList<string> OfferedDetails => popups.OfferedDetails;

    /// <summary>What the open list of choices is titled ("Select expression to parenthesize"); null with none open.</summary>
    public string? OfferedTitle => popups.OfferedTitle;

    /// <summary>A titled list of choices at the caret (Inspect This), the one chosen handed on, or null where it was given up.</summary>
    public void OfferAtCaret(Words title, IReadOnlyList<Choice> choices, Func<Choice?, Task> done) =>
        popups.ShowModal(new ChoicePopup(title, choices), context.Caret, title, done);

    /// <summary>A search popup of places under the line at <paramref name="offset"/> of the active editor (Show Usages'),
    /// placed, held to the editor and dismissed as a list of choices is: the row chosen handed on, or null where it was given up.</summary>
    public void ShowAtLine<T>(SearchPopup<T> popup, int offset, Words what, Action<T?> done) where T : class =>
        popups.ShowModal(popup, context.Editor.PointOf(Math.Min(offset, context.Editor.Document.Snapshot.Length)), what, done);

    /// <summary>The list of choices, search popup or rename box open at a line; null with none.</summary>
    public Control? AtLine => popups.Modal;

    /// <summary>Closes a list or box open at a line while it is the one open, answering nothing.</summary>
    public void Close(Control atLine)
    {
        if (popups.Modal == atLine)
        {
            popups.CloseModal();
        }
    }

    /// <summary>While the debugger is paused, the value of what the pointer rests on, which the hover card shows
    /// instead of the symbol's description; in a debugged app's .axaml file, a binding's.</summary>
    public Func<int, CancellationToken, Task<DebuggerHover?>>? DebuggerValue
    {
        get => quickInfo.DebuggerValue;
        set => quickInfo.DebuggerValue = value;
    }

    /// <summary>A popup of the window's own on the popups' layer (the colour picker) placed at the line of the active editor
    /// whose top is <paramref name="at"/>, as a card is (<see cref="PopupPlacement.Place(Control, Point, bool)"/>), and closed
    /// by <paramref name="close"/> with the assistance's own popups once that editor is no longer the active one; each popup
    /// so placed is closed then, whichever was placed last.</summary>
    public void PlaceAtLine(Control popup, Point at, Action close)
    {
        popups.Place(popup, at, above: false);
        closeOwn[popup] = close;
    }

    /// <summary>Scrolls the active editor so a popup of the window's own fits whole under the line starting at
    /// <paramref name="start"/> (<see cref="PopupPlacement.RoomUnder"/>), before it is placed there.</summary>
    public void RoomUnder(Control popup, int start) => popups.RoomUnder(popup, start);

    /// <summary>What closes each of the window's own popups placed at a line (<see cref="PlaceAtLine"/>) since the active editor
    /// last changed.</summary>
    private readonly Dictionary<Control, Action> closeOwn = [];

    /// <summary>A value read for the card at an offset of the file shown, its row taking the keys (Quick Evaluate Expression).</summary>
    public void ShowValue(int offset, DebuggerHover value) => quickInfo.ShowValue(offset, value);

    /// <summary>How many places Quick Implementations shows the code of, and how many lines of each.</summary>
    private const int MostPeeked = 4;

    private const int MostPeekedLines = 30;

    /// <summary>Quick Implementations: the code of what implements the symbol at the caret, else of its declaration, each
    /// under its file and line, in a card at the caret.</summary>
    public Task QuickImplementationsAsync(Words title) => quickInfo.PeekAsync(title, Refusals.NothingImplements, async (card, cancel) =>
    {
        if (context.Editors.Active is not { } file || context.ServerOf(file)?.Lsp is not { } lsp)
        {
            return;
        }
        int offset = context.Caret;
        IReadOnlyList<LspLocation> places = await lsp.ImplementationAsync(offset, cancel);
        if (places.Count == 0)
        {
            places = await lsp.DefinitionAsync(offset, cancel);
        }
        string root = context.Root ?? string.Empty;
        foreach (LspLocation place in places.Take(MostPeeked))
        {
            string path = DocumentUris.ToPath(place.Uri);
            TextSnapshot? open = ServerPlaces.TextOf(context.Editors, path);
            if (await BackgroundWork.Run(() => Peeked(open ?? ServerPlaces.Read(path), path, place.Range.Start), cancel) is { } peeked)
            {
                card.AddText(string.Create(CultureInfo.InvariantCulture, $"{PathNames.Shown(path, root)}:{peeked.Line + 1}"));
                card.AddCode(peeked.Code, Passenger.Languages.Language.ForPath(path));
            }
        }
    });

    /// <summary>The code a place declares, from where its declaration begins (a C# member or type whole, by the file's parse;
    /// in another language, the place's line), its lines but the first set back by the first's indent, at most
    /// <see cref="MostPeekedLines"/> of them; null for a file that could not be read.</summary>
    private static (int Line, string Code)? Peeked(TextSnapshot? text, string path, LspPosition at)
    {
        if (text is null)
        {
            return null;
        }
        int offset = text.GetOffset(ServerPlaces.PositionOf(text, at));
        LineSpan placed = text.GetLine(text.GetLineFromOffset(offset));
        TextRange whole = Passenger.Languages.Language.ForPath(path) == Passenger.Languages.Language.CSharp
            && Passenger.Languages.CSharp.CodeStructure.Containing(new Passenger.Languages.CSharp.ParsedText(Passenger.Languages.CSharp.CSharpParsing.Parse(text.ToString()), text), new TextRange(offset, 0), select: true) is { } found
                ? found.Whole
                : new TextRange(placed.Start, placed.Length);
        int line = text.GetLineFromOffset(whole.Start);
        int indent = whole.Start - text.GetLineStart(line);
        string[] lines = text.GetText(whole.Start, whole.Length).Split('\n');
        IEnumerable<string> shown = lines.Take(MostPeekedLines).Select((each, i) => i > 0 && each.Length >= indent && string.IsNullOrWhiteSpace(each[..indent]) ? each[indent..] : each);
        return (line, string.Join('\n', shown) + (lines.Length > MostPeekedLines ? "\n…" : string.Empty));
    }

    /// <summary>Error Description: the problems on the caret's line, each in its kind's colour, in a card at the caret.</summary>
    public Task ErrorDescriptionAsync(Words title) => quickInfo.PeekAsync(title, Refusals.NoProblemHere, (card, _) =>
    {
        TextSnapshot text = context.Editor.Document.Snapshot;
        LineSpan line = text.GetLine(text.GetLineFromOffset(Math.Min(context.Caret, text.Length)));
        foreach (Marker marker in context.Editor.Markers.Where(m => m.Range.Start <= line.End && (m.Range.End > line.Start || m.Range.Start == line.Start)))
        {
            card.AddProblem(marker);
        }
        return Task.CompletedTask;
    });

    /// <summary>Expression Type Info: the type of the expression at the caret, as C# writes it there, in a card.</summary>
    public Task ExpressionTypeAsync(Words title) => quickInfo.PeekAsync(title, Refusals.NoExpressionType, async (card, cancel) =>
    {
        if (context.Editors.Active is { } file && file.Language == Passenger.Languages.Language.CSharp && context.ServerOf(file)?.Lsp is { } lsp
            && (await lsp.ExtensionAsync<Roslyn.Extension.ExpressionTyped>(Roslyn.Extension.Handlers.ExpressionType, new Roslyn.Extension.Caret(lsp.PlaceOf(context.Caret)), cancel)).Type is { } type)
        {
            card.AddCode(type, Passenger.Languages.Language.CSharp);
        }
    });

    /// <summary>Copy Reference's text: the symbol at the caret named whole where C# names one there (<see
    /// cref="Roslyn.Extension.SymbolReferenced"/>), else the file's path in <paramref name="folder"/>, or whole outside it,
    /// and the caret's line.</summary>
    public async Task<string> ReferenceAsync(OpenDocument file, int caret, string? folder)
    {
        TextSnapshot asked = file.Text.Snapshot;
        if (file.Language == Passenger.Languages.Language.CSharp && context.ServerOf(file)?.Lsp is { } lsp
            && (await lsp.ExtensionAsync<Roslyn.Extension.SymbolReferenced>(Roslyn.Extension.Handlers.SymbolReference, new Roslyn.Extension.Caret(lsp.PlaceOf(caret)),
                CancellationToken.None)).Reference is { } named)
        {
            return named;
        }
        return LinePlaces.WithLine(LinePlaces.OfFile(file.Path, folder), asked, caret);
    }

    /// <summary>Show File Path: the file shown and each folder above it, in a list at the caret; the one chosen is shown in
    /// the system's file manager by <paramref name="reveal"/>.</summary>
    public void ShowFilePath(Words title, OpenDocument file, Action<string> reveal)
    {
        List<Choice> choices = [new Choice(Words.Verbatim(Path.GetFileName(file.Path)), Words.Verbatim(file.Path), file.Path)];
        foreach (string folder in FoldersUp.From(Path.GetDirectoryName(file.Path) ?? string.Empty))
        {
            choices.Add(new Choice(Words.Verbatim(Path.GetFileName(folder) is { Length: > 0 } name ? name : folder), Words.Verbatim(folder), folder));
        }
        popups.ShowModal(new ChoicePopup(title, choices), context.Caret, title, choice =>
        {
            if (choice?.Value is string chosen)
            {
                reveal(chosen);
            }
            return Task.CompletedTask;
        });
    }

    /// <summary>Places of the file shown to go to, by their names (Go to Region's): straight to one, else a list at the
    /// caret to choose from; <paramref name="none"/> said where there are none.</summary>
    public void ShowPlaces(Words title, OpenDocument file, IReadOnlyList<int> offsets, IReadOnlyList<string> names, Words none)
    {
        ServerLines lines = ServerLines.Of(file.Text.Snapshot);
        string uri = DocumentUris.FromPath(file.Path);
        navigation.Go([.. offsets.Select(offset => Place(lines.PositionOf(offset)))], context.Caret, title, none, [.. names.Select(n => (Words?)Words.Verbatim(n))]);

        LspLocation Place(LspPosition at) => new(uri, new LspRange(at, at));
    }

    /// <summary>Places in any file to go to, by their names (Go to Test's): straight to one, else a list at the caret to
    /// choose from; <paramref name="none"/> said where there are none.</summary>
    public void ShowPlaces(Words title, IReadOnlyList<(string Path, TextSnapshot Text, int Offset, string Name)> places, Words none)
    {
        navigation.Go([.. places.Select(p =>
        {
            LspPosition at = ServerLines.Of(p.Text).PositionOf(p.Offset);
            return new LspLocation(DocumentUris.FromPath(p.Path), new LspRange(at, at));
        })], context.Caret, title, none, [.. places.Select(p => p.Name)]);
    }

    /// <summary>What the hover card says of a line-end annotation of the file shown (<see cref="QuickInfo.AnnotationCard"/>).</summary>
    internal Func<LineAnnotation, IHoverCard, bool>? AnnotationCard
    {
        get => quickInfo.AnnotationCard;
        set => quickInfo.AnnotationCard = value;
    }

    /// <summary>What the gutter's hover says beside a line of the file shown (<see cref="QuickInfo.GutterWords"/>).</summary>
    public Func<int, IReadOnlyList<string>?>? GutterWords
    {
        get => quickInfo.GutterWords;
        set => quickInfo.GutterWords = value;
    }

    /// <summary>What a rest over a word of a row above a line says (<see cref="QuickInfo.AboveWords"/>).</summary>
    public Func<RowAboveWord, Words?>? AboveWords
    {
        get => quickInfo.AboveWords;
        set => quickInfo.AboveWords = value;
    }

    /// <summary>The window's JavaScript, TypeScript, HTML, CSS and JSON, for a web file shown.</summary>
    public Func<WebLanguages?>? Web
    {
        get => context.Web;
        set => context.Web = value;
    }

    /// <summary>The window's XAML, for a XAML file shown.</summary>
    public Func<XamlService?>? Xaml
    {
        get => context.Xaml;
        set => context.Xaml = value;
    }

    /// <summary>The window's MSBuild code help, for a project file shown.</summary>
    public Func<MSBuildService?>? MSBuild
    {
        get => context.MSBuild;
        set => context.MSBuild = value;
    }

    /// <summary>The stylesheets the window's pages link, for a Razor or HTML file shown.</summary>
    public Func<PageStylesheets?>? Stylesheets
    {
        get => context.Stylesheets;
        set => context.Stylesheets = value;
    }

    /// <summary>The scenes of the window's Godot projects, for a scene shown.</summary>
    internal Func<Godot.GodotShaderMarks?>? GodotShaders
    {
        get => context.GodotShaders;
        set => context.GodotShaders = value;
    }

    /// <summary>The open GDScripts' own trees and types, for a script shown.</summary>
    internal Func<Godot.GodotScriptTypes?>? GodotScriptTypes
    {
        get => context.GodotScriptTypes;
        set => context.GodotScriptTypes = value;
    }

    public Func<Godot.GodotSceneIndex?>? GodotScenes
    {
        get => context.GodotScenes;
        set => context.GodotScenes = value;
    }

    /// <summary>The text-serialized assets of the window's Unity project, for a script or asset shown.</summary>
    public Func<Unity.UnityAssetIndex?>? UnityAssets
    {
        get => context.UnityAssets;
        set => context.UnityAssets = value;
    }

    /// <summary>The project of a game engine keeping companions beside its files that a path is of (<see cref="Passenger.Workspace.CompanionFiles"/>).</summary>
    public Func<string, Passenger.Workspace.CompanionProject?> CompanionsOf
    {
        get => context.CompanionsOf;
        set => context.CompanionsOf = value;
    }

    /// <summary>The session's reading of each open AppHost of another language than C#, which its code help answers from.</summary>
    internal Func<Aspire.AppHostChecks?>? AppHostChecks
    {
        get => context.Languages.AppHosts.Checks;
        set => context.Languages.AppHosts.Checks = value;
    }

    /// <summary>The session's reading of each open Web Forms page, which its code help answers from.</summary>
    internal Func<WebForms.ViewChecks?>? Views
    {
        get => context.Languages.Views.Checks;
        set
        {
            context.Languages.Views.Checks = value;
            context.Languages.Pages.Views = value;
        }
    }

    internal Func<WebForms.PageChecks?>? Pages
    {
        get => context.Languages.Pages.Checks;
        set => context.Languages.Pages.Checks = value;
    }

    /// <summary>The solution's projects, which a Dockerfile's project is found among.</summary>
    public Func<IReadOnlyList<ProjectModel>>? Projects
    {
        get => context.Languages.Compose.Projects;
        set => context.Languages.Compose.Projects = value;
    }

    /// <summary>The projects a settings file or a secrets.json configures (the session's <see cref="ProjectSession.ConfiguredBy"/>).</summary>
    public Func<string, IReadOnlyList<ConfigurationProject>>? ConfiguredBy
    {
        get => context.Languages.Settings.ConfiguredBy;
        set => context.Languages.Settings.ConfiguredBy = value;
    }

    /// <summary>A C# file's code with the configurations of the programs that run it (the session's <see cref="ProjectSession.ConfiguredCodeOf"/>).</summary>
    public Func<string, ConfiguredCode?>? ConfiguredCodeOf
    {
        get => context.Languages.CSharp.ConfiguredCodeOf;
        set => context.Languages.CSharp.ConfiguredCodeOf = value;
    }

    /// <summary>What the window gives the editor's commands of its BDD (<see cref="GherkinAssist"/>).</summary>
    internal Func<Bdd.BddSource?>? Bdd
    {
        get => context.Languages.Gherkin.Source;
        set => context.Languages.Gherkin.Source = value;
    }

    /// <summary>The open folder and its files by their paths from it, which an .editorconfig's sections match.</summary>
    public Func<(string Folder, IReadOnlyList<string> Files)?>? IndexedFiles
    {
        get => context.Languages.EditorConfig.Indexed;
        set => context.Languages.EditorConfig.Indexed = value;
    }

    /// <summary>How Reformat Code writes a SQL file's keywords, as Settings leaves it.</summary>
    public Database.SqlKeywordCase SqlKeywords
    {
        get => context.Languages.Sql.Keywords;
        set => context.Languages.Sql.Keywords = value;
    }

    internal SqlAssist Sql => context.Languages.Sql;

    /// <summary>A SQL file's database and what its connection holds, where it is a console (<see cref="SqlAssist.Live"/>).</summary>
    public Func<OpenDocument, (Database.DatabaseKind Kind, Task<Database.SqlCatalog?> Catalog)?>? SqlLive
    {
        get => context.Languages.Sql.Live;
        set => context.Languages.Sql.Live = value;
    }

    /// <summary>The open folder's repository, whose configuration declares a .gitattributes' drivers and which says what a
    /// .gitignore's lines ignore.</summary>
    public Func<Passenger.Vcs.Git?>? Repository
    {
        get => context.Languages.GitAttributes.Repository;
        set => context.Languages.GitAttributes.Repository = context.Languages.GitIgnore.Repository = value;
    }

    /// <summary>What an .editorconfig's readers take of it, with what Roslyn's server read of it where it answers, which its
    /// marks are checked against.</summary>
    internal Task<EditorConfigKnown> EditorConfigKnownAsync(OpenDocument document) => context.Languages.EditorConfig.KnownAsync(document);

    /// <summary>The routes the request on a line (the editor's, from zero) of an .http file calls.</summary>
    public Func<string, int, IReadOnlyList<LspLocation>>? HttpRouteTargets
    {
        get => context.Languages.Http.HttpRouteTargets;
        set => context.Languages.Http.HttpRouteTargets = value;
    }

    /// <summary>The .http requests that call the route a file declares at an offset, found off the window's thread, with the
    /// route's words; null where it declares none.</summary>
    public Func<string, int, (string Title, Task<IReadOnlyList<LspLocation>> Requests)?>? RouteCallers
    {
        get => context.Languages.Http.RouteCallers;
        set => context.Languages.Http.RouteCallers = value;
    }

    /// <summary>The last exchange of each named request of an .http file the session sent, by name, whose parts completion
    /// offers.</summary>
    public Func<string, IReadOnlyDictionary<string, Endpoints.SentExchange>>? HttpSent
    {
        get => context.Languages.Http.SentOf;
        set => context.Languages.Http.SentOf = value;
    }

    /// <summary>The open folder, up to which an .http file's environment files are looked for.</summary>
    public Func<string?>? HttpFolder
    {
        get => context.Languages.Http.Folder;
        set => context.Languages.Http.Folder = value;
    }

    /// <summary>The fixes Passenger offers itself at an offset of a file, which Show Fixes and Refactorings lists before asking the
    /// language server; none by default.</summary>
    public Func<OpenDocument, int, IReadOnlyList<EditorFix>>? EditorFixes
    {
        get => actions.EditorFixes;
        set => actions.EditorFixes = value;
    }

    /// <summary>The fixes Passenger offers itself at an offset of a file that a language server is asked for first, listed
    /// after <see cref="EditorFixes"/>; none by default.</summary>
    public Func<OpenDocument, int, Task<IReadOnlyList<EditorFix>>>? EditorFixesAsked
    {
        get => actions.EditorFixesAsked;
        set => actions.EditorFixesAsked = value;
    }

    /// <summary>Asks the person for a value a fix sets (a title, what is asked, whether it is a secret, masked as typed);
    /// null when they gave none.</summary>
    public Func<Words, Words, bool, Task<string?>>? AskValue
    {
        get => actions.AskValue;
        set => actions.AskValue = value;
    }

    /// <summary>Asks the person to agree to a fix (a title, what is asked, the button that agrees); whether they did.</summary>
    public Func<Words, Words, Words, Task<bool>>? ConfirmFix
    {
        get => actions.ConfirmFix;
        set => actions.ConfirmFix = value;
    }

    /// <summary>The templates in force, as Settings leaves them.</summary>
    public TemplateSet Templates
    {
        get => completion.Templates;
        set => completion.Templates = value;
    }

    /// <summary>Whether the card the pointer brings over C# says the symbol's whole documentation at once, as Quick
    /// Documentation does, as Settings leaves it.</summary>
    public bool FullDocumentationOnHover
    {
        get => quickInfo.WholeOnHover;
        set => quickInfo.WholeOnHover = value;
    }

    /// <summary>Whether a C# method chosen from completion is written called, as Settings leaves it.</summary>
    public bool CompletionParentheses
    {
        get => completion.CallsMethods;
        set => completion.CallsMethods = value;
    }

    /// <summary>Whether C# is formatted as it is typed, at a statement's ';', a block's '}' and Enter between a '{' and its
    /// '}', as Settings leaves it.</summary>
    public bool FormatOnType
    {
        get => context.Languages.CSharp.FormatsOnType;
        set => context.Languages.CSharp.FormatsOnType = value;
    }

    /// <summary>The XAML code style as Settings leaves it, which a file's .editorconfig overrides.</summary>
    public XamlFormatSettings XamlFormat
    {
        get => context.Languages.Xaml.XamlFormat;
        set => context.Languages.Xaml.XamlFormat = value;
    }

    /// <summary>The GDScript code style as Settings leaves it, which a file's .editorconfig overrides, and whether a save
    /// reformats a script first.</summary>
    public (Passenger.Workspace.GDScript.GDScriptFormatSettings Style, bool OnSave) GDScriptFormat
    {
        get => (context.Languages.GDScript.Format, context.Languages.GDScript.FormatsOnSave);
        set => (context.Languages.GDScript.Format, context.Languages.GDScript.FormatsOnSave) = value;
    }

    private CodeEditor Editor => context.Editor;

    /// <summary>Keys the open popups take before the editor does: the completion list's Up, Down, Enter,
    /// Tab and Escape, Parameter Info's keys for its next and previous overload, and Escape for a card.</summary>
    public bool TakeKey(string action)
    {
        if (completion.TakeKey(action))
        {
            return true;
        }
        if (OverloadStep(action) is { } step)
        {
            parameterInfo.Step(step);
            return true;
        }
        if (action == EditorActions.Escape && (parameterInfo.IsVisible || quickInfo.IsVisible))
        {
            parameterInfo.Hide(cancel: false);
            quickInfo.Hide();
            return true;
        }
        return false;
    }

    /// <summary>Whether Parameter Info shows a call of several overloads, which its keys step through.</summary>
    public bool StepsOverloads => parameterInfo.Steps;

    /// <summary>The step a key of the editor's takes through Parameter Info's overloads while it shows several (the keys
    /// of Next and Previous Overload, <see cref="AppActions.KeysIn"/>); null for none.</summary>
    private int? OverloadStep(string action) =>
        !parameterInfo.Steps ? null
        : action == AppActions.KeysIn(AppActions.NextOverload) ? 1
        : action == AppActions.KeysIn(AppActions.PreviousOverload) ? -1
        : null;

    /// <summary>Closes the list of choices, search of places or rename box open in a window, as Escape there does wherever
    /// the keys are, saying whether one was.</summary>
    public bool Dismiss(Avalonia.Controls.TopLevel window) => popups.Dismiss(window);

    /// <summary>A refactoring a GDScript script has of Passenger's own, over its reading of the project's scripts
    /// (<see cref="CodeActions.GDScriptRefactor"/>), and other code has as <paramref name="csharp"/> makes it.</summary>
    private Task ScriptOrCSharp(ActionContext context, string id, GDScriptRefactoring script, Func<Task> csharp) =>
        CodeActions.IsGDScript(context.File) ? actions.AskingAsync(id, () => actions.GDScriptRefactor(script)) : csharp();

    /// <summary>The code actions, on the active editor's caret: those that ask the language server need a C# file of a
    /// folder it runs for; the error steps and Quick Documentation (the problems there, a paused program's values) only a
    /// file.</summary>
    public void AddActions(ActionRegistry registry)
    {
        context.Work = registry.Work;
        WebAssist web = context.Languages.Web;
        Code(AppActions.Complete, ActionTitles.Complete, context => IdeErrors.Observe(completion.Start(null)), new("Code/Code Completion", 0, 0), xaml: true, msbuild: true,
            http: true, godot: true, shader: true, gherkin: true, writes: true, config: true, shaderLab: true, query: true);
        Code(AppActions.SmartTypeCompletion, ActionTitles.SmartTypeCompletion, _ => IdeErrors.Observe(context.Current?.Lsp is { } lsp ? completion.FittingAsync(lsp) : Task.CompletedTask),
            new("Code/Code Completion", 0, 1), writes: true, csharp: true);
        Code(AppActions.CompleteStatement, ActionTitles.CompleteStatement, _ => completion.CompleteStatement(), new("Code/Code Completion", 1, 0), server: false, syntax: true, writes: true);
        registry.Add(new IdeAction(AppActions.NextOverload, ActionTitles.NextOverload, ActionGroups.Code, _ => parameterInfo.Step(1))
        {
            WhyNot = _ => parameterInfo.Steps ? null : Refusals.NoOverloadsShown,
        });
        registry.Add(new IdeAction(AppActions.PreviousOverload, ActionTitles.PreviousOverload, ActionGroups.Code, _ => parameterInfo.Step(-1))
        {
            WhyNot = _ => parameterInfo.Steps ? null : Refusals.NoOverloadsShown,
        });
        foreach (MemberKinds kind in MemberKindsOf.All)
        {
            // The list's keys while it shows its filters, the editor's own anywhere else.
            registry.Add(new IdeAction(MemberKindsOf.ActionOf(kind), ActionTitles.CompletionFilter(MemberKindsOf.Named(kind)), ActionGroups.Code, _ => completion.ToggleFilter(kind))
            {
                InEditor = true,
                WhyNot = _ => completion.WhyNotFilter(kind),
            });
        }
        // Passenger's own fixes first, which a file the server does not read (a XAML file) may have too.
        registry.Add(new IdeAction(AppActions.QuickFix, ActionTitles.QuickFix, ActionGroups.Code, context => IdeErrors.Observe(actions.ShowFixes(AppActions.QuickFix)))
        {
            WhyNot = context => (actions.OwnFixes(context.File, context.Editor.Selections.Primary.Caret).Count > 0 ? null : WhyNot(context, server: true, xaml: true))
                ?? context.ReadOnlyWhy,
            Menus = [new("Code", 0, 1)],
            Words = ["context actions", "quick actions", "quick fix", "light bulb", "lightbulb", "code actions"],
        });
        // Generate: the server's actions that write code for the type (constructors, equality, members, overrides).
        Code(AppActions.Generate, ActionTitles.Generate, context => IdeErrors.Observe(actions.ShowFixes(AppActions.Generate, a => RoslynNames.Generate.Any(w => ServerTitles.Begins(a.Title, w)), ActionTitles.Generate.TrimmedEnd('…'),
            none: AssistWords.NothingToGenerateHere)),
            new("Code", 0, 2), writes: true);
        Code(AppActions.SurroundWith, ActionTitles.SurroundWith, _ => completion.ShowSurround(), new("Code", 0, 3), server: false, syntax: true, markup: true, writes: true);
        // A file the folder's formatter lays out (Prettier, Oxfmt, Biome), a GDScript, a .feature, a SQL and an XML file need no language server.
        Words? WhyNotLaidOut(ActionContext context) => context.File?.Language.Told is not null ? Refusals.PageNotLaidOut
            : (context.File is { } file && (web.FolderReformats(file) || Godot.GodotScriptTypes.IsScript(file.Path) || Passenger.App.Bdd.FeatureChecks.IsFeature(file.Path)
            || file.Language == Passenger.Languages.Language.Sql || XamlAssist.LaysOut(file.Path))
            ? null : WhyNot(context, server: true, markup: true)) ?? context.ReadOnlyWhy;
        registry.Add(OverChosen(Tidying.Reformat, new IdeAction(AppActions.Reformat, ActionTitles.Reformat, ActionGroups.Code, context => IdeErrors.Observe(actions.Reformat()))
        {
            WhyNot = WhyNotLaidOut,
            Menus = [new("Code", 1, 0)],
        }));
        web.AddLintingActions(registry);
        registry.Add(OverChosen(Tidying.Cleanup, new IdeAction(AppActions.CodeCleanup, ActionTitles.CodeCleanup, ActionGroups.Code, context => IdeErrors.Observe(actions.Cleanup()))
        {
            WhyNot = WhyNotLaidOut,
            Menus = [new("Code", 1, 1)],
        }));
        IdeAction optimize = CodeAction(AppActions.OptimizeUsings, ActionTitles.OptimizeUsings, context => IdeErrors.Observe(actions.OptimizeUsings()), new("Code", 1, 2), writes: true);
        // A web language's server is asked for no imports.
        registry.Add(OverChosen(Tidying.OptimizeImports, optimize with { WhyNot = context => context.File is { } file && this.context.WebOf(file) is not null ? Refusals.NotCSharp : optimize.WhyNot(context) }));
        registry.Add(new IdeAction(AppActions.FindUnusedStepDefinitions, ActionTitles.FindUnusedStepDefinitions, ActionGroups.Code,
            context => IdeErrors.Observe(this.context.Languages.Gherkin.ShowUnusedAsync()))
        {
            WhyNot = _ => this.context.Languages.Gherkin.Source?.Invoke() is { HasProjects: true } ? null : Refusals.NoReqnrollProject,
            Menus = [new("Navigate", 2, 10)],
        });
        registry.Add(new IdeAction(AppActions.OrderScriptParts, ActionTitles.OrderScriptParts, ActionGroups.Code, context => IdeErrors.Observe(OrderScriptParts()))
        {
            WhyNot = context => context.File is not { } file ? Refusals.NoFile : !Godot.GodotScriptTypes.IsScript(file.Path) ? AssistWords.NotGDScript
                : context.ReadOnlyWhy,
            Menus = [new("Code", 1, 3)],
        });
        Code(AppActions.RefactorThis, ActionTitles.RefactorThis, context => IdeErrors.Observe(actions.ShowFixes(AppActions.RefactorThis, a => a.Kind?.StartsWith("refactor", StringComparison.Ordinal) == true, ActionTitles.RefactorThis.TrimmedEnd('…'),
            OwnRefactorings(registry, context))),
            new("Refactor", 0, 0), xaml: true, writes: true);
        Refactoring(AppActions.ChangeSignature, ActionTitles.ChangeSignature, GDScriptRefactoring.ChangeSignature, () => actions.AskingAsync(AppActions.ChangeSignature, actions.ChangeSignature), new("Refactor", 1, 1), csharp: true);
        Refactoring(AppActions.ExtractMethod, ActionTitles.ExtractMethod, GDScriptRefactoring.ExtractFunction, Picked(CodeActions.ExtractsMethod, AppActions.ExtractMethod, ActionTitles.ExtractMethod, renameMethod: true), new("Refactor", 1, 2));
        Refactoring(AppActions.IntroduceVariable, ActionTitles.IntroduceVariable, GDScriptRefactoring.ExtractVariable, Picked(CodeActions.IntroducesLocal, AppActions.IntroduceVariable, ActionTitles.IntroduceVariable),
            new("Refactor", 1, 3));
        Code(AppActions.IntroduceField, ActionTitles.IntroduceField, context => IdeErrors.Observe(actions.Refactor(CodeActions.IntroduceField, AppActions.IntroduceField)), new("Refactor", 1, 4), writes: true,
            refactors: true);
        Refactoring(AppActions.IntroduceParameter, ActionTitles.IntroduceParameter, GDScriptRefactoring.IntroduceParameter, () => actions.Refactor(CodeActions.IntroduceParameter, AppActions.IntroduceParameter), new("Refactor", 1, 5));
        Code(AppActions.ExtractInterface, ActionTitles.ExtractInterface, context => IdeErrors.Observe(actions.AskingAsync(AppActions.ExtractInterface, actions.ExtractInterface)), new("Refactor", 1, 6), writes: true, csharp: true);
        Refactoring(AppActions.Inline, ActionTitles.Inline, GDScriptRefactoring.Inline, Picked(CodeActions.Inlines, AppActions.Inline, ActionTitles.Inline),
            new("Refactor", 1, 7));
        Refactoring(AppActions.Move, ActionTitles.Move, GDScriptRefactoring.Move, () => actions.AskingAsync(AppActions.Move, actions.Move),
            new("Refactor", 2, 0), csharp: true);
        Refactoring(AppActions.SafeDelete, ActionTitles.SafeDelete, GDScriptRefactoring.SafeDelete, () => actions.SafeDelete(), new("Refactor", 2, 1), csharp: true);
        Code(AppActions.PullMembersUp, ActionTitles.PullMembersUp, context => IdeErrors.Observe(actions.AskingAsync(AppActions.PullMembersUp, () => actions.MoveMembers(up: true))), new("Refactor", 3, 0), writes: true, csharp: true);
        Code(AppActions.PushMembersDown, ActionTitles.PushMembersDown, context => IdeErrors.Observe(actions.AskingAsync(AppActions.PushMembersDown, () => actions.MoveMembers(up: false))), new("Refactor", 3, 1), writes: true, csharp: true);
        Code(AppActions.EncapsulateField, ActionTitles.EncapsulateField, context => IdeErrors.Observe(actions.Refactor(CodeActions.EncapsulateField, AppActions.EncapsulateField)), new("Refactor", 3, 2), writes: true,
            refactors: true);
        registry.Add(new IdeAction(AppActions.ExtractResource, ActionTitles.ExtractResource, ActionGroups.Code, context => IdeErrors.Observe(actions.AskingAsync(AppActions.ExtractResource, actions.ExtractResource)))
        {
            WhyNot = context => WhyNotXaml(context),
            Menus = [new("Refactor", 4, 0)],
        });
        registry.Add(new IdeAction(AppActions.ExtractStyle, ActionTitles.ExtractStyle, ActionGroups.Code, context => IdeErrors.Observe(actions.AskingAsync(AppActions.ExtractStyle, actions.ExtractStyle)))
        {
            WhyNot = context => WhyNotXaml(context),
            Menus = [new("Refactor", 4, 1)],
        });
        Code(AppActions.GoToDeclaration, ActionTitles.GoToDeclaration, context => IdeErrors.Observe(navigation.GoToDefinition(Caret)), new("Navigate", 2, 0), xaml: true, msbuild: true, http: true,
            godot: true, shader: true, gherkin: true, link: true, config: true, unity: true, shaderLab: true, generated: true);
        Code(AppActions.DerivedSymbols, ActionTitles.DerivedSymbols, context => IdeErrors.Observe(navigation.GoToDerivedSymbols(Caret)), new("Navigate", 2, 1));
        Code(AppActions.GoToImplementation, ActionTitles.GoToImplementation, context => IdeErrors.Observe(navigation.GoToImplementation(Caret)), new("Navigate", 2, 2));
        Code(AppActions.GoToInterceptor, ActionTitles.GoToInterceptor, _ => IdeErrors.Observe(context.Languages.CSharp.GoToInterceptorAsync(Caret)), new("Navigate", 2, 3), csharp: true);
        Code(AppActions.GoToTypeDeclaration, ActionTitles.GoToTypeDeclaration, context => IdeErrors.Observe(navigation.GoToTypeDeclaration(Caret)), new("Navigate", 2, 4));
        Code(AppActions.BaseSymbols, ActionTitles.BaseSymbols, context => IdeErrors.Observe(navigation.GoToBaseSymbols(Caret)), new("Navigate", 2, 5));
        Code(AppActions.FindUsages, ActionTitles.FindUsages, context => IdeErrors.Observe(navigation.FindUsages(Caret)), new("Navigate", 2, 6), xaml: true, shader: true, gherkin: true, shaderLab: true);
        this.context.FindsUsages = shown => registry[AppActions.FindUsages]!.WhyNot(registry.Context()) is null
            && (this.context.WebOf(shown) is not { } web || CodeActions.IsGDScript(shown) || web.Provides("referencesProvider"));
        Code(AppActions.ShowUsages, ActionTitles.ShowUsages, context => IdeErrors.Observe(navigation.FindUsages(Caret, inPopup: true)), new("Navigate", 2, 9), xaml: true, shader: true, gherkin: true, shaderLab: true);
        Code(AppActions.ParameterInfo, ActionTitles.ParameterInfo, context => IdeErrors.Observe(parameterInfo.Show(asked: true)), new("View", 1, 2), xaml: true);
        Code(AppActions.NextError, ActionTitles.NextError, _ => navigation.StepToMarker(forward: true), new("Navigate", 3, 0), server: false);
        Code(AppActions.PreviousError, ActionTitles.PreviousError, _ => navigation.StepToMarker(forward: false), new("Navigate", 3, 1), server: false);
        // With the completion list open, the chosen item's documentation, which its card beside the list shows, is read out.
        Code(AppActions.QuickDocumentation, ActionTitles.QuickDocumentation, context =>
        {
            if (completion.IsOpen)
            {
                completion.SayDocumentation();
            }
            else
            {
                quickInfo.QuickDocumentation();
            }
        }, new("View", 1, 1), server: false);

        // One that edits the file shown (writes) greys on a read-only one, a file the language server serves too.
        void Code(string id, Words title, Action<ActionContext> run, MenuPlace menu, bool server = true, bool syntax = false, bool xaml = false, bool markup = false, bool msbuild = false,
            bool http = false, bool godot = false, bool shader = false, bool gdscript = false, bool gherkin = false, bool writes = false, bool link = false, bool config = false,
            bool csharp = false, bool refactors = false, bool unity = false, bool shaderLab = false, bool generated = false, bool query = false) =>
            registry.Add(CodeAction(id, title, run, menu, server, syntax, xaml, markup, msbuild, http, godot, shader, gdscript, gherkin, writes, link, config, csharp, refactors, unity,
                shaderLab, generated, query));

        // A refactoring of both GDScript's reading and C#'s server (csharp: of C#'s alone among the server's languages), else a web server's.
        void Refactoring(string id, Words title, GDScriptRefactoring script, Func<Task> inCSharp, MenuPlace menu, bool csharp = false) =>
            Code(id, title, context => IdeErrors.Observe(ScriptOrCSharp(context, id, script, inCSharp)), menu, gdscript: true, writes: true, csharp: csharp, refactors: !csharp);

        // The server's refactoring its code action of a kind offers, named as its action is.
        Func<Task> Picked(Func<CodeAction, bool> pick, string id, Words title, bool renameMethod = false) =>
            () => actions.Refactor(pick, title.TrimmedEnd('…'), renameMethod, id);

        // Reformat Code, Code Cleanup and Optimize Imports run over what the Explorer has chosen where they are asked of it.
        IdeAction OverChosen(Tidying kind, IdeAction action) => action with
        {
            Run = context =>
            {
                if (this.context.Chosen(context) is { } chosen)
                {
                    IdeErrors.Observe(actions.TidyChosenAsync(kind, chosen));
                }
                else
                {
                    action.Run(context);
                }
            },
            WhyNot = context => this.context.Chosen(context) is { } chosen ? chosen.WhyNot(kind) : action.WhyNot(context),
        };

        // One of C#'s own refactorings (csharp) works in a C# file alone, or a GDScript where it has a GDScript path; a server's (refactors) where it has some.
        IdeAction CodeAction(string id, Words title, Action<ActionContext> run, MenuPlace menu, bool server = true, bool syntax = false, bool xaml = false, bool markup = false,
            bool msbuild = false, bool http = false, bool godot = false, bool shader = false, bool gdscript = false, bool gherkin = false, bool writes = false, bool link = false,
            bool config = false, bool csharp = false, bool refactors = false, bool unity = false, bool shaderLab = false, bool generated = false, bool query = false) =>
            new(id, title, ActionGroups.Code, run)
            {
                // No server's document is asked for .http requests, Godot scenes' paths, Unity assets' references, shaders' names, ShaderLab's commands, features' steps, an .editorconfig's keys, a database's queries, or (generated) a generator's code copied.
                WhyNot = action => (writes && !WholeFile.Contains(id) ? action.WhyNotOnCode : null) ?? (http && this.context.Languages.Http.IsHttpFile(action.File) || godot && IsGodotScene(action.File) || unity && IsUnityAsset(action.File)
                    || config && action.File is { } own && IsConfigFile(own)
                    || shader && action.File is { } file && GodotFileKinds.IsShader(file.Path)
                    || shaderLab && (action.File?.Language == Passenger.Languages.Language.ShaderLab || id != AppActions.Complete && ShaderLabAssist.NamesProperties(this.context, action.File))
                    || query && action.File is { } asks && Database.SqlConsole.Speaks(asks.Language)
                    || gherkin && action.File is { } feature && Passenger.App.Bdd.FeatureChecks.IsFeature(feature.Path)
                    || id == AppActions.GoToDeclaration && action.File is { } sql && Sql.SourceOf(sql) is not null
                    || generated && this.context.CSharp is not null && action.File is { } made && GeneratedCode.IsCopy(made.Path) ? null
                    : gdscript && CodeActions.IsGDScript(action.File) ? action.ReadOnlyWhy
                    : WhyNot(action, server, syntax, xaml, markup, msbuild) is { } why && !(link && action.File is not null && action.Editor.LinkOn(action.Editor.Selections.Primary.Caret) is not null) ? why
                    : csharp && action.File?.Language != Passenger.Languages.Language.CSharp ? Refusals.NotCSharp
                    : refactors && action.File is { } served && this.context.WebOf(served) is { RefactorsNone: true } web ? Refusals.NoRefactorings(ServerShown(served, web))
                    : null)
                    ?? (writes ? action.ReadOnlyWhy : null),
                Menus = [menu],
            };
    }

    /// <summary>The actions of these that write the file shown whole, wherever the keys are, as Save does; every other that writes acts at
    /// the caret, so it is asked of the code alone (<see cref="ActionContext.OnCode"/>).</summary>
    private static readonly HashSet<string> WholeFile = [AppActions.OptimizeUsings];

    /// <summary>A web file's server as the status bar names it (TypeScript 7.0.2), else by its language (HTML).</summary>
    private Words ServerShown(OpenDocument file, WebDocument web) => context.Web?.Invoke()?.DetailOf(file) ?? Words.Verbatim(WebLanguages.Name(web.Kind));

    /// <summary>Passenger's own refactorings that Refactor This may list: the Refactor menu's, in its order, each that can run
    /// where Refactor This was asked, as its item there would, run there when chosen. Refactor This lists of them only those
    /// with something to make at the caret (<c>CodeActions.FittingAsync</c>), where the menu greys only those that cannot run
    /// in the file at all.</summary>
    private static IReadOnlyList<OwnRefactoring> OwnRefactorings(ActionRegistry registry, ActionContext context) =>
        [.. MainMenu.RunnableIn(registry, MainMenu.Refactor, context, AppActions.RefactorThis)
            .Select(id => new OwnRefactoring(id, registry[id]!.TitleWhere(context), registry.ShortcutsShown(id) ?? Words.Verbatim(string.Empty), () => registry.Run(id, context),
                CodeActions.ServersOf(id)))];

    private int Caret => Editor.Selections.Primary.Caret;

    private static readonly Task<TextRange?> NoReach = Task.FromResult<TextRange?>(null);

    /// <summary>What Go to Declaration would go from at an offset of the file shown, as its editor draws it: the name or link
    /// the file's language declares somewhere (<see cref="LanguageAssists.DeclaresAsync"/>), else a link there, which it
    /// follows; null where it goes nowhere, or the pointer moved on before the language answered.</summary>
    private Task<TextRange?> DeclaredFromAsync(int offset, CancellationToken cancel) =>
        context.Editors.Active is { } shown && ReferenceEquals(shown.Text, Editor.Document) ? DeclaredFromAsync(shown, Editor, offset, cancel) : NoReach;

    /// <summary>What Go to Declaration would go from at an offset of an open file, as an editor showing its text draws it.</summary>
    private async Task<TextRange?> DeclaredFromAsync(OpenDocument shown, CodeEditor editor, int offset, CancellationToken cancel)
    {
        TextSnapshot asked = shown.Text.Snapshot;
        bool declares = await context.Languages.DeclaresAsync(shown, offset);
        return !cancel.IsCancellationRequested && shown.Text.Snapshot == asked && (declares || editor.LinkOn(offset) is not null) ? editor.TokenAt(offset) : null;
    }

    /// <summary>Order Script's Parts on the GDScript shown, as one command of Undo, said in the status bar.</summary>
    private async Task OrderScriptParts()
    {
        if (context.Editors.Active is { } document)
        {
            using (Passenger.Core.BackgroundWork.Scope())
            {
                context.Say(await context.Languages.GDScript.OrderPartsAsync(document));
            }
        }
    }

    /// <summary>Rename at the editor's caret: a C# symbol through the server, a XAML name and a compose file's of its own.</summary>
    public void Rename() => actions.Rename();

    /// <summary>Find Usages of a GDScript's member or local by Passenger's reading (<see cref="CodeActions.GDScriptUsesAsync"/>).</summary>
    internal Task<(IReadOnlyList<Lsp.LspLocation> Places, IReadOnlyList<Passenger.Workspace.GDScript.GDScriptPlace> Unsure)?> GDScriptUsesAsync(OpenDocument document, int offset) =>
        actions.GDScriptUsesAsync(document, offset);

    /// <summary>Rename of a GDScript's member or local by Passenger's reading (<see cref="CodeActions.GDScriptRenameAsync"/>).</summary>
    internal Task<RefactorOutcome?> GDScriptRenameAsync(OpenDocument document, int offset, string name, bool anyway = false, Patience? patience = null) =>
        actions.GDScriptRenameAsync(document, offset, name, anyway, patience);

    /// <summary>Why Rename cannot run at the editor's caret, a file shown read-only included; null when it can.</summary>
    public Words? WhyNotRename(ActionContext context) => context.WhyNotOnCode
        ?? (IsGodotScene(context.File) || context.File is { } file && Passenger.App.Bdd.FeatureChecks.IsFeature(file.Path) ? null : WhyNot(context, server: true, xaml: true))
            ?? context.ReadOnlyWhy;

    /// <summary>Whether a file is an .editorconfig, a .gitattributes or a .gitignore, which Passenger reads itself.</summary>
    internal static bool IsConfigFile(OpenDocument file) =>
        file.Language == Passenger.Languages.Language.EditorConfig || file.Language == Passenger.Languages.Language.GitAttributes || GitIgnoreAssist.IsGitIgnore(file.Path);

    /// <summary>Whether a file is a text scene or resource of a Godot project, which Passenger reads itself.</summary>
    private bool IsGodotScene(OpenDocument? file) =>
        file is not null && GodotFileKinds.IsText(file.Path) && context.GodotOf(file.Path) is not null;

    /// <summary>Whether a file is a text-serialized asset of a Unity project, which Passenger reads itself.</summary>
    private bool IsUnityAsset(OpenDocument? file) =>
        file is not null && Passenger.Workspace.UnityAssetFile.IsAsset(file.Path) && context.UnityOf(file.Path) is not null;

    /// <summary>Why an action of a XAML file's alone cannot run: no file, a file not XAML of a project Passenger reads, or
    /// one that cannot be edited.</summary>
    private Words? WhyNotXaml(ActionContext action) =>
        action.File is null ? Refusals.NoFile
        : action.WhyNotOnCode is { } elsewhere ? elsewhere
        : context.XamlOf(action.File) is not { } markup || (markup.Loaded.IsCompleted && !markup.IsLoaded) ? AssistWords.NotProjectXaml
        : action.ReadOnlyWhy;

    /// <summary>Why an action cannot run: no file; for one that asks the server, none for the file (a source generator's
    /// code copied, which it has not); for one that edits by the file's syntax, a file not C# or one that cannot be edited.
    /// One that also edits XAML (<paramref name="markup"/>) takes any XAML file that can be edited; XAML and MSBuild files
    /// answer those they say they do.</summary>
    private Words? WhyNot(ActionContext action, bool server, bool syntax = false, bool xaml = false, bool markup = false, bool msbuild = false) =>
        action.File is null ? Refusals.NoFile
        : markup && XamlService.IsXaml(action.File.Path) ? action.ReadOnlyWhy
        : xaml && context.XamlOf(action.File) is { } markupFile && (markupFile.IsLoaded || !markupFile.Loaded.IsCompleted) ? null
        : msbuild && context.MSBuildOf(action.File) is not null ? null
        : syntax && action.File.Syntax is null ? Refusals.NotCSharp
        : syntax && action.ReadOnlyWhy is { } readOnly ? readOnly
        : !server || context.Current is not null ? null
        : context.CSharp is null ? context.WhyNoCSharp
        : GeneratedCode.IsCopy(action.File.Path) ? Refusals.Generated(action.File.Name)
        : Refusals.NotCSharp;

    /// <summary>Passenger's own fixes at an offset of a file as an agent is offered them: never one that opens a chooser for
    /// the person (<see cref="EditorFix.Opens"/>), which an agent's own tools do the work of.</summary>
    internal IReadOnlyList<EditorFix> OwnFixes(OpenDocument? file, int offset) => [.. actions.OwnFixes(file, offset).Where(f => f.Opens is null)];

    /// <summary>As <see cref="OwnFixes"/>, once each language's reading of the file is up to its text.</summary>
    internal async Task<IReadOnlyList<EditorFix>> OwnFixesAsync(OpenDocument? file, int offset) => [.. (await actions.OwnFixesAsync(file, offset)).Where(f => f.Opens is null)];

    /// <summary>The titles of Passenger's own fixes Show Fixes and Refactorings lists first at an offset of a file, in its order.</summary>
    public async Task<IReadOnlyList<string>> OwnFixTitlesAsync(OpenDocument file, int offset) => [.. (await actions.OwnFixesAsync(file, offset)).Select(f => f.Title.English)];

    /// <summary>A fix's changes to files made as one command, once the files not open it wrote have landed
    /// (<see cref="CodeActions.ApplyFileChangesAsync"/>): null once made, else why not.</summary>
    internal Task<Words?> ApplyFileChangesAsync(Words name, IReadOnlyList<XamlFileChange> changes) => actions.ApplyFileChangesAsync(name, changes);

    /// <summary>What a page's or a view's markup names of the folder's C# renamed (<see cref="CodeActions.RenameNamedAsync"/>).</summary>
    internal Task<RefactorOutcome?> RenameNamedAsync(INamesCode names, OpenDocument document, int offset, string name, bool renameFiles, Patience? patience) => actions.RenameNamedAsync(names, document, offset, name, renameFiles, patience);

    /// <summary>A code-behind's members moved into its component's <c>@code</c> (<see cref="CodeActions.MoveIntoCodeAsync"/>).</summary>
    internal Task<RefactorOutcome> MoveIntoCodeAsync(OpenDocument behind) => actions.MoveIntoCodeAsync(behind);

    /// <summary>A fix's changes to files made within a command its caller records (<see cref="CodeActions.ChangeFilesAsync"/>).</summary>
    internal Task<Words?> ChangeFilesAsync(Words name, IReadOnlyList<XamlFileChange> changes, CommandHistory.Recording recording) => actions.ChangeFilesAsync(name, changes, recording);

    /// <summary>A XAML project was read anew: a list made from it as it was is asked again (<see cref="XamlAssist.ProjectRead"/>).</summary>
    internal void XamlProjectRead(XamlProject project) => context.Languages.Xaml.ProjectRead(project);

    /// <summary>Settings' Reformat on save, for every file a language's own on-save formatting leaves.</summary>
    public bool ReformatsOnSave { get; set; }

    /// <summary>Settings' Optimize imports on save, for C# files.</summary>
    public bool OptimizesImportsOnSave { get; set; }

    /// <summary>Settings' C# formatter (<see cref="AssistContext.CSharpFormatter"/>).</summary>
    public Settings.CSharpFormatter CSharpFormatter
    {
        get => context.CSharpFormatter;
        set => context.CSharpFormatter = value;
    }

    /// <summary>dotnet format as the window runs it (<see cref="AssistContext.DotnetFormat"/>).</summary>
    public Func<IReadOnlyList<string>, bool, CancellationToken, Task<Words?>>? DotnetFormat
    {
        get => context.DotnetFormat;
        set => context.DotnetFormat = value;
    }

    /// <summary>What a save does first to a changed file, as Settings ask: <c>eslint --fix</c>, then Prettier, or a
    /// GDScript's Reformat on save, else a C# file's Optimize imports on save, then Reformat on save's Reformat Code, so
    /// one formatter at most lays it out. Each its own undoable edit. Why one left the file as it was, or null.</summary>
    public async Task<Words?> BeforeSave(OpenDocument document)
    {
        bool prettier = await context.Languages.Web.BeforeSave(document);
        bool script = await context.Languages.GDScript.BeforeSave(document);
        Words? imports = OptimizesImportsOnSave && document.Language == Passenger.Languages.Language.CSharp ? await actions.OptimizeImportsOnSaveAsync(document) : null;
        return ReformatsOnSave && !prettier && !script ? await actions.ReformatOnSaveAsync(document) ?? imports : imports;
    }

    /// <summary>A service's or an AppHost's Aspire fixes on an offset's line (<see cref="CSharpAssist.AspireFixes"/>).</summary>
    public IReadOnlyList<EditorFix> AspireFixes(OpenDocument file, int offset) => context.Languages.CSharp.AspireFixes(file, offset);

    /// <summary>A C# file's fixes that set a connection string in a compose file (<see cref="ComposeAssist.ComposeReadFixes"/>).</summary>
    public IReadOnlyList<EditorFix> ComposeReadFixes(OpenDocument file, int offset) => context.Languages.Compose.ComposeReadFixes(file, offset);

    /// <summary>A C# file's fixes that give a configuration key it reads (<see cref="CSharpAssist.ConfigurationFixes"/>).</summary>
    public IReadOnlyList<EditorFix> ConfigurationFixes(OpenDocument file, int offset) => context.Languages.CSharp.ConfigurationFixes(file, offset);

    /// <summary>A file's fixes that give a key a language lacks (<see cref="CSharpAssist.LocalizationFixes"/>).</summary>
    public IReadOnlyList<EditorFix> LocalizationFixes(OpenDocument file, int offset) => context.Languages.CSharp.LocalizationFixes(file, offset);

    /// <summary>The fixes of a C# file's uses breaking the folder's layer rules on an offset's line (<see cref="CSharpAssist.LayerFixes"/>).</summary>
    public IReadOnlyList<EditorFix> LayerFixes(OpenDocument file, int offset) => context.Languages.CSharp.LayerFixes(file, offset);

    /// <summary>The fixes letting each layer use another where those break the folder's layer rules at the ranges given, each
    /// pair once (<see cref="CSharpAssist.LetUseFixes"/>).</summary>
    public IReadOnlyList<EditorFix> LetUseFixes(Roslyn.Extension.LayerRules rules, IReadOnlyList<(TextRange Range, string From, string To)> broken) =>
        context.Languages.CSharp.LetUseFixes(rules, broken);

    /// <summary>A Godot project's C# file's or open scene's fixes of its checks' marks (<see cref="CSharpAssist.GodotFixes"/>).</summary>
    internal IReadOnlyList<EditorFix> GodotFixes(OpenDocument file, int offset, Godot.GodotSceneMarks marks) => context.Languages.CSharp.GodotFixes(file, offset, marks);

    /// <summary>The fixes of Godot's findings on an offset's line of a GDScript, from Passenger's own reading of it.</summary>

    /// <summary>A XAML colour's badge in the completion list: the colour itself, the content's own; null for no colour.</summary>
    internal static IBrush? Swatch(string? colour) =>
        KnownColours.Parse(colour) is { } known ? new SolidColorBrush(Color.FromArgb(known.A, known.R, known.G, known.B)) : null;

    private void CloseAll()
    {
        completion.Close();
        quickInfo.Hide();
        parameterInfo.Hide();
        popups.CloseModal();
        Action[] closing = [.. closeOwn.Values];
        closeOwn.Clear();
        foreach (Action close in closing)
        {
            close();
        }
    }
}

/// <summary>Find Usages' answer: what was searched for, where it is used, what the answer went without, and, for Show
/// Usages, the offset its popup opens at.</summary>
public sealed record UsagesFound(Words Title, IReadOnlyList<LspLocation> Usages, Words? Note, int? PopupAt)
{
    /// <summary>The symbol they were asked for; null where they are of none (an event's log sites, unused steps).</summary>
    public ToolWindows.ListedSymbol? Of { get; init; }

    /// <summary>Whether each place is another symbol's declaration (an implementation's, a base's) rather than a use of it.</summary>
    public bool Declares { get; init; }

    /// <summary>The declaration Go to Declaration was asked on: it goes straight to the only usage there is, and lists a
    /// generator's part of the declaration with them. Null for usages asked for as such.</summary>
    public UsagesFrom? From { get; init; }
}

/// <summary>A declaration Go to Declaration was asked on: its places, which are none of its usages, and what offers them.</summary>
public sealed record UsagesFrom(IReadOnlyList<LspLocation> Places, Action Offer);

/// <summary>What a running program's hover card says of what the pointer rests on: a debugger's value as its row of a stop's
/// values (<see cref="Values"/>), a live app's binding values as code, and what went wrong reading it (a binding that
/// failed), said first in the error colour.</summary>
public sealed record DebuggerHover(string Code, Words? Problem = null)
{
    /// <summary>A debugger's value as its row of a stop's values, written, marked changed and opening in the card as the
    /// Variables view's rows are.</summary>
    public Debugging.VariablesList? Values { get; init; }

    /// <summary>Why the name rested on has no value where a past stop is shown, said over the name's description.</summary>
    public Words? Unread { get; init; }

    /// <summary>Cancelled once the stop the value was read at is gone: the card goes with it.</summary>
    public CancellationToken Gone { get; init; }
}

