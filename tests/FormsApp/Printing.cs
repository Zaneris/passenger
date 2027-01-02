using System.Drawing.Printing;

namespace FormsApp;

/// <summary>What the app prints, and asks about printing, as a line of its input says.</summary>
internal static class Printing
{
    /// <summary>A document of so many pages, each with words, a picture and lines, the second lying on its side; one page may break off.</summary>
    private static PrintDocument Document(string name, int pages, int breaksAt = 0)
    {
        int page = 0;
        PrintDocument document = new() { DocumentName = name, PrintController = new StandardPrintController() };
        document.BeginPrint += (_, _) => page = 1;
        document.QueryPageSettings += (_, asked) => asked.PageSettings.Landscape = page == 2;
        document.PrintPage += (_, asked) =>
        {
            if (page == breaksAt)
            {
                throw new InvalidOperationException("broken off");
            }
            Draw(asked, page);
            asked.HasMorePages = page++ < pages;
        };
        return document;
    }

    private static void Draw(PrintPageEventArgs asked, int page)
    {
        Graphics g = asked.Graphics!;
        Rectangle within = asked.MarginBounds;
        using Font title = new("Segoe UI", 24, FontStyle.Bold), text = new("Segoe UI", 11);
        g.DrawString($"Page {page}", title, Brushes.DarkBlue, within.Left, within.Top);
        const string Words = "Words printed on paper are letters and no pixels: they can be chosen, looked for and made as large as one likes. A line that is too long for its place goes on in the next one, as it does on the screen.";
        g.DrawString(Words, text, Brushes.Black, new RectangleF(within.Left, within.Top + 60, within.Width, 80));
        g.DrawRectangle(Pens.Gray, within);
        using Bitmap sign = SystemIcons.Information.ToBitmap();
        g.DrawImage(sign, within.Left, within.Top + 160);
        using Bitmap picture = new(40, 30);
        using (Graphics on = Graphics.FromImage(picture))
        {
            on.Clear(Color.Orange);
            on.FillEllipse(Brushes.Teal, 5, 5, 30, 20);
        }
        g.DrawImage(picture, new Rectangle(within.Left + 60, within.Top + 160, 120, 90));
        using System.Drawing.Drawing2D.LinearGradientBrush shade = new(new Rectangle(within.Left, within.Top + 270, 200, 40), Color.White, Color.SteelBlue, 0f);
        g.FillRectangle(shade, within.Left, within.Top + 270, 200, 40);
    }

    private static string Said(PrinterSettings settings) => $"{settings.PrinterName} {settings.PrintRange} {settings.FromPage}-{settings.ToPage} copies {settings.Copies} {(settings.Collate ? "collated" : "apart")} {settings.Duplex} {(settings.PrintToFile ? "to a file" : "on paper")}";

    public static void Do(Form over, string[] asked)
    {
        switch (asked[0])
        {
            case "print":
                // print PRINTER|- PAGES FILE|- BREAKS-AT COPIES [PAPER-KIND|WIDTHxHEIGHT]
                using (PrintDocument document = Document("A/report.txt", int.Parse(asked[2]), int.Parse(asked[4])))
                {
                    if (asked[1] != "-")
                    {
                        document.PrinterSettings.PrinterName = asked[1].Replace('_', ' ');
                    }
                    if (asked[3] != "-")
                    {
                        (document.PrinterSettings.PrintToFile, document.PrinterSettings.PrintFileName) = (true, asked[3]);
                    }
                    document.PrinterSettings.Copies = short.Parse(asked[5]);
                    if (asked is [.., _, _, _, _, _, _, string paper])
                    {
                        document.DefaultPageSettings.PaperSize = paper.Split('x') is [string wide, string high]
                            ? new PaperSize("Made here", int.Parse(wide), int.Parse(high))
                            : document.PrinterSettings.PaperSizes.Cast<PaperSize>().First(size => size.RawKind == int.Parse(paper));
                    }
                    document.EndPrint += (_, ended) => Program.Say($"print ends, {(ended.Cancel ? "left" : "whole")}");
                    try
                    {
                        document.Print();
                        Program.Say($"print said done on {document.PrinterSettings.PrinterName}");
                    }
                    catch (Exception e) when (e is InvalidOperationException or InvalidPrinterException or System.ComponentModel.Win32Exception)
                    {
                        Program.Say($"print said {e.GetType().Name}");
                    }
                }
                break;
            case "printer":
                PrinterSettings of = new() { PrinterName = asked[1] };
                Program.Say($"printer {of.PrinterName} {(of.IsValid ? "valid" : "none")}{(new PrinterSettings().PrinterName == asked[1] ? " default" : string.Empty)}{(of.SupportsColor ? " color" : string.Empty)}{(of.CanDuplex ? $" both sides, {of.Duplex}" : string.Empty)}, "
                    + $"{string.Join(' ', of.PaperSizes.Cast<PaperSize>().Select(size => $"{size.RawKind}:{size.Width}x{size.Height}"))}, takes {of.DefaultPageSettings.PaperSize.RawKind}");
                break;
            case "print-dialog":
                using (PrintDialog dialog = new() { AllowSomePages = true, AllowSelection = true, PrinterSettings = new PrinterSettings { MinimumPage = 1, MaximumPage = 9, FromPage = 1, ToPage = 9 } })
                {
                    Program.Say($"print-dialog said {dialog.ShowDialog(over)} {Said(dialog.PrinterSettings)}");
                }
                break;
            case "page-setup":
                using (PageSetupDialog dialog = new() { PageSettings = new PageSettings { Margins = new Margins(50, 60, 70, 80) }, EnableMetric = true })
                {
                    DialogResult said = dialog.ShowDialog(over);
                    PageSettings page = dialog.PageSettings;
                    Program.Say($"page-setup said {said} {page.PaperSize.Kind} {(page.Landscape ? "on its side" : "upright")} {page.Margins.Left},{page.Margins.Right},{page.Margins.Top},{page.Margins.Bottom}");
                }
                break;
            case "slip":
                // slip FILE: a small page as a preview has it, copied and kept as a picture.
                using (PrintDocument slip = new() { DocumentName = "Slip" })
                {
                    PreviewPrintController seen = new();
                    slip.PrintController = seen;
                    slip.DefaultPageSettings.PaperSize = new PaperSize("Slip", 100, 150);
                    slip.PrintPage += (_, page) => page.Graphics!.FillRectangle(Brushes.Orange, 50, 75, 50, 75);
                    slip.Print();
                    using Image copy = (Image)seen.GetPreviewPageInfo()[0].Image.Clone();
                    copy.Save(asked[1], System.Drawing.Imaging.ImageFormat.Png);
                    Program.Say($"slip kept, {copy.GetType().Name}");
                }
                break;
            default:
                // preview FILE: a picture of the preview's own.
                using (PrintDocument document = Document("Seen", 2))
                using (PrintPreviewControl preview = new() { Document = document, Columns = 2, Size = new Size(700, 480), UseAntiAlias = true })
                using (Form shows = new() { ClientSize = new Size(700, 480), ShowInTaskbar = false })
                {
                    shows.Controls.Add(preview);
                    shows.Show(over);
                    // It counts its pages in a message it leaves itself as it is first drawn.
                    preview.Refresh();
                    Application.DoEvents();
                    preview.Refresh();
                    using Bitmap drawn = new(700, 480);
                    preview.DrawToBitmap(drawn, new Rectangle(0, 0, 700, 480));
                    drawn.Save(asked[1]);
                    Program.Say("preview drawn");
                }
                break;
        }
    }
}
