using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Asks what to keep when an imported action already has shortcuts in the preset: the preset's, the imported
/// ones, or both, for this action alone or for every remaining clash. Cancel or Escape closes with null.</summary>
public sealed class KeymapImportClashDialog : IdeWindow
{
    private readonly CheckBox forAll = new() { Name = "ClashForAll", [ShownWords.ContentProperty] = ImportWords.ClashForAll };

    public KeymapImportClashDialog(KeymapImportChange change, Words action, KeymapPreset preset)
    {
        Button keepBase = new() { Name = "KeepBase", [ShownWords.ContentProperty] = ImportWords.KeepBase };
        Button keepImported = DialogFooter.Default(ImportWords.KeepImported);
        keepImported.Name = "KeepImported";
        Button keepBoth = new() { Name = "KeepBoth", [ShownWords.ContentProperty] = ImportWords.KeepBoth };
        keepBase.Click += (_, _) => Close(new KeymapImportClashAnswer(KeymapImportKeep.Base, forAll.IsChecked == true));
        keepImported.Click += (_, _) => Close(new KeymapImportClashAnswer(KeymapImportKeep.Imported, forAll.IsChecked == true));
        keepBoth.Click += (_, _) => Close(new KeymapImportClashAnswer(KeymapImportKeep.Both, forAll.IsChecked == true));
        Button cancel = DialogFooter.Cancel(() => Close(null));
        DialogFooter.Question(this, ImportWords.ClashTitle,
            [DialogFooter.Paragraph(ImportWords.ClashAbout(action: action, before: KeymapImportPreviewDialog.Shown(change.Before),
                preset: Words.Verbatim(DefaultKeymaps.NameOf(preset)), after: KeymapImportPreviewDialog.Shown(change.After)))],
            DialogFooter.Answers(keepImported, keepBase, keepBoth, cancel), forAll, DialogWidths.Wide);
        FirstKeys = keepImported;
        Action = change.Action;
    }

    /// <summary>The action this clash is of.</summary>
    public string Action { get; }
}

/// <summary>What the person chose for a clash, and whether that choice is for every remaining one.</summary>
public sealed record KeymapImportClashAnswer(KeymapImportKeep Keep, bool ForAll);
