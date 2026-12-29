namespace Microsoft.Web.WebView2.Core;

/// <summary>There is no browser to show pages with: what a program catches to tell the person of it.</summary>
public class WebView2RuntimeNotFoundException : Exception
{
    private const string Said = "Couldn't find a compatible Webview2 Runtime installation to host WebViews.";

    public WebView2RuntimeNotFoundException() : base(Said)
    {
    }

    public WebView2RuntimeNotFoundException(string message) : base(message)
    {
    }

    public WebView2RuntimeNotFoundException(Exception inner) : base(Said, inner)
    {
    }

    public WebView2RuntimeNotFoundException(string message, Exception inner) : base(message, inner)
    {
    }
}
