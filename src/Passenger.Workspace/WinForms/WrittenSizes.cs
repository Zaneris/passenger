using System.Globalization;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>The places and sizes a component's code gives it, whole numbers each, read as the code is sent to be drawn: what its
/// properties list, as the code writes them, with what each is drawn at beside it where that is another (its form's scale or
/// its holder's layout changed it).</summary>
public sealed class WrittenSizes
{
    private static readonly string[] Sizes = ["Location", "Size", "ClientSize", "MinimumSize", "MaximumSize", "Margin", "Padding"];

    private readonly Dictionary<string, int[]> written = new(StringComparer.Ordinal);

    public WrittenSizes(FormModel model, string component)
    {
        Component = component;
        foreach (string property in Sizes)
        {
            if (model.ValueOf(component, property) is { Kind: DesignerValueKinds.New, Arguments: { } arguments } && arguments.Select(FormModel.WholeOf).ToList() is var numbers && numbers.All(n => n is not null))
            {
                int[] given = [.. numbers.Select(n => n!.Value)];
                written[property] = property is "Margin" or "Padding" && given is [var all] ? [all, all, all, all] : given;
            }
        }
    }

    /// <summary>The component, by its field (the form's empty).</summary>
    public string Component { get; }

    /// <summary>The component's properties as listed, its places and sizes as its code writes them (where it writes none, as it
    /// would for what is drawn), given the box it is drawn in and the scale the form is drawn at.</summary>
    public IReadOnlyList<DesignProperty> Listed(IReadOnlyList<DesignProperty> properties, DesignedBox? box, FormScale scale, CultureInfo culture) =>
        box is null ? properties : [.. properties.Select(p => Sizes.Contains(p.Name, StringComparer.Ordinal) && DrawnAt(p, box, culture) is { } drawn ? Listed(p, box, drawn, scale, culture) : p)];

    private DesignProperty Listed(DesignProperty property, DesignedBox box, int[] drawn, FormScale scale, CultureInfo culture)
    {
        // A form's Size is its window's, round the client area its code gives.
        int[] code = written.TryGetValue(property.Name, out int[]? given) && given.Length == drawn.Length ? given
            : box.Field.Length == 0 && property.Name == "Size" && written.TryGetValue("ClientSize", out int[]? client) && client is [var width, var height]
                ? [width + drawn[0] - (int)(box.ClientWidth ?? 0), height + drawn[1] - (int)(box.ClientHeight ?? 0)]
            : FormUnits.Nearest(box, property.Name, drawn, scale);
        return property with
        {
            Text = Text(code, culture),
            Drawn = code.SequenceEqual(drawn) ? null : Text(drawn, culture),
            DrawnByLayout = !Scaled(code, scale).Zip(drawn).All(n => Math.Abs((long)n.First - n.Second) <= 1),
            Parts = property.Parts is { } parts ? [.. parts.Select(p => Part(p.Name[(p.Name.LastIndexOf('.') + 1)..], code) is { } number ? p with { Text = number.ToString(culture) } : p)] : null,
        };
    }

    /// <summary>A place's, a size's or its sides' numbers as the form's scale makes them, across and down in turn.</summary>
    private static IEnumerable<int> Scaled(int[] numbers, FormScale scale) => numbers.Select((n, i) => (int)Math.Round(n * (i % 2 == 0 ? scale.Width : scale.Height)));

    /// <summary>A property's numbers as drawn, from the box, a form's Size from what it lists; none where neither says.</summary>
    private static int[]? DrawnAt(DesignProperty property, DesignedBox box, CultureInfo culture) => (property.Name, box) switch
    {
        ("Size", { Field.Length: 0, ClientWidth: not null, ClientHeight: not null }) => property.Text.Split(culture.TextInfo.ListSeparator) is [var width, var height]
            && int.TryParse(width, NumberStyles.Integer, culture, out int across) && int.TryParse(height, NumberStyles.Integer, culture, out int down) ? [across, down] : null,
        ("Location", { Laid: { } laid, Control: true }) => [laid.X, laid.Y],
        ("Size", { Laid: { } laid, Control: true }) => [laid.Width, laid.Height],
        ("ClientSize", { ClientWidth: { } width, ClientHeight: { } height }) => [(int)width, (int)height],
        ("MinimumSize", { Scaling.Least: [var width, var height] }) => [width, height],
        ("MaximumSize", { Scaling.Most: [var width, var height] }) => [width, height],
        ("Margin", { Scaling.Margin: { Count: 4 } sides }) => [.. sides],
        ("Padding", { Scaling.Padding: { Count: 4 } sides }) => [.. sides],
        _ => null,
    };

    private static int? Part(string part, int[] numbers) => (part, numbers) switch
    {
        ("X" or "Width", [var first, _]) => first,
        ("Y" or "Height", [_, var second]) => second,
        ("Left", [var left, _, _, _]) => left,
        ("Top", [_, var top, _, _]) => top,
        ("Right", [_, _, var right, _]) => right,
        ("Bottom", [_, _, _, var bottom]) => bottom,
        ("All", [var all, _, _, _]) => numbers.All(n => n == all) ? all : -1,
        _ => null,
    };

    /// <summary>Numbers as the value's converter writes them in a culture, apart by its list separator.</summary>
    public static string Text(int[] numbers, CultureInfo culture) => string.Join(culture.TextInfo.ListSeparator + " ", numbers.Select(n => n.ToString(culture)));
}
