using Passenger.Core;

namespace Passenger.FormStandIns;

/// <summary>A type none of Windows Forms' own as the stand-ins take it (<see cref="DesignedType"/>, its project's own or a
/// package's): the facts of its nearest base whose facts are carried, with what it declares itself laid over them, its own
/// properties and events among its base's in the property grid's order (by name), those it hides from the grid left out;
/// none where no base of it is carried.</summary>
internal static class DesignedKinds
{
    /// <summary>Its facts as a component (<paramref name="root"/> false) or as the class a form is designed of.</summary>
    public static KindFacts? Of(CarriedFacts facts, DesignedType designed, bool root)
    {
        if (designed.Bases.Select(b => root ? facts.Root(b) : facts.Kind(b)).FirstOrDefault(k => k is not null) is not { } based)
        {
            return null;
        }
        List<DesignedMember> shown = [.. designed.Members.Where(m => Argument(m.Attributes, "Browsable") != "False")];
        return based with
        {
            Type = $"{designed.Type}, {designed.Assembly}",
            Bases = designed.Bases,
            Making = based.Making is { } made ? Retyped(made, CarriedFacts.FullName(based.Type), designed.Type) : null,
            Items = [],
            Properties = [.. based.Properties.Where(p => shown.All(m => m.Event || m.Name != p.Name)).Concat(shown.Where(m => !m.Event).Select(Property))
                .OrderBy(p => p.Name, StringComparer.Ordinal)],
            Events = [.. based.Events.Where(e => shown.All(m => !m.Event || m.Name != e.Name)).Concat(shown.Where(m => m.Event).Select(Event))
                .OrderBy(e => e.Name, StringComparer.Ordinal)],
            DefaultEvent = Argument(designed.Attributes, "DefaultEvent") ?? based.DefaultEvent,
        };
    }

    /// <summary>A base's making as Windows Forms' designer makes a type built on it: the same code with the type in the base's
    /// place, its component renamed by its type where it is added (<see cref="Passenger.Workspace.WinForms.FormKinds.NameFor"/>).</summary>
    private static ToolboxMaking Retyped(ToolboxMaking made, string from, string to) => made with
    {
        Lines = [.. made.Lines.Select(l => Retyped(l, from, to))],
        Fields = [.. made.Fields.Select(f => Retyped(f, from, to))],
    };

    /// <summary>A line with a type's full name in another's place wherever it is written whole, never as a longer name's start.</summary>
    private static string Retyped(string line, string from, string to)
    {
        System.Text.StringBuilder written = new(line.Length);
        int at = 0;
        for (int found = line.IndexOf(from, StringComparison.Ordinal); found >= 0; found = line.IndexOf(from, found + from.Length, StringComparison.Ordinal))
        {
            int end = found + from.Length;
            if (end < line.Length && CSharpNames.Continues(line[end]))
            {
                continue;
            }
            written.Append(line, at, found - at).Append(to);
            at = end;
        }
        return written.Append(line, at, line.Length - at).ToString();
    }

    /// <summary>A Toolbox item of a type the project or a package offers, listed under its assembly's name, its picture its
    /// nearest carried base's.</summary>
    public static ToolboxEntry Entry(CarriedFacts facts, DesignedType designed) =>
        new(designed.Type[(designed.Type.LastIndexOf('.') + 1)..], $"{designed.Type}, {designed.Assembly}", DesignerSays.AssemblyComponents(designed.Assembly))
        {
            Png = designed.Bases.Select(b => facts.Toolbox.FirstOrDefault(t => CarriedFacts.FullName(t.Type) == b)?.Png ?? facts.Kind(b)?.Png).FirstOrDefault(p => p is not null),
            Description = Argument(designed.Attributes, "Description"),
        };

    /// <summary>An own property as the grid lists a fresh one: its category and description as it declares them, its value
    /// its default, as its code sets none of it.</summary>
    private static DesignProperty Property(DesignedMember member) =>
        new(member.Name, Argument(member.Attributes, "Category") ?? Misc, member.Type[(member.Type.LastIndexOf('.') + 1)..], member.Default)
        {
            ReadOnly = !member.CanWrite || Argument(member.Attributes, "ReadOnly") == "True",
            Description = Argument(member.Attributes, "Description"),
            TypeWritten = member.Type,
            Default = member.Attributes.FirstOrDefault(a => a.Name == "DefaultValue")?.Arguments.LastOrDefault(),
            Enum = member.Choices is not null,
            Choices = member.Choices,
        };

    private static EventFacts Event(DesignedMember member) =>
        new(member.Name, Argument(member.Attributes, "Category") ?? Misc)
        {
            Description = Argument(member.Attributes, "Description"),
            Delegate = member.Type,
            Returns = member.Returns,
            Parameters = member.Parameters,
        };

    /// <summary>The category the grid lists a member under that declares none.</summary>
    private const string Misc = "Misc";

    /// <summary>An attribute's first argument, by its short name; null where it is not declared or says nothing.</summary>
    private static string? Argument(IReadOnlyList<DesignedAttribute> attributes, string name) =>
        attributes.FirstOrDefault(a => a.Name == name)?.Arguments.FirstOrDefault();
}
