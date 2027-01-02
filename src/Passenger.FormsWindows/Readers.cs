using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Threading;
using Passenger.App.AtSpi;
using Passenger.Win32;
using Point = Avalonia.Point;
using Rect = Avalonia.Rect;
using Window = Avalonia.Controls.Window;

namespace Passenger.FormsWindows;

/// <summary>What VoiceOver and Orca meet of what a program shows in a window: nothing until one of them is there (<see cref="ReaderWatch"/>), which is when the program
/// begins to say what is in its windows, and from then on what it says.</summary>
internal sealed class FacePeer : ControlAutomationPeer
{
    /// <summary>What the program has a reader say now, and how soon.</summary>
    private (string Words, AutomationLiveSetting How) announced = (string.Empty, AutomationLiveSetting.Off);

    /// <summary>Each thing in the window, the same for as long as it is there.</summary>
    private readonly Dictionary<SaidKey, ThingPeer> things = [];

    private IReadOnlyList<AutomationPeer> inside = [];

    public FacePeer(Face face) : base(face)
    {
        if (face.LastSaid is { } said)
        {
            Take(said);
        }
    }

    /// <summary>What has the keys in it, as the program said last.</summary>
    public ThingPeer? Keys { get; private set; }

    /// <summary>The window, whose peer takes this one for all there is in it. Asked for before it does, Avalonia has it in the panel between, which is in nothing: a message box's button was
    /// in no window then, so VoiceOver neither found it nor heard what the box says.</summary>
    protected override AutomationPeer? GetParentCore() => TopLevel.GetTopLevel(Owner) is Window window ? CreatePeerForElement(window) : base.GetParentCore();

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

    /// <summary>A part of the window that says nothing of its own: a reader goes past it to what is in it.</summary>
    protected override bool IsControlElementCore() => false;

    protected override bool IsContentElementCore() => false;

    protected override IReadOnlyList<AutomationPeer> GetChildrenCore() => inside;

    /// <summary>Somebody asks what is in the window.</summary>
    protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore()
    {
        ReaderWatch.It.Asked();
        return base.GetOrCreateChildrenCore();
    }

    /// <summary>The reader has gone, and with it what was kept for one.</summary>
    public void Forget()
    {
        things.Clear();
        (inside, Keys, announced) = ([], null, (string.Empty, AutomationLiveSetting.Off));
        InvalidateChildren();
    }

    protected override string? GetNameCore() => announced.Words;

    /// <summary>Said in place of a name where there is none, so there is none.</summary>
    protected override string GetClassNameCore() => string.Empty;

    protected override AutomationLiveSetting GetLiveSettingCore() => announced.How;

    /// <summary>Has a reader say what the program wrote for it, as the words of a part that is heard whenever they change.</summary>
    public void Announce(string words, bool isUrgent)
    {
        string before = announced.Words;
        announced = (words, isUrgent ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before, words);
        if (OperatingSystem.IsLinux() && TopLevel.GetTopLevel(Owner) is { } window)
        {
            // Of the window, as the bridge knows nothing of what lies between it and the program's things.
            AccessibilityBus.Announce(CreatePeerForElement(window), words, isUrgent);
        }
    }

    /// <summary>The program said anew what is in the window: each thing there was takes what is said of it now, and tells what that changed.</summary>
    public void Take(Said said)
    {
        HashSet<SaidKey> now = [.. said.All().SelectMany(each => RowsOf(each).Prepend(each)).Select(each => each.Key)];
        foreach (SaidKey gone in things.Keys.Where(key => !now.Contains(key)).ToArray())
        {
            things.Remove(gone);
        }
        IReadOnlyList<AutomationPeer> before = inside;
        inside = Inside(said, this);
        if (!before.SequenceEqual(inside))
        {
            InvalidateChildren();
        }
    }

    internal IReadOnlyList<AutomationPeer> Inside(Said said, AutomationPeer holder) => [.. RowsOf(said).SelectMany(Apart).Where(each => (!each.Is(SaidStates.Invisible) || (each.Kind == SaidKinds.TreeItem && each.Inside.Count > 0)) && each.Kind != SaidKinds.TitleBar).Select(each => PeerOf(each, holder))];

    /// <summary>What is in a thing. Orca takes what a combo box holds from its chosen row alone, so it is given that one, closed or open.</summary>
    private static IEnumerable<Said> RowsOf(Said said) => !OperatingSystem.IsLinux() || said is not { Kind: SaidKinds.ComboBox, Value.Length: > 0 } ? said.Inside
        : said.Inside.Append(new Said(said.Key with { Way = said.Key.Way + "/chosen" }, SaidKinds.ListItem, said.Value) { States = SaidStates.Selectable | SaidStates.Selected, Place = said.Place });

