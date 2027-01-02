using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Templates;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A dialog's buttons as a person sees them: each one's words centred in it, unless it reads as text (a link,
/// a crumb); a dialog's text buttons, the default among them, one height and one corner radius; the default button and
/// Cancel in the platform's order, the default rightmost on macOS and first elsewhere, a popup's as a dialog's; a plain
/// button and the default one lit under the pointer and deeper while pressed.
/// <see cref="Check"/> is the rule, which the tests that open the other dialogs (a refactoring's, Conflicts, a feed's)
/// hold their dialogs to as well.</summary>
[AboutMacOS]
public sealed class DialogButtonsTests : IDisposable
{
    /// <summary>The buttons that read as text, whose words stand at their left as a line of text's do.</summary>
    private static readonly string[] ReadAsText = [StyleClasses.Link, StyleClasses.Crumb, StyleClasses.StatusItem];

    private readonly string folder = TestFolders.Create("dialog-buttons-");
    private readonly string other = TestFolders.Create("dialog-buttons-other-");

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(other);
    }

    [AvaloniaFact]
    public void Every_dialog_has_its_buttons_words_centred_and_its_text_buttons_alike_with_the_default_where_Rider_puts_it() =>
        Cases.Each([CarriedThemes.Own, "Harbour", "Cubicle"], look =>
        {
            using DialogButtonsTests apart = new();
            apart.Every_dialog_under(look);
        });

    private void Every_dialog_under(string look)
    {
        using IDisposable worn = CarriedThemes.Wearing(look);
        // A solution, which Add Aspire Orchestration adds to; no C# language server, which no dialog here asks of.
        File.WriteAllText(Path.Combine(folder, "Dialogs.slnx"), "<Solution />\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.Perform(AppActions.About);
            Closed(Keyed(Opened<AboutDialog>(window)));

            SettingsDialog settings = Keyed(window.ShowSettings());
            Ui.Settle();
            Check(settings);
            settings.Page = SettingsDialog.KeymapPage;
            Ui.Settle();
            Ui.ChooseFromRowMenu(settings.KeymapList, settings.KeymapRow(AppActions.SplitRight), "Add Keyboard Shortcut");
            Ui.WaitFor(() => settings.OwnedWindows.OfType<KeyboardShortcutDialog>().Any(w => w.IsVisible), "the Keyboard Shortcut dialog");
            Stepped(Check(Keyed(settings.OwnedWindows.OfType<KeyboardShortcutDialog>().Single(w => w.IsVisible)))).Close();
            Ui.Settle();
            settings.Page = SettingsDialog.LiveTemplatesPage;
            Ui.Settle();
            Assert.True(settings.Templates.Choose("cw"), "The Live Templates page does not list cw");
            Ui.Click(settings.Templates.AvailabilityButton);
            Ui.WaitFor(() => settings.OwnedWindows.OfType<AvailabilityDialog>().Any(w => w.IsVisible), "the Availability configuration dialog");
            Stepped(Check(Keyed(settings.OwnedWindows.OfType<AvailabilityDialog>().Single(w => w.IsVisible)))).Close();
            Ui.Settle();
            Stepped(Check(settings)).Close();
            Ui.Settle();

            window.Perform(AppActions.NewSolution);
            NewProjectDialog solution = Keyed(Opened<NewProjectDialog>(window));
            Ui.WaitFor(() => solution.TemplatesRead.IsCompleted, "dotnet new's templates to be read", TimeSpan.FromMinutes(3));
            Closed(Keyed(solution));

            window.Perform(AppActions.EditConfigurations);
            Ui.Settle();
            Closed(Keyed(window.RunConfigurationsDialog ?? throw new Xunit.Sdk.XunitException("Edit Configurations opened no dialog")));

            window.Perform(AppActions.AttachToProcess);
            AttachToProcessDialog attach = Keyed(Opened<AttachToProcessDialog>(window));
            Ui.WaitFor(() => attach.Listed.IsCompleted, "Attach to Process to list the .NET programs");
            Closed(Keyed(attach));

            Closed(Keyed(window.ShowCloneRepository()));

            Assert.True(window.Perform(AppActions.AddAspireOrchestration), $"Add Aspire Orchestration could not run: {window.Status}");
            Closed(Keyed(Opened<Passenger.App.Aspire.AspireOrchestrationDialog>(window)));

            // A container run's question before replacing the person's containers, which no Undo brings back: Enter cancels (#3262).
            ConfirmDialog replace = Passenger.App.Containers.ReplaceContainersQuestion.Of("Compose: compose.yaml", "shop", ["shop-cache-1"]);
            Task<bool> replaced = replace.ShowDialog<bool>(window);
            Ui.Press(Check(Keyed(replace)), "ENTER");
            Assert.False(Ui.Await(replaced, "the replace question answered by Enter"), "Enter on the question before replacing containers Passenger did not make replaced them");
            ConfirmDialog unseen = Passenger.App.Containers.ReplaceContainersQuestion.OfUnseen("Compose: compose.yaml", "shop", Passenger.Core.Words.Verbatim("the engine is busy"));
            replaced = unseen.ShowDialog<bool>(window);
            Ui.Press(Check(Keyed(unseen)), "ENTER");
            Assert.False(Ui.Await(replaced, "the question of containers not seen answered by Enter"), "Enter on the question of containers the engine didn't tell of ran on");

            // A question with no default on purpose (a host key to trust) opens on what does not agree, lasting or not.
            foreach (bool lasting in new[] { true, false })
            {
                ConfirmDialog unasked = new(Passenger.App.Database.DatabaseWords.TrustHostKey, Passenger.App.Database.DatabaseWords.TrustHostKey, Passenger.App.Database.DatabaseWords.Trust)
                {
                    Lasting = lasting,
                    EnterAgrees = false,
                };
                Task<bool> agreed = unasked.ShowDialog<bool>(window);
                Ui.Press(Check(Keyed(unasked)), "ENTER");
                Assert.False(Ui.Await(agreed, "the question answered by Enter"), $"Enter as a question with no default opened agreed to it (lasting: {lasting})");
            }

            // A dialog reading what it shows as it opens holds the keys back until it has, then gives them to its list.
            TaskCompletionSource<IReadOnlyList<Passenger.Vcs.RemoteInfo>> remotes = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Passenger.App.Vcs.RemotesDialog reading = new(() => remotes.Task, _ => Task.CompletedTask, _ => Task.CompletedTask);
            Task shown = reading.ShowDialog(window);
            Ui.WaitFor(() => reading.IsVisible, "Manage Remotes to show");
            Assert.False(reading.FocusManager?.GetFocusedElement() is Visual early && !ReferenceEquals(early, reading) && ReferenceEquals(TopLevel.GetTopLevel(early), reading),
                "Manage Remotes gave the keys away before its remotes were read, where a key pressed as they land is caught by what they land on");
            Ui.Press(reading, "ENTER");
            Assert.True(reading.IsVisible, "Enter while Manage Remotes read its remotes answered it");
            remotes.SetResult([new Passenger.Vcs.RemoteInfo("origin", "https://example.invalid/shop.git")]);
            Ui.Settle();
            Closed(Keyed(reading));
            Ui.Await(shown, "Manage Remotes to close");

            // The Open Solution question, as another folder opens over the one open.
            window.Open(other);
            Ui.Settle();
            Closed(Keyed(window.Asking ?? throw new Xunit.Sdk.XunitException("Opening another folder over one open did not ask where")));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Holds a dialog as it opens to the one rule for its keys (#3394): in it, on what it names (a list's chosen
    /// row, its default button where its fields come filled, its Cancel where Enter must not agree), else its first field,
    /// else its default button, else its first tab stop, never an answer that agrees where it has no default; shown as a
    /// keyboard focus is (a field's accent edge, else the ring round them), so a person sees what Enter, Space and Tab act
    /// on. Returns it.</summary>
    public static T Keyed<T>(T dialog) where T : Window
    {
        Ui.WaitFor(() => dialog.IsVisible, "the dialog to show");
        string title = dialog.Title ?? dialog.GetType().Name;
        if (dialog.FocusManager?.GetFocusedElement() is not Control keys || ReferenceEquals(keys, dialog) || !ReferenceEquals(TopLevel.GetTopLevel(keys), dialog))
        {
            throw new Xunit.Sdk.XunitException($"{title} opens with the keys on nothing in it, so Enter, Space and Tab act on nothing the person sees");
        }
        string said = keys is Button button ? Name(button) : keys.GetType().Name;
        Button? chosen = dialog.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsDefault && b.IsEffectivelyVisible && b.IsEffectivelyEnabled);
        bool fields = dialog.GetVisualDescendants().OfType<TextBox>().Any(box => !box.IsReadOnly && box.IsEffectivelyVisible && box.IsEffectivelyEnabled);
        if (dialog is IdeWindow { FirstKeys: { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } named } && (named is ListBox { ItemCount: > 0 } || named is not ListBox && named.Focusable))
        {
            Assert.True(ReferenceEquals(keys, named) || named is ListBox list && ReferenceEquals(keys.FindAncestorOfType<ListBox>(), list),
                $"{title} opens with the keys on {said}, where it names {named.GetType().Name} to take them");
        }
        else if (fields)
        {
            Assert.True(keys is TextBox, $"{title} opens with the keys on {said}, where its first field takes them");
        }
        else if (chosen is not null)
        {
            Assert.True(ReferenceEquals(keys, chosen), $"{title} opens with the keys on {said}, where its default button takes them");
        }
        else
        {
            Assert.False(keys is Button { IsCancel: false } answer && answer.GetVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.FooterBar)),
                $"{title} has no default on purpose yet opens with the keys on {said}, an answer that agrees, so Enter agrees");
        }
        Assert.True(keys.Classes.Contains(":focus-visible") && (keys is TextBox or ComboBox || dialog.GetVisualDescendants().OfType<FocusRing>()
            .Any(ring => ring.IsEffectivelyVisible && ring.Brush is not null && ReferenceEquals(AdornerLayer.GetAdornedElement(ring), keys))),
            $"{title} opens with the keys on {said} but shows it as no keyboard focus does, so a person can't tell what Enter, Space and Tab act on");
        return dialog;
    }

    /// <summary>Holds a dialog's buttons to the rule: each one shown has its words (or icon) centred in it unless it
    /// reads as text; its text buttons (plain or the default) are one height and one corner radius; and the default
    /// button and Cancel, when it has both, stand in the platform's order. Holds its whole layout too: no words cut and
    /// nothing drawn over another, at its least width and at display scale 2 (LayoutFaults), and nothing to press, choose or
    /// type in without a name a screen reader says (HeardFaults). Returns the dialog.</summary>
    public static T Check<T>(T dialog) where T : Window
    {
        Ui.Settle();
        string title = dialog.Title ?? dialog.GetType().Name;
        LayoutFaults.Hold(dialog, title);
        List<string> unheard = HeardFaults.Of(dialog, title);
        Assert.True(unheard.Count == 0, string.Join("\n", unheard));
        Button[] shown = [.. dialog.GetVisualDescendants().OfType<Button>()
            .Where(b => b is not ToggleButton and not RepeatButton && b.IsEffectivelyVisible && b.Bounds.Width > 0 && b.Bounds.Height > 0)];
        foreach (Button button in shown.Where(b => !b.Classes.Any(ReadAsText.Contains)))
        {
            ContentPresenter presenter = button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
            if (presenter.Child is not { } content || content.DesiredSize.Width <= 0)
            {
                continue;
            }
            // Where its words are laid out: a text stretched across the button still draws them from its left.
            double left = presenter.Bounds.X + content.Bounds.X;
            double right = button.Bounds.Width - left - Math.Min(content.DesiredSize.Width, content.Bounds.Width);
            Assert.True(Math.Abs(left - right) <= 1.5,
                $"{Name(button)} in {title} has its words {left:0.#} px from its left edge and {right:0.#} px from its right: they are not centred in the button");
        }

        // A button that asks more before it acts ends in the one ellipsis, never three dots.
        Assert.False(title.Contains("...", StringComparison.Ordinal), $"The dialog's title '{title}' ends in three dots, where every label has the one ellipsis, '…'");
        foreach (Button button in shown.Where(b => b.Content is string words && words.Contains("...", StringComparison.Ordinal)))
        {
            Assert.Fail($"{Name(button)} in {title} has three dots, where every label has the one ellipsis, '…'");
        }

        Button[] text = [.. shown.Where(b => b.Content is string && b.Classes.Where(c => !c.StartsWith(':')).All(c => c == StyleClasses.Primary))];
        foreach (Button button in text.Skip(1))
        {
            Button first = text[0];
            Assert.True(Math.Abs(button.Bounds.Height - first.Bounds.Height) < 0.5 && button.CornerRadius == first.CornerRadius,
                $"In {title}, {Name(first)} is {first.Bounds.Height:0.#} px tall with corners of {first.CornerRadius.TopLeft} while {Name(button)} "
                + $"is {button.Bounds.Height:0.#} px with corners of {button.CornerRadius.TopLeft}: alike buttons beside each other differ");
        }

        if (shown.FirstOrDefault(b => b.IsDefault) is { } chosen && shown.FirstOrDefault(b => b.IsCancel && !b.IsDefault) is { } cancel)
        {
            InPlatformOrder(dialog, title, chosen, cancel);
        }
        else if (dialog is ConfirmDialog { Lasting: true } lasting && shown.FirstOrDefault(b => b.IsCancel) is { } kept)
        {
            // Cancel the default of what lasts past Undo, the action still where a dialog's action stands.
            Button action = shown.First(b => !b.IsCancel && b.Parent == kept.Parent);
            Assert.True(kept.IsDefault || !lasting.EnterAgrees, $"In {title}, what lasts past Undo is agreed to by Enter, where Cancel is its default");
            InPlatformOrder(dialog, title, action, kept);
        }

        // A plain button: its own ground (white in light) inside a field's edge, lit where the pointer is over it.
        foreach (Button button in text.Where(b => !b.Classes.Contains(StyleClasses.Primary) && b.IsEffectivelyEnabled))
        {
            Color plain = Token(dialog, button.IsPressed ? TokenKeys.ButtonPressed : button.IsPointerOver ? TokenKeys.ButtonHover : TokenKeys.Button);
            ContentPresenter frame = button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
            Assert.True(frame.Background is ISolidColorBrush ground && ground.Color == plain && frame.BorderThickness.Left > 0,
                $"In {title}, {Name(button)} is drawn on {(frame.Background as ISolidColorBrush)?.Color} with an edge of {frame.BorderThickness}, where Rider's plain button has its own ground and a field's edge");
        }

        // A default button that cannot be used looks disabled, not like the default it would be.
        Color accent = Token(dialog, TokenKeys.Accent);
        foreach (Button idle in shown.Where(b => (b.IsDefault || b.Classes.Contains(StyleClasses.Primary)) && !b.IsEffectivelyEnabled))
        {
            ContentPresenter frame = idle.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
            Assert.False(frame.Background is ISolidColorBrush ground && ground.Color == accent,
                $"In {title}, {Name(idle)} cannot be used now yet keeps the default button's accent, where Rider's looks disabled");
        }

        // The page is a tool window's ground; a list framed in it stands on the list's (Border.framed).
        Assert.True(dialog.Background is ISolidColorBrush page && page.Color == Token(dialog, TokenKeys.Panel),
            $"{title}'s page is not a tool window's ground, as every dialog's page is");
        // A dialog's buttons stand on its footer's bar, never straight on its page.
        foreach (StackPanel footer in dialog.GetVisualDescendants().OfType<StackPanel>().Where(s => s.Classes.Contains(StyleClasses.Footer) && s.IsEffectivelyVisible))
        {
            Assert.True(footer.GetVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.FooterBar)),
                $"{title}'s buttons ({string.Join(", ", footer.Children.OfType<Button>().Select(Name))}) stand on its page, not on the footer's bar every dialog has");
        }
        // The footer stands on the frame's ground, told from the page by shade, with no rule between them.
        foreach (Border bar in dialog.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains(StyleClasses.FooterBar) && b.IsEffectivelyVisible))
        {
            Assert.True(bar.BorderThickness == default && bar.Background is ISolidColorBrush ground && ground.Color == Token(dialog, TokenKeys.Frame),
                $"{title}'s footer is drawn on {(bar.Background as ISolidColorBrush)?.Color} with a rule of {bar.BorderThickness}, where a footer is the frame's ground and no rule");
        }
        Color editor = Token(dialog, TokenKeys.Editor_Background);
        double area = dialog.Bounds.Width * dialog.Bounds.Height;
        foreach (Border pane in dialog.GetVisualDescendants().OfType<Border>().Where(b => b.IsEffectivelyVisible && b.Background is ISolidColorBrush ground && ground.Color == editor
            && b.TemplatedParent is null && !b.Classes.Contains(StyleClasses.Framed) && b.FindAncestorOfType<Passenger.Editor.CodeEditor>() is null))
        {
            Assert.True(pane.Bounds.Width * pane.Bounds.Height < area / 3,
                $"{title} lays a third of its page on the editor's ground, where its page is the chrome");
        }

        // A label laid beside or over a field names it for a screen reader (FormRows), in its words alone, with no colon.
        foreach (Panel panel in dialog.GetVisualDescendants().OfType<Panel>().Where(p => p.IsEffectivelyVisible))
        {
            Control[] shownChildren = [.. panel.Children.Where(c => c.IsVisible)];
            for (int i = 0; i + 1 < shownChildren.Length; i++)
            {
                if (shownChildren[i] is not TextBlock { Text.Length: > 0 } label || Field(shownChildren[i + 1]) is not { } field
                    || label.Classes.Any(c => c == StyleClasses.Muted || c == StyleClasses.PaneTitle || c == StyleClasses.DialogTitle || c == StyleClasses.PageTitle || c == StyleClasses.HeroTitle))
                {
                    continue;
                }
                Assert.True(ReferenceEquals(Avalonia.Automation.AutomationProperties.GetLabeledBy(field), label) || Avalonia.Automation.AutomationProperties.GetName(field) == label.Text,
                    $"In {title}, the label '{label.Text}' stands beside or over a {field.GetType().Name} it does not name for a screen reader: make the row with FormRows.Of");
            }
        }
        // A question's rows of what it is about (FormRows.Asked): each label at its words' first line, the words wrapping whole.
        foreach (Grid row in dialog is ConfirmDialog or ChoiceDialog ? dialog.GetVisualDescendants().OfType<Grid>().Where(g => g.IsEffectivelyVisible) : [])
        {
            if (row.Children is [TextBlock name, TextBlock words] && ReferenceEquals(Avalonia.Automation.AutomationProperties.GetLabeledBy(words), name))
            {
                Assert.True(name.VerticalAlignment == Avalonia.Layout.VerticalAlignment.Top && words.TextWrapping == TextWrapping.Wrap && row.Parent is StackPanel { Spacing: FormRows.AskedBetween },
                    $"In {title}, the row '{name.Text}' of '{words.Text}' is laid out as no other question's: make the question's rows with FormRows.Asked");
            }
        }
        foreach (Control field in dialog.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is TextBox or ComboBox or NumericUpDown))
        {
            Assert.False(Avalonia.Automation.AutomationProperties.GetLabeledBy(field) is TextBlock { Text: { } words } && words.TrimEnd().EndsWith(':'),
                $"In {title}, a field's label '{(Avalonia.Automation.AutomationProperties.GetLabeledBy(field) as TextBlock)?.Text}' ends in a colon, where every form's label is its words alone");
        }

        // The drop-downs of a column (starting at one place) are one width, their right edges in line; an editable one is a field.
        foreach (IGrouping<double, ComboBox> column in dialog.GetVisualDescendants().OfType<ComboBox>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0 && !c.IsEditable)
            .GroupBy(c => Math.Round(c.TranslatePoint(default, dialog)!.Value.X)))
        {
            ComboBox first = column.First();
            ComboBox? other = column.FirstOrDefault(c => Math.Abs(c.Bounds.Width - first.Bounds.Width) >= 0.5);
            Assert.True(other is null, $"In {title}, drop-downs of one column are {first.Bounds.Width:0.#} and {other?.Bounds.Width:0.#} px wide, where a form's are one width");
        }

        // A choice's words stand whole, wrapped within the dialog where they need more than a line.
        foreach (TextBlock words in dialog.GetVisualDescendants().OfType<RadioButton>().Where(r => r.IsEffectivelyVisible)
            .SelectMany(r => r.GetVisualDescendants().OfType<TextBlock>()).Where(t => t.IsEffectivelyVisible && t.Bounds.Width >= 1 && t.Text is { Length: > 0 }))
        {
            double room = words.Bounds.Width - words.Padding.Left - words.Padding.Right;
            Rect laid = new(words.TranslatePoint(default, dialog)!.Value, words.Bounds.Size);
            Assert.True(words.TextLayout.Width <= room + 0.5 && words.TextLayout.TextLines.All(l => !l.HasCollapsed) && laid.Right <= dialog.Bounds.Width + 0.5,
                $"In {title}, the choice '{words.Text}' is cut to {room:0.#} px of its {words.TextLayout.Width:0.#}, where a choice's words wrap whole within the dialog");
        }

        // Don't ask again stands at the footer's left, beside the buttons.
        foreach (CheckBox ask in dialog.GetVisualDescendants().OfType<CheckBox>().Where(c => c.IsEffectivelyVisible && c.Content is string words
            && (words.StartsWith("Don't ask", StringComparison.Ordinal) || words.StartsWith("Do not ask", StringComparison.Ordinal))))
        {
            StackPanel? footer = ask.GetVisualParent() is DockPanel row
                ? row.Children.OfType<StackPanel>().FirstOrDefault(s => s.Classes.Contains(StyleClasses.Footer)) : null;
            Assert.True(footer is not null, $"In {title}, '{ask.Content}' is not in the footer's row beside the buttons, as Rider puts it");
            Rect box = new(ask.TranslatePoint(default, dialog)!.Value, ask.Bounds.Size);
            Rect buttons = new(footer!.TranslatePoint(default, dialog)!.Value, footer.Bounds.Size);
            Assert.True(box.Right <= buttons.Left && Math.Abs(box.Center.Y - buttons.Center.Y) < 1.5,
                $"In {title}, '{ask.Content}' is not at the footer's left, level with the buttons");
        }
        return dialog;
    }

    /// <summary>The field a label beside or over it would name: a text box, a drop-down or a number box, a BrowseRow's own
    /// field; null for anything else.</summary>
    private static Control? Field(Control control) => control switch
    {
        BrowseRow row => row.Field,
        TextBox or ComboBox or NumericUpDown => control,
        _ => null,
    };

    /// <summary>Settings' Cancel, a plain button, and OK, the default one, each drawn in its ground at rest, lit under a
    /// person's pointer and deeper while pressed, in Dark and Light: so a press shows, Apply's too, which leaves the dialog
    /// open.</summary>
    [AvaloniaFact]
    public void A_plain_button_and_the_default_one_are_drawn_lit_under_the_pointer_and_deeper_while_pressed()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            foreach (ThemeVariant variant in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
            {
                foreach ((string words, string rest, string over, string held) in ((string, string, string, string)[])[
                    ("Cancel", TokenKeys.Button, TokenKeys.ButtonHover, TokenKeys.ButtonPressed), ("OK", TokenKeys.Accent, TokenKeys.AccentHover, TokenKeys.AccentPressed)])
                {
                    SettingsDialog settings = window.ShowSettings();
                    settings.RequestedThemeVariant = variant;
                    Ui.Settle();
                    Button button = Shown(settings, words);
                    // Clear of its words and inside its edge and rounded corners.
                    Point ground = button.TranslatePoint(new Point(6, button.Bounds.Height / 2), settings)!.Value;
                    Color atRest = Ui.Pixel(settings, ground);
                    Ui.Hover(button);
                    Color underPointer = Ui.Pixel(settings, ground);
                    Color pressed = default;
                    Ui.ClickAcross(button, () =>
                    {
                        Ui.Settle();
                        pressed = Ui.Pixel(settings, ground);
                    });
                    string drawn = $"{words} in {variant} is drawn {atRest} at rest, {underPointer} under the pointer and {pressed} pressed";
                    Assert.True(atRest != underPointer && underPointer != pressed && pressed != atRest,
                        $"{drawn}: a person sees no change as the pointer comes over it or presses it");
                    Assert.True(atRest == Token(settings, rest) && underPointer == Token(settings, over) && pressed == Token(settings, held),
                        $"{drawn}, where its theme gives {Token(settings, rest)}, {Token(settings, over)} and {Token(settings, held)}");
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A popup's default button and Cancel stand as a dialog's do: Add .NET Exception Breakpoints' Add and the
    /// colour picker's Choose after Cancel on macOS, before it on Windows and Linux.</summary>
    [AvaloniaFact]
    public void A_popups_default_and_Cancel_stand_in_the_platforms_order_as_a_dialogs_do()
    {
        string palette = TestFolders.Write(folder, "Palette.cs", "class Palette\n{\n    static object Brand = Avalonia.Media.Color.FromRgb(0x33, 0x66, 0x99);\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.Run(window, AppActions.ViewBreakpoints);
            BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
            Ui.Click(breakpoints.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Add Breakpoint"));
            Ui.Choose(breakpoints.AddMenu, BreakpointsWindow.AddExceptions.English);
            InPlatformOrder(window, "Add .NET Exception Breakpoints", Shown(breakpoints, "Add"), Shown(breakpoints, "Cancel"));
            breakpoints.Close();
            Ui.Settle();

            window.OpenFile(palette);
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.Click(editor, Ui.Swatch(editor, "Avalonia.Media.Color.FromRgb"));
            Assert.True(window.PickingColour is not null, "A click on the swatch opened no colour picker");
            InPlatformOrder(window, "The colour picker", Shown(window, "Choose"), Shown(window, "Cancel"));
            Ui.Press(window, "ESCAPE");
            Assert.Null(window.PickingColour);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Holds a default button and Cancel to the platform's order: the default rightmost on macOS, first
    /// elsewhere; in a footer too narrow for them side by side, which stands them one under another, last or first.</summary>
    private static void InPlatformOrder(Visual within, string title, Button chosen, Button cancel)
    {
        Point chosenAt = chosen.TranslatePoint(default, within)!.Value;
        Point cancelAt = cancel.TranslatePoint(default, within)!.Value;
        bool after = Math.Abs(chosenAt.X - cancelAt.X) < 0.5 ? chosenAt.Y > cancelAt.Y : chosenAt.X > cancelAt.X;
        Assert.True(OperatingSystem.IsMacOS() ? after : !after,
            $"In {title}, {Name(chosen)} stands {(after ? "after" : "before")} {Name(cancel)}, where Rider puts the default "
            + (OperatingSystem.IsMacOS() ? "rightmost, after Cancel" : "first, before Cancel"));
    }

    /// <summary>The button shown with these words.</summary>
    private static Button Shown(Visual within, string words) =>
        within.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Content as string == words && b.IsEffectivelyVisible)
            ?? throw new Xunit.Sdk.XunitException($"No button '{words}' is shown");

    private static Color Token(Window dialog, string key) =>
        dialog.TryFindResource(key, dialog.ActualThemeVariant, out object? found) && found is ISolidColorBrush brush ? brush.Color : default;

    private static string Name(Button button) => button.Content is string words ? $"'{words}'" : ToolTip.GetTip(button) is string tip ? $"'{tip}'" : "a button";

    private static T Opened<T>(MainWindow window) where T : Window
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<T>().Any(w => w.IsVisible), typeof(T).Name);
        return window.OwnedWindows.OfType<T>().Single(w => w.IsVisible);
    }

    /// <summary>Holds the dialog to the rule, then closes it.</summary>
    private static void Closed(Window dialog)
    {
        Stepped(Check(dialog));
        dialog.Close();
        Ui.Settle();
    }

    /// <summary>Holds a dialog's row of buttons to the arrows: from each button that takes the keys, Right (Down where they
    /// stand one under another) gives them to the next as it stands on screen, round from the last to the first, and Left
    /// (Up) back, as by an arrow with the ring round it, pressing nothing. Returns the dialog.</summary>
    public static T Stepped<T>(T dialog) where T : Window
    {
        string title = dialog.Title ?? dialog.GetType().Name;
        StackPanel? row = dialog.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(s => s.Classes.Contains(StyleClasses.Footer) && s.IsEffectivelyVisible);
        Button[] stops = row is null ? [] : [.. row.Children.OfType<Button>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Focusable)];
        if (stops.Length < 2)
        {
            return dialog;
        }
        Point[] at = [.. stops.Select(b => b.TranslatePoint(default, dialog)!.Value)];
        bool across = at.All(p => Math.Abs(p.Y - at[0].Y) < 0.5);
        Button[] shown = [.. stops.Zip(at).OrderBy(s => across ? s.Second.X : s.Second.Y).Select(s => s.First)];
        string next = across ? "RIGHT" : "DOWN";
        string back = across ? "LEFT" : "UP";
        shown[0].Focus(Avalonia.Input.NavigationMethod.Tab);
        for (int i = 1; i <= shown.Length; i++)
        {
            Ui.Press(dialog, next);
            Button now = shown[i % shown.Length];
            Assert.True(ReferenceEquals(dialog.FocusManager?.GetFocusedElement(), now) && now.Classes.Contains(":focus-visible"),
                $"In {title}, {next} from {Name(shown[i - 1])} gave the keys to {dialog.FocusManager?.GetFocusedElement()}, not with its ring to {Name(now)}, the next button as they stand");
            Assert.True(dialog.IsVisible, $"In {title}, {next} pressed a button, where it only moves the keys");
        }
        Ui.Press(dialog, back);
        Assert.True(ReferenceEquals(dialog.FocusManager?.GetFocusedElement(), shown[^1]), $"In {title}, {back} from {Name(shown[0])} did not go round to {Name(shown[^1])}");
        return dialog;
    }
}
