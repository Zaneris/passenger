using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.LiveTree;
using Passenger.Inspector;

namespace Passenger.Tests;

/// <summary>A running element's value being typed in the Properties window, over the view alone: the app goes on meanwhile, its
/// element read again as other values of it move, or with a property more, and what is typed stays as it is until it is
/// entered, let go of or another element is chosen (#4334).</summary>
public sealed class LiveDetailsTypingTests
{
    [AvaloniaFact]
    public void A_value_typed_stays_in_its_box_as_the_app_moves_the_elements_others()
    {
        LiveDetailsView view = new();
        List<PropertySet> set = [];
        view.ValueSet += (_, asked) => set.Add(asked);
        Window window = new() { Width = 500, Height = 600, Content = view };
        window.Show();
        try
        {
            view.ShowDetails(Element(1, ("Height", "40"), ("Width", "120")), null);
            view.ShowPage(LiveTreePage.Properties);
            Ui.Settle();
            TextBox box = Open("Width");
            window.KeyTextInput("5");
            view.ShowDetails(Element(1, ("Height", "41"), ("Width", "120")), null);
            Stands(box, "5", "As another value of the element moved");
            view.ShowDetails(Element(1, ("Angle", "0"), ("Height", "42"), ("Opacity", "1"), ("Width", "121")), null);
            Stands(box, "5", "As the element came to have more properties, and its own moved");
            // Many more, far more than are in sight, before it and after: its row is another place of the list, and in sight there.
            view.ShowDetails(Element(1, [.. Enumerable.Range(0, 90).Select(i => ($"Before{i:00}", "0")), ("Width", "121"), .. Enumerable.Range(0, 60).Select(i => ($"Later{i:00}", "0"))]), null);
            Stands(box, "5", "As the element came to have many more properties");
            view.ShowDetails(Element(1, ("Angle", "0"), ("Height", "42"), ("Opacity", "1"), ("Width", "121")), null);
            Stands(box, "5", "As it had few again");
            window.KeyTextInput("5");
            Assert.Empty(set);
            Ui.Press(window, "Enter");
            Assert.Equal(("Width", "55"), (Assert.Single(set).Value.Name, set[0].Text));
            Ui.Settle();
            Assert.Equal(["Angle", "Height", "Opacity", "Width"], view.PropertyRows.Select(r => r.Name));
            Assert.Equal("121", view.PropertyRows[3].Value);

            // Another element's rows are its own: nothing typed for the one before is left in them.
            Open("Width");
            window.KeyTextInput("7");
            view.ShowDetails(Element(2, ("Height", "1"), ("Width", "2")), null);
            Ui.Settle();
            Assert.True(view.PropertyRowOf("Width") is { } row && Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(row).OfType<TextBox>().All(t => !t.IsEffectivelyVisible) && set.Count == 1,
                "Another element's row stands open on what was typed for the one before, or that was set");
        }
        finally
        {
            window.Close();
        }

        TextBox Open(string name)
        {
            view.PropertyList.SelectedItem = view.PropertyRows.First(r => r.Name == name);
            view.Edit(view.PropertyRows.First(r => r.Name == name));
            Ui.WaitFor(() => view.Editing is { IsEffectivelyVisible: true, IsKeyboardFocusWithin: true }, () => $"{name}'s value to become a box that has the keys");
            return view.Editing!;
        }

        void Stands(TextBox box, string typed, string after)
        {
            Ui.Settle();
            Assert.True(box is { IsEffectivelyVisible: true, IsKeyboardFocusWithin: true } && box.Text == typed,
                $"{after}, the value being typed {(box.IsEffectivelyVisible ? "stayed open" : "was closed")}, {(box.IsKeyboardFocusWithin ? "with" : "without")} the keys, saying '{box.Text}', not '{typed}'");
            double? top = box.TranslatePoint(default, view.PropertyList)?.Y;
            Assert.True(top >= 0 && top + box.Bounds.Height <= view.PropertyList.Bounds.Height, $"{after}, the box typed in stands {top:0} px down a list {view.PropertyList.Bounds.Height:0} px high: out of sight");
        }
    }

    private static ElementDetails Element(long id, params (string Name, string Value)[] properties) => new(id, "Border", "Avalonia.Controls.Border", $"B{id}", [], [], null, null, null,
        new LayoutInfo(new Box(0, 0, 10, 10), null, 10, 10, new Edges(0, 0, 0, 0), null, null, "Stretch", "Stretch"),
        [.. properties.Select(p => new PropertyValue(p.Name, "Layoutable", false, "double", p.Value, InspectorSays.Source(ValueSources.Local), null, null))], []);
}
