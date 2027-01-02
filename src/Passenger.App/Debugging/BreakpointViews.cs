using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.Debugging;

/// <summary>What a breakpoint does, as its popup and the Breakpoints window edit it: on or off, whether it stops, its
/// condition and hit count, and a message to log; for a line or method breakpoint, whether it is removed once hit, the
/// breakpoint it waits for, and whether it takes a snapshot in place of stopping, with what it reads and how many it takes;
/// for an exception breakpoint, "Suspend If", where the exception was thrown and where it is
/// handled. Enter submits, Escape gives up. A hit count the debugger cannot read, or a log message it would misread, is said
/// under its field as it is typed; the debugger refuses it in the same words.</summary>
public sealed class BreakpointProperties : UserControl
{
    /// <summary>What Wait for shows for a breakpoint that waits for none.</summary>
    public static Words WaitsForNone => DebuggingWords.WaitsForNone;

    private readonly CheckBox enabled = new() { [ShownWords.ContentProperty] = DebuggingWords.BreakpointEnabled };
    private readonly CheckBox suspend = new() { [ShownWords.ContentProperty] = DebuggingWords.SuspendExecution };
    private readonly CheckBox temporary = new() { [ShownWords.ContentProperty] = DebuggingWords.RemoveOnceHit };
    private readonly CheckBox snapshot = new() { [ShownWords.ContentProperty] = DebuggingWords.TakeSnapshot };
    private readonly ComboBox waitFor = new FormDropDown();
    private readonly Grid waitForRow;
    private readonly TextBox captures = Field(DebuggingWords.CapturesPlaceholder);
    private readonly TextBox limit = Field(Words.Verbatim($"{BreakpointHits.CaptureLimit}"));
    private readonly TextBlock limitProblem = new WrappingWords { IsVisible = false, Margin = new Thickness(0, Gaps.Small, 0, 0) };
    private readonly StackPanel snapshotFields;

    /// <summary>Whether a hit stops, as Suspend execution says while a snapshot point does not grey it (shown unchecked then).</summary>
    private bool suspends = true;

    /// <summary>The breakpoints Wait for offers, in its order: none first.</summary>
    private List<CodeBreakpoint?> waitChoices = [null];
    private readonly TextBox condition = Field(DebuggingWords.CSharpCondition);
    private readonly TextBox hitCount = Field(DebuggingWords.HitCountPlaceholder);
    private readonly TextBlock hitCountProblem = new WrappingWords { IsVisible = false, Margin = new Thickness(0, Gaps.Small, 0, 0) };
    private readonly TextBox log = Field(DebuggingWords.LogPlaceholder);
    private readonly TextBlock logProblem = new WrappingWords { IsVisible = false, Margin = new Thickness(0, Gaps.Small, 0, 0) };
    private readonly CheckBox thrownInUserCode = new() { [ShownWords.ContentProperty] = DebuggingWords.UserCode };
    private readonly CheckBox thrownInExternalCode = new() { [ShownWords.ContentProperty] = DebuggingWords.ExternalCode };
    private readonly CheckBox handledInUserCode = new() { [ShownWords.ContentProperty] = DebuggingWords.UserCode };
    private readonly CheckBox handledInExternalCode = new() { [ShownWords.ContentProperty] = DebuggingWords.ExternalCode };
    private readonly CheckBox unhandled = new() { [ShownWords.ContentProperty] = DebuggingWords.Unhandled };
    private readonly TextBlock inactive = new WrappingWords { IsVisible = false };

    /// <summary>What Suspend If's two rows come to together, as their boxes are ticked.</summary>
    private readonly TextBlock combined = new WrappingWords { Classes = { StyleClasses.Muted } };
    private readonly StackPanel suspendIf;

