using System.Globalization;
using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.FormStandIns;

/// <summary>A form or user control designed from its designer code where Windows Forms does not run, answering as Windows
/// Forms' own designer does (src/Passenger.WinFormsDesigner): the form drawn, each component's box, a trial's bounds, the
/// Toolbox's items, a component's properties and events, and how a kind or an item is made and what a localizable form keeps
/// of a kind, from Windows Forms' facts as carried. It draws no form by Windows Forms' own code, nor writes one.</summary>
public sealed class StandInDesigner(CarriedFacts facts)
{
    public FormDesignReply Draw(FormDesignRequest request)
    {
        StandInForm form = new(request, facts);
        WrittenLayout layout = WrittenLayout.Of(form);
        List<DesignNote> notes = [];
        if (!form.BaseFound && request.Base is { } written)
        {
            notes.Add(new DesignNote(DesignerSays.BaseUnreadOffWindows(written)));
        }
        // A kind none of Windows Forms' own stands as a plain control, said once a kind.
        foreach (string unread in form.Components.Where(c => !form.Knows(c)).Select(form.TypeOf).Where(t => t != StandInForm.Placeholder).Distinct(StringComparer.Ordinal))
        {
            notes.Add(new DesignNote(DesignerSays.TypeUnreadOffWindows(unread)));
        }
        string? inspected = request.Inspect is { } field && (field.Length == 0 || form.Components.Contains(field)) ? field : null;
        CultureInfo culture = CultureInfo.CurrentCulture;
        if (request.Spoken is { Length: > 0 } spoken)
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(spoken);
        }
        FormDesignReply reply = new()
        {
            Kind = PreviewKinds.Frame,
            Sequence = request.Sequence,
            Components = layout.Boxes,
            Scale = layout.Scale == FormScale.None ? null : [layout.Scale.Width, layout.Scale.Height],
            Notes = notes,
            Properties = inspected is null ? null : Inspected.Properties(form, inspected, layout.Laid, culture),
            Events = inspected is null ? null : Inspected.Events(form, inspected),
        };
        if (request.Trial)
        {
            return reply with
            {
                Making = request.Making is { } kind ? (facts.Kind(CarriedFacts.FullName(kind)) ?? Declared(request, CarriedFacts.FullName(kind)))?.Making
                    : request.MakingItem is { } item ? ItemMade(form, item) : null,
                Localized = request.Localizing is { } kinds ? Localized(form, kinds) : null,
                Misread = request.ReadingResources
                    ? [.. request.Cultures.Keys.Prepend(string.Empty).Where(c => FormEdits.Misread(c.Length == 0 ? request.Resources : request.Cultures[c]))] : null,
            };
        }
        return reply with
        {
            Png = BoxDrawing.Png(form, layout),
            Toolbox = request.Toolbox
                ? [.. facts.Toolbox, .. request.Types.Where(t => t.Offered).OrderBy(t => t.Assembly, StringComparer.Ordinal).ThenBy(t => t.Type, StringComparer.Ordinal)
                    .Select(t => DesignedKinds.Entry(facts, t))]
                : null,
        };
    }

    /// <summary>A type none of Windows Forms' own the request declares, by its full name, as the stand-ins take it.</summary>
    private KindFacts? Declared(FormDesignRequest request, string full) =>
        request.Types.FirstOrDefault(t => t.Type == full) is { } declared ? DesignedKinds.Of(facts, declared, root: false) : null;

    /// <summary>How an item of a type is made for a component's collection, as carried of the component's kind.</summary>
    private ToolboxMaking? ItemMade(StandInForm form, DesignItem item) =>
        form.Components.Contains(item.Owner) && facts.Kind(form.TypeOf(item.Owner)) is { } owner
            ? owner.Items.FirstOrDefault(i => i.Collection == item.Collection && CarriedFacts.FullName(i.Type) == CarriedFacts.FullName(item.Type))?.Making
            : null;

    /// <summary>A kind's localizable properties' types as the form's code names them.</summary>
    private static LocalizedKind Spelled(StandInForm form, LocalizedKind kind)
    {
        LocalizedProperty Respelled(LocalizedProperty p) =>
            p with { Property = p.Property with { TypeWritten = p.Property.TypeWritten is { } full ? form.Names.Written(full) : null } };
        return kind with { Properties = [.. kind.Properties.Select(Respelled)], Gives = [.. kind.Gives.Select(Respelled)] };
    }

    /// <summary>What a localizable form's .resx keeps of each kind asked (as the form's code names it) and of its root.</summary>
    private List<LocalizedKind> Localized(StandInForm form, IReadOnlyList<string> kinds)
    {
        List<LocalizedKind> localized = [];
        if (form.Root.Localized is { } root)
        {
            localized.Add(Spelled(form, root) with { Kind = string.Empty });
        }
        foreach (string kind in kinds.Where(k => k.Length > 0).Distinct(StringComparer.Ordinal))
        {
            if (form.Names.Full(kind) is { } full && facts.Kind(full)?.Localized is { } kept)
            {
                localized.Add(Spelled(form, kept) with { Kind = kind });
            }
        }
        return localized;
    }
}
