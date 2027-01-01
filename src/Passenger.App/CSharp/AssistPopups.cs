using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>A card over the editor, every one alike: hover information, a diagnostic's message, a signature, the
/// completion list's item. Code is drawn as the editor draws it (<see cref="ColouredCode"/>), a signature too long for the
/// card a parameter a line, prose in the interface's font, a problem in its severity's colour; as wide as what it holds,
/// up to the popups' Medium, a width words read well at. It takes the pointer, its words and code selectable and copied as
/// any words to read are (<see cref="SelectableWords"/>), taking the keys only once the person moves into it or Quick
/// Documentation gives them (<see cref="TakeKeys"/>). A paused program's value with members is its row of the stop's
/// values (<see cref="AddValues"/>), up to the popups' Wide. A hover of a C# symbol whose documentation says more offers
/// it whole (<see cref="OfferFullDocumentation"/>). A screen reader meets it as a tooltip called by what it is for
/// (Parameter Info).</summary>
internal class InfoCard : Border, IHoverCard, IGivesWayInHeight, IHeardPopup
{
    /// <summary>The most rows of a value the card shows before it scrolls.</summary>
    private const int MostRows = 16;

    /// <summary>The least of its parts the card shows as it gives way in height: a few lines of words.</summary>
    private const double LeastParts = ListRow.Height * 3;

    private readonly StackPanel parts = new() { Spacing = Gaps.Small };

    /// <summary>A server's hover whose symbol's documentation says more than it does, which the whole takes the place of
    /// (<see cref="OfferFullDocumentation"/>); null for none.</summary>
    private StackPanel? hoverContent;

    /// <summary>What scrolls the card's parts once it was held lower than they are tall; null until then.</summary>
    private ScrollViewer? lowered;
    private readonly MarkdownPage documentationPage;

    /// <summary>The card's own parts, which <see cref="Clear"/> empties.</summary>
    private protected StackPanel Parts => parts;

    /// <summary>Where the parts added go: the card's own, or a panel among them (<see cref="SignatureCard.Below"/>) until
    /// the card is cleared.</summary>
    private protected StackPanel Into { get; set; }

    /// <summary>The width a card of values has taken: it only grows while it shows them, so a row closed never narrows it
    /// under the pointer.</summary>
    private double fitted;

    public InfoCard(Words called, Action<Uri> browse)
    {
        Called = called;
        documentationPage = new MarkdownPage(link => Follow(link, browse)) { SymbolLinks = () => OpenDeclaration is not null, WrapsAtEverySpace = true };
        Classes.Add(StyleClasses.Popup);
        Padding = PopupFrame.CardInset;
        MaxWidth = PopupFrame.ForCode(PopupFrame.Medium);
        Child = parts;
        Into = parts;
    }

    /// <summary>The most the card is wide: a value's rows the widest of the popups, code a width it reads at in its size
    /// (<see cref="PopupFrame.ForCode"/>), its words held to theirs (<see cref="AddWords"/>).</summary>
    private double Widest => Values is null ? PopupFrame.ForCode(PopupFrame.Medium) : PopupFrame.Wide;

    public AutomationControlType Role => AutomationControlType.ToolTip;

    public Words Called { get; }

    public bool IsEmpty => parts.Children.Count == 0;

    /// <summary>How often its width, as last laid out, broke its code inside a part (<see cref="ColouredCode.LinesBroken"/>).</summary>
    public int CodeLinesBroken => parts.GetVisualDescendants().OfType<ColouredCode>().Where(code => code.IsEffectivelyVisible).Sum(code => code.LinesBroken);

    /// <summary>Plays a sound a preview offers; nothing without it.</summary>
    public Action<string>? Play { get; set; }

    /// <summary>Opens a signature part, or a symbol the documentation links, by its displayed name and the symbol key Roslyn
    /// gave it; the documentation's links to symbols are drawn as links only while it is set.</summary>
    public Action<string, string>? OpenDeclaration { get; set; }

    /// <summary>A link of the documentation followed: a symbol's to its declaration, any other through the window.</summary>
    private void Follow(Uri link, Action<Uri> browse)
    {
        if (Roslyn.Extension.SymbolLinks.Read(link.OriginalString) is { } symbol)
        {
            OpenDeclaration?.Invoke(symbol.Words, symbol.Key);
            return;
        }
        browse(link);
    }

    /// <summary>The largest a preview's picture is drawn, in logical units.</summary>
    private const double PictureSize = 128;

    /// <summary>The pictures its previews decoded, let go as it is cleared.</summary>
    private readonly List<Avalonia.Media.Imaging.Bitmap> pictures = [];

    /// <summary>The links to a problem's fixes (<see cref="OfferFixes"/>), while the card offers them.</summary>
    private WrapPanel? fixes;

    /// <summary>How many of the card's parts say a problem.</summary>
    private int problems;

    /// <summary>The height the links to a problem's fixes take, with the gap over them.</summary>
    public const double FixesHeight = ListRow.Height + Gaps.Wide;

    /// <summary>How much taller the card may yet grow as more of it comes (<see cref="PopupPlacement.Grow"/>), counted in as
    /// its side of its line is chosen.</summary>
    public double Coming { get; set; }

    /// <summary>Whether the card, with more put in it, can be held as low as it stands, what came scrolled to.</summary>
    public bool Holds => ((Control?)lowered ?? parts).DesiredSize.Height >= LeastParts;

    /// <summary>The rows of a value the card shows, null for a card of words alone.</summary>
    public Debugging.VariablesList? Values { get; private set; }

    /// <summary>What the card says, a line a part, a value's rows a line each, indented as they are.</summary>
    public string Text => Said(parts.Children);

    /// <summary>What parts say, a line a part, those a scrolled panel holds as its own.</summary>
    private string Said(Avalonia.Controls.Controls shown) => string.Join('\n', shown.Select(part => part switch
    {
        MarkdownText markdown => markdown.Shown.Replace('\u00A0', ' '),
        TextBlock words => words.Text,
        ColouredCode code => code.Code,
        ScrollViewer { Content: Panel scrolled } => Said(scrolled.Children),
        Border { Child: Panel { Children: [Border { Child: ColouredCode overload }, ..] } } => overload.Code,
        Panel panel when ReferenceEquals(panel, hoverContent) => Said(panel.Children),
        Panel panel when ReferenceEquals(panel, fixes) => string.Join(' ', panel.GetLogicalDescendants().OfType<Button>().Select(link => link.Content)),
        Panel row => string.Join(' ', row.Children.OfType<TextBlock>().Select(t => t.Text)),
        Debugging.VariablesList values => string.Join('\n', values.Tree.Rows.Select(r => $"{new string(' ', r.Depth * 2)}{Debugging.InlineValues.Whole(r.Name, r.TypeLabel + r.Shown)}")),
        _ => null,
    }).OfType<string>());

    /// <summary>Whether the card says a symbol's whole documentation (Quick Documentation's), until it is cleared.</summary>
    public bool Whole { get; set; }

    /// <summary>Whether the card holds a hover that may grow into its symbol's whole documentation.</summary>
    public bool HasHoverContent => hoverContent is not null;

    public void Clear()
    {
        Whole = false;
        hoverContent = null;
        fixes = null;
        shortened.Clear();
        fullNames = null;
        problems = 0;
        Coming = 0;
        stepped = null;
        parts.Children.Clear();
        Into = parts;
        foreach (Avalonia.Media.Imaging.Bitmap picture in pictures)
        {
            picture.Dispose();
        }
        pictures.Clear();
        Values = null;
        fitted = 0;
        MaxWidth = PopupFrame.ForCode(PopupFrame.Medium);
        lowered?.MaxHeight = double.PositiveInfinity;
    }

    /// <summary>Whether the person is using it: it has the keys, the menu of its words or of a value's rows is open, or a
    /// value is being typed in it.</summary>
    public bool InUse => IsKeyboardFocusWithin || Values?.IsInUse == true
        || parts.GetVisualDescendants().OfType<SelectableWords>().Any(words => words.ContextFlyout is { IsOpen: true } menu && menu.Target == words);

    /// <summary>The card given the keys, as Quick Documentation pressed again gives them: a value's rows at their row, else
    /// the card itself, which keeps them as its words do (<see cref="OnKeyDown"/>) until Escape takes it away; ringed but
    /// where the pointer brought them (<paramref name="how"/>).</summary>
    public void TakeKeys(NavigationMethod how = NavigationMethod.Directional)
    {
        if (Values is { } values)
        {
            values.FocusRow();
            return;
        }
        Focusable = true;
        Focus(how);
    }

    /// <summary>The link the keys stepped to, in the words drawing it; null until Tab is pressed in the card.</summary>
    private (SelectableWords Words, WordsLink Link)? stepped;

    /// <summary>A link the keys stepped to, by its words; a screen reader is told them.</summary>
    public event EventHandler<string>? LinkStepped;

    /// <summary>The words of the link the keys stepped to, while the card has them; null for none.</summary>
    public string? SteppedLink => stepped is ({ } words, var link) && IsKeyboardFocusWithin ? words.TextOf(link) : null;