    public BreakpointProperties()
    {
        StackPanel fields = new()
        {
            Spacing = Gaps.Small,
            Children =
            {
                FormRows.Of(DebuggingWords.Condition, condition),
                new StackPanel { Children = { FormRows.Of(DebuggingWords.HitCount, hitCount), FormRows.Of(null, hitCountProblem) } },
                new StackPanel { Children = { FormRows.Of(DebuggingWords.LogMessage, log), FormRows.Of(null, logProblem) } },
                (waitForRow = FormRows.Of(DebuggingWords.WaitFor, waitFor)),
                (snapshotFields = new StackPanel
                {
                    Spacing = Gaps.Small,
                    Children =
                    {
                        FormRows.Of(DebuggingWords.AlsoRead, captures),
                        new StackPanel { Children = { FormRows.Of(DebuggingWords.SnapshotsAtMost, limit), FormRows.Of(null, limitProblem) } },
                    },
                }),
            },
        };
        ShownWords.Set(waitFor, ToolTip.TipProperty, DebuggingWords.WaitForTip);
        ShownWords.Set(snapshot, ToolTip.TipProperty, DebuggingWords.SnapshotTip);
        ShownWords.Set(limit, ToolTip.TipProperty, DebuggingWords.SnapshotLimitTip);
        hitCountProblem.Classes.Add(StyleClasses.Error);
        logProblem.Classes.Add(StyleClasses.Error);
        limitProblem.Classes.Add(StyleClasses.Error);
        TypedText.Hear(limit, CheckLimit);
        snapshot.IsCheckedChanged += (_, _) => ShowSnapshot();
        suspend.IsCheckedChanged += (_, _) =>
        {
            if (suspend.IsEnabled)
            {
                suspends = suspend.IsChecked == true;
            }
        };
        inactive.Classes.Add(StyleClasses.Error);
        TypedText.Hear(hitCount, CheckHitCount);
        TypedText.Hear(log, CheckLog);

        // The "Suspend If" panel: the exception breakpoint stops when one of each row holds.
        StackPanel scenarios = new()
        {
            Spacing = Gaps.Tight,
            Children =
            {
                FormRows.Of(DebuggingWords.ExceptionThrownIn, Row(thrownInUserCode, thrownInExternalCode)),
                FormRows.Of(DebuggingWords.ExceptionHandler, Row(handledInUserCode, handledInExternalCode, unhandled)),
            },
        };
        // Two forms, so the rows shown only for an exception breakpoint never widen the labels of every breakpoint's.
        FormRows.Scope(fields);
        FormRows.Scope(scenarios);
        foreach (CheckBox box in Scenarios)
        {
            box.IsCheckedChanged += (_, _) => CheckScenarios();
        }
        suspendIf = new StackPanel
        {
            Spacing = Gaps.Small,
            IsVisible = false,
            Children = { new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = DebuggingWords.SuspendIf }, scenarios, combined, inactive },
        };
        Content = new StackPanel
        {
            Spacing = Gaps.Normal,
            Children = { Row(enabled, suspend, temporary, snapshot), fields, suspendIf },
        };
        foreach (TextBox box in new[] { condition, hitCount, log, captures, limit })
        {
            box.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        }
    }

    public Breakpoint? Breakpoint { get; private set; }

    /// <summary>Enter in one of the fields: the changes are to stand.</summary>
    public event EventHandler? Submitted;

    /// <summary>Escape: the editing is over, the changes as they are.</summary>
    public event EventHandler? Dismissed;

    private CheckBox[] Scenarios => [thrownInUserCode, thrownInExternalCode, handledInUserCode, handledInExternalCode, unhandled];

    /// <summary>Whether the breakpoint shown is on, as its row turned it, what is typed in the fields left as it is.</summary>
    public void ShowEnabled(Breakpoint breakpoint) => enabled.IsChecked = breakpoint.Enabled;

    private static string Joined(SnapshotPoint snapshot) => string.Join("; ", snapshot.Expressions);

    /// <summary>A breakpoint's properties, Wait for offering every other line and method breakpoint of the store it may wait
    /// for.</summary>
    public void Show(Breakpoint breakpoint, BreakpointStore store)
    {
        Breakpoint = breakpoint;
        enabled.IsChecked = breakpoint.Enabled;
        suspends = breakpoint.Suspend;
        suspend.IsEnabled = true;
        suspend.IsChecked = breakpoint.Suspend;
        temporary.IsVisible = waitForRow.IsVisible = snapshot.IsVisible = breakpoint is CodeBreakpoint;
        snapshot.IsChecked = breakpoint is CodeBreakpoint { Snapshot: not null };
        captures.Text = breakpoint is CodeBreakpoint { Snapshot: { } taking } ? Joined(taking) : string.Empty;
        // A number typed in a field is written plain, as a person of any language types it.
        TypedText.Set(limit, breakpoint is CodeBreakpoint { Snapshot.Limit: int most } ? most.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty);
        CheckLimit();
        ShowSnapshot();
        if (breakpoint is CodeBreakpoint code)
        {
            temporary.IsChecked = code.Temporary;
            waitChoices = [null, .. store.All.Concat<CodeBreakpoint>(store.Methods).Where(b => b != code && BreakpointStore.CanWaitFor(code, b))];
            waitFor.ItemsSource = (object[])[.. DropDown.Choices([WaitsForNone]), .. waitChoices.Skip(1).Select(b => BreakpointStates.NameOf(b!, store).Shown)];
            waitFor.SelectedIndex = Math.Max(0, waitChoices.IndexOf(code.WaitsFor));
        }
        condition.Text = breakpoint.Condition ?? string.Empty;
        // A property breakpoint's condition reads the change it stops at, and XAML Binding Errors' the failed binding.
        ShownWords.Set(condition, TextBox.PlaceholderTextProperty, breakpoint switch
        {
            PropertyBreakpoint => DebuggingWords.PropertyCondition,
            BindingErrorBreakpoint => DebuggingWords.BindingCondition(BindingStop.Name),
            ScriptErrorBreakpoint => DebuggingWords.GDScriptCondition,
            LineBreakpoint line when Godot.GodotScriptAdapter.Takes(line.Path) => DebuggingWords.GDScriptCondition,
            _ => DebuggingWords.CSharpCondition,
        });
        ShownWords.Set(log, TextBox.PlaceholderTextProperty, breakpoint is BindingErrorBreakpoint ? DebuggingWords.BindingLogPlaceholder(BindingStop.Name) : DebuggingWords.LogPlaceholder);
        TypedText.Set(hitCount, breakpoint.HitCondition ?? string.Empty);
        TypedText.Set(log, breakpoint.LogMessage ?? string.Empty);
        CheckHitCount();
        CheckLog();
        suspendIf.IsVisible = breakpoint is ExceptionBreakpoint;
        if (breakpoint is ExceptionBreakpoint exception)
        {
            thrownInUserCode.IsChecked = exception.Scenarios.HasFlag(ExceptionScenarios.ThrownInUserCode);
            thrownInExternalCode.IsChecked = exception.Scenarios.HasFlag(ExceptionScenarios.ThrownInExternalCode);
            handledInUserCode.IsChecked = exception.Scenarios.HasFlag(ExceptionScenarios.HandledInUserCode);
            handledInExternalCode.IsChecked = exception.Scenarios.HasFlag(ExceptionScenarios.HandledInExternalCode);
            unhandled.IsChecked = exception.Scenarios.HasFlag(ExceptionScenarios.Unhandled);
        }
        CheckScenarios();
    }

    /// <summary>Writes the fields to the breakpoint, if they change anything.</summary>
    public void Apply(BreakpointStore store)
    {
        if (Breakpoint is not { } breakpoint)
        {
            return;
        }
        bool on = enabled.IsChecked == true;
        bool stops = suspends;
        string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
        if (on != breakpoint.Enabled || stops != breakpoint.Suspend || Blank(condition.Text)?.Trim() != breakpoint.Condition
            || Blank(hitCount.Text)?.Trim() != breakpoint.HitCondition || Blank(log.Text) != breakpoint.LogMessage)
        {
            store.Update(breakpoint, on, stops, condition.Text, hitCount.Text, log.Text);
        }
        // One it was to wait for that went meanwhile is waited for no more.
        if (breakpoint is CodeBreakpoint code)
        {
            CodeBreakpoint? waited = waitChoices.ElementAtOrDefault(waitFor.SelectedIndex);
            bool stands = waited switch
            {
                null => true,
                LineBreakpoint line => store.In(line.Path).Contains(line),
                MethodBreakpoint method => store.Methods.Contains(method),
                _ => false,
            };
            store.Arrange(code, temporary.IsChecked == true, stands && (waited is null || BreakpointStore.CanWaitFor(code, waited)) ? waited : null);
            // A blank limit is the default; one it can't read keeps the limit it had.
            int? most = string.IsNullOrWhiteSpace(limit.Text) ? null : Limit() ?? code.Snapshot?.Limit;
            // Left as it was shown, it keeps the expressions it was made of.
            IReadOnlyList<string> also = code.Snapshot is { } taking && captures.Text == Joined(taking) ? taking.Expressions
                : SnapshotPoint.Split(captures.Text, VisualBasicNames.IsFile((code as LineBreakpoint)?.Path ?? (code as MethodBreakpoint)?.Path));
            store.Capture(code, snapshot.IsChecked == true ? SnapshotPoint.Of(also, most) : null);
        }
        if (breakpoint is ExceptionBreakpoint exception)
        {
            store.SetScenarios(exception, Chosen());
        }
    }

    public void FocusCondition() => condition.Focus();

    /// <summary>The scenarios as their boxes are checked.</summary>
    private ExceptionScenarios Chosen() =>
        (thrownInUserCode.IsChecked == true ? ExceptionScenarios.ThrownInUserCode : 0)
        | (thrownInExternalCode.IsChecked == true ? ExceptionScenarios.ThrownInExternalCode : 0)
        | (handledInUserCode.IsChecked == true ? ExceptionScenarios.HandledInUserCode : 0)
        | (handledInExternalCode.IsChecked == true ? ExceptionScenarios.HandledInExternalCode : 0)
        | (unhandled.IsChecked == true ? ExceptionScenarios.Unhandled : 0);

    /// <summary>Says what the two rows' boxes come to together, both of which must hold, or that an exception breakpoint with
    /// no box of a row checked never stops.</summary>
    private void CheckScenarios()
    {
        Words? never = ExceptionBreakpoint.InactiveIn(Chosen());
        ShownWords.Set(inactive, TextBlock.TextProperty, never);
        inactive.IsVisible = never is not null;
        ShownWords.Set(combined, TextBlock.TextProperty, never is null ? Combined(Chosen()) : null);
        combined.IsVisible = never is null;
    }

    /// <summary>Where an exception breakpoint of these scenarios stops, as Suspend If's note says it.</summary>
    internal static Words Combined(ExceptionScenarios scenarios)
    {
        (string thrown, string handled) = Where(scenarios);
        return DebuggingWords.SuspendsWhere(thrown: thrown, handled: handled);
    }

    /// <summary>Where an exception breakpoint of these scenarios stops, as its words choose by it: where the exception is
    /// thrown, and where it is handled.</summary>
    internal static (string Thrown, string Handled) Where(ExceptionScenarios scenarios)
    {
        bool user = scenarios.HasFlag(ExceptionScenarios.ThrownInUserCode);
        bool external = scenarios.HasFlag(ExceptionScenarios.ThrownInExternalCode);
        string thrown = user && external ? "other" : user ? "user" : "external";
        string handled = (scenarios.HasFlag(ExceptionScenarios.HandledInUserCode), scenarios.HasFlag(ExceptionScenarios.HandledInExternalCode),
            scenarios.HasFlag(ExceptionScenarios.Unhandled)) switch
        {
            (true, false, false) => "user",
            (false, true, false) => "external",
            (false, false, true) => "unhandled",
            (true, true, false) => "handled",
            (true, false, true) => "userUnhandled",
            (false, true, true) => "externalUnhandled",
            _ => "other",
        };
        return (thrown, handled);
    }

    private void CheckHitCount()
    {
        Words? problem = string.IsNullOrWhiteSpace(hitCount.Text) ? null : BreakpointHits.Unreadable(hitCount.Text);
        ShownWords.Set(hitCountProblem, TextBlock.TextProperty, problem);
        hitCountProblem.IsVisible = problem is not null;
    }

    /// <summary>A snapshot point's fields shown while it takes snapshots, which never stop the program.</summary>
    private void ShowSnapshot()
    {
        bool taking = snapshot.IsChecked == true && snapshot.IsVisible;
        snapshotFields.IsVisible = taking;
        suspend.IsEnabled = !taking;
        suspend.IsChecked = !taking && suspends;
    }

    /// <summary>The number of snapshots asked for, null where the field is blank or names none it takes.</summary>
    private int? Limit() => int.TryParse(limit.Text?.Replace(",", string.Empty, StringComparison.Ordinal), System.Globalization.NumberStyles.None,
        System.Globalization.CultureInfo.InvariantCulture, out int most) && most is >= 1 and <= BreakpointHits.MostCaptures ? most : null;

    private void CheckLimit()
    {
        bool readable = string.IsNullOrWhiteSpace(limit.Text) || Limit() is not null;
        ShownWords.Set(limitProblem, TextBlock.TextProperty, readable ? null : DebuggingWords.SnapshotLimitProblem(BreakpointHits.MostCaptures));
        limitProblem.IsVisible = !readable;
    }

    private void CheckLog()
    {
        Words? misread = DisplayFormat.Misread(log.Text);
        ShownWords.Set(logProblem, TextBlock.TextProperty, misread);
        logProblem.IsVisible = misread is not null;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Submitted?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Dismissed?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
    }

    private static TextBox Field(Words watermark) => new() { [ShownWords.PlaceholderTextProperty] = watermark };

    /// <summary>Check boxes side by side, wrapping onto another line where the pane has no room for them all.</summary>
    private static WrapPanel Row(params Control[] controls)
    {
        WrapPanel row = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Group, LineSpacing = Gaps.Small };
        row.Children.AddRange(controls);
        return row;
    }
}

