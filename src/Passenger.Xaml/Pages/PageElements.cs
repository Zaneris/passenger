namespace Passenger.Xaml.Pages;

/// <summary>The classes ASP.NET makes of HTML's elements with <c>runat="server"</c>, by which a page's code reaches them.</summary>
public static class PageElements
{
    private const string Namespace = "System.Web.UI.HtmlControls.";

    /// <summary>The classes ASP.NET makes of HTML's elements the server runs, by their names; an input's by its type.</summary>
    private static readonly Dictionary<string, string> Elements = new(StringComparer.OrdinalIgnoreCase)
    {
        ["a"] = "HtmlAnchor", ["area"] = "HtmlArea", ["audio"] = "HtmlAudio", ["button"] = "HtmlButton", ["embed"] = "HtmlEmbed", ["form"] = "HtmlForm", ["head"] = "HtmlHead",
        ["html"] = "HtmlElement", ["iframe"] = "HtmlIframe", ["img"] = "HtmlImage", ["link"] = "HtmlLink", ["meta"] = "HtmlMeta", ["select"] = "HtmlSelect", ["source"] = "HtmlSource",
        ["table"] = "HtmlTable", ["td"] = "HtmlTableCell", ["th"] = "HtmlTableCell", ["tr"] = "HtmlTableRow", ["textarea"] = "HtmlTextArea", ["title"] = "HtmlTitle", ["track"] = "HtmlTrack", ["video"] = "HtmlVideo",
    };

    private static readonly Dictionary<string, string> Inputs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["button"] = "HtmlInputButton", ["checkbox"] = "HtmlInputCheckBox", ["file"] = "HtmlInputFile", ["hidden"] = "HtmlInputHidden", ["image"] = "HtmlInputImage", ["password"] = "HtmlInputPassword",
        ["radio"] = "HtmlInputRadioButton", ["reset"] = "HtmlInputReset", ["submit"] = "HtmlInputSubmit", ["text"] = "HtmlInputText",
    };

    /// <summary>The full name of the class an element's tag is made as: an input's by its type, one with none of its own the generic one.</summary>
    public static string ClassOf(PageTag tag) => Namespace + (!tag.Name.Equals("input", StringComparison.OrdinalIgnoreCase) ? Elements.GetValueOrDefault(tag.Name, "HtmlGenericControl")
        : Inputs.GetValueOrDefault(tag.Attributes.FirstOrDefault(a => a.Name.Equals("type", StringComparison.OrdinalIgnoreCase))?.Value ?? "text", "HtmlInputGenericControl"));
}
