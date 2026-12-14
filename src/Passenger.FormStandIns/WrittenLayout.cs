using System.Globalization;
using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.FormStandIns;

/// <summary>A form's components placed where its code puts them, each control at its Location and Size in its holder's client
/// area (its kind's where the code gives none), a form's client area under a title bar as Windows draws one, the items of a
/// list under their owner with no box, the rest in the component tray at the place its .resx keeps.</summary>
public sealed class WrittenLayout
{
    private WrittenLayout(List<DesignedBox> boxes, Dictionary<string, DesignBounds> laid, int bar, (int Width, int Height) client)
    {
        Boxes = boxes;
        Laid = laid;
        Bar = bar;
        Client = client;
    }

    /// <summary>Each component's box, the root first, then each control after its holder, then the rest.</summary>
    public List<DesignedBox> Boxes { get; }

    /// <summary>Each control's place in its holder's client area and its size, by its field.</summary>
    public Dictionary<string, DesignBounds> Laid { get; }

    /// <summary>The height of the form's title bar over its client area; none for a root of no title bar.</summary>
    public int Bar { get; }

    public (int Width, int Height) Client { get; }

    public static WrittenLayout Of(StandInForm form)
    {
        int bar = 0;
        bool framed = form.Facts.Is(form.RootType, Form);
        string border = form.ValueOf(string.Empty, "FormBorderStyle") is { Kind: DesignerValueKinds.Name, Name: { } style } ? style[(style.LastIndexOf('.') + 1)..] : "Sizable";
        if (framed && border != "None")
        {
            bar = form.Facts.Facts.Metrics.GetValueOrDefault("Caption");
        }
        (int Width, int Height) client;
        if (FormModel.PairOf(form.ValueOf(string.Empty, "ClientSize")) is { } given)
        {
            client = given;
        }
        else
        {
            (int Width, int Height) size = FormModel.PairOf(form.ValueOf(string.Empty, "Size")) ?? Pair(form.Root, "Size") ?? (300, 300);
            client = framed
                ? (size.Width - form.Facts.Facts.Metrics.GetValueOrDefault($"Border.{border}.Width"), size.Height - form.Facts.Facts.Metrics.GetValueOrDefault($"Border.{border}.Height"))
                : size;
        }
        List<DesignedBox> boxes =
        [
            new DesignedBox(string.Empty, Short(form.RootType), null, 0, 0, client.Width, bar + client.Height, true)
            {
                DefaultEvent = form.Root.DefaultEvent,
                ClientX = 0,
                ClientY = bar,
                ClientWidth = client.Width,
                ClientHeight = client.Height,
                Scaling = Scaling(form, string.Empty),
            },
        ];
        Dictionary<string, DesignBounds> laid = new(StringComparer.Ordinal);
        Dictionary<string, (double X, double Y)> origins = new(StringComparer.Ordinal) { [string.Empty] = (0, bar) };
        HashSet<string> placed = [];
        Place(form, string.Empty, origins, boxes, laid, placed);
        foreach (string rest in form.Components.Where(c => !placed.Contains(c)))
        {
            KindFacts kind = form.KindOf(rest);
            (int Place, int Places)? item = form.PlaceOf(rest);
            DesignBounds? tray = form.HolderOf(rest) is null && form.Metadata.GetValueOrDefault($"{rest}.TrayLocation") is { } kept && FormModel.PairOf(Pair(kept)) is var (x, y)
                ? new DesignBounds(x, y, 0, 0) : null;
            boxes.Add(new DesignedBox(rest, Short(form.TypeOf(rest)), form.HolderOf(rest), tray?.X ?? 0, tray?.Y ?? 0, 0, 0, false)
            {
                DefaultEvent = kind.DefaultEvent,
                Place = item?.Place,
                Places = item?.Places ?? 0,
                Control = kind.Control,
                Tray = tray ?? (form.HolderOf(rest) is null && !kind.Control ? new DesignBounds(0, 0, 0, 0) : null),
            });
        }
        return new WrittenLayout(boxes, laid, bar, client);
    }

    private const string Form = "System.Windows.Forms.Form";

