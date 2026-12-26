using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App.AtSpi;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>What Orca is told of a text on Linux's accessibility bus in the place of Avalonia's own answers (<see cref="AccessibilityBus"/>): over the peers themselves, so
/// a move of Avalonia's version that has the bridge otherwise fails here and not at a person's screen reader.</summary>
public sealed class AccessibilityBusTests
{
    [Fact]
    public void Avalonias_bridge_to_the_accessibility_bus_is_as_ours_stand_on_it()
    {
        Assert.Null(AccessibilityBus.Install());
        Assert.True(AccessibilityBus.Stands, "Avalonia's own answers are asked still, so Orca hears nothing of the caret");
    }

    [AvaloniaFact]
    public async Task Orca_reads_the_editors_text_by_its_pieces_and_hears_what_a_key_changed_and_no_more()
    {
        const string Text = "alpha beta\nsecond \U0001F469\u200D\U0001F4BB line\n";
        string longer = Text + string.Concat(Enumerable.Repeat("a line of a long file\n", 50_000));
        EditorRig rig = new(longer);
        (BusText bus, List<string> told) = Heard(new AccessibleTextPeer(rig.Editor, rig.Editor.AccessibleText));
        await Flow.StepAsync("a place is read by its character, its word and its line", async () =>
        {
            Assert.Equal(("l", 1, 2), await bus.GetStringAtOffsetAsync(1, 0));
            Assert.Equal("beta", (await bus.GetStringAtOffsetAsync(7, 1)).Text.Trim());
            Assert.Equal("alpha beta", (await bus.GetStringAtOffsetAsync(7, 3)).Text.TrimEnd('\n'));
            Assert.Equal("\U0001F469\u200D\U0001F4BB", (await bus.GetStringAtOffsetAsync(18, 0)).Text);
            Assert.Equal("second", (await bus.GetTextAfterOffsetAsync(3, 5)).Text[..6]);
            Assert.Equal("alpha beta", (await bus.GetTextBeforeOffsetAsync(12, 5)).Text.TrimEnd('\n'));
        });
        await Flow.StepAsync("a long file is given by the piece", async () =>
        {
            Assert.Equal(longer.Length, bus.CharacterCount);
            Assert.Equal(BusText.MostRead, (await bus.GetTextAsync(0, -1)).Length);
        });
        await Flow.StepAsync("the caret, what is typed, deleted and chosen are told as they happen", async () =>
        {
            rig.PlaceCaret(0);
            told.Clear();
            rig.Press("RIGHT");
            Assert.Equal(["TextCaretMoved 1"], told);
            Assert.Equal(1, bus.CaretOffset);
            told.Clear();
            rig.Type("x");
            Assert.Equal(["TextChanged insert 1 1 x", "TextCaretMoved 2"], told);
            told.Clear();
            rig.Press("BACK_SPACE");
            Assert.Equal(["TextChanged delete 1 1 x", "TextCaretMoved 1"], told);
            told.Clear();
            rig.Press("shift RIGHT");
            Assert.Equal(["TextCaretMoved 2", "TextSelectionChanged"], told);
            Assert.Equal((1, 2), await bus.GetSelectionAsync(0));
        });
        await Flow.StepAsync("Orca puts the caret somewhere and chooses for the person", async () =>
        {
            Assert.True(await bus.SetCaretOffsetAsync(6));
            Assert.Equal(6, rig.Caret);
            Assert.True(await bus.SetSelectionAsync(0, 0, 5));
            Assert.Equal(1, await bus.GetNSelectionsAsync());
        });
        await Flow.StepAsync("a field that is there no more tells nothing", () =>
        {
            bus.End();
            told.Clear();
            rig.Type("y");
            Assert.Empty(told);
            return Task.CompletedTask;
        });
    }

    [AvaloniaFact]
    public void Of_a_row_written_anew_Orca_hears_the_letter_that_is_new()
    {
        EditorRig rig = new("app$ ech\nsecond\n");
        (_, List<string> told) = Heard(new AccessibleTextPeer(rig.Editor, rig.Editor.AccessibleText));
        rig.Editor.AccessibleText.Replace(new Passenger.Text.TextRange(0, 9), "app$ echo\n");
        Assert.Contains("TextChanged insert 8 1 o", told);
        Assert.DoesNotContain(told, line => line.StartsWith("TextChanged delete", StringComparison.Ordinal));
        told.Clear();
        rig.Editor.AccessibleText.Replace(new Passenger.Text.TextRange(0, 10), "app$ echo\n");
        Assert.DoesNotContain(told, line => line.StartsWith("TextChanged", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void A_key_costs_no_more_with_Orca_on_a_long_file_than_on_a_short_one()
    {
        List<(BusText Bus, List<string> Told)> heard = [];
        long small = EditorRig.KeyBytes(40, Reads), large = EditorRig.KeyBytes(40_000, Reads);
        Assert.All(heard, each => Assert.Contains("TextChanged insert", string.Join('|', each.Told), StringComparison.Ordinal));
        Assert.True(large - small < 8 * 1024, $"A key Orca hears allocated {large:N0} bytes on the UI thread in 40,000 lines against {small:N0} in 40: the text was read whole");

        void Reads(EditorRig rig) => heard.Add(Heard(new AccessibleTextPeer(rig.Editor, rig.Editor.AccessibleText)));
    }

    [AvaloniaFact]
    public async Task Orca_reads_a_text_box_and_of_a_password_its_marks_alone()
    {
        TextBox box = new() { Text = "one two" };
        (BusText bus, List<string> told) = Heard(ControlAutomationPeer.CreatePeerForElement(box));
        box.CaretIndex = 4;
        Assert.Contains("TextCaretMoved 4", told);
        Assert.Equal(("two", 4, 7), await bus.GetStringAtOffsetAsync(5, 1));
        told.Clear();
        box.Text = "one too";
        Assert.Contains("TextChanged delete 5 1 w", told);
        Assert.Contains("TextChanged insert 5 1 o", told);
        box.Text = "one\ntwo";
        Assert.Equal(("two", 4, 7), await bus.GetTextAfterOffsetAsync(1, 5));
        TextBox secret = new() { Text = "hidden", PasswordChar = '*' };
        (BusText marks, List<string> marked) = Heard(ControlAutomationPeer.CreatePeerForElement(secret));
        secret.Text = "hidden!";
        Assert.Equal("*******", await marks.GetTextAsync(0, -1));
        Assert.DoesNotContain(marked, line => line.Contains('!', StringComparison.Ordinal));
    }

    /// <summary>A field's answers with what is told of it, as the bus' signals would carry it.</summary>
    private static (BusText Bus, List<string> Told) Heard(AutomationPeer peer)
    {
        List<string> told = [];
        BusText bus = new(BusTexts.Of(peer)!, (what, detail, first, second, words) => told.Add(string.Join(' ', new[] { what, detail, what == "TextSelectionChanged" ? string.Empty : $"{first}", second > 0 ? $"{second}" : string.Empty, words ?? string.Empty }.Where(part => part.Length > 0))))
        {
            Placed = (place, _) => place, InWindow = (at, _) => at,
        };
        return (bus, told);
    }
}
