using System.Globalization;
using System.Text.RegularExpressions;
using Passenger.Text;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>A stretch of a page's C#, and what is written around it to make it part of a class: the page's own text is
/// <paramref name="Start"/> and <paramref name="Length"/>, the rest no text of the page's.</summary>
public sealed record PageCodePiece(int Start, int Length, string Before, string After);

/// <summary>The C# a page holds, as ASP.NET compiles it: a class that derives from the page's own (<paramref name="Base"/>, as metadata names it), its scripts'
/// members in it, its statements and values in the order of the page in a method, and each template's in one of its own, where
/// Container and Item are what the template is made for. The namespaces are those a page has without asking, and its own.</summary>
public sealed partial record PageScript(string Base, IReadOnlyList<string> Usings, IReadOnlyList<PageCodePiece> Pieces, string Ends)
{
    /// <summary>The namespaces .NET Framework's own configuration gives every page.</summary>
    internal static readonly string[] Given =
    [
        "System", "System.Collections", "System.Collections.Generic", "System.Collections.Specialized", "System.ComponentModel.DataAnnotations", "System.Configuration", "System.Linq", "System.Text",
        "System.Text.RegularExpressions", "System.Web", "System.Web.Caching", "System.Web.SessionState", "System.Web.Security", "System.Web.Profile", "System.Web.UI", "System.Web.UI.WebControls",
        "System.Web.UI.WebControls.WebParts", "System.Web.UI.HtmlControls", "System.Xml.Linq",
    ];

