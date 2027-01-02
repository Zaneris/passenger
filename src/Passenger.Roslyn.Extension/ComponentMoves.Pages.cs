using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>What a Razor page or MVC view (.cshtml) has from the _ViewImports.cshtml files over it beyond a component's: the
/// tag helpers, without which a tag goes to the browser as it is written, with no error. Those a page uses are read from the
/// C# made of it, and the lines over it run in order, the farthest file's first and its own last, as Razor runs them.</summary>
internal sealed partial class ComponentMoves
{
    private const string PageImportsName = "_ViewImports.cshtml";
    private const string PageStartName = "_ViewStart.cshtml";
    private const string AddHelper = "addTagHelper";
    private const string RemoveHelper = "removeTagHelper";
    private const string HelperPrefix = "tagHelperPrefix";
    private const string HelperSuffix = "TagHelper";

    private static bool IsPage(string path) => path.EndsWith(RazorFiles.Page, StringComparison.OrdinalIgnoreCase);

    private static bool IsPageStart(string path) => Path.GetFileName(path).Equals(PageStartName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether authorization reads what a file's class is given: a component's and a page's, never a view's or a
    /// layout's, which their controller or page answers for.</summary>
    private static bool IsGuarded(RazorFile file) => !IsPage(file.Path) || Written(file.Text).Any(static l => PageLine().IsMatch(l.ToString()));

    /// <summary>The lines of tag helpers a page needs of its own where it goes, in the order they ran: those that bring a helper
    /// it uses and lacks there, those that keep one off its tags, and the prefix its tags are written with.</summary>
    private async Task<IReadOnlyList<Imported>> HelpersAsync(RazorFile file, IReadOnlyList<Imported> own, IReadOnlyList<Imported> before, IReadOnlyList<Imported> after)
    {
        if (await file.Project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation)
        {
            return [];
        }
        IReadOnlyList<INamedTypeSymbol> used = await HelpersUsedAsync(file).ConfigureAwait(false);
        HashSet<Imported> given = [];
        foreach (INamedTypeSymbol helper in used)
        {
            bool absent = await IsAbsentAsync(file, helper, null).ConfigureAwait(false);
            if (!absent && InForce(helper, after.Concat(own)))
            {
                continue;
            }
            if (!absent && before.LastOrDefault(l => l.Kind == AddHelper && Names(l, helper)) is { } brought)
            {
                given.Add(brought);
            }
            else
            {
                Warn(file, Wordings.HelperLost(helper.Name));
            }
        }
        string text = file.Text.ToString();
        foreach (Imported off in before.Where(static l => l.Kind == RemoveHelper))
        {
            if (HelpersOf(compilation, off).Any(h => !InForce(h, before.Concat(own)) && InForce(h, after.Concat(given).Concat(own)) && IsTagged(text, h)))
            {
                given.Add(off);
            }
        }
        List<Imported> lines = [.. before.Where(given.Contains).DistinctBy(static l => l.Written)];
        string? prefix = before.Concat(own).LastOrDefault(static l => l.Kind == HelperPrefix)?.Given;
        string? there = after.Concat(own).LastOrDefault(static l => l.Kind == HelperPrefix)?.Given;
        if (used.Count > 0 && prefix != there && prefix is not null)
        {
            lines.Add(new Imported(HelperPrefix, prefix, file, -1));
        }
        else if (used.Count > 0 && prefix != there)
        {
            // No line of its own takes a folder's prefix off again: an empty one leaves the tags without their helpers.
            Warn(file, Wordings.HelpersPrefixed($"@{HelperPrefix} {there}"));
        }
        return lines;
    }

    /// <summary>The tag helpers a page's tags run, by the C# made of it.</summary>
    private async Task<IReadOnlyList<INamedTypeSymbol>> HelpersUsedAsync(RazorFile file)
    {
        List<INamedTypeSymbol> used = [];
        foreach (SourceGeneratedDocument made in file.Made)
        {
            SyntaxNode root = (await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            GenericNameSyntax[] calls = [.. root.DescendantNodes().OfType<GenericNameSyntax>().Where(static n => n.Identifier.ValueText == "CreateTagHelper")];
            if (calls.Length > 0 && await made.GetSemanticModelAsync(cancel).ConfigureAwait(false) is { } model)
            {
                used.AddRange(calls.SelectMany(static c => c.TypeArgumentList.Arguments).Select(t => model.GetTypeInfo(t, cancel).Type).OfType<INamedTypeSymbol>().Where(static t => t.TypeKind != TypeKind.Error));
            }
        }
        return [.. used.Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)];
    }

    /// <summary>Whether a tag helper is one a page runs once these lines have.</summary>
    private static bool InForce(INamedTypeSymbol helper, IEnumerable<Imported> lines) =>
        lines.LastOrDefault(l => l.Kind is AddHelper or RemoveHelper && Names(l, helper))?.Kind == AddHelper;

    /// <summary>Whether a line that adds or removes tag helpers ("*, Shop", "Shop.Tags.*, Shop") names one.</summary>
    private static bool Names(Imported line, INamedTypeSymbol helper)
    {
        (string pattern, string assembly) = NamedBy(line);
        return assembly == helper.ContainingAssembly.Name && (pattern.EndsWith('*') ? FullName(helper).StartsWith(pattern[..^1], StringComparison.Ordinal) : FullName(helper) == pattern);
    }

    private static (string Pattern, string Assembly) NamedBy(Imported line)
    {
        string named = line.Given.Trim('"');
        int comma = named.IndexOf(',', StringComparison.Ordinal);
        return comma < 0 ? (named, string.Empty) : (named[..comma].Trim(), named[(comma + 1)..].Trim());
    }

    /// <summary>The tag helpers a line names, of the project's own assembly or one it refers to.</summary>
    private static IEnumerable<INamedTypeSymbol> HelpersOf(Compilation compilation, Imported line)
    {
        string assembly = NamedBy(line).Assembly;
        IAssemblySymbol? holder = compilation.Assembly.Name == assembly ? compilation.Assembly : compilation.SourceModule.ReferencedAssemblySymbols.FirstOrDefault(a => a.Name == assembly);
        return holder is null ? [] : Types(holder.GlobalNamespace).Where(t => t.AllInterfaces.Any(static i => i.Name == "ITagHelper") && Names(line, t));

        static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol space) => space.GetTypeMembers().Concat(space.GetNamespaceMembers().SelectMany(Types));
    }

