namespace Microsoft.Web.WebView2.Core;

/// <summary>What a program lets a page do: in force from the next page on, as in WebView2. What is Edge's own, its passwords and its tracking protection, is kept as it is given.</summary>
public partial class CoreWebView2Settings
{
    private readonly CoreWebView2 of;
    private bool runsScripts = true;
    private string? agent;

    internal CoreWebView2Settings(CoreWebView2 of) => this.of = of;

    public bool AreDefaultContextMenusEnabled { get; set => Set(ref field, value); } = true;

    public bool AreDefaultScriptDialogsEnabled { get; set; } = true;

    public bool AreDevToolsEnabled { get; set; } = true;

    public bool AreHostObjectsAllowed { get; set => Set(ref field, value); } = true;

    public bool IsBuiltInErrorPageEnabled { get; set; } = true;

    public bool IsScriptEnabled
    {
        get => runsScripts;
        set
        {
            runsScripts = value;
            if (!value)
            {
                Lacking.Tell("a web page's own scripts run though the program turned them off (WebView2's IsScriptEnabled)");
            }
        }
    }

    public bool IsStatusBarEnabled { get; set; } = true;

    public bool IsWebMessageEnabled { get; set => Set(ref field, value); } = true;

    public bool IsZoomControlEnabled { get; set; } = true;

    public string UserAgent
    {
        get => agent ?? string.Empty;
        set
        {
            agent = value;
            Lacking.Tell("a web page is told the system's own browser, not the name the program gave (WebView2's UserAgent)");
        }
    }

    public bool AreBrowserAcceleratorKeysEnabled { get; set; } = true;

    public bool IsGeneralAutofillEnabled { get; set; } = true;

    public bool IsPasswordAutosaveEnabled { get; set; }

    public bool IsPinchZoomEnabled { get; set; } = true;

    public bool IsSwipeNavigationEnabled { get; set; } = true;

    public CoreWebView2PdfToolbarItems HiddenPdfToolbarItems { get; set; }

    public bool IsReputationCheckingRequired { get; set; } = true;

    public bool IsNonClientRegionSupportEnabled { get; set; }

    private void Set(ref bool held, bool value)
    {
        held = value;
        of.Begins();
    }
}