    /// <summary>A strip of tabs and the page that is open, one beside the other: Avalonia's bridge to Orca takes the rows of whatever is below a thing one chooses in for its own, and tells of
    /// nothing else there, so of a page within its tabs a grid was never heard.</summary>
    private static IEnumerable<Said> Apart(Said said) => !OperatingSystem.IsLinux() || said.Kind != SaidKinds.Tab ? [said]
        : said.Inside.Where(each => each.Kind != SaidKinds.TabItem).Prepend(said with { Inside = [.. said.Inside.Where(each => each.Kind == SaidKinds.TabItem)] });

    private ThingPeer PeerOf(Said said, AutomationPeer holder)
    {
        // One of another kind is another thing: what a reader may do with it is asked as it is met, and no more.
        if (!things.TryGetValue(said.Key, out ThingPeer? peer) || !peer.IsAs(said))
        {
            things[said.Key] = peer = new ThingPeer(this, said);
        }
        peer.Take(said, holder);
        return peer;
    }

    public void SaidKeys(SaidKey? key) => Keys = key is { } has ? things.GetValueOrDefault(has) : null;

    /// <summary>The smallest thing at a point of the window.</summary>
    public AutomationPeer At(Point at) => things.Values.Where(thing => thing.GetBoundingRectangle().Contains(at) && !thing.IsOffscreen()).MinBy(thing => thing.GetBoundingRectangle() is var place ? place.Width * place.Height : 0) ?? (AutomationPeer)this;

    public void Does(SaidKey key, SaidDeed deed, string value = "") => Heard.ReaderDoes(key, deed, value);
}

/// <summary>A window of a program's as a reader meets it: what has the keys in it is one of the program's things, which are no controls of the window's.</summary>
internal sealed class ShellPeer : WindowAutomationPeer, IRootProvider
{
    private readonly Face face;

    /// <summary>The menus and lists open over the window now.</summary>
    public Func<IEnumerable<Face>> Open { get; }

    public ShellPeer(Window owner, Face face, Func<IEnumerable<Face>> open) : base(owner)
    {
        (this.face, Open) = (face, open);
        base.FocusChanged += (_, _) => Tells();
    }

    public new event EventHandler? FocusChanged;

    /// <summary>What the program shows alone: the frame Avalonia could draw round it, the system draws. On Linux a reader is told of the keys only where Avalonia's bridge knows the
    /// thing that has them, and it looks no further than what the window itself holds: so that is the program's things, and those of the menus open over it.</summary>
    protected override IReadOnlyList<AutomationPeer> GetChildrenCore() => OperatingSystem.IsLinux() ? [.. face.Peer.GetChildren(), .. Open().SelectMany(menu => menu.Peer.GetChildren())] : [face.Peer];

    /// <summary>The window has other things in it, or a menu over it opened, closed or has other rows.</summary>
    public void ThingsChanged() => InvalidateChildren();

    /// <summary>What has the keys in a menu or a list open over the window, which has them for it.</summary>
    private ThingPeer? over;

    public void Went(ThingPeer? over)
    {
        this.over = over;
        Tells();
    }

    /// <summary>Tells where the keys are once the system has taken in what came with them: a window that opened, a menu, whose things it must know first.</summary>
    private void Tells() => Dispatcher.UIThread.Post(() =>
    {
        if (OperatingSystem.IsLinux())
        {
            AccessibilityBus.MakeKnown(this, KeysAt);
        }
        FocusChanged?.Invoke(this, EventArgs.Empty);
    }, DispatcherPriority.Background);

    AutomationPeer? IRootProvider.GetFocus() => KeysAt;

    /// <summary>What has the keys in the window or over it; nothing while the window hasn't.</summary>
    public AutomationPeer? KeysAt => base.GetFocus() is { } focus ? over ?? (AutomationPeer?)face.Peer.Keys ?? focus : null;

    AutomationPeer? IRootProvider.GetPeerFromPoint(Point p) => face.Peer.At(p);
}

/// <summary>One thing in a program's window as a reader meets it, by what the program said of it last: nothing here asks the program, which may be busy. What a reader
/// has it do, the program does once it comes to it.</summary>
internal sealed class ThingPeer(FacePeer face, Said said) : AutomationPeer, IInvokeProvider, IToggleProvider, IValueProvider, IExpandCollapseProvider, ISelectionItemProvider, ISelectionProvider
{
    private Said said = said;
    private AutomationPeer? holder;
    private IReadOnlyList<AutomationPeer> inside = [];

