using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.App;
using Passenger.App.WinForms;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.TestTables;
using Passenger.Tests.Debugging.Helpers;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>Windows Forms' designer held, on every system, to what Windows answered of the same questions: seeded random forms
/// laid out as their running apps lay them out, controls sized by their text, and each kind the Toolbox makes, how it is made,
/// its properties and events, and what a localizable form keeps of it. tests/Win32Asks/Told keeps Windows' answers, forms.txt
/// and kinds.txt.br; on Windows, one no longer answered so writes both anew under artifacts/winforms-told, to take from
/// there where Windows is right.</summary>
[Collection(Beside.Name)]
public sealed partial class WinFormsAnswersTests
{
    private const int Forms = 200;
    private const int Sized = 300;

    private static string Program => Path.Combine(AppContext.BaseDirectory, "winformsdesigner", "Passenger.WinFormsDesigner.dll");

    /// <summary>Seeded random forms of docked and anchored controls, written at random fonts and screens, laid out by the design
    /// surface as the form's running app lays them out at 96 DPI, and controls sized by seeded random words, faces and settings
    /// (labels, check boxes, radio buttons, every kind of text box and combo box): every bound Windows' own.</summary>
    [Fact]
    public async Task Random_forms_and_controls_sized_by_their_text_are_laid_out_as_on_windows()
    {
        List<(string Question, string Answer, string Asked)> answers = [];
        await using (Designer second = new(anchorLayoutV2: true))
        {
            await LaidAsync(second, "AnchorLayoutV2 form", answers, asRunning: false);
        }
        await using Designer designer = new();
        await LaidAsync(designer, "form", answers, asRunning: OperatingSystem.IsWindows());
        foreach ((string type, Func<Random, List<string>> make) in Kinds())
        {
            for (int seed = 1; seed <= Sized; seed++)
            {
                string code = ControlCode(type, make(new Random(seed)));
                FormDesignReply sized = await designer.AskAsync(Blank(code) with { Trial = true });
                answers.Add((string.Create(CultureInfo.InvariantCulture, $"{type} {seed}"), sized.Components?.FirstOrDefault(c => c.Field == "control1")?.Laid is { } at ? $"{at.Width}x{at.Height}" : "none", code));
            }
        }
        Hold("forms.txt", answers);
        if (!OperatingSystem.IsWindows())
        {
            // Windows holds a form to its own screen.
            FormDesignReply large = await designer.AskAsync(Blank(RandomFormCode([new FormPart(string.Empty, "Form", null, ["ClientSize = new System.Drawing.Size(3000, 1600);"]),
                new FormPart("button1", "Button", null, ["Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;", "Location = new System.Drawing.Point(2900, 1560);", "Size = new System.Drawing.Size(75, 23);"])])));
            Assert.True(Laid(large) == "3000x1600; button1 2900,1560 75x23", $"A form made for a larger screen is cut to this one's: {Laid(large)}");
        }
    }

    /// <summary>The seeded forms laid out; <paramref name="asRunning"/>, as their running apps lay them out, which Windows tells
    /// and the design surface is held to. With the second anchor layout a surface lays a few scaled forms out otherwise than
    /// their apps, on Windows too, so it is held to Windows' surface.</summary>
    private static async Task LaidAsync(Designer designer, string what, List<(string Question, string Answer, string Asked)> answers, bool asRunning)
    {
        for (int seed = 1; seed <= Forms; seed++)
        {
            string code = RandomFormCode(RandomForm(new Random(seed)));
            FormDesignReply laid = await designer.AskAsync(Blank(code) with { Running = asRunning });
            answers.Add((string.Create(CultureInfo.InvariantCulture, $"{what} {seed}"), Laid(laid), code));
        }
    }

