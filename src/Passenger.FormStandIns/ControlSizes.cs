// A holder's display rectangle ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Scrolling/ScrollableControl.cs (DisplayRectangle) and
// src/System.Windows.Forms/System/Windows/Forms/Controls/GroupBox/GroupBox.cs (DisplayRectangle).
using System.Globalization;
using Passenger.Core;
using Passenger.Workspace.WinForms;
using Passenger.Workspace.WinForms.Layout;

namespace Passenger.FormStandIns;

/// <summary>What a control of a form takes of a size, as Windows Forms' control of its kind answers in its properties as the
/// form's code gives them: its size held to its least and most and to what its font fixes, its client area and display
/// rectangle, how much its border adds, and how the form's scale changes it.</summary>
internal static class ControlSizes
{
    /// <summary>The display rectangle of a holder Windows Forms' default layout lays out, for its size, as its kind works it
    /// out: a group box's under its font's line and within its padding, a panel's or user control's inside its border and
    /// its padding; none for a holder of another layout or one sized by its owner (a tab page, a split container's panel).</summary>
    internal static LayoutRectangle? DisplayRectangle(StandInForm form, string control, (int Width, int Height) size, FormScale scale)
    {
        if (Of(form, control, GroupBox))
        {
            int[] padding = Padding(form, control, scale);
            return Faces.Of(form.TextOf(control, "Font"))?.Height is { } line
                ? new LayoutRectangle(padding[0], line + padding[1], Math.Max(size.Width - padding[0] - padding[2], 0), Math.Max(size.Height - line - padding[1] - padding[3], 0))
                : null;
        }
        bool laidByDefault = Of(form, control, UserControl)
            || (Of(form, control, Panel) && !Of(form, control, TabPage) && !Of(form, control, SplitterPanel) && !Of(form, control, FlowLayoutPanel) && !Of(form, control, TableLayoutPanel));
        if (!laidByDefault)
        {
            return null;
        }
        (int width, int height) = ClientOf(form, control, size);
        return Inside(form, control, (width, height), scale);
    }

    /// <summary>A scrollable control's client area within its padding, scaled (its DisplayRectangle).</summary>
    internal static LayoutRectangle Inside(StandInForm form, string control, (int Width, int Height) client, FormScale scale)
    {
        int[] padding = Padding(form, control, scale);
        return new LayoutRectangle(padding[0], padding[1], client.Width - padding[0] - padding[2], client.Height - padding[1] - padding[3]);
    }

    /// <summary>A panel's or user control's client area for its size, inside its border as Windows makes it: a line taken
    /// from each side as far as there is room, a 3D edge only where it fits both ways, else the whole window.</summary>
    internal static (int Width, int Height) ClientOf(StandInForm form, string control, (int Width, int Height) size)
    {
        IReadOnlyDictionary<string, int> metrics = form.Facts.Facts.Metrics;
        (string? border, bool bordered) = (form.TextOf(control, "BorderStyle"), Of(form, control, Panel) || Of(form, control, UserControl));
        int line = bordered && border == "FixedSingle" ? metrics.GetValueOrDefault("System.BorderSize") : 0;
        int edge = bordered && border == "Fixed3D" ? metrics.GetValueOrDefault("System.Border3DSize") : 0;
        return size.Width < 2 * edge || size.Height < 2 * edge ? size
            : (Math.Max(size.Width - (2 * (line + edge)), 0), Math.Max(size.Height - (2 * (line + edge)), 0));
    }

    /// <summary>The size a new one of a control has before its code gives it one, as its constructor leaves it where its
    /// Toolbox item writes a size, else as a new one shows it once made (a calendar's).</summary>
    internal static (int Width, int Height) FreshSize(StandInForm form, string control)
    {
        KindFacts kind = form.KindOf(control);
        bool written = kind.Making?.Lines.Any(l => l.Contains(".Size = ", StringComparison.Ordinal)) == true;
        return written && kind.Size is [var width, var height] ? (width, height) : Pair(kind, "Size") ?? (0, 0);
    }

    /// <summary>The size a control takes of a size it is given (<see cref="Sized"/>), held within its least and most sizes.</summary>
    internal static (int Width, int Height) Fit(StandInForm form, string control, (int Width, int Height) given, FormScale scale) =>
        Constrained(form, control, Sized(form, control, given, scale) ?? given, scale);

