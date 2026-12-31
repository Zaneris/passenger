using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Debugging;

/// <summary>A stop's values as rows of a <see cref="VariablesTree"/>: the one list the Debug window's Variables view and the
/// debugger's hover card both are. A row's chevron, Right or Enter opens it (its members asked of the debugger the first
/// time) and Left closes it; a double-click opens what has members and sets what has none (an EF Core query's SQL, read,
/// opens in a tab); F2 types a new value in its row; Delete takes a watch away; a value that did not end with the other
/// threads held runs again with every thread let go from its link; and its menu is the Variables and Watches menu. What a
/// row asks for it raises, for the debugger to do.</summary>
public sealed class VariablesList : TreeList
{
    public VariablesList(VariablesTree tree)
    {
        Tree = tree;
        Classes.Add(StyleClasses.Tree);
        ItemsSource = tree.Rows;
        ReusedRows.Use(this, Row);
        // A value's members go on without end.
        Reach = TreeReach.OneLevel;
        TreeKeys.Attach<VariableNode>(this, node => IdeErrors.Observe(Toggle(node)), node =>
        {
            if (!node.IsQueryText || Editing)
            {
                return false;
            }
            TextOpened?.Invoke(this, node);
            return true;
        }, new ListActs
        {
            Copied = row => (row as VariableNode)?.Value,
            CopyTitle = DebuggingWords.CopyValue,
            // A double click and Enter open what has members and set what has none; a query's SQL opens its text.
            Open = () =>
            {
                if (Editing)
                {
                    return;
                }
                if (SelectedItem is VariableNode node && node.HasChildren)
                {
                    IdeErrors.Observe(Toggle(node));
                }
                else if (SelectedItem is VariableNode { IsQueryText: true } text)
                {
                    TextOpened?.Invoke(this, text);
                }
                else
                {
                    EditSelectedValue();
                }
            },
            Edit = () =>
            {
                if (!Editing && !EditSelectedValue() && SelectedItem is VariableNode { NoSetting: { } why })
                {
                    Refused?.Invoke(this, why);
                }
            },
            Remove = () =>
            {
                if (!Editing && SelectedItem is VariableNode { Role: VariableRole.Watch } watch)
                {
                    WatchRemoved?.Invoke(this, watch.Name);
                }
            },
        });
        // The menu is made again as the choice moves: each one made says as it closes.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == ContextMenuProperty && e.NewValue is ContextMenu menu)
            {
                menu.Closed += (_, _) => MenuClosed?.Invoke(this, EventArgs.Empty);
            }
        };
        ListMenus.Attach(this, Menu);
    }

    /// <summary>A row's menu closed, chosen from or not.</summary>
    public event EventHandler? MenuClosed;

    /// <summary>A query's SQL to open whole in a read-only editor tab (a double-click, Enter or its menu's Open in Editor).</summary>
    public event EventHandler<VariableNode>? TextOpened;

    /// <summary>Set Value's key pressed on a value that can't be set: why, as its menu's item says.</summary>
    public event EventHandler<Words>? Refused;

    /// <summary>The menu's item that opens a query's SQL in a tab.</summary>
    public static Words OpenInEditor => DebuggingWords.OpenInEditor;

    /// <summary>Opens or closes a row as a person does: a lazy row read keeps the choice, and the keys, on the row it read as.</summary>
    private async Task Toggle(VariableNode node)
    {
        bool chosen = SelectedItem == node;
        bool focused = IsKeyboardFocusWithin;
        await Tree.Toggle(node);
        if (node.ReadAs is { } read && chosen && Tree.Rows.Contains(read))
        {
            SelectedItem = read;
            if (focused)
            {
                Dispatcher.UIThread.Post(FocusRow, DispatcherPriority.Loaded);
            }
        }
    }

    public VariablesTree Tree { get; }

    /// <summary>An expression to evaluate once (false: Inspect), or to keep as a watch (true: Add to Watches).</summary>
    public event EventHandler<(string Expression, bool Watch)>? EvaluateRequested;

    /// <summary>A watch to stop watching.</summary>
    public event EventHandler<string>? WatchRemoved;

    /// <summary>Set Value: a row's new value typed in its place (a C# expression), Enter pressed.</summary>
    public event EventHandler<(VariableNode Node, string Value)>? SetValueRequested;

    /// <summary>Set Data Breakpoint, or Remove Data Breakpoint, chosen on a row.</summary>
    public event EventHandler<VariableNode>? DataBreakpointRequested;

    /// <summary>A row whose evaluation did not end with the other threads held, to run again with every thread let go: its
    /// link, or its menu's item, chosen.</summary>
    public event EventHandler<VariableNode>? RunWithThreadsRequested;

    /// <summary>A row's expression to pin to the line its value was read at (Pin to Line), or to let go where it is pinned
    /// there (<see cref="Pinned"/>), offered only where it is heard.</summary>
    public event EventHandler<VariableNode>? PinRequested;

    /// <summary>Mark Object on a row, or Unmark Object on a marked one; offered only where it is heard.</summary>
    public event EventHandler<VariableNode>? MarkRequested;

    public static Words ViewMemory => DebuggingWords.ViewMemory;

    /// <summary>Opens a live pointer's or reference's address in Memory, where the list offers it.</summary>
    public event EventHandler<(string Address, string? Expression)>? MemoryRequested;

    /// <summary>Why the debugger whose values the rows are reads no memory now; View Memory greys saying so.</summary>
    internal Func<Words?> MemoryWhyNot { get; set; } = () => Refusals.MemoryOfDotnet;

    /// <summary>When Did This Change? on a row: the recording goes back to where its value last changed; offered only where it is
    /// heard.</summary>
    public event EventHandler<VariableNode>? ChangeRequested;

    /// <summary>Why the program's recording says of no value when it changed; When Did This Change? greys saying so.</summary>
    internal Func<Words?> ChangeWhyNot { get; set; } = () => null;

    /// <summary>Whether a row's expression is pinned already to the line Pin to Line pins it to, the item then Unpin from Line.</summary>
    public Func<VariableNode, bool> Pinned { get; set; } = _ => false;

    /// <summary>Why the debugger whose values the rows are marks no object, where it cannot; Mark Object greys saying so.</summary>
    public Func<Words?> MarksWhyNot { get; set; } = () => null;

    /// <summary>Mark Object's title on a row: Unmark Object naming its mark where its object is marked.</summary>
    public static Words MarkTitle(VariableNode? node) => node?.Mark is { } mark ? ActionTitles.UnmarkObject(mark) : ActionTitles.MarkObject;

    /// <summary>Why Mark Object does nothing on the chosen row: none is, or its value is no object to mark; null on a marked row.</summary>
    public Words? WhyNotMark() => SelectedItem is not VariableNode node ? Refusals.NoValueChosen
        : node.Mark is not null ? null : MarksWhyNot() ?? node.NoExpression ?? (node.HasChildren ? null : Refusals.NoObjectToMark);

    /// <summary>Mark Object on the chosen row, or Unmark Object on a marked one, where it is heard.</summary>
    public void MarkChosen()
    {
        if (SelectedItem is VariableNode node && WhyNotMark() is null)
        {
            MarkRequested?.Invoke(this, node);
        }
    }

    /// <summary>What a row that needs another thread to run offers, as its link and its menu's item.</summary>
    public static Words RunWithThreads => DebuggingWords.RunWithThreads;

    /// <summary>What Set Data Breakpoint offers on a row, the debugger asked: the menu's item says so once it answers.</summary>
    public Func<VariableNode, Task<DataWatchOffer>>? DataWatch { get; set; }

    /// <summary>Whether a row's value is being typed over (Set Value), or its menu is open: the list is in use.</summary>
    public bool IsInUse => Tree.Rows.Any(r => r.IsEditing) || ContextMenu?.IsOpen == true;

    /// <summary>Starts typing over the selected row's value, as F2 does (Set Value).</summary>
    public bool EditSelectedValue()
    {
        if (SelectedItem is not VariableNode { Settable: not null } node)
        {
            return false;
        }
        node.IsEditing = true;
        return true;
    }

    /// <summary>Gives the keys to the chosen row, the first when none is chosen, as a person's click on it would.</summary>
    public void FocusRow() => ListKeys.Hold(this, chooseFirst: true, NavigationMethod.Directional);

    /// <summary>Shows rows read again in place of these (a value set changes what they say), those that were open opened
    /// again, and the row chosen chosen again, with the keys if the list had them.</summary>
    public async Task ShowAgain(IEnumerable<VariableNode> top)
    {
        string? chosen = SelectedItem is VariableNode node ? VariablesTree.PathOf(node) : null;
        bool focused = IsKeyboardFocusWithin;
        await Tree.ShowAgain(top);
        if (chosen is not null && Tree.Rows.FirstOrDefault(r => VariablesTree.PathOf(r) == chosen) is { } again)
        {
            SelectedItem = again;
        }
        if (focused)
        {
            Dispatcher.UIThread.Post(FocusRow, DispatcherPriority.Loaded);
        }
    }

    /// <summary>Whether a value is being typed in its row, which takes its own keys.</summary>
    private bool Editing => Tree.Rows.Any(r => r.IsEditing);

    /// <summary>The Variables and Watches menu: Set Value, Copy Value and Copy Name, Add to Watches, Inspect (the value
    /// evaluated on its own, to open), Pin to Line where it is heard, Remove Watch for a watch, and last Set Data Breakpoint (Remove Data Breakpoint on a
    /// member watched), greyed with why where it cannot be set. A query's SQL opens first.</summary>
    private IReadOnlyList<Control> Menu()
    {
        if (SelectedItem is not VariableNode node)
        {
            return [];
        }
        List<Control> items = node.IsQueryText ? [ListMenus.Open(OpenInEditor, () => TextOpened?.Invoke(this, node)), new Separator()] : [];
        items.AddRange(
        [
            ListMenus.Edit(DebuggingWords.SetValue, () => EditSelectedValue(), node.NoSetting),
            ListMenus.Item(SharedWords.CopyName, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, node.NameShown))),
            new Separator(),
            ListMenus.Item(DebuggingWords.AddToWatches, () => EvaluateRequested?.Invoke(this, (node.Expression!, true)), node.Role == VariableRole.Watch ? Refusals.WatchedAlready : node.NoExpression),
            ListMenus.Item(DebuggingWords.Inspect, () => EvaluateRequested?.Invoke(this, (node.Expression!, false)), node.NoExpression),
        ]);
        if (PinRequested is not null)
        {
            items.Add(ListMenus.Item(Pinned(node) ? ActionTitles.UnpinFromLine : ActionTitles.PinToLine, () => PinRequested?.Invoke(this, node), node.NoExpression));
        }
        if (MemoryRequested is not null)
        {
            items.Add(ListMenus.Item(ViewMemory, () => MemoryRequested?.Invoke(this, (node.MemoryReference!, node.Expression)),
                MemoryWhyNot() ?? (node.Captured ? Refusals.PastMemory : node.MemoryReference is null ? Refusals.NoMemoryReferred : null)));
        }
        if (ChangeRequested is not null)
        {
            items.Add(ListMenus.Keyed(ActionTitles.WhenChanged, AppActions.KeysIn(AppActions.WhenChanged), () => ChangeRequested?.Invoke(this, node),
                ChangeWhyNot() ?? (node.Recorded is null ? DebuggingWords.NoExpressionReaches : null)));
        }
        if (MarkRequested is not null)
        {
            items.Add(ListMenus.Keyed(MarkTitle(node), AppActions.KeysIn(AppActions.MarkObject), MarkChosen, WhyNotMark()));
        }
        if (node.NeedsThreads)
        {
            items.Add(new Separator());
            items.Add(ListMenus.Item(RunWithThreadsItem, () => RunWithThreadsRequested?.Invoke(this, node), node.NoExpression));
        }
        if (node.Role == VariableRole.Watch)
        {
            items.Add(new Separator());
            items.Add(ListMenus.Remove(DebuggingWords.RemoveWatch, () => WatchRemoved?.Invoke(this, node.Name)));
        }
        if (DataWatch is { } offer)
        {
            // Greyed until the debugger answers what can be done with the row.
            MenuItem watch = ListMenus.Item(DebuggingWords.SetDataBreakpoint, () => DataBreakpointRequested?.Invoke(this, node), Refusals.AskingDebugger);
            items.Add(new Separator());
            items.Add(watch);
            IdeErrors.Observe(Offer(watch, offer(node)));
            // Asked again each time the menu opens: the row may have been watched, or let go, since it was chosen.
            watch.AttachedToVisualTree += (_, _) => IdeErrors.Observe(Offer(watch, offer(node)));
        }
        return items;
    }

    /// <summary>A value's type in its row, which gives way before the value does, down to nothing; its full name its tip.</summary>
    private sealed class TypeWords : TextBlock, IGivesWayFirst
    {
        protected override Type StyleKeyOverride => typeof(TextBlock);

        public double LeastWidth => 0;

        public double LeavesFree => 0;
    }

    /// <summary>The menu's item for <see cref="RunWithThreads"/>.</summary>
    public static Words RunWithThreadsItem => DebuggingWords.RunWithThreadsItem;

    /// <summary>Shows on the menu's item what the debugger said can be done with the row: held until then, so a picture
    /// taken as the menu opens shows its answer.</summary>
    private static async Task Offer(MenuItem item, Task<DataWatchOffer> asked)
    {
        using IDisposable held = BackgroundWork.Scope();
        DataWatchOffer offered = await asked;
        ShownWords.Set(item, MenuItem.HeaderProperty, offered.Title);
        ListMenus.Grey(item, offered.WhyNot);
    }

    /// <summary>A row for whichever value the list hands its container: its chevron, its mark, name, type and value, and the
    /// field its value is typed over in (Set Value).</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<VariableNode>(node => IdeErrors.Observe(Toggle(node)));
        RowIcon icon = new() { Margin = new Thickness(0, 0, Gaps.Small, 0) };
        // In the icon's place, a colour's own.
        Border swatch = new() { Classes = { StyleClasses.Swatch }, Width = 12, Height = 12, Margin = new Thickness(Gaps.Hair, 0, Gaps.Normal, 0), VerticalAlignment = VerticalAlignment.Center };
        // In the icon's place, a member's kind as a badge marks it everywhere: a field apart from a property.
        Border badge = Tags.Kind(out TextBlock letter);
        badge.Margin = new Thickness(0, 0, Gaps.Small, 0);
        // A reader hears it by its name, never by the value or type after it.
        TextBlock name = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center });
        TypeWords type = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        type.Classes.Add(StyleClasses.Muted);
        TextBlock value = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 900 };
        // The marked object's label, after its value.
        Border mark = Tags.Of(null);
        mark.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        ValueField editor = new() { IsVisible = false };
        // Before the words saying why, which a narrow row cuts first.
        Button again = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = RunWithThreads, Margin = new Thickness(0, 0, Gaps.Normal, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        ShownWords.Set(again, ToolTip.TipProperty, DebuggingWords.RunWithThreadsTip);
        // Narrower than its row, the type gives way first, then the value, ending in an ellipsis.
        ShrinkingRow row = new()
        {
            Height = ListRow.Height,
            Children = { chevron, icon, swatch, badge, name, new TextBlock { Text = InlineValues.Between, VerticalAlignment = VerticalAlignment.Center }, type, again, value, mark, editor },
        };
        again.Click += (_, e) =>
        {
            if (row.DataContext is VariableNode { NeedsThreads: true, Expression: not null } node)
            {
                RunWithThreadsRequested?.Invoke(this, node);
                e.Handled = true;
            }
        };
        editor.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (row.DataContext is not VariableNode node)
            {
                return;
            }
            if (e.Key == Key.Enter)
            {
                SetValueRequested?.Invoke(this, (node, editor.Text ?? string.Empty));
                // The keys go back to the row, as the field they were in goes.
                FocusRow();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                node.IsEditing = false;
                FocusRow();
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        editor.LostFocus += (_, _) =>
        {
            if (row.DataContext is VariableNode node)
            {
                node.IsEditing = false;
            }
        };
        VariableNode? drawn = null;
        bool editing = false;
        string? valueColour = null;
        string? badgeColour = null;
        return row.Showing<VariableNode>(node =>
        {
            if (node != drawn)
            {
                drawn = node;
                editing = false;
                Draw(node);
            }
            chevron.IsOpen = node.IsExpanded;
            if (node.IsEditing != editing)
            {
                editing = node.IsEditing;
                editor.IsVisible = editing;
                value.IsVisible = type.IsVisible = !editing;
                again.IsVisible = !editing && node is { NeedsThreads: true, Expression: not null };
                if (editing)
                {
                    // It starts from the value as shown, all of it chosen, so typing replaces it and an arrow edits it.
                    editor.Text = node.Value;
                    Dispatcher.UIThread.Post(() =>
                    {
                        editor.Focus();
                        editor.SelectAll();
                    }, DispatcherPriority.Loaded);
                }
            }
        });

        void Draw(VariableNode node)
        {
            row.Margin = node.Indent;
            chevron.Expands = node.HasChildren;
            // Marks for what the debugger adds to a frame's values: a call's value, the exception stopped at, a query's SQL.
            icon.DataKey = node switch
            {
                { Role: VariableRole.Watch } => IconKeys.Evaluate,
                { IsReturnValue: true } => IconKeys.StepOut,
                { IsException: true } => IconKeys.Error,
                { IsQuerySql: true } => IconKeys.Database,
                _ => IconKeys.Variable,
            };
            Color? colour = node.Swatch;
            swatch.IsVisible = colour is not null;
            badge.IsVisible = colour is null && node.MemberKind is not null;
            icon.IsVisible = colour is null && !badge.IsVisible;
            swatch.Background = colour is { } shown ? new SolidColorBrush(shown) : null;
            string? kindColour = null;
            if (node.MemberKind is { } kind)
            {
                (letter.Text, kindColour) = KindBadges.Of(kind);
            }
            badge.Resource(Border.BackgroundProperty, ref badgeColour, kindColour);
            name.Text = node.NameShown;
            // A member only its own type reads stands back, so the property that reads it out reads first.
            name.Classes.Set(StyleClasses.Muted, node.NotPublic);
            // Its space after it a margin, as a line cut short drops the space it ends in.
            type.Text = node.TypeLabel.TrimEnd();
            type.Margin = node.TypeLabel.Length > 0 ? new Thickness(0, 0, Gaps.Tight, 0) : default;
            ShownWords.Set(type, ToolTip.TipProperty, node.TypeLabel.Length > 0 && node.Type is { } full ? Words.Code(node.InVisualBasic ? VisualBasicNames.Type(full) : full) : null);
            value.Text = node.Shown;
            value.Resource(TextBlock.ForegroundProperty, ref valueColour, node.Role == VariableRole.Error ? TokenKeys.Error : node.Changed ? TokenKeys.Debug_Changed : null);
            // A reader hears a value a step changed said so; any other row by its name, as the row's first words.
            ShownWords.Set(row, Avalonia.Automation.AutomationProperties.NameProperty, node.Changed ? DebuggingWords.ValueChangedSaid(node.NameShown) : null);
            Tags.WordsOf(mark).Text = node.Mark;
            mark.IsVisible = node.Mark is not null && node.Mark != node.Name;
            ShownWords.Set(value, ToolTip.TipProperty, node.Lines is { } lines ? Words.Verbatim(lines) : null);
            editor.IsVisible = false;
            value.IsVisible = type.IsVisible = true;
            again.IsVisible = node is { NeedsThreads: true, Expression: not null };
        }
    }
}