    /// <summary>What a reader may do with a thing: mark it or take the mark away, choose it in its list, write in it, open it, ask what is chosen in it, press it.</summary>
    [Flags]
    private enum Ways
    {
        None = 0,
        Marked = 1,
        Row = 2,
        Written = 4,
        Opens = 8,
        HasRows = 16,
        Pressed = 32,
    }

    private static Ways WaysOf(Said said) =>
        (said.Kind is SaidKinds.CheckBox or SaidKinds.Radio || (said.Kind == SaidKinds.MenuItem && said.Is(SaidStates.Checked)) || said.Ticks ? Ways.Marked : 0)
        | (said.Kind is SaidKinds.ListItem or SaidKinds.TabItem or SaidKinds.TreeItem or SaidKinds.Radio ? Ways.Row : 0)
        | (said.Kind is SaidKinds.Edit or SaidKinds.Document or SaidKinds.ComboBox or SaidKinds.Spinner || said is { Kind: not (SaidKinds.CheckBox or SaidKinds.Button or SaidKinds.Text or SaidKinds.DataItem), Value.Length: > 0 } ? Ways.Written : 0)
        | (said.Is(SaidStates.Expanded | SaidStates.Collapsed) ? Ways.Opens : 0) | (said.Kind is SaidKinds.List or SaidKinds.Table or SaidKinds.Tab or SaidKinds.Tree or SaidKinds.ComboBox ? Ways.HasRows : 0)
        | (said.Kind is SaidKinds.Button or SaidKinds.Link or SaidKinds.MenuItem or SaidKinds.SplitButton ? Ways.Pressed : 0);

    /// <summary>What it lets a reader do, by which the system asked of it as it met it.</summary>
    private readonly Ways ways = WaysOf(said);

    /// <summary>Whether what is said now is of the same kind, and offers a reader the same.</summary>
    public bool IsAs(Said now) => now.Kind == said.Kind && WaysOf(now) == ways;

    private bool Has(Ways way) => (ways & way) != 0;

    /// <summary>What Orca reads of a field a person types in, by letters, words and lines; null for anything else.</summary>
    public IBusText? Field => said.Stands is null ? null : typed ??= new FieldText(this, face);

    private FieldText? typed;

    /// <summary>The words of a field as the program said them last, with where its caret stands. A letter's own place it doesn't say: the field's is given.</summary>
    private sealed class FieldText(ThingPeer thing, FacePeer face) : IBusText
    {
        public event Action<BusChange>? Changed;

        public event Action? CaretMoved;

        private string Words => thing.said.Value ?? string.Empty;

        private (int Caret, int Start, int End) Stands => thing.said.Stands ?? default;

        public void Follow(Said before, Said now)
        {
            if (BusChange.Between(before.Value ?? string.Empty, now.Value ?? string.Empty) is { } change)
            {
                Changed?.Invoke(change);
            }
            if (before.Stands != now.Stands)
            {
                CaretMoved?.Invoke();
            }
        }

        public int Length => Words.Length;

        public int Caret => Math.Clamp(Stands.Caret, 0, Length);

        public (int Start, int End) Chosen => (Math.Clamp(Stands.Start, 0, Length), Math.Clamp(Stands.End, 0, Length));

        public string Read(int start, int end) => Words[start..end];

        public (int Start, int End) UnitAt(int place, BusUnit unit) => BusText.UnitIn(Words, place, unit);

        public Rect BoundsOf(int start, int end) => PlaceOf(thing.said);

        public int PlaceAt(Point inWindow) => Caret;

        public void Choose(int start, int end) => face.Does(thing.said.Key, SaidDeed.Stand, string.Create(CultureInfo.InvariantCulture, $"{start} {end}"));
    }