    /// <summary>The Toolbox's items, and for each kind it makes on a blank form how it is made and what a localizable form keeps
    /// of it, and each component that making holds with its properties and events as the property grid lists them.</summary>
    [Fact]
    public async Task Each_toolbox_kind_is_made_and_listed_as_on_windows()
    {
        await using Designer designer = new();
        List<(string Question, string Answer, string Asked)> answers = [];
        FormDesignRequest blank = Blank(DesignedForms.Blank("Blank").Designer);
        IReadOnlyList<ToolboxEntry> items = (await designer.AskAsync(blank with { Toolbox = true })).Toolbox ?? [];
        answers.AddRange(items.Select(i => ($"Toolbox {i.Name}", JsonSerializer.Serialize(i, PeerJson.Options), string.Empty)));
        // The Toolbox's of Windows Forms, then a user control, which it lists none of.
        foreach ((string name, string type) in items.Where(e => e.Type.Contains("System.Windows.Forms,", StringComparison.Ordinal)).Select(e => (e.Name, e.Type))
            .Append(("UserControl", "System.Windows.Forms.UserControl, System.Windows.Forms")))
        {
            FormDesignReply asked = await designer.AskAsync(blank with { Trial = true, Making = type });
            if (asked.Making is not { } making)
            {
                Assert.True(name == "WebBrowser" && asked.Unmade?.Key == nameof(DesignerSays.NeedsComponent), $"A {name} was not made, saying {asked.Unmade?.Said.English ?? "nothing"}");
                answers.Add(($"{name} made", "none", string.Empty));
                continue;
            }
            string code = Holding(making);
            answers.Add(($"{name} made", JsonSerializer.Serialize(making, PeerJson.Options), string.Empty));
            FormDesignRequest holding = Blank(code);
            foreach (string field in holding.Fields.Select(f => f.Name).Prepend(string.Empty))
            {
                FormDesignReply inspected = await designer.AskAsync(holding with { Trial = true, Inspect = field });
                string whose = $"{name} {(field.Length == 0 ? "form" : field)}";
                // The form's own are the same beside every kind, but for what a kind gives the others.
                answers.AddRange((inspected.Properties ?? []).Where(p => field.Length > 0 || name == "Button" || p.Provider is not null).Select(p => ($"{whose}.{p.Name}", JsonSerializer.Serialize(Anywhere(p), PeerJson.Options), code)));
                if (field.Length > 0 || name == "Button")
                {
                    answers.Add(($"{whose} events", JsonSerializer.Serialize(inspected.Events, PeerJson.Options), code));
                }
            }
            FormDesignReply kept = await designer.AskAsync(blank with { Trial = true, Localizing = [type.Split(',')[0]] });
            answers.Add(($"{name} localizable", JsonSerializer.Serialize(kept.Localized, PeerJson.Options), string.Empty));
        }
        // Internet Explorer's control, which is Windows' alone: the designer says so where one is added.
        Hold("kinds.txt.br", answers, lacking: OperatingSystem.IsWindows() ? null : "WebBrowser ");
    }

    /// <summary>A form of some fifty controls drawn again, its properties and events listed and its code written as Windows Forms'
    /// serializers write it, looks no type's name up in the assemblies that a drawing before looked up: a name is asked of each
    /// of them some thousand times a drawing, a third to a half of its time on Windows (#3692).</summary>
    [Fact]
    public async Task A_form_drawn_again_looks_no_name_up_again()
    {
        await using Designer designer = new();
        string[] kinds = ["Button", "TextBox", "Label", "CheckBox", "ComboBox", "ListBox", "GroupBox", "Panel"];
        List<(string Kind, string Name)> controls = [.. Enumerable.Range(0, 48).Select(i => (kinds[i % kinds.Length], $"control{i}"))];
        string code = "namespace Shop.Views;\n\npartial class Form1\n{\n    private void InitializeComponent()\n    {\n" + string.Concat(controls.Select(c => $"        {c.Name} = new {c.Kind}();\n"))
            + string.Concat(controls.Select((c, i) => $"        {c.Name}.Location = new Point({10 + (i % 8 * 90)}, {10 + (i / 8 * 60)});\n        {c.Name}.Name = \"{c.Name}\";\n        {c.Name}.Size = new Size(80, 40);\n"))
            + "        ClientSize = new Size(800, 450);\n" + string.Concat(controls.Select(c => $"        Controls.Add({c.Name});\n")) + "    }\n\n" + string.Concat(controls.Select(c => $"    private {c.Kind} {c.Name};\n")) + "}\n";
        DesignerSource source = DesignerCode.Read(code, "Shop.Views.Form1") ?? throw new Xunit.Sdk.XunitException($"The form's code was not read:\n{code}");
        FormDesignRequest form = new()
        {
            Sequence = 0, Class = "Shop.Views.Form1", Base = "Form", Usings = FormDesign.ImplicitUsings, Fields = source.Fields, Statements = source.Statements, Nullable = true, Written = true,
        };
        foreach (FormDesignRequest asked in new[] { form with { Inspect = string.Empty }, form with { Inspect = "control0" }, form with { Trial = true } })
        {
            FormDesignReply first = await designer.AskAsync(asked);
            Assert.True(first.Kind == PreviewKinds.Frame, $"The form was not drawn: {first.Message?.English}");
            Assert.True(asked.Inspect != string.Empty || first.Looked > 0, "The first drawing looked no name up, so nothing is held");
            // What a first drawing loads has the names looked for again, once.
            await designer.AskAsync(asked);
            FormDesignReply again = await designer.AskAsync(asked);
            Assert.True(again.Looked == 0, $"The form drawn a third time looked {again.Looked} names up in the assemblies again, {first.Looked} the first time");
        }
    }

