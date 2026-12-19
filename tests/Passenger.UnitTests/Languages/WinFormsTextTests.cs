using System.IO.Compression;
using System.Text.Json;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.TestTables;
using Passenger.Workspace.WinForms;

namespace Passenger.UnitTests.Languages;

/// <summary>Text measured off Windows as Windows Forms' TextRenderer measures it on Windows, from the facts the designer's
/// stand-ins carry (src/Passenger.FormStandIns/Facts/Text.json.gz).</summary>
public sealed class WinFormsTextTests
{
    [Fact]
    public void Every_carried_sample_measures_as_TextRenderer_measured_it_on_Windows()
    {
        TextFacts facts = Carried();
        List<string> unlike = [];
        foreach (FaceFacts face in facts.Faces)
        {
            foreach (SampleFacts sample in face.Samples)
            {
                (int Unpadded, int Width, int Height) measured = (FormText.Width(facts, face, sample.Text), FormText.Width(facts, face, sample.Text, padded: true), FormText.Height(face));
                if (measured != (sample.Unpadded, sample.Width, sample.Height))
                {
                    unlike.Add($"{face.Face} {face.Pixels}px {face.Style} \"{sample.Text}\": {measured} where Windows measured {(sample.Unpadded, sample.Width, sample.Height)}");
                }
            }
        }
        Assert.True(facts.Faces.Count > 100 && unlike.Count == 0, $"{unlike.Count} samples measure otherwise than on Windows:\n{string.Join('\n', unlike.Take(20))}");
    }

    /// <summary>A form written at another scale is drawn as its app scales it, a border and a fixed side kept, and what an
    /// edit makes on the drawing comes back in the code's units, rounded to the nearest.</summary>
    [Fact]
    public void A_scaled_form_is_drawn_as_its_app_scales_it_and_an_edit_is_written_back_in_its_code_s_units() => Cases.Each<(FormScale Scale, Func<FormScale, bool> Check)>(
    [
        // Written at 192 DPI, drawn at 96: a text box's 3D edge kept, its fixed height kept, a place halved to the nearest even.
        (new FormScale(0.5F, 0.5F), f => f.Size((100, 23), (4, 4), false, true) == (52, 23) && f.At((5, 7)) == (2, 4)),
        // A least size of nothing stays none; one smaller than its border scales nothing below it.
        (new FormScale(0.5F, 0.5F), f => f.Bound((0, 0), (4, 4), false, false) == (0, 0) && f.Bound((2, 30), (4, 4), false, false) == (4, 17)),
        // Written with MS Sans Serif 8.25 (6 by 13), drawn in Segoe UI 9 (7 by 15): padding scaled only where the form scales.
        (new FormScale(7F / 6, 1F), f => f.Sides([6, 3, 6, 3]) is [7, 3, 7, 3]),
    ], row => Assert.True(row.Check(row.Scale), $"A form drawn at {row.Scale} is scaled or written back otherwise than its app and its code take it"));

    /// <summary>A form written at 192 DPI and drawn at 96: an edit on its drawing changes only the sides it changes, in the
    /// code's numbers, whatever rounding the drawing came from.</summary>
    [Fact]
    public void An_edit_on_a_scaled_form_s_drawing_changes_only_what_it_changes_in_its_code_s_units() => Cases.Each<(string Consequence, Func<FormUnits, DesignEdit> Made, Func<DesignEdit, bool> Check)>(
    [
        ("the button not touched is rewritten by rounding", _ => new DesignEdit(DesignEditKinds.Resize) { Components = ["ok"], X = 16, Y = 38, Width = 38, Height = 22 },
            e => e is { X: 33, Y: 45, Width: 75, Height: 44 }),
        // Drawn at 16 for its 33, at 17 for 34.
        ("a nudge moves by another distance, or down too", _ => new DesignEdit(DesignEditKinds.Move) { Components = ["ok"], X = 1 }, e => e is { X: 1, Y: 0 }),
        ("a panel's border is scaled with it", _ => new DesignEdit(DesignEditKinds.Resize) { Components = ["panel"], X = 50, Y = 31, Width = 62, Height = 27 },
            e => e is { Width: 120, Height: 50 }),
        // 30 wide with an edge of 4 kept: 26 doubled, and the edge.
        ("a text box's own height is doubled", _ => new DesignEdit(DesignEditKinds.Resize) { Components = ["name"], X = 52, Y = 35, Width = 30, Height = 23 },
            e => e is { X: 103, Y: 38, Width: 56, Height: 31 }),
        ("a control moved into another holder lands elsewhere than it was let go of", _ => new DesignEdit(DesignEditKinds.Move) { Components = ["ok"], X = 41, Y = 3, Parent = "panel" },
            // Let go of at 5,8 in the panel's client area, 10,16 of the code's: from 33,14 in the form to there past the panel's at 102,2.
            e => e is { X: 79, Y: 4 }),
        ("the form's own title bar is scaled with it", _ => new DesignEdit(DesignEditKinds.Resize) { Components = [""], Width = 200, Height = 141 }, e => e is { Width: 401, Height: 251 }),
    ], row => Assert.True(row.Check(Halved().Written(row.Made(Halved()))), $"On a form drawn at half its size {row.Consequence}: {Halved().Written(row.Made(Halved()))}"), row => row.Consequence);

