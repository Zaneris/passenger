using Passenger.WebPages;

namespace Microsoft.Web.WebView2.Core;

/// <summary>The browser a program's pages are shown by. There is one, the system's, and it is there at once; the folder a program names for its data is not used,
/// as the system's web view has a place of its own for each program.</summary>
public partial class CoreWebView2Environment
{
    /// <summary>The browser of the package this was written by, which a program compares with what it needs.</summary>
    internal const string Edge = "160.0.4443.33";

    private CoreWebView2Environment(string? folder) => UserDataFolder = folder ?? string.Empty;

    internal IWebPages Browser { get; } = Pages;

    private static OwnCookies? cookies;

    /// <summary>One lot for the whole program, as its web view keeps the web's.</summary>
    internal OwnCookies Cookies => cookies ??= new OwnCookies(Browser.Folder is { } folder ? Path.Combine(folder, "own-cookies.json") : null, Lacking.Tell);

    public string BrowserVersionString => Edge;

    public string UserDataFolder { get; }

    public event EventHandler<object> NewBrowserVersionAvailable { add { } remove { } }

    public event EventHandler<CoreWebView2BrowserProcessExitedEventArgs> BrowserProcessExited { add { } remove { } }

    internal static IWebPages Pages => (AppContext.GetData(IWebPages.Data) as Func<object>)?.Invoke() as IWebPages ?? throw new WebView2RuntimeNotFoundException();

    public static Task<CoreWebView2Environment> CreateAsync(string? browserExecutableFolder = null, string? userDataFolder = null, CoreWebView2EnvironmentOptions? options = null)
    {
        try
        {
            return Task.FromResult(new CoreWebView2Environment(userDataFolder));
        }
        catch (WebView2RuntimeNotFoundException none)
        {
            return Task.FromException<CoreWebView2Environment>(none);
        }
    }

    public Task<CoreWebView2Controller> CreateCoreWebView2ControllerAsync(nint ParentWindow) => CreateCoreWebView2ControllerAsync(ParentWindow, new CoreWebView2ControllerOptions());

    public Task<CoreWebView2Controller> CreateCoreWebView2ControllerAsync(nint ParentWindow, CoreWebView2ControllerOptions options) => Task.FromResult(new CoreWebView2Controller(this, ParentWindow, options));

    public CoreWebView2ControllerOptions CreateCoreWebView2ControllerOptions() => new();

    public static string GetAvailableBrowserVersionString(string? browserExecutableFolder) => GetAvailableBrowserVersionString(browserExecutableFolder, null);

    public static string GetAvailableBrowserVersionString(string? browserExecutableFolder = null, CoreWebView2EnvironmentOptions? environmentOptions = null)
    {
        _ = Pages;
        return Edge;
    }

    public static int CompareBrowserVersions(string version1, string version2) => NumbersOf(version1).CompareTo(NumbersOf(version2));

    /// <summary>A channel's name may stand after the numbers ("160.0.1.2 beta").</summary>
    private static Version NumbersOf(string version) => System.Version.TryParse(version?.Split(' ')[0], out Version? read) ? read : throw new ArgumentException("Value does not fall within the expected range.");

    public static void SetLoaderDllFolderPath(string folderPath)
    {
    }
}
