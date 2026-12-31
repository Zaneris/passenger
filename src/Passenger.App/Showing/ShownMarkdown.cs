using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages;
using Passenger.Text;

namespace Passenger.App.Showing;

/// <summary>A Markdown page drawn whole as its preview draws it, a phone's width or any, and a file of one Mermaid diagram:
/// its blocks under their headings with their lines, its images and diagrams, and which of those are not drawn and why.</summary>
internal sealed class ShownMarkdown
{
    /// <summary>A page at its widest, its margins with it, as the preview lays it.</summary>
    private const double Widest = 880 + (2 * Side), Side = 24;

    /// <summary>How much of a long page is shown where no element is asked for, in units down.</summary>
    private const double Opening = 1100;

    private readonly string file;
    private readonly string text;
    private readonly string? root;
    private readonly LineStarts lines;

    /// <summary>What the page asked for, each landing before it is drawn.</summary>
    private readonly List<Task> asked = [];

    private readonly List<AssetPreview> pictures = [];
    private readonly Dictionary<string, MermaidRender> diagrams = new(StringComparer.Ordinal);

    /// <summary>The images it draws as their words, each as written.</summary>
    private readonly HashSet<string> undrawn = new(StringComparer.Ordinal);

    private ShownMarkdown(string file, string text, string? root)
    {
        this.file = file;
        this.text = text.ReplaceLineEndings("\n");
        this.root = root;
        lines = new LineStarts(this.text);
    }

    /// <param name="root">The open folder, whose images alone a page draws.</param>
    public static Task<ShownPicture> DrawAsync(string file, string text, string? root, ShownAs how, CancellationToken cancel) =>
        new ShownMarkdown(file, text, root).DrawAsync(how, cancel);

    private async Task<ShownPicture> DrawAsync(ShownAs how, CancellationToken cancel)
    {
        UiThread.Check();
        IReadOnlyList<Markdown.Placed> blocks = Language.ForPath(file) == Language.Mermaid
            ? [new Markdown.Placed(new Markdown.Code(text, Language.Mermaid.Id), 0, lines.Count, text)]
            : await BackgroundWork.Run(() => Markdown.ParsePlaced(text), cancel);
        MarkdownPage page = new(_ => { }) { LocalLinks = true, ImageFile = ImageFile, Load = Asked, RenderDiagram = Asked };
        StackPanel laid = new() { MaxWidth = Widest - (2 * Side), Margin = new Thickness(Side, Gaps.Page), Spacing = Gaps.Wide };
        List<Control> drawn = [.. blocks.Select(placed => Markdown.Control(placed.Block, page))];
        laid.Children.AddRange(drawn);
        Panel view = new() { Children = { laid } };
        try
        {
            int before = BackgroundWork.Pending;
            using UnseenRoot seen = new(view, how);
            double width = how.Size?.Width ?? Widest;
            seen.LayAsHighAsItAsks(width);
            await seen.SettleAsync(asked, cancel);
            if (drawn.SelectMany(Drawn).Any(part => part is ColouredCode))
            {
                // Its colours come from a highlighter that reads it once it is seen.
                await seen.LoadedAsync(before, cancel);
            }
            seen.LayAsHighAsItAsks(width);
            return new ShownPicture(file)
            {
                Pixels = seen.Draw(),
                Width = seen.Size.Width,
                Height = seen.Size.Height,
                Opens = seen.Size.Height > Opening * 1.25 ? new LookBox(0, 0, seen.Size.Width, Opening) : null,
                Parts = Parts(blocks, drawn, seen),
                Mistakes = Mistakes(drawn),
            };
        }
        finally
        {
            foreach (AssetPreview picture in pictures)
            {
                picture.Dispose();
            }
        }
    }

    private string? ImageFile(string target)
    {
        string? found = MarkdownFiles.ImageOf(file, root, target);
        if (found is null)
        {
            undrawn.Add(target);
        }
        return found;
    }

    private Task<Bitmap?> Asked(string picture)
    {
        Task<Bitmap?> loading = LoadAsync(picture);
        asked.Add(loading);
        return loading;
    }

