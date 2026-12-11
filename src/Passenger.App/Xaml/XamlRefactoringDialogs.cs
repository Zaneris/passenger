using Avalonia;
using Avalonia.Controls;
using Passenger.App.CSharp;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Xaml.Features;

namespace Passenger.App.Xaml;

/// <summary>Extract XAML Resource: the new resource's name, where it goes (this file's resources, the application's, a
/// resource dictionary the file reaches), and whether the value's other uses in the file take it too.</summary>
public sealed class ExtractResourceDialog : RefactoringDialog
{
    private readonly IReadOnlyList<ResourcePlace> places;
    private readonly Func<string, Words?> problem;
    private readonly Func<string, ResourcePlace, bool, Task<Words?>> make;

    public ExtractResourceDialog(ExtractableValue value, IReadOnlyList<ResourcePlace> places, Func<string, Words?> problem,
        Func<string, ResourcePlace, bool, Task<Words?>> make)
        : base(XamlWords.ExtractResourceTitle, XamlWords.ExtractResourcePage, XamlWords.ExtractResourceAbout(Words.Verbatim(value.Property), Words.Verbatim(value.Value)), DialogWidths.Form)
    {
        this.places = places;
        this.problem = problem;
        this.make = make;
        NameBox = Field(value.Suggested);
        TypedText.Hear(NameBox, Changed);
        PlaceBox = new FormDropDown { ItemsSource = places.Select(p => p.Title).ToList(), SelectedIndex = 0 };
        EveryUse = new CheckBox { [ShownWords.ContentProperty] = XamlWords.ReplaceAllInFile(value.Uses.Count), IsChecked = true, IsVisible = value.Others > 0 };
        Options = new StackPanel
        {
            Spacing = FormRows.Between,
            Children = { Row(XamlWords.ResourceName, NameBox), Row(XamlWords.CreateIn, PlaceBox), Row(null, EveryUse) },
        };
        Changed();
        FocusOnOpen(NameBox);
    }

    public TextBox NameBox { get; }

    public ComboBox PlaceBox { get; }

    /// <summary>Replace all occurrences, shown when the value is written more than once.</summary>
    public CheckBox EveryUse { get; }

    /// <summary>Where the places offered go, as the list names them.</summary>
    public IReadOnlyList<string> Places => [.. places.Select(p => p.Title)];

    protected override Words? Check() => problem(NameBox.Text ?? string.Empty);

    protected override Task<Words?> MakeAsync() =>
        make(NameBox.Text ?? string.Empty, places[Math.Max(0, PlaceBox.SelectedIndex)], EveryUse.IsVisible && EveryUse.IsChecked == true);
}

/// <summary>Extract XAML Style: the style's name (a WPF key, or the class an Avalonia style selects by), where it goes,
/// and which of the element's properties become its setters, a binding left out at first.</summary>
public sealed class ExtractStyleDialog : RefactoringDialog
{
    private readonly IReadOnlyList<ResourcePlace> places;
    private readonly Func<string, Words?> problem;
    private readonly Func<string, IReadOnlyList<string>, ResourcePlace, Task<Words?>> make;

    public ExtractStyleDialog(StyleSource source, IReadOnlyList<ResourcePlace> places, Func<string, Words?> problem,
        Func<string, IReadOnlyList<string>, ResourcePlace, Task<Words?>> make)
        : base(XamlWords.ExtractStyleTitle, XamlWords.ExtractStylePage, source.ByClass
            ? XamlWords.ExtractStyleByClassAbout(Words.Verbatim(source.ElementName))
            : XamlWords.ExtractStyleNamedAbout(Words.Verbatim(source.ElementName)), DialogWidths.Form)
    {
        this.places = places;
        this.problem = problem;
        this.make = make;
        NameBox = Field(source.Suggested);
        TypedText.Hear(NameBox, Changed);
        PlaceBox = new FormDropDown { ItemsSource = places.Select(p => p.Title).ToList(), SelectedIndex = 0 };
        Properties = [.. source.Properties.Select(property => new CheckChoice($"{property.Name} = {property.Written}", Words.Verbatim(string.Empty), !property.IsBinding, property.Name))];
        propertyList = CheckList(Properties, out Control list);
        Options = new StackPanel
        {
            Spacing = FormRows.Between,
            Children =
            {
                Row(source.ByClass ? XamlWords.StyleClass : XamlWords.StyleName, NameBox),
                Row(XamlWords.CreateIn, PlaceBox),
                Row(XamlWords.PropertiesToExtract, list, top: true),
            },
        };
        Changed();
        FocusOnOpen(NameBox);
    }

    public TextBox NameBox { get; }

    public ComboBox PlaceBox { get; }

    /// <summary>Each property, by its name and value, checked to become a setter.</summary>
    public IReadOnlyList<CheckChoice> Properties { get; }

    /// <summary>The check box of the property offered at <paramref name="at"/>, in sight, for a click.</summary>
    public CheckBox? PropertyBox(int at) => CheckRows.BoxOf(propertyList, at);

    private readonly ListBox propertyList;

    protected override Words? Check() =>
        Properties.All(p => !p.IsChosen) ? XamlWords.PropertyNotChosen : problem(NameBox.Text ?? string.Empty);

    protected override Task<Words?> MakeAsync() =>
        make(NameBox.Text ?? string.Empty, [.. Properties.Where(p => p.IsChosen).Select(p => (string)p.Value)], places[Math.Max(0, PlaceBox.SelectedIndex)]);
}
