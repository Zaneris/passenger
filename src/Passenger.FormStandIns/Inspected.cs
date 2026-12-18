using System.Globalization;
using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.FormStandIns;

/// <summary>A component's properties and events as Windows Forms' property grid lists them, from its kind's as carried (one
/// just made, in the invariant culture) and the form's code: a value the code gives written as its type converter writes it
/// in the person's culture, one the code leaves taken from its holder where Windows Forms does, its bounds as laid out, what
/// a provider on the form gives it, and each event's handler.</summary>
public static class Inspected
{
    /// <summary>The properties a design's own extender gives each component but the root, kept as the code's fields are.</summary>
    private const string Modifiers = "Modifiers";

    private const string GenerateMember = "GenerateMember";

    public static List<DesignProperty> Properties(StandInForm form, string component, IReadOnlyDictionary<string, DesignBounds> laid, CultureInfo culture)
    {
        KindFacts kind = form.KindOf(component);
        List<DesignProperty> listed = [.. kind.Properties.Select(p => Shown(form, component, p, laid, culture))];
        if (component.Length == 0 || kind.Control)
        {
            foreach (string provider in form.Components.Where(c => form.KindOf(c).Gives.Count > 0))
            {
                KindFacts giver = form.KindOf(provider);
                if (component.Length > 0 || giver.GivesRoot)
                {
                    listed.AddRange(giver.Gives.Select(p => Given(form, component, provider, giver, p, culture)));
                }
            }
        }
        // The form's ClientSize is listed though Windows Forms hides it: the code writes that size, and the Properties window types it.
        // Size's Default (often 300, 300) is not ClientSize's — keeping it would make Set Unset the line when that value is typed.
        if (component.Length == 0 && listed.TrueForAll(p => p.Name != "ClientSize") && kind.Properties.FirstOrDefault(p => p.Name == "Size") is { } size)
        {
            string text = form.ValueOf(component, "ClientSize") is { } value && Values.Text(form, size, value) is { } written ? written
                : laid.TryGetValue(component, out DesignBounds? bounds) ? Invariant($"{bounds.Width}, {bounds.Height}") : size.Text;
            listed.Add(size with
            {
                Name = "ClientSize",
                Text = CultureText.Of(size.Type, text, culture),
                Set = Written(form, component, "ClientSize"),
                Default = null,
                Parts = size.Parts is { } parts
                    ? [.. parts.Select(p => p with
                    {
                        Name = "ClientSize." + p.Name[(p.Name.LastIndexOf('.') + 1)..],
                        Default = null,
                    })]
                    : null,
                TypeWritten = size.TypeWritten is { } spelled ? form.Names.Written(spelled) : null,
            });
        }
        return [.. listed.OrderBy(p => p.Name, StringComparer.Ordinal)];
    }

    public static List<DesignEvent> Events(StandInForm form, string component)
    {
        List<DesignEvent> events = [];
        foreach (EventFacts raised in form.KindOf(component).Events)
        {
            events.Add(new DesignEvent(raised.Name, raised.Category)
            {
                Handler = HandlerOf(form, component, raised.Name),
                Description = raised.Description,
                Delegate = raised.Delegate is { } given ? form.Names.Written(given) : null,
                Returns = raised.Returns is { } returned ? returned == "void" ? returned : form.Names.Declared(returned) : null,
                Parameters = raised.Returns is null ? null
                    : string.Join(", ", raised.Parameters.Select(p => $"{form.Names.Declared(p.Type)}{(form.Request.Nullable && p.Nullable ? "?" : string.Empty)} {p.Name}")),
            });
        }
        return events;
    }

