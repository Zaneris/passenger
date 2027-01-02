using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>What components chosen together on a form have in common, as one component's properties and events are listed: each
/// that all share once, with the value all hold, or, where they differ, none and that they do; a value of parts opened to its
/// parts, each merged so.</summary>
public static class SharedListing
{
    /// <summary>The components chosen beside the inspected one as listed, each with the choices the inspected one's say
    /// (<see cref="DesignTogether.Beside"/>).</summary>
    public static IReadOnlyList<Inspection> Beside(DesignTogether together, IReadOnlyList<DesignProperty> inspected) =>
        [.. together.Beside.Select(b => b with { Properties = [.. b.Properties.Select(p => together.Properties.Contains(p.Name) ? Filled(p, Like(p, inspected)) : p)] })];

    public static IReadOnlyList<DesignProperty> Properties(DesignTogether together, Inspection inspected) =>
        [.. inspected.Properties.Where(p => together.Properties.Contains(p.Name)).Select(p => Merged(p, [.. inspected.Beside.Select(b => Like(p, b.Properties)).OfType<DesignProperty>()]))];

    public static IReadOnlyList<DesignEvent> Events(DesignTogether together, Inspection inspected) =>
        [.. inspected.Events.Where(e => together.Events.Contains(e.Name)).Select(e => inspected.Beside.All(b => b.Events.FirstOrDefault(o => o.Name == e.Name)?.Handler == e.Handler) ? e : e with { Handler = null, Differs = true })];

    /// <summary>Another component's property of one's name, given by the same component where another gives it.</summary>
    private static DesignProperty? Like(DesignProperty property, IReadOnlyList<DesignProperty> among) => among.FirstOrDefault(p => p.Name == property.Name && p.Provider == property.Provider);

    private static DesignProperty Filled(DesignProperty property, DesignProperty? says) => property with
    {
        Choices = says?.Choices, Description = says?.Description, Parts = property.Parts is { } parts ? [.. parts.Select(p => Filled(p, says?.Parts is { } others ? Like(p, others) : null))] : null,
    };

    /// <summary>One property of several components, <paramref name="last"/>'s the inspected one's: set where any sets it, so it
    /// can be reset on those, and read-only where any is.</summary>
    private static DesignProperty Merged(DesignProperty last, IReadOnlyList<DesignProperty> others)
    {
        bool differs = others.Any(o => o.Text != last.Text || o.Argb != last.Argb);
        IReadOnlyList<DesignProperty> all = [.. others, last];
        return last with
        {
            Text = differs ? string.Empty : last.Text,
            Differs = differs,
            Held = differs && last.Flags is { } flags ? flags.Select(f => (Flag: f, Count: all.Count(p => FormValues.FlagsOf(p.Text).Contains(f)))).Where(f => f.Count > 0).ToDictionary(f => f.Flag, f => f.Count == all.Count) : null,
            Drawn = others.All(o => o.Drawn == last.Drawn) ? last.Drawn : null,
            Set = all.Any(p => p.Set),
            ReadOnly = all.Any(p => p.ReadOnly),
            Parts = last.Parts is { } parts && others.All(o => o.Parts is { } own && parts.All(p => Like(p, own) is not null))
                ? [.. parts.Select(p => Merged(p, [.. others.Select(o => Like(p, o.Parts!)!)]))] : null,
        };
    }
}