    /// <summary>Takes what is said of it now, and tells a reader what is otherwise than before.</summary>
    public void Take(Said now, AutomationPeer holder)
    {
        (Said before, this.holder) = (said, holder);
        said = now;
        IReadOnlyList<AutomationPeer> held = inside;
        inside = face.Inside(now, this);
        if (!held.SequenceEqual(inside))
        {
            RaiseChildrenChangedEvent();
        }
        Tell(AutomationElementIdentifiers.NameProperty, NameOf(before), NameOf(now));
        Tell(AutomationElementIdentifiers.HelpTextProperty, before.Help, now.Help);
        typed?.Follow(before, now);
        if (Has(Ways.Written))
        {
            Tell(ValuePatternIdentifiers.ValueProperty, before.Value, now.Value);
        }
        if (Has(Ways.Marked))
        {
            Tell(TogglePatternIdentifiers.ToggleStateProperty, MarkOf(before), MarkOf(now));
        }
        if (Has(Ways.Row))
        {
            Tell(SelectionItemPatternIdentifiers.IsSelectedProperty, IsChosen(before), IsChosen(now));
        }
        if (Has(Ways.Opens))
        {
            Tell(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, OpenOf(before), OpenOf(now));
        }
        if (Has(Ways.HasRows) && (now.Kind == SaidKinds.ComboBox ? before.Value != now.Value : !before.Inside.Where(IsChosen).Select(row => row.Key).SequenceEqual(now.Inside.Where(IsChosen).Select(row => row.Key))))
        {
            RaisePropertyChangedEvent(SelectionPatternIdentifiers.SelectionProperty, null, GetSelection());
        }
        Tell(AutomationElementIdentifiers.BoundingRectangleProperty, PlaceOf(before), PlaceOf(now));

        void Tell<T>(AutomationProperty property, T was, T isNow)
        {
            if (!EqualityComparer<T>.Default.Equals(was, isNow))
            {
                RaisePropertyChangedEvent(property, was, isNow);
            }
        }
    }

    private static Rect PlaceOf(Said said) => new(said.Place.Left, said.Place.Top, Math.Max(0, said.Place.Width), Math.Max(0, said.Place.Height));

    private static bool IsChosen(Said said) => said.Is(said.Kind == SaidKinds.Radio ? SaidStates.Checked : SaidStates.Selected);

    private static ToggleState MarkOf(Said said) => said.Is(SaidStates.Mixed) ? ToggleState.Indeterminate : said.Is(SaidStates.Checked) ? ToggleState.On : ToggleState.Off;

    private static ExpandCollapseState OpenOf(Said said) => said.Is(SaidStates.Expanded) ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    protected override AutomationControlType GetAutomationControlTypeCore() => said.Kind switch
    {
        SaidKinds.Button => AutomationControlType.Button, SaidKinds.Calendar => AutomationControlType.Calendar, SaidKinds.CheckBox => AutomationControlType.CheckBox, SaidKinds.ComboBox => AutomationControlType.ComboBox,
        SaidKinds.Edit => AutomationControlType.Edit, SaidKinds.Link => AutomationControlType.Hyperlink, SaidKinds.Image => AutomationControlType.Image, SaidKinds.ListItem => AutomationControlType.ListItem,
        SaidKinds.List => AutomationControlType.List, SaidKinds.Menu => AutomationControlType.Menu, SaidKinds.MenuBar => AutomationControlType.MenuBar, SaidKinds.MenuItem => AutomationControlType.MenuItem,
        SaidKinds.ProgressBar => AutomationControlType.ProgressBar, SaidKinds.Radio => AutomationControlType.RadioButton, SaidKinds.ScrollBar => AutomationControlType.ScrollBar, SaidKinds.Slider => AutomationControlType.Slider,
        SaidKinds.Spinner => AutomationControlType.Spinner, SaidKinds.StatusBar => AutomationControlType.StatusBar, SaidKinds.Tab => AutomationControlType.Tab, SaidKinds.TabItem => AutomationControlType.TabItem,
        SaidKinds.Text => AutomationControlType.Text, SaidKinds.ToolBar => AutomationControlType.ToolBar, SaidKinds.ToolTip => AutomationControlType.ToolTip, SaidKinds.Tree => AutomationControlType.Tree,
        SaidKinds.TreeItem => AutomationControlType.TreeItem, SaidKinds.Thumb => AutomationControlType.Thumb, SaidKinds.DataGrid => AutomationControlType.DataGrid, SaidKinds.DataItem => AutomationControlType.DataItem,
        SaidKinds.Document => AutomationControlType.Document, SaidKinds.SplitButton => AutomationControlType.SplitButton, SaidKinds.Header => AutomationControlType.Header, SaidKinds.HeaderItem => AutomationControlType.HeaderItem,
        SaidKinds.Table => AutomationControlType.Table, SaidKinds.Separator => AutomationControlType.Separator, _ => AutomationControlType.Group,
    };

    /// <summary>What a reader may do with it by one of its ways, of which it offers those that are its kind's.</summary>
    protected override object? GetProviderCore(Type providerType) =>
        (providerType == typeof(IInvokeProvider) && Has(Ways.Pressed)) || (providerType == typeof(IToggleProvider) && Has(Ways.Marked)) || (providerType == typeof(IValueProvider) && Has(Ways.Written))
        || (providerType == typeof(IExpandCollapseProvider) && Has(Ways.Opens)) || (providerType == typeof(ISelectionItemProvider) && Has(Ways.Row)) || (providerType == typeof(ISelectionProvider) && Has(Ways.HasRows)) ? this : null;

