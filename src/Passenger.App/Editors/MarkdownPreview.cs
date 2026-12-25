using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Editors;

/// <summary>A Markdown file's preview beside its editor, a group's own (each split and editor window has one), drawn by
/// <see cref="Markdown"/> as a page of the blocks in sight (<see cref="MarkdownBlocks"/>), each file's page kept while its
/// tab is open. It follows the text as typing pauses, read off the window's thread, keeping the control of every block
/// whose lines did not change. It follows the editor's scroll, the block at the editor's top line at its own top, and
/// once the person scrolls it the editor follows it, the line at its top the editor's top line; shown alone in the
/// editor's place, it goes where a navigation takes the editor behind it. Its web links open through
/// the window's browser, a link to a file beside it opens that file, a <c>#heading</c> scrolls to the heading, and it
/// draws the images of files inside the open folder alone, the rest as their words.</summary>
public sealed class MarkdownPreview : ScrollViewer
{
    private readonly CodeEditor editor;
    private readonly EditorArea area;
    private readonly MarkdownPage links;
    private readonly Debounce typing;
    private readonly Dictionary<OpenDocument, MarkdownBlocks> pages = [];
    private OpenDocument? document;
    private MarkdownBlocks? page;
    private int generation;

    /// <summary>Each picture's decode by its file, kept while the preview is shown and let go as it goes.</summary>
    private Dictionary<string, Task<AssetPreview?>> pictures = new(PathNames.Comparer);

    /// <summary>How many diagrams' drawings are kept, for the blocks a scroll brings back.</summary>
    private const int MostDiagramsKept = 64;