    /// <summary>The size a control takes of a size it is given, as Windows Forms lays it out (<see cref="FormSizes"/>), in its
    /// font as its code or its holders give it: an AutoSize label's, check box's or radio button's for its text, a
    /// single-line text box's, an up-down box's or a drop-down combo box's height for its font; none for any other control,
    /// or one whose size is not known exactly here (a check box of another look or with a picture).</summary>
    internal static (int Width, int Height)? Sized(StandInForm form, string control, (int Width, int Height) given, FormScale scale)
    {
        if (Faces.Of(form.TextOf(control, "Font")) is not { Face: { } face } font)
        {
            return null;
        }
        IReadOnlyDictionary<string, int> metrics = form.Facts.Facts.Metrics;
        string border = form.TextOf(control, "BorderStyle") ?? "Fixed3D";
        if (Of(form, control, TextBoxBase))
        {
            // A text box's AutoSize is hidden from the Properties window, so only its code says it is off.
            bool autoSize = !string.Equals(form.ValueOf(control, "AutoSize")?.Text, "False", StringComparison.OrdinalIgnoreCase);
            return autoSize && form.TextOf(control, "Multiline") != "True" && font.Height is { } height && metrics.TryGetValue("System.BorderSize", out int line)
                ? (given.Width, FormSizes.TextBoxHeight(height, border, line)) : null;
        }
        if (Of(form, control, UpDownBase))
        {
            return form.TextOf(control, "AutoSize") != "True" && font.Height is { } height && metrics.TryGetValue("System.BorderSize", out int line)
                ? (given.Width, FormSizes.UpDownHeight(height, border, line)) : null;
        }
        if (Of(form, control, ComboBox))
        {
            // Windows makes a drop-down combo box as high as its face needs; a simple one keeps the height it is given.
            return (form.TextOf(control, "DropDownStyle"), form.TextOf(control, "DrawMode"), font.Handled) switch
            {
                ("DropDown", "Normal", { ComboHeight: > 0 } handled) => (given.Width, handled.ComboHeight),
                ("DropDownList", "Normal", { ComboListHeight: > 0 } handled) => (given.Width, handled.ComboListHeight),
                _ => null,
            };
        }
        if (form.TextOf(control, "AutoSize") != "True")
        {
            return null;
        }
        int[] padding = Padding(form, control, scale);
        ((int Width, int Height) least, (int Width, int Height) most) = Bounds(form, control, scale);
        string text = form.TextOf(control, "Text") ?? string.Empty;
        bool mnemonic = form.TextOf(control, "UseMnemonic") != "False";
        if (Of(form, control, Label))
        {
            return FormSizes.Label(CarriedFacts.Text, face, text, mnemonic, (padding[0], padding[1], padding[2], padding[3]), form.TextOf(control, "BorderStyle") ?? "None", least, most);
        }
        string? glyph = Of(form, control, CheckBox) ? "Glyph.CheckBox" : Of(form, control, RadioButton) ? "Glyph.RadioButton" : null;
        return glyph is not null && form.Facts.Facts.Metrics.TryGetValue(glyph, out int size) && form.TextOf(control, "FlatStyle") == "Standard"
            && form.TextOf(control, "Appearance") == "Normal" && form.ValueOf(control, "Image") is null
            ? FormSizes.Checkable(CarriedFacts.Text, face, text, mnemonic, size, glyph == "Glyph.CheckBox" ? 1 : 0, form.TextOf(control, "CheckAlign") ?? "MiddleLeft",
                (padding[0], padding[1], padding[2], padding[3]), least, most)
            : null;
    }

    /// <summary>A control's size held within its least and most sizes, as Windows Forms holds every size it is given.</summary>
    internal static (int Width, int Height) Constrained(StandInForm form, string control, (int Width, int Height) size, FormScale scale)
    {
        ((int Width, int Height) least, (int Width, int Height) most) = Bounds(form, control, scale);
        return FormSizes.Constrained(size, least, most);
    }

    /// <summary>A control's least and most sizes as its code gives them and the form's scale scales them.</summary>
    internal static ((int Width, int Height) Least, (int Width, int Height) Most) Bounds(StandInForm form, string control, FormScale scale)
    {
        KindFacts kind = form.KindOf(control);
        int[] least = Numbers(form, control, kind, "MinimumSize") is { Length: 2 } smallest ? smallest : [0, 0];
        int[] most = Numbers(form, control, kind, "MaximumSize") is { Length: 2 } largest ? largest : [0, 0];
        (bool fixedWidth, bool fixedHeight) = FixedSides(form, control);
        (int Width, int Height) adornment = Adornment(form, control);
        return (scale.Bound((least[0], least[1]), adornment, fixedWidth, fixedHeight), scale.Bound((most[0], most[1]), adornment, fixedWidth, fixedHeight));
    }

