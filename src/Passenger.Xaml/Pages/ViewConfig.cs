using System.Xml;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.Xaml.Pages;

/// <summary>What the Web.config files over a .NET Framework view (.cshtml) say of its class: what it derives from, of the view's model where that
/// takes one, and the namespaces it uses without naming them.</summary>
public sealed record ViewConfig(string Base, bool TakesModel, IReadOnlyList<string> Namespaces)
{
    private const string WebPage = "System.Web.WebPages.WebPage";

    /// <summary>What ASP.NET Web Pages gives every view, whatever its configuration.</summary>
    private static readonly string[] Given =
    [
        "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net", "System.Web", "System.Web.Helpers", "System.Web.Security", "System.Web.UI", "System.Web.WebPages",
    ];

    /// <summary>The configuration of a view: each Web.config from <paramref name="root"/> down to the view's own folder, a nearer one's base over
    /// a farther one's; read by <paramref name="read"/>, null for a file not there.</summary>
    public static ViewConfig Of(string view, string root, Func<string, string?> read)
    {
        string? type = null;
        List<string> namespaces = [.. Given];
        foreach (string folder in PathNames.FoldersFrom(root, view))
        {
            if (PageConfig.ConfigIn(folder) is not { } path || read(path) is not { } text)
            {
                continue;
            }
            XElement? pages;
            try
            {
                pages = XDocument.Parse(text).Root?.Elements().FirstOrDefault(e => e.Name.LocalName == FrameworkViews.Section)?.Elements().FirstOrDefault(e => e.Name.LocalName == "pages");
            }
            catch (XmlException)
            {
                // As it is typed.
                continue;
            }
            type = pages?.Attribute("pageBaseType")?.Value.Split(',')[0].Trim() is { Length: > 0 } named ? named : type;
            foreach (XElement element in pages?.Elements().Where(e => e.Name.LocalName == "namespaces").SelectMany(n => n.Elements()) ?? [])
            {
                string? space = element.Attribute("namespace")?.Value.Trim();
                switch (element.Name.LocalName)
                {
                    case "add" when space is { Length: > 0 }:
                        namespaces.Add(space);
                        break;
                    case "remove":
                        namespaces.RemoveAll(n => n == space);
                        break;
                    case "clear":
                        namespaces.Clear();
                        break;
                }
            }
        }
        string[] used = [.. namespaces.Distinct(StringComparer.Ordinal)];
        // What runs before a view has no model, whatever the views' own base is.
        return type is null or WebPage ? new ViewConfig(WebPage, false, used)
            : Path.GetFileName(view).Equals("_ViewStart.cshtml", StringComparison.OrdinalIgnoreCase) ? new ViewConfig("System.Web.Mvc.ViewStartPage", false, used) : new ViewConfig(type, true, used);
    }
}