    /// <summary>The keys in a card of words, however they came there (Quick Documentation's, a click in its words): the arrows
    /// and the Page keys, Home and End scroll it where it scrolls, Tab and Shift+Tab step through its links and actions
    /// round from either end, Enter follows the one stepped to; none of them leaves the card. A value's rows take their own.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Values is not null)
        {
            return;
        }
        ScrollViewer? scrolled = Scrolling;
        e.Handled = (e.Key, e.KeyModifiers) switch
        {
            (Key.Tab, KeyModifiers.None) => Step(1),
            (Key.Tab, KeyModifiers.Shift) => Step(-1),
            (Key.Enter, KeyModifiers.None) => FollowStepped(),
            (Key.Up, KeyModifiers.None) => Scrolled(() => scrolled?.LineUp()),
            (Key.Down, KeyModifiers.None) => Scrolled(() => scrolled?.LineDown()),
            (Key.PageUp, KeyModifiers.None) => Scrolled(() => scrolled?.PageUp()),
            (Key.PageDown, KeyModifiers.None) => Scrolled(() => scrolled?.PageDown()),
            (Key.Home, KeyModifiers.None) => Scrolled(() => scrolled?.ScrollToHome()),
            (Key.End, KeyModifiers.None) => Scrolled(() => scrolled?.ScrollToEnd()),
            (Key.Left or Key.Right, KeyModifiers.None) => true,
            _ => false,
        };