    /// <summary>What a control's window adds round its client area, by the BorderStyle its code gives it, as Windows makes it.</summary>
    internal static (int Width, int Height) Adornment(StandInForm form, string control) =>
        form.KindOf(control).Adornments is { } adornments && (adornments.GetValueOrDefault(form.TextOf(control, "BorderStyle") ?? string.Empty) ?? adornments.GetValueOrDefault(string.Empty)) is [var width, var height]
            ? (width, height) : (0, 0);

    /// <summary>Whether a control keeps its width, or its height, as the form scales: a single-line AutoSize text box its
    /// height, else as its kind does (an up-down box its height).</summary>
    internal static (bool Width, bool Height) FixedSides(StandInForm form, string control) => Of(form, control, TextBoxBase)
        ? (false, !string.Equals(form.ValueOf(control, "AutoSize")?.Text, "False", StringComparison.OrdinalIgnoreCase) && form.TextOf(control, "Multiline") != "True")
        : (form.KindOf(control).FixedWidth, form.KindOf(control).FixedHeight);

    internal static float? Single(DesignerValue value) =>
        value is { Kind: DesignerValueKinds.Literal, Text: { } text } && float.TryParse(text.TrimEnd('F', 'f'), NumberStyles.Float, CultureInfo.InvariantCulture, out float read) ? read : null;

    /// <summary>Whether a control is of a type or one built on it.</summary>
    internal static bool Of(StandInForm form, string control, string type) => form.TypeOf(control) == type || form.KindOf(control).Bases.Contains(type, StringComparer.Ordinal);

    internal const string ScrollableControl = "System.Windows.Forms.ScrollableControl";

    internal const string GroupBox = "System.Windows.Forms.GroupBox";

    internal const string Panel = "System.Windows.Forms.Panel";

    internal const string UserControl = "System.Windows.Forms.UserControl";

    internal const string TabPage = "System.Windows.Forms.TabPage";

    internal const string SplitterPanel = "System.Windows.Forms.SplitterPanel";

    internal const string FlowLayoutPanel = "System.Windows.Forms.FlowLayoutPanel";

    internal const string TableLayoutPanel = "System.Windows.Forms.TableLayoutPanel";

    internal const string Label = "System.Windows.Forms.Label";

    internal const string TextBoxBase = "System.Windows.Forms.TextBoxBase";

    internal const string UpDownBase = "System.Windows.Forms.UpDownBase";

    internal const string ComboBox = "System.Windows.Forms.ComboBox";

    internal const string CheckBox = "System.Windows.Forms.CheckBox";

    internal const string RadioButton = "System.Windows.Forms.RadioButton";

    /// <summary>A control's padding (left, top, right, bottom), scaled.</summary>
    internal static int[] Padding(StandInForm form, string control, FormScale scale) => scale.Sides(Numbers(form, control, form.KindOf(control), "Padding") is { Length: 4 } four ? four : [0, 0, 0, 0]);

    /// <summary>How high a multi-line text box would be for one line of its font; none for any other control.</summary>
    internal static int? LineHeight(StandInForm form, string control) =>
        Of(form, control, TextBoxBase) && form.TextOf(control, "Multiline") == "True" && Faces.Of(form.TextOf(control, "Font"))?.Height is { } height
            && form.Facts.Facts.Metrics.TryGetValue("System.BorderSize", out int line) ? FormSizes.TextBoxHeight(height, form.TextOf(control, "BorderStyle") ?? "Fixed3D", line) : null;

    internal static int[]? Numbers(StandInForm form, string component, KindFacts kind, string property)
    {
        DesignProperty? listed = kind.Properties.FirstOrDefault(p => p.Name == property);
        string? text = listed is null ? null : form.ValueOf(component, property) is { } set ? Values.Text(form, listed, set) : listed.Text;
        return text?.Split(',', StringSplitOptions.TrimEntries).Select(n => int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0).ToArray();
    }

    /// <summary>A pair of numbers a kind's property holds as carried ("75, 23").</summary>
    internal static (int, int)? Pair(KindFacts kind, string property) =>
        kind.Properties.FirstOrDefault(p => p.Name == property)?.Text is { } text ? FormModel.PairOf(Pair(text)) : null;

    internal static DesignerValue Pair(string text) => text.Split(',', StringSplitOptions.TrimEntries) is [var first, var second]
        && int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) && int.TryParse(second, NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
            ? FormModel.Pair("Point", x, y) : new DesignerValue(DesignerValueKinds.Unread);
}
