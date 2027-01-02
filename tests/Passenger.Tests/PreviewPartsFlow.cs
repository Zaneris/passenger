using Avalonia;
using Avalonia.Input;
using Avalonia.Headless;
using Passenger.App;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.Text;
using Passenger.Xaml.Syntax;

namespace Passenger.Tests;

/// <summary>The parts of a page its preview shows one at a time (#3107), checked alike for Avalonia's and WPF's previewers over
/// one page: a tab shown by a press and by the caret in it, one inside another, held as the page is edited, never written to
/// what it is bound to; a tab the text doesn't write; and an expander.</summary>
internal static class PreviewPartsFlow
{
    /// <summary>The page's content, in a window or a user control of either framework: a tab control bound both ways to a list's
    /// choice, one of the second tab's own, an expander, and tabs made from a text's letters.</summary>
    /// <param name="kept">The binding to the list's choice, as the framework writes it.</param>
    /// <param name="letters">The binding to a text, whose letters the last tabs are made of.</param>
    public static string Content(string kept, string letters) => $$"""
        <StackPanel Margin="12">
          <ListBox x:Name="Kept" SelectedIndex="0"><ListBoxItem>a</ListBoxItem><ListBoxItem>b</ListBoxItem></ListBox>
          <TabControl SelectedIndex="{{kept}}">
            <TabItem Header="One"><TextBlock Text="First" /></TabItem>
            <TabItem Header="Two">
              <TabControl>
                <TabItem Header="Near"><TextBlock Text="Inner first" /></TabItem>
                <TabItem Header="Far"><TextBlock Text="Inner second" /></TabItem>
              </TabControl>
            </TabItem>
          </TabControl>
          <Expander Header="More"><TextBlock Text="Folded" /></Expander>
          <TextBlock x:Name="Letters" Text="AB" />
          <TabControl x:Name="Made" ItemsSource="{{letters}}" />
        </StackPanel>
        """;

    public static void Check(MainWindow window, OpenDocument document, XamlPreview preview, XamlPreviewPane pane, CodeEditor editor)
    {
        string page = document.Text.Snapshot.ToString();
        string Text() => document.Text.Snapshot.ToString();
        PreviewElement? Placed(string tag) => preview.Elements.FirstOrDefault(e => e.Tag.Start == Text().IndexOf(tag, StringComparison.Ordinal));
        bool Drawn(string tag) => Placed(tag) is { Box.Width: > 0 };
        void Shows(string tag, string why) => Ui.WaitFor(() => Drawn(tag), () => $"{tag} drawn {why}, among {string.Join(", ", preview.Elements.Select(e => Text()[e.Tag.Start..Math.Min(Text().Length, e.Tag.End)]))} ({preview.Status} {preview.Error})", TimeSpan.FromSeconds(60));
        void Press(Point at)
        {
            Point inside = pane.Frame.TranslatePoint(at, window) ?? throw new InvalidOperationException("The preview's frame is not on the window");
            window.MouseDown(inside, MouseButton.Left);
            window.MouseUp(inside, MouseButton.Left);
            Ui.Settle();
        }
        string? ValueOf(string tag, string property)
        {
            TextSnapshot text = document.Text.Snapshot;
            XmlElement element = XmlTree.Parse(Text()).Elements.First(e => e.Start == Text().IndexOf(tag, StringComparison.Ordinal));
            return Ui.Await(preview.PropertiesOfAsync(text, element), $"what the preview says of {tag}")?.FirstOrDefault(v => v.Name == property)?.Value;
        }

        const string First = "<TextBlock Text=\"First\"";
        const string InnerFirst = "<TextBlock Text=\"Inner first\"";
        const string InnerSecond = "<TextBlock Text=\"Inner second";
        const string Folded = "<TextBlock Text=\"Folded\"";
        Shows(First, "as the page opens");
        Assert.False(Drawn(InnerFirst) || Drawn(Folded), "A tab not chosen, or an expander closed, is drawn as the page opens");

        // A press on a tab shows it, and goes to it in the XAML as any element's does.
        Press(Placed("<TabItem Header=\"Two\"")!.Box.Center);
        Shows(InnerFirst, "once its tab is pressed");
        Assert.False(Drawn(First), "The tab shown before is still drawn");
        Assert.Equal(Text().IndexOf("<TabItem Header=\"Two\"", StringComparison.Ordinal), editor.Selections.Primary.Caret);

        // The caret in a tab's contents shows the tab and the one that holds it.
        Press(Placed("<TabItem Header=\"One\"")!.Box.Center);
        Shows(First, "once its tab is pressed");
        Ui.PlaceAfter(editor, "Text=\"Inner sec");
        Shows(InnerSecond, "once the caret is in it, two tabs deep");
        Ui.PlaceAfter(editor, "Text=\"Fold");
        Shows(Folded, "once the caret is in it, its expander closed");

        // What is chosen holds as the page is edited and drawn again.
        Assert.Equal(page, Text());
        XamlTests.Replace(editor, "Text=\"Inner second\"", "Text=\"Inner second, edited\"");
        Shows("<TextBlock Text=\"Inner second, edited\"", "in its tab once edited");
        Assert.True(Drawn(Folded), "The expander closed as the page was drawn again");
        string edited = Text();

        // An expander's own button closes it again.
        Rect more = Placed("<Expander")!.Box;
        Press(new Point(more.X + 12, more.Y + 12));
        Ui.WaitFor(() => preview.Elements.Count > 0 && !Drawn(Folded), () => $"the expander closed by a press on it, the caret at {editor.Selections.Primary.Caret} and its tag at {Text().IndexOf("<Expander", StringComparison.Ordinal)}, its box {more}, the frame {preview.FrameSize} ({preview.Status})", TimeSpan.FromSeconds(60));

        // The choice is the preview's: the list the tabs are bound to keeps its own.
        Ui.WaitFor(() => ValueOf("<ListBox", "SelectedIndex") == "0", () => $"the list bound both ways to the tabs at its first item, not {ValueOf("<ListBox", "SelectedIndex")}", TimeSpan.FromSeconds(60));

        // Tabs made from a list have no place in the text, and still switch.
        Rect made = Placed("<TabControl x:Name=\"Made\"")!.Box;
        for (double x = made.X + 10; x < made.Right && ValueOf("<TabControl x:Name=\"Made\"", "SelectedIndex") is not "1"; x += 10)
        {
            Press(new Point(x, made.Y + 14));
            Ui.WaitFor(() => ValueOf("<TabControl x:Name=\"Made\"", "SelectedIndex") is not null, () => $"what the preview says of the made tabs ({preview.Status})", TimeSpan.FromSeconds(60));
        }
        Ui.WaitFor(() => ValueOf("<TabControl x:Name=\"Made\"", "SelectedIndex") == "1", "a press on the second tab made from a list to show it", TimeSpan.FromSeconds(60));
        Assert.Equal(edited, Text());
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(page, Text());
    }
}
