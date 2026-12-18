using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.FormStandIns;

/// <summary>A form's components as its designer code makes them, each with the kind carried for its type (a part a container
/// makes of its own, a split container's Panel1, by the part's kind), the component holding it, and its place in the list it
/// is an item of; a type of no kind carried stands as a control.</summary>
public sealed class StandInForm
{
    /// <summary>What a type of no kind carried stands as.</summary>
    public const string Placeholder = "System.Windows.Forms.Control";

    private const string Form = "System.Windows.Forms.Form";

    private readonly Dictionary<string, KindFacts> kinds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> holders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int Place, int Places)> places = new(StringComparer.Ordinal);
    private readonly HashSet<string> known = new(StringComparer.Ordinal);

    public StandInForm(FormDesignRequest request, CarriedFacts facts)
    {
        Request = request;
        Facts = facts;
        Names = new KindNames(facts, request);
        Model = new FormModel(request.Statements, request.Fields, request.Qualified);
        Resources = FormLocalization.Values(request.Resources);
        Metadata = FormLocalization.Metadata(request.Resources);
        string based = request.Base is { } written ? Names.Full(written) ?? Form : Form;
        BaseFound = request.Base is null || Names.Full(request.Base) is not null;
        Root = facts.Root(based) ?? facts.Root(Form)!;
        RootType = based;
        // A base of the project's own or a package's stands as the nearest base Windows Forms' facts are carried of, with its own.
        if (!BaseFound && Declared(request.Base!) is { } declaredBase && DesignedKinds.Of(facts, declaredBase, root: true) is { } root)
        {
            (Root, RootType, BaseFound) = (root, declaredBase.Type, true);
        }
        Dictionary<string, string> parts = [];
        foreach (KindFacts kind in facts.Facts.Kinds)
        {
            if (kind.Field is { } field && field.IndexOf('.') is var dot and > 0)
            {
                parts.TryAdd(field[(dot + 1)..], CarriedFacts.FullName(kind.Type));
            }
        }
        foreach (string component in Model.Components.Where(c => c.Length > 0 && c != FormModel.This && c != FormModel.Container))
        {
            int dot = component.IndexOf('.');
            string? full = dot > 0 ? parts.GetValueOrDefault(component[(dot + 1)..]) : Names.Full(Model.TypeOf(component));
            DesignedType? declared = full is null && Model.TypeOf(component) is { } named ? Declared(named) : null;
            KindFacts? carried = full is null ? declared is null ? null : DesignedKinds.Of(facts, declared, root: false) : facts.Kind(full);
            if (carried is null && Model.IsLocal(component))
            {
                // A list's item, a tree's node, a grid's cell style: what the code makes a component with, none itself.
                continue;
            }
            types[component] = full ?? Model.TypeOf(component) ?? Placeholder;
            kinds[component] = carried ?? facts.Kind(Placeholder)!;
            if (carried is not null)
            {
                types[component] = declared?.Type ?? types[component];
                known.Add(component);
            }
        }
        foreach (string holder in Model.Components.Append(string.Empty).Distinct())
        {
            foreach (string held in Model.ControlsOf(holder))
            {
                holders.TryAdd(held, holder == FormModel.This ? string.Empty : holder);
            }
        }
        foreach (string component in kinds.Keys)
        {
            if (!holders.ContainsKey(component) && Model.ParentOf(component) is { } parent)
            {
                holders[component] = parent;
            }
        }
        ItemsOf();
    }

    public FormDesignRequest Request { get; }

    public CarriedFacts Facts { get; }

    public KindNames Names { get; }

    public FormModel Model { get; }

    /// <summary>The values the form's .resx keeps, by their names (<c>button1.Text</c>, <c>$this.Text</c>).</summary>
    public IReadOnlyDictionary<string, ResxValue> Resources { get; }

    /// <summary>What only the designer reads of the form's .resx, by name (<c>timer1.TrayLocation</c>).</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; }

    /// <summary>The root's kind, and its type's full name.</summary>
    public KindFacts Root { get; }

    public string RootType { get; }

    /// <summary>Whether the root's base type is a kind carried, else it is drawn as a form.</summary>
    public bool BaseFound { get; }

    /// <summary>The components, by their fields, in the order the code makes them.</summary>
    public IEnumerable<string> Components => kinds.Keys;

    public KindFacts KindOf(string component) => component.Length == 0 ? Root : kinds[component];

    /// <summary>A type none of Windows Forms' own the request declares (<see cref="FormDesignRequest.Types"/>), by a name the
    /// form's code writes it by; null for none.</summary>
    private DesignedType? Declared(string written) => Request.Types.FirstOrDefault(t => t.Written.Contains(written, StringComparer.Ordinal));

    /// <summary>Whether a component's kind is known, Windows Forms' own or declared (<see cref="DesignedKinds"/>), rather than
    /// standing as a plain control.</summary>
    public bool Knows(string component) => component.Length == 0 || known.Contains(component);

    /// <summary>A component's type's full name (as written, for one of no kind carried).</summary>
    public string TypeOf(string component) => component.Length == 0 ? RootType : types[component];

    /// <summary>The controls a component holds (the root's by an empty name), in its Controls' order, the front first, then
    /// the parts it holds of its own.</summary>
    public IReadOnlyList<string> HeldBy(string holder) =>
        [.. (holder.Length == 0 ? Model.ControlsOf(string.Empty).Concat(Model.ControlsOf(FormModel.This)) : Model.ControlsOf(holder)).Concat(Components).Distinct(StringComparer.Ordinal)
            .Where(c => HolderOf(c) == holder && KindOf(c).Control && PlaceOf(c) is null)];

    /// <summary>The component holding it (the root's empty); none for the root and for one in the tray.</summary>
    public string? HolderOf(string component) => holders.GetValueOrDefault(component);

    /// <summary>Its place in the list it is an item of and how many that list holds; none for one of no list.</summary>
    public (int Place, int Places)? PlaceOf(string component) => places.TryGetValue(component, out (int, int) place) ? place : null;

    /// <summary>A property a component takes from its holder until its code sets it (one its kind follows: a font, a colour),
    /// as the nearest holder's code sets it, else as the form's kind gives it; none for a component in no holder.</summary>
    public string? Followed(string component, DesignProperty carried)
    {
        for (string? holder = HolderOf(component); holder is not null; holder = holder.Length == 0 ? null : HolderOf(holder))
        {
            if (ValueOf(holder, carried.Name) is { } held)
            {
                return Values.Text(this, carried, held);
            }
            if (holder.Length == 0)
            {
                return Root.Properties.FirstOrDefault(p => p.Name == carried.Name)?.Text;
            }
        }
        return null;
    }

    /// <summary>A property's value as its code sets it, else as its holder gives it where it follows its holder's, else its
    /// kind's, as invariant text; none for a property its kind lists not.</summary>
    public string? TextOf(string component, string property)
    {
        if (KindOf(component).Properties.FirstOrDefault(p => p.Name == property) is not { } carried)
        {
            return null;
        }
        return ValueOf(component, property) is { } set ? Values.Text(this, carried, set)
            : KindOf(component).Follows.Contains(property) ? Followed(component, carried) ?? carried.Text : Unset(carried);
    }

    /// <summary>A property's value where the code sets none: as carried, where a new one leaves it alone; else, as the Toolbox
    /// item sets it on a new one, its type's own default (its <c>[DefaultValue]</c>, else an empty text, False or 0).</summary>
    private static string Unset(DesignProperty carried) => !carried.Set ? carried.Text : carried.Default ?? carried.Type switch
    {
        "String" => string.Empty,
        "Boolean" => "False",
        "Int32" or "Byte" or "SByte" or "Int16" or "UInt16" or "Int64" or "UInt32" or "Single" or "Double" or "Decimal" => "0",
        _ => carried.Text,
    };

    /// <summary>The value the code gives a component's property (the root's empty); none where it gives none.</summary>
    public DesignerValue? ValueOf(string component, string property) => Model.ValueOf(component.Length == 0 ? string.Empty : component, property);

    /// <summary>The items each component's collections add (a strip's, a menu item's, a list's columns), each under it.</summary>
    private void ItemsOf()
    {
        foreach (DesignerStatement statement in Model.Statements.Where(s => s is { Act: DesignerAct.Call, Member: { } called }
            && called.Split('.') is [.., var collection, "Add" or "AddRange"] && collection != "Controls"))
        {
            List<string> items = [.. (statement.Arguments ?? []) switch
            {
                [{ Kind: DesignerValueKinds.Array, Arguments: { } listed }] => listed.Where(v => v.Kind == DesignerValueKinds.Name).Select(v => v.Name!),
                [{ Kind: DesignerValueKinds.Name, Name: { } one }] => [one],
                _ => [],
            }];
            string owner = statement.Target;
            foreach (string item in items.Where(kinds.ContainsKey))
            {
                holders.TryAdd(item, owner);
                places[item] = (places.Count(p => holders.GetValueOrDefault(p.Key) == owner), 0);
            }
        }
        foreach ((string item, (int place, _)) in places.ToList())
        {
            places[item] = (place, places.Count(p => holders.GetValueOrDefault(p.Key) == holders.GetValueOrDefault(item)));
        }
    }
}
