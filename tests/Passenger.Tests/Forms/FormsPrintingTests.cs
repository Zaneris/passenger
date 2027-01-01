using System.Text;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>A Windows Forms app (tests/FormsApp) that prints where there is no Windows: into a PDF by the printer that is always there, on a system's queue, which a
/// stand-in is here (tests/FormsUnseen, so nothing ever reaches a real printer), in a preview, and as its dialogs are answered.</summary>
[Collection(Beside.Name)]
[AboutMacOS]
public sealed class FormsPrintingTests
{
    private const string Pdf = "Print to PDF";

    [Fact]
    public async Task A_document_becomes_a_pdf_goes_to_a_queue_and_is_seen_before()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows prints by itself");
        string folder = PathNames.Canonical(TestFolders.Create("forms-printed-")), report = Path.Combine(folder, "report.pdf");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await Flow.StepAsync("with no printer of the system's, the default asks for a file once and writes each page into it", async () =>
        {
            await app.AskAsync("print - 2 - 0 1");
            string asked = await hands.ChooseAsync(null, report);
            Assert.StartsWith("Save one;", asked, StringComparison.Ordinal);
            Assert.Contains(";A-report.pdf;", asked, StringComparison.Ordinal);
            await app.SaysAsync("print ends, whole");
            Assert.Equal($"print said done on {Pdf}", await app.SaysAsync("print said "));
            // A4 or Letter, as the person's country has it.
            (int Width, int Height)[] pages = [.. Pages(report)];
            Assert.True(pages is [(595, 842), (842, 595)] or [(612, 792), (792, 612)], $"the second page doesn't lie on its side, or neither is a paper: {string.Join(", ", pages)}");
            string written = Encoding.Latin1.GetString(await File.ReadAllBytesAsync(report, TestContext.Current.CancellationToken));
            Assert.True(written.Contains("/ToUnicode", StringComparison.Ordinal), "the words in the PDF are pictures: nobody can choose, search or enlarge them");
            Assert.False(written.Contains("/DCTDecode", StringComparison.Ordinal), "a picture in the PDF is a JPEG, which smears what the program drew");
        });
        await Flow.StepAsync("the panel left is a document left, and no file comes", async () =>
        {
            await app.AskAsync("print - 1 - 0 1");
            await hands.ChooseAsync(null);
            await app.SaysAsync("print ends, left");
            await app.SaysAsync("print said done");
            Assert.Equal([report], Directory.GetFiles(folder));
        });
        await Flow.StepAsync("a document that breaks off leaves the file that was there as it was", async () =>
        {
            byte[] before = await File.ReadAllBytesAsync(report, TestContext.Current.CancellationToken);
            await app.AskAsync($"print Microsoft_Print_to_PDF 2 {report} 2 1");
            Assert.Equal("print said InvalidOperationException", await app.SaysAsync("print said "));
            Assert.Equal(before, await File.ReadAllBytesAsync(report, TestContext.Current.CancellationToken));
            Assert.Equal([report], Directory.GetFiles(folder));
        });
        await Flow.StepAsync("a file the program names is replaced without a question, by Windows' own name for the printer too", async () =>
        {
            await app.AskAsync($"print Microsoft_Print_to_PDF 1 {report} 0 1");
            Assert.StartsWith("print said done", await app.SaysAsync("print said "), StringComparison.Ordinal);
            Assert.Single(Pages(report));
            Assert.Equal([report], Directory.GetFiles(folder));
        });
        await Flow.StepAsync("a printer that isn't there is said to be none", async () =>
        {
            await app.AskAsync("print Nowhere 1 - 0 1");
            Assert.Equal("print said InvalidPrinterException", await app.SaysAsync("print said "));
        });
        await Flow.StepAsync("the system's default printer has the document in its queue as the program set it", async () =>
        {
            Assert.Equal("done", await hands.OfDeskAsync("queue there"));
            await app.AskAsync("print - 2 - 0 3");
            Assert.Equal("print said done on Office", await app.SaysAsync("print said "));
            Assert.Equal("Office;A/report.txt;stand-in_A4;3;True;1;True;2", await hands.OfDeskAsync("printed"));
        });
        await Flow.StepAsync("a queue that takes no document says so to the person, and the program goes on", async () =>
        {
            await app.AskAsync("print Refuses 1 - 0 1");
            await FormsWindowsTests.UntilAsync(async () => (await hands.WindowsAsync()).Count == 2, "nobody is told that a document was not printed");
            await hands.KeyAsync("Enter", "-", control: false, shift: false);
            Assert.StartsWith("print said done", await app.SaysAsync("print said "), StringComparison.Ordinal);
            Assert.Equal("nothing", await hands.OfDeskAsync("printed"));
        });
        await Flow.StepAsync("a preview shows both pages, drawn", async () =>
        {
            string picture = Path.Combine(folder, "preview.png");
            await app.AskAsync($"preview {picture}");
            await app.SaysAsync("preview drawn");
            using SKBitmap drawn = SKBitmap.Decode(picture);
            foreach (int half in new[] { 0, 1 })
            {
                SKColor[] colors = [.. Enumerable.Range(0, drawn.Width / 2 * drawn.Height).Select(at => drawn.GetPixel((half * drawn.Width / 2) + (at % (drawn.Width / 2)), at / (drawn.Width / 2)))];
                Assert.True(colors.Any(color => color is { Red: > 230, Green: > 130 and < 200, Blue: < 60 }), $"the picture on page {half + 1} is not in the preview");
                Assert.True(colors.Count(color => color == SKColors.White) > colors.Length / 10, $"page {half + 1} is no white page in the preview");
            }
        });
        await Flow.StepAsync("a preview's page is copied and kept as a picture, drawn as large as it is on paper", async () =>
        {
            string kept = Path.Combine(folder, "slip.png");
            await app.AskAsync($"slip {kept}");
            await app.SaysAsync("slip kept");
            using SKBitmap drawn = SKBitmap.Decode(kept);
            Assert.Equal((600, 900), (drawn.Width, drawn.Height));
            Assert.Equal((SKColors.Orange, (byte)0), (drawn.GetPixel(450, 700), drawn.GetPixel(100, 100).Alpha));
        });
    }

    [Fact]
    public async Task A_person_answers_how_to_print_and_how_a_page_lies()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows asks by itself");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await Flow.StepAsync("pages are typed, and those there aren't are refused in a box", async () =>
        {
            await AskedAsync("print-dialog");
            // A letter goes to what it marks from the round ones, which take none themselves.
            await KeysAsync("Tab", "-");
            await KeysAsync("G", "g");
            await KeysAsync("D7", "7");
            await KeysAsync("Tab", "-");
            await KeysAsync("D3", "3");
            await KeysAsync("Enter", "-");
            await FormsWindowsTests.UntilAsync(async () => (await hands.WindowsAsync()).Count == 3, "nothing is said of a last page before the first");
            await KeysAsync("Enter", "-");
            await FormsWindowsTests.UntilAsync(async () => (await hands.WindowsAsync()).Count == 2, "the dialog is gone with the box that refused its pages");
            await KeysAsync("D8", "8");
            await KeysAsync("Enter", "-");
            Assert.Equal($"print-dialog said OK {Pdf} SomePages 7-8 copies 1 apart Simplex on paper", await app.SaysAsync("print-dialog said "));
        });
        await Flow.StepAsync("a printer of the system's is chosen, its copies and both sides of the paper", async () =>
        {
            Assert.Equal("done", await hands.OfDeskAsync("queue there"));
            await AskedAsync("print-dialog");
            await KeysAsync("Tab", "-");
            await KeysAsync("B", "b");
            await KeysAsync("N", "n");
            await KeysAsync("D4", "4");
            await KeysAsync("Enter", "-");
            Assert.Equal("print-dialog said OK Office AllPages 1-9 copies 4 collated Vertical on paper", await app.SaysAsync("print-dialog said "));
            await AskedAsync("print-dialog");
            await KeysAsync("Escape", "-");
            Assert.StartsWith("print-dialog said Cancel Office", await app.SaysAsync("print-dialog said "), StringComparison.Ordinal);
        });
        await Flow.StepAsync("a page is turned and a margin typed", async () =>
        {
            await AskedAsync("page-setup");
            await KeysAsync("Tab", "-");
            await KeysAsync("A", "a");
            await KeysAsync("Enter", "-");
            Assert.Equal("page-setup said OK A4 on its side 80,70,50,60", await app.SaysAsync("page-setup said "));
        });

        async Task AskedAsync(string line)
        {
            await app.AskAsync(line);
            await FormsWindowsTests.UntilAsync(async () => (await hands.WindowsAsync()).Count == 2, $"\"{line}\" has no window");
        }

        Task KeysAsync(string key, string types) => hands.KeyAsync(key, types, control: false, shift: false);
    }

    /// <summary>What goes through CUPS' own library to its server, which is a stand-in of the test's on this machine: the system's printers are never asked.</summary>
    [Fact]
    public async Task Cups_is_told_a_document_as_the_program_set_its_printer()
    {
        const string Library = "libcups.so.2";
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows prints by itself");
        Assert.SkipUnless(OperatingSystem.IsMacOS() || System.Runtime.InteropServices.NativeLibrary.TryLoad(Library, out _), $"{Library} is not on this machine");
        await using StandInCups server = new();
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home: null, [], server.Address))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        Assert.Equal("done", await hands.OfDeskAsync("queue cups"));
        await Flow.StepAsync("a queue is a printer with the papers it has, those of Windows' under Windows' numbers", async () =>
        {
            await app.AskAsync($"printer {StandInCups.Queue}");
            Assert.Equal($"printer {StandInCups.Queue} valid default color both sides, Vertical, 1:850x1100 9:827x1169 256:394x591, takes 9", await app.SaysAsync("printer "));
        });
        await Flow.StepAsync("a document reaches the queue whole, with its name and how it is to be printed", async () =>
        {
            await app.AskAsync($"print {StandInCups.Queue} 2 - 0 3");
            Assert.StartsWith("print said done", await app.SaysAsync("print said "), StringComparison.Ordinal);
            Assert.True(server.Jobs.TryDequeue(out Dictionary<string, string>? job), "no job came to the queue");
            Assert.Equal(("A/report.txt", "3", "two-sided-long-edge", "iso_a4_210x297mm"), (job["job-name"], job["copies"], job["sides"], job["media"]));
            Assert.True(server.Documents.TryDequeue(out byte[]? document), "the job came with no document");
            Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(document), StringComparison.Ordinal);
            Assert.EndsWith("%%EOF", Encoding.Latin1.GetString(document).TrimEnd(), StringComparison.Ordinal);
        });
        await Flow.StepAsync("a size only the printer has is asked of the queue, chosen among the printer's or made by the program with its sides", async () =>
        {
            foreach (string paper in new[] { "256", "394x591" })
            {
                await app.AskAsync($"print {StandInCups.Queue} 1 - 0 1 {paper}");
                Assert.StartsWith("print said done", await app.SaysAsync("print said "), StringComparison.Ordinal);
                Assert.True(server.Jobs.TryDequeue(out Dictionary<string, string>? job), "no job came to the queue");
                Assert.Equal("custom_slip_100x150mm", job.GetValueOrDefault("media"));
                server.Documents.Clear();
            }
        });
        await Flow.StepAsync("a server that takes no document is told to the person", async () =>
        {
            server.Refuses = true;
            await app.AskAsync($"print {StandInCups.Queue} 1 - 0 1");
            await FormsWindowsTests.UntilAsync(async () => (await hands.WindowsAsync()).Count == 2, "nobody is told that the queue took no document");
            await hands.KeyAsync("Enter", "-", control: false, shift: false);
            await app.SaysAsync("print said done");
            Assert.Empty(server.Documents);
        });
    }

    /// <summary>The pages of a PDF, by how large each says it is, in points.</summary>
    private static List<(int Width, int Height)> Pages(string file)
    {
        string text = Encoding.Latin1.GetString(File.ReadAllBytes(file));
        Assert.StartsWith("%PDF-", text, StringComparison.Ordinal);
        return [.. text.Split("/MediaBox").Skip(1).Select(box => box.Split('[', ']')[1].Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(sides => (Whole(sides[2]), Whole(sides[3])))];

        static int Whole(string number) => (int)Math.Round(double.Parse(number, System.Globalization.CultureInfo.InvariantCulture));
    }
}