    /// <summary>Each Mermaid diagram's render by its source and theme, kept while the preview is shown.</summary>
    private Dictionary<(string Source, MermaidTheme Theme), Task<MermaidRender>> diagrams = [];

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    internal MarkdownPreview(CodeEditor editor, EditorArea area)
    {
        this.editor = editor;
        this.area = area;
        Classes.Add(StyleClasses.MarkdownPreview);
        Focusable = true;
        ShownWords.SetName(this, EditorWords.MarkdownPreviewName);
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        links = new MarkdownPage(Follow) { LocalLinks = true, ImageFile = ImageFile, Load = LoadAsync, RenderDiagram = RenderDiagramAsync };
        typing = new Debounce(TypingPauses.Previews, RenderAsync);
        editor.ScrollChanged += (_, _) => OnEditorScrolled();
        // Before the preview scrolls for them, so the move they make is the preview's own.
        AddHandler(PointerWheelChangedEvent, (_, _) => Lead(), RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, (_, _) => Lead(), RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, (_, _) => Lead(), RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(ScrollGestureEvent, (_, _) => Lead(), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(GotFocusEvent, (_, _) => Lead(), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>The file it previews, null for none.</summary>
    public OpenDocument? Document => document;

    /// <summary>How many of the file's lines its last read of the text read again, for a test of what a typing pause costs.</summary>
    public int LinesRead { get; private set; }

    /// <summary>How many Mermaid diagrams were rendered, for a test of what editing other text costs.</summary>
    public int DiagramsRendered { get; private set; }

    /// <summary>Typing's pause held open until let go (<see cref="Debounce.HoldOpen"/>): for a test of what keys typed within
    /// the pause draw, however slow its machine is between them.</summary>
    public IDisposable HoldTypingOpen() => typing.HoldOpen();

    /// <summary>The controls of the top-level blocks drawn now, in order.</summary>
    public IReadOnlyList<Control> Blocks => page is null ? [] : [.. page.Shown.Select(e => e.Control!)];

    /// <summary>The words drawn now, a block of words a line, a long block's whole.</summary>
    public string Text => page is null ? "" : string.Join('\n', page.GetLogicalDescendants()
        .Select(b => b switch { MarkdownText words => words.Shown, LongMarkdownText words => words.Shown, _ => null }).OfType<string>());

    /// <summary>The control of the block drawn whose lines hold a line of the file (from zero), null for a line of none
    /// or of a block not drawn now.</summary>
    public Control? BlockAt(int line) => page?.Shown.FirstOrDefault(e => line >= e.Placed.Line && line < e.Placed.End)?.Control;

    /// <summary>The first line (from zero) of the block a control draws.</summary>
    public int LineOf(Control block) => page!.Shown.First(e => e.Control == block).Placed.Line;

    /// <summary>The heading drawn of an anchor (GitHub's: its words in lower case, hyphens for spaces), null for none.</summary>
    public Control? Heading(string anchor) => page?.Shown.FirstOrDefault(e => e.Anchor == anchor)?.Control;

    /// <summary>The line of the file (from zero) drawn at the preview's top, which stands as far down the page as the
    /// page's top stands above it.</summary>
    public int TopLine => page is { } shown && Offset.Y > 0 ? shown.LineAt(-shown.Bounds.Top) : 0;

    /// <summary>Where the preview's scroll stands with a block at its top.</summary>
    public double TopOf(Control block) => page is not null && block.TranslatePoint(default, page) is { } at ? Offset.Y + page.Bounds.Top + at.Y : 0;

    /// <summary>Shows a file's text rendered, or nothing: its page as it was left, read again only as its text changed.</summary>
    internal void Show(OpenDocument? next)
    {
        if (next == document)
        {
            return;
        }
        typing.Stop();
        generation++;
        document = next;
        leads = false;
        if (next is null)
        {
            page = null;
        }
        else if (pages.TryGetValue(next, out MarkdownBlocks? kept))
        {
            page = kept;
            kept.Arrive();
        }
        else
        {
            page = NewPage();
            pages[next] = page;
        }
        // Before the page is handed over, since its pictures ask for theirs again as they attach.
        LetPicturesGo();
        Content = page;
        if (page is not null && page.From is null)
        {
            Offset = default;
        }
        if (onScreen)
        {
            Hear(next);
            ReadAgain();
        }
    }

    /// <summary>Lets go of a file's page, its tab closed: shown, it goes as the next file is.</summary>
    internal void Forget(OpenDocument closed) => pages.Remove(closed);

    /// <summary>Lets go of every page but the one shown, previews turned off.</summary>
    internal void Forget()
    {
        foreach (OpenDocument kept in pages.Keys.Where(d => d != document).ToList())
        {
            pages.Remove(kept);
        }
    }

    private MarkdownBlocks NewPage()
    {
        MarkdownBlocks blocks = new(block => Markdown.Control(block, links), (control, before, after) => Markdown.Retake(control, before, after, links), FollowEditor)
        {
            Classes = { StyleClasses.MdPage },
        };
        // A block that grew (a picture read, a narrower page) moves those under it: they follow once laid out.
        blocks.Moved += (_, _) => FollowLaidOut();
        return blocks;
    }

    /// <summary>Reads the text shown again where its page was drawn from another version of it.</summary>
    private void ReadAgain()
    {
        if (document is { } shown && page is { } drawn && drawn.From != (shown.Text, shown.Text.Version))
        {
            IdeErrors.Observe(RenderAsync());
        }
    }

    private bool onScreen;

    /// <summary>The file whose changes it hears: the one it shows, while it is on screen alone, so a split closed with a
    /// preview in it is held by nothing of its file's.</summary>
    private OpenDocument? followed;

    private void Hear(OpenDocument? next)
    {
        if (followed == next)
        {
            return;
        }
        if (followed is not null)
        {
            followed.Text.Changed -= OnTextChanged;
            followed.PropertyChanged -= OnDocumentChanged;
        }
        followed = next;
        if (next is not null)
        {
            next.Text.Changed += OnTextChanged;
            next.PropertyChanged += OnDocumentChanged;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        onScreen = true;
        Hear(document);
        ReadAgain();
    }

    /// <summary>Off screen it hears nothing of its file and holds no picture; its pages keep the blocks they drew, to show
    /// as it comes back.</summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        onScreen = false;
        leads = false;
        Hear(null);
        typing.Stop();
        generation++;
        LetPicturesGo();
    }

    private void OnTextChanged(object? sender, DocumentChangedEventArgs e) => typing.Restart();

    /// <summary>A file moved or renamed is drawn again, since its links and pictures are found from where it is.</summary>
    private void OnDocumentChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenDocument.Path) && document is { } moved)
        {
            pages.Remove(moved);
            document = null;
            Show(moved);
        }
    }

    private void LetPicturesGo()
    {
        Dictionary<string, Task<AssetPreview?>> drawn = pictures;
        pictures = new(PathNames.Comparer);
        diagrams = [];
        foreach (Task<AssetPreview?> picture in drawn.Values)
        {
            if (picture.IsCompletedSuccessfully)
            {
                picture.Result?.Dispose();
            }
        }
    }

    /// <summary>Reads the text off the window's thread, then has the page take its blocks, those that did not change kept.</summary>
    private async Task RenderAsync()
    {
        if (document is not { } shown || page is not { } into || !onScreen)
        {
            return;
        }
        int asked = ++generation;
        TextSnapshot text = shown.Text.Snapshot;
        int version = shown.Text.Version;
        IReadOnlyList<MarkdownBlocks.Entry> drawn = into.Entries;
        TextDocument from = shown.Text;
        (MarkdownBlocks.Entry[] read, Markdown.Parsed parsed) = await BackgroundWork.Run(() => Read(from, text, drawn));
        if (asked != generation || document != shown || page != into)
        {
            return;
        }
        LinesRead = parsed.Read;
        into.Take(read, shown.Text, version);
        FollowLaidOut();
    }

    /// <summary>A text's blocks, read again only where it changed since the document's last read (<see cref="Markdown.ReadOf"/>),
    /// each taking the block drawn it is (by its lines as written, in order), a block changed the one drawn at its place before
    /// (of its kind, the block after the one kept before it), and each heading's anchor.</summary>
    private static (MarkdownBlocks.Entry[] Read, Markdown.Parsed Parsed) Read(TextDocument document, TextSnapshot text, IReadOnlyList<MarkdownBlocks.Entry> drawn)
    {
        Markdown.Parsed parsed = Markdown.ReadOf(document, text);
        IReadOnlyList<Markdown.Placed> placed = parsed.Placed;
        Dictionary<string, Queue<MarkdownBlocks.Entry>> byLines = new(StringComparer.Ordinal);
        foreach (MarkdownBlocks.Entry entry in drawn)
        {
            if (!byLines.TryGetValue(entry.Placed.Source, out Queue<MarkdownBlocks.Entry>? same))
            {
                byLines[entry.Placed.Source] = same = new Queue<MarkdownBlocks.Entry>();
            }
            same.Enqueue(entry);
        }
        MarkdownBlocks.Entry?[] kept = new MarkdownBlocks.Entry?[placed.Count];
        bool[] taken = new bool[drawn.Count];
        for (int i = 0; i < placed.Count; i++)
        {
            if (byLines.TryGetValue(placed[i].Source, out Queue<MarkdownBlocks.Entry>? same) && same.TryDequeue(out MarkdownBlocks.Entry? at))
            {
                kept[i] = at;
                taken[at.Index] = true;
            }
        }
        MarkdownBlocks.Entry[] read = new MarkdownBlocks.Entry[placed.Count];
        Dictionary<string, int> slugs = new(StringComparer.Ordinal);
        int before = -1;
        for (int i = 0; i < placed.Count; i++)
        {
            MarkdownBlocks.Entry? changed = null;
            if (kept[i] is { } same)
            {
                before = same.Index;
            }
            else if (before + 1 < drawn.Count && !taken[before + 1] && drawn[before + 1].Placed.Block.GetType() == placed[i].Block.GetType())
            {
                changed = drawn[++before];
                taken[before] = true;
            }
            string? anchor = null;
            if (placed[i].Block is Markdown.Heading heading)
            {
                // A second heading of the same words is GitHub's "-1", a third "-2".
                string slug = Slugs.GetValue(heading, static read => Markdown.Slug(Markdown.Plain(Markdown.Inlines(read.Text))));
                anchor = slugs.TryGetValue(slug, out int count) ? string.Create(CultureInfo.InvariantCulture, $"{slug}-{count}") : slug;
                slugs[slug] = count + 1;
            }
            read[i] = new MarkdownBlocks.Entry(i, placed[i], anchor, kept[i], changed);
        }
        return (read, parsed);
    }

    /// <summary>Each heading's anchor before a count, by the heading read, which a read of its text again keeps.</summary>
    private static readonly ConditionalWeakTable<Markdown.Heading, string> Slugs = new();

    /// <summary>Whether the person moved the preview last (its wheel, bar or keys, a press in it): the editor follows it, and
    /// nothing laid out moves it, until the editor's top line moves by anything but the preview.</summary>
    private bool leads;

    /// <summary>The editor's top line as the preview leading last left it.</summary>
    private int steered;

    /// <summary>The line a preview shown alone was taken to (<see cref="Reveal"/>), kept at its top as blocks come and grow
    /// until the person moves it or the editor shows again.</summary>
    private int? alone;

    private bool steering;
    private bool leading;

    /// <summary>The person moved or reached into the preview: from here the editor follows it.</summary>
    private void Lead()
    {
        if (!leads)
        {
            leads = true;
            steered = editor.LinesShown.First;
        }
    }

    /// <summary>The editor scrolled: the preview follows it, unless the preview leads and the editor's top line is still
    /// where the preview put it (a frame's rows, a wrap kept at the top line).</summary>
    private void OnEditorScrolled()
    {
        if (leads)
        {
            if (steering || editor.LinesShown.First == steered)
            {
                return;
            }
            leads = false;
        }
        FollowEditor();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == OffsetProperty && leads && !leading)
        {
            // Once laid out, so the blocks coming into sight stand where they are drawn.
            leading = true;
            Dispatcher.UIThread.Post(() =>
            {
                leading = false;
                LeadEditor();
            }, DispatcherPriority.Background);
        }
    }