        static bool Scrolled(Action scroll)
        {
            scroll();
            return true;
        }
    }

    /// <summary>What scrolls the card's words where it was held lower than they are tall; null where they show whole.</summary>
    private protected virtual ScrollViewer? Scrolling => lowered;

    /// <summary>The keys stepped to the next of the card's links and actions in reading order (back for a negative step),
    /// round past either end, scrolled into sight; the first or last where none was stepped to. A link is marked in its
    /// words, an action (<see cref="PopupFrame.Action"/>) given the keys, which Enter presses.</summary>
    private bool Step(int by)
    {
        List<object> stops = [.. this.GetVisualDescendants().Where(v => v.IsEffectivelyVisible).SelectMany(v => v switch
        {
            SelectableWords words => words.WordLinks.OrderBy(l => l.Start).Select(l => (object)(words, l)),
            Button action when action.Classes.Contains(StyleClasses.Link) => [action],
            _ => [],
        })];
        if (stops.Count == 0)
        {
            return true;
        }
        object? now = stops.OfType<Button>().FirstOrDefault(action => action.IsFocused) ?? (object?)stepped;
        int at = now is null ? -1 : stops.IndexOf(now);
        object next = stops[at < 0 ? (by > 0 ? 0 : stops.Count - 1) : (at + by + stops.Count) % stops.Count];
        stepped?.Words.Stepped = null;
        stepped = null;
        if (next is Button chosen)
        {
            chosen.Focus(NavigationMethod.Tab);
            chosen.BringIntoView();
            return true;
        }
        if (now is Button)
        {
            // Off the action, so Enter follows the link rather than pressing it.
            TakeKeys();
        }
        (SelectableWords words, WordsLink link) = ((SelectableWords, WordsLink))next;
        stepped = (words, link);
        words.Stepped = link;
        words.BringIntoView(words.BoundsOf(link).Inflate(FocusRing.Reach));
        LinkStepped?.Invoke(this, words.TextOf(link));
        return true;
    }

    /// <summary>The link stepped to followed, as a click on it follows it.</summary>
    private bool FollowStepped()
    {
        if (stepped is ({ } words, var link))
        {
            words.Follow?.Invoke(link);
        }
        return true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsKeyboardFocusWithinProperty && change.NewValue is false)
        {
            // The keys gone, the card takes them again only when given them, and marks no link.
            Focusable = false;
            stepped?.Words.Stepped = null;
            stepped = null;
        }
    }

    /// <summary>Held to a room narrower than it would be, its words wrapping to it; as wide as it takes of itself, up to
    /// <see cref="Widest"/>, in a wider one.</summary>
    public void Within(double room) => MaxWidth = Math.Min(Widest, Math.Max(0, room));

    /// <summary>Held to a room lower than its parts are tall, they scroll in it from their top, down to
    /// <see cref="LeastParts"/>; as tall as they are in a taller one. A value's rows scroll by themselves
    /// (<see cref="AddValues"/>).</summary>
    public virtual void WithinHeight(double room)
    {
        if (!double.IsFinite(room) || Values is not null)
        {
            lowered?.MaxHeight = double.PositiveInfinity;
            return;
        }
        Measure(Size.Infinity);
        double around = DesiredSize.Height - ((Control?)lowered ?? parts).DesiredSize.Height;
        if (lowered is null)
        {
            lowered = PopupFrame.Scrolled();
            Child = lowered;
            lowered.Content = parts;
        }
        lowered.Offset = default;
        lowered.MaxHeight = Math.Max(LeastParts, Math.Floor(room - around));
    }

    /// <summary>A value's rows, which open in the card: it takes the pointer and the keys, a width of the popups'
    /// (<see cref="PopupFrame.Fitting"/>), growing as rows open, and scrolls past <see cref="MostRows"/> rows or the room it is given,
    /// at least four rows but in an editor whose rows hold fewer (<paramref name="whole"/>, its height), as many as they hold.</summary>
    public void AddValues(Debugging.VariablesList values, double room, double whole)
    {
        Values = values;
        double rows = Math.Max(ListRow.Height * 4, Math.Min(ListRow.Height * MostRows, room - Padding.Top - Padding.Bottom));
        double holds = whole - Padding.Top - Padding.Bottom - BorderThickness.Top - BorderThickness.Bottom - values.Padding.Top - values.Padding.Bottom;
        values.MaxHeight = Math.Max(ListRow.Height, Math.Min(rows, holds)) + values.Padding.Top + values.Padding.Bottom;
        Into.Children.Add(values);
        values.Tree.Rows.CollectionChanged += (_, _) =>
        {
            if (Values == values)
            {
                InvalidateMeasure();
            }
        };
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Values is null)
        {
            return base.MeasureOverride(availableSize);
        }
        // The narrowest of the popups' widths holding every row as laid out, else the widest; in a narrower room, the room.
        double natural = base.MeasureOverride(new Size(double.PositiveInfinity, availableSize.Height)).Width;
        double wanted = PopupFrame.Fitting(natural);
        fitted = Math.Max(fitted, Math.Min(wanted, availableSize.Width));
        double width = Math.Min(fitted, availableSize.Width);
        return new Size(width, base.MeasureOverride(new Size(width, availableSize.Height)).Height);
    }

    /// <summary>Code in a language, coloured as its highlighter colours it (<see cref="ColouredCode"/>); plain for none. A
    /// signature too long for the card is laid out a parameter a line.</summary>
    public void AddCode(string code, Languages.Language? language = null) => Into.Children.Add(Signed(ColouredCode.Of(code, language)));

    /// <summary>Code a language server shows of a file in <paramref name="language"/>: in the colours of the parts it gives
    /// where they spell it (C#'s, through Passenger's extension), else as the language's highlighter colours it, but plain
    /// for C# and Razor, whose server shows display text rather than code to parse.</summary>
    public void AddServed(string code, IReadOnlyList<Roslyn.Extension.CodePart>? given, Languages.Language? language)
    {
        Dictionary<int, string>? declarations = OpenDeclaration is not null && given?.Any(part => part.Declaration is not null) == true ? [] : null;
        if (given is not null && Languages.CSharp.ServerCode.Of(given, declarations) is var (shown, spans) && Languages.CSharp.ServerCode.SameCode(shown, code))
        {
            Into.Children.Add(Signed(ColouredCode.Of(shown, spans, language, declarations, OpenDeclaration)));
            return;
        }
        AddCode(code, language == Languages.Language.CSharp || language == Languages.Language.Razor ? null : language);
    }

    /// <summary>One of a call's overloads, among the rest: its code as <see cref="AddServed"/> shows it, the parameter the
    /// caret's argument fills strong (<see cref="ColouredCode.Marked"/>), set back where the call's arguments no longer fit
    /// it; with <paramref name="chosen"/>, a row of a list stepped through, marked as a chosen row is where it is the one.</summary>
    public void AddOverload(string code, IReadOnlyList<Roslyn.Extension.CodePart>? given, Languages.Language? language, bool fits, int parameter,
        bool? chosen = null)
    {
        AddServed(code, given, language);
        ColouredCode shown = (ColouredCode)Into.Children[^1];
        if (parameter >= 0 && Languages.SignatureLines.Parameters(shown.Code) is { } places && parameter < places.Count)
        {
            shown.Marked = places[parameter];
        }
        if (!fits)
        {
            shown.Classes.Add(StyleClasses.Unfit);
        }
        if (chosen is { } isChosen)
        {
            // A list stepped through: each a row, the one chosen marked as a chosen row is.
            Into.Children.RemoveAt(Into.Children.Count - 1);
            Border row = new();
            row.Classes.Add(StyleClasses.Overload);
            ChosenMark.Hold(row, new Border { Classes = { StyleClasses.CodeGround }, Child = shown });
            row.Classes.Set(StyleClasses.Chosen, isChosen);
            Into.Children.Add(row);
        }
    }

    /// <summary>The most overloads a card lists at once, so what follows them shows in the editor's room: Parameter Info's
    /// round the one chosen, a completion item's first.</summary>
    public const int MostOverloads = 8;

    /// <summary>A completion item's first <see cref="MostOverloads"/> overloads, each as <see cref="AddOverload"/> shows it,
    /// set back where the arguments of a call its name already makes no longer fit it, and how many more there are.</summary>
    public void AddOverloads(IReadOnlyList<IReadOnlyList<Roslyn.Extension.CodePart>> overloads, IReadOnlyList<bool>? fits, Languages.Language? language)
    {
        int listed = Math.Min(overloads.Count, MostOverloads);
        for (int i = 0; i < listed; i++)
        {
            AddOverload(Languages.CSharp.ServerCode.Of(overloads[i]).Text, overloads[i], language, fits is null || i >= fits.Count || fits[i], -1);
        }
        if (overloads.Count > listed)
        {
            AddText(AssistWords.MoreOverloads(overloads.Count - listed));
        }
    }

    /// <summary>A card's code, a signature among it laid out a parameter a line where the card is too narrow for its line.</summary>
    private static ColouredCode Signed(ColouredCode code)
    {
        code.Signature = true;
        return AtCodeSize(code);
    }

    /// <summary>A card's code at the code's size in force, as the editor shows it (Shell.axaml's <c>atCodeSize</c>).</summary>
    private static ColouredCode AtCodeSize(ColouredCode code)
    {
        code.Classes.Add(StyleClasses.AtCodeSize);
        return code;
    }

    /// <summary>A part of words, as wide as words read well beside code of any size.</summary>
    private void AddWords(Control words)
    {
        words.MaxWidth = PopupFrame.CardWords;
        words.HorizontalAlignment = HorizontalAlignment.Left;
        Into.Children.Add(words);
    }

    /// <summary>Words at the caption's step, muted, or in a problem's colour where they say one (an error's, a warning's).</summary>
    public void AddText(string text, MarkerKind? problem = null) => AddText(Words.Verbatim(text), problem);

    /// <inheritdoc cref="AddText(string, MarkerKind?)"/>
    public void AddText(Words text, MarkerKind? problem = null)
    {
        problems += problem is null ? 0 : 1;
        AddWords(new SelectableWords
        {
            [ShownWords.TextProperty] = text,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StyleClasses.Caption, problem switch { MarkerKind.Error => StyleClasses.Error, MarkerKind.Warning => StyleClasses.Warning, _ => StyleClasses.Muted } },
        });
    }

    /// <summary>What a mark on the code says, in its kind's colour. One shown short (<see cref="Marker.IsShort"/>) is copied whole, and a
    /// link under the card's last problem writes each whole in place.</summary>
    public void AddProblem(Marker marker)
    {
        AddText(marker.Told, marker.Kind);
        if (!marker.IsShort || Into.Children[^1] is not SelectableWords words)
        {
            return;
        }
        words.AddHandler(SelectableTextBlock.CopyingToClipboardEvent, (_, copying) =>
        {
            if (words.SelectedText == words.Text)
            {
                copying.Handled = true;
                IdeErrors.Observe(ClipboardText.CopyAsync(words, marker.Message));
            }
        });
        shortened.Add((words, marker.Message));
        if (fullNames is { } link)
        {
            Into.Children.Remove(link);
        }
        else
        {
            fullNames = PopupFrame.Action(AssistWords.ShowFullNames, ShowFullNames);
            problems++;
        }
        Into.Children.Add(fullNames);
    }

    /// <summary>The problems shown short, each with what its checker wrote, and the link that writes them so.</summary>
    private readonly List<(SelectableWords Words, string Whole)> shortened = [];
    private Button? fullNames;

    /// <summary>Places the card again where it was placed, once it grew by itself.</summary>
    public Action? Grown { get; set; }

    private void ShowFullNames()
    {
        bool held = fullNames?.IsKeyboardFocusWithin == true;
        if (fullNames is { Parent: Panel panel } link)
        {
            panel.Children.Remove(link);
            problems--;
        }
        fullNames = null;
        foreach ((SelectableWords words, string whole) in shortened)
        {
            ShownWords.Set(words, TextBlock.TextProperty, Words.Verbatim(whole));
        }
        shortened.Clear();
        if (held)
        {
            TakeKeys();
        }
        Grown?.Invoke();
    }

    void IHoverCard.AddText(Words text) => AddText(text);

    void IHoverCard.AddCode(Words code, Languages.Language? language) => AddCode(code.Shown, language);

    public void AddChart(Control chart) => AddWords(chart);

    /// <summary>A file's preview: a picture drawn small (decoded off the window's thread), a sound with a button that plays
    /// it, a scene's top nodes in the code's font, each over its words.</summary>
    public void AddPreview(FilePreview preview)
    {
        switch (preview.Kind)
        {
            case PreviewKind.Picture:
                Image picture = new() { MaxWidth = PictureSize, MaxHeight = PictureSize, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
                Into.Children.Add(picture);
                IdeErrors.Observe(ShowPictureAsync(picture, preview.File));
                AddText(preview.Named);
                break;
            case PreviewKind.Sound:
                Button play = ToolButtons.Of(IconKeys.Run, AssistWords.Play, () => Play?.Invoke(preview.File));
                Into.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = Gaps.Small,
                    Children = { play, new TextBlock { Classes = { StyleClasses.Caption, StyleClasses.Muted }, Text = preview.Named, VerticalAlignment = VerticalAlignment.Center } },
                });
                break;
            default:
                AddText(preview.Named);
                if (preview.Nodes.Count > 0)
                {
                    AddCode(string.Join('\n', preview.Nodes.Select((n, i) => i == 0 ? n.Shown : $"  {n.Shown}"))
                        + (preview.More > 0 ? $"\n  {Godot.GodotWording.AndMoreNodes(preview.More).Shown}" : string.Empty));
                }
                break;
        }
    }

    /// <summary>A picture into its place once decoded, at most the pixels its largest size takes on this screen.</summary>
    private async Task ShowPictureAsync(Image picture, string file)
    {
        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 2;
        if (await Godot.GodotResources.PreviewAsync(file, (int)Math.Ceiling(PictureSize * Math.Max(scale, 1))) is not { } made)
        {
            return;
        }
        if (picture.Parent is null)
        {
            // Cleared while it decoded: another card's words stand there now.
            made.Dispose();
            return;
        }
        pictures.Add(made);
        picture.Source = made;
    }

    /// <summary>A language server's hover, read by its kind (<see cref="AddDocumentation"/>), what trimming
    /// and native AOT require under headings as its own (<see cref="HoverWords.Markdown"/>); then a symbol's whole
    /// documentation where it came, each part under its heading (<see cref="HoverWords.PartsOf"/>), an example's code drawn
    /// as code.</summary>
    public void AddHover(Lsp.Hover hover, bool csharp = false)
    {
        StackPanel target = Into;
        if (hover.CanExpandDocumentation)
        {
            hoverContent = new StackPanel { Spacing = Gaps.Small };
            target.Children.Add(hoverContent);
            target = hoverContent;
        }
        RenderHover(hover, csharp, target);
    }

    /// <summary>A link under the hover that grows it in place into its symbol's whole documentation, as Quick Documentation
    /// shows it, once <paramref name="read"/> brings it (then <paramref name="expanded"/>); keys the link had stay in the card.</summary>
    public void OfferFullDocumentation(Func<Task<Lsp.Hover?>> read, Action expanded)
    {
        if (hoverContent is not { } panel)
        {
            return;
        }
        bool loading = false;
        NavigationMethod came = NavigationMethod.Pointer;
        Button link = PopupFrame.Action(AssistWords.ShowFullDocumentation, () => IdeErrors.Observe(ExpandAsync()));
        link.GotFocus += (_, e) => came = e.NavigationMethod;
        panel.Children.Add(link);

        async Task ExpandAsync()
        {
            if (loading)
            {
                return;
            }
            using IDisposable work = BackgroundWork.Scope();
            loading = true;
            try
            {
                if (await read() is { Documentation: not null } full && IsVisible && hoverContent == panel)
                {
                    if (panel.IsKeyboardFocusWithin)
                    {
                        TakeKeys(came);
                    }
                    panel.Children.Clear();
                    RenderHover(full, csharp: true, panel);
                    Whole = true;
                    expanded();
                }
            }
            finally
            {
                loading = false;
            }
        }
    }

    /// <summary>A problem's fixes as links, at the card's foot or its head: the first by its own title, cut short where the
    /// card is too narrow for it (<paramref name="make"/>), beside the gutter's light bulb, then the whole list by its action's, with its keys
    /// (<paramref name="list"/>); set apart from what the card says beside the problem.</summary>
    public void OfferFixes(Words first, Action make, Action list, bool atHead)
    {
        Button all = PopupFrame.Action(ActionTitles.QuickFix, list);
        ActionTips.SetWords(all, AppActions.QuickFix, static keys => ActionTips.Named(ActionTitles.QuickFix, keys));
        ShrinkingRow made = new()
        {
            Spacing = Gaps.Tight,
            Children = { new RowIcon { DataKey = IconKeys.Fix, ForegroundKey = TokenKeys.Editor_Tracepoint, VerticalAlignment = VerticalAlignment.Center }, PopupFrame.Action(first, make) },
        };
        bool described = parts.Children.Count > problems;
        fixes = new WrapPanel
        {
            ItemSpacing = Gaps.Wide,
            LineSpacing = Gaps.Tight,
            Margin = new Thickness(0, !atHead && described ? Gaps.Wide - Gaps.Small : 0, 0, 0),
            Children = { made, all },
        };
        parts.Children.Insert(atHead ? 0 : parts.Children.Count, fixes);
        Coming = 0;
    }

    /// <summary>A hover into <paramref name="target"/>, as <see cref="AddHover"/> reads it.</summary>
    private void RenderHover(Lsp.Hover hover, bool csharp, StackPanel target)
    {
        StackPanel previous = Into;
        Into = target;
        AddDocumentation(HoverWords.Markdown(hover, heading => heading.Shown), HoverMarkdown.IsPlain(hover.Contents), csharp, hover.Code);
        foreach ((Words heading, IReadOnlyList<string> said) in HoverWords.PartsOf(hover))
        {
            AddHeading(heading);
            foreach (string markdown in said)
            {
                AddMarkdown(markdown, rich: true);
            }
        }
        Into = previous;
    }

    /// <summary>The interceptor a source generator writes in a call's place, under its heading: its name as code, each part
    /// leading to its declaration.</summary>
    public void AddInterceptor(Roslyn.Extension.Interceptor interceptor)
    {
        AddHeading(AssistWords.InterceptedBy);
        AddServed(string.Concat(interceptor.Parts.Select(p => p.Text)), interceptor.Parts, Languages.Language.CSharp);
    }

    /// <summary>A heading over a part of the card, as Quick Documentation heads each part of a symbol's documentation.</summary>
    private void AddHeading(Words heading)
    {
        SelectableWords headed = new() { TextWrapping = TextWrapping.Wrap, Classes = { StyleClasses.Caption, StyleClasses.Strong, StyleClasses.Muted } };
        ShownWords.Set(headed, TextBlock.TextProperty, heading);
        AddWords(headed);
    }

    /// <summary>What a language server documents, a hover's, a completion item's, a signature's or an inlay hint's alike,
    /// read by its kind (<see cref="HoverMarkdown.IsPlain"/>): plain text as written, Markdown as <see cref="AddMarkdown"/>
    /// shows it, C#'s with its inline styles and links (<paramref name="csharp"/>).</summary>
    /// <param name="overloadsShown">Whether the card lists the overloads above it (<see cref="AddOverloads"/>), which take
    /// the place of its signature and of what it says of how many more there are.</param>
    public void AddDocumentation(string text, bool plain, bool csharp, IReadOnlyList<IReadOnlyList<Roslyn.Extension.CodePart>>? code = null, bool overloadsShown = false)
    {
        if (plain)
        {
            AddBlocks(HoverMarkdown.ByKind(text, plain: true, words: true), code, overloadsShown);
            return;
        }
        AddMarkdown(text, code, overloadsShown, rich: csharp);
    }

    /// <summary>A server's Markdown: its fenced code as code (<see cref="AddServed"/>, by the parts given for it, else as the
    /// language its fence names), the prose between as its words (<see cref="HoverMarkdown"/>).</summary>
    /// <param name="rich">Whether this is C# documentation, with its inline styles and links.</param>
    private void AddMarkdown(string markdown, IReadOnlyList<IReadOnlyList<Roslyn.Extension.CodePart>>? code = null, bool overloadsShown = false, bool rich = false) =>
        AddBlocks(rich ? HoverMarkdown.Blocks(markdown) : HoverMarkdown.ByKind(markdown, plain: false, words: true), code, overloadsShown, rich);

    /// <summary>What a description says after its signature of how many more overloads there are, after the space it may
    /// begin with.</summary>
    private static readonly System.Text.RegularExpressions.Regex MoreOverloads =
        new(@"^(?:\s|&nbsp;)*\\?\(\\?\+(?:\s|&nbsp;)*\d+(?:\s|&nbsp;)+(?:generic(?:\s|&nbsp;)+)?overloads?\\?\)(?:\s|&nbsp;)*",
            System.Text.RegularExpressions.RegexOptions.NonBacktracking | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private void AddBlocks(IEnumerable<(IReadOnlyList<string> Lines, bool Code, string Info)> blocks, IReadOnlyList<IReadOnlyList<Roslyn.Extension.CodePart>>? given,
        bool overloadsShown = false, bool rich = false)
    {
        List<IReadOnlyList<Roslyn.Extension.CodePart>> unused = [.. given ?? []];
        bool signature = overloadsShown;
        foreach ((IReadOnlyList<string> lines, bool code, string info) in blocks)
        {
            string text = string.Join('\n', rich && !code ? lines.Select(l => l.TrimEnd()) : lines).Trim('\n', ' ');
            if (overloadsShown)
            {
                text = MoreOverloads.Replace(text, string.Empty);
            }
            if (text.Length == 0)
            {
                continue;
            }
            if (code && signature)
            {
                // The signature the overloads listed include.
                signature = false;
                continue;
            }
            if (code)
            {
                int at = unused.FindIndex(p => Languages.CSharp.ServerCode.SameCode(Languages.CSharp.ServerCode.Of(p).Text, text));
                if (at < 0 && rich && info == "text")
                {
                    Into.Children.Add(AtCodeSize(ColouredCode.Of(text, IsCSharpExample(text) ? Languages.Language.CSharp : null)));
                    continue;
                }
                AddServed(text, at < 0 ? null : unused[at], ColouredCode.LanguageOf(info));
                if (at >= 0)
                {
                    unused.RemoveAt(at);
                }
            }
            else if (rich)
            {
                MarkdownText words = MarkdownText.Of(Markdown.Inlines(HoverMarkdown.Dataless(text)), documentationPage, StyleClasses.Caption);
                if (words.Shown.Length > 0)
                {
                    words.Classes.Add(StyleClasses.Muted);
                    AddWords(words);
                }
            }
            else
            {
                AddText(text);
            }
        }
    }

    /// <summary>Whether a documentation comment's code example, which comes fenced as text, reads as C#: parsed without an
    /// error and declaring something (a using, a namespace, a type, a variable of a type or of <c>var</c>), as a log's
    /// line or a lone call of words does not.</summary>
    private static bool IsCSharpExample(string code)
    {
        SyntaxNode root = Languages.CSharp.CSharpParsing.Parse(code).GetRoot();
        return !root.ContainsDiagnostics && root.DescendantNodes().Any(node => node is PredefinedTypeSyntax or UsingDirectiveSyntax
            or BaseNamespaceDeclarationSyntax or BaseTypeDeclarationSyntax or VariableDeclarationSyntax { Type.IsVar: true });
    }
}