    [Fact]
    public void A_layout_after_an_edit_leaves_each_side_it_left_as_drawn_and_a_form_scaled_otherwise_is_written_anew()
    {
        FormUnits units = Halved();
        // The button moved 10 across by its form's new width, its place down and its size as they were.
        List<DesignedBox> moved = [.. Drawn().Select(b => b.Field == "ok" ? b with { X = b.X + 10, Laid = b.Laid! with { X = b.Laid.X + 10 } } : b)];
        Assert.Equal(new DesignBounds(52, 14, 75, 23), units.After(moved).Single(b => b.Field == "ok").Laid);
        // The form drawn 200 wide for its 401, and 100 high for its 201.
        Assert.Equal((401, 201), (units.After(moved)[0].ClientWidth, units.After(moved)[0].ClientHeight));
        // Scaled by another font, everything is written at what it scales by now, as it is laid out.
        List<DesignedBox> anew = [.. moved.Select(b => b.Field.Length == 0 ? b with { Scaling = b.Scaling! with { Dimensions = [120F, 120F] } } : b)];
        Assert.Equal(new DesignBounds(26, 7, 38, 12), units.After(anew).Single(b => b.Field == "ok").Laid);
    }

    /// <summary>A nudge by a pixel on a form drawn at twice its size is half of one of its code's units: it still moves.</summary>
    [Fact]
    public void A_nudge_on_a_form_drawn_larger_than_its_code_never_comes_to_nothing()
    {
        FormUnits units = new(Model(), new FormScale(2F, 2F), [Drawn()[0], Control("ok", string.Empty, (0, 31), new DesignBounds(66, 28, 150, 46), 0, fixedHeight: false)]);
        DesignEdit Nudged(int x, int y) => units.Written(new DesignEdit(DesignEditKinds.Move) { Components = ["ok"], X = x, Y = y });
        Assert.Equal(((1, 0), (-1, 0), (0, 1)), ((Nudged(1, 0).X, Nudged(1, 0).Y), (Nudged(-1, 0).X, Nudged(-1, 0).Y), (Nudged(0, 1).X, Nudged(0, 1).Y)));
    }

    /// <summary>What the Properties window lists of a control on a form drawn at half its code's size: its code's numbers, the
    /// drawn ones beside them where they are others, in the person's culture, its parts the code's too.</summary>
    [Fact]
    public void A_control_s_places_and_sizes_are_listed_as_its_code_writes_them_with_what_they_are_drawn_at_beside()
    {
        System.Globalization.CultureInfo german = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        DesignProperty Of(string component, string name, string text, FormScale scale, params DesignProperty[] parts) =>
            new WrittenSizes(Model(), component).Listed([new DesignProperty(name, "Layout", "Size", text) { Parts = parts }], Drawn().Single(b => b.Field == component), scale, german).Single();
        FormScale half = new(0.5F, 0.5F);
        DesignProperty size = Of("ok", "Size", "38; 12", half, new DesignProperty("Size.Width", "Layout", "Int32", "38"), new DesignProperty("Size.Height", "Layout", "Int32", "12"));
        Assert.Equal(("75; 23", "38; 12", "75", "23"), (size.Text, size.Drawn, size.Parts![0].Text, size.Parts[1].Text));
        // A window's frame stands round the client area its code gives, as it is.
        Assert.Equal(("417; 240", "216; 139"), (Of(string.Empty, "Size", "216; 139", half).Text, Of(string.Empty, "Size", "216; 139", half).Drawn));
        // The form's ClientSize stays the client area the code writes, not the outer Size, with what it is drawn at beside it.
        Assert.Equal(("401; 201", "200; 100"), (Of(string.Empty, "ClientSize", "200; 100", half).Text, Of(string.Empty, "ClientSize", "200; 100", half).Drawn));
        // One its code gives none is listed as it would write what is drawn, and one it knows nothing of as it was.
        Assert.Equal(("0; 0", null, "Fill"), (Of("ok", "MinimumSize", "0; 0", half).Text, Of("ok", "MinimumSize", "0; 0", half).Drawn, Of("ok", "Dock", "Fill", half).Text));
        // A control its holder's layout stretched on a form not scaled: its code's width, and the one it is drawn at.
        Assert.Equal(("100; 50", "52; 27"), (Of("panel", "Size", "52; 27", FormScale.None).Text, Of("panel", "Size", "52; 27", FormScale.None).Drawn));
    }

