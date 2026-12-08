using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Passenger.App.Updates;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Editors;

/// <summary>A group's view of release notes the app carries (What's New): Passenger's mark and the notes' title over
/// their Markdown rendered (<see cref="Markdown"/>), then each earlier version's of a patch release's minor version under
/// its own heading, newest first (<see cref="ReleaseNotes.Earlier"/>), laid as one Markdown text on the editor's ground
/// and scrolled as one page, each version's notes in the language in force where they are carried in it, else in English
/// (<see cref="ReleaseNotes.Read"/>), laid again as another is put in force. Its links open in the person's browser
/// through the window.</summary>
public sealed class ReleaseNotesView : ScrollViewer
{
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public ReleaseNotesView(OpenDocument document, Action<Uri> browse)
    {
        Classes.Add(StyleClasses.Notes);
        Focusable = true;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        this.document = document;
        this.browse = browse;
        version = ReleaseNotes.VersionOf(document.Path) ?? Product.Version;
        notes = new ReleaseNotes(Path.GetDirectoryName(document.Path) ?? ReleaseNotes.CarriedFolder, version);
        earlier = notes.Earlier();
        page = new StackPanel { Classes = { StyleClasses.NotesPage } };
        Versions = Lay();
        Image mark = new() { Classes = { StyleClasses.NotesMark }, Source = new Bitmap(AssetLoader.Open(new Uri("avares://Passenger/Assets/passenger.png"))) };
        RenderOptions.SetBitmapInterpolationMode(mark, BitmapInterpolationMode.HighQuality);
        Grid hero = new() { Classes = { StyleClasses.NotesHero }, ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        hero.Children.Add(mark);
        hero.Children.Add(new StackPanel
        {
            [Grid.ColumnProperty] = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new WrappingWords { Classes = { StyleClasses.NotesTitle }, [ShownWords.TextProperty] = ReleaseNotes.HeadingOf(version) },
                new WrappingWords
                {
                    Classes = { StyleClasses.NotesSubtitle },
                    [ShownWords.TextProperty] = Versions.Count == 1 ? EditorWords.NotesShownAgain(MainMenu.PlaceOf("Help", ActionTitles.WhatsNew))
                        : EditorWords.NotesFollow(Plural.Listed([.. Versions.Skip(1).Select(v => EditorWords.VersionsOwn(v))]), MainMenu.PlaceOf("Help", ActionTitles.WhatsNew)),
                },
            },
        });
        page.Children.Insert(0, hero);
        headed = 1;
        Content = page;
    }

    private readonly OpenDocument document;

    private readonly Action<Uri> browse;

    private readonly string version;

    private readonly ReleaseNotes notes;

    /// <summary>The minor version's earlier notes the folder carries, which the page lays beneath the version's own.</summary>
    private readonly IReadOnlyList<ReleaseNotes> earlier;

    private readonly StackPanel page;

    /// <summary>How many of the page's first controls are its head, which a language put in force leaves as they are.</summary>
    private int headed;

    /// <summary>The language the page's notes were laid in.</summary>
    private UiLanguage laidIn = UiLanguage.English;

    /// <summary>Each version's notes laid beneath the page's head, in the language in force: the version's own (the tab's text
    /// where they can no longer be read), then each earlier version's whose file still reads; the versions laid.</summary>
    private List<string> Lay()
    {
        laidIn = UiLanguage.InForce;
        List<Markdown.Block> blocks = [.. Markdown.Parse(notes.Read(laidIn) ?? document.Text.Snapshot.ToString())];
        List<string> laid = [version];
        foreach (ReleaseNotes before in earlier)
        {
            if (before.Read(laidIn) is { } text)
            {
                laid.Add(before.Version);
                blocks.AddRange([new Markdown.Rule(), new Markdown.Heading(1, ReleaseNotes.HeadingOf(before.Version).Shown), .. Markdown.Parse(text)]);
            }
        }
        page.Children.RemoveRange(headed, page.Children.Count - headed);
        Markdown.Render(blocks, page, browse);
        return laid;
    }

    /// <summary>The notes laid again in the language put in force while the page was away or as it is shown.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UiLanguage.Changed += FollowLanguage;
        if (laidIn != UiLanguage.InForce)
        {
            Lay();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UiLanguage.Changed -= FollowLanguage;
        base.OnDetachedFromVisualTree(e);
    }

    private void FollowLanguage(object? sender, EventArgs e)
    {
        if (laidIn != UiLanguage.InForce)
        {
            Lay();
        }
    }

    /// <summary>Moves through the page by an editor's move, whichever keys the keymap gives it: a line start or the
    /// text's to its top, an end to its bottom, a page or a line up or down. True once taken.</summary>
    public bool Move(string action)
    {
        switch (action)
        {
            case EditorActions.LineStart or EditorActions.TextStart:
                ScrollToHome();
                return true;
            case EditorActions.LineEnd or EditorActions.TextEnd:
                ScrollToEnd();
                return true;
            case EditorActions.PageUp:
                PageUp();
                return true;
            case EditorActions.PageDown:
                PageDown();
                return true;
            case EditorActions.Up or EditorActions.ScrollUp:
                LineUp();
                return true;
            case EditorActions.Down or EditorActions.ScrollDown:
                LineDown();
                return true;
            default:
                return false;
        }
    }

    /// <summary>The page's heading: what the notes are of.</summary>
    public string Title => ReleaseNotes.HeadingOf(version).Shown;

    /// <summary>The versions whose notes the page lays, in order: its own, then its minor version's earlier ones.</summary>
    public IReadOnlyList<string> Versions { get; }

    /// <summary>The notes' blocks of words, as drawn, in order.</summary>
    public IEnumerable<MarkdownText> Blocks => page.GetLogicalDescendants().OfType<MarkdownText>();

    /// <summary>What the page says under its heading, a block a line.</summary>
    public string Text => string.Join('\n', Blocks.Select(b => b.Shown));
}
