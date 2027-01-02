using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App.Godot;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Inspector;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The properties pane's value editors over a stand-in for what holds the value, a game's answer held back as
/// long as a test needs: an item form's changes go one at a time, each made on what the one before left, whichever way
/// the person moved on, a field not yet left among them as Remove is pressed. No game runs: what reaches a game is held
/// by GodotValueFormsTests.</summary>
public sealed class GodotValueCellsTests
{
    /// <summary>What a form sends, each held until the test lets it land as the game's answer.</summary>
    private sealed class Sends
    {
        private readonly Queue<(object? Value, TaskCompletionSource<object?> Answer)> held = new();

        public List<object?> Sent { get; } = [];

        public int Waiting => held.Count;

        public Task<object?> SendAsync(object? value)
        {
            Sent.Add(value);
            TaskCompletionSource<object?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            held.Enqueue((value, answer));
            return answer.Task;
        }

        /// <summary>The first send held lands, the game holding what was sent.</summary>
        public void Land()
        {
            (object? value, TaskCompletionSource<object?> answer) = held.Dequeue();
            answer.SetResult(value);
        }

        /// <summary>The first send held is refused.</summary>
        public void Refuse(string why) => held.Dequeue().Answer.SetException(new LiveAppException(why));
    }

    private sealed class Tuner : IGodotTuner
    {
        public List<string> Said { get; } = [];

        public void Settled(long element)
        {
        }

        public void Keep(GodotTuned tuned, Control from)
        {
        }

        public void ShowPopup(Control popup, Control from)
        {
        }

        public void ClosePopup()
        {
        }

        public void Refuse(Words why) => Said.Add(why.English);
    }

    private static GodotItemsEditor Form(object? value, GodotHint hint, Sends sends, Tuner tuner, GodotType type = GodotType.Array)
    {
        GodotItemsEditor form = new("waves", type, value, hint, tuner, sends.SendAsync, () => { }, (_, _) => new Border());
        new Window { Width = 500, Height = 500, Content = form }.Show();
        Ui.Settle();
        return form;
    }

    private static readonly GodotHint Ints = new(GodotEditing.Items) { Element = GodotType.Int };

    private static GodotArray IntArray(params long[] items) => new(items.Cast<object?>()) { Element = GodotElement.Of(GodotType.Int) };

    /// <summary>A field typed into from the start, and Enter.</summary>
    private static void Type(TextBox field, string text)
    {
        Window window = (Window)TopLevel.GetTopLevel(field)!;
        Ui.WaitFor(() => field.IsEffectivelyVisible && field.Focus() && field.IsFocused, () => $"the field showing {field.Text} to take the keys");
        field.SelectAll();
        window.KeyTextInput(text);
        Ui.Press(window, "ENTER");
    }

    private static Button Remove(GodotItemsEditor form, string tip) =>
        form.GetVisualDescendants().OfType<Button>().First(b => Equals(ToolTip.GetTip(b), tip));

    /// <summary>Typed into a field that keeps the keys, Enter not pressed.</summary>
    private static void Hold(TextBox field, string text)
    {
        Ui.WaitFor(() => field.IsEffectivelyVisible && field.Focus() && field.IsFocused, () => $"the field showing {field.Text} to take the keys");
        field.SelectAll();
        ((Window)TopLevel.GetTopLevel(field)!).KeyTextInput(text);
    }

