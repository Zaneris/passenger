using System.Globalization;

namespace Passenger.Tests.Forms;

/// <summary>What who reads the screen is told of a Windows Forms app off Windows (tests/FormsApp's Spoken): by the peers VoiceOver's and Orca's bridges ask, which a
/// stand-in asks here as they do, so no reader is started. What Windows itself says of the same controls, tests/Win32Asks' readers holds.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class FormsReadersTests
{
    [Fact]
    public async Task Who_reads_the_screen_hears_what_an_apps_controls_are_and_what_happens_in_them()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own readers ask Windows Forms itself");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("readers");
        await app.SaysAsync("spoken there");
        string there = string.Empty;
        await Flow.StepAsync("nothing is read until a reader asks", async () => Assert.Equal("nobody reads", await hands.OfDeskAsync("read")));
        await Flow.StepAsync("each control is told with its name, what it is, what it holds and how it stands", async () =>
        {
            there = await ListensUntilAsync("Button 'Save' with the keys");
            foreach (string said in new[]
                     {
                         "CheckBox 'Loud' Off", "RadioButton 'Small' On chosen", "RadioButton 'Large' Off", "Text 'Name:'", "Edit 'Name:' holds 'Ada'", "ComboBox 'Color:' holds 'Red' Collapsed",
                         "Slider 'Loudness' holds '7' help 'How loud it plays'", "MenuItem 'Things'",
                     })
            {
                Assert.Contains(said, there, StringComparison.Ordinal);
            }
        });
        await Flow.StepAsync("a password is told as one, and never what it is", () =>
        {
            Assert.Matches("Edit 'Password:' [^,]*secret", there);
            Assert.DoesNotContain("hidden", there, StringComparison.Ordinal);
            return Task.CompletedTask;
        });
        await Flow.StepAsync("a list of a thousand rows is told by those that show, each with its place among all", () =>
        {
            Assert.Contains("ListItem 'Fruit 1' 1 of 1000", there, StringComparison.Ordinal);
            Assert.DoesNotContain("'Fruit 500'", there, StringComparison.Ordinal);
            return Task.CompletedTask;
        });
        await Flow.StepAsync("what a person does is told as it happens", async () =>
        {
            await hands.OfDeskAsync("heard");
            await KeyAsync("Tab", "-");
            await HearsAsync("keys at Button 'Asks'");
            await KeyAsync("Tab", "-");
            await HearsAsync("keys at CheckBox 'Loud'");
            await KeyAsync("Space", "-");
            await app.SaysAsync("loud True");
            await HearsAsync("CheckBox 'Loud': On");
        });
        await Flow.StepAsync("a reader presses, chooses, writes and goes to a control in the person's place", async () =>
        {
            Assert.Equal("done", await hands.OfDeskAsync("reader press Save"));
            await app.SaysAsync("saved");
            Assert.Equal("done", await hands.OfDeskAsync("reader choose Large"));
            await app.SaysAsync("large True");
            Assert.Equal("done", await hands.OfDeskAsync("reader write Name: Grace"));
            await app.SaysAsync("name [Grace]");
            Assert.Equal("done", await hands.OfDeskAsync("reader open Color:"));
            await ListensUntilAsync("ListItem 'Green'");
            await KeyAsync("Down", "-");
            await app.SaysAsync("color Green");
            await HearsAsync("ComboBox 'Color:': Green");
            Assert.Equal("done", await hands.OfDeskAsync("reader shut Color:"));
            Assert.Equal("done", await hands.OfDeskAsync("reader focus Fruits:"));
            await HearsAsync("keys at ListItem 'Fruit 1'");
            await KeyAsync("Down", "-");
            await app.SaysAsync("fruit Fruit 1");
            await KeyAsync("Down", "-");
            await app.SaysAsync("fruit Fruit 2");
            await HearsAsync("keys at ListItem 'Fruit 2'");
        });
        await Flow.StepAsync("the keys stay at the row chosen as one is put in above it, though Windows' own caret doesn't go along", async () =>
        {
            await KeyAsync("F5", "-");
            await app.SaysAsync("fruit put in");
            Assert.DoesNotContain("keys at ListItem 'Fruit 1'", await FormsReadersTests.HearsAsync(hands, "keys at ListItem 'Fruit 2'"), StringComparison.Ordinal);
            Assert.Contains("ListItem 'Fruit 2' chosen 3 of 1001 with the keys", await hands.OfDeskAsync("listens"), StringComparison.Ordinal);
        });
        await Flow.StepAsync("a menu opened is heard, and each of its rows as the keys come to it", async () =>
        {
            Assert.Equal("done", await hands.OfDeskAsync("reader press Things"));
            await ListensUntilAsync("MenuItem 'Gone' off");
            await hands.OfDeskAsync("heard");
            await KeyAsync("Down", "-");
            await HearsAsync("'Open…'");
            await KeyAsync("Enter", "-");
            await app.SaysAsync("opened");
        });
        await Flow.StepAsync("a message box says its words with the button the keys are on", async () =>
        {
            await hands.OfDeskAsync("heard");
            Assert.Equal("done", await hands.OfDeskAsync("reader press Asks"));
            string way = string.Empty;
            await FormsWindowsTests.UntilAsync(async () => (way = await hands.OfDeskAsync("listens-up Yes")) != "nothing yet", "the box has no button with the keys");
            Assert.EndsWith(" in the window", way, StringComparison.Ordinal);
            string box = await ListensUntilAsync("help 'Keep the changes?'");
            Assert.Contains("Text 'Keep the changes?'", box, StringComparison.Ordinal);
            await KeyAsync("Enter", "-");
            await app.SaysAsync("answered Yes");
        });
        await Flow.StepAsync("a task dialog says its words and a link's note, and a reader opens its details and chooses", async () =>
        {
            Assert.Equal("done", await hands.OfDeskAsync("reader press Picks"));
            string box = await ListensUntilAsync("help 'By the sea Which way? There are two.'");
            Assert.Matches("Button 'More' [^,]*Collapsed", box);
            Assert.Equal("done", await hands.OfDeskAsync("reader press More"));
            box = await ListensUntilAsync("Text 'Both are open.'");
            Assert.Matches("Button 'Less' [^,]*Expanded", box);
            Assert.Equal("done", await hands.OfDeskAsync("reader press Right"));
            await app.SaysAsync("picked Right");
        });
        await Flow.StepAsync("a task dialog higher than the screen, scrolled to its end, stands as before once its details are closed", async () =>
        {
            await app.AskAsync("long-details");
            Assert.Equal("long details: opened, scrolled, closed as before", await app.SaysAsync("long details: "));
        });
        await Flow.StepAsync("a tree's node a reader passed on its way is let go of once it is taken out", async () =>
        {
            await app.AskAsync("readers-grow");
            await app.SaysAsync("grown");
            await ListensUntilAsync("TreeItem 'Faraway'");
            Assert.Equal("done", await hands.OfDeskAsync("reader focus Nearby"));
            await app.AskAsync("readers-cut");
            Assert.Equal("cut, gone", await app.SaysAsync("cut, "));
        });
        await Flow.StepAsync("what a reader does with a thing that is gone by then is done to no other", async () =>
        {
            await app.AskAsync("readers-more");
            await app.SaysAsync("items 3");
            await ListensUntilAsync("MenuItem 'Extra'");
            Assert.Equal("done", await hands.OfDeskAsync("reader-keeps press Extra"));
            await app.AskAsync("readers-fewer");
            await app.SaysAsync("items 2");
            Assert.Equal("done", await hands.OfDeskAsync("reader-kept"));
            Assert.Equal("done", await hands.OfDeskAsync("reader press Save"));
            List<string> before = [];
            await app.SaysAsync("saved", before);
            Assert.DoesNotContain(before, line => line.StartsWith("item ", StringComparison.Ordinal));
            Assert.Equal("done", await hands.OfDeskAsync("reader press Notes"));
            await app.SaysAsync("item Notes");
        });
        await Flow.StepAsync("an app that is busy is still told as it was read last, and does what a reader asked once it is free", async () =>
        {
            await app.AskAsync("busy");
            await app.SaysAsync("busy");
            Assert.Contains("CheckBox 'Loud' On", await hands.OfDeskAsync("listens"), StringComparison.Ordinal);
            Assert.Equal("done", await hands.OfDeskAsync("reader press Save"));
            Assert.Contains("CheckBox 'Loud' On", await hands.OfDeskAsync("listens"), StringComparison.Ordinal);
            await app.AskAsync("free");
            List<string> before = [];
            await app.SaysAsync("saved", before);
            Assert.DoesNotContain(before, line => line.StartsWith("changed", StringComparison.Ordinal));
        });
        await Flow.StepAsync("once the reader has gone nothing is read or kept, and one that comes again hears all", async () =>
        {
            Assert.Equal("done", await hands.OfDeskAsync("reader-goes"));
            await FormsWindowsTests.UntilAsync(async () => await hands.OfDeskAsync("read") == "nobody reads", "an app is read on after its reader has gone");
            await ListensUntilAsync("Button 'Save'");
        });
        await Flow.StepAsync("a control whose own words throw was told without them, and the app goes on", async () =>
        {
            await app.AskAsync("close");
            Assert.Equal(0, await app.EndsAsync());
        });

        Task KeyAsync(string key, string types) => FormsReadersTests.KeyAsync(hands, key, types);

        Task<string> ListensUntilAsync(string part) => FormsReadersTests.ListensUntilAsync(hands, part);

        Task HearsAsync(string part) => FormsReadersTests.HearsAsync(hands, part);
    }

    /// <summary>A Mac writes them with its own signs, by the keys that do it there: Command for Control, but where the layer lets Control itself through.</summary>
    [Fact]
    public async Task A_menus_keys_are_drawn_whole_and_told_as_the_system_writes_them()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows Forms draws and tells them itself there");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("menu-keys");
        List<string> drawn = [];
        string last = await app.SaysAsync("keys drawn", drawn);
        // Keys' own converter is the program's to ask, which may read its text again.
        Assert.EndsWith("Keys says Ctrl+N", last, StringComparison.Ordinal);
        (string Item, string Mac, string Else)[] keys =
        [
            ("New", "⌘N", "Ctrl+N"), ("Save all", "⇧⌘S", "Ctrl+Shift+S"), ("Settings", "⌥⌘,", "Ctrl+Alt+Oemcomma"), ("Refresh", "F5", "F5"), ("Next page", "⌃⇥", "Ctrl+Tab"), ("Clear", "⌘⌦", "Ctrl+Del"),
            ("Own", "Ctrl+Own", "Ctrl+Own"),
        ];
        bool isMac = OperatingSystem.IsMacOS();
        Assert.Equal(keys.Select(each => $"keys of {each.Item}: {(isMac ? each.Mac : each.Else)} whole"), drawn.Where(line => line.StartsWith("keys of ", StringComparison.Ordinal)));
        foreach ((string item, string mac, string other) in keys)
        {
            // Avalonia tells a Mac of no keys, so they are in the help there.
            await ListensUntilAsync(hands, isMac ? $"MenuItem '{item}' help '{mac}'" : $"MenuItem '{item}' by {other}");
        }
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    /// <summary>Of thousands of rows those that show are read, and no more: to read a grid's hidden ones held an app for half a minute.</summary>
    [Fact]
    public async Task Who_reads_the_screen_hears_the_rows_that_show_of_a_long_list_a_grid_and_a_tree_and_where_the_keys_are()
    {
        const string Unread = "4000'";
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own readers ask Windows Forms itself");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await app.AskAsync("many");
        await app.SaysAsync("many there");
        await Flow.StepAsync("a list in columns is told by the rows that show, each with its place, and its ticks", async () =>
        {
            string there = await ListensUntilAsync(hands, "TabItem 'Lists' chosen");
            Assert.Contains("ListItem 'Good 1' 1 of 5000 [Text 'Good 1', Text '1']", there, StringComparison.Ordinal);
            Assert.DoesNotContain(Unread, there, StringComparison.Ordinal);
            Assert.Contains("ListItem 'One' On", there, StringComparison.Ordinal);
            Assert.Contains("ListItem 'Two' Off", there, StringComparison.Ordinal);
            // What the bridge to Orca needs to tell of a page at all.
            Assert.Equal(OperatingSystem.IsLinux(), there.Contains("Tab '' [TabItem 'Lists'", StringComparison.Ordinal));
        });
        await Flow.StepAsync("the keys are heard from row to row, and a tick as it is made", async () =>
        {
            await KeyAsync(hands, "Tab", "-");
            await HearsAsync(hands, "keys at ListItem 'Good 1'");
            await KeyAsync(hands, "Down", "-");
            await HearsAsync(hands, "keys at ListItem 'Good 2'");
            await KeyAsync(hands, "End", "-");
            await HearsAsync(hands, "keys at ListItem 'Good 5000'");
            await KeyAsync(hands, "Tab", "-");
            await HearsAsync(hands, "keys at ListItem 'One'");
            await KeyAsync(hands, "Space", "-");
            await HearsAsync(hands, "ListItem 'One': Off");
            Assert.Equal("done", await hands.OfDeskAsync("reader press Two"));
            await HearsAsync(hands, "ListItem 'Two': On");
        });
        await Flow.StepAsync("a tab chosen is heard, and the words of a label that are to be", async () =>
        {
            Assert.Equal("done", await hands.OfDeskAsync("reader choose Grid"));
            await app.SaysAsync("tab Grid");
            string heard = await HearsAsync(hands, "keys at DataItem 'Item 1, Name Row 1");
            Assert.Contains("Grid chosen", heard, StringComparison.Ordinal);
            string there = await ListensUntilAsync(hands, "DataItem 'Item 1, ");
            Assert.DoesNotContain(Unread, there, StringComparison.Ordinal);
        });
        await Flow.StepAsync("a grid's cells are heard as the keys go through them, and one that is ticked", async () =>
        {
            await KeyAsync(hands, "PageDown", "-");
            await KeyAsync(hands, "PageDown", "-");
            await KeyAsync(hands, "Right", "-");
            await HearsAsync(hands, "keys at CheckBox 'Sold Row ");
            await KeyAsync(hands, "Space", "-");
            await app.SaysAsync("sold True");
            await HearsAsync(hands, ": On");
            await app.AskAsync("told");
            int told = int.Parse((await app.SaysAsync("told "))["told ".Length..], CultureInfo.InvariantCulture);
            Assert.True(told is > 0 and < 100, $"{told} of the grid's 5000 rows were read, where some 25 were ever in view");
        });
        await Flow.StepAsync("a tree is told by the nodes that show", async () =>
        {
            Assert.Equal("done", await hands.OfDeskAsync("reader choose Tree"));
            await app.SaysAsync("tab Tree");
            await HearsAsync(hands, "keys at TreeItem 'World'");
            string there = await ListensUntilAsync(hands, "TreeItem 'Place 1'");
            Assert.DoesNotContain(Unread, there, StringComparison.Ordinal);
            await KeyAsync(hands, "End", "-");
            await HearsAsync(hands, "keys at TreeItem 'Place 5000'");
            Assert.DoesNotContain("'Place 1'", await ListensUntilAsync(hands, "TreeItem 'World'"), StringComparison.Ordinal);
        });
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());
    }

    private static Task KeyAsync(UnseenHands hands, string key, string types) => hands.HeldAsync(key, types, "None");

    private static async Task<string> ListensUntilAsync(UnseenHands hands, string part)
    {
        string last = string.Empty;
        await FormsWindowsTests.UntilAsync(async () => (last = await hands.OfDeskAsync("listens")).Contains(part, StringComparison.Ordinal), () => $"nobody is told of {part}, but of: {last}");
        return last;
    }

    /// <summary>What was heard until a part of it was.</summary>
    private static async Task<string> HearsAsync(UnseenHands hands, string part)
    {
        string heard = string.Empty;
        await FormsWindowsTests.UntilAsync(async () => (heard += await hands.OfDeskAsync("heard")).Contains(part, StringComparison.Ordinal), () => $"nobody hears {part}, but: {heard}");
        return heard;
    }
}
