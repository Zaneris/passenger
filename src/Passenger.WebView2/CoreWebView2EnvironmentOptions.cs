namespace Microsoft.Web.WebView2.Core;

/// <summary>What a program asks of the browser before it starts: kept as given, as it is Edge's to follow.</summary>
public partial class CoreWebView2EnvironmentOptions
{
    public CoreWebView2EnvironmentOptions(string? additionalBrowserArguments = null, string? language = null, string? targetCompatibleBrowserVersion = null, bool allowSingleSignOnUsingOSPrimaryAccount = false, List<CoreWebView2CustomSchemeRegistration>? customSchemeRegistrations = null)
        : this(additionalBrowserArguments, language, targetCompatibleBrowserVersion, allowSingleSignOnUsingOSPrimaryAccount, customSchemeRegistrations, (CoreWebView2ReleaseChannels)15, 0)
    {
    }

    public CoreWebView2EnvironmentOptions(string? additionalBrowserArguments, string? language, string? targetCompatibleBrowserVersion, bool allowSingleSignOnUsingOSPrimaryAccount, List<CoreWebView2CustomSchemeRegistration>? customSchemeRegistrations, CoreWebView2ReleaseChannels releaseChannels = (CoreWebView2ReleaseChannels)15, CoreWebView2ChannelSearchKind channelSearchKind = 0)
    {
        (AdditionalBrowserArguments, Language, TargetCompatibleBrowserVersion) = (additionalBrowserArguments, language, targetCompatibleBrowserVersion ?? CoreWebView2Environment.Edge);
        (AllowSingleSignOnUsingOSPrimaryAccount, CustomSchemeRegistrations) = (allowSingleSignOnUsingOSPrimaryAccount, customSchemeRegistrations ?? []);
        (ReleaseChannels, ChannelSearchKind) = (releaseChannels, channelSearchKind);
    }

    public string? AdditionalBrowserArguments { get; set; }

    public bool AllowSingleSignOnUsingOSPrimaryAccount { get; set; }

    public string? Language { get; set; }

    public string TargetCompatibleBrowserVersion { get; set; }

    public bool ExclusiveUserDataFolderAccess { get; set; }

    public bool IsCustomCrashReportingEnabled { get; set; }

    public bool EnableTrackingPrevention { get; set; } = true;

    public bool AreBrowserExtensionsEnabled { get; set; }

    public CoreWebView2ScrollbarStyle ScrollBarStyle { get; set; }

    public CoreWebView2ChannelSearchKind ChannelSearchKind { get; set; }

    public CoreWebView2ReleaseChannels ReleaseChannels { get; set; }

    public List<CoreWebView2CustomSchemeRegistration> CustomSchemeRegistrations { get; }
}