    private async Task<Bitmap?> LoadAsync(string picture)
    {
        AssetPreview? read = await BackgroundWork.Run(() =>
        {
            try
            {
                return AssetPreview.Load(picture);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        });
        if (read is not null)
        {
            pictures.Add(read);
        }
        return read?.Bitmap;
    }

    private Task<MermaidRender> Asked(string source, MermaidTheme theme)
    {
        Task<MermaidRender> rendering = RenderAsync(source, theme);
        asked.Add(rendering);
        return rendering;
    }

    private async Task<MermaidRender> RenderAsync(string source, MermaidTheme theme) =>
        diagrams[source] = await BackgroundWork.Run(() => MermaidDrawings.Render(source, theme));

    /// <summary>The page's blocks, each under the heading it stands under and holding its images.</summary>
    private static IReadOnlyList<ShownPart> Parts(IReadOnlyList<Markdown.Placed> blocks, IReadOnlyList<Control> drawn, UnseenRoot seen)
    {
        List<ShownPart> parts = [];
        Stack<(int Level, int Part)> headings = new();
        for (int i = 0; i < blocks.Count; i++)
        {
            if (seen.BoxOf(drawn[i]) is not { } box)
            {
                continue;
            }
            int level = blocks[i].Block switch { Markdown.Heading heading => heading.Level, Markdown.Phrase phrase => phrase.Level, _ => 0 };
            while (level > 0 && headings.TryPeek(out (int Level, int Part) above) && above.Level >= level)
            {
                headings.Pop();
            }
            int at = parts.Count;
            string said = string.Join(' ', Drawn(drawn[i]).Select(WordsOf).OfType<string>());
            parts.Add(new ShownPart(TypeOf(blocks[i].Block, drawn[i]), box)
            {
                Line = blocks[i].Line + 1,
                Text = said.Length > 0 ? said : null,
                Holder = headings.TryPeek(out (int Level, int Part) under) ? under.Part : null,
            });
            if (level > 0)
            {
                headings.Push((level, at));
            }
            foreach (MarkdownPicture picture in Drawn(drawn[i]).OfType<MarkdownPicture>())
            {
                if (seen.BoxOf(picture) is { } place)
                {
                    parts.Add(new ShownPart("Image", place) { File = picture.File, Text = Avalonia.Automation.AutomationProperties.GetName(picture), Holder = at });
                }
            }
        }
        return parts;
    }

    private static IEnumerable<ILogical> Drawn(Control block) => [block, .. block.GetLogicalDescendants()];

    private static string? WordsOf(ILogical part) => part switch
    {
        MarkdownText words => words.Shown,
        LongMarkdownText words => words.Shown,
        ColouredCode code => code.Code,
        MarkdownDiagram { Picture: not null } diagram => diagram.Said,
        _ => null,
    };

    private static string TypeOf(Markdown.Block block, Control drawn) => block switch
    {
        Markdown.Heading or Markdown.Phrase { Level: > 0 } => "Heading",
        Markdown.Listing => "List",
        Markdown.Code when drawn is MarkdownDiagram => "Diagram",
        Markdown.Code => "Code",
        Markdown.Table => "Table",
        Markdown.Quote => "Quote",
        Markdown.Rule => "Rule",
        Markdown.Details => "Details",
        Markdown.Division => "Division",
        _ => "Paragraph",
    };

    /// <summary>What stands on the page as its words or its code, and why, each at its line.</summary>
    [VerbatimWords(ShownViews.AgentsWords)]
    private IReadOnlyList<string> Mistakes(IReadOnlyList<Control> drawn)
    {
        List<(int Line, string Said)> mistakes = [];
        foreach (string target in undrawn)
        {
            mistakes.Add((LineOf(target), Markdown.Web(target) is not null
                ? $"the image {target} is on the web, and nothing here fetches one, so its words stand for it"
                : $"the image {target} is not drawn: it names no picture there is in the open folder, or one of a kind the preview draws none of"));
        }
        foreach (MarkdownPicture picture in drawn.SelectMany(Drawn).OfType<MarkdownPicture>().Where(p => p.Shown is null))
        {
            mistakes.Add((LineOf(Path.GetFileName(picture.File)), $"the image {Path.GetFileName(picture.File)} is not drawn: it could not be read as a picture"));
        }
        foreach ((string source, MermaidRender render) in diagrams.Where(d => d.Value.Problem is not null))
        {
            int at = LineOf(source);
            mistakes.Add(render.Unread is var (line, why) ? (at + line - 1, $"the diagram doesn't read here: {why}") : (at, render.Problem!.English));
        }
        return [.. mistakes.Distinct().OrderBy(m => m.Line).Select(m => $"Line {Numbers.Said(m.Line)}: {m.Said}")];
    }

    /// <summary>The line some of the text first stands on, from 1.</summary>
    private int LineOf(string written) => text.IndexOf(written, StringComparison.Ordinal) is var at and >= 0 ? lines.LineOf(at) + 1 : 1;
}