    /// <summary>The editor scrolled so the line at the preview's top is its top line.</summary>
    private void LeadEditor()
    {
        if (!leads || document is null || page is null || editor.Document != document.Text || !editor.IsEffectivelyVisible)
        {
            return;
        }
        TextSnapshot text = editor.Document.Snapshot;
        int line = Math.Min(TopLine, text.LineCount - 1);
        if (line != editor.LinesShown.First)
        {
            steering = true;
            try
            {
                editor.ScrollTo(new Vector(editor.ScrollOffset.X, editor.PointOf(text.GetLineStart(line)).Y + editor.ScrollOffset.Y));
            }
            finally
            {
                steering = false;
            }
        }
        steered = editor.LinesShown.First;
    }

    private bool following;

    /// <summary>Follows the editor once the page is laid out: an offset set before then would be held to the old extent.</summary>
    private void FollowLaidOut()
    {
        if (following)
        {
            return;
        }
        following = true;
        Dispatcher.UIThread.Post(() =>
        {
            following = false;
            FollowEditor();
        }, DispatcherPriority.Background);
    }

    /// <summary>Shown alone in its editor's place, the preview goes to a place the editor behind it was taken to
    /// (Structure, Go to Line, a usage), the block there at its top once laid out, and follows the editor from there.</summary>
    internal void Reveal(int offset)
    {
        if (document is null || editor.Document != document.Text)
        {
            return;
        }
        leads = false;
        alone = document.Text.Snapshot.GetLineFromOffset(offset);
        FollowLaidOut();
    }