/// <summary>The popup on a breakpoint (a right-click on it, or Alt+F9): its place, its properties, and the
/// way to the Breakpoints window. The changes stand when it closes, however it closes.</summary>
public sealed class BreakpointPopup : UserControl
{
    public BreakpointPopup(CodeBreakpoint breakpoint, BreakpointStore store, Words? moreShortcut)
    {
        Properties.Show(breakpoint, store);
        Button remove = new() { [ShownWords.ContentProperty] = DebuggingWords.Remove };
        Button more = new() { [ShownWords.ContentProperty] = moreShortcut is null ? DebuggingWords.More : SharedWords.WithKeys(DebuggingWords.More, moreShortcut) };
        Button done = new() { [ShownWords.ContentProperty] = DebuggingWords.Done, Classes = { StyleClasses.Primary } };
        remove.Click += (_, _) =>
        {
            store.Remove(breakpoint);
            Closed?.Invoke(this, false);
        };
        more.Click += (_, _) => Close(store, more: true);
        done.Click += (_, _) => Close(store, more: false);
        Properties.Submitted += (_, _) => Close(store, more: false);
        Properties.Dismissed += (_, _) => Close(store, more: false);
        Control foot = DialogFooter.Row(DialogFooter.Listed(more, done), remove);
        Grid.SetRow(foot, 2);
        Content = new Border
        {
            Classes = { StyleClasses.Popup },
            Padding = PopupFrame.Inset,
            // Held to less height than it takes, the properties scroll, their buttons in sight.
            Child = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,*,Auto"),
                RowSpacing = Gaps.Wide,
                Children =
                {
                    new TextBlock { [ShownWords.TextProperty] = breakpoint.Named, Classes = { StyleClasses.PaneTitle } },
                    new ScrollViewer { Content = Properties, [Grid.RowProperty] = 1 },
                    foot,
                },
            },
        };
        Width = PopupFrame.Medium;
    }

    public BreakpointProperties Properties { get; } = new();

    /// <summary>The popup is done with, and whether the Breakpoints window is to open in its place.</summary>
    public event EventHandler<bool>? Closed;

    /// <summary>Applies the fields and closes: what a click outside it does too.</summary>
    public void Close(BreakpointStore store, bool more)
    {
        Properties.Apply(store);
        Closed?.Invoke(this, more);
    }
}

