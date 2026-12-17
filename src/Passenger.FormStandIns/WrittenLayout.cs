using Passenger.Core;
using Passenger.Workspace.WinForms;
using Passenger.Workspace.WinForms.Layout;

namespace Passenger.FormStandIns;

/// <summary>A form's components placed as its app lays them out at 100% (96 DPI): each control where its code's run leaves it
/// (<see cref="FormRun"/>), scaled as the form loads where the code was written at another font or screen, an edit written back
/// in the code's units (<see cref="FormUnits"/>), so opening a form anywhere changes no line of it; a form's client area under
/// a title bar as Windows draws one, the items of a list under their owner with no box, the rest in the component tray at the
/// place its .resx keeps.</summary>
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

    /// <summary>Each control's place in its holder's client area and its size, by its field, the form's (the empty one) its window's.</summary>
    public Dictionary<string, DesignBounds> Laid { get; }

    /// <summary>The height of the form's title bar over its client area; none for a root of no title bar.</summary>
    public int Bar { get; }

    public (int Width, int Height) Client { get; }

    /// <summary>How much the form was scaled as it loaded (<see cref="FormScale"/>).</summary>
    public FormScale Scale { get; private init; } = FormScale.None;

    public static WrittenLayout Of(StandInForm form)
    {
        int bar = 0;
        bool framed = RootIs(form, Form);
        string border = form.ValueOf(string.Empty, "FormBorderStyle") is { Kind: DesignerValueKinds.Name, Name: { } style } ? style[(style.LastIndexOf('.') + 1)..] : "Sizable";
        if (framed && border != "None")
        {
            bar = form.Facts.Facts.Metrics.GetValueOrDefault("Caption");
        }
        // The form's window round its client area, which its scale keeps, and whether Windows holds it no smaller than its least.
        IReadOnlyDictionary<string, int> metrics = form.Facts.Facts.Metrics;
        (int Width, int Height) frame = framed ? (metrics.GetValueOrDefault($"Border.{border}.Width"), metrics.GetValueOrDefault($"Border.{border}.Height")) : (0, 0);
        FormRun run = FormRun.Of(form, frame, framed && border is not ("None" or "FixedToolWindow" or "SizableToolWindow"));
        (int Width, int Height) client = (run.Root.Bounds.Width, run.Root.Bounds.Height);
        List<DesignedBox> boxes =
        [
            new DesignedBox(string.Empty, Short(form.RootType), null, 0, 0, client.Width, bar + client.Height, true)
            {
                DefaultEvent = form.Root.DefaultEvent,
                ClientX = 0,
                ClientY = bar,
                ClientWidth = client.Width,
                ClientHeight = client.Height,
                Scaling = Scaling(form, run.Root),
            },
        ];
        Dictionary<string, DesignBounds> laid = new(StringComparer.Ordinal) { [string.Empty] = new DesignBounds(0, 0, client.Width + frame.Width, client.Height + frame.Height) };
        Dictionary<string, (double X, double Y)> origins = new(StringComparer.Ordinal) { [string.Empty] = (0, bar) };
        HashSet<string> placed = [];
        Place(form, string.Empty, origins, run, boxes, laid, placed);
        foreach (string rest in form.Components.Where(c => !placed.Contains(c)))
        {
            KindFacts kind = form.KindOf(rest);
            (int Place, int Places)? item = form.PlaceOf(rest);
            DesignBounds? tray = form.HolderOf(rest) is null && form.Metadata.GetValueOrDefault($"{rest}.TrayLocation") is { } kept && FormModel.PairOf(ControlSizes.Pair(kept)) is var (x, y)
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
        return new WrittenLayout(boxes, laid, bar, client) { Scale = run.Root.Scale };
    }

    private const string Form = "System.Windows.Forms.Form";

    /// <summary>Whether a design's root is of a type or one built on it.</summary>
    internal static bool RootIs(StandInForm form, string type) => form.Facts.Is(form.RootType, type) || form.Root.Bases.Contains(type, StringComparer.Ordinal);

    /// <summary>The controls a holder holds, each placed in its client area as laid out, and theirs.</summary>
    private static void Place(StandInForm form, string holder, Dictionary<string, (double X, double Y)> origins, FormRun run,
        List<DesignedBox> boxes, Dictionary<string, DesignBounds> laid, HashSet<string> placed)
    {
        foreach (string control in form.Components.Where(c => form.HolderOf(c) == holder && form.KindOf(c).Control && form.PlaceOf(c) is null).ToList())
        {
            KindFacts kind = form.KindOf(control);
            (int atX, int atY, int width, int height) = run.Of(control).Bounds;
            (int clientWidth, int clientHeight) = ControlSizes.ClientOf(form, control, (width, height));
            (int edgeX, int edgeY) = ((width - clientWidth) / 2, (height - clientHeight) / 2);
            (double x, double y) = origins[holder];
            laid[control] = new DesignBounds(atX, atY, width, height);
            origins[control] = (x + atX + edgeX, y + atY + edgeY);
            placed.Add(control);
            boxes.Add(new DesignedBox(control, Short(form.TypeOf(control)), holder, x + atX, y + atY, width, height, kind.Holds)
            {
                DefaultEvent = kind.DefaultEvent,
                Control = true,
                ClientX = x + atX + edgeX,
                ClientY = y + atY + edgeY,
                ClientWidth = clientWidth,
                ClientHeight = clientHeight,
                Laid = laid[control],
                Scaling = Scaling(form, run.Of(control)),
            });
            Place(form, control, origins, run, boxes, laid, placed);
        }
    }

    /// <summary>What Windows Forms' scaling changes of a control besides its bounds, as it stands scaled, its code or its kind
    /// giving the rest; and for the form what it scales by now.</summary>
    private static DesignScaling Scaling(StandInForm form, LayoutControl control)
    {
        KindFacts kind = form.KindOf(control.Name);
        int[] Sides(string property) => control.Scale.Sides(ControlSizes.Numbers(form, control.Name, kind, property) is { Length: 4 } four ? four : [0, 0, 0, 0]);
        (int Width, int Height) border = ControlSizes.Adornment(form, control.Name);
        (bool fixedWidth, bool fixedHeight) = ControlSizes.FixedSides(form, control.Name);
        ((int Width, int Height) least, (int Width, int Height) most) = ControlSizes.Bounds(form, control.Name, control.Scale);
        return new DesignScaling(Sides("Margin"), Sides("Padding"), [least.Width, least.Height], [most.Width, most.Height])
        {
            Dimensions = control is LayoutContainer container ? [container.Dimensions.Width, container.Dimensions.Height] : null,
            Border = [border.Width, border.Height],
            FixedWidth = fixedWidth,
            FixedHeight = fixedHeight,
        };
    }

    private static string Short(string full) => full[(full.LastIndexOf('.') + 1)..];
}