    /// <summary>The controls a holder holds, front first as the code adds them, each placed in its client area, and theirs.</summary>
    private static void Place(StandInForm form, string holder, Dictionary<string, (double X, double Y)> origins, List<DesignedBox> boxes,
        Dictionary<string, DesignBounds> laid, HashSet<string> placed)
    {
        foreach (string control in form.Components.Where(c => form.HolderOf(c) == holder && form.KindOf(c).Control && form.PlaceOf(c) is null).ToList())
        {
            KindFacts kind = form.KindOf(control);
            (int X, int Y) at = FormModel.PairOf(form.ValueOf(control, "Location")) ?? Pair(kind, "Location") ?? (0, 0);
            (int Width, int Height) size = Constrained(form, control, Sized(form, control) ?? FormModel.PairOf(form.ValueOf(control, "Size")) ?? Pair(kind, "Size") ?? (0, 0));
            (double x, double y) = origins[holder];
            laid[control] = new DesignBounds(at.X, at.Y, size.Width, size.Height);
            origins[control] = (x + at.X, y + at.Y);
            placed.Add(control);
            boxes.Add(new DesignedBox(control, Short(form.TypeOf(control)), holder, x + at.X, y + at.Y, size.Width, size.Height, kind.Holds)
            {
                DefaultEvent = kind.DefaultEvent,
                Control = true,
                ClientX = x + at.X,
                ClientY = y + at.Y,
                ClientWidth = size.Width,
                ClientHeight = size.Height,
                Laid = laid[control],
                Scaling = Scaling(form, control),
            });
            Place(form, control, origins, boxes, laid, placed);
        }
    }

    /// <summary>The size a control takes whatever its code writes, as Windows Forms lays it out (<see cref="FormSizes"/>), in
    /// its font as its code or its holders give it: an AutoSize label's, check box's or radio button's for its text, a
    /// single-line text box's, an up-down box's or a drop-down combo box's height for its font; none for any other control,
    /// or one whose size is not known exactly here (a check box of another look or with a picture).</summary>
    private static (int Width, int Height)? Sized(StandInForm form, string control)
    {
        if (Faces.Of(form.TextOf(control, "Font")) is not { Face: { } face } font)
        {
            return null;
        }
        IReadOnlyDictionary<string, int> metrics = form.Facts.Facts.Metrics;
        (int Width, int Height)? written = FormModel.PairOf(form.ValueOf(control, "Size")) ?? Pair(form.KindOf(control), "Size");
        string border = form.TextOf(control, "BorderStyle") ?? "Fixed3D";
        if (Of(form, control, TextBoxBase))
        {
            // A text box's AutoSize is hidden from the Properties window, so only its code says it is off.
            bool autoSize = !string.Equals(form.ValueOf(control, "AutoSize")?.Text, "False", StringComparison.OrdinalIgnoreCase);
            return autoSize && form.TextOf(control, "Multiline") != "True" && font.Height is { } height && metrics.TryGetValue("System.BorderSize", out int line) && written is { } box
                ? (box.Width, FormSizes.TextBoxHeight(height, border, line)) : null;
        }
        if (Of(form, control, UpDownBase))
        {
            return form.TextOf(control, "AutoSize") != "True" && font.Height is { } height && metrics.TryGetValue("System.BorderSize", out int line) && written is { } box
                ? (box.Width, FormSizes.UpDownHeight(height, border, line)) : null;
        }
        if (Of(form, control, ComboBox))
        {
            // Windows makes a drop-down combo box as high as its face needs; a simple one keeps the height its code sets.
            return (form.TextOf(control, "DropDownStyle"), form.TextOf(control, "DrawMode"), written, font.Handled) switch
            {
                ("DropDown", "Normal", { } box, { ComboHeight: > 0 } handled) => (box.Width, handled.ComboHeight),
                ("DropDownList", "Normal", { } box, { ComboListHeight: > 0 } handled) => (box.Width, handled.ComboListHeight),
                ("Simple", _, { } box, _) => (box.Width, FormModel.PairOf(form.ValueOf(control, "Size"))?.Second ?? FormSizes.SimpleComboHeight),
                _ => null,
            };
        }
        if (form.TextOf(control, "AutoSize") != "True")
        {
            return null;
        }
        KindFacts kind = form.KindOf(control);
        int[] padding = Numbers(form, control, kind, "Padding") is { Length: 4 } four ? four : [0, 0, 0, 0];
        int[] least = Numbers(form, control, kind, "MinimumSize") is { Length: 2 } smallest ? smallest : [0, 0];
        int[] most = Numbers(form, control, kind, "MaximumSize") is { Length: 2 } largest ? largest : [0, 0];
        string text = form.TextOf(control, "Text") ?? string.Empty;
        bool mnemonic = form.TextOf(control, "UseMnemonic") != "False";
        if (Of(form, control, Label))
        {
            return FormSizes.Label(CarriedFacts.Text, face, text, mnemonic, (padding[0], padding[1], padding[2], padding[3]), form.TextOf(control, "BorderStyle") ?? "None",
                (least[0], least[1]), (most[0], most[1]));
        }
        string? glyph = Of(form, control, CheckBox) ? "Glyph.CheckBox" : Of(form, control, RadioButton) ? "Glyph.RadioButton" : null;
        return glyph is not null && form.Facts.Facts.Metrics.TryGetValue(glyph, out int size) && form.TextOf(control, "FlatStyle") == "Standard"
            && form.TextOf(control, "Appearance") == "Normal" && form.ValueOf(control, "Image") is null
            ? FormSizes.Checkable(CarriedFacts.Text, face, text, mnemonic, size, glyph == "Glyph.CheckBox" ? 1 : 0, form.TextOf(control, "CheckAlign") ?? "MiddleLeft",
                (padding[0], padding[1], padding[2], padding[3]), (least[0], least[1]), (most[0], most[1]))
            : null;
    }