    /// <summary>The method the code hooks to a component's event; none where it hooks none.</summary>
    private static string? HandlerOf(StandInForm form, string component, string raised)
    {
        for (int i = 0; i < form.Model.Statements.Count; i++)
        {
            if (form.Model.Statements[i] is { Act: DesignerAct.Hook } hook && form.Model.Owner(i) == component && form.Model.MemberOf(i) == raised)
            {
                return hook.Value switch
                {
                    { Kind: DesignerValueKinds.Name, Name: { } name } => Last(name),
                    { Kind: DesignerValueKinds.New, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } made }] } => Last(made),
                    _ => null,
                };
            }
        }
        return null;
    }

    /// <summary>The values a property or a part offers: a culture's this machine's, any other's as carried.</summary>
    private static IReadOnlyList<string>? Choices(DesignProperty carried) => carried.Type == "CultureInfo" ? MachineCultures.Listed(carried.DesignOnly) : carried.Choices;

    private static string Last(string dotted) => dotted[(dotted.LastIndexOf('.') + 1)..];

    /// <summary>A property as listed for this component: its value, whether the code sets it, its choices of the form's
    /// components where it names one, its colour, its parts and its type as the file names it.</summary>
    private static DesignProperty Shown(StandInForm form, string component, DesignProperty carried, IReadOnlyDictionary<string, DesignBounds> laid, CultureInfo culture)
    {
        string text = Invariant(form, component, carried, laid) ?? CapturedTimes.Read(carried.Text, DateTime.Now);
        return carried with
        {
            Text = CultureText.Of(carried.Type, text, culture),
            Set = Written(form, component, carried.Name),
            Choices = References(form, carried) ?? Choices(carried),
            Argb = carried.Type == "Color" ? Colours.Argb(form.Facts, text) : carried.Argb,
            Parts = carried.Parts is { } parts ? [.. parts.Select(p => Part(form, component, carried.Name, carried, p, text, culture))] : null,
            TypeWritten = carried.TypeWritten is { } written ? form.Names.Written(written) : null,
            Default = carried.Default is { } given ? CultureText.Of(carried.Type, given, culture) : null,
        };
    }

    /// <summary>A part of a value (a point's X, a font's Bold, a button's FlatAppearance.BorderSize, and theirs): read from the
    /// whole where its type makes it of its parts, else as the code sets it at its own path; set where the property it is a
    /// part of is written and the part is serialized, as one just made serializes it (as carried) or as the code changed it.</summary>
    private static DesignProperty Part(StandInForm form, string component, string top, DesignProperty whole, DesignProperty carried, string wholeText, CultureInfo culture)
    {
        string name = carried.Name[(carried.Name.LastIndexOf('.') + 1)..];
        string? text = whole.Content
            ? form.ValueOf(component, carried.Name) is { } set ? Values.Text(form, carried, set) : null
            : Values.PartOf(whole.Type, wholeText, name);
        string made = CapturedTimes.Read(carried.Text, DateTime.Now);
        string shown = text ?? made;
        bool serialized = carried.Set || shown != made || Written(form, component, carried.Name);
        return carried with
        {
            Text = CultureText.Of(carried.Type, shown, culture),
            Set = serialized && Written(form, component, top),
            Choices = Choices(carried),
            TypeWritten = carried.TypeWritten is { } written ? form.Names.Written(written) : null,
            Argb = carried.Type == "Color" ? Colours.Argb(form.Facts, shown) : carried.Argb,
            Parts = carried.Parts is { } parts ? [.. parts.Select(p => Part(form, component, top, carried, p, shown, culture))] : null,
        };
    }

    /// <summary>A property a provider on the form gives a component (a tool tip's ToolTip), named after that provider, its value
    /// what the code's call gives.</summary>
    private static DesignProperty Given(StandInForm form, string component, string provider, KindFacts giver, DesignProperty carried, CultureInfo culture)
    {
        DesignerValue? given = null;
        foreach (DesignerStatement call in form.Model.Statements.Where(s => s is { Act: DesignerAct.Call } && s.Target == provider && s.Member == $"Set{carried.Name}"))
        {
            if (call.Arguments is [var on, var value] && (on is { Kind: DesignerValueKinds.Name, Name: { } named } && Last(named) == (component.Length == 0 ? FormModel.This : component)))
            {
                given = value;
            }
        }
        string text = given is null ? carried.Text : Values.Text(form, carried, given) ?? carried.Text;
        string captured = giver.Field ?? provider;
        return carried with
        {
            Text = CultureText.Of(carried.Type, text, culture),
            // Kept for a component the code gives one, a text but none empty.
            Set = given is not null && (carried.Type != "String" || text.Length > 0),
            Provider = provider,
            Shown = carried.Shown?.Replace(captured, provider, StringComparison.Ordinal),
            TypeWritten = carried.TypeWritten is { } written ? form.Names.Written(written) : null,
        };
    }

    /// <summary>A property's value in the invariant culture as the form's code makes it; none to keep the kind's own.</summary>
    private static string? Invariant(StandInForm form, string component, DesignProperty carried, IReadOnlyDictionary<string, DesignBounds> laid)
    {
        if (carried is { Parenthesized: true, Name: "Name" })
        {
            return component.Length == 0 ? form.Request.Class[(form.Request.Class.LastIndexOfAny(['.', '+']) + 1)..] : component[(component.LastIndexOf('.') + 1)..];
        }
        if (component.Length > 0 && carried.DesignOnly && carried.Name == Modifiers)
        {
            return form.Model.Fields.FirstOrDefault(f => f.Name == component)?.Modifiers switch
            {
                "public" => "Public",
                "protected" => "Protected",
                "protected internal" => "Protected Internal",
                "internal" => "Internal",
                _ => "Private",
            };
        }
        if (component.Length > 0 && carried.DesignOnly && carried.Name == GenerateMember)
        {
            return form.Model.IsLocal(component) ? "False" : "True";
        }
        if (form.ValueOf(component, carried.Name) is { } value)
        {
            return Values.Text(form, carried, value);
        }
        // A strip item's tool tip is its text, its mnemonic's marks taken out, until it is given one.
        if (carried.Name == "ToolTipText" && form.KindOf(component).Properties.FirstOrDefault(p => p.Name == "Text")?.Text == carried.Text
            && form.ValueOf(component, "Text") is { Kind: DesignerValueKinds.Literal, Text: { } texted })
        {
            return string.Join(string.Empty, texted.Split('&'));
        }
        // A culture a component takes as it is made is the person's, which the capture's was not.
        if (carried is { Type: "CultureInfo", Text: "(Default)", DesignOnly: false })
        {
            return CultureInfo.CurrentCulture.Name.Length > 0 ? CultureInfo.CurrentCulture.Name : carried.Text;
        }
        if (form.KindOf(component).Follows.Contains(carried.Name))
        {
            return form.Followed(component, carried);
        }
        if (laid.TryGetValue(component, out DesignBounds? bounds))
        {
            return carried.Name switch
            {
                "Location" => Invariant($"{bounds.X}, {bounds.Y}"),
                "Size" => Invariant($"{bounds.Width}, {bounds.Height}"),
                _ => null,
            };
        }
        return null;
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether the code sets a component's member (its dotted path; a part of it set or called counting), or a
    /// localizable form's .resx keeps it: what shows a property set.</summary>
    private static bool Written(StandInForm form, string component, string member)
    {
        for (int i = 0; i < form.Model.Statements.Count; i++)
        {
            if (form.Model.Statements[i].Act is DesignerAct.Assign or DesignerAct.Call
                && (form.Model.Owner(i) == component && form.Model.MemberOf(i) is var written && (written == member || written.StartsWith(member + ".", StringComparison.Ordinal))
                    || form.Model.Owner(i) == $"{component}.{member}"))
            {
                return true;
            }
        }
        return form.Resources.ContainsKey($"{(component.Length == 0 ? FormLocalization.Root : component)}.{member}");
    }

    /// <summary>The form's components a property naming one may take ("(none)" first, the rest by name); none for a property
    /// of no such choices.</summary>
    private static IReadOnlyList<string>? References(StandInForm form, DesignProperty carried)
    {
        if (carried is not { Choices: ["(none)"], Exclusive: true, TypeWritten: { } type } || type == "System.Object")
        {
            return null;
        }
        return ["(none)", .. form.Components.Where(c => form.Facts.Is(form.TypeOf(c), type)).Order(StringComparer.Ordinal)];
    }
}
