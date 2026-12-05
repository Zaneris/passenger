using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The IDE's internal errors: those caught since the last Clear All, each once with how many times it came,
/// the chosen one's details under them, and the log a button away; resized from its corner, its details taking the height
/// it gains.</summary>
public sealed class ErrorsPopup : UserControl
{
    private readonly ListBox list;
    private readonly TextBlock occurred;
    private readonly TextBox details;

    /// <param name="unlisted">The errors that came once the list was full, which only the log has.</param>
    public ErrorsPopup(IReadOnlyList<IdeError> errors, int unlisted)
    {
        Width = PopupFrame.Wide;
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
            Height = 150,
            ItemsSource = errors,
        };
        ReusedRows.Use(list, Row);
        occurred = new TextBlock { Classes = { StyleClasses.Muted } };
        details = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.NoWrap,
            AcceptsReturn = true,
            Height = 220,
            Classes = { StyleClasses.Code },
        };

        Button clear = new() { [ShownWords.ContentProperty] = WindowWords.ClearAll };
        clear.Click += (_, _) =>
        {
            IdeErrors.Clear();
            Done?.Invoke(this, EventArgs.Empty);
        };
        Button log = new() { [ShownWords.ContentProperty] = ActionTitles.ShowLog(FileManager.Name) };
        log.Click += (_, _) => LogAsked?.Invoke(this, EventArgs.Empty);
        Button report = new() { Name = ReportName, [ShownWords.ContentProperty] = WindowWords.ReportError, [ShownWords.TipProperty] = WindowWords.ReportErrorTip };
        report.Click += (_, _) =>
        {
            if (list.SelectedItem is IdeError chosen)
            {
                ReportAsked?.Invoke(this, chosen);
            }
        };
        Button close = DialogFooter.Default(SharedWords.Close);
        close.Click += (_, _) => Done?.Invoke(this, EventArgs.Empty);
        list.SelectionChanged += (_, _) =>
        {
            IdeError? chosen = list.SelectedItem as IdeError;
            details.Text = chosen?.Details ?? string.Empty;
            occurred[ShownWords.TextProperty] = chosen is null ? null : Occurred(chosen);
            report.IsEnabled = chosen is not null;
        };
        list.SelectedIndex = errors.Count - 1;
        report.IsEnabled = list.SelectedItem is not null;
        Content = new Border
        {
            Classes = { StyleClasses.Popup },
            Padding = PopupFrame.Inset,
            Child = PopupFrame.Resizable(new StackPanel
            {
                Spacing = Gaps.Wide,
                Children =
                {
                    new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = WindowWords.IdeInternalErrors },
                    new WrappingWords
                    {
                        Classes = { StyleClasses.Muted },
                        [ShownWords.TextProperty] = unlisted == 0 ? WindowWords.ErrorsCaught : WindowWords.ErrorsCaughtMore(unlisted, IdeErrors.Limit),
                    },
                    list,
                    occurred,
                    details,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = Gaps.Normal,
                        Children = { log, report, clear, close },
                    },
                },
            }, this, details),
        };
    }

    /// <summary>The name of its Report button, which a screenshot's step clicks.</summary>
    public const string ReportName = "ReportButton";

    /// <summary>Report clicked, with the error chosen.</summary>
    public event EventHandler<IdeError>? ReportAsked;

    /// <summary>Raised when the popup is done with, by Close or Clear All.</summary>
    public event EventHandler? Done;

    /// <summary>An error's row: when it came, its kind and message on one line, and how often it came at the right.</summary>
    private static Control Row()
    {
        TextBlock count = new()
        {
            Classes = { StyleClasses.Muted },
            Margin = new Thickness(Gaps.Wide, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            [DockPanel.DockProperty] = Dock.Right,
        };
        TextBlock what = new()
        {
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return new DockPanel { Children = { count, what } }.Showing<IdeError>(error =>
        {
            count[ShownWords.TextProperty] = error.Count == 1 ? null : WindowWords.ErrorTimes(error.Count);
            what[ShownWords.TextProperty] = WindowWords.ErrorRow(error.At, error.Kind, error.Worded ?? Words.Verbatim(error.Message.ReplaceLineEndings(" ")));
        });
    }

    /// <summary>The line over an error's details: how often it came, and when.</summary>
    private static Words Occurred(IdeError error) => error.Count == 1
        ? WindowWords.OccurredOnce(error.At)
        : WindowWords.OccurredTimes(error.Count, error.At, error.Last);

    /// <summary>Show Log in Finder (Explorer on Windows) clicked.</summary>
    public event EventHandler? LogAsked;
}
