using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>The forms of a page nothing makes interactive that ASP.NET Core refuses as they are sent: it finds the form's
/// handler by its name, so one with no name is answered 400, and one of two with the same name throws. Only a form
/// surely sent to its own page and handled there is told of: posted, with a handler of its sending, no address or method
/// of its own, and no attributes worked out as the page runs, which may name it.</summary>
internal static class StaticForms
{
    private const string EditForm = "Microsoft.AspNetCore.Components.Forms.EditForm";
    private const string FormName = "FormName";
    private const string NamedByElement = "@formname";

    private static readonly string[] Sendings = ["OnSubmit", "OnValidSubmit", "OnInvalidSubmit"];

    private sealed record Form(ComponentTag Tag, string? Name, bool Always)
    {
        public bool IsEditForm => Tag.Component is not null;
    }

    public static async Task<IReadOnlyList<BlazorForm>> OfAsync(AdditionalDocument razor, CancellationToken cancel)
    {
        IReadOnlyList<ComponentTag> tags = await ComponentTags.TagsAsync(razor, cancel).ConfigureAwait(false);
        Form[] forms = [.. tags.Where(static t => t.Component == EditForm || t.Element == "form").Select(FormOf).OfType<Form>()];
        if (forms.Length == 0)
        {
            return [];
        }
        SourceText text = await razor.GetTextAsync(cancel).ConfigureAwait(false);
        IReadOnlyList<WrittenTag> written = RazorTags.In(text.ToString());
        HashSet<string> names = new(tags.Select(static t => Constant(NameOf(t))).OfType<string>(), StringComparer.Ordinal);
        List<BlazorForm> found = [];
        foreach (bool edit in (bool[])[true, false])
        {
            // The C# has every EditForm, and of plain forms those with C# in them, so they are matched by what each is given.
            WrittenTag[] places = [.. written.Where(w => edit ? ComponentTags.IsOf(w, "EditForm") : w.Name == "form")];
            foreach (IGrouping<string?, Form> alike in forms.Where(f => f.IsEditForm == edit).GroupBy(static f => f.Name, StringComparer.Ordinal))
            {
                string attribute = edit ? FormName : NamedByElement;
                if (alike.Key is null)
                {
                    WrittenTag[] nameless = [.. places.Where(p => !Has(p, attribute) && (edit ? Sendings.Any(s => Has(p, s)) : Has(p, "@onsubmit")) && !Has(p, "action") && !Has(p, "@attributes")
                        && (edit ? !Has(p, "method") : Has(p, "method")))];
                    if (nameless.Length == alike.Count())
                    {
                        found.AddRange(nameless.Select(n => At(n.At, attribute, null)));
                    }
                }
                else if (forms.Count(f => f.Name == alike.Key && f.Always) > 1)
                {
                    WrittenTag[] same = [.. places.Where(p => p.Attributes.Any(a => a.Name == attribute && text.ToString(a.Whole).TrimEnd().EndsWith($"\"{alike.Key}\"", StringComparison.Ordinal)))];
                    if (same.Length == alike.Count())
                    {
                        found.AddRange(same.Select(s => At(s.Attributes.First(a => a.Name == attribute).Whole, attribute, alike.Key)));
                    }
                }
            }
        }
        return found;

        BlazorForm At(TextSpan at, string attribute, string? shared) => new(PlaceAt(text, at.Start), PlaceAt(text, at.End), attribute, shared, Free(shared ?? Dashed(Path.GetFileNameWithoutExtension(razor.FilePath!))));

        string Free(string name)
        {
            string free = name;
            for (int n = 2; !names.Add(free); n++)
            {
                free = FormattableString.Invariant($"{name}-{n}");
            }
            return free;
        }

        static bool Has(WrittenTag tag, string name) => tag.Attributes.Any(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A form surely refused where its name is none or another's: null for any other, and for one named by what only
    /// the page's run knows.</summary>
    private static Form? FormOf(ComponentTag tag)
    {
        bool edit = tag.Component is not null;
        if (tag.Joined || Given(tag, "action") is not null || !(edit ? Sendings.Any(s => Given(tag, s) is not null) && Given(tag, "method") is null
            : Given(tag, "onsubmit") is { Value: not null and not LiteralExpressionSyntax } && Constant(Given(tag, "method")?.Value)?.Equals("post", StringComparison.OrdinalIgnoreCase) == true))
        {
            return null;
        }
        ExpressionSyntax? name = NameOf(tag);
        string? said = Constant(name);
        // Shown whatever the page's state: called at the top of the method that draws it, under no condition, loop or content of another.
        bool always = !tag.Call.Ancestors().TakeWhile(static n => n is not MethodDeclarationSyntax).Any(static n => n is IfStatementSyntax or SwitchStatementSyntax or CommonForEachStatementSyntax
            or ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax or TryStatementSyntax or AnonymousFunctionExpressionSyntax);
        return name is not null && said is not { Length: > 0 } ? null : new Form(tag, said, always);
    }

    private static GivenAttribute? Given(ComponentTag tag, string name) => tag.Attributes.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static ExpressionSyntax? NameOf(ComponentTag tag) => tag.Component is not null ? Given(tag, FormName)?.Value : tag.Named;

    /// <summary>The text an expression is, through the call the generator checks its type with; null for any other.</summary>
    private static string? Constant(ExpressionSyntax? given) => given switch
    {
        LiteralExpressionSyntax { Token: { Value: string text } } => text,
        InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var inside }] } => Constant(inside),
        ParenthesizedExpressionSyntax { Expression: var inside } => Constant(inside),
        _ => null,
    };

    /// <summary>A component's name as a form's: OrderForm as order-form.</summary>
    private static string Dashed(string name) => string.Concat(name.Select((c, i) => char.IsUpper(c) && i > 0 && !char.IsUpper(name[i - 1]) ? "-" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}