/// <summary>The Breakpoints window: the line breakpoints (XAML's among them) under ".NET Line Breakpoints", each beside its
/// line's code and marked as its line is, with why it won't stop where the debugger refused it, the method breakpoints under ".NET Method Breakpoints", the session's data breakpoints under "Data
/// Breakpoints", its property breakpoints under "Avalonia Property Breakpoints", the exception breakpoints under ".NET
/// Exception Breakpoints" ("Any exception" first), and in a folder of such files the binding errors' one under "XAML Binding
/// Errors" and GDScript's under "GDScript Errors", each turned on or off by its box, the chosen one's properties beside the
/// list. + adds a method breakpoint by its method's name, or an
/// exception breakpoint by its type, offering the exception types that match what is typed (Add .NET Exception
/// Breakpoints); − removes the chosen one. Double-click (or Go to Source) shows a line breakpoint's line, or the method a
/// method breakpoint was set at. Import and Export read and write the breakpoints as a file (<see cref="BreakpointFiles"/>).</summary>
public sealed class BreakpointsWindow : UserControl
{
    /// <summary>The words of the + menu's two kinds.</summary>
    public static Words AddMethod => DebuggingWords.AddMethodBreakpoint;

    public static Words AddExceptions => DebuggingWords.AddExceptionBreakpoints;

    private readonly BreakpointStore store;
    private readonly Func<Task<IReadOnlyList<string>>> exceptionTypes;

    /// <summary>A file's text as the person has it (an open file's in its editor), read off the window's thread.</summary>
    private readonly Func<string, Task<Passenger.Text.TextSnapshot?>> texts;

    /// <summary>How each breakpoint shows and what is said of it, as the gutter has it.</summary>
    private readonly Func<Breakpoint, BreakpointLook> look;

    /// <summary>Says at the top that every breakpoint is muted, with the way to unmute them.</summary>
    private readonly Banner muted = Banner.Wrapping();

    /// <summary>Why the debugger refused the chosen breakpoint, whole, as its row may cut it.</summary>
    private readonly TextBlock whyNot = new WrappingWords { Classes = { StyleClasses.Muted }, IsVisible = false };

    /// <summary>Shows each row's mark and words again, as the debugger or Mute changes them.</summary>
    private readonly List<Action> looks = [];

    /// <summary>Whether the folder has XAML files and GDScript files, whose breakpoints' groups are listed only then.</summary>
    private readonly (bool Xaml, bool Scripts) folderHas;
    private readonly ListBox list = new() { Classes = { StyleClasses.Tree } };
    private readonly BreakpointProperties properties = new();
    private readonly TextBlock title = new() { Classes = { StyleClasses.PaneTitle } };
    private readonly Button goTo = new() { [ShownWords.ContentProperty] = SharedWords.GoToSource };
    private readonly Button removeTool = ToolButtons.Of(IconKeys.Minimize, DebuggingWords.Remove);
    private readonly StackPanel chosenPane;
    private readonly StackPanel addPane;
    private readonly TextBox typed = SearchBox.Of(DebuggingWords.SearchExceptionTypes, DebuggingWords.ExceptionTypePlaceholder);
    private readonly ListBox found = new() { Classes = { StyleClasses.Tree }, Height = 210 };
    private readonly StackPanel methodPane;
    private readonly TextBox method = new() { [ShownWords.PlaceholderTextProperty] = DebuggingWords.MethodPlaceholder };
    private readonly Button add = ToolButtons.Of(IconKeys.Add, DebuggingWords.AddBreakpoint);
    private IReadOnlyList<string> known = [];