/// <summary>Parameter Info's card: a card as every other (<see cref="InfoCard"/>), whose signature stays whole while what
/// lies under it (<see cref="Below"/>) gives way in height, scrolled, where the room under and over the line is short, so
/// the card never stands over the line typed (<see cref="PopupPlacement"/>); a call's overloads, listed a row each
/// (<see cref="Overloads"/>), giving way after it, scrolled with the one chosen kept in sight; beside the completion list,
/// down to the signature chosen alone (<see cref="WithinHeightToHead"/>).</summary>
internal sealed class SignatureCard(Words called, Action<Uri> browse) : InfoCard(called, browse), IGivesWayToItsHead
{
    /// <summary>The least of what lies under the signature the card shows as it gives way: a few lines of words.</summary>
    private const double LeastBelow = ListRow.Height * 2;

    private readonly ScrollViewer scroller = PopupFrame.Scrolled();

    /// <summary>What scrolls a call's overloads where the card gives way.</summary>
    private readonly ScrollViewer rows = PopupFrame.Scrolled();

    /// <summary>Whether the overload chosen is to be brought into sight as the card is next laid out.</summary>
    private bool sighting;

    /// <summary>Where the overload chosen stood among the rows, and how tall it was, as it was last brought into sight; null
    /// while the overloads are not held to a height.</summary>
    private (double Top, double Height)? sighted;

    /// <summary>The parts added from here on are a call's overloads, a row each, until <see cref="AfterOverloads"/>.</summary>
    public void Overloads()
    {
        if (rows.Parent is not null)
        {
            return;
        }
        // The rows abut, as a list's do: each one's inset is the room between their code.
        StackPanel listed = new();
        listed.SizeChanged += (_, _) => SightAgain();
        rows.Content = listed;
        rows.Offset = default;
        sighted = null;
        Parts.Children.Add(rows);
        Into = listed;
    }

    /// <summary>The parts added from here on follow the overloads, never scrolled with them (how many there are).</summary>
    public void AfterOverloads() => Into = Parts;

    /// <summary>The parts added from here on lie under the signature, scrolled where the card gives way, from their top.</summary>
    public void Below()
    {
        if (scroller.Parent is not null)
        {
            return;
        }
        StackPanel below = new() { Spacing = Gaps.Small };
        scroller.Content = below;
        scroller.Offset = default;
        Parts.Children.Add(scroller);
        Into = below;
    }

    private protected override ScrollViewer? Scrolling => scroller.Parent is null ? null : scroller;

    /// <summary>The parts under the signature left out as the card gave way to it (<see cref="WithinHeightToHead"/>).</summary>
    private readonly List<Control> leftOut = [];

