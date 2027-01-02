using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Passenger.App.Containers;
using Passenger.App.Mcp;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;

namespace Passenger.App.Showing;

/// <summary>Controls of Passenger's own, a tool window's or a dialog's, told and drawn where they stand: each thing a person
/// reads or uses in them by what it is and says, a tree's rows under those they stand under, and never a template's parts;
/// and every place that shows a secret, whether it is told or not. Nothing in them is changed, and no reader's peer made,
/// which would tell of what moves from then on.</summary>
internal static class ShownControls
{
    /// <summary>Told of a view and drawn, at so many pixels a unit.</summary>
    /// <param name="masking">What a text is told as, a secret in it hidden.</param>
    /// <param name="readable">Whether an editor's text is a file's the agent reads as it is.</param>
    public static ShownPicture Of(Control view, string title, double scale, Func<string, string> masking, Func<CodeEditor, bool> readable) =>
        Of(view, title, () => Drawn(view, scale), masking, readable);

    /// <summary>Told of a view apart from any window, and drawn by what it stands in.</summary>
    public static ShownPicture Of(UnseenRoot seen, string title, Func<string, string> masking, Func<CodeEditor, bool> readable) =>
        Of(seen.View, title, seen.Draw, masking, readable);

    private static ShownPicture Of(Control view, string title, Func<ShownPixels> drawn, Func<string, string> masking, Func<CodeEditor, bool> readable)
    {
        UiThread.Check();
        view.UpdateLayout();
        // First, as what draws itself may know its parts only once it has.
        ShownPixels pixels = drawn();
        List<ShownPart> parts = [];
        Tell(view, view, null, parts, masking, within: false);
        LookBox whole = new(0, 0, view.Bounds.Width, view.Bounds.Height);
        return new ShownPicture(string.Empty)
        {
            Title = title,
            Pixels = pixels,
            Width = whole.Width,
            Height = whole.Height,
            Parts = ShownPart.InSight(parts, whole),
            Covered = [.. Secrets(view, masking, readable)],
        };
    }

    /// <summary>Tells a visual and what it holds. <paramref name="within"/> a row or a button, whose words are told already,
    /// only what is used on its own is.</summary>
    private static void Tell(Visual visual, Control view, int? holder, List<ShownPart> parts, Func<string, string> masking, bool within)
    {
        if (!visual.IsVisible || visual.Opacity <= 0 || visual is ScrollBar)
        {
            return;
        }
        if (visual is Control { } drawing && drawing is IDrawsText or ITellsNodes)
        {
            int at = Add(parts, view, drawing, Kind(drawing), null, null, holder);
            foreach ((string line, Rect box) in Lines(drawing, masking))
            {
                if (box is { Width: > 0, Height: > 0 } && line.Length > 0 && BoxOf(drawing, box, view) is { } place)
                {
                    parts.Add(new ShownPart(drawing is CellGrid ? "Row" : drawing is ITellsNodes ? "Node" : "Line", place) { Text = line, Holder = at });
                }
            }
            return;
        }
        (string Type, string? Says, string? State)? told = visual switch
        {
            TextBox box => ("Field", box.PasswordChar != '\0' ? (box.Text is { Length: > 0 } ? ContainerSecrets.Masked : null) : box.Text is { Length: > 0 } text ? text : box.PlaceholderText, null),
            ComboBox drop => ("DropDown", WordsIn(drop, view), null),
            ToggleButton toggle => (toggle.GetType() == typeof(ToggleButton) ? "Toggle" : toggle.GetType().Name, WordsIn(toggle, view), toggle.IsChecked switch { true => "on", false => "off", null => "partly on" }),
            Button button => ("Button", WordsIn(button, view), null),
            ListBoxItem row => ("Row", WordsIn(row, view), row.IsSelected ? "chosen" : null),
            TextBlock { Text: var text } block when !within => ("Text", OneLine(block.Inlines is { Count: > 0 } inlines ? inlines.Text : text), null),
            ListBox { ItemCount: > 0 } list => ("List", null, Counted(list)),
            Charts.ValueChart chart => ("Chart", chart.Said?.English, null),
            // Its name says how long the run is and what it tells of.
            Profiling.Timeline => ("Chart", null, null),
            _ => null,
        };
        int? now = holder;
        if (told is var (type, says, state) && !(visual is TextBlock && says is null))
        {
            Control control = (Control)visual;
            (int Depth, bool? Open)? stands = control is ListBoxItem && ItemsControl.ItemsControlFromItemContainer(control) is TreeList tree ? tree.Told(control) : null;
            string? opened = stands?.Open switch { true => "open", false => "closed", null => null };
            now = Add(parts, view, control, type, says is null ? null : masking(says), string.Join(", ", ((string?[])[state, opened]).OfType<string>()), stands is { } row ? Above(parts, holder, row.Depth) : holder, stands?.Depth);
            if (visual is TextBlock or TextBox or ComboBox)
            {
                return;
            }
            within = visual is not ItemsControl;
        }
        // A list scrolled holds its rows in the order it made them again, not the one they stand in.
        IEnumerable<Visual> held = visual is VirtualizingPanel ? visual.GetVisualChildren().OrderBy(c => c.Bounds.Y).ThenBy(c => c.Bounds.X) : visual.GetVisualChildren();
        foreach (Visual child in held)
        {
            Tell(child, view, now, parts, masking, within);
        }
    }

    /// <summary>The row of a tree a row at a depth stands under: the last told under the same list that is less deep.</summary>
    private static int? Above(List<ShownPart> parts, int? list, int depth)
    {
        for (int i = parts.Count - 1; i >= 0 && i != list; i--)
        {
            if (parts[i].Depth is { } deep && deep < depth)
            {
                return i;
            }
        }
        return list;
    }