    /// <summary>The editor shown again beside the preview that led it while alone: it comes to the preview's top line once
    /// laid out.</summary>
    internal void EditorShown() => Dispatcher.UIThread.Post(LeadEditor, DispatcherPriority.Background);

    /// <summary>The preview scrolled so the block at the editor's top line (shown alone, the line it was taken to) stands at
    /// its top, a long block's part as far down it as the line is, unless the preview leads; whether it moved.</summary>
    private bool FollowEditor()
    {
        if (editor.IsEffectivelyVisible)
        {
            alone = null;
        }
        if (leads || document is null || page is not { } shown || editor.Document != document.Text || shown.Entries.Count == 0
            || (!editor.IsEffectivelyVisible && alone is null))
        {
            return false;
        }
        int top = alone ?? editor.LinesShown.First;
        int found = top == 0 ? -1 : shown.IndexAtLine(top);
        if (found < 0)
        {
            return ScrollWithin(0);
        }
        Markdown.Placed placed = shown.Entries[found].Placed;
        (double at, double height) = shown.Drawn(found);
        // The page's top in the preview's scroll: its margin.
        double y = Offset.Y + shown.Bounds.Top;
        if (top < placed.End)
        {
            y += at + (height * (top - placed.Line) / Math.Max(1, placed.End - placed.Line));
        }
        else
        {
            // A blank line after a block: the next block comes up to the top.
            y += found + 1 < shown.Entries.Count ? shown.Drawn(found + 1).Top : at + height;
        }
        return ScrollWithin(y);
    }

    /// <summary>Scrolls the preview to a place, as far as the page reaches; whether it moved.</summary>
    private bool ScrollWithin(double y)
    {
        Vector to = new(0, Math.Max(0, Math.Min(y, Extent.Height - Viewport.Height)));
        if (to == Offset)
        {
            return false;
        }
        Vector before = Offset;
        page?.Jump();
        Offset = to;
        return Offset != before;
    }

