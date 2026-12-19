using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Forms.Design;
using System.Windows.Forms.VisualStyles;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>Windows Forms' own facts captured as data for a design drawn where Windows Forms does not run: each kind the
/// Toolbox offers made on a blank form as the Toolbox makes it, with whatever its designer made with it, each listed as the
/// property grid lists it there, each item its collections take made as their editors make one, and what a localizable
/// form's .resx keeps of each; and faces' text as GDI measures it. Values are written in the invariant culture, types by
/// their full names.</summary>
internal static partial class Capture
{
    /// <summary>The properties Windows Forms gives a control from its holder until it is set its own.</summary>
    private static readonly string[] Ambient = ["BackColor", "Cursor", "Font", "ForeColor", "RightToLeft"];

    private const string Form = "System.Windows.Forms.Form";

    /// <summary>The faces whose text is measured: Windows' own for a form's text, today's and those of older forms.</summary>
    public static readonly string[] Faces = ["Segoe UI", "Microsoft Sans Serif", "Tahoma"];

    /// <summary>The characters whose advances are measured: Latin, Greek and Cyrillic.</summary>
    public static readonly int[][] Ranges = [[0x20, 0x7E], [0xA0, 0x24F], [0x370, 0x3FF], [0x400, 0x4FF]];

    /// <summary>Strings whose extents show how Windows Forms pads, joins and measures a control's text.</summary>
    public static readonly string[] Samples =
    [
        "label1", "button1", "checkBox1", "radioButton1", "linkLabel1", "Form1", "The quick brown fox jumps over the lazy dog.", "Hello, World!",
        "MMMMMMMM", "iiiiiiii", "AV Wa To ff fi", "Ünïcödé Ωμέγα Привет", "&File", "1234567890",
    ];

    /// <summary>Windows 11's own faces a font's Name offers, as carried; a capture host's extra faces stay out.</summary>
    private static readonly string[] FontNames =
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

    private const string UserControl = "System.Windows.Forms.UserControl";

    public static FormFacts Kinds()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Dictionary<string, KindFacts> kinds = new(StringComparer.Ordinal);
        List<string> order = [];
        List<ToolboxEntry> toolbox = Toolbox.Listed(null, typeof(Form));
        List<Type> listed = [.. toolbox.Select(e => Type.GetType(e.Type)).OfType<Type>()];
        foreach (Type type in listed)
        {
            Make(type, toolboxed: true);
        }
        // Windows Forms' other kinds, which a project's own build on: kept as seen beside a Toolbox kind, else made alone.
        foreach (Type type in Toolbox.OwnKinds().Except(listed).Where(t => !kinds.ContainsKey(Key(t))).OrderBy(t => t.Name, StringComparer.Ordinal).ToList())
        {
            Make(type, toolboxed: false);
        }
        foreach (string key in order.ToList())
        {
            KindFacts kind = kinds[key];
            if (Type.GetType(kind.Type) is not { } owner || kind.Field is null)
            {
                continue;
            }
            List<ItemFacts> items = [];
            foreach (DesignProperty collection in kind.Properties.Where(p => p.Adds is not null))
            {
                foreach (string added in collection.Adds!)
                {
                    StandardOutput.Log.WriteLine($"Capturing {owner.Name}'s {collection.Name} of {added.Split(',')[0]}");
                    using Designer blank = Designer.BlankOf(Form);
                    ToolboxMaking? made = Type.GetType(added) is { } item ? blank.ItemMade(owner, collection.Name, item) : null;
                    items.Add(new ItemFacts(collection.Name, added) { Making = made });
                    Seen(blank, kinds, order, null);
                }
            }
            kinds[key] = kinds[key] with { Items = items };
        }
        // Each kind on a blank form of its own, as a localizable form's kinds are asked one by one.
        foreach (string key in order.Where(k => kinds[k].Field is not null))
        {
            using Designer blank = Designer.BlankOf(Form);
            if (blank.Localized([key], qualified: true).FirstOrDefault(k => k.Kind == key) is { } kept)
            {
                kinds[key] = kinds[key] with { Localized = kept };
            }
        }
        List<KindFacts> roots = [];
        foreach (string based in (string[])[Form, UserControl])
        {
            using Designer blank = Designer.BlankOf(based);
            LocalizedKind? localized = blank.Localized([], qualified: true).FirstOrDefault(k => k.Kind.Length == 0);
            using Designer fresh = Designer.BlankOf(based);
            if (fresh.Designed is var (host, root))
            {
                roots.Add(Facts(root, host, root) with { Localized = localized });
            }
        }
        return new FormFacts(typeof(Form).Assembly.GetName().Version?.ToString() ?? string.Empty)
        {
            Kinds = [.. order.Select(k => kinds[k])],
            Roots = roots,
            Toolbox = toolbox,
            Colours = Enum.GetValues<KnownColor>().Distinct().ToDictionary(c => c.ToString(), c => (uint)Color.FromKnownColor(c).ToArgb(), StringComparer.Ordinal),
            Metrics = Metrics(),
        };

