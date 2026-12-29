namespace Microsoft.Web.WebView2.Core;

/// <summary>What the browser keeps for a program: the system's web view keeps one lot for each program, whatever a program names it.</summary>
public partial class CoreWebView2Profile
{
    internal CoreWebView2Profile(CoreWebView2ControllerOptions options) => (ProfileName, IsInPrivateModeEnabled) = (string.IsNullOrEmpty(options.ProfileName) ? "Default" : options.ProfileName, options.IsInPrivateModeEnabled);

    public bool IsInPrivateModeEnabled { get; }

    public string ProfileName { get; }

    public CoreWebView2PreferredColorScheme PreferredColorScheme { get; set; }

    public CoreWebView2TrackingPreventionLevel PreferredTrackingPreventionLevel { get; set; } = CoreWebView2TrackingPreventionLevel.Balanced;

    public bool IsGeneralAutofillEnabled { get; set; } = true;

    public bool IsPasswordAutosaveEnabled { get; set; }

    public event EventHandler<object> Deleted { add { } remove { } }
}

/// <summary>How a program would have its browser made.</summary>
public partial class CoreWebView2ControllerOptions
{
    private bool isPrivate;

    internal CoreWebView2ControllerOptions()
    {
    }

    public bool IsInPrivateModeEnabled
    {
        get => isPrivate;
        set
        {
            isPrivate = value;
            if (value)
            {
                Lacking.Tell("a web page's cookies are kept though the program asked for a private one (WebView2's IsInPrivateModeEnabled)");
            }
        }
    }

    public string ProfileName { get; set; } = string.Empty;

    public System.Drawing.Color DefaultBackgroundColor { get; set; } = System.Drawing.Color.White;

    public bool AllowHostInputProcessing { get; set; }

    public string ScriptLocale { get; set; } = string.Empty;
}
