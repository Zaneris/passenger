using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Text;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>What the component whose tag a place is in takes (<see cref="ComponentTags.TakenAtAsync"/>), as a list of its
/// attributes is completed.</summary>
public sealed class ComponentTakes : IExtensionWorkspaceMessageHandler<ComponentTakesAsked, ComponentTaken>
{
    public Task<ComponentTaken> ExecuteAsync(ComponentTakesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        ComponentTags.TakenAtAsync(context.Solution, message, cancellationToken);
}

/// <summary>The parameters a component's tags are given, held to those its class takes. A name the class has no parameter of
/// is refused as the page runs and by no build, but only by a class that sets its parameters as Blazor does: one that
/// takes any attribute, or handles its parameters itself, is said nothing of, nor is one the compiler can't bind.</summary>
internal static class ComponentTags
{
    private const string ComponentBase = "Microsoft.AspNetCore.Components.ComponentBase";
    private const string Parameter = "Microsoft.AspNetCore.Components.ParameterAttribute";
    private const string Cascading = "Microsoft.AspNetCore.Components.CascadingParameterAttributeBase";

    /// <summary>The attributes of a Razor file's component tags that their classes have no parameter of, each where it is
    /// written; none of a name the file does not write as often as the C# made of it has it.</summary>
    public static async Task<IReadOnlyList<BlazorStranger>> StrangersAsync(AdditionalDocument razor, CancellationToken cancel)
    {
        Dictionary<(string Tag, string Name), (int Count, IReadOnlyList<string> Parameters)> strangers = [];
        foreach (ComponentTag tag in await TagsAsync(razor, cancel).ConfigureAwait(false))
        {
            if (tag.Component is not { } component || (await razor.Project.GetCompilationAsync(cancel).ConfigureAwait(false))?.GetTypeByMetadataName(component) is not { } type
                || ParametersOf(type) is not { } parameters)
            {
                continue;
            }
            foreach (string name in tag.Attributes.Where(a => !a.Known && a.Name != "ChildContent" && !parameters.Contains(a.Name, StringComparer.OrdinalIgnoreCase)).Select(static a => a.Name))
            {
                (string, string) key = (type.Name, name);
                strangers[key] = (strangers.GetValueOrDefault(key).Count + 1, parameters);
            }
        }
        if (strangers.Count == 0)
        {
            return [];
        }
        SourceText text = await razor.GetTextAsync(cancel).ConfigureAwait(false);
        IReadOnlyList<WrittenTag> written = RazorTags.In(text.ToString());
        List<BlazorStranger> found = [];
        foreach (((string tag, string name), (int count, IReadOnlyList<string> parameters)) in strangers)
        {
            List<WrittenAttribute> places = [.. written.Where(w => IsOf(w, tag)).SelectMany(w => w.Attributes).Where(a => a.Name == name || a.Name == "@" + name)];
            if (places.Count == count)
            {
                found.AddRange(places.Select(p => new BlazorStranger(PlaceAt(text, p.At.Start), PlaceAt(text, p.At.End), p.Whole.Length, tag, p.Name, parameters)));
            }
        }
        return found;
    }

    /// <summary>The parameters the component whose start tag holds a place takes and the tag does not give yet, as the text
    /// stands; none known of any other place, or where the class takes any attribute.</summary>
    public static async Task<ComponentTaken> TakenAtAsync(Solution solution, ComponentTakesAsked asked, CancellationToken cancel)
    {
        if (MarkupAt(solution, asked.Path) is not { } razor)
        {
            return ComponentTaken.Unknown;
        }
        SourceText text = await razor.GetTextAsync(cancel).ConfigureAwait(false);
        int at = Changes.OffsetIn(text, asked.At);
        if (RazorTags.At(text.ToString(), at) is not { } tag || tag.Attributes.Any(a => a.At.End < at && at <= a.Whole.End && a.Whole.End > a.At.End))
        {
            return ComponentTaken.Unknown;
        }
        foreach (string component in (await TagsAsync(razor, cancel).ConfigureAwait(false)).Select(static t => t.Component).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            if ((await razor.Project.GetCompilationAsync(cancel).ConfigureAwait(false))?.GetTypeByMetadataName(component) is { } type && IsOf(tag, type.Name))
            {
                return ParametersOf(type) is { } parameters ? new ComponentTaken(true, parameters, [.. tag.Attributes.Where(a => at < a.At.Start || a.At.End < at).Select(static a => a.Name)])
                    : ComponentTaken.Unknown;
            }
        }
        return ComponentTaken.Unknown;
    }

    /// <summary>The tags of a Razor file as the C# made of it has them.</summary>
    public static async Task<IReadOnlyList<ComponentTag>> TagsAsync(AdditionalDocument razor, CancellationToken cancel)
    {
        List<ComponentTag> tags = [];
        IReadOnlyDictionary<string, string> files = SymbolNames.RazorFilesOf(razor.Project);
        foreach (SourceGeneratedDocument made in await razor.Project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false))
        {
            if (SymbolNames.RazorFileOf(made, files) == razor.FilePath && await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is { } root && ComponentReading.Of(root) is { } code)
            {
                tags.AddRange(code.Tags);
            }
        }
        return tags;
    }

    /// <summary>Whether a tag is a class's, by its name or its name with its namespace.</summary>
    public static bool IsOf(WrittenTag tag, string type) => tag.Name == type || tag.Name.EndsWith("." + type, StringComparison.Ordinal);

    /// <summary>The names of the parameters a component's class and those it derives from take; null where any other name may be
    /// taken too: where one gathers what matches none, or a class of the person's own or a library's sets them its own way.</summary>
    private static IReadOnlyList<string>? ParametersOf(INamedTypeSymbol type)
    {
        List<string> names = [];
        for (INamedTypeSymbol? at = type; at is not null; at = at.BaseType)
        {
            if (at.ToDisplayString() == ComponentBase)
            {
                return names;
            }
            if (at.TypeKind == TypeKind.Error || at.GetMembers("SetParametersAsync").Length > 0
                || at.GetMembers().Any(static m => m.Name.EndsWith(".SetParametersAsync", StringComparison.Ordinal)))
            {
                return null;
            }
            foreach (IPropertySymbol property in at.GetMembers().OfType<IPropertySymbol>())
            {
                foreach (AttributeData given in property.GetAttributes())
                {
                    if (given.AttributeClass?.ToDisplayString() == Parameter)
                    {
                        if (given.NamedArguments.Any(static a => a is { Key: "CaptureUnmatchedValues", Value.Value: true }))
                        {
                            return null;
                        }
                        names.Add(property.Name);
                    }
                    else if (given.AttributeClass?.BaseType?.ToDisplayString() == Cascading)
                    {
                        names.Add(property.Name);
                    }
                }
            }
        }
        return null;
    }
}