        // A kind made on a blank form as the Toolbox makes it, with what its designer made beside it.
        void Make(Type type, bool toolboxed)
        {
            StandardOutput.Log.WriteLine($"Capturing {type.Name}");
            using Designer blank = Designer.BlankOf(Form);
            ToolboxMaking? making = blank.Made(type);
            Seen(blank, kinds, order, type);
            string key = Key(type);
            kinds[key] = (kinds.GetValueOrDefault(key) ?? new KindFacts(type.AssemblyQualifiedName!)) with { Making = making, Png = toolboxed ? null : Toolbox.Picture(type), Size = Fresh(type) };
            if (!order.Contains(key))
            {
                order.Add(key);
            }
        }
    }

    /// <summary>The size of a control of a type new from its constructor of no arguments; none for a type of none, or no control.</summary>
    private static int[]? Fresh(Type type)
    {
        if (!typeof(Control).IsAssignableFrom(type) || type.GetConstructor(Type.EmptyTypes) is not { } made)
        {
            return null;
        }
        using Control control = (Control)made.Invoke(null);
        return [control.Width, control.Height];
    }

    /// <summary>A window's parts as Windows sizes them here: its title bar, and a form's frame round its client area in each
    /// border style.</summary>
    private static Dictionary<string, int> Metrics()
    {
        Dictionary<string, int> metrics = new(StringComparer.Ordinal) { ["Caption"] = SystemInformation.CaptionHeight };
        foreach (FormBorderStyle style in Enum.GetValues<FormBorderStyle>())
        {
            using Form framed = new() { FormBorderStyle = style, ClientSize = new Size(300, 300) };
            metrics[$"Border.{style}.Width"] = framed.Width - framed.ClientSize.Width;
            metrics[$"Border.{style}.Height"] = framed.Height - framed.ClientSize.Height;
        }
        // The least size a bordered form's window may be tracked to, which holds its size (its most is the screen's, the machine's own).
        metrics["Window.Least.Width"] = SystemInformation.MinWindowTrackSize.Width;
        metrics["Window.Least.Height"] = SystemInformation.MinWindowTrackSize.Height;
        // The borders' sizes a text box, a combo box and an up-down box take their heights by.
        metrics["System.BorderSize"] = SystemInformation.BorderSize.Height;
        metrics["System.Border3DSize"] = SystemInformation.Border3DSize.Height;
        metrics["System.FixedFrameBorderSize"] = SystemInformation.FixedFrameBorderSize.Height;
        // The check's and the dot's sizes as the theme draws them, which a check box and a radio button lay out by.
        using Bitmap canvas = new(1, 1);
        using Graphics graphics = Graphics.FromImage(canvas);
        metrics["Glyph.CheckBox"] = CheckBoxRenderer.GetGlyphSize(graphics, CheckBoxState.MixedNormal).Width;
        metrics["Glyph.RadioButton"] = RadioButtonRenderer.GetGlyphSize(graphics, RadioButtonState.UncheckedNormal).Width;
        return metrics;
    }

    /// <summary>A type's key among the kinds: its full name, as a qualified file and a localizable form's kinds name it.</summary>
    private static string Key(Type type) => (type.FullName ?? type.Name).Replace('+', '.');

    /// <summary>Every component a blank form's surface holds, but its root, taken as a kind where its type is not one yet (and
    /// again where it is <paramref name="made"/>, the kind the surface was made for), with the properties of each that take
    /// the holder's value, found by giving the holder others.</summary>
    private static void Seen(Designer blank, Dictionary<string, KindFacts> kinds, List<string> order, Type? made)
    {
        if (blank.Designed is not var (host, root))
        {
            return;
        }
        List<IComponent> taken = [];
        // The designers' own parts (a strip's Type Here box) are none of the form's.
        foreach (IComponent component in Held(host, root).Where(c => c.GetType().IsVisible))
        {
            string key = Key(component.GetType());
            if (!kinds.ContainsKey(key) || component.GetType() == made && taken.All(t => t.GetType() != made))
            {
                kinds[key] = Facts(component, host, root);
                taken.Add(component);
                if (!order.Contains(key))
                {
                    order.Add(key);
                }
            }
        }
        foreach (IComponent provider in taken.Where(c => c is IExtenderProvider))
        {
            string name = Components.NameOf(provider, root);
            Button extended = (Button)host.CreateComponent(typeof(Button));
            root.Controls.Add(extended);
            string key = Key(provider.GetType());
            kinds[key] = kinds[key] with
            {
                Gives = [.. Inspecting.Properties(extended, host, _ => false, t => Key(t)).Where(p => p.Provider == name).Select(Anywhere)],
                GivesRoot = Inspecting.Properties(root, host, _ => false, t => Key(t)).Any(p => p.Provider == name),
            };
            root.Controls.Remove(extended);
            host.DestroyComponent(extended);
        }
        Dictionary<IComponent, Dictionary<string, string>> before = taken.ToDictionary(c => c, Texts);
        Holder(root, "Font", new Font("Arial", 13f));
        Holder(root, "BackColor", Color.Red);
        Holder(root, "ForeColor", Color.Blue);
        Holder(root, "Cursor", Cursors.Hand);
        Holder(root, "RightToLeft", RightToLeft.Yes);
        foreach (IComponent component in taken)
        {
            Dictionary<string, string> after = Texts(component);
            string key = Key(component.GetType());
            kinds[key] = kinds[key] with { Follows = [.. Ambient.Where(p => before[component].TryGetValue(p, out string? was) && after.GetValueOrDefault(p) != was)] };
        }
    }

    private static void Holder(Control root, string property, object value) => TypeDescriptor.GetProperties(root)[property]?.SetValue(root, value);

    private static Dictionary<string, string> Texts(IComponent component) =>
        TypeDescriptor.GetProperties(component, [BrowsableAttribute.Yes]).Cast<PropertyDescriptor>()
            .ToDictionary(p => p.Name, p => Text(p, component), StringComparer.Ordinal);

    private static string Text(PropertyDescriptor property, IComponent component)
    {
        try
        {
            return property.Converter.ConvertToInvariantString(property.GetValue(component)) ?? string.Empty;
        }
        catch (Exception unread) when (unread is TargetInvocationException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return string.Empty;
        }
    }

    /// <summary>The components a surface holds: its container's, and the parts its controls make of their own (a split
    /// container's panels), each once, the root left out.</summary>
    private static IEnumerable<IComponent> Held(IDesignerHost host, Control root)
    {
        HashSet<IComponent> seen = [root];
        foreach (IComponent component in host.Container.Components)
        {
            if (seen.Add(component))
            {
                yield return component;
            }
        }
        Stack<Control> holders = new([root]);
        while (holders.TryPop(out Control? holder))
        {
            foreach (Control control in holder.Controls)
            {
                holders.Push(control);
                if (control.Site is not null && seen.Add(control))
                {
                    yield return control;
                }
            }
        }
    }

    /// <summary>A component as the property grid lists it, its types and its events.</summary>
    private static KindFacts Facts(IComponent component, IDesignerHost host, Control root)
    {
        Type type = component.GetType();
        List<string> bases = [];
        for (Type? at = type.BaseType; at is not null; at = at.BaseType)
        {
            bases.Add(Key(at));
        }
        return new KindFacts(type.AssemblyQualifiedName!)
        {
            Field = Components.NameOf(component, root),
            Bases = bases,
            Interfaces = [.. type.GetInterfaces().Select(Key).Order(StringComparer.Ordinal)],
            // Every property counted written, so a part says whether one just made serializes it.
            Properties = [.. Inspecting.Properties(component, host, _ => true, t => Key(t)).Select(Anywhere)],
            Events = [.. TypeDescriptor.GetEvents(component, [BrowsableAttribute.Yes]).Cast<EventDescriptor>().OrderBy(e => e.Name, StringComparer.Ordinal).Select(Event)],
            DefaultEvent = TypeDescriptor.GetDefaultEvent(component)?.Name,
            Control = component is Control,
            Holds = host.GetDesigner(component) is ParentControlDesigner,
            Adornments = Adornments(component),
            FixedWidth = Styled(component, ControlStyles.FixedWidth),
            FixedHeight = Styled(component, ControlStyles.FixedHeight),
        };
    }

    private static readonly DateTime Began = DateTime.Now;

    /// <summary>A property without what belongs to the machine and the day it was captured on: the capture's dates marked as
    /// such, of the machine's cultures only the default, and of a font's Name the faces Windows 11 itself has.</summary>
    private static DesignProperty Anywhere(DesignProperty property) => property with
    {
        Text = CapturedTimes.Kept(property.Type, property.Text, Began, DateTime.Now),
        Choices = ChoicesAnywhere(property),
        Parts = property.Parts is { } parts ? [.. parts.Select(Anywhere)] : null,
    };

    /// <summary>The choices a property carries: a culture's default alone, a font Name's Windows 11 faces, else as listed.</summary>
    private static IReadOnlyList<string>? ChoicesAnywhere(DesignProperty property) =>
        property is { Type: "CultureInfo", Choices: [var none, ..] } ? [none]
        : property is { Choices: not null } && property.Name.EndsWith("Font.Name", StringComparison.Ordinal) ? FontNames
        : property.Choices;

    private static EventFacts Event(EventDescriptor raised)
    {
        NullabilityInfoContext nullability = new();
        MethodInfo? invoke = raised.EventType.GetMethod("Invoke");
        return new EventFacts(raised.Name, raised.Category)
        {
            Description = raised.Description is { Length: > 0 } said ? said : null,
            Delegate = Key(raised.EventType),
            Returns = invoke is null ? null : invoke.ReturnType == typeof(void) ? "void" : Key(invoke.ReturnType),
            Parameters = invoke is null ? [] : [.. invoke.GetParameters().Select(p => new ParameterFacts(Key(p.ParameterType), p.Name ?? string.Empty,
                !p.ParameterType.IsValueType && nullability.Create(p).WriteState == NullabilityState.Nullable))],
        };
    }

    /// <summary>Each face's text as GDI lays it out at 96 DPI at each size and style: its metrics, each character's advance
    /// over <paramref name="ranges"/>, and samples measured as Windows Forms measures a control's text.</summary>
    public static TextFacts Text(IReadOnlyList<string> faces, int least, int most, IReadOnlyList<int[]> ranges, IReadOnlyList<string> samples)
    {
        List<FaceFacts> measured = [];
        IntPtr screen = CreateCompatibleDC(IntPtr.Zero);
        using Form host = new();
        _ = host.Handle;
        try
        {
            foreach (string face in faces)
            {
                foreach (FontStyle style in (FontStyle[])[FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic])
                {
                    for (int pixels = least; pixels <= most; pixels++)
                    {
                        using Font font = new(face, pixels, style, GraphicsUnit.Pixel);
                        measured.Add(Measured(screen, font, face, pixels, style, ranges, samples) with
                        {
                            ComboHeight = ComboHeight(host, font, ComboBoxStyle.DropDown),
                            ComboListHeight = ComboHeight(host, font, ComboBoxStyle.DropDownList),
                        });
                    }
                }
            }
        }
        finally
        {
            DeleteDC(screen);
        }
        List<FamilyFacts> families = [];
        foreach (string face in faces)
        {
            using FontFamily family = new(face);
            foreach (FontStyle style in (FontStyle[])[FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic])
            {
                families.Add(new FamilyFacts(face, style.ToString(), family.GetEmHeight(style), family.GetLineSpacing(style)));
            }
        }
        return new TextFacts(ranges) { Faces = measured, Families = families };
    }

    /// <summary>The height Windows gives a combo box of a font and style once it is made in a form.</summary>
    private static int ComboHeight(Form host, Font font, ComboBoxStyle style)
    {
        using ComboBox combo = new() { Font = font, DropDownStyle = style };
        host.Controls.Add(combo);
        _ = combo.Handle;
        int height = combo.Height;
        host.Controls.Remove(combo);
        return height;
    }

    private static FaceFacts Measured(IntPtr screen, Font font, string face, int pixels, FontStyle style, IReadOnlyList<int[]> ranges, IReadOnlyList<string> samples)
    {
        IntPtr handle = font.ToHfont();
        IntPtr was = SelectObject(screen, handle);
        try
        {
            GetTextMetricsW(screen, out TextMetric metric);
            List<int> advances = [];
            foreach (int[] range in ranges)
            {
                int[] widths = new int[range[1] - range[0] + 1];
                GetCharWidth32W(screen, (uint)range[0], (uint)range[1], widths);
                advances.AddRange(widths);
            }
            // The kerning TextRenderer applies, read pair by pair over the printable characters: what each takes beyond its advances.
            List<int[]> kerning = [];
            for (int first = 0x20; first <= 0x7E; first++)
            {
                for (int second = 0x20; second <= 0x7E; second++)
                {
                    int width = TextRenderer.MeasureText(string.Concat((char)first, (char)second), font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
                    if (width - advances[first - 0x20] - advances[second - 0x20] is var kerned and not 0)
                    {
                        kerning.Add([first, second, kerned]);
                    }
                }
            }
            List<SampleFacts> measuredSamples = [];
            foreach (string sample in samples)
            {
                Size padded = TextRenderer.MeasureText(sample, font);
                Size bare = TextRenderer.MeasureText(sample, font, Size.Empty, TextFormatFlags.NoPadding);
                GetTextExtentPoint32W(screen, sample, sample.Length, out Extent extent);
                measuredSamples.Add(new SampleFacts(sample, padded.Width, padded.Height, bare.Width, extent.Width));
            }
            return new FaceFacts(face, pixels, style.ToString())
            {
                Height = metric.Height,
                Ascent = metric.Ascent,
                Descent = metric.Descent,
                InternalLeading = metric.InternalLeading,
                ExternalLeading = metric.ExternalLeading,
                AverageWidth = metric.AverageWidth,
                Advances = advances,
                Kerning = kerning,
                Samples = measuredSamples,
                ScaleWidth = ScaleWidth(screen, metric),
            };
        }
        finally
        {
            SelectObject(screen, was);
            DeleteObject(handle);
        }
    }

    /// <summary>A face's auto-scale width as Windows Forms works it out (ContainerControl's font dimensions): for a face of
    /// variable pitch, its Latin letters' extent over their count, rounded; else its average character width.</summary>
    private static int ScaleWidth(IntPtr screen, TextMetric metric)
    {
        const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const byte VariablePitch = 1;
        if ((metric.PitchAndFamily & VariablePitch) == 0)
        {
            return metric.AverageWidth;
        }
        GetTextExtentPoint32W(screen, Letters, Letters.Length, out Extent extent);
        return (int)Math.Round(extent.Width / (float)Letters.Length);
    }

    /// <summary>What a control's window adds round its client area, by each BorderStyle it may take (its own under the empty
    /// name), as its window styles make it; none for no control.</summary>
    private static Dictionary<string, int[]>? Adornments(IComponent component)
    {
        if (component is not Control control)
        {
            return null;
        }
        Dictionary<string, int[]> adornments = new(StringComparer.Ordinal) { [string.Empty] = Adorned(control) };
        if (control.GetType().GetProperty("BorderStyle") is { CanWrite: true, PropertyType.IsEnum: true } border && border.GetValue(control) is { } was)
        {
            foreach (object style in Enum.GetValues(border.PropertyType))
            {
                border.SetValue(control, style);
                adornments[style.ToString()!] = Adorned(control);
            }
            border.SetValue(control, was);
        }
        return adornments;
    }

    /// <summary>A control's window's border round its client area, as its CreateParams' styles make it.</summary>
    internal static int[] Adorned(Control control)
    {
        CreateParams made = (CreateParams)typeof(Control).GetProperty("CreateParams", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(control)!;
        Bounds rect = default;
        AdjustWindowRectEx(ref rect, (uint)made.Style, false, (uint)made.ExStyle);
        return [rect.Right - rect.Left, rect.Bottom - rect.Top];
    }

    /// <summary>A control's style, which only the control reads (Control.GetStyle).</summary>
    internal static bool Styled(IComponent component, ControlStyles style) =>
        component is Control control && (bool)typeof(Control).GetMethod("GetStyle", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(control, [style])!;

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustWindowRectEx(ref Bounds rect, uint style, [MarshalAs(UnmanagedType.Bool)] bool menu, uint exStyle);

    [StructLayout(LayoutKind.Sequential)]
    private struct TextMetric
    {
        public int Height;
        public int Ascent;
        public int Descent;
        public int InternalLeading;
        public int ExternalLeading;
        public int AverageWidth;
        public int MaxCharWidth;
        public int Weight;
        public int Overhang;
        public int DigitizedAspectX;
        public int DigitizedAspectY;
        public ushort FirstChar;
        public ushort LastChar;
        public ushort DefaultChar;
        public ushort BreakChar;
        public byte Italic;
        public byte Underlined;
        public byte StruckOut;
        public byte PitchAndFamily;
        public byte CharSet;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Extent
    {
        public int Width;
        public int Height;
    }

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CreateCompatibleDC(IntPtr dc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(IntPtr dc);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr SelectObject(IntPtr dc, IntPtr gdiObject);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr gdiObject);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextMetricsW(IntPtr dc, out TextMetric metric);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCharWidth32W(IntPtr dc, uint first, uint last, [Out] int[] widths);

    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextExtentPoint32W(IntPtr dc, string text, int length, out Extent extent);
}