    private static FormUnits Halved() => new(Model(), new FormScale(0.5F, 0.5F), Drawn());

    private static FormModel Model()
    {
        DesignerSource source = DesignerCode.Read("""
            partial class Halved
            {
                private void InitializeComponent()
                {
                    ok = new Button();
                    panel = new Panel();
                    name = new TextBox();
                    ok.Location = new Point(33, 14);
                    ok.Size = new Size(75, 23);
                    panel.Location = new Point(100, 0);
                    panel.Size = new Size(100, 50);
                    name.Location = new Point(1, 5);
                    name.Size = new Size(50, 31);
                    panel.Controls.Add(name);
                    ClientSize = new Size(401, 201);
                    Controls.Add(ok);
                    Controls.Add(panel);
                }
                private Button ok;
                private Panel panel;
                private TextBox name;
            }
            """, "Halved")!;
        return new FormModel(source.Statements, source.Fields, source.Layout.Qualified);
    }

    /// <summary>The form drawn at half its size under a title bar 31 high: its panel's 3D edge and its text box's height kept.</summary>
    private static List<DesignedBox> Drawn() =>
    [
        new(string.Empty, "Form", null, 0, 0, 200, 131, true)
        {
            ClientX = 0, ClientY = 31, ClientWidth = 200, ClientHeight = 100, Scaling = new DesignScaling([0, 0, 0, 0], [0, 0, 0, 0], [0, 0], [0, 0]) { Dimensions = [96F, 96F] },
        },
        Control("ok", string.Empty, (0, 31), new DesignBounds(16, 7, 38, 12), 0, fixedHeight: false),
        Control("panel", string.Empty, (0, 31), new DesignBounds(50, 0, 52, 27), 4, fixedHeight: false),
        Control("name", "panel", (52, 33), new DesignBounds(0, 2, 27, 23), 4, fixedHeight: true),
    ];

    private static DesignedBox Control(string field, string holder, (int X, int Y) from, DesignBounds laid, int border, bool fixedHeight) =>
        new(field, "Control", holder, from.X + laid.X, from.Y + laid.Y, laid.Width, laid.Height, field == "panel")
        {
            Control = true, Laid = laid, ClientX = from.X + laid.X + (border / 2), ClientY = from.Y + laid.Y + (border / 2), ClientWidth = laid.Width - border, ClientHeight = laid.Height - border,
            Scaling = new DesignScaling([0, 0, 0, 0], [0, 0, 0, 0], [0, 0], [0, 0]) { Border = [border, border], FixedHeight = fixedHeight },
        };

