using Avalonia.Controls;
using Avalonia.Interactivity;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The line separator, encoding and indentation: the status bar's widgets, and File, File Encoding, File
/// Indentation and Line Separators. A line separator chosen converts every break and writes the file. An encoding chosen
/// is taken at once when nothing changes; otherwise a question, Reload (the file's bytes read again in it) or Convert
/// (the text written in it), warning before either loses something. Each is one undoable step, its undo and redo
/// reaching the file as it did. An indentation chosen is how the file indents from then on, its text left as it is; a
/// conversion writes every line's indentation in tabs or spaces as one undoable step.</summary>
public partial class MainWindow
{
    private void AddFileProperties()
    {
        actions!.Add(new IdeAction(A.FileEncoding, ActionTitles.FileEncoding, ActionGroups.Ide, _ => ShowEncodingMenu())
        {
            WhyNot = Unchangeable,
            Menus = [new MenuPlace("File", 2, 0)],
        });
        actions.Add(new IdeAction(A.FileIndentation, ActionTitles.FileIndentation, ActionGroups.Ide, _ => ShowIndentMenu())
        {
            WhyNot = Refusals.NeedsLines,
            Menus = [new MenuPlace("File", 2, 2)],
            Words = ["Indent Using Tabs", "Indent Using Spaces", "Tab Size"],
        });
        foreach ((string id, bool tabs) in (ReadOnlySpan<(string, bool)>)[(A.ConvertIndentationToTabs, true), (A.ConvertIndentationToSpaces, false)])
        {
            actions.Add(new IdeAction(id, tabs ? ActionTitles.ConvertIndentationToTabs : ActionTitles.ConvertIndentationToSpaces, ActionGroups.Ide, context => ConvertIndentation(context.File!, tabs))
            {
                WhyNot = context => Refusals.NeedsLines(context) ?? context.File!.WhyNotConverted(tabs),
                Words = [tabs ? "Tabify" : "Untabify"],
            });
        }
        for (int i = 0; i < LineSeparators.All.Count; i++)
        {
            LineSeparator separator = LineSeparators.All[i];
            // The file's own is checked (MenuChoice), and choosing it again changes nothing.
            actions.Add(new IdeAction(LineSeparatorAction(separator), LineSeparatorTitle(separator), ActionGroups.LineSeparators, context =>
            {
                if (context.File!.Separator != separator)
                {
                    ConvertLineSeparators(context.File, separator);
                }
            })
            {
                WhyNot = Unchangeable,
                IsChecked = context => context.File?.Separator == separator,
                Menus = [new MenuPlace("File/Line Separators", 0, i)],
            });
        }
        Editors.Opened += (_, document) =>
        {
            document.WriteFailed += (_, problem) => status.Text = problem;
            // The widgets follow the file's encoding (saved as UTF-8, a BOM added on disk) and the .editorconfig their tips read.
            document.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(OpenDocument.EncodingName) or nameof(OpenDocument.Conventions) && Editors.Active == document)
                {
                    status.ShowStorage(document);
                }
            };
        };
    }

    private static string LineSeparatorAction(LineSeparator separator) => separator switch
    {
        LineSeparator.CRLF => A.LineSeparatorsCrlf,
        LineSeparator.CR => A.LineSeparatorsCr,
        _ => A.LineSeparatorsLf,
    };

    /// <summary>A line separator's item in the Line Separators menu, its break escaped: "LF - Unix and macOS (\n)".</summary>
    private static Words LineSeparatorTitle(LineSeparator separator) => separator switch
    {
        LineSeparator.CRLF => ActionTitles.LineSeparatorsCrlf(separator.Escaped()),
        LineSeparator.CR => ActionTitles.LineSeparatorsCr(separator.Escaped()),
        _ => ActionTitles.LineSeparatorsLf(separator.Escaped()),
    };

    /// <summary>Why the file's line separator and encoding cannot change: none is open, or it is read-only.</summary>
    private static Words? Unchangeable(ActionContext context) =>
        context.File is not { } file ? Refusals.NoFile : file.ReadOnlyWhy;


    /// <summary>The line separator popup: the Line Separators menu, the file's own checked.</summary>
    private void OnLineSeparatorClicked(object? sender, RoutedEventArgs e)
    {
        ActionContext context = actions!.Context();
        List<Control> items = [.. LineSeparators.All.Select(s => FlyoutEntry(new MenuEntry(LineSeparatorAction(s)), context))];
        Open(new ContextMenu { ItemsSource = items }, LineSeparatorButton);
    }

    private void OnEncodingClicked(object? sender, RoutedEventArgs e) => Request(A.FileEncoding);

    private void OnIndentClicked(object? sender, RoutedEventArgs e) => Request(A.FileIndentation);

    private void OnCaretClicked(object? sender, RoutedEventArgs e) => Request(A.GoToLine);

    /// <summary>The indentation popup over the status bar's widget: a tab and the widths of spaces offered, then the one
    /// the file has with none chosen, the one in force checked.</summary>
    private void ShowIndentMenu()
    {
        if (Editors.Active is not { HoldsText: true } document)
        {
            return;
        }
        IndentOptions now = document.Indentation.Options;
        bool chosen = document.ChosenIndent is not null;
        List<Control> items = [.. Workspace.FileIndent.Offered(now).Select(offered => MenuChoice.Of(Workspace.FileIndent.NameOf(offered),
            chosen && offered.UseTabs == now.UseTabs && (offered.UseTabs || offered.Size == now.Size), () => ChooseIndent(document, offered)))];
        items.Add(new Separator());
        items.Add(MenuChoice.Of(WindowWords.AutomaticIndent(document.Unchosen.Shown), !chosen, () => ChooseIndent(document, null)));
        ActionContext context = actions!.Context();
        items.Add(new Separator());
        items.Add(FlyoutEntry(new MenuEntry(A.ConvertIndentationToTabs), context));
        items.Add(FlyoutEntry(new MenuEntry(A.ConvertIndentationToSpaces), context));
        Open(new ContextMenu { ItemsSource = items }, IndentButton);
    }

    /// <summary>Converts every line's indentation to tabs or spaces at the file's indent size, as one undoable step, and
    /// says how many lines it changed and how the file indents now.</summary>
    private void ConvertIndentation(OpenDocument document, bool tabs)
    {
        string kind = tabs ? "tabs" : "spaces";
        (int lines, int inStrings) = document.ConvertIndentation(tabs);
        Words said = lines == 0 ? WindowWords.IndentationAlready(document.Name, kind)
            : tabs ? WindowWords.IndentationToTabs(lines, document.Name) : WindowWords.IndentationToSpaces(lines, document.Name, document.Indentation.Options.Size);
        said = inStrings == 0 ? said : Clauses.Then(said, WindowWords.LinesInStringsLeft(inStrings));
        status.Text = said;
        ActionWork.Tell(true, said);
    }

    private void ChooseIndent(OpenDocument document, IndentOptions? options)
    {
        document.ChosenIndent = options;
        status.Text = WindowWords.IndentsWithNow(document.Name, document.Indentation.Name);
    }

    /// <summary>The encoding popup over the status bar's widget: the encodings it lists first, then More, the file's
    /// own checked. Choosing one asks, when it changes anything, whether to reload the file in it or convert the file
    /// to it.</summary>
    private void ShowEncodingMenu()
    {
        if (Editors.Active is not { } document)
        {
            return;
        }
        string current = document.EncodingName;
        MenuItem Item(FileEncoding encoding) => MenuChoice.Of(encoding.Name, encoding.Name == current,
            () => IdeErrors.Observe(ChooseEncodingAsync(document, encoding)));
        List<Control> items = [.. FileEncoding.First.Select(Item), new Separator(), ToolWindows.ListMenus.Sub(WindowWords.MoreEncodings, FileEncoding.More.Select(Item))];
        Open(new ContextMenu { ItemsSource = items }, EncodingButton);
    }

    /// <summary>An encoding chosen: taken at once when the bytes read as the same text and the text writes as the same
    /// bytes, or when only a UTF-8 BOM comes or goes (Add BOM, Remove BOM); otherwise Reload or Convert, as the person
    /// answers, each warned against first when it would lose something.</summary>
    private async Task ChooseEncodingAsync(OpenDocument document, FileEncoding to)
    {
        if (document.ReadOnlyWhy is { } readOnly)
        {
            status.Text = readOnly;
            return;
        }
        string from = document.EncodingName;
        EncodingChange change = document.Weigh(to);
        try
        {
            if (EncodingChange.OnlyBom(document.Encoding, to))
            {
                document.ConvertTo(to);
                status.Text = WindowWords.ConvertedTo(document.Name, to.Name);
                return;
            }
            if (change is { Reload: Safety.Same, Convert: Safety.Same })
            {
                document.TakeEncoding(to);
                status.Text = WindowWords.EncodingTaken(document.Name, to.Name);
                return;
            }
            Words? answer = await new ChoiceDialog(WindowWords.ReloadOrConvertTitle(document.Name, to.Name), WindowWords.ReloadOrConvertAsked(to.Name, document.Name),
                [WindowWords.ReloadAnswer, WindowWords.ConvertAnswer], null).ShowDialog<Words?>(this);
            if (answer == WindowWords.ReloadAnswer)
            {
                if (change.OtherBom)
                {
                    status.Text = WindowWords.NotReloadedOtherBom(document.Name, to.Name);
                    return;
                }
                if (change.Reload == Safety.Unsafe && !await ConfirmAsync(WindowWords.IncompatibleEncoding(to.Name), WindowWords.NotStoredIn(document.Name, to.Name, from),
                    WindowWords.ReloadAnyway, null, lasting: false))
                {
                    return;
                }
                document.ReloadIn(to);
                status.Text = WindowWords.ReloadedIn(document.Name, to.Name);
            }
            else if (answer == WindowWords.ConvertAnswer)
            {
                if (change.Convert == Safety.Unsafe && !await ConfirmAsync(WindowWords.IncompatibleEncoding(to.Name),
                    WindowWords.DoNotConvert(to.Name, $"{change.Unheld}"), WindowWords.ConvertAnyway, null, lasting: false))
                {
                    return;
                }
                document.ConvertTo(to);
                status.Text = WindowWords.ConvertedTo(document.Name, to.Name);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Nothing changed: the file could not be read again, or written.
            status.Text = WindowWords.StillEncoding(document.Name, from, RefusedException.Of(error));
        }
    }

    /// <summary>Converts the line separators: the file saved first, then every break made the one chosen and the file
    /// written so.</summary>
    private void ConvertLineSeparators(OpenDocument document, LineSeparator to)
    {
        LineSeparator from = document.Separator;
        if (document.IsModified && !Editors.Save(document))
        {
            return;
        }
        try
        {
            document.ConvertLineSeparators(to);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Text = WindowWords.NotSaved(document.Name, RefusedException.Of(error));
            return;
        }
        status.Text = WindowWords.LineSeparatorsChanged(Words.Named(from), Words.Named(to));
    }
}