    /// <summary>A control's size held within its least and most sizes, as Windows Forms holds every size it is given.</summary>
    private static (int Width, int Height) Constrained(StandInForm form, string control, (int Width, int Height) size)
    {
        KindFacts kind = form.KindOf(control);
        int[] least = Numbers(form, control, kind, "MinimumSize") is { Length: 2 } smallest ? smallest : [0, 0];
        int[] most = Numbers(form, control, kind, "MaximumSize") is { Length: 2 } largest ? largest : [0, 0];
        return FormSizes.Constrained(size, (least[0], least[1]), (most[0], most[1]));
    }

    /// <summary>Whether a control is of a type or one built on it.</summary>
    private static bool Of(StandInForm form, string control, string type) => form.TypeOf(control) == type || form.KindOf(control).Bases.Contains(type, StringComparer.Ordinal);

    private const string Label = "System.Windows.Forms.Label";

    private const string TextBoxBase = "System.Windows.Forms.TextBoxBase";

    private const string UpDownBase = "System.Windows.Forms.UpDownBase";

    private const string ComboBox = "System.Windows.Forms.ComboBox";

    private const string CheckBox = "System.Windows.Forms.CheckBox";

    private const string RadioButton = "System.Windows.Forms.RadioButton";

    /// <summary>What Windows Forms' scaling changes of a control besides its bounds, as its code or its kind gives them.</summary>
    private static DesignScaling Scaling(StandInForm form, string component)
    {
        KindFacts kind = form.KindOf(component);
        int[] Sides(string property) => Numbers(form, component, kind, property) is { Length: 4 } four ? four : [0, 0, 0, 0];
        int[] Two(string property) => Numbers(form, component, kind, property) is { Length: 2 } two ? two : [0, 0];
        return new DesignScaling(Sides("Margin"), Sides("Padding"), Two("MinimumSize"), Two("MaximumSize"));
    }

    private static int[]? Numbers(StandInForm form, string component, KindFacts kind, string property)
    {
        DesignProperty? listed = kind.Properties.FirstOrDefault(p => p.Name == property);
        string? text = listed is null ? null : form.ValueOf(component, property) is { } set ? Values.Text(form, listed, set) : listed.Text;
        return text?.Split(',', StringSplitOptions.TrimEntries).Select(n => int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0).ToArray();
    }

    /// <summary>A pair of numbers a kind's property holds as carried ("75, 23").</summary>
    private static (int, int)? Pair(KindFacts kind, string property) =>
        kind.Properties.FirstOrDefault(p => p.Name == property)?.Text is { } text ? FormModel.PairOf(Pair(text)) : null;

    private static DesignerValue Pair(string text) => text.Split(',', StringSplitOptions.TrimEntries) is [var first, var second]
        && int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) && int.TryParse(second, NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
            ? FormModel.Pair("Point", x, y) : new DesignerValue(DesignerValueKinds.Unread);

    private static string Short(string full) => full[(full.LastIndexOf('.') + 1)..];
}