    /// <summary>Of a grid's cell VoiceOver speaks the name alone, and Orca of one with a value that alone: so what stands in it begins its name, and is told as no value.</summary>
    protected override string? GetNameCore() => NameOf(said);

    private static string NameOf(Said said) => said is { Kind: SaidKinds.DataItem, Value.Length: > 0 } ? $"{said.Value}, {said.Name}" : said.Name;

    /// <summary>With its keys on a Mac, which Avalonia has no other way to tell of there.</summary>
    protected override string? GetHelpTextCore() => !OperatingSystem.IsMacOS() || said.Keys.Length == 0 ? said.Help : said.Help.Length == 0 ? said.Keys : $"{said.Help}, {said.Keys}";

    protected override string? GetAcceleratorKeyCore() => said.Keys;

    protected override string? GetAccessKeyCore() => null;

    /// <summary>Which it is among a program's things, for a test and a tool: the same as long as its window lives.</summary>
    protected override string GetAutomationIdCore() => $"{said.Key.Window}/{said.Key.Way}";

    protected override string GetClassNameCore() => string.Empty;

    protected override AutomationPeer? GetLabeledByCore() => null;

    protected override Rect GetBoundingRectangleCore() => PlaceOf(said);

    protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => inside;

    protected override AutomationPeer? GetParentCore() => holder;

    protected override int GetPositionInSetCore() => said.Among.Of > 0 ? said.Among.At : base.GetPositionInSetCore();

    protected override int GetSizeOfSetCore() => said.Among.Of > 0 ? said.Among.Of : base.GetSizeOfSetCore();

    protected override bool HasKeyboardFocusCore() => face.Keys == this;

    protected override bool IsContentElementCore() => true;

    protected override bool IsControlElementCore() => said.Kind != SaidKinds.Pane || said.Name.Length > 0;

    protected override bool IsEnabledCore() => !said.Is(SaidStates.Unavailable);

    protected override bool IsKeyboardFocusableCore() => said.Is(SaidStates.Focusable);

    protected override bool IsOffscreenCore() => said.Is(SaidStates.Offscreen);

    protected override bool IsPasswordCore() => said.Is(SaidStates.Protected);

    protected override void SetFocusCore() => Go();

    /// <summary>A row comes into view as the keys go to it; what else there is shows as far as its form does.</summary>
    protected override void BringIntoViewCore()
    {
        if (Has(Ways.Row))
        {
            Go();
        }
    }

    private void Go()
    {
        if (said.Is(SaidStates.Focusable))
        {
            face.Does(said.Key, SaidDeed.Focus);
        }
    }

    protected override bool ShowContextMenuCore() => false;

    protected override bool TrySetParent(AutomationPeer? parent)
    {
        holder = parent;
        return true;
    }

    public void Invoke() => Press();

    private void Press() => face.Does(said.Key, SaidDeed.Press);

    public ToggleState ToggleState => MarkOf(said);

    public void Toggle() => face.Does(said.Key, said.Ticks ? SaidDeed.Tick : SaidDeed.Press);

    public bool IsReadOnly => said.Is(SaidStates.ReadOnly | SaidStates.Unavailable) || said.Kind != SaidKinds.Edit;

    public string? Value => said.Value ?? string.Empty;

    public void SetValue(string? value) => face.Does(said.Key, SaidDeed.Write, value ?? string.Empty);

    public ExpandCollapseState ExpandCollapseState => OpenOf(said);

    public bool ShowsMenu => said.Kind == SaidKinds.MenuItem;

    public void Expand()
    {
        if (ExpandCollapseState == ExpandCollapseState.Collapsed)
        {
            Press();
        }
    }

    public void Collapse()
    {
        if (ExpandCollapseState == ExpandCollapseState.Expanded)
        {
            Press();
        }
    }

    public bool IsSelected => IsChosen(said);

    public ISelectionProvider? SelectionContainer => holder?.GetProvider<ISelectionProvider>();

    public void Select()
    {
        if (said.Kind == SaidKinds.Radio)
        {
            Press();
            return;
        }
        face.Does(said.Key, SaidDeed.Choose);
    }

    public void AddToSelection() => Select();

    /// <summary>What is chosen stays so until another is: Windows Forms' own things let a reader take no choice back.</summary>
    public void RemoveFromSelection()
    {
    }

    public bool CanSelectMultiple => false;

    public bool IsSelectionRequired => false;

    public IReadOnlyList<AutomationPeer> GetSelection() => [.. inside.OfType<ThingPeer>().Where(row => row.IsSelected)];
}