    /// <summary>The open folder, a place in which Copy writes from it.</summary>
    public string? Folder { get; init; }

    public BreakpointsWindow(BreakpointStore store, Breakpoint? chosen, Func<Task<IReadOnlyList<string>>> exceptionTypes, Func<string, Task<Passenger.Text.TextSnapshot?>> texts,
        (bool Xaml, bool Scripts) folderHas, Func<Breakpoint, BreakpointLook> look)
    {
        this.store = store;
        this.look = look;
        muted.Link(DebuggingWords.Unmute, () => store.SetMuted(false));
        this.exceptionTypes = exceptionTypes;
        this.texts = texts;
        this.folderHas = folderHas;
        Button done = new() { [ShownWords.ContentProperty] = DebuggingWords.Done, Classes = { StyleClasses.Primary } };
        Button import = new() { [ShownWords.ContentProperty] = DebuggingWords.Import };
        Button export = new() { [ShownWords.ContentProperty] = DebuggingWords.Export };
        ShownWords.Set(import, ToolTip.TipProperty, DebuggingWords.ImportTip);
        ShownWords.Set(export, ToolTip.TipProperty, DebuggingWords.ExportTip);
        import.Click += (_, _) =>
        {
            properties.Apply(store);
            ImportRequested?.Invoke(this, EventArgs.Empty);
        };
        export.Click += (_, _) =>
        {
            properties.Apply(store);
            ExportRequested?.Invoke(this, EventArgs.Empty);
        };
        add.Click += (_, _) => ShowAddMenu();
        removeTool.Click += (_, _) => RemoveChosen();
        goTo.Click += (_, _) => GoTo();
        done.Click += (_, _) => Close();
        list.SelectionChanged += (_, _) =>
        {
            properties.Apply(store);
            ShowChosen();
        };
        ListKeys.Act(list, new ListActs
        {
            Copied = row => (row as ListBoxItem)?.Tag switch
            {
                LineBreakpoint on => LinePlaces.WithLine(LinePlaces.OfFile(on.Path, Folder), on.Line),
                Breakpoint other => other.Named.Shown,
                _ => null,
            },
            Open = GoTo,
            Source = GoTo,
            Remove = () =>
            {
                if (Chosen is not null)
                {
                    RemoveChosen();
                }
            },
        });
        ToolWindows.ListMenus.Attach(list, () => Chosen is not { } breakpoint ? [] :
        [
            ToolWindows.ListMenus.Source(GoTo, breakpoint is LineBreakpoint or MethodBreakpoint { Path: not null } ? null : Refusals.BreakpointOnNoLine),
            ToolWindows.ListMenus.Item(breakpoint.Enabled ? DebuggingWords.Disable : DebuggingWords.Enable, () =>
            {
                // By its row's box, so the row, the pane and the store are told one way.
                if (list.SelectedItem is ListBoxItem { Content: ShrinkingRow row } && row.Children.OfType<CheckBox>().FirstOrDefault() is { } box)
                {
                    box.IsChecked = !breakpoint.Enabled;
                }
            }),
            ToolWindows.ListMenus.Remove(DebuggingWords.RemoveBreakpoint, RemoveChosen, Removable(breakpoint) ? null : Refusals.BreakpointKept),
        ]);
        // Escape closes it wherever the focus is in it, as a dialog's does.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && !e.Handled)
            {
                Close();
                e.Handled = true;
            }
        }, RoutingStrategies.Bubble);
        // The keys open on its chosen breakpoint, as the popups' rule gives them.
        KeysRule.SetFirstKeys(this, list);
        properties.Submitted += (_, _) => properties.Apply(store);
        properties.Dismissed += (_, _) => Close();

        // Add .NET Exception Breakpoints, in the window: the types that match what is typed, Enter adds the one chosen.
        TypedText.Hear(typed, ShowFound);
        typed.AddHandler(KeyDownEvent, OnTypedKeyDown, RoutingStrategies.Tunnel);
        ListKeys.Act(found, new ListActs { Open = AddChosenType });
        Button addType = new() { [ShownWords.ContentProperty] = DebuggingWords.Add, Classes = { StyleClasses.Primary } };
        addType.Click += (_, _) => AddChosenType();
        StackPanel answers = DialogFooter.Popup(addType, ShowChosen);
        answers.HorizontalAlignment = HorizontalAlignment.Right;

        // Add Method Breakpoint, in the window: Enter adds the method named.
        method.AddHandler(KeyDownEvent, OnMethodKeyDown, RoutingStrategies.Tunnel);
        Button addMethod = new() { [ShownWords.ContentProperty] = DebuggingWords.Add, Classes = { StyleClasses.Primary } };
        addMethod.Click += (_, _) => AddTypedMethod();
        StackPanel methodAnswers = DialogFooter.Popup(addMethod, ShowChosen);
        methodAnswers.HorizontalAlignment = HorizontalAlignment.Right;
        TextBlock methodNote = FormRows.Note();
        ShownWords.Set(methodNote, TextBlock.TextProperty, DebuggingWords.MethodNote);
        methodPane = new StackPanel
        {
            Spacing = Gaps.Normal,
            IsVisible = false,
            Children = { new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = DebuggingWords.AddMethodTitle }, method, methodNote, methodAnswers },
        };
        addPane = new StackPanel
        {
            Spacing = Gaps.Normal,
            IsVisible = false,
            Children =
            {
                new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = DebuggingWords.AddExceptionsTitle },
                typed,
                Framed(found),
                answers,
            },
        };
        chosenPane = new StackPanel { Spacing = Gaps.Wide, Children = { title, whyNot, properties } };

        // The list as wide as the chosen breakpoint's properties in a narrow window, at most 310.
        Grid body = new()
        {
            ColumnDefinitions = { new ColumnDefinition(1, GridUnitType.Star) { MaxWidth = 310 }, new ColumnDefinition(1, GridUnitType.Star) },
            ColumnSpacing = Gaps.Wide,
            Height = 340,
        };
        DockPanel listSide = new()
        {
            Children =
            {
                Docked(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Hair, Margin = new Thickness(0, 0, 0, Gaps.Tight), Children = { add, removeTool } }, Dock.Top),
                Framed(list),
            },
        };
        Grid.SetColumn(chosenPane, 1);
        Grid.SetColumn(addPane, 1);
        Grid.SetColumn(methodPane, 1);
        body.Children.Add(listSide);
        body.Children.Add(chosenPane);
        body.Children.Add(addPane);
        body.Children.Add(methodPane);
        Content = new Border
        {
            Classes = { StyleClasses.Popup },
            Padding = PopupFrame.Inset,
            Child = new StackPanel
            {
                Spacing = Gaps.Wide,
                Children =
                {
                    new TextBlock { [ShownWords.TextProperty] = DebuggingWords.Breakpoints, Classes = { StyleClasses.PaneTitle } },
                    muted,
                    body,
                    DialogFooter.Row(DialogFooter.Listed(goTo, done), DialogFooter.Listed(import, export)),
                },
            },
        };
        Width = PopupFrame.Widest;
        Fill(chosen);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        store.AnyChanged += ShowLooks;
        ShowLooks(null, e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        store.AnyChanged -= ShowLooks;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>The rows' marks and words, the chosen one's why and the notice of Mute, as they are now.</summary>
    private void ShowLooks(object? sender, EventArgs e)
    {
        muted.Say(store.Muted ? DebuggingWords.AllMuted : null);
        foreach (Action show in looks)
        {
            show();
        }
        ShowWhyNot();
    }

    private void ShowWhyNot()
    {
        BreakpointLook? chosen = Chosen is { } breakpoint ? look(breakpoint) : null;
        ShownWords.Set(whyNot, TextBlock.TextProperty, chosen is { Why: { } } refused ? refused.Said.Take(2).Aggregate(Clauses.Below) : null);
        whyNot.IsVisible = chosen?.Why is not null;
    }

    /// <summary>The window is done with: closed, or a line or method breakpoint's place to show.</summary>
    public event EventHandler<CodeBreakpoint?>? Closed;

    /// <summary>Import… was pressed: the breakpoints of a file the person picks are to be added.</summary>
    public event EventHandler? ImportRequested;

    /// <summary>Export… was pressed: the breakpoints are to be written to a file the person names.</summary>
    public event EventHandler? ExportRequested;

    /// <summary>The + menu while it is open, for a test to choose in.</summary>
    public ContextMenu? AddMenu { get; private set; }

    /// <summary>The breakpoints as they stand now listed again, the one chosen kept: after an import.</summary>
    public void Refill() => Fill(Chosen);

    public Breakpoint? Chosen => (list.SelectedItem as ListBoxItem)?.Tag as Breakpoint;

    /// <summary>The breakpoints as listed, line breakpoints first.</summary>
    public IReadOnlyList<Breakpoint> Listed => [.. list.Items.OfType<ListBoxItem>().Select(i => i.Tag).OfType<Breakpoint>()];

    /// <summary>The exception types Add .NET Exception Breakpoints offers for what is typed, while it is open.</summary>
    public IReadOnlyList<string> Offered => [.. found.Items.OfType<ListBoxItem>().Select(i => (string)i.Tag!)];

    /// <summary>Applies the chosen breakpoint's fields and closes.</summary>
    public void Close()
    {
        properties.Apply(store);
        Closed?.Invoke(this, null);
    }

    /// <summary>The + menu, of the kinds of breakpoint it adds.</summary>
    private void ShowAddMenu()
    {
        AddMenu?.Close();
        ContextMenu menu = new()
        {
            ItemsSource = (Control[])[ToolWindows.ListMenus.Item(AddMethod, ShowAddMethod), ToolWindows.ListMenus.Item(AddExceptions, ShowAdd)],
            Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedLeft,
        };
        AddMenu = menu;
        menu.Closed += (_, _) => AddMenu = AddMenu == menu ? null : AddMenu;
        menu.Open(add);
    }

    /// <summary>Opens Add Method Breakpoint.</summary>
    private void ShowAddMethod()
    {
        properties.Apply(store);
        chosenPane.IsVisible = false;
        addPane.IsVisible = false;
        methodPane.IsVisible = true;
        method.Text = string.Empty;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => method.Focus(), Avalonia.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Adds the method named, and shows its properties.</summary>
    private void AddTypedMethod()
    {
        if (method.Text is not { } text || text.Trim().Length == 0)
        {
            return;
        }
        MethodBreakpoint added = store.AddMethod(text);
        methodPane.IsVisible = false;
        Fill(added);
        ListKeys.Hold(list);
    }

    private void OnMethodKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddTypedMethod();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ShowChosen();
            ListKeys.Hold(list);
            e.Handled = true;
        }
    }

    /// <summary>Opens Add .NET Exception Breakpoints, the exception types read as it opens.</summary>
    private void ShowAdd()
    {
        properties.Apply(store);
        chosenPane.IsVisible = false;
        methodPane.IsVisible = false;
        addPane.IsVisible = true;
        TypedText.Set(typed, string.Empty);
        ShowFound();
        IdeErrors.Observe(LoadTypes());
        Avalonia.Threading.Dispatcher.UIThread.Post(() => typed.Focus(), Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private async Task LoadTypes()
    {
        // Held until the list shows them, so a screenshot taken as it opens shows them too.
        using IDisposable held = Core.BackgroundWork.Scope();
        known = await exceptionTypes();
        if (addPane.IsVisible)
        {
            ShowFound();
        }
    }

    private void ShowFound()
    {
        found.Items.Clear();
        foreach (string type in ExceptionTypes.Matching(known, typed.Text ?? string.Empty).Take(200))
        {
            string name = TypeNames.Short(type);
            string space = type.Length > name.Length && type.EndsWith(name, StringComparison.Ordinal) ? type[..(type.Length - name.Length - 1)] : string.Empty;
            found.Items.Add(new ListBoxItem
            {
                Tag = type,
                Content = new ShrinkingRow
                {
                    Spacing = Gaps.Small,
                    Children =
                    {
                        new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = space, Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            });
        }
        found.SelectedIndex = found.Items.Count > 0 ? 0 : -1;
    }

    /// <summary>Adds the type chosen in the list, or, with none there, the name as typed, and shows its properties.</summary>
    private void AddChosenType()
    {
        string? type = (found.SelectedItem as ListBoxItem)?.Tag as string ?? (typed.Text is { } text && text.Trim().Length > 0 ? text.Trim() : null);
        if (type is null)
        {
            return;
        }
        ExceptionBreakpoint added = store.AddException(type);
        addPane.IsVisible = false;
        Fill(added);
        ListKeys.Hold(list);
    }

    private void OnTypedKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                AddChosenType();
                e.Handled = true;
                break;
            case Key.Escape:
                ShowChosen();
                ListKeys.Hold(list);
                e.Handled = true;
                break;
            case Key.Up or Key.Down or Key.PageUp or Key.PageDown when ListKeys.Move(found, e):
                e.Handled = true;
                break;
        }
    }

    /// <summary>The chosen breakpoint's place and properties, or nothing with none chosen.</summary>
    private void ShowChosen()
    {
        addPane.IsVisible = false;
        methodPane.IsVisible = false;
        chosenPane.IsVisible = true;
        if (Chosen is { } breakpoint)
        {
            ShownWords.Set(title, TextBlock.TextProperty, BreakpointStates.NameOf(breakpoint, store));
            properties.Show(breakpoint, store);
            properties.IsVisible = true;
        }
        else
        {
            ShownWords.Set(title, TextBlock.TextProperty, null);
            properties.IsVisible = false;
        }
        ShowWhyNot();
        bool removable = Chosen is { } chosen && Removable(chosen);
        removeTool.IsEnabled = removable;
        goTo.IsEnabled = Chosen is LineBreakpoint or MethodBreakpoint { Path: not null };
    }

    /// <summary>Takes the chosen breakpoint out, the keys going on to the row chosen next where the list had them, as its
    /// rows are made again.</summary>
    private void RemoveChosen()
    {
        if (Chosen is { } breakpoint && Removable(breakpoint))
        {
            bool keyed = list.IsKeyboardFocusWithin;
            store.Remove(breakpoint);
            Fill(null);
            if (keyed)
            {
                ListKeys.Hold(list);
            }
        }
    }

    /// <summary>Every breakpoint but the folder's own three, "Any exception", XAML Binding Errors and GDScript Errors, turned off instead.</summary>
    private static bool Removable(Breakpoint breakpoint) => breakpoint is not (ExceptionBreakpoint { IsAny: true } or BindingErrorBreakpoint or ScriptErrorBreakpoint);

    private void GoTo()
    {
        if (Chosen is LineBreakpoint or MethodBreakpoint { Path: not null })
        {
            properties.Apply(store);
            Closed?.Invoke(this, (CodeBreakpoint)Chosen);
        }
    }

    private void Fill(Breakpoint? chosen)
    {
        list.Items.Clear();
        looks.Clear();
        read.Clear();
        List<LineBreakpoint> all = [.. store.All.OrderBy(b => Path.GetFileName(b.Path), StringComparer.OrdinalIgnoreCase).ThenBy(b => b.Line)];
        foreach ((Words group, List<LineBreakpoint> lines) in new[] { (DebuggingWords.LineGroup, all.Where(b => !Godot.GodotScriptAdapter.Takes(b.Path)).ToList()),
            (DebuggingWords.ScriptLineGroup, all.Where(b => Godot.GodotScriptAdapter.Takes(b.Path)).ToList()) })
        {
            if (lines.Count > 0)
            {
                list.Items.Add(Group(group));
                foreach (LineBreakpoint breakpoint in lines)
                {
                    list.Items.Add(Item(breakpoint));
                }
            }
        }
        if (store.Methods.Count > 0)
        {
            list.Items.Add(Group(DebuggingWords.MethodGroup));
            foreach (MethodBreakpoint breakpoint in store.Methods)
            {
                list.Items.Add(Item(breakpoint));
            }
        }
        if (store.Data.Count > 0)
        {
            list.Items.Add(Group(DebuggingWords.DataGroup));
            foreach (DataBreakpoint breakpoint in store.Data)
            {
                list.Items.Add(Item(breakpoint));
            }
        }
        if (store.Properties.Count > 0)
        {
            list.Items.Add(Group(DebuggingWords.PropertyGroup));
            foreach (PropertyBreakpoint breakpoint in store.Properties)
            {
                list.Items.Add(Item(breakpoint));
            }
        }
        list.Items.Add(Group(DebuggingWords.ExceptionGroup));
        foreach (ExceptionBreakpoint breakpoint in store.Exceptions)
        {
            list.Items.Add(Item(breakpoint));
        }
        if (folderHas.Xaml)
        {
            list.Items.Add(Group(DebuggingWords.BindingErrorGroup));
            list.Items.Add(Item(store.BindingErrors));
        }
        if (folderHas.Scripts)
        {
            list.Items.Add(Group(DebuggingWords.ScriptErrorGroup));
            list.Items.Add(Item(store.ScriptErrors));
        }
        list.SelectedItem = list.Items.OfType<ListBoxItem>().FirstOrDefault(i => chosen is not null && i.Tag == chosen) ?? list.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag is Breakpoint);
        ShowChosen();
    }

    /// <summary>A group's heading, one for each kind of breakpoint; it is never chosen.</summary>
    private static ListBoxItem Group(Words name)
    {
        TextBlock text = new() { Classes = { StyleClasses.Strong }, Margin = new Thickness(0, Gaps.Tight, 0, 0) };
        ShownWords.Set(text, TextBlock.TextProperty, name);
        // In the list's own colour rather than greyed, as no click or key chooses it.
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(TokenKeys.Text));
        return ListRow.HeadingItem(text);
    }

    private ListBoxItem Item(Breakpoint breakpoint)
    {
        CheckBox on = new() { IsChecked = breakpoint.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, Gaps.Tight, 0) };
        on.IsCheckedChanged += (_, _) =>
        {
            if (on.IsChecked != breakpoint.Enabled)
            {
                store.ToggleEnabled(breakpoint);
                if (Chosen == breakpoint)
                {
                    properties.ShowEnabled(breakpoint);
                }
            }
        };
        ShrinkingRow.SetKeepsWidth(on, true);
        TextBlock what = new() { Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center };
        ShownWords.Set(what, TextBlock.TextProperty, Kinds(breakpoint));
        // A line breakpoint's line's code, read as the window opens, so the row says what it stops at.
        TextBlock code = new() { Classes = { StyleClasses.Code, StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        if (breakpoint is LineBreakpoint line)
        {
            IdeErrors.Observe(ShowCode(code, line));
        }
        BreakpointMark mark = new();
        ShrinkingRow.SetKeepsWidth(mark, true);
        TextBlock why = new() { Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center };
        TextBlock place = new() { VerticalAlignment = VerticalAlignment.Center };
        // An exception's type as C# writes it, its full name in its tip.
        ShownWords.Set(place, TextBlock.TextProperty, breakpoint is ExceptionBreakpoint { Type: { } type } ? Words.Verbatim(TypeNames.Short(type)) : BreakpointStates.NameOf(breakpoint, store));
        if (breakpoint is ExceptionBreakpoint { Type: { } full })
        {
            ShownWords.Set(place, ToolTip.TipProperty, Words.Verbatim(full));
        }
        // Its code gives way first, then what it does, then why it won't stop, then its place, each cut at the row's edge.
        ShrinkingRow row = new() { Spacing = Gaps.Small, Children = { on, mark, place, why, what, code } };
        looks.Add(ShowLook);
        ShowLook();
        return new ListBoxItem { Tag = breakpoint, Content = row };

        void ShowLook()
        {
            BreakpointLook now = look(breakpoint);
            mark.Mark = now.Mark;
            ShownWords.Set(why, TextBlock.TextProperty, now.Why);
            why.IsVisible = now.Why is not null;
            ShownWords.Set(row, ToolTip.TipProperty, now.Said.Aggregate(Clauses.Below));
        }
    }

    /// <summary>The most of a line a row shows, which cuts the rest at its edge anyway.</summary>
    private const int LongestCode = 200;

    /// <summary>Each file's text the rows read their code from, read once as the window fills.</summary>
    private readonly Dictionary<string, Task<Passenger.Text.TextSnapshot?>> read = new(PathNames.Comparer);

    /// <summary>A line breakpoint's line's code in its row, once its file's text is read: none for a line the file lacks.</summary>
    private async Task ShowCode(TextBlock code, LineBreakpoint breakpoint)
    {
        // Held until the row shows it, so a picture taken as the window opens shows the code.
        using IDisposable held = BackgroundWork.Scope();
        if (!read.TryGetValue(breakpoint.Path, out Task<Passenger.Text.TextSnapshot?>? reading))
        {
            read[breakpoint.Path] = reading = texts(breakpoint.Path);
        }
        if (await reading is not { } text || breakpoint.Line >= text.LineCount)
        {
            return;
        }
        Passenger.Text.LineSpan line = text.GetLine(breakpoint.Line);
        code.Text = text.GetText(line.Start, Math.Min(line.Length, LongestCode)).Trim();
        code.IsVisible = code.Text.Length > 0;
    }

    /// <summary>The code each line breakpoint's row shows, in the list's order, as the window has read it.</summary>
    public IReadOnlyList<string> CodeShown => [.. list.Items.OfType<ListBoxItem>().Where(i => i.Tag is LineBreakpoint)
        .Select(i => ((ShrinkingRow)i.Content!).Children[^1] is TextBlock { IsVisible: true } code ? code.Text ?? string.Empty : string.Empty)];

    /// <summary>Every kind a breakpoint's row names: the exceptions an exception breakpoint takes first, then what a hit does
    /// (a snapshot, a message logged, going on), what it waits for (a condition, a hit count, another breakpoint) and whether
    /// it goes once hit; null for a plain one.</summary>
    internal static Words? Kinds(Breakpoint breakpoint)
    {
        CodeBreakpoint? code = breakpoint as CodeBreakpoint;
        Words?[] kinds =
        [
            // The exceptions an exception breakpoint takes, in Suspend If's words.
            breakpoint is ExceptionBreakpoint exception ? exception.Inactive is null ? Taken(exception.Scenarios) : DebuggingWords.RowInactive : null,
            code?.Snapshot is not null ? DebuggingWords.RowSnapshot : breakpoint.LogMessage is { } message ? DebuggingWords.RowLogs(message)
                : breakpoint.Suspend ? null : DebuggingWords.RowGoesOn,
            breakpoint.Condition is { } condition ? DebuggingWords.RowWhen(condition) : null,
            breakpoint.HitCondition is { } hits ? DebuggingWords.RowHits(hits) : null,
            code?.WaitsFor is { } waited ? DebuggingWords.RowAfter(waited.Location) : null,
            code is { Temporary: true } ? DebuggingWords.RowOnce : null,
        ];
        return kinds.OfType<Words>().Aggregate((Words?)null, (said, kind) => said is null ? kind : Clauses.Beside(said, kind));
    }

    /// <summary>The exceptions an exception breakpoint of these scenarios takes, as its row says them.</summary>
    private static Words Taken(ExceptionScenarios scenarios)
    {
        (string thrown, string handled) = BreakpointProperties.Where(scenarios);
        return DebuggingWords.RowExceptionsWhere(thrown: thrown, handled: handled);
    }

    private static Border Framed(Control content)
    {
        Border frame = new() { Classes = { StyleClasses.Framed }, Child = content };
        return frame;
    }

    private static Control Docked(Control control, Dock dock)
    {
        DockPanel.SetDock(control, dock);
        return control;
    }
}