    /// <summary>Held to a room lower than it would be, what lies under the signature scrolled, down to
    /// <see cref="LeastBelow"/>, then a call's overloads, down to the one chosen, kept in sight; as tall as it is of itself
    /// in a taller one.</summary>
    public override void WithinHeight(double room)
    {
        foreach (Control part in leftOut)
        {
            part.IsVisible = true;
        }
        leftOut.Clear();
        Hold(room);
    }

    /// <summary>Held to a room lower than <see cref="WithinHeight"/> holds it in: what lies under the signature, then how many
    /// overloads there are, left out from the last as far as it takes, down to the signature chosen alone.</summary>
    public void WithinHeightToHead(double room)
    {
        WithinHeight(room);
        Control? head = rows.Parent is not null ? rows : Parts.Children.FirstOrDefault();
        for (int i = Parts.Children.Count - 1; i >= 0 && Parts.Children[i] != head && double.IsFinite(room); i--)
        {
            Measure(Size.Infinity);
            if (DesiredSize.Height <= room)
            {
                return;
            }
            Control part = Parts.Children[i];
            part.IsVisible = false;
            leftOut.Add(part);
            Hold(room);
        }
    }

    /// <summary>What lies under the signature, then a call's overloads, held to a room as <see cref="WithinHeight"/> says.</summary>
    private void Hold(double room)
    {
        scroller.MaxHeight = double.PositiveInfinity;
        rows.MaxHeight = double.PositiveInfinity;
        sighting = false;
        sighted = null;
        if (!double.IsFinite(room))
        {
            return;
        }
        Measure(Size.Infinity);
        double over = DesiredSize.Height - room;
        if (over > 0 && scroller.Parent is not null && Math.Max(LeastBelow, Math.Floor(scroller.DesiredSize.Height - over)) is var below && below < scroller.DesiredSize.Height)
        {
            over -= scroller.DesiredSize.Height - below;
            scroller.MaxHeight = below;
        }
        if (over > 0 && rows.Parent is not null && Chosen is { } chosen)
        {
            rows.MaxHeight = Math.Max(chosen.DesiredSize.Height, Math.Floor(rows.DesiredSize.Height - over));
            sighting = true;
        }
    }

    /// <summary>The row of the overload chosen; null with none listed.</summary>
    private Control? Chosen => (rows.Content as Panel)?.Children.FirstOrDefault(row => row.Classes.Contains(StyleClasses.Chosen));

    /// <summary>Laid out, the overload chosen brought into the middle of the overloads in sight, as far as they go.</summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        Size arranged = base.ArrangeOverride(finalSize);
        if (sighting && Chosen is { } chosen && chosen.TranslatePoint(default, (Visual)rows.Content!) is { } at)
        {
            sighting = false;
            double most = Math.Max(0, rows.Extent.Height - rows.Viewport.Height);
            rows.Offset = new Vector(0, Math.Clamp(at.Y - ((rows.Viewport.Height - chosen.Bounds.Height) / 2), 0, most));
            sighted = (at.Y, chosen.Bounds.Height);
        }
        return arranged;
    }

    /// <summary>The overload chosen brought into sight again as the card is next laid out, where the rows moved it or changed
    /// its height since it was: held, they wrap again once their scroll bar shows and takes its width. The person's own
    /// scroll moves neither, so it stands.</summary>
    private void SightAgain()
    {
        if (sighted is { } was && Chosen is { } chosen && chosen.TranslatePoint(default, (Visual)rows.Content!) is { } at
            && (Math.Abs(at.Y - was.Top) > 0.5 || Math.Abs(chosen.Bounds.Height - was.Height) > 0.5))
        {
            sighting = true;
            InvalidateArrange();
        }
    }
}

/// <summary>One completion row: the badge for its kind (a coloured letter, its colour the theme's resource of that key,
/// found as it is shown), its label and the detail the server gives (<paramref name="Served"/>: a type, a namespace) or the
/// item's own words. Made where the list is filtered, off the UI thread.</summary>
internal sealed record CompletionRow(Lsp.CompletionItem Item, string Letter, string BadgeKey, string Served)
{
    /// <summary>The detail as it reads now, an own item's words in the language in force.</summary>
    public string Detail => Item.Said?.Shown ?? Served;

    public string Label => Item.Label + (Item.LabelDetails?.Detail ?? string.Empty);
}

/// <summary>A place in the completion list, kept for good: the row it shows now, which its control follows while shown
/// (<see cref="CompletionRowView"/>); none where the list has fewer rows than places, the place then hidden.</summary>
internal sealed class CompletionSlot : System.ComponentModel.INotifyPropertyChanged
{
    private static readonly System.ComponentModel.PropertyChangedEventArgs RowChanged = new(nameof(Row));

    private CompletionRow? row;

    public CompletionRow? Row
    {
        get => row;
        set
        {
            if (!ReferenceEquals(row, value))
            {
                row = value;
                PropertyChanged?.Invoke(this, RowChanged);
            }
        }
    }

    /// <summary>The slot shows another row.</summary>
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>The completion list: rows under the caret, the selected one highlighted, ten at a time, scrolled by its own
/// bar and the wheel. Its ten places (<see cref="CompletionSlot"/>) are made once, each with its container and controls,
/// and handed the rows they show now: a key that narrows the list, a move past its edge and a scroll change the words in
/// the places' controls, and a list of fewer rows hides the places it leaves, so a key lays out only the rows it changed,
/// and no container is ever let go of, to be attached and styled again. Where neither the room under its line nor over
/// it has ten rows, it shows as many as the larger has (<see cref="WithinHeight"/>).</summary>
internal sealed class CompletionPopup : Border, IHeardPopup, IGivesWayInHeight
{
    /// <summary>How many places the list has, the most rows it shows at once.</summary>
    private const int Places = 10;

    /// <summary>The fewest rows the list shows as it gives way in height.</summary>
    private const int Least = 3;

    private readonly CompletionSlot[] slots = [.. Enumerable.Range(0, Places).Select(_ => new CompletionSlot())];
    private readonly ScrollBar bar;

    /// <summary>The list and its bar, cut after the rows shown where the list is held lower than its places.</summary>
    private readonly Panel held;

    /// <summary>How many rows the list shows at once: every place, or those the room it is held to has.</summary>
    private int shown = Places;

    /// <summary>The row first shown as the list was last let be as tall as it is of itself, to stand there held again.</summary>
    private int stood;

    private IReadOnlyList<CompletionRow> rows = [];

    /// <summary>The row shown in the first place.</summary>
    private int top;

    /// <summary>The row chosen, shown or scrolled away; -1 with none.</summary>
    private int chosen = -1;

    /// <summary>Whether the person has moved the choice or scrolled the list since the name shown was typed.</summary>
    private bool moved;

    /// <summary>Whether the list is handing its places their rows, its selection then its own rather than the person's.</summary>
    private bool placing;

    /// <summary>What the wheel has turned short of a whole row.</summary>
    private double turned;

    /// <summary>The item the selection was last said to be on, so a filter or an answer that leaves it there says nothing.</summary>
    private Lsp.CompletionItem? told;

    /// <summary>Whether the list is being laid out ahead (<see cref="LayOutAhead"/>), its choice no one's to hear of.</summary>
    private bool ahead;