    /// <summary>Whether a page has a tag a helper would take: one its HtmlTargetElement names, else one of its own name as
    /// Razor writes it (OrderLineTagHelper's order-line). One that takes any tag counts as taking some.</summary>
    private static bool IsTagged(string text, INamedTypeSymbol helper)
    {
        string[] tags = [.. helper.GetAttributes().Where(static a => a.AttributeClass?.Name == "HtmlTargetElementAttribute").Select(static a => a.ConstructorArguments is [{ Value: string tag }] ? tag : "*")];
        string own = helper.Name.EndsWith(HelperSuffix, StringComparison.Ordinal) ? helper.Name[..^HelperSuffix.Length] : helper.Name;
        return (tags.Length > 0 ? tags : [WordStart().Replace(own, "-").ToLowerInvariant()])
            .Any(tag => tag == "*" || Regex.IsMatch(text, $@"<{Regex.Escape(tag)}(?=[\s/>])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }

    /// <summary>What a page gives by its page model's class: whether that opens it to anybody or asks for authorization.</summary>
    private async Task<Gives> ByModelAsync(RazorFile file)
    {
        foreach (SourceGeneratedDocument made in file.Made)
        {
            if ((await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!.DescendantNodes().OfType<PropertyDeclarationSyntax>().FirstOrDefault(static p => p.Identifier.ValueText == "Model") is { } property
                && await made.GetSemanticModelAsync(cancel).ConfigureAwait(false) is { } model)
            {
                List<INamedTypeSymbol> types = [];
                for (INamedTypeSymbol? type = model.GetTypeInfo(property.Type, cancel).Type as INamedTypeSymbol; type is not null; type = type.BaseType)
                {
                    types.AddRange(type.GetAttributes().Select(static a => a.AttributeClass).OfType<INamedTypeSymbol>());
                }
                // Its attributes stand on a class of their own, so none clashes with a page's.
                return Of(types) with { Once = [] };
            }
        }
        return Of([]);
    }

    /// <summary>Says which _ViewStart.cshtml files a page runs no more where it goes, and which it runs there: its layout is
    /// set in them. A partial view and a layout run none.</summary>
    private void SayStarts(RazorFile file)
    {
        if (Path.GetFileName(file.Path).StartsWith('_'))
        {
            return;
        }
        RazorFile[] before = [.. Reaching(moving: false)];
        RazorFile[] after = [.. Reaching(moving: true)];
        foreach (RazorFile start in before.Except(after))
        {
            left.Add(new UseLeft(file.Path, new Place(0, 0), Wordings.PageStartLost(ShownIn(start, start.Path, file.Project))));
        }
        foreach (RazorFile start in after.Except(before))
        {
            left.Add(new UseLeft(file.Path, new Place(0, 0), Wordings.PageStartThere(ShownIn(start, start.To, file.Target))));
        }

        IEnumerable<RazorFile> Reaching(bool moving) => FilesOver(file, IsPageStart, moving).Select(static o => o.File);

        static string ShownIn(RazorFile start, string path, Project project) => PathNames.Relative(path, Path.GetDirectoryName(project.FilePath!)!) ?? Path.GetFileName(start.Path);
    }

    [GeneratedRegex(@"^\s*@page\b", RegexOptions.CultureInvariant)]
    private static partial Regex PageLine();

    /// <summary>Where Razor parts a class's name for its tag: before a capital that begins a word.</summary>
    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])|(?<=[A-Za-z0-9])(?=[A-Z][a-z])", RegexOptions.CultureInvariant)]
    private static partial Regex WordStart();
}