    private static int Add(List<ShownPart> parts, Control view, Control control, string type, string? says, string? state, int? holder, int? depth = null)
    {
        string? named = Named(control);
        parts.Add(new ShownPart(type, BoxOf(control, new Rect(control.Bounds.Size), view) ?? new LookBox(0, 0, 0, 0))
        {
            Text = says is { Length: > 0 } ? named is { Length: > 0 } && !says.Contains(named, StringComparison.Ordinal) ? $"{named}: {says}" : says : named,
            State = state is { Length: > 0 } ? state : null,
            Holder = holder,
            Depth = depth,
            Look = new ElementLook { Disabled = control.IsEffectivelyEnabled ? null : true },
        });
        return parts.Count - 1;
    }

    /// <summary>What a control is called where its own words don't say it: its name for a screen reader, else its tip.</summary>
    private static string? Named(Control control) =>
        AutomationProperties.GetName(control) is { Length: > 0 } name ? name : ToolTip.GetTip(control) is string { Length: > 0 } tip ? tip : null;

    private static string Kind(Control drawing) => drawing switch
    {
        CodeEditor => "Editor",
        CellGrid => "Table",
        ITellsNodes => "Graph",
        _ => drawing.GetType().Name,
    };

    private static string? Counted(ItemsControl list)
    {
        int shown = list.GetRealizedContainers().Count(c => c.IsVisible);
        return shown < list.ItemCount ? $"{Numbers.Said(list.ItemCount)} rows, {Numbers.Said(shown)} of them here" : null;
    }

    /// <summary>What a view that draws its text itself shows now, a line or a node each, with where, secrets masked.</summary>
    private static IEnumerable<(string Line, Rect Box)> Lines(Control drawing, Func<string, string> masking) => drawing switch
    {
        CellGrid grid => grid.Told(ContainerSecrets.Secret, ContainerSecrets.Masked).Select(row => (masking(row.Line), row.Box)),
        ITellsNodes graph => graph.Told.Select(node => (masking(node.Name.English), node.Box)),
        IDrawsText text => text.AccessibleText.LinesInView().Select(line => (masking(line.Text), text.AccessibleText.BoundsOf(line.Range).FirstOrDefault())),
        _ => [],
    };

    /// <summary>All the words drawn in a control, its template's too, in their order.</summary>
    private static string? WordsIn(Control control, Control view) =>
        Looks.Of(control, view, _ => false).Words is { } words ? OneLine(string.Join(' ', words.Select(w => w.Text))) : null;

    /// <summary>A text as one line, null where it says nothing.</summary>
    private static string? OneLine(string? text) => string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Where the view shows a secret: each text drawn whose words are masked, told or not, and what its views draw
    /// themselves of one.</summary>
    private static IEnumerable<LookBox> Secrets(Control view, Func<string, string> masking, Func<CodeEditor, bool> readable) =>
    [
        .. (Looks.Of(view, view, _ => false).Words ?? []).Where(w => !string.Equals(masking(w.Text), w.Text, StringComparison.Ordinal)).Select(w => w.Box),
        .. AppSecrets.DrawnIn(view, masking, readable).Select(b => new LookBox(b.X, b.Y, b.Width, b.Height)),
    ];

    private static LookBox? BoxOf(Control control, Rect part, Control view) =>
        control.TransformToVisual(view) is { } placed && part.TransformToAABB(placed) is var at ? new LookBox(at.X, at.Y, at.Width, at.Height) : null;

    private static readonly Lazy<MethodInfo> Render = new(FindRender);

    [VerbatimWords(ShownViews.AgentsWords)]
    private static MethodInfo FindRender() => typeof(Visual).Assembly.GetType("Avalonia.Rendering.ImmediateRenderer")
        ?.GetMethod("Render", BindingFlags.Public | BindingFlags.Static, [typeof(DrawingContext), typeof(Visual)])
        ?? throw new MissingMethodException("Avalonia's ImmediateRenderer no longer has Render(DrawingContext, Visual)");

    /// <summary>What a view stands on where it draws no ground of its own: the nearest whole one around it, its window's at the
    /// last.</summary>
    private static IBrush? Ground(Visual view) => view.GetSelfAndVisualAncestors()
        .Select(around => around switch { TemplatedControl control => control.Background, Border border => border.Background, Panel panel => panel.Background, _ => null })
        .FirstOrDefault(brush => brush is ISolidColorBrush { Color.A: byte.MaxValue, Opacity: 1 });

    /// <summary>A view's pixels as it stands, over its ground: drawn once more beside the screen, so nothing on it
    /// moves, in a bitmap of 96 DPI scaled by a transform, as one of more scales what is drawn after a clip twice.</summary>
    private static ShownPixels Drawn(Control view, double wanted)
    {
        (double width, double height) = (Math.Max(1, view.Bounds.Width), Math.Max(1, view.Bounds.Height));
        double scale = ShownPixels.Fitting(width, height, wanted);
        using RenderTargetBitmap drawn = new(new PixelSize((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale)));
        using (DrawingContext context = drawn.CreateDrawingContext())
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            if (Ground(view) is { } ground)
            {
                context.FillRectangle(ground, new Rect(0, 0, width, height));
            }
            // It draws a visual where it stands in its parent.
            using (context.PushTransform(view is TopLevel ? Matrix.Identity : Matrix.CreateTranslation(-view.Bounds.X, -view.Bounds.Y)))
            {
                Render.Value.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [context, view], System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        return ShownPixels.Of(drawn, scale);
    }
}