    /// <summary>A link clicked: a web address in the person's browser, a heading of this file scrolled to, another file
    /// opened in the editor (one written from the folder's root when it begins with a slash).</summary>
    private void Follow(Uri target)
    {
        if (target.IsAbsoluteUri)
        {
            area.Browse(target);
            return;
        }
        string written = target.OriginalString;
        int hash = written.IndexOf('#', StringComparison.Ordinal);
        string path = hash >= 0 ? written[..hash] : written;
        string anchor = hash >= 0 ? Uri.UnescapeDataString(written[(hash + 1)..]) : "";
        if (path.Length == 0)
        {
            ScrollTo(anchor);
            return;
        }
        if (FileOf(path) is { } file)
        {
            area.OpenLinked(file);
        }
    }

    /// <summary>Scrolls to a heading by its anchor, as written or as GitHub makes one of the words written.</summary>
    public bool ScrollTo(string anchor)
    {
        if (page is not { } shown)
        {
            return false;
        }
        string made = Markdown.Slug(anchor);
        int index = -1;
        for (int i = 0; i < shown.Entries.Count && index < 0; i++)
        {
            index = shown.Entries[i].Anchor == anchor ? i : -1;
        }
        for (int i = 0; i < shown.Entries.Count && index < 0; i++)
        {
            index = shown.Entries[i].Anchor == made ? i : -1;
        }
        if (index < 0)
        {
            return false;
        }
        Lead();
        ScrollWithin(Offset.Y + shown.Bounds.Top + shown.Drawn(index).Top);
        return true;
    }

    /// <summary>The file a link or an image names from the previewed file's folder, or from the open folder's root for one
    /// that begins with a slash; null for a link that names none.</summary>
    private string? FileOf(string written)
    {
        if (document is null)
        {
            return null;
        }
        string relative = Uri.UnescapeDataString(written.Split('?', 2)[0]);
        string rest = relative.TrimStart('/');
        // Still rooted (a drive, a share's \\host): none of the folder's, and resolving it would reach that host.
        if (Path.IsPathRooted(rest) || rest.StartsWith('\\'))
        {
            return null;
        }
        string? from = relative.StartsWith('/') ? area.Root() : Path.GetDirectoryName(document.Path);
        if (from is null)
        {
            return null;
        }
        try
        {
            // Climbed out by its dots to an automount root (../../net/host), it is no file of the folder's to ask about.
            string combined = Path.Combine(from, rest);
            return FoundPaths.Askable(combined, [from]) ? PathNames.Canonical(combined) : null;
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The file of an image the preview draws: one of an image type, there, inside the open folder once its links
    /// are resolved; never a web address, which nothing here fetches.</summary>
    private string? ImageFile(string target)
    {
        if (area.Root() is not { } root || MarkdownPage.Local(target) is not { } written)
        {
            return null;
        }
        return FileOf(written) is { } file && AssetPreview.KindOf(file) == AssetKind.Image && PathNames.IsUnder(file, PathNames.Canonical(root)) && File.Exists(file)
            ? file
            : null;
    }

    /// <summary>A picture's decode off the window's thread, once while the preview is shown, its size and pixels held
    /// to an image preview's limits; null when it could not be read.</summary>
    private async Task<Bitmap?> LoadAsync(string file)
    {
        if (!pictures.TryGetValue(file, out Task<AssetPreview?>? loading))
        {
            loading = BackgroundWork.Run(() =>
            {
                try
                {
                    return AssetPreview.Load(file);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    return (AssetPreview?)null;
                }
            });
            pictures[file] = loading;
        }
        Dictionary<string, Task<AssetPreview?>> asked = pictures;
        AssetPreview? picture = await loading;
        if (asked != pictures)
        {
            // Cleared while it was read: nothing shows it now.
            picture?.Dispose();
            return null;
        }
        return picture?.Bitmap;
    }

    /// <summary>A diagram's drawing off the window's thread, once for a text and a look while the preview is shown.</summary>
    private Task<MermaidRender> RenderDiagramAsync(string source, MermaidTheme theme)
    {
        (string Source, MermaidTheme Theme) key = (source, theme);
        if (!diagrams.TryGetValue(key, out Task<MermaidRender>? rendering))
        {
            if (diagrams.Count >= MostDiagramsKept)
            {
                diagrams.Clear();
            }
            DiagramsRendered++;
            rendering = BackgroundWork.Run(() => MermaidDrawings.Render(source, theme));
            diagrams[key] = rendering;
        }
        return rendering;
    }
}
