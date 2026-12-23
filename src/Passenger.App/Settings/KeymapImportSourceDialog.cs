using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Import Keymap: Rider's and IntelliJ IDEA's custom keymaps found on this machine, each by its name and the
/// product it belongs to, the one that product has active marked; Choose File… picks another. Choosing one closes with
/// the keymap read; Cancel or Escape with null. A file that is no keymap stays open and says why.</summary>
public sealed class KeymapImportSourceDialog : IdeWindow
{
    private readonly ListBox list;
    private readonly EmptyState empty = new(ImportWords.NoKeymapsFound);
    private readonly TextBlock problem = new WrappingWords { Classes = { StyleClasses.Error }, IsVisible = false };
    private bool choosing;

    public KeymapImportSourceDialog(IReadOnlyList<FoundKeymap> found)
    {
        this[ShownWords.TitleProperty] = ImportWords.ImportKeymapTitle;
        DialogWidths.Fix(this, DialogWidths.Wide);
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
            MaxHeight = ListRow.Height * 10,
            ItemsSource = found,
            SelectedIndex = found.Count > 0 ? 0 : -1,
        };
        ReusedRows.Use(list, Row);
        ListKeys.Act(list, new ListActs { Open = ChooseListed });
        empty.IsVisible = found.Count == 0;
        ShownWords.SetName(list, ImportWords.ImportKeymapTitle);
        Border table = new() { Classes = { StyleClasses.Framed }, ClipToBounds = true, Child = new Panel { Children = { list, empty } } };
        TextBlock about = new WrappingWords
        {
            Classes = { StyleClasses.Muted },
            Margin = new Avalonia.Thickness(0, 0, 0, Gaps.Wide),
            [ShownWords.TextProperty] = ImportWords.ImportKeymapAbout,
        };
        Button chooseFile = new() { Name = "ChooseKeymapFile", [ShownWords.ContentProperty] = ImportWords.ChooseKeymapFile };
        chooseFile.Click += (_, _) => IdeErrors.Observe(ChooseFileAsync());
        Button next = DialogFooter.Default();
        next.Click += (_, _) => ChooseListed();
        ToolButtons.Grey(next, found.Count == 0 ? ImportWords.NoKeymapsFound : null);
        list.SelectionChanged += (_, _) => ToolButtons.Grey(next, list.SelectedItem is FoundKeymap ? null : ImportWords.NoKeymapsFound);
        Content = DialogFooter.Page(new StackPanel
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = Gaps.Normal,
            Children = { about, table, problem },
        }, DialogFooter.Bar(DialogFooter.Of(next, DialogFooter.Cancel(() => Close(null)), chooseFile)));
        FirstKeys = found.Count > 0 ? list : chooseFile;
    }

    /// <summary>The list of found keymaps.</summary>
    public ListBox Keymaps => list;

    /// <summary>Reads a picked file and closes with its keymap, or stays open saying why it was refused.</summary>
    public async Task TakeAsync(string path)
    {
        try
        {
            IntelliJKeymap keymap = await BackgroundWork.Run(() =>
                JetBrainsIdeKeymaps.Resolved(JetBrainsIdeKeymaps.ProductOf(path), JetBrainsKeymaps.Read(path)));
            Close(keymap);
        }
        catch (Exception error) when (error is MalformedException or IOException or UnauthorizedAccessException)
        {
            Words why = error is IWordedFailure worded ? worded.Why : ImportWords.KeymapFileUnread;
            ShownWords.Set(problem, TextBlock.TextProperty, why);
            problem.IsVisible = true;
        }
    }

    private void ChooseListed()
    {
        if (choosing)
        {
            return;
        }
        if (list.SelectedItem is FoundKeymap chosen)
        {
            choosing = true;
            IdeErrors.Observe(ChooseListedAsync(chosen));
        }
    }

    /// <summary>Closes with the chosen keymap, its built-in parent read under the actions it lists where that parent can
    /// be read from the install.</summary>
    private async Task ChooseListedAsync(FoundKeymap chosen)
    {
        try
        {
            IntelliJKeymap keymap = await BackgroundWork.Run(() => JetBrainsIdeKeymaps.Resolved(chosen.Product, chosen.Keymap));
            Close(keymap);
        }
        finally
        {
            choosing = false;
        }
    }

    private async Task ChooseFileAsync()
    {
        if (await Pickers.FileAsync(this, ImportWords.ChooseKeymapFile, JetBrainsKeymaps.Root(),
            [Pickers.Type(ImportWords.KeymapFileTypes, ["*.xml"])]) is { } path)
        {
            await TakeAsync(path);
        }
    }

    private static Control Row()
    {
        TextBlock name = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis });
        TextBlock product = ListRow.BesideText();
        TextBlock active = ListRow.DetailText();
        ShrinkingRow.SetKeepsWidth(active, true);
        return new ShrinkingRow { Height = ListRow.Height, Children = { name, product, active } }.Showing<FoundKeymap>(found =>
        {
            name.Text = found.Keymap.Name;
            product.Text = found.Product;
            ShownWords.Set(active, TextBlock.TextProperty, found.Active ? ImportWords.KeymapActive : null);
            active.IsVisible = found.Active;
        });
    }
}