    /// <summary>Each property of a form that changes its frame changes the title bar its design is drawn with, as it does where the form runs (#4320), and what has no frame has no bar.</summary>
    [Fact]
    public async Task A_designs_title_bar_shows_what_the_forms_own_has()
    {
        await using Designer designer = new();
        string plain = await BarAsync(string.Empty);
        List<string> unseen = [];
        foreach (string set in (string[])
        [
            "ControlBox = false;", "MinimizeBox = false;", "MaximizeBox = false;", "Text = \"Invoices\";",
            .. OperatingSystem.IsWindows() ? (string[])["ShowIcon = false;", "FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedToolWindow;", "MinimizeBox = false; MaximizeBox = false; HelpButton = true;", "RightToLeft = System.Windows.Forms.RightToLeft.Yes; RightToLeftLayout = true;"] : [],
        ])
        {
            if (await BarAsync(set) == plain)
            {
                unseen.Add(set);
            }
        }
        Assert.True(unseen.Count == 0, $"The design's title bar is the same with {string.Join(" and with ", unseen)}");
        Assert.Equal("none", await BarAsync("FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;"));
        Assert.Equal("none", await BarAsync("ControlBox = false; Text = \"\";"));

        // The bar's pixels, and none where the form's own room begins at the top.
        async Task<string> BarAsync(string set)
        {
            FormDesignReply drawn = await designer.AskAsync(Blank(RandomFormCode([new FormPart(string.Empty, "Form", null, ["ClientSize = new System.Drawing.Size(320, 60);", "Text = \"Orders\";", .. set.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(each => each.Trim() + ";")])])));
            int bar = (int)(drawn.Components?.FirstOrDefault(c => c.Field.Length == 0)?.ClientY ?? throw new Xunit.Sdk.XunitException($"The form was not drawn: {drawn.Message?.English}"));
            using SKBitmap picture = SKBitmap.Decode(drawn.Png);
            return bar == 0 ? "none" : string.Concat(Enumerable.Range(0, bar).SelectMany(y => Enumerable.Range(0, picture.Width).Select(x => ((uint)picture.GetPixel(x, y)).ToString("X", CultureInfo.InvariantCulture))));
        }
    }

    /// <summary>A property as any machine lists it on any day: without the fonts installed and the cultures known there, a date of
    /// this year's as now, and a menu's shadow, which a menu takes from the desktop (Windows Server's has none), as on Windows 11's.</summary>
    private static DesignProperty Anywhere(DesignProperty property) => property with
    {
        Choices = property.Name.EndsWith("Font.Name", StringComparison.Ordinal) || property.Type == "CultureInfo" ? null : property.Choices,
        Text = property.Type is "DateTime" or "SelectionRange" && property.Text.Contains(DateTime.Now.Year.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) ? "now"
            : property is { Name: "DropShadowEnabled", Set: false } && property.Text == DesktopShadows ? bool.TrueString : property.Text,
        Parts = property.Parts?.Select(Anywhere).ToList(),
    };

