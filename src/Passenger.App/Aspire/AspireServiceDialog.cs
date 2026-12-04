using Avalonia;
using Avalonia.Controls;
using Passenger.Editor;

namespace Passenger.App.Aspire;

public sealed class AspireServiceDialog : IdeWindow
{
    public AspireServiceDialog(IReadOnlyList<AspireSelection> services)
    {
        ShownWords.Set(this, TitleProperty, AspireWords.ProfileServiceTitle);
        Width = DialogWidths.Form;
        Height = 360;
        MinWidth = 400;
        MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Services = new ListBox { ItemsSource = services };
        ReusedRows.Use(Services, () =>
        {
            TextBlock name = new() { TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
            return name.Showing<AspireSelection>(selection => name.Text = selection.Resource.ToString());
        });
        Profile = DialogFooter.Default(AspireWords.Profile);
        ToolButtons.Grey(Profile, AspireWords.ChooseRunningService);
        Services.SelectionChanged += (_, _) => ToolButtons.Grey(Profile, Services.SelectedItem is AspireSelection ? null : AspireWords.ChooseRunningService);
        Profile.Click += (_, _) => Close(Services.SelectedItem as AspireSelection);
        TextBlock heading = new() { [ShownWords.TextProperty] = AspireWords.ChooseRunningService, Classes = { StyleClasses.Muted }, Margin = new Thickness(0, 0, 0, Gaps.Wide) };
        DockPanel page = new() { [DialogFooter.InsetProperty] = true };
        DockPanel.SetDock(heading, Dock.Top);
        page.Children.Add(heading);
        page.Children.Add(new Border { Classes = { StyleClasses.Framed }, Child = Services });
        Content = DialogFooter.Page(page, DialogFooter.OkCancel(Profile, () => Close(null)));
        Services.SelectedIndex = services.Count > 0 ? 0 : -1;
    }

    public ListBox Services { get; }
    public Button Profile { get; }
}