    public CompletionPopup()
    {
        Classes.Add(StyleClasses.Popup);
        MinWidth = PopupFrame.Narrow;
        MaxWidth = PopupFrame.ForCode(PopupFrame.Wide);
        Padding = ListRow.PopupList;
        // Its places stand in a plain panel, which lets go of none it hides; its own scrolling never moves them.
        List = new ListBox
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = slots,
            ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel()),
            AutoScrollToSelectedItem = false,
            [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Disabled,
        };
        // The popup is the list a screen reader meets, its rows straight under it.
        AutomationProperties.SetAccessibilityView(List, AccessibilityView.Raw);
        ReusedRows.Use(List, () => new CompletionRowView(this));
        List.ContainerPrepared += (_, e) => e.Container.IsVisible = slots[e.Index].Row is not null;
        List.SelectionChanged += (_, _) =>
        {
            if (!placing && List.SelectedIndex >= 0)
            {
                // The person's click on a row.
                moved = true;
                chosen = top + List.SelectedIndex;
                FollowSelected();
            }
        };
        bar = new ScrollBar
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Right,
            Minimum = 0,
            SmallChange = 1,
            LargeChange = Places,
            ViewportSize = Places,
            IsVisible = false,
        };
        bar.ValueChanged += (_, e) =>
        {
            if (!placing)
            {
                moved = true;
                ScrollTo((int)Math.Round(e.NewValue), fromBar: true);
            }
        };
        // Heard on its way in, before the list's own view, which a fraction of a pixel's rounding lets take it.
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        Filters.Margin = new Thickness(Gaps.Normal, Gaps.Hair, Gaps.Normal, 0);
        DockPanel.SetDock(Filters, Dock.Bottom);
        held = new Panel { ClipToBounds = true, Children = { List, bar } };
        Child = new DockPanel { Children = { Filters, held } };
    }

    public ListBox List { get; }

    /// <summary>The filters by the kind of member under the rows, shown for a list of members of more than one kind.</summary>
    public CompletionFilters Filters { get; } = new();

    public AutomationControlType Role => AutomationControlType.List;

    public Words Called => AssistWords.Completion;

    /// <summary>Held to a room narrower than it would be, even than its least width, its names and details ending in an
    /// ellipsis rather than past the editor's edge; as wide as its rows make it, from the popups' Narrow to their Wide, grown
    /// as its names are (<see cref="PopupFrame.ForCode"/>), in a wider one: it hugs its rows rather than taking a width of the scale, measured once
    /// as a key changes them. Its least gives way in a room too narrow for it and a card beside it, so the list against
    /// either edge of the editor leaves its item's card room on the other side (<see cref="PopupPlacement.BesideRoom"/>).</summary>
    public void Within(double room)
    {
        MinWidth = Math.Clamp(room - PopupPlacement.BesideRoom, 0, PopupFrame.Narrow);
        MaxWidth = Math.Min(PopupFrame.ForCode(PopupFrame.Wide), Math.Max(0, room));
    }

    /// <summary>How many rows the list shows at once, as it is held.</summary>
    public int RowsShown => shown;

    /// <summary>How tall a row is as laid out, its name at the code's size in force; a list's row's least before any is.</summary>
    private double RowHeight => List.ContainerFromIndex(0) is { Bounds.Height: > 0 } row ? row.Bounds.Height : ListRow.Height;

    /// <summary>Held to a room lower than its rows and what lies round them, it shows the rows that room has, down to
    /// <see cref="Least"/>, the one chosen among them; every place in a taller one.</summary>
    public void WithinHeight(double room)
    {
        int fits = Places;
        int filled = Math.Min(Places, rows.Count - top);
        if (double.IsFinite(room) && filled > 0 && held.DesiredSize.Height > 0)
        {
            double row = held.DesiredSize.Height / filled;
            fits = Math.Clamp((int)Math.Floor((room - (DesiredSize.Height - held.DesiredSize.Height)) / row), Least, Places);
            held.MaxHeight = fits < Places ? fits * row : double.PositiveInfinity;
        }
        else
        {
            held.MaxHeight = double.PositiveInfinity;
        }
        if (fits == Places)
        {
            stood = top;
        }
        if (fits == shown)
        {
            return;
        }
        shown = fits;
        // Held again as it stood, unless the row chosen is no longer among the rows there.
        if (fits < Places && chosen >= stood && chosen < stood + fits)
        {
            top = stood;
        }
        Place();
    }

    /// <summary>The selection moved to another item (<see cref="Lsp.CompletionItem.Same"/>): another row chosen, or the row
    /// chosen showing another item; never the same item a list answered again lists anew.</summary>
    public event EventHandler? SelectedChanged;

    /// <summary>A XAML colour's own swatch for its badge, null for an item badged by its kind.</summary>
    public Func<Lsp.CompletionItem, IBrush?>? Swatch { get; set; }

    public CompletionRow? Selected => chosen >= 0 && chosen < rows.Count ? rows[chosen] : null;

    /// <summary>Where the row chosen stands among <see cref="Rows"/>; -1 with none.</summary>
    public int ChosenAt => Selected is null ? -1 : chosen;

    public IReadOnlyList<CompletionRow> Rows => rows;

    /// <summary>The list's rows, the first chosen, scrolled only as far as shows the one chosen. Rows of the name already
    /// shown (<paramref name="sameName"/>: a list grown by items as they came, or answered again) keep the item the person
    /// moved to where it is among them, and, where they had scrolled away from it, the rows scrolled to, wherever they now
    /// stand; until the person moves, the first row stays the one chosen, at the top.</summary>
    public void Show(IReadOnlyList<CompletionRow> rows, bool sameName = false)
    {
        sameName &= moved;
        moved = sameName;
        Lsp.CompletionItem? stays = sameName ? Selected?.Item : null;
        Lsp.CompletionItem? first = sameName && chosen >= 0 && (chosen < top || chosen >= top + shown) && top < this.rows.Count ? this.rows[top].Item : null;
        this.rows = rows;
        chosen = rows.Count > 0 ? 0 : -1;
        if (stays is not null && IndexOf(stays) is >= 0 and int kept)
        {
            chosen = kept;
        }
        if (first is null)
        {
            Place();
            return;
        }
        if (IndexOf(first) is >= 0 and int scrolled)
        {
            top = scrolled;
        }
        ScrollTo(top, fromBar: false);
    }

    /// <summary>Where an item stands among the rows, however many answers ago it was listed; -1 where it is not.</summary>
    private int IndexOf(Lsp.CompletionItem item)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (Lsp.CompletionItem.Same(rows[i].Item, item))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>The list laid out once before it is first shown, so its first list costs what any other does: the rows'
    /// controls made with their containers, styled and their words shaped. Shown and hidden again within one turn of the
    /// window's thread, it is never drawn; placed in its window, as a list off it lays out no row it would not see. The
    /// rows stay in their places for the first list to show its own in, and nothing hears of their choice.</summary>
    public void LayOutAhead(IReadOnlyList<CompletionRow> rows)
    {
        ahead = true;
        try
        {
            Canvas.SetLeft(this, 0);
            Canvas.SetTop(this, 0);
            Show(rows);
            IsVisible = true;
            UpdateLayout();
        }
        finally
        {
            IsVisible = false;
            ahead = false;
            told = null;
        }
    }

    public void Move(int step)
    {
        if (rows.Count == 0)
        {
            return;
        }
        moved = true;
        chosen = Math.Clamp(chosen + step, 0, rows.Count - 1);
        Place();
    }

    /// <summary>The rows from the one chosen scrolled into view, by as few as show it, and handed to the places.</summary>
    private void Place()
    {
        if (chosen >= 0 && chosen < top)
        {
            top = chosen;
        }
        else if (chosen >= top + shown)
        {
            top = chosen - shown + 1;
        }
        ScrollTo(top, fromBar: false);
    }

    /// <summary>The places handed the rows from <paramref name="first"/> on, as far as the rows go, the rest hidden; the
    /// chosen row selected where it shows. The bar is moved to match unless it moved them (<paramref name="fromBar"/>),
    /// its thumb then where the pointer holds it.</summary>
    private void ScrollTo(int first, bool fromBar)
    {
        top = Math.Clamp(first, 0, Math.Max(0, rows.Count - shown));
        placing = true;
        try
        {
            for (int i = 0; i < Places; i++)
            {
                CompletionRow? row = top + i < rows.Count ? rows[top + i] : null;
                slots[i].Row = row;
                List.ContainerFromIndex(i)?.IsVisible = row is not null;
            }
            int selected = chosen >= top && chosen < top + shown ? chosen - top : -1;
            if (List.SelectedIndex != selected)
            {
                List.SelectedIndex = selected;
            }
            bar.IsVisible = rows.Count > shown;
            bar.Maximum = Math.Max(0, rows.Count - shown);
            bar.LargeChange = shown;
            bar.ViewportSize = shown;
            if (!fromBar)
            {
                bar.Value = top;
            }
        }
        finally
        {
            placing = false;
        }
        FollowSelected();
    }

    /// <summary>A turn of the wheel over the list scrolls it a row for each part of a notch that makes one, the choice
    /// staying where it is; the list's own view, which never scrolls, is not given it.</summary>
    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        e.Handled = true;
        if (rows.Count <= shown)
        {
            return;
        }
        turned -= WheelSteps.Rows(e, new Size(RowHeight, RowHeight), shown, across: false).Y;
        int step = (int)turned;
        turned -= step;
        if (step != 0)
        {
            moved = true;
            ScrollTo(top + step, fromBar: false);
        }
    }

    private void FollowSelected()
    {
        if (ahead)
        {
            return;
        }
        Lsp.CompletionItem? now = Selected?.Item;
        bool same = Lsp.CompletionItem.Same(now, told);
        told = now;
        if (!same)
        {
            SelectedChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>A completion row's controls, made once with a container of the list and kept: the slot it is handed (its data
/// context) is shown while the row is, its words and badge changed in place as the slot shows another row.</summary>
internal sealed class CompletionRowView : Decorator
{
    private readonly CompletionPopup popup;
    private readonly SymbolBadge badge = SymbolBadge.Of(after: Gaps.Normal);
    private readonly TextBlock detail;
    private readonly TextBlock label;

    public CompletionRowView(CompletionPopup popup)
    {
        this.popup = popup;
        MinHeight = ListRow.Height;
        // Its name at the code's size in force, the row as tall as that takes with a hair above and below.
        label = new TextBlock
        {
            FontFeatures = Fonts.NoLigatures,
            Classes = { StyleClasses.Code, StyleClasses.AtCodeSize },
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, Gaps.Hair),
        };
        detail = ListRow.DetailText();
        detail.MaxWidth = 200;
        Child = new ShrinkingRow { Children = { badge.Badge, label, detail } };
        this.Showing<CompletionSlot>(slot =>
        {
            if (slot.Row is { } row)
            {
                Show(row);
            }
        });
    }

    private void Show(CompletionRow row)
    {
        if (popup.Swatch?.Invoke(row.Item) is { } swatch)
        {
            badge.ShowSwatch(swatch);
        }
        else
        {
            badge.Show((row.Letter, row.BadgeKey));
        }
        detail.Text = row.Detail;
        label.Text = row.Label;
    }
}

/// <summary>A titled list to choose from (fixes, definitions, usages, surround templates): Up and Down, Enter or a double
/// click to choose, a choice's digit to choose it at once; letters typed narrow it to the choices whose words hold them,
/// said beside its title (<see cref="LettersTyped"/>). Choices found after it opened join at its end (<see cref="Add"/>).</summary>
public sealed class ChoicePopup : FittingFrame, IHeardPopup, IHeldToEditor
{
    private readonly ListBox list;

    /// <summary>Every choice, in its order, and those shown: all of them, or those that hold the letters typed.</summary>
    private readonly List<Choice> all;
    private readonly Avalonia.Collections.AvaloniaList<Choice> choices;

    private readonly LettersTyped letters;

    /// <summary>What is typed and how many choices hold it, beside the title while anything is.</summary>
    private readonly TextBlock found = ListRow.BesideText();

    /// <summary>What the list says under its rows is still to come (<see cref="Coming"/>).</summary>
    private readonly TextBlock comes = MutedText.CaptionWrapped(Words.Verbatim(string.Empty));

    private Words? coming;

    /// <summary>What is offered, or left of it by the letters typed, by its words in the language in force.</summary>
    public IReadOnlyList<string> Titles => [.. choices.Select(c => c.Text.Shown)];

    /// <summary>Whether it has no choice at all, whatever the letters typed leave.</summary>
    public bool IsEmpty => all.Count == 0;

    /// <summary>What each choice says beside its words.</summary>
    public IReadOnlyList<string> Details => [.. choices.Select(c => c.Detail.Shown)];

    /// <summary>What it says under its rows, as shown; null while it says nothing there.</summary>
    public string? Under => comes.IsVisible ? comes.Text : null;

    /// <summary>What the list is titled.</summary>
    public Words Title { get; }

    /// <summary>The choices that stay at the list's end as more join it (<see cref="Add"/>): what joins stands before them.</summary>
    public IReadOnlyCollection<Choice> Last { get; set; } = [];

    public ChoicePopup(Words title, IReadOnlyList<Choice> choices)
    {
        Title = title;
        all = [.. choices];
        this.choices = [.. choices];
        bool numbered = choices.Any(c => c.Mnemonic is not null);
        Padding = ListRow.PopupList;
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
            MaxHeight = 26 * 14,
            ItemsSource = this.choices,
            SelectedIndex = choices.Count > 0 ? 0 : -1,
        };
        // The popup is the list a screen reader meets, its rows straight under it.
        AutomationProperties.SetAccessibilityView(list, AccessibilityView.Raw);
        ReusedRows.Use(list, () => ChoiceRow(numbered));
        Child = new StackPanel
        {
            Spacing = Gaps.Tight,
            Children =
            {
                new ShrinkingRow
                {
                    Margin = new Thickness(Gaps.Wide, Gaps.Hair),
                    Children = { new TextBlock { [ShownWords.TextProperty] = title, Classes = { StyleClasses.PaneTitle } }, found },
                },
                list,
                comes,
            },
        };
        comes.Margin = new Thickness(Gaps.Wide, Gaps.Hair);
        comes.IsVisible = false;
        ListKeys.Act(list, new ListActs { Open = Choose, Keys = TakeDigit });
        list.SelectionChanged += (_, _) => Moved?.Invoke(this, list.SelectedItem as Choice);
        letters = new LettersTyped(this, Narrow);
        found.IsVisible = false;
        Dispatcher.UIThread.Post(() => ListKeys.Hold(list, chooseFirst: true), DispatcherPriority.Loaded);
    }

    public AutomationControlType Role => AutomationControlType.List;

    public Words Called => Title;

    /// <summary>What the list says under its rows is still to come while it is worked out; null once all has come.</summary>
    public Words? Coming
    {
        get => coming;
        set
        {
            coming = value;
            MutedText.Say(comes, value ?? note);
        }
    }

    private Words? note;

    /// <summary>What the list went without (a project that may add to it did not load), said under its rows where nothing
    /// is still to come.</summary>
    public Words? Note
    {
        get => note;
        init
        {
            note = value;
            MutedText.Say(comes, coming ?? value);
        }
    }

    /// <summary>Held to a room narrower than the width it takes, its words then ending in an ellipsis.</summary>
    public void Within(double room) => MaxWidth = Math.Max(0, room);

    /// <summary>More choices at the list's end, before its <see cref="Last"/>, the rows it shows left where they stand under the
    /// pointer and the keys: it keeps its width, and grows no taller than <paramref name="high"/>, the room it has where it
    /// stands, the rest scrolled to; the choice selected stays the one selected, but a last one the list opened on alone.</summary>
    public void Add(IReadOnlyList<Choice> more, double high)
    {
        KeepWidth();
        if (Bounds.Width > 0)
        {
            list.MaxHeight = Math.Min(list.MaxHeight, Math.Max(list.Bounds.Height, high - (Bounds.Height - list.Bounds.Height)));
        }
        all.InsertRange(EndOf(all), more);
        Choice[] shown = [.. more.Where(Holds)];
        int at = EndOf(choices);
        bool onLast = at == 0 && list.SelectedIndex == 0;
        if (list.IsFocused)
        {
            // None held the letters typed until now.
            ListKeys.Change(list, () => choices.InsertRange(at, shown));
        }
        else
        {
            choices.InsertRange(at, shown);
        }
        if (onLast && shown.Length > 0)
        {
            list.SelectedIndex = 0;
        }
        Found();

        int EndOf(IReadOnlyList<Choice> listed)
        {
            int end = listed.Count;
            while (end > 0 && Last.Contains(listed[end - 1]))
            {
                end--;
            }
            return end;
        }
    }

    /// <summary>As wide as it stands from now on, whatever its rows come to be.</summary>
    private void KeepWidth()
    {
        if (Bounds.Width > 0)
        {
            Width = Bounds.Width;
        }
    }

    /// <summary>Whether a choice's words or its detail hold the letters typed, in the language shown or in English.</summary>
    private bool Holds(Choice choice) => TypedWords.Of(letters.Typed).Fit(choice.Text.Shown, choice.Detail.Shown, choice.Text.English);

    /// <summary>The list narrowed to the choices that hold the letters typed, the first of them selected with the keys, the list
    /// itself holding the keys while there are none.</summary>
    private void Narrow(string typed)
    {
        Narrowing?.Invoke(this, EventArgs.Empty);
        KeepWidth();
        ListKeys.Change(list, () =>
        {
            choices.Clear();
            choices.AddRange(all.Where(Holds));
        });
        Found();
        Narrowed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What was typed and how many choices hold it, said beside the title.</summary>
    private void Found()
    {
        found.IsVisible = letters.Typed.Length > 0;
        ShownWords.Set(found, TextBlock.TextProperty, FoundSaid);
    }

    /// <summary>What the letters typed find; empty with none typed.</summary>
    public Words FoundSaid => letters.Typed.Length == 0 ? Words.Verbatim(string.Empty) : DropDownSearch.Said(letters.Typed, choices.Count);

    /// <summary>Takes back the letters typed, every choice shown again; false with none typed.</summary>
    public bool Widen() => letters.Clear();

    /// <summary>The list is about to be narrowed, or widened, by what is typed.</summary>
    public event EventHandler? Narrowing;

    /// <summary>The list was narrowed, or widened, by what is typed.</summary>
    public event EventHandler? Narrowed;

    /// <summary>Its list as tall as it is now, or taller, from now on: for one standing over its line, whose foot stays at it.</summary>
    public void KeepHeight() => list.MinHeight = Math.Max(list.MinHeight, list.Bounds.Height);

    /// <summary>Takes out the choices that stand for what is <paramref name="gone"/>, the choice selected kept where it stays.</summary>
    public void Remove(IReadOnlyCollection<object> gone)
    {
        Choice? chosen = list.SelectedItem as Choice;
        all.RemoveAll(c => gone.Contains(c.Value));
        choices.RemoveAll([.. choices.Where(c => gone.Contains(c.Value))]);
        Found();
        list.SelectedIndex = chosen is not null && choices.IndexOf(chosen) is >= 0 and int at ? at : choices.Count > 0 ? 0 : -1;
    }

    /// <summary>Where the choice selected stands among <see cref="Titles"/>; -1 with none.</summary>
    public int ChosenAt => list.SelectedIndex;

    /// <summary>The choice selected; null with none.</summary>
    public Choice? Chosen => list.SelectedItem as Choice;

    /// <summary>The choice made.</summary>
    public event EventHandler<Choice>? Done;

    /// <summary>The choice the list has selected now, as Up and Down move it.</summary>
    public event EventHandler<Choice?>? Moved;

    /// <summary>A choice's digit chooses it at once, until letters are typed, which it then goes on.</summary>
    private bool TakeDigit(KeyEventArgs e)
    {
        if (letters.Typed.Length > 0 || Digit(e.Key) is not { } digit || list.ItemsSource is not IEnumerable<Choice> choices || choices.FirstOrDefault(c => c.Mnemonic == digit) is not { } marked)
        {
            return false;
        }
        Done?.Invoke(this, marked);
        return true;
    }

    /// <summary>A choice's row: its digit when the list has them, its words, and its detail muted at the row's end, in code's
    /// font for code.</summary>
    private static Control ChoiceRow(bool numbered)
    {
        TextBlock digit = new() { Classes = { StyleClasses.Code, StyleClasses.Muted }, Width = 10, IsVisible = numbered, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        TextBlock text = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        TextBlock detail = ListRow.DetailText();
        detail.MaxWidth = 460;
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { digit, text, detail } };
        return row.Showing<Choice>(choice =>
        {
            digit.Text = choice.Mnemonic?.ToString();
            ShownWords.Set(text, TextBlock.TextProperty, choice.Text);
            ShownWords.Set(detail, TextBlock.TextProperty, choice.Detail);
            detail.Classes.Set(StyleClasses.Code, choice.DetailIsCode);
        });
    }

    private static char? Digit(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
        >= Key.NumPad0 and <= Key.NumPad9 => (char)('0' + (key - Key.NumPad0)),
        _ => null,
    };

    private void Choose()
    {
        if (list.SelectedItem is Choice choice)
        {
            Done?.Invoke(this, choice);
        }
    }
}

/// <summary>One thing to choose: what it says, a quieter detail beside it, what it stands for, and the digit that
/// chooses it, if it has one.</summary>
public sealed record Choice(Words Text, Words Detail, object Value, bool DetailIsCode = false, char? Mnemonic = null);

/// <summary>Inline rename: the name in a box over itself, all of it selected; Enter renames, wherever the keys are in it (a
/// new name's box, under its own caption, names what a refactoring makes). For a type declared in files named after it,
/// Also rename files to reflect this change is a check box under it (<see cref="PopupFrame.Option"/>), with the files it
/// would rename, clicked while the keys stay with the name, or reached by Tab and turned by Space.</summary>
public sealed class RenameBox : Border, IHeardPopup, IGivesWayInHeight
{
    private const int VisibleNameLimit = 6;
    private readonly string original;
    private readonly TextBox name;
    private readonly StackPanel body;
    private CheckBox? renameFiles;
    private CheckBox? keepStored;
    private ListBox? suggestionList;

    public RenameBox(string current, Words? caption = null)
    {
        original = current;
        Called = caption ??= ActionTitles.Rename.TrimmedEnd('…');
        Classes.Add(StyleClasses.Popup);
        Width = PopupFrame.Narrow;
        Padding = PopupFrame.Inset;
        name = new TextBox { Classes = { StyleClasses.Code }, Text = current };
        TextBlock captioned = new() { [ShownWords.TextProperty] = caption, Classes = { StyleClasses.PaneTitle } };
        AutomationProperties.SetLabeledBy(name, captioned);
        body = new StackPanel
        {
            Spacing = Gaps.Tight,
            Children =
            {
                captioned,
                name,
            },
        };
        Child = body;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Dispatcher.UIThread.Post(() =>
        {
            name.Focus();
            name.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    public AutomationControlType Role => AutomationControlType.Group;

    /// <summary>Held to a room narrower than a name's popup is wide.</summary>
    public void Within(double room) => Width = Math.Min(PopupFrame.Narrow, Math.Max(0, room));

    /// <summary>Held to a room lower than it would be, its names' list giving way, down to a row, so the name and one name
    /// offered show whole; as tall as it is of itself in a taller one.</summary>
    public void WithinHeight(double room)
    {
        if (suggestionList is not { } list)
        {
            return;
        }
        list.MaxHeight = double.PositiveInfinity;
        if (double.IsFinite(room) && list.IsEffectivelyVisible)
        {
            Measure(Size.Infinity);
            list.MaxHeight = Math.Max(ListRow.Height, room - (DesiredSize.Height - list.DesiredSize.Height));
        }
    }

    /// <summary>What the box asks for, its caption.</summary>
    public Words Called { get; }

    /// <summary>The new name, or null when cancelled.</summary>
    public event EventHandler<string?>? Done;

    /// <summary>The name as the box has it now.</summary>
    public string Text => name.Text ?? string.Empty;

    /// <summary>The files named after the type renamed, once offered; none otherwise.</summary>
    public IReadOnlyList<string> Files { get; private set; } = [];

    /// <summary>Whether the files offered are to be renamed with the type.</summary>
    public bool RenamesFiles => renameFiles?.IsChecked == true;

    /// <summary>Also rename files to reflect this change, checked or cleared.</summary>
    public event EventHandler<bool>? RenamesFilesChanged;

    /// <summary>Whether a Unity field's stored values are kept under its old name, once offered (<see cref="OfferKeepStored"/>).</summary>
    public bool KeepsStored => keepStored?.IsChecked == true;

    /// <summary>Keep the stored values under the old name, checked or cleared.</summary>
    public event EventHandler<bool>? KeepsStoredChanged;

    /// <summary>A Unity field's choice offered under the name, for a field the project's assets store: keep their values
    /// under the old name (<c>[FormerlySerializedAs]</c>), or, cleared, write the assets anew under the new one.</summary>
    public void OfferKeepStored(bool on)
    {
        keepStored = PopupFrame.Option(AssistWords.KeepStoredValues, on);
        keepStored.IsCheckedChanged += (_, _) => KeepsStoredChanged?.Invoke(this, KeepsStored);
        body.Children.Add(keepStored);
        InvalidateMeasure();
    }

    /// <summary>Names offered in place of the one renamed, best first: shown under the name, at most six at a time, those the
    /// name as typed matches as completion matches its names (<see cref="FuzzyMatch.Label"/>), best way first and the
    /// offer's order within a way, every one while the box holds the name it opened on; Up and Down or a click put one in
    /// the box, the keys staying there.</summary>
    internal void OfferSuggestions(IReadOnlyList<string> suggestions)
    {
        if (suggestions.Count == 0)
        {
            return;
        }
        ListBox list = new() { Classes = { StyleClasses.Tree }, Focusable = false };
        ReusedRows.Use(list, () =>
        {
            TextBlock row = new() { Classes = { StyleClasses.Code }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            return row.Showing<string>(offered => row.Text = offered);
        });
        suggestionList = list;
        TextBlock label = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption } };
        ShownWords.Set(label, TextBlock.TextProperty, AssistWords.SuggestedNames);
        AutomationProperties.SetLabeledBy(list, label);
        StackPanel offered = new() { Spacing = Gaps.Tight, Children = { label, list } };
        body.Children.Insert(2, offered);

        void Filter(string typed)
        {
            string[] matches = [.. suggestions.Select((name, at) => (name, at, score: FuzzyMatch.Label(typed, name)))
                .Where(m => m.score is not null)
                .OrderByDescending(m => FuzzyMatch.LabelWay(typed, m.name, m.score!.Value)).ThenBy(m => m.at)
                .Take(VisibleNameLimit).Select(m => m.name)];
            list.SelectedIndex = -1;
            list.ItemsSource = matches;
            offered.IsVisible = matches.Length > 0;
            InvalidateMeasure();
        }

        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is string selected)
            {
                TypedText.Set(name, selected);
                name.Focus();
                name.CaretIndex = selected.Length;
            }
        };
        TypedText.Hear(name, () => Filter(Typed()));
        Filter(Typed());

        string Typed() => Text == original ? string.Empty : Text;
    }

    /// <summary>Offers to rename the files named after the type with it, checked as the option was left.</summary>
    public void OfferFiles(IReadOnlyList<string> files, bool on)
    {
        Files = files;
        renameFiles = PopupFrame.Option(AssistWords.AlsoRenameFiles, on);
        renameFiles.IsCheckedChanged += (_, _) => RenamesFilesChanged?.Invoke(this, RenamesFiles);
        body.Children.Add(renameFiles);
        TextBlock corresponding = new WrappingWords
        {
            Classes = { StyleClasses.Muted, StyleClasses.Caption },
        };
        ShownWords.Set(corresponding, TextBlock.TextProperty, AssistWords.CorrespondingFiles(Words.Verbatim(string.Join(", ", files.Select(Path.GetFileName)))));
        body.Children.Add(corresponding);
        // Measured again now, as it grew, so it is placed for its new size before the next layout.
        InvalidateMeasure();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Up or Key.Down && suggestionList is { ItemCount: > 0 } list)
        {
            int direction = e.Key == Key.Down ? 1 : -1;
            int selected = list.SelectedIndex;
            list.SelectedIndex = selected < 0 ? (direction > 0 ? 0 : list.ItemCount - 1)
                : (selected + direction + list.ItemCount) % list.ItemCount;
            list.ScrollIntoView(list.SelectedIndex);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Enter)
        {
            string text = name.Text?.Trim() ?? string.Empty;
            Done?.Invoke(this, text.Length > 0 ? text : null);
            e.Handled = true;
        }
    }
}

internal static class Fonts
{
    /// <summary>Code as the editor draws it by default, its characters each its own: JetBrains Mono would join "&lt;&gt;" into
    /// a diamond and "=>" into an arrow.</summary>
    public static readonly FontFeatureCollection NoLigatures = [new FontFeature { Tag = "calt", Value = 0 }, new FontFeature { Tag = "liga", Value = 0 }];

    /// <summary>Code's features as Settings' Enable ligatures has the editor draw it: the font's own with it on.</summary>
    public static FontFeatureCollection? Features(bool ligatures) => ligatures ? null : NoLigatures;
}