    /// <summary>What a page without a class of its own derives from, by its directive.</summary>
    private static readonly Dictionary<string, string> Bases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Page"] = "System.Web.UI.Page", ["Control"] = "System.Web.UI.UserControl", ["Master"] = "System.Web.UI.MasterPage", ["Application"] = "System.Web.HttpApplication",
    };

    /// <summary>The C# of a page whose code is C#; null for a page that holds none, one of a class not known, or a handler's file, whose
    /// code is a whole file of its own.</summary>
    /// <param name="imported">The namespaces the site's configuration gives its pages.</param>
    public static PageScript? Of(PageFile page, PageControls controls, IReadOnlyList<string> imported)
    {
        if (page.Main is not { } main || !Bases.TryGetValue(main.Name.Length == 0 ? "Page" : main.Name, out string? bare)
            || !page.Code.Any(c => c.Kind is PagePieceKind.Statements or PagePieceKind.Value or PagePieceKind.Script))
        {
            return null;
        }
        string named = main["Inherits"]?.Split(',')[0].Trim() is { Length: > 0 } inherits ? inherits : bare;
        if (controls.Types.Find(named) is not { } type)
        {
            return null;
        }
        List<PageCodePiece> members = [];
        Dictionary<PageTag, List<PageCodePiece>> templates = new(ReferenceEqualityComparer.Instance);
        List<PageCodePiece> body = [];
        foreach (PagePiece piece in page.Code)
        {
            if (piece.Kind == PagePieceKind.Script)
            {
                members.Add(new PageCodePiece(piece.Start, piece.End - piece.Start, "\n", "\n"));
                continue;
            }
            if (piece.Kind is PagePieceKind.Directive or PagePieceKind.Comment || Inside(page.Text, piece) is not { } code)
            {
                continue;
            }
            PageTag? template = TemplateAt(page, controls, piece.Start);
            List<PageCodePiece> into = template is null ? body : templates.TryGetValue(template, out List<PageCodePiece>? had) ? had : templates[template] = [];
            into.Add(piece.Kind == PagePieceKind.Statements ? new PageCodePiece(code.Start, code.Length, "\n", "\n") : new PageCodePiece(code.Start, code.Length, "\n__written = (", "\n);"));
        }
        List<PageCodePiece> pieces = [.. members];
        foreach ((List<PageCodePiece> held, string opens) in templates.Select((t, i) => (t.Value, MethodOf(page, controls, t.Key, t.Value, i))).Prepend((body, "void __Render(System.Web.UI.HtmlTextWriter __w)\n{\n")))
        {
            string open = opens;
            foreach (PageCodePiece piece in held)
            {
                pieces.Add(open.Length == 0 ? piece : piece with { Before = open + piece.Before });
                open = string.Empty;
            }
            if (held.Count > 0)
            {
                pieces[^1] = pieces[^1] with { After = pieces[^1].After + "\n}\n" };
            }
        }
        return pieces.Count == 0 ? null : new PageScript(type.FullName,
            [.. Given.Concat(imported).Concat(page.Directives.Where(d => d.Name.Equals("Import", StringComparison.OrdinalIgnoreCase)).Select(d => d["Namespace"]?.Trim()).OfType<string>())
                .Where(n => n.Length > 0 && controls.Types.Namespaces.Contains(n)).Distinct(StringComparer.Ordinal)], pieces, "\nobject __written;\n");
    }

    /// <summary>A template's method: what it is made for, where its type is known, is its Container, and its Item where a control above it
    /// says its type.</summary>
    private static string MethodOf(PageFile page, PageControls controls, PageTag template, IReadOnlyList<PageCodePiece> held, int number)
    {
        string container = ContainerOf(controls, template) is { Arity: 0 } type && !held.Any(p => InAnother(page, controls, template, p.Start)) ? "global::" + type.FullName.Replace('+', '.') : "dynamic";
        string? item = null;
        for (PageTag? at = template.Parent; at is not null && item is null; at = at.Parent)
        {
            item = at.Attributes.FirstOrDefault(a => a.Name.Equals("ItemType", StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
        }
        return $"void __Template{number.ToString(CultureInfo.InvariantCulture)}({container} Container, {(item is { Length: > 0 } && controls.Types.Find(item) is { } known ? "global::" + known.FullName.Replace('+', '.') : "dynamic")} Item)\n{{\n";
    }

    /// <summary>The type a template's property says it is made in (<c>[TemplateContainer(typeof(Row))]</c>), named in full by a library and as
    /// its own file reads it by source; null where it says none.</summary>
    private static ClrType? ContainerOf(PageControls controls, PageTag template) =>
        PageItems.PropertyOf(controls, template) is { } property && property.Attributes.FirstOrDefault(a => a.ShortName == "TemplateContainer")?.Arguments.FirstOrDefault() is string named
            ? property.Type.Scope is { } scope ? controls.Types.Resolve(named, scope) : controls.Types.Find(named.Split(',')[0].Trim()) : null;

    /// <summary>Whether a place in a template stands in a control that may be a container of its own, as the nearest is what ASP.NET binds
    /// to: a naming container, or one whose bases aren't all known. What is written in a control's own tag is bound outside it.</summary>
    private static bool InAnother(PageFile page, PageControls controls, PageTag template, int offset)
    {
        for (PageTag? at = page.Tags.LastOrDefault(t => t.Start < offset); at is not null && !ReferenceEquals(at, template); at = at.Parent)
        {
            if (at.End <= offset && !IsEnded(at, offset) && (at.Prefix is not null || at.RunsAtServer) && PageItems.PropertyOf(controls, at) is null
                && (controls.TypeOf(at) is not { } type || !controls.IsWhole(type) || controls.Types.IsA(type, "System.Web.UI.INamingContainer")))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a tag begun before a place ended before it too: the last begun, and those it stands in, hold the place otherwise.</summary>
    internal static bool IsEnded(PageTag tag, int offset) => tag.Closed && tag.End <= offset || tag.EndName is { } ends && ends < offset;

    /// <summary>The nearest template a place stands in; null for one in the page's own content.</summary>
    private static PageTag? TemplateAt(PageFile page, PageControls controls, int offset)
    {
        for (PageTag? at = page.Tags.LastOrDefault(t => t.Start < offset); at is not null; at = at.Parent)
        {
            if (!IsEnded(at, offset) && PageItems.PropertyOf(controls, at) is { } property && controls.IsTemplate(property))
            {
                return at;
            }
        }
        return null;
    }

    /// <summary>The C# inside a piece's marks; null for what is none: a value of the configuration's (<c>&lt;%$</c>), or a two-way binding.</summary>
    private static (int Start, int Length)? Inside(string text, PagePiece piece)
    {
        int start = piece.Start + 2, end = text.AsSpan(piece.Start, piece.End - piece.Start).EndsWith("%>") && piece.End - piece.Start >= 4 ? piece.End - 2 : piece.End;
        if (piece.Kind == PagePieceKind.Value)
        {
            char mark = text[start++];
            if (mark == '$')
            {
                return null;
            }
            start += mark == '#' && start < end && text[start] == ':' ? 1 : 0;
            if (mark == '#' && TwoWay().IsMatch(text[start..end]))
            {
                return null;
            }
        }
        return (start, Math.Max(0, end - start));
    }

    [GeneratedRegex("^\\s*Bind\\s*\\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TwoWay();
}
