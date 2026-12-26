namespace Passenger.Tests.Forms;

/// <summary>What who reads the screen is told of a Windows Forms app off Windows (tests/FormsApp's Spoken): by the peers VoiceOver's and Orca's bridges ask, which a
/// stand-in asks here as they do, so no reader is started. What Windows itself says of the same controls, tests/Win32Asks' readers holds.</summary>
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
            string box = await ListensUntilAsync("help 'Keep the changes?'");
            Assert.Contains("Text 'Keep the changes?'", box, StringComparison.Ordinal);
            await KeyAsync("Enter", "-");
            await app.SaysAsync("answered Yes");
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

        Task KeyAsync(string key, string types) => hands.HeldAsync(key, types, "None");

        async Task<string> ListensUntilAsync(string part)
        {
            string last = string.Empty;
            await FormsWindowsTests.UntilAsync(async () => (last = await hands.OfDeskAsync("listens")).Contains(part, StringComparison.Ordinal), $"nobody is told of {part}");
            return last;
        }

        async Task HearsAsync(string part)
        {
            string heard = string.Empty;
            await FormsWindowsTests.UntilAsync(async () => (heard += await hands.OfDeskAsync("heard")).Contains(part, StringComparison.Ordinal), $"nobody hears {part}");
        }
    }
}
