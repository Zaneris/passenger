using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Asks which of Passenger's keymaps to put an imported keymap's changes over, when its parent is none of them.
/// Choosing one closes with that preset; Cancel or Escape with null.</summary>
public sealed class KeymapImportPresetDialog : IdeWindow
{
    private readonly ListBox list;

    public KeymapImportPresetDialog(string? parent)
    {
        this[ShownWords.TitleProperty] = ImportWords.ChoosePresetTitle;
        DialogWidths.Fix(this, DialogWidths.Question);
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = SettingsDialog.KeymapChoices.Select(p => new PresetChoice(p)).ToArray(),
            SelectedIndex = 0,
        };
        ReusedRows.Use(list, Row);
        ListKeys.Act(list, new ListActs { Open = Choose });
        ShownWords.SetName(list, ImportWords.ChoosePresetTitle);
        TextBlock about = new WrappingWords
        {
            Classes = { StyleClasses.Muted },
            Margin = new Avalonia.Thickness(0, 0, 0, Gaps.Wide),
            [ShownWords.TextProperty] = ImportWords.ChoosePresetAbout(Words.Verbatim(parent ?? string.Empty)),
        };
        Button next = DialogFooter.Default();
        next.Click += (_, _) => Choose();
        Content = DialogFooter.Page(new StackPanel
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = Gaps.Normal,
            Children = { about, list },
        }, DialogFooter.OkCancel(next, () => Close(null)));
        FirstKeys = list;
    }

    /// <summary>The list of Passenger's keymaps.</summary>
    public ListBox Presets => list;

    private void Choose()
    {
        if (list.SelectedItem is PresetChoice chosen)
        {
            Close(chosen.Preset);
        }
    }

    private static Control Row()
    {
        TextBlock name = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center });
        return new Border { Height = ListRow.Height, Child = name }.Showing<PresetChoice>(choice =>
            name.Text = DefaultKeymaps.NameOf(choice.Preset));
    }

    private sealed record PresetChoice(KeymapPreset Preset);
}
