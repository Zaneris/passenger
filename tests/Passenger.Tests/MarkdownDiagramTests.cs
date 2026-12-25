using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.Text;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>A Markdown preview's Mermaid diagrams: each drawn in the theme's colours or its code with why, only the one
/// changed drawn again, its place held as it is typed, a hostile one bounded and reaching nothing, its words readable at any
/// width, size and theme.</summary>
public sealed class MarkdownDiagramTests
{
    /// <summary>Flowcharts, sequence and class diagrams draw in the theme's colours with their configuration, invalid
    /// and oversized diagrams show their code with why, and editing other text does not render a large diagram again (#3212).</summary>
    [AvaloniaFact]
    public void Mermaid_diagrams_draw_in_the_themes_colours_fall_back_with_why_and_keep_untouched_blocks()
    {
        string folder = TestFolders.Create("mermaid-");
        string doc = Path.Combine(folder, "diagrams.md");
        StringBuilder large = new("flowchart LR\n");
        for (int i = 0; i < 40; i++)
        {
            large.Append($"    N{i}[Node {i}] --> N{i + 1}[Node {i + 1}]\n");
        }
        string oversized = "flowchart LR\n" + new string(' ', 50_005) + "A --> B";
        string content = $$$$"""
            # Diagrams

            Intro paragraph.

            ```csharp
            var ok = true;
            ```

            ```mermaid
            flowchart LR
                A[Start] --> B{Check}
                B -->|ok| C[Done]
            ```

            ```Mermaid
            sequenceDiagram
                Alice->>Bob: Hello
                Bob-->>Alice: Hi
            ```

            ```mermaid
            ---
            title: Order Model
            config:
              theme: forest
            ---
            classDiagram
                class Order {
                    +int Id
                }
            ```

            ```mermaid
            classDiagram
                class Order {
                    +int Id
                }
            ```

            ```mermaid
            %%{init: {"flowchart": {"curve": "linear"}}}%%
            {{{{large}}}}
            ```

            ```mermaid
            flowchart LR
                Broken -->
            ```

            ```mermaid
            {{{{oversized}}}}
            ```
            """;
        File.WriteAllText(doc, content.ReplaceLineEndings("\n"));

        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 1200, languageServer: false);
        Assert.Null(window.OpenFile(doc));
        Ui.Settle();

        EditorGroup group = window.EditorArea.ActiveGroup;
        MarkdownPreview preview = PreviewOf(window);
        Assert.Contains(preview.GetLogicalDescendants().OfType<ColouredCode>(), c => c.Language == "C#" && c.Code.Contains("var ok = true;", StringComparison.Ordinal));
        MarkdownDiagram[] diagrams = [.. preview.GetLogicalDescendants().OfType<MarkdownDiagram>()];
        Assert.Equal(7, diagrams.Length);
        Assert.Equal(7, preview.DiagramsRendered);

        for (int i = 0; i < 5; i++)
        {
            Assert.NotNull(diagrams[i].Picture);
            Assert.True(diagrams[i].Picture!.Size.Width > 0 && diagrams[i].Picture!.Size.Height > 0);
            Assert.Null(diagrams[i].Picture!.LeftOut);
            Assert.Null(diagrams[i].Problem);
        }

        // Front matter title adds height compared to the same diagram without front matter.
        Assert.True(diagrams[2].Picture!.Size.Height > diagrams[3].Picture!.Size.Height);

        Assert.Null(diagrams[5].Picture);
        Assert.Equal(nameof(EditorWords.MermaidUnread), diagrams[5].Problem?.Key);
        ColouredCode fallbackCode = Assert.Single(diagrams[5].GetLogicalDescendants().OfType<ColouredCode>());
        Assert.Contains("Broken -->", fallbackCode.Code, StringComparison.Ordinal);

        // Oversized Mermaid input (> 50,000 chars) falls back gracefully with a reason.
        Assert.Null(diagrams[6].Picture);
        Assert.Equal(nameof(EditorWords.MermaidUnread), diagrams[6].Problem?.Key);

        // Switching theme re-renders diagrams, and switching back hits the cache.
        SvgPicture firstDark = diagrams[0].Picture!;
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        Ui.Settle();
        Assert.Equal(14, preview.DiagramsRendered);
        Assert.NotNull(diagrams[0].Picture);
        Assert.NotSame(firstDark, diagrams[0].Picture);
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        Ui.Settle();
        Assert.Equal(14, preview.DiagramsRendered);