    /// <summary>The facts carried of Windows Forms are its own, not the machine's or the day's they were captured on: no date but
    /// those Windows Forms names, each marked for the day it is read, no path, no list of that machine's cultures, and a font
    /// Name's faces those Windows 11 itself has.</summary>
    [Fact]
    public void The_carried_facts_hold_nothing_of_the_day_or_the_machine_they_were_captured_on()
    {
        string[] carried = [.. typeof(WinFormsTextTests).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("WinForms.", StringComparison.Ordinal))];
        Assert.Contains("WinForms.11.json.gz", carried);
        Assert.All(carried, name =>
        {
            using Stream packed = typeof(WinFormsTextTests).Assembly.GetManifestResourceStream(name)!;
            using StreamReader text = new(new GZipStream(packed, CompressionMode.Decompress));
            string facts = text.ReadToEnd();
            Assert.DoesNotMatch(@"\b20\d\d-\d\d-\d\d\b|\b\d{1,2}/\d{1,2}/20\d\d\b|""[A-Za-z]:\\\\|\\\\Users\\\\|""aa-DJ""|""Afar""", facts);
            Assert.DoesNotContain("CaskaydiaCove", facts, StringComparison.Ordinal);
            Assert.DoesNotContain("Nerd Font", facts, StringComparison.Ordinal);
            Assert.Contains("\"(today), (today)\"", facts);
            Assert.Contains("\"(now)\"", facts);
            FormFacts held = JsonSerializer.Deserialize(facts, FormFactsWire.Facts)!;
            Assert.All(FontNames(held), choices => Assert.Equal(Windows11Faces, choices));
            KindFacts grid = held.Kinds.First(k => FullName(k.Type) == "System.Windows.Forms.DataGridView");
            DesignProperty columns = grid.Properties.First(p => p.Name == "Columns");
            Assert.Equal(GridColumns, columns.Adds!.Select(FullName).ToArray());
            Assert.Equal(GridColumns, grid.Items.Where(i => i.Collection == "Columns").Select(i => FullName(i.Type)).ToArray());
            Assert.All(held.Roots, root => Assert.Contains(root.Properties, p => p.Name == "ClientSize"));
        });
    }

    /// <summary>The six concrete DataGridView column kinds Windows Forms' add-column dialog offers, by name.</summary>
    private static readonly string[] GridColumns =
    [
        "System.Windows.Forms.DataGridViewButtonColumn", "System.Windows.Forms.DataGridViewCheckBoxColumn",
        "System.Windows.Forms.DataGridViewComboBoxColumn", "System.Windows.Forms.DataGridViewImageColumn",
        "System.Windows.Forms.DataGridViewLinkColumn", "System.Windows.Forms.DataGridViewTextBoxColumn",
    ];

    /// <summary>Windows 11's own faces a carried font Name offers, as 0.6.0 captured them.</summary>
    private static readonly string[] Windows11Faces =
    [
        "Arial", "Arial Black", "Bahnschrift", "Bahnschrift Condensed", "Bahnschrift Light", "Bahnschrift Light Condensed",
        "Bahnschrift Light SemiCondensed", "Bahnschrift SemiBold", "Bahnschrift SemiBold Condensed", "Bahnschrift SemiBold SemiConden",
        "Bahnschrift SemiCondensed", "Bahnschrift SemiLight", "Bahnschrift SemiLight Condensed", "Bahnschrift SemiLight SemiConde",
        "Calibri", "Calibri Light", "Cambria", "Cambria Math", "Candara", "Candara Light", "Cascadia Code", "Cascadia Code ExtraLight",
        "Cascadia Code Light", "Cascadia Code SemiBold", "Cascadia Code SemiLight", "Cascadia Mono", "Cascadia Mono ExtraLight",
        "Cascadia Mono Light", "Cascadia Mono SemiBold", "Cascadia Mono SemiLight", "Comic Sans MS", "Consolas", "Constantia", "Corbel",
        "Corbel Light", "Courier New", "Ebrima", "Franklin Gothic Medium", "Gabriola", "Gadugi", "Georgia", "Impact", "Ink Free",
        "Javanese Text", "Leelawadee UI", "Leelawadee UI Semilight", "Lucida Console", "Lucida Sans Unicode", "Malgun Gothic",
        "Malgun Gothic Semilight", "Marlett", "Microsoft Himalaya", "Microsoft JhengHei", "Microsoft JhengHei Light",
        "Microsoft JhengHei UI", "Microsoft JhengHei UI Light", "Microsoft New Tai Lue", "Microsoft PhagsPa", "Microsoft Sans Serif",
        "Microsoft Tai Le", "Microsoft YaHei", "Microsoft YaHei Light", "Microsoft YaHei UI", "Microsoft YaHei UI Light",
        "Microsoft Yi Baiti", "MingLiU_HKSCS-ExtB", "MingLiU_MSCS-ExtB", "MingLiU-ExtB", "Mongolian Baiti", "MS Gothic", "MS PGothic",
        "MS UI Gothic", "MV Boli", "Myanmar Text", "Nirmala Text", "Nirmala Text Semilight", "Nirmala UI", "Nirmala UI Semilight",
        "NSimSun", "Palatino Linotype", "PMingLiU-ExtB", "Sans Serif Collection", "Segoe Fluent Icons", "Segoe MDL2 Assets", "Segoe Print",
        "Segoe Script", "Segoe UI", "Segoe UI Black", "Segoe UI Emoji", "Segoe UI Historic", "Segoe UI Light", "Segoe UI Semibold",
        "Segoe UI Semilight", "Segoe UI Symbol", "Segoe UI Variable Display", "Segoe UI Variable Display Light",
        "Segoe UI Variable Display Semib", "Segoe UI Variable Display Semil", "Segoe UI Variable Small", "Segoe UI Variable Small Light",
        "Segoe UI Variable Small Semibol", "Segoe UI Variable Small Semilig", "Segoe UI Variable Text", "Segoe UI Variable Text Light",
        "Segoe UI Variable Text Semibold", "Segoe UI Variable Text Semiligh", "SimSun", "SimSun-ExtB", "SimSun-ExtG", "Sitka Banner",
        "Sitka Banner Semibold", "Sitka Display", "Sitka Display Semibold", "Sitka Heading", "Sitka Heading Semibold", "Sitka Small",
        "Sitka Small Semibold", "Sitka Subheading", "Sitka Subheading Semibold", "Sitka Text", "Sitka Text Semibold", "Sylfaen", "Symbol",
        "Tahoma", "Times New Roman", "Trebuchet MS", "Verdana", "Webdings", "Wingdings", "Yu Gothic", "Yu Gothic Light",
        "Yu Gothic Medium", "Yu Gothic UI", "Yu Gothic UI Light", "Yu Gothic UI Semibold", "Yu Gothic UI Semilight",
    ];

    /// <summary>Each Font.Name and CalendarFont.Name choice list the facts carry.</summary>
    private static IEnumerable<string[]> FontNames(FormFacts facts)
    {
        foreach (KindFacts kind in facts.Kinds.Concat(facts.Roots))
        {
            foreach (DesignProperty property in kind.Properties.Concat(kind.Gives))
            {
                foreach (string[] choices in FontNames(property))
                {
                    yield return choices;
                }
            }
        }
    }

    private static IEnumerable<string[]> FontNames(DesignProperty property)
    {
        if (property.Choices is { } choices && (property.Name.EndsWith("Font.Name", StringComparison.Ordinal) || property.Name == "CalendarFont.Name"))
        {
            yield return [.. choices];
        }
        foreach (DesignProperty part in property.Parts ?? [])
        {
            foreach (string[] nested in FontNames(part))
            {
                yield return nested;
            }
        }
    }

    private static string FullName(string qualified) => qualified.Split(',')[0].Trim();

    [Fact]
    public void A_date_captured_is_marked_and_read_as_the_day_it_is_listed_on() => Cases.Each<(string Type, string Text, string Kept, string Read)>(
    [
        // Captured over midnight, from 31 December 2026 to 1 January 2027; read on 5 March 2030 at 14:07:33.
        ("DateTime", "2026-12-31", "(today)", "2030-03-05"),
        ("DateTime", "2027-01-01", "(today)", "2030-03-05"),
        ("DateTime", "01/01/2027 00:00:02", "(now)", "03/05/2030 14:07:00"),
        ("SelectionRange", "2026-12-31, 2026-12-31", "(today), (today)", "2030-03-05, 2030-03-05"),
        // Windows Forms' own dates, and words that are no date, stay.
        ("DateTime", "12/31/9998", "12/31/9998", "12/31/9998"),
        ("DateTime", "01/01/1753", "01/01/1753", "01/01/1753"),
        ("CultureInfo", "(Default)", "(Default)", "(Default)"),
        ("String", "2026-12-31", "2026-12-31", "2026-12-31"),
    ], row => Assert.Equal((row.Kept, row.Read), (CapturedTimes.Kept(row.Type, row.Text, new DateTime(2026, 12, 31, 23, 59, 50), new DateTime(2027, 1, 1, 0, 0, 5)),
        CapturedTimes.Read(row.Kept, new DateTime(2030, 3, 5, 14, 7, 33)))));

    private static TextFacts Carried()
    {
        using Stream packed = typeof(WinFormsTextTests).Assembly.GetManifestResourceStream("Text.json.gz")!;
        using GZipStream text = new(packed, CompressionMode.Decompress);
        return JsonSerializer.Deserialize(text, FormFactsWire.Text)!;
    }
}
