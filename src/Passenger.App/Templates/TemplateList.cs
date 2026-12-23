using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Templates;

/// <summary>What the New Project and New Item dialogs share around their lists of templates: the list's pane and width, a
/// row's words, the row as the list shows it, and the line saying why a Create, an install or the templates' read failed.</summary>
internal static class TemplateList
{
    /// <summary>How wide the list beside a dialog's page stands, room for a template's name and its mark.</summary>
    public const double Width = 280;

    /// <summary>The pane down a dialog's left: its search over the list, and the list with what shows while it is read.</summary>
    public static Border Pane(TextBox search, Control list, Control loading)
    {
        search.Margin = new Thickness(Gaps.Normal, Gaps.Normal, Gaps.Normal, Gaps.Small);
        DockPanel.SetDock(search, Dock.Top);
        Border pane = new()
        {
            Width = Width,
            BorderThickness = Hairlines.After,
            Child = new DockPanel { Children = { search, new Panel { Children = { list, loading } } } },
        };
        pane.Bind(Border.BorderBrushProperty, pane.GetResourceObservable(TokenKeys.Divider));
        return pane;
    }

    /// <summary>How a dialog says its templates could not be read.</summary>
    public static Words Unread(Exception error) => TemplateWords.Unread(RefusedException.Of(error));

    /// <summary>A row's words: its name, trimmed to its room, and its detail at its right (where it comes from, "Not
    /// installed"), which gives way first.</summary>
    public static (ShrinkingRow Named, TextBlock Name, TextBlock Mark) Named()
    {
        TextBlock name = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        TextBlock mark = ListRow.DetailText();
        return (new ShrinkingRow { Children = { name, mark } }, name, mark);
    }

    /// <summary>A row as the list shows it, around its words, as tall as every list's row (<see cref="ListRow.Height"/>)
    /// whatever script its words are in.</summary>
    public static Border Row(Control named) => new() { Height = ListRow.Height, Padding = new Thickness(Gaps.Small, 0), Child = named };

    /// <summary>The Type row New Project and New Item choose a family's template in, and its chooser: each Type by its name,
    /// with the mark <paramref name="mark"/> gives it ("Not installed", "Windows only"), greyed with its tip saying why for
    /// one <paramref name="refused"/> gives words for.</summary>
    public static (ComboBox Chooser, Control Row) TypeRow(Func<ProjectTemplate, Words?> refused, Func<ProjectTemplate, Words?> mark)
    {
        ComboBox chooser = new FormDropDown();
        ReusedRows.Use(chooser, () =>
        {
            (ShrinkingRow named, TextBlock name, TextBlock marked) = Named();
            return named.Showing<ProjectTemplate>(type =>
            {
                Words? why = refused(type);
                name.Text = type.TypeName;
                name.Classes.Set(StyleClasses.Muted, why is not null);
                ShownWords.Set(named, ToolTip.TipProperty, why);
                Mark(marked, mark(type));
            });
        });
        return (chooser, TemplateOptions.Row(TemplateWords.TypeLabel, chooser));
    }

    /// <summary>A row's mark after its name, shown only with words, and whole, as a tag is.</summary>
    public static void Mark(TextBlock mark, Words? words)
    {
        ShrinkingRow.SetKeepsWidth(mark, true);
        ShownWords.Set(mark, TextBlock.TextProperty, words);
        mark.IsVisible = words is not null;
    }

    /// <summary>Says why the dialog's work was refused or failed, or nothing.</summary>
    public static void Fail(TextBlock problem, Words? why)
    {
        ShownWords.Set(problem, TextBlock.TextProperty, why);
        problem.IsVisible = why is not null;
    }

    /// <summary>Says in a dialog's footer why dotnet new refuses the template chosen, through the dialog's own
    /// <paramref name="fail"/>, or takes back what it said of the one chosen before (<paramref name="shown"/>), leaving any
    /// other words there; what it says now, to be given as <paramref name="shown"/> next time.</summary>
    public static Words? SayRefused(TextBlock problem, Words? shown, Words? refused, Action<Words?> fail)
    {
        if (refused is not null || (shown is not null && problem.IsVisible && problem.Text == shown.Shown))
        {
            fail(refused);
        }
        return refused;
    }

    /// <summary>The row showing a dialog's work under way (<see cref="Busy"/>): its bar, and <paramref name="progress"/>, the
    /// stage it has reached, in words that end in an ellipsis where the footer has less room than they take, whole in their tip.</summary>
    public static ShrinkingRow Working(out TextBlock progress)
    {
        progress = new TextBlock { Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center };
        return new ShrinkingRow { Spacing = Gaps.Normal, IsVisible = false, Children = { new ProgressBar { IsIndeterminate = true, Width = 160 }, progress } };
    }

    /// <summary>Shows the dialog's work under way, its problem hidden meanwhile and shown again after where it says one.</summary>
    public static void Busy(TextBlock problem, Control working, bool busy)
    {
        working.IsVisible = busy;
        problem.IsVisible = !busy && problem.Text is not null;
    }
}