        // Editing another paragraph keeps the large diagram control and does not re-render it.
        int renderedBefore = preview.DiagramsRendered;
        MarkdownDiagram largeBefore = diagrams[4];
        string beforeIntro = group.Editor.Document.Snapshot.ToString();
        group.Editor.Document.Rewrite(beforeIntro.IndexOf("Intro paragraph.", StringComparison.Ordinal), "Intro paragraph.".Length, "Updated intro.");
        Ui.Settle();
        MarkdownDiagram[] afterEdit = [.. preview.GetLogicalDescendants().OfType<MarkdownDiagram>()];
        Assert.Same(largeBefore, afterEdit[4]);
        Assert.Equal(renderedBefore, preview.DiagramsRendered);

        // Editing the diagram itself re-renders only the changed diagram.
        string text = group.Editor.Document.Snapshot.ToString();
        group.Editor.Document.Rewrite(text.IndexOf("A[Start]", StringComparison.Ordinal), "A[Start]".Length, "A[Begin]");
        Ui.Settle();
        Assert.Equal(renderedBefore + 1, preview.DiagramsRendered);

        window.Close();
    }

    /// <summary>A Mermaid block as it is typed, whatever it asks for and in any look: its last picture and the page under it
    /// stay while it does not read, one that would take minutes to lay out is refused, a wide one stays readable inside the
    /// page and grows with the page's words, nothing it names is reached, and its words read in every theme (#3212).</summary>
    [AvaloniaFact]
    public void A_mermaid_diagram_holds_its_place_as_it_is_typed_and_reads_in_every_theme()
    {
        Flow.Step(nameof(A_diagram_half_typed_keeps_its_picture_and_the_page_under_it), A_diagram_half_typed_keeps_its_picture_and_the_page_under_it);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_diagram_too_costly_or_asking_for_more_than_a_picture_costs_and_reaches_nothing),
            A_diagram_too_costly_or_asking_for_more_than_a_picture_costs_and_reaches_nothing);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_wide_diagram_stays_readable_inside_the_page_and_follows_the_pages_words), A_wide_diagram_stays_readable_inside_the_page_and_follows_the_pages_words);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_diagrams_words_read_on_whatever_is_under_them_in_every_theme), A_diagrams_words_read_on_whatever_is_under_them_in_every_theme);
    }

    /// <summary>A page of one diagram with a paragraph under it, opened beside its editor.</summary>
    private static (MainWindow Window, MarkdownPreview Preview) PageOf(string diagram, int width = 1400)
    {
        string folder = TestFolders.Create("mermaid-page-");
        string file = Path.Combine(folder, "page.md");
        File.WriteAllText(file, $"# Page\n\n```mermaid\n{diagram.ReplaceLineEndings("\n")}\n```\n\nUnder it.\n");
        MainWindow window = Ui.OpenFolder(folder, width: width, height: 900, languageServer: false);
        Assert.Null(window.OpenFile(file));
        Ui.Settle();
        return (window, PreviewOf(window));
    }

    private static MarkdownDiagram DiagramOf(MarkdownPreview preview) => Assert.Single(preview.GetLogicalDescendants().OfType<MarkdownDiagram>());

    private void A_diagram_half_typed_keeps_its_picture_and_the_page_under_it()
    {
        (MainWindow window, MarkdownPreview preview) = PageOf("flowchart TD\n    A[Start] --> B[Done]");
        MarkdownDiagram diagram = DiagramOf(preview);
        SvgPicture first = diagram.Picture ?? throw new InvalidOperationException($"The diagram is not drawn: {diagram.Problem}");
        MarkdownText under = preview.GetLogicalDescendants().OfType<MarkdownText>().Single(t => t.Shown == "Under it.");
        Point before = under.TranslatePoint(default, preview)!.Value;
        TextDocument text = window.EditorArea.ActiveGroup.Editor.Document;

        void Type(string from, string to)
        {
            text.Rewrite(text.Snapshot.ToString().IndexOf(from, StringComparison.Ordinal), from.Length, to);
            Ui.Settle();
        }

        Type("B[Done]", "B[Done");
        Assert.Same(diagram, DiagramOf(preview));
        Assert.Equal(nameof(EditorWords.MermaidUnread), diagram.Problem?.Key);
        Assert.Same(first, diagram.Picture);
        Assert.Empty(diagram.GetLogicalDescendants().OfType<ColouredCode>());
        Assert.True(under.TranslatePoint(default, preview) == before, "The page under a diagram moved while the diagram was half typed");

        Type("B[Done", "B[Finished]");
        Assert.Null(diagram.Problem);
        Assert.NotSame(first, diagram.Picture);
        Assert.Contains("Finished", diagram.Said, StringComparison.Ordinal);
    }

    private void A_diagram_too_costly_or_asking_for_more_than_a_picture_costs_and_reaches_nothing()
    {
        // One word of 40,000 letters: tried a letter at a time, its line breaks took a minute and a half and 61 GB.
        (_, MarkdownPreview preview) = PageOf($"flowchart LR\n    A[\"{new string('w', 40_000)}\"] --> B");
        MarkdownDiagram diagram = DiagramOf(preview);
        Assert.Null(diagram.Picture);
        Assert.Equal(nameof(EditorWords.MermaidTooLarge), diagram.Problem?.Key);
        Assert.Single(diagram.GetLogicalDescendants().OfType<ColouredCode>());
        OpenWindows.CloseAll();

        (_, preview) = PageOf("""
            %%{init: {"securityLevel": "loose", "themeCSS": "@import url(https://example.com/x.css)", "fontFamily": "url(https://example.com/f)"}}%%
            flowchart LR
                A["<img src='https://example.com/a.png'>Asks"] --> B[Plain]
                click A href "https://example.com" _blank
                click B call run()
                style B fill:url(https://example.com/b.png)
            """);
        diagram = DiagramOf(preview);
        Assert.True(diagram.Picture is not null, $"A diagram with a link is not drawn: {diagram.Problem}");
        Assert.Null(diagram.Picture!.LeftOut);
        Assert.DoesNotContain("example.com", diagram.Said, StringComparison.Ordinal);
    }

    private void A_wide_diagram_stays_readable_inside_the_page_and_follows_the_pages_words()
    {
        string chain = "flowchart LR\n" + string.Join('\n', Enumerable.Range(0, 30).Select(i => $"    N{i}[Step {i}] --> N{i + 1}[Step {i + 1}]"));
        (_, MarkdownPreview preview) = PageOf(chain, width: 960);
        MarkdownDiagram diagram = DiagramOf(preview);
        double whole = diagram.Picture!.Size.Width;
        Assert.True(diagram.Bounds.Width <= preview.Bounds.Width, "A wide diagram is wider than its page");
        Assert.True(diagram.DrawnSize.Width >= whole * 0.55, $"A diagram {whole:0} wide is shrunk to {diagram.DrawnSize.Width:0}, where its words are too small to read");
        double before = diagram.DrawnSize.Width;
        Application app = Application.Current!;
        double size = (double)app.FindResource(MarkdownSizes.WordsKey)!;
        try
        {
            MarkdownSizes.UseSize(app, size * 2);
            Ui.Settle();
            Assert.Equal(before * 2, diagram.DrawnSize.Width, 1.0);
            Assert.Equal(1, preview.DiagramsRendered);
        }
        finally
        {
            MarkdownSizes.UseSize(app, size);
        }
    }

    private void A_diagrams_words_read_on_whatever_is_under_them_in_every_theme()
    {
        (_, MarkdownPreview preview) = PageOf("flowchart LR\n    A[MMMMMMMM]\n    style A fill:#f96", width: 1000);
        MarkdownDiagram diagram = DiagramOf(preview);
        ThemeVariant? variant = Application.Current!.RequestedThemeVariant;
        try
        {
            foreach (string name in (string[])[CarriedThemes.Own, .. CarriedThemes.BuiltInNames])
            {
                using IDisposable worn = CarriedThemes.Wearing(name);
                foreach (ThemeVariant look in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
                {
                    Application.Current.RequestedThemeVariant = look;
                    Ui.Settle();
                    double most = MostContrast(diagram, 0xFFFF9966);
                    Assert.True(most >= 4.5, $"A node filled orange by its diagram has words of {most:0.0}:1 on it in {name}, {look}");
                }
            }
        }
        finally
        {
            Application.Current.RequestedThemeVariant = variant;
        }
    }

    /// <summary>The most contrast with a colour any pixel has in the middle of a diagram, inside its only node.</summary>
    private static double MostContrast(MarkdownDiagram diagram, uint ground)
    {
        using RenderTargetBitmap drawn = new(new PixelSize((int)diagram.DrawnSize.Width, (int)diagram.DrawnSize.Height));
        using (DrawingContext context = drawn.CreateDrawingContext())
        {
            diagram.Picture!.Draw(context, new Rect(diagram.Picture.Size), new Rect(diagram.DrawnSize));
        }
        using MemoryStream png = new();
        drawn.Save(png, PngBitmapEncoderOptions.Default);
        using SKBitmap pixels = SKBitmap.Decode(png.ToArray());
        double most = 1;
        for (int y = pixels.Height * 2 / 5; y < pixels.Height * 3 / 5; y++)
        {
            for (int x = pixels.Width / 4; x < pixels.Width * 3 / 4; x++)
            {
                most = Math.Max(most, ThemeColours.Ratio((uint)pixels.GetPixel(x, y), ground));
            }
        }
        return most;
    }

    private static MarkdownPreview PreviewOf(MainWindow window) =>
        window.EditorArea.ActiveGroup.Markdown ?? throw new InvalidOperationException("The Markdown file shows no preview beside its editor");
}
