using System.Reflection;
using System.Threading.Channels;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.AtSpi;
using Passenger.Core;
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

    /// <summary>What leaves for the bus as Passenger tells a person something: Avalonia's bridge over a wire of the test's.</summary>
    [AvaloniaFact]
    public void Orca_is_told_once_and_how_soon_what_a_window_tells_a_person()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The accessibility bus is Linux's");
        Small window = new() { Width = 400, Height = 300, Content = new DockPanel() };
        window.Show();
        using (BusWire wire = BusWire.Stand(window))
        {
            Words done = Words.Verbatim("3 files changed"), failed = Words.Verbatim("the build failed");
            Announcer announcer = Announcer.Of(window) ?? throw new InvalidOperationException("the window tells nobody anything");
            // Met as Orca meets it, so that a bridge which announces its changed words by itself is on the wire too: then all would be said twice, and ours has to go.
            AccessibilityBus.MakeKnown(ControlAutomationPeer.CreatePeerForElement(window), ControlAutomationPeer.CreatePeerForElement(announcer.Region));
            announcer.Tell(done, Urgency.Polite);
            Ui.WaitFor(() => wire.Announced.Count > 0, "an announcement on the bus");
            announcer.Tell(failed, Urgency.Assertive);
            Ui.WaitFor(() => wire.Announced.Count > 1, "one that is urgent");
            Ui.Settle();
            Assert.Equal([(done.Shown, 1), (failed.Shown, 2)], wire.Announced);
            Assert.Contains(wire.Members, member => member == "PropertyChange");
        }
        window.Close();
    }

    private sealed class Small : IdeWindow;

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

/// <summary>The accessibility bus in the place of a real one: Avalonia's bridge with a window in it, and each message that leaves it. The bridge is internal to Avalonia, so it is put up by
/// its members' names, and one that has them otherwise fails here.</summary>
internal sealed class BusWire : IDisposable
{
    public const string Bridge = "Avalonia.FreeDesktop.AtSpi";

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly FieldInfo Known = typeof(AccessibilityBus).GetField("server", Any)!;

    private readonly Wire wire;

    private BusWire(Wire wire) => this.wire = wire;

    /// <summary>What was announced, and how soon it is to be said: 1 after what is being said, 2 at once.</summary>
    public IReadOnlyList<(string Words, int How)> Announced => [.. wire.Kept().Where(message => (string?)Of(message, "Member") == "Announcement").Select(message => (IReadOnlyList<object>)Of(message, "Body")!)
        .Select(body => ((string)Of(body[3], "Value")!, (int)body[1]))];

    /// <summary>The name of each signal and call that left.</summary>
    public IReadOnlyList<string?> Members => [.. wire.Kept().Select(message => (string?)Of(message, "Member"))];

    public static BusWire Stand(Window window)
    {
        Assembly bridge = Assembly.Load(Bridge);
        Type server = bridge.GetType(Bridge + ".AtSpiServer", throwOnError: true)!, connection = bridge.GetType("Avalonia.DBus.DBusConnection", throwOnError: true)!;
        object wire = DispatchProxy.Create(bridge.GetType("Avalonia.DBus.IDBusWireConnection", throwOnError: true)!, typeof(Wire)), made = Activator.CreateInstance(server, nonPublic: true)!;
        ((Wire)wire).Message = bridge.GetType("Avalonia.DBus.DBusMessage", throwOnError: true)!;
        Set("_a11yConnection", connection.GetConstructors(Any)[0].Invoke([wire, null]));
        Set("_appRoot", bridge.GetType(Bridge + ".ApplicationAtSpiNode", throwOnError: true)!.GetConstructors(Any)[0].Invoke([null]));
        Set("_syncContext", SynchronizationContext.Current);
        Set("_isEmbedded", true);
        server.GetMethod("AddWindow", Any)!.Invoke(made, [ControlAutomationPeer.CreatePeerForElement(window)]);
        Known.SetValue(null, made);
        return new BusWire((Wire)wire);

        void Set(string field, object? value) => (server.GetField(field, Any) ?? throw new MissingFieldException(server.Name, field)).SetValue(made, value);
    }

    public void Dispose() => Known.SetValue(null, null);

    private static object? Of(object from, string property) => from.GetType().GetProperty(property, Any)!.GetValue(from);

    /// <summary>The wire's far end, which nobody is at: what is sent is kept, and a question is never answered.</summary>
    internal class Wire : DispatchProxy
    {
        private readonly List<object> sent = [];

        public Type Message { get; set; } = typeof(object);

        public object[] Kept()
        {
            lock (sent)
            {
                return [.. sent];
            }
        }

        protected override object? Invoke(MethodInfo? asked, object?[]? with)
        {
            switch (asked!.Name)
            {
                case "SendAsync":
                    lock (sent)
                    {
                        sent.Add(with![0]!);
                    }
                    return Task.CompletedTask;
                case "SendWithReplyAsync":
                    object never = Activator.CreateInstance(typeof(TaskCompletionSource<>).MakeGenericType(Message))!;
                    return never.GetType().GetProperty("Task")!.GetValue(never);
                case "GetUniqueNameAsync":
                    return Task.FromResult<string?>(":1.1");
                case "get_ReceivingReader":
                    object nothing = typeof(Channel).GetMethod(nameof(Channel.CreateUnbounded), [])!.MakeGenericMethod(asked.ReturnType.GetGenericArguments()).Invoke(null, null)!;
                    return nothing.GetType().GetProperty("Reader")!.GetValue(nothing);
                default:
                    return asked.ReturnType == typeof(ValueTask) ? default(ValueTask) : null;
            }
        }
    }
}