    /// <summary>A running game's value rows send each edit and removal for the row asked, in order, nothing typed
    /// lost.</summary>
    [AvaloniaFact]
    public void A_games_value_rows_send_each_edit_in_the_order_asked()
    {
        Flow.Step(nameof(What_is_typed_in_a_field_not_yet_left_goes_ahead_of_another_rows_Remove_and_is_not_lost),
            What_is_typed_in_a_field_not_yet_left_goes_ahead_of_another_rows_Remove_and_is_not_lost);
        OpenWindows.CloseAll();
        Flow.Step(nameof(An_edit_of_a_row_the_person_moved_past_is_sent_after_the_one_on_its_way),
            An_edit_of_a_row_the_person_moved_past_is_sent_after_the_one_on_its_way);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_removal_the_game_refuses_leaves_the_rows_and_what_waits_behind_it_acts_on_the_row_it_asked_for),
            A_removal_the_game_refuses_leaves_the_rows_and_what_waits_behind_it_acts_on_the_row_it_asked_for);
        OpenWindows.CloseAll();
        Flow.Step(nameof(An_item_moved_up_sends_the_list_with_it_and_the_one_above_swapped), An_item_moved_up_sends_the_list_with_it_and_the_one_above_swapped);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_move_pressed_as_the_change_before_it_lands_moves_the_item_as_changed), A_move_pressed_as_the_change_before_it_lands_moves_the_item_as_changed);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_picker_without_alpha_takes_none_typed), A_picker_without_alpha_takes_none_typed);
        Flow.Step(nameof(Enter_in_the_preview_of_what_Keep_writes_presses_the_button_with_the_keys_and_keeps_from_elsewhere), Enter_in_the_preview_of_what_Keep_writes_presses_the_button_with_the_keys_and_keeps_from_elsewhere);
    }

    /// <summary>A hex with an alpha, or Transparent, typed in the picker of a colour that takes none leaves the colour's alpha as it was;
    /// one that takes it has it (#4137).</summary>
    private void A_picker_without_alpha_takes_none_typed()
    {
        foreach ((bool alpha, string typed, byte was, byte kept) in ((bool, string, byte, byte)[])
            [(false, "#80112233", 255, 255), (false, "#8123", 255, 255), (false, "Transparent", 255, 255), (false, "#112233", 64, 64), (true, "#80112233", 255, 128)])
        {
            Passenger.App.Xaml.ColourPicker picker = new(new Passenger.Xaml.Features.Argb(was, 200, 40, 40), alpha: alpha);
            Window window = new() { Width = 500, Height = 500, Content = picker };
            window.Show();
            Ui.Settle();
            Hold(picker.GetVisualDescendants().OfType<TextBox>().Single(), typed);
            Assert.True(picker.Colour.A == kept && picker.Colour.R != 200, $"{typed} typed in a picker {(alpha ? "with" : "without")} alpha over one of {was} gave {picker.Colour}, not an alpha of {kept}");
            window.Close();
        }
    }

    /// <summary>Enter on Cancel writes nothing, on Keep and with the keys on no button keeps, once (#4148).</summary>
    private void Enter_in_the_preview_of_what_Keep_writes_presses_the_button_with_the_keys_and_keeps_from_elsewhere()
    {
        foreach ((string on, bool kept) in ((string, bool)[])[("Cancel", false), ("Keep", true), ("nothing", true)])
        {
            GodotKeepPreview preview = new(Words.Verbatim("Keep"), [(Words.Verbatim("main.tscn:3"), "speed = 1", "speed = 2")], [], null) { Focusable = true };
            List<bool> answered = [];
            preview.Done += (_, keep) => answered.Add(keep);
            Window window = new() { Width = 700, Height = 400, Content = preview };
            window.Show();
            Ui.Settle();
            Button cancel = preview.GetVisualDescendants().OfType<Button>().Single(b => b != preview.KeepButton);
            Avalonia.Input.InputElement takes = on switch { "Cancel" => cancel, "Keep" => preview.KeepButton, _ => preview };
            Ui.WaitFor(() => takes.Focus() && takes.IsFocused, $"{on} to have the keys");
            Ui.Press(window, "ENTER");
            Assert.True(answered.SequenceEqual([kept]), $"Enter with the keys on {on} answered [{string.Join(", ", answered)}], not {kept} once");
            window.Close();
        }
    }

    /// <summary>An item's arrow clicked, or Move Line Up pressed in its field, as the change before lands: the rows show what
    /// the game holds in the same controls, so the press is not lost, and the field goes with its item, keeping the keys.</summary>
    private void A_move_pressed_as_the_change_before_it_lands_moves_the_item_as_changed()
    {
        Sends sends = new();
        GodotItemsEditor form = Form(IntArray(1, 2, 3), Ints, sends, new Tuner());
        Window window = (Window)TopLevel.GetTopLevel(form)!;
        TextBox third = form.Fields[2];
        Type(third, "7");
        Button up = form.GetVisualDescendants().OfType<Button>().Where(b => Equals(ToolTip.GetTip(b), App.Settings.SettingsWords.MoveUp.Shown)).ElementAt(2);
        Ui.ClickAcross(up, sends.Land);
        Ui.WaitFor(() => sends.Waiting == 1, () => $"the arrow pressed as the change landed to move the item changed ({sends.Sent.Count} sent)");
        Assert.Equal([1L, 7L, 2L], Assert.IsType<GodotArray>(sends.Sent[^1]));
        sends.Land();
        Ui.WaitFor(() => form.Fields.Select(f => f.Text).SequenceEqual(["1", "7", "2"]), () => $"the rows to show the item moved ({string.Join(", ", form.Fields.Select(f => f.Text))})");
        Assert.True(form.Fields[1] == third, "The item's field was made again as it moved, so the keys in it would be lost");

        Type(third, "9");
        sends.Land();
        Ui.Press(window, Ui.Shortcut(Passenger.Editor.EditorActions.MoveLineUp));
        Ui.WaitFor(() => sends.Waiting == 1, () => $"Move Line Up pressed as the change landed to move the item changed ({sends.Sent.Count} sent)");
        Assert.Equal([9L, 1L, 2L], Assert.IsType<GodotArray>(sends.Sent[^1]));
        sends.Land();
        Ui.WaitFor(() => form.Fields.Select(f => f.Text).SequenceEqual(["9", "1", "2"]), () => $"the rows to show the item moved ({string.Join(", ", form.Fields.Select(f => f.Text))})");
        Assert.True(form.Fields[0] == third && third.IsFocused, "The field moved with its item did not keep the keys");
    }

    private void An_item_moved_up_sends_the_list_with_it_and_the_one_above_swapped()
    {
        Sends sends = new();
        GodotItemsEditor form = Form(IntArray(1, 2, 3), Ints, sends, new Tuner());
        Button[] ups = [.. form.GetVisualDescendants().OfType<Button>().Where(b => Equals(ToolTip.GetTip(b), App.Settings.SettingsWords.MoveUp.Shown))];
        Button[] downs = [.. form.GetVisualDescendants().OfType<Button>().Where(b => Equals(ToolTip.GetTip(b), App.Settings.SettingsWords.MoveDown.Shown))];
        Assert.True(ups.Length == 3 && !ups[0].IsEnabled && downs.Length == 3 && !downs[2].IsEnabled,
            $"The first item can be moved up, or the last down, or not each has its arrows ({ups.Length} up, {downs.Length} down)");

        Ui.Click(ups[2]);
        Ui.WaitFor(() => sends.Waiting == 1, () => $"the list to be sent with the last item moved up ({sends.Sent.Count} sent)");
        Assert.Equal([1L, 3L, 2L], Assert.IsType<GodotArray>(sends.Sent[0]));
        sends.Land();
        Ui.WaitFor(() => form.Fields.Count == 3 && form.Fields[1].Text == "3", () => $"the rows to show the item moved ({string.Join(", ", form.Fields.Select(f => f.Text))})");
    }

    private void What_is_typed_in_a_field_not_yet_left_goes_ahead_of_another_rows_Remove_and_is_not_lost()
    {
        Sends sends = new();
        GodotItemsEditor form = Form(IntArray(1, 2, 3), Ints, sends, new Tuner());
        Hold(form.Fields[0], "9");

        Ui.Click(Remove(form, "Remove item 2"));
        Ui.WaitFor(() => sends.Waiting == 1, () => $"the item typed to go first ({sends.Sent.Count} sent)");
        Assert.Equal([9L, 2L, 3L], Assert.IsType<GodotArray>(sends.Sent[0]));
        sends.Land();
        Ui.WaitFor(() => sends.Waiting == 1, () => $"Remove's turn, once the item typed landed ({sends.Sent.Count} sent)");
        Assert.Equal([9L, 2L], Assert.IsType<GodotArray>(sends.Sent[^1]));
        sends.Land();
        Ui.WaitFor(() => form.Fields.Count == 2, "the rows to show what the game holds");
        Assert.Equal("9", form.Fields[0].Text);
    }

    private void An_edit_of_a_row_the_person_moved_past_is_sent_after_the_one_on_its_way()
    {
        Sends sends = new();
        GodotItemsEditor form = Form(IntArray(1, 2), Ints, sends, new Tuner());
        TextBox second = form.Fields[1];
        Type(form.Fields[0], "7");
        Type(second, "8");
        Assert.True(sends.Sent.Count == 1, "The second edit went out over the first, still on its way");

        sends.Land();
        Ui.WaitFor(() => sends.Waiting == 1, () => $"the second edit's turn ({sends.Sent.Count} sent)");
        Assert.Equal([7L, 8L], Assert.IsType<GodotArray>(sends.Sent[^1]));
    }

    private void A_removal_the_game_refuses_leaves_the_rows_and_what_waits_behind_it_acts_on_the_row_it_asked_for()
    {
        Sends sends = new();
        Tuner tuner = new();
        GodotItemsEditor form = Form(IntArray(10, 20, 30), Ints, sends, tuner);
        Button first = Remove(form, "Remove item 0");
        Button last = Remove(form, "Remove item 2");

        Ui.Click(first);
        Ui.Click(last);
        sends.Refuse("the game said no");
        Ui.WaitFor(() => sends.Waiting == 1, () => $"the second removal's turn ({sends.Sent.Count} sent; {string.Join(", ", tuner.Said)})");
        Assert.Contains("waves was not set: the game said no", tuner.Said);
        Assert.Equal([10L, 20L], Assert.IsType<GodotArray>(sends.Sent[^1]));
    }

    /// <summary>Two properties a row is handed in turn, each set where it says.</summary>
    private sealed class Ranges : IGodotValues
    {
        private readonly List<GodotProperty> properties =
        [
            new("volume", GodotType.Float, GodotHints.Range, "0,10,1", 6, 5.0, "Main"),
            new("health", GodotType.Float, GodotHints.Range, "0,100,1", 6, 5.0, "Main"),
        ];

        public List<(string Name, object? Value)> Set { get; } = [];

        public GodotProperty? PropertyOf(long element, PropertyValue shown) => properties.FirstOrDefault(p => p.Name == shown.Name);

        public Words? WhyNotSet(long element, string name) => null;

        public Task SetValueAsync(long element, string name, object? value, bool settles)
        {
            Set.Add((name, value));
            return Task.CompletedTask;
        }

        public GodotTuned? TunedOf(long element, string name) => null;
    }
}
