using Passenger.Dap;

namespace Passenger.UnitTests.Dap;

/// <summary>The entries of a program's log its debugger is given beside its console: each left out where the console has it,
/// in any of the forms .NET's console logging writes, whichever comes first, and shown where it has not.</summary>
public class LoggedCopiesTests
{
    private const string Hosting = "Microsoft.AspNetCore.Hosting.Diagnostics";

    [Fact]
    public void A_log_entry_the_console_has_is_left_out_and_any_other_line_shown() => Cases.All(
        ("an entry in the console is known in every form its logging writes, and by nothing else", () => Cases.Each(
        [
            ("as written by default", $"info: {Hosting}[2]\n      Request finished HTTP/1.1 GET / - 200\n", $"{Hosting}: Information: Request finished HTTP/1.1 GET / - 200", true),
            ("under its scopes", $"info: {Hosting}[2]\n      => ConnectionId:0H => RequestId:1\n      Request finished\n", $"{Hosting}: Information: Request finished", true),
            ("on a line with its time", $"12:01:02 info: {Hosting}[2] Request finished\n", $"{Hosting}: Information: Request finished", true),
            ("for systemd", $"<6>{Hosting}[2] Request finished\n", $"{Hosting}: Information: Request finished", true),
            ("as JSON", $"{{\"LogLevel\":\"Information\",\"Category\":\"{Hosting}\",\"Message\":\"Request finished\"}}\n", $"{Hosting}: Information: Request finished", true),
            ("with lines and an exception of its own", "fail: Shop.Orders[0]\n      Failed\n      System.InvalidOperationException: no\n         at Shop.Orders.Take()\n",
                "Shop.Orders: Error: Failed\n\nSystem.InvalidOperationException: no\n   at Shop.Orders.Take()", true),
            ("an exception logged with no words", "fail: Shop.Orders[0]\n      System.InvalidOperationException: no\n", "Shop.Orders: Error: \n\nSystem.InvalidOperationException: no", true),
            ("a message naming a level", "fail: Shop.Orders[0]\n      seen: Information: 3\n", "Shop.Orders: Error: seen: Information: 3", true),
            ("another category's", "info: Shop.Orders.Old[2]\n      Taken\n", "Shop.Orders: Information: Taken", false),
            ("a longer message", "info: Shop.Orders[2]\n      Taken twice\n", "Shop.Orders: Information: Taken", false),
            ("the program's own words after an entry", "info: Shop.Orders[2]\n      Sent\nTaken\n", "Shop.Orders: Information: Taken", false),
        ], row =>
        {
            (string _, string console, string line, bool known) = row;
            LoggedCopies after = new();
            after.Written(console);
            Assert.False(after.Shows(line, 1), "An entry is shown before the console had its time to have it");
            Assert.True(after.HeldSince is null == known, $"After the console's\n{console}\nthe debugger's\n{line}\n{(known ? "waits for an entry the console has" : "was taken for it")}");
            LoggedCopies before = new();
            Assert.False(before.Shows(line, 1));
            // As a console writes it, a piece at a time.
            foreach (string piece in console.Split('\n').Select(piece => piece + "\n"))
            {
                before.Written(piece);
            }
            Assert.True(before.HeldSince is null == known, $"Before the console's\n{console}\nthe debugger's\n{line}\n{(known ? "waits though the console has it" : "was taken for it")}");
        }, row => row.Item1)),
        ("a line of no log's is shown at once", () => Cases.Each(["loading 3 orders", "Shop: loading", "Information: no category", "Shop.Orders: Information: "], line =>
            Assert.True(new LoggedCopies().Shows(line, 1), $"\"{line}\" is not shown, taken for a log's entry"), line => line)),
        ("each copy takes an entry of its own", () =>
        {
            LoggedCopies copies = new();
            copies.Written("info: Shop[0]\n      Taken\n");
            Assert.False(copies.Shows("Shop: Information: Taken", 1));
            Assert.Null(copies.HeldSince);
            Assert.False(copies.Shows("Shop: Information: Taken", 2));
            Assert.Equal(2, copies.HeldSince);
        }),
        ("an entry its time ran out on is the debugger's alone, its category's then shown as they come until the console has one", () =>
        {
            LoggedCopies copies = new();
            Assert.False(copies.Shows("Shop: Debug: one", 1));
            Assert.False(copies.Shows("Shop: Debug: two", 5));
            Assert.False(copies.Shows("Shop: Warning: three", 6));
            Assert.Equal(["Shop: Debug: one", "Shop: Debug: two"], copies.LetOut(until: 1));
            Assert.Equal(6, copies.HeldSince);
            Assert.True(copies.Shows("Shop: Debug: four", 7));
            copies.Written("dbug: Shop[0]\n      four\n");
            Assert.False(copies.Shows("Shop: Debug: five", 8));
        }),
        ("the same words logged over and over cost what the new ones do, whichever comes first", () => Cases.Each([true, false], consoleFirst =>
        {
            const int entries = 20_000;
            const string written = "info: Shop.Health[0]\n      Healthy\n";
            LoggedCopies copies = new();
            for (int i = 0; i < entries; i += 50)
            {
                for (int step = 0; step < 100; step++)
                {
                    if (step < 50 == consoleFirst)
                    {
                        copies.Written(written);
                    }
                    else
                    {
                        Assert.False(copies.Shows("Shop.Health: Information: Healthy", i));
                    }
                }
                Assert.Null(copies.HeldSince);
            }
            Assert.True(copies.Looked < 60L * entries * written.Length, $"{entries} equal entries had {copies.Looked} characters looked at, {copies.Looked / entries} each of {written.Length} written");
        }, consoleFirst => consoleFirst ? "the console's first" : "the debugger's first")),
        ("an entry is known past a flood", () =>
        {
            LoggedCopies copies = new();
            for (int i = 0; i < 20_000; i++)
            {
                copies.Written($"line {i} of the program's own\n");
            }
            copies.Written("info: Shop[0]\n      Taken\n");
            Assert.False(copies.Shows("Shop: Information: Taken", 1));
            Assert.Null(copies.HeldSince);
            copies.Written(new string('x', 200_000) + "\ninfo: Shop[0]\n      Again\n");
            Assert.False(copies.Shows("Shop: Information: Again", 2));
            Assert.Null(copies.HeldSince);
        }));
}