    /// <summary>Whether this desktop draws a shadow under a menu, as the designer writes it: Windows' setting, and Windows 11's elsewhere.</summary>
    private static readonly string DesktopShadows = (!OperatingSystem.IsWindows() || (SystemParametersInfo(0x1024, 0, out int shadows, 0) && shadows != 0)).ToString();

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint parameter, out int answer, uint update);

    /// <summary>Answers held to Windows' own, but those beginning as <paramref name="lacking"/>, which this system has none of; a
    /// difference is named with what was asked.</summary>
    private static void Hold(string file, List<(string Question, string Answer, string Asked)> answers, string? lacking = null)
    {
        string told = Path.Combine(Debuggees.Root, "tests", "Win32Asks", "Told", file);
        Dictionary<string, string> windows = File.Exists(told) ? Read(told) : [];
        answers = [.. answers.Select(a => a with { Answer = Pictured().Replace(a.Answer, picture => PixelsOf(picture.Value)) })];
        if (lacking is not null)
        {
            answers.RemoveAll(a => a.Question.StartsWith(lacking, StringComparison.Ordinal));
            windows = windows.Where(a => !a.Key.StartsWith(lacking, StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal);
        }
        List<(string Question, string Answer, string Asked)> unlike = [.. answers.Where(a => windows.GetValueOrDefault(a.Question) != a.Answer)];
        string[] unasked = [.. windows.Keys.Except(answers.Select(a => a.Question), StringComparer.Ordinal)];
        string written = string.Empty;
        if (unlike.Count + unasked.Length > 0)
        {
            string anew = Path.Combine(Debuggees.Root, "artifacts", "winforms-told", file);
            Directory.CreateDirectory(Path.GetDirectoryName(anew)!);
            Write(anew, answers.Select(a => $"{a.Question} = {a.Answer}"));
            written = $"; what {(OperatingSystem.IsWindows() ? "Windows" : "the designer")} answers now is in {anew}";
        }
        Assert.True(unlike.Count + unasked.Length == 0, $"{unlike.Count} of {answers.Count} answers are not Windows' ({file}){written}, and {unasked.Length} of its were not asked ({string.Join(", ", unasked.Take(5))}):\n"
            + string.Join("\n\n", unlike.Take(12).Select(u => $"{u.Question}\n  Windows: {windows.GetValueOrDefault(u.Question, "(not asked)")}\n  here:    {u.Answer}\n{u.Asked}")));
    }

    /// <summary>A PNG as JSON carries one, whole or in a .resx's lines.</summary>
    [GeneratedRegex(@"(?<![A-Za-z0-9+/])iVBORw0KGgo(?:[A-Za-z0-9+/=]|\\u002B|\\r|\\n| )+", RegexOptions.CultureInvariant)]
    private static partial Regex Pictured();

    /// <summary>A picture by its size and its pixels, which each system writes into a PNG its own way.</summary>
    private static string PixelsOf(string png)
    {
        string base64 = png.Replace("\\u002B", "+", StringComparison.Ordinal).Replace("\\r", string.Empty, StringComparison.Ordinal).Replace("\\n", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        using SKBitmap? picture = SKBitmap.Decode(Convert.FromBase64String(base64));
        return picture is null ? "no picture" : $"{picture.Width}x{picture.Height} {Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(picture.Pixels.AsSpan())))[..16]}";
    }

    private static Dictionary<string, string> Read(string file)
    {
        using Stream stored = File.OpenRead(file);
        using Stream plain = file.EndsWith(".br", StringComparison.Ordinal) ? new BrotliStream(stored, CompressionMode.Decompress) : stored;
        using StreamReader lines = new(plain);
        Dictionary<string, string> read = new(StringComparer.Ordinal);
        while (lines.ReadLine() is { } line)
        {
            if (line.Split(" = ", 2) is [var question, var answer])
            {
                read[question] = answer;
            }
        }
        return read;
    }

    private static void Write(string file, IEnumerable<string> lines)
    {
        using MemoryStream kept = new();
        using (Stream plain = file.EndsWith(".br", StringComparison.Ordinal) ? new BrotliStream(kept, CompressionLevel.SmallestSize, leaveOpen: true) : kept)
        {
            plain.Write(Encoding.UTF8.GetBytes(string.Concat(lines.Select(l => l + "\n"))));
        }
        AtomicFile.Write(file, kept.ToArray());
    }

    /// <summary>A form's client area and each of its controls' bounds, as one line.</summary>
    private static string Laid(FormDesignReply reply)
    {
        DesignedBox? root = reply.Components?.FirstOrDefault(c => c.Field.Length == 0);
        return string.Create(CultureInfo.InvariantCulture, $"{root?.ClientWidth}x{root?.ClientHeight}")
            + string.Concat((reply.Components ?? []).Where(c => c.Field.Length > 0).OrderBy(c => c.Field, StringComparer.Ordinal)
                .Select(c => string.Create(CultureInfo.InvariantCulture, $"; {c.Field} {c.Laid?.X},{c.Laid?.Y} {c.Laid?.Width}x{c.Laid?.Height}")));
    }

    /// <summary>A control of a random form: its field, its type, the control holding it (none: the form), and its settings,
    /// each one line of its code after <c>this.field.</c>, the form's own under the empty field.</summary>
    private sealed record FormPart(string Field, string Type, string? Holder, List<string> Settings);

    /// <summary>A random form: its client size, then its controls in the order the code makes them, each holder before what
    /// it holds, each holder's in its Controls' order; a <paramref name="plain"/> one with nothing to scale and no label
    /// sized by its text.</summary>
    private static List<FormPart> RandomForm(Random random, bool plain = false)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        List<FormPart> parts = [new FormPart(string.Empty, "Form", null, [string.Create(invariant, $"ClientSize = new System.Drawing.Size({random.Next(150, 600)}, {random.Next(120, 450)});")])];
        // The form written at another font's or screen's scale, which its app scales as it loads.
        string[] fonts = ["6F, 13F", "7F, 15F", "8F, 16F", "10F, 25F", "7F, 17F"];
        string[] screens = ["96F, 96F", "120F, 120F", "144F, 144F", "192F, 192F"];
        switch (plain ? -1 : random.Next(3))
        {
            case 0:
                parts[0].Settings.AddRange([$"AutoScaleDimensions = new System.Drawing.SizeF({fonts[random.Next(fonts.Length)]});", "AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;"]);
                break;
            case 1:
                parts[0].Settings.AddRange([$"AutoScaleDimensions = new System.Drawing.SizeF({screens[random.Next(screens.Length)]});", "AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;"]);
                break;
        }
        string[] docks = ["Top", "Bottom", "Left", "Right", "Fill"];
        string[] edges = ["Top", "Bottom", "Left", "Right"];
        string[] borders = ["None", "FixedSingle", "Fixed3D"];
        void Add(string? holder, int depth)
        {
            int count = random.Next(holder is null ? 1 : 0, holder is null ? 6 : 4);
            for (int i = 0; i < count; i++)
            {
                string[] types = depth < 2 ? ["Button", "TextBox", "Label", "ComboBox", "Panel", "GroupBox"] : ["Button", "TextBox", "Label", "ComboBox"];
                string type = types[random.Next(types.Length)];
                string field = $"{char.ToLowerInvariant(type[0])}{type[1..]}{parts.Count(p => p.Type == type) + 1}";
                List<string> settings =
                [
                    string.Create(invariant, $"Location = new System.Drawing.Point({random.Next(0, 300)}, {random.Next(0, 250)});"),
                    string.Create(invariant, $"Size = new System.Drawing.Size({random.Next(20, 260)}, {random.Next(15, 200)});"),
                ];
                // A holder docked more often, so what it holds is laid out again at another size, a control centred as often as not.
                if (random.Next(type is "Panel" or "GroupBox" ? 2 : 3) == 0)
                {
                    settings.Add($"Dock = System.Windows.Forms.DockStyle.{docks[random.Next(docks.Length)]};");
                }
                else if (random.Next(2) == 0)
                {
                    string[] anchored = random.Next(4) == 0 ? [] : [.. edges.Where(_ => random.Next(2) == 0)];
                    settings.Add($"Anchor = {(anchored.Length == 0 ? "System.Windows.Forms.AnchorStyles.None" : string.Join(" | ", anchored.Select(e => $"System.Windows.Forms.AnchorStyles.{e}")))};");
                }
                if (type == "TextBox" && random.Next(2) == 0)
                {
                    settings.Add("Multiline = true;");
                }
                if (type == "Label" && !plain && random.Next(2) == 0)
                {
                    settings.AddRange(["AutoSize = true;", $"Text = \"{field}\";"]);
                }
                if (type == "Panel" && random.Next(2) == 0)
                {
                    settings.Add($"BorderStyle = System.Windows.Forms.BorderStyle.{borders[random.Next(borders.Length)]};");
                }
                if (type is "Panel" or "GroupBox" && random.Next(3) == 0)
                {
                    settings.Add(string.Create(invariant, $"Padding = new System.Windows.Forms.Padding({random.Next(8)}, {random.Next(8)}, {random.Next(8)}, {random.Next(8)});"));
                }
                parts.Add(new FormPart(field, type, holder, settings));
                if (type is "Panel" or "GroupBox")
                {
                    Add(field, depth + 1);
                }
            }
        }
        Add(null, 0);
        return parts;
    }

    /// <summary>A random form's designer code as Windows Forms' designer writes it: its controls made, its holders' layouts
    /// suspended, each control's section (its properties and the controls it adds in its Controls' order, by name), the
    /// form's own, then the layouts resumed, each holder of an AutoSize control's <paramref name="performed"/>.</summary>
    private static string RandomFormCode(IReadOnlyList<FormPart> parts, bool performed = true)
    {
        IEnumerable<FormPart> controls = parts.Where(p => p.Field.Length > 0);
        // A holder of an AutoSize control (a text box is one unless its code says not) has its layout performed, as the designer writes it.
        bool HoldsAutoSized(string holder) => performed && controls.Any(p => (p.Holder ?? string.Empty) == holder
            && (p.Settings.Contains("AutoSize = true;") || (p.Type == "TextBox" && !p.Settings.Contains("AutoSize = false;"))));
        IEnumerable<FormPart> holders = controls.Where(h => parts.Any(p => p.Holder == h.Field));
        string Section(FormPart part, string target)
        {
            IEnumerable<string> adds = parts.Where(p => p.Field.Length > 0 && p.Holder == (part.Field.Length == 0 ? null : part.Field)).Select(p => $"Controls.Add(this.{p.Field});");
            return string.Concat(part.Settings.Append(part.Field.Length == 0 ? "Name = \"Blank\";" : $"Name = \"{part.Field}\";")
                .Concat(adds).OrderBy(l => l[..l.IndexOfAny([' ', '.'])], StringComparer.Ordinal)
                .Select(l => $"            {target}.{l}\n"));
        }
        return "namespace FormsTreeApp\n{\n    partial class Blank\n    {\n        private void InitializeComponent()\n        {\n"
            + string.Concat(controls.Select(p => $"            this.{p.Field} = new System.Windows.Forms.{p.Type}();\n"))
            + string.Concat(holders.Select(h => $"            this.{h.Field}.SuspendLayout();\n")) + "            this.SuspendLayout();\n"
            + string.Concat(controls.Select(p => Section(p, $"this.{p.Field}"))) + Section(parts[0], "this")
            + string.Concat(holders.Select(h => $"            this.{h.Field}.ResumeLayout(false);\n" + (HoldsAutoSized(h.Field) ? $"            this.{h.Field}.PerformLayout();\n" : string.Empty)))
            + "            this.ResumeLayout(false);\n" + (HoldsAutoSized(string.Empty) ? "            this.PerformLayout();\n" : string.Empty) + "        }\n\n"
            + string.Concat(controls.Select(p => $"        private System.Windows.Forms.{p.Type} {p.Field};\n")) + "    }\n}\n";
    }

    /// <summary>The kinds sized by their text and font, each with its seeded random settings.</summary>
    private static IEnumerable<(string Type, Func<Random, List<string>> Make)> Kinds()
    {
        string[] aligned = ["TopLeft", "TopCenter", "TopRight", "MiddleLeft", "MiddleCenter", "MiddleRight", "BottomLeft", "BottomCenter", "BottomRight"];
        string[] borders = ["None", "FixedSingle", "Fixed3D"];
        string[] styles = ["DropDown", "DropDownList", "Simple"];
        List<string> Checked(Random random) => [.. RandomTexted(random, bordered: false), $"CheckAlign = System.Drawing.ContentAlignment.{aligned[random.Next(aligned.Length)]};"];
        List<string> Boxed(Random random)
        {
            List<string> settings = [.. RandomTexted(random, bordered: false).Where(l => !l.StartsWith("UseMnemonic", StringComparison.Ordinal)
                && !l.StartsWith("Padding", StringComparison.Ordinal) && !l.StartsWith("AutoSize", StringComparison.Ordinal))];
            settings.Insert(random.Next(settings.Count + 1), string.Create(CultureInfo.InvariantCulture, $"Size = new System.Drawing.Size({random.Next(20, 200)}, {random.Next(10, 60)});"));
            settings.Add($"BorderStyle = System.Windows.Forms.BorderStyle.{borders[random.Next(borders.Length)]};");
            if (random.Next(5) == 0)
            {
                settings.Add("Multiline = true;");
            }
            if (random.Next(5) == 0)
            {
                settings.Add("AutoSize = false;");
            }
            return settings;
        }
        static List<string> Only(List<string> settings, params string[] names) => [.. settings.Where(l => names.Any(n => l.StartsWith(n, StringComparison.Ordinal)))];
        return
        [
            ("System.Windows.Forms.Label", random => RandomTexted(random, bordered: true)), ("System.Windows.Forms.CheckBox", Checked), ("System.Windows.Forms.RadioButton", Checked),
            ("System.Windows.Forms.TextBox", Boxed), ("System.Windows.Forms.MaskedTextBox", random => [.. Boxed(random).Where(l => !l.StartsWith("Multiline", StringComparison.Ordinal))]),
            ("System.Windows.Forms.NumericUpDown", random => Only(Boxed(random), "Font", "Size", "BorderStyle")),
            ("System.Windows.Forms.ComboBox", random => [.. Only(Boxed(random), "Font", "Size"), $"DropDownStyle = System.Windows.Forms.ComboBoxStyle.{styles[random.Next(styles.Length)]};"]),
        ];
    }

    /// <summary>A random AutoSize control's settings of its text, each one line of its code after <c>this.control1.</c>.</summary>
    private static List<string> RandomTexted(Random random, bool bordered)
    {
        string[] words = ["label1", "Name:", "&File", "Total", "a", "Hello, World!", "AV Wa To", "fi ff", "(none)", "R&&D", "100%", "Ok?", "Wide WWW", "illicit"];
        string text = string.Join(random.Next(5) == 0 ? "\\r\\n" : " ", Enumerable.Range(0, random.Next(1, 4)).Select(_ => words[random.Next(words.Length)]));
        List<string> settings = ["AutoSize = true;", $"Text = \"{text}\";"];
        if (random.Next(2) == 0)
        {
            string[] faces = ["Segoe UI", "Tahoma", "Microsoft Sans Serif"];
            float[] points = [8F, 8.25F, 9F, 9.75F, 10F, 11F, 12F, 14F];
            string[] styles = ["Regular", "Bold", "Italic", "Bold | System.Drawing.FontStyle.Italic"];
            settings.Add(string.Create(CultureInfo.InvariantCulture,
                $"Font = new System.Drawing.Font(\"{faces[random.Next(faces.Length)]}\", {points[random.Next(points.Length)]}F, System.Drawing.FontStyle.{styles[random.Next(styles.Length)]}, System.Drawing.GraphicsUnit.Point);"));
        }
        if (random.Next(3) == 0)
        {
            settings.Add(string.Create(CultureInfo.InvariantCulture, $"Padding = new System.Windows.Forms.Padding({random.Next(6)}, {random.Next(6)}, {random.Next(6)}, {random.Next(6)});"));
        }
        if (bordered && random.Next(3) == 0)
        {
            settings.Add($"BorderStyle = System.Windows.Forms.BorderStyle.{(random.Next(2) == 0 ? "FixedSingle" : "Fixed3D")};");
        }
        if (random.Next(4) == 0)
        {
            settings.Add("UseMnemonic = false;");
        }
        if (random.Next(5) == 0)
        {
            settings.Add(string.Create(CultureInfo.InvariantCulture, $"MinimumSize = new System.Drawing.Size({random.Next(80)}, {random.Next(40)});"));
        }
        return settings;
    }

    /// <summary>A blank form's code holding one control of a type and these settings, in the order Windows Forms' designer writes them.</summary>
    private static string ControlCode(string type, IEnumerable<string> settings) =>
        "namespace FormsTreeApp\n{\n    partial class Blank\n    {\n        private void InitializeComponent()\n        {\n"
        + $"            this.control1 = new {type}();\n"
        + string.Concat(settings.Concat(["Location = new System.Drawing.Point(12, 12);", "Name = \"control1\";"]).OrderBy(l => l[..l.IndexOf(' ', StringComparison.Ordinal)], StringComparer.Ordinal)
            .Select(l => $"            this.control1.{l}\n"))
        + $"            this.Controls.Add(this.control1);\n        }}\n\n        private {type} control1;\n    }}\n}}\n";

    /// <summary>A blank form's request (FormsTreeApp.Blank, a form, in a qualified file) of its designer code.</summary>
    private static FormDesignRequest Blank(string designer)
    {
        DesignerSource source = DesignerCode.Read(designer, "FormsTreeApp.Blank") ?? throw new Xunit.Sdk.XunitException($"A blank form's code was not read:\n{designer}");
        return new FormDesignRequest
        {
            Sequence = 0, Class = "FormsTreeApp.Blank", Base = "System.Windows.Forms.Form", Usings = source.Usings, Fields = source.Fields, Statements = source.Statements,
            Qualified = source.Layout.Qualified,
        };
    }

    /// <summary>A blank form's designer code holding what a making writes: its InitializeComponent's lines and its fields.</summary>
    private static string Holding(ToolboxMaking making) =>
        "namespace FormsTreeApp\n{\n    partial class Blank\n    {\n        private System.ComponentModel.IContainer components = null;\n\n        private void InitializeComponent()\n        {\n"
        + string.Concat(making.Lines.Select(l => $"            {l}\n")) + "        }\n\n" + string.Concat(making.Fields.Select(f => $"        {f}\n")) + "    }\n}\n";

    /// <summary>The designer in a process of its own, as Passenger starts it: each request a JSON line, its answer to it waited for.</summary>
    internal sealed class Designer : IAsyncDisposable
    {
        private readonly Process process;
        private readonly ConcurrentDictionary<int, TaskCompletionSource<FormDesignReply>> waiting = new();
        private readonly Task heard;
        private readonly ConcurrentQueue<string> said = new();
        private int sequence;

        /// <param name="anchorLayoutV2">Whether it runs with Windows Forms' second anchor layout on, as a project's runtime configuration turns it on.</param>
        /// <param name="assembly">The build of a project for .NET Framework it draws from; none for none.</param>
        /// <param name="x86">The x86 .NET's folder, for a 32-bit designer of Windows'; none for the machine's own.</param>
        /// <param name="forms">The Windows Forms the project is compiled against, its reference assembly; none for one not known.</param>
        public Designer(bool anchorLayoutV2 = false, string? assembly = null, string? x86 = null, string? forms = null)
        {
            string[] built = [.. assembly is null ? [] : new[] { "--assembly", assembly }, .. forms is null ? [] : new[] { "--forms", forms }];
            ProcessStartInfo start = OperatingSystem.IsWindows()
                ? ChildProcesses.DotnetCommand(["exec", .. anchorLayoutV2 ? new[] { "--runtimeconfig", Path.ChangeExtension(Second(), ".runtimeconfig.json") } : [], Program, .. built])
                : ChildProcesses.FormsCommand(Program, anchorLayoutV2 ? ["--assembly", Second()] : built);
            if (x86 is not null)
            {
                start.FileName = Path.Combine(x86, Dotnet.HostName);
            }
            if (!OperatingSystem.IsWindows())
            {
                // Values are written as the machine Windows' were asked on writes them.
                start.Environment["LC_ALL"] = "en_US.UTF-8";
            }
            start.RedirectStandardInput = true;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            process = ChildProcesses.Start(start);
            heard = ChildProcesses.Hear(process, line =>
            {
                if (line.StartsWith('{') && JsonSerializer.Deserialize(line, FormDesignWire.Reply) is { } reply)
                {
                    Of(reply.Sequence).TrySetResult(reply);
                }
            }, said.Enqueue);
        }

        /// <summary>A built project whose configuration turns the second anchor layout on: this one, of which a form asks nothing.</summary>
        private static string Second()
        {
            string built = typeof(Designer).Assembly.Location;
            string assembly = Path.Combine(TestFolders.Create("winforms-second-"), Path.GetFileName(built));
            File.Copy(built, assembly);
            File.WriteAllText(Path.ChangeExtension(assembly, ".runtimeconfig.json"), $$$"""
                {"runtimeOptions": {"tfm": "net11.0", "frameworks": [{"name": "Microsoft.NETCore.App", "version": "11.0.0"}, {"name": "{{{FrameworkNames.WindowsDesktop}}}", "version": "11.0.0"}],
                "configProperties": {"{{{WindowsFormsSwitches.AnchorLayoutV2}}}": true} } }
                """);
            return assembly;
        }

        private TaskCompletionSource<FormDesignReply> Of(int asked) => waiting.GetOrAdd(asked, _ => new TaskCompletionSource<FormDesignReply>(TaskCreationOptions.RunContinuationsAsynchronously));

        public async Task<FormDesignReply> AskAsync(FormDesignRequest request)
        {
            FormDesignRequest asked = request with { Sequence = ++sequence };
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(asked, PeerJson.Options));
            await process.StandardInput.FlushAsync();
            Task<FormDesignReply> answer = Of(asked.Sequence).Task;
            bool ended = await Waiting.Within(Task.WhenAny(answer, heard), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
            Assert.True(answer.IsCompleted, $"The designer {(ended ? "ended before it answered" : "did not answer")} request {asked.Sequence}: {string.Join('\n', said.TakeLast(20))}");
            return await answer;
        }

        public async ValueTask DisposeAsync()
        {
            ChildProcesses.Kill(process);
            await heard.Ended();
            process.Dispose();
        }
    }
}
