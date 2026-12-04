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
/// and scrolled as one page. Its links open in the person's browser through the window.</summary>
public sealed class ReleaseNotesView : ScrollViewer
{
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public ReleaseNotesView(OpenDocument document, Action<Uri> browse)
    {
        Classes.Add(StyleClasses.Notes);
        Focusable = true;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        string version = ReleaseNotes.VersionOf(document.Path) ?? Product.Version;
        List<Markdown.Block> blocks = [.. Markdown.Parse(document.Text.Snapshot.ToString())];
        List<string> versions = [version];
        foreach (ReleaseNotes earlier in new ReleaseNotes(Path.GetDirectoryName(document.Path) ?? ReleaseNotes.CarriedFolder, version).Earlier())
        {
            if (earlier.Read() is { } text)
            {
                versions.Add(earlier.Version);
                blocks.AddRange([new Markdown.Rule(), new Markdown.Heading(1, ReleaseNotes.HeadingOf(earlier.Version).Shown), .. Markdown.Parse(text)]);
            }
        }
        Versions = versions;
        Image mark = new() { Classes = { StyleClasses.NotesMark }, Source = new Bitmap(AssetLoader.Open(new Uri("avares://Passenger/Assets/passenger.png"))) };
        RenderOptions.SetBitmapInterpolationMode(mark, BitmapInterpolationMode.HighQuality);
        Title = ReleaseNotes.HeadingOf(version).Shown;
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
                    [ShownWords.TextProperty] = versions.Count == 1 ? EditorWords.NotesShownAgain(MainMenu.PlaceOf("Help", ActionTitles.WhatsNew))
                        : EditorWords.NotesFollow(Plural.Listed([.. versions.Skip(1).Select(v => EditorWords.VersionsOwn(v))]), MainMenu.PlaceOf("Help", ActionTitles.WhatsNew)),
                },
            },
        });
        page = new StackPanel { Classes = { StyleClasses.NotesPage }, Children = { hero } };
        Markdown.Render(blocks, page, browse);
        Content = page;
    }

    private readonly StackPanel page;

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
    public string Title { get; }

    /// <summary>The versions whose notes the page lays, in order: its own, then its minor version's earlier ones.</summary>
    public IReadOnlyList<string> Versions { get; }

    /// <summary>The notes' blocks of words, as drawn, in order.</summary>
    public IEnumerable<MarkdownText> Blocks => page.GetLogicalDescendants().OfType<MarkdownText>();

    /// <summary>What the page says under its heading, a block a line.</summary>
    public string Text => string.Join('\n', Blocks.Select(b => b.Shown));
}
