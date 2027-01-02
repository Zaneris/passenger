using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Pages;

/// <summary>The methods of a page's class its controls' events are given: those that fit an event, a name for a new one, and the fix that
/// makes it.</summary>
internal static class PageHandlers
{
    /// <summary>The classes a page's code derives from in the end, whose own methods no page gives an event.</summary>
    private static readonly string[] Ends = ["System.Web.UI.Page", "System.Web.UI.UserControl", "System.Web.UI.MasterPage", "System.Object"];

    /// <summary>What an event's value may be: the methods that fit it, and first a new one, named after the control and the event as
    /// Visual Studio names it, where the class has none of that name. Null where the page's class isn't known.</summary>
    public static PageItems? Offered(PageFile page, PageTag tag, PageAttribute valued, PageProperty given, PageControls controls)
    {
        if (PageNavigation.ClassOf(page, controls) is not { } owner)
        {
            return null;
        }
        IReadOnlyList<ClrMember> fitting = [.. Methods(controls, owner).Where(m => Fits(controls, m, given.Member))];
        string named = $"{IdOf(tag) ?? tag.LocalName}_{given.Member.Name}";
        // A name typed whole that no method has is the one to make; else the usual one.
        string wanted = valued.Value is { Length: > 0 } typed && SyntaxFacts.IsValidIdentifier(typed) && !Methods(controls, owner).Any(m => m.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            && !named.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? typed : named;
        XamlFix? creates = Methods(controls, owner).Any(m => m.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)) ? null : Creates(controls, owner, wanted, given.Member);
        List<PageItem> items = [.. fitting.Select(m => m.Name).Distinct(StringComparer.Ordinal).Select(n => new PageItem(n, PageItemKind.Handler, owner.Name))];
        if (creates is not null)
        {
            items.Insert(0, new PageItem(wanted, PageItemKind.Handler));
        }
        return new PageItems(valued.ValueStart, items, string.Empty) { Alone = true, Creates = creates };
    }

    /// <summary>Whether an event is given a method the page's class surely has none of: its code, and that of all it derives from up to
    /// ASP.NET's own, is read as it stands.</summary>
    public static bool Lacks(PageFile page, PageControls controls, string name, out ClrType owner)
    {
        owner = null!;
        // A script of the page's own may hold it, which isn't read.
        if (page.Code.Any(c => c.Kind == PagePieceKind.Script) || PageNavigation.ClassOf(page, controls) is not { } type || !controls.IsWhole(type))
        {
            return false;
        }
        owner = type;
        return controls.Types.SelfAndBases(type).TakeWhile(t => !Ends.Contains(t.FullName)).All(t => t.IsFromSource) && PageNavigation.HandlerOf(page, controls, name) is null;
    }

    public static XamlFix? Creates(PageControls controls, ClrType owner, string name, ClrMember given) =>
        CreateFromUsage.Handler(controls.Types, owner, name, given, file => PageWords.CreateHandlerFix(name: Words.Verbatim(name), file: Words.Verbatim(file)));

    private static IEnumerable<ClrMember> Methods(PageControls controls, ClrType owner) =>
        controls.Types.SelfAndBases(owner).TakeWhile(t => !Ends.Contains(t.FullName)).SelectMany(t => t.Members).Where(m => m is { Kind: MemberKind.Method, IsStatic: false });

    /// <summary>Whether a method takes what an event gives: as many, each of a type the event's is or derives from.</summary>
    private static bool Fits(PageControls controls, ClrMember method, ClrMember given) =>
        method.Type.Name == "System.Void" && controls.Types.Resolve(given.Type)?.Members.FirstOrDefault(m => m.Name == "Invoke") is { } called && called.Parameters.Count == method.Parameters.Count
        && called.Parameters.Zip(method.Parameters).All(p => p.First.Name == p.Second.Name
            || controls.Types.Resolve(p.First) is { } gives && controls.Types.Resolve(p.Second) is { } takes && controls.Types.IsA(gives, takes.FullName));

    private static string? IdOf(PageTag tag) =>
        tag.Attributes.FirstOrDefault(a => a.Name.Equals("ID", StringComparison.OrdinalIgnoreCase)) is { HasCode: false, Value: { } id } && SyntaxFacts.IsValidIdentifier(id.Trim()) ? id.Trim() : null;
}
