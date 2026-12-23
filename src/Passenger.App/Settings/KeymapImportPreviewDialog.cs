using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>What importing a keymap would do: each action whose shortcuts would change, each listed Rider action Passenger
/// has no counterpart for, and each shortcut Passenger has no notation for. Import closes with true; Cancel or Escape
/// with false.</summary>
public sealed class KeymapImportPreviewDialog : IdeWindow
{
    public KeymapImportPreviewDialog(IntelliJKeymap file, KeymapImportPlan plan, Func<string, Words> titleOf)
    {
        this[ShownWords.TitleProperty] = ImportWords.PreviewKeymapTitle(Words.Verbatim(file.Name));
        DialogWidths.Fix(this, DialogWidths.Wide);
        List<PreviewRow> rows = Rows(plan, titleOf);
        ListBox list = new()
        {
            Classes = { StyleClasses.Tree },
            MaxHeight = ListRow.Height * 12,
            ItemsSource = rows,
        };
        ReusedRows.Use(list, Row);
        ListRow.Headings(list, item => item is PreviewRow { Heading: not null });
        ShownWords.SetName(list, ImportWords.PreviewChanges);
        TextBlock about = new WrappingWords
        {
            Classes = { StyleClasses.Muted },
            [ShownWords.TextProperty] = ImportWords.PreviewKeymapAbout(Words.Verbatim(DefaultKeymaps.NameOf(plan.Preset!.Value))),
        };
        StackPanel page = new()
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = Gaps.Normal,
            Children = { about },
        };
        if (plan.AsksPreset || KeymapImport.PresetOf(plan.Parent) is null)
        {
            page.Children.Add(new WrappingWords
            {
                Classes = { StyleClasses.Muted },
                [ShownWords.TextProperty] = ImportWords.PreviewUnknownParent(Words.Verbatim(plan.Parent ?? string.Empty),
                    Words.Verbatim(DefaultKeymaps.NameOf(plan.Preset.Value))),
            });
        }
        if (plan.Changes.Count == 0)
        {
            page.Children.Add(new TextBlock { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = ImportWords.PreviewNoChanges });
        }
        page.Children.Add(new Border { Classes = { StyleClasses.Framed }, ClipToBounds = true, Child = list });
        Button import = DialogFooter.Default(ImportWords.Import);
        import.Name = "ImportKeymap";
        import.Click += (_, _) => Close(true);
        Content = DialogFooter.Page(page, DialogFooter.OkCancel(import, () => Close(false)));
        FirstKeys = import;
        Changes = [.. plan.Changes.Select(c => c.Action)];
        LeftOut = plan.LeftOut;
        Unreadable = plan.Unreadable;
    }

    /// <summary>The actions whose shortcuts the preview lists as changing.</summary>
    public IReadOnlyList<string> Changes { get; }

    /// <summary>The Rider actions the preview lists as having no counterpart.</summary>
    public IReadOnlyList<string> LeftOut { get; }

    /// <summary>The shortcuts the preview lists as unreadable.</summary>
    public IReadOnlyList<string> Unreadable { get; }

    private static List<PreviewRow> Rows(KeymapImportPlan plan, Func<string, Words> titleOf)
    {
        List<PreviewRow> rows = [];
        if (plan.Changes.Count > 0)
        {
            rows.Add(new PreviewRow(ImportWords.PreviewChanges, null, null));
            foreach (KeymapImportChange change in plan.Changes)
            {
                rows.Add(new PreviewRow(null, titleOf(change.Action), ImportWords.PreviewChange(Shown(change.Before), Shown(change.After))));
            }
        }
        if (plan.LeftOut.Count > 0)
        {
            rows.Add(new PreviewRow(ImportWords.PreviewLeftOut, null, null));
            foreach (string id in plan.LeftOut)
            {
                rows.Add(new PreviewRow(null, Words.Verbatim(id), null));
            }
        }
        if (plan.Unreadable.Count > 0)
        {
            rows.Add(new PreviewRow(ImportWords.PreviewUnreadable, null, null));
            foreach (string shortcut in plan.Unreadable)
            {
                rows.Add(new PreviewRow(null, Words.Verbatim(shortcut), null));
            }
        }
        return rows;
    }

    /// <summary>An action's shortcuts as the preview and a clash show them.</summary>
    internal static Words Shown(string[] shortcuts) => shortcuts.Length == 0
        ? ImportWords.PreviewUnbound
        : Words.Joined(", ", [.. shortcuts.Select(ShortcutWords)]);

    private static Words ShortcutWords(string notation)
    {
        try
        {
            return MouseShortcut.IsMouse(notation) ? KeyWords.Of(MouseShortcut.Parse(notation)) : KeyWords.Of(Shortcut.Parse(notation));
        }
        catch (Exception error) when (error is FormatException or ArgumentException or MalformedException)
        {
            return Words.Verbatim(notation);
        }
    }

    private static Control Row()
    {
        TextBlock heading = ListRow.Heading();
        TextBlock name = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis });
        TextBlock detail = ListRow.DetailText();
        ShrinkingRow line = new() { Height = ListRow.Height, Children = { name, detail } };
        Panel row = new() { Children = { heading, line } };
        return row.Showing<PreviewRow>(item =>
        {
            heading.IsVisible = item.Heading is not null;
            line.IsVisible = item.Heading is null;
            if (item.Heading is { } words)
            {
                ShownWords.Set(heading, TextBlock.TextProperty, words);
            }
            else
            {
                ShownWords.Set(name, TextBlock.TextProperty, item.Title);
                ShownWords.Set(detail, TextBlock.TextProperty, item.Detail);
                detail.IsVisible = item.Detail is not null;
            }
        });
    }

    private sealed record PreviewRow(Words? Heading, Words? Title, Words? Detail);
}
