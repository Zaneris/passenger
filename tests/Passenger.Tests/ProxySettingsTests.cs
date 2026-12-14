using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Settings | General | Network's proxy, as a person meets it: an authenticated proxy typed there reads Passenger's
/// themes repository through it, its password in the system's store and never settings.json, a host "No proxy for" names
/// sent directly, and a 407 the proxy answers said as asking for authentication, with where the password is set, not as
/// .NET's raw tunnel message.</summary>
public sealed class ProxySettingsTests : IDisposable
{
    private readonly string folder = TestFolders.Create("proxy-folder-");
    private readonly string settings = TestFolders.Create("proxy-settings-");
    private readonly string sources = TestFolders.Create("proxy-sources-");

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
        TestFolders.Delete(sources);
    }

    [AvaloniaFact]
    public void An_authenticated_proxy_reads_the_themes_repository_through_it_and_keeps_its_password_out_of_settings_json()
    {
        string served = Path.Combine(sources, "served");
        CarriedThemes.CopyTo(served, "Sorbet");
        string basic = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("me:s3cret"));
        List<(string Path, string? Auth)> asked = [];
        using StandInHttp proxy = new(exchange =>
        {
            string path = Relative(exchange.Path);
            lock (asked)
            {
                asked.Add((exchange.Path, exchange.Header("Proxy-Authorization")));
            }
            // A proxy that asks for its username and password: 407 until the request carries them.
            if (exchange.Header("Proxy-Authorization") != basic)
            {
                return exchange.ReplyAsync(407, "text/plain", "authenticate", "Proxy-Authenticate: Basic realm=\"passenger\"\r\n");
            }
            string file = Path.Combine(served, path.Replace("/themes/", string.Empty, StringComparison.Ordinal));
            return path.StartsWith("/themes/", StringComparison.Ordinal) && File.Exists(file)
                ? exchange.ReplyAsync(200, file.EndsWith(".webp", StringComparison.Ordinal) ? "image/webp" : "application/json", File.ReadAllBytes(file))
                : exchange.ReplyAsync(404, "text/plain", "none");
        });
        Environment.SetEnvironmentVariable(ThemeSource.Variable, "http://127.0.0.1:9/themes/");
        MainWindow window = Open();
        try
        {
            window.KeepSettings();
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.Page = SettingsDialog.NetworkPage;
            Ui.Settle();
            dialog.ProxyBox.SelectedIndex = 2;
            dialog.ProxyHostBox.Text = "127.0.0.1";
            dialog.ProxyPortBox.Value = proxy.Port;
            dialog.ProxyUsernameBox.Text = "me";
            Ui.Settle();
            dialog.ProxyPasswordBox.Text = "s3cret";
            Ui.Settle();
            dialog.Apply();
            Ui.Settle();
            Assert.True(dialog.ProxyInForceSaid.Text?.Contains($"127.0.0.1:{proxy.Port}", StringComparison.Ordinal) == true,
                $"The page does not say the custom proxy is in force: {dialog.ProxyInForceSaid.Text}");

            // The password goes to the system's store (this process's memory, as a test keeps them), never settings.json.
            Assert.Equal("s3cret", SystemCredentials.Read(NetworkProxy.Service, "127.0.0.1"));
            string kept = Path.Combine(settings, StateStore.SettingsFile);
            Ui.WaitFor(() => File.Exists(kept) && File.ReadAllText(kept).Contains("proxyHost", StringComparison.Ordinal), () => "settings.json written with the proxy");
            Assert.DoesNotContain("s3cret", File.ReadAllText(kept));

            // Requests to other machines go through the proxy named; requests to this machine never do.
            Assert.Equal($"http://127.0.0.1:{proxy.Port}/", OutboundHttp.Proxy.GetProxy(new Uri("https://example.com/"))?.AbsoluteUri);
            Assert.Null(OutboundHttp.Proxy.GetProxy(new Uri("http://127.0.0.1:9/themes/passenger-themes.json")));

            // Test reads the themes repository's index through the proxy as typed, its username and password with it.
            int before = proxy.Connections;
            Ui.Click(dialog.ProxyTestButton);
            Ui.WaitFor(() => dialog.ProxyTestSaid.Text?.Contains("was read", StringComparison.Ordinal) == true,
                () => $"Test to read the index through the proxy, where it says {dialog.ProxyTestSaid.Text}");
            lock (asked)
            {
                Assert.Contains(asked, a => a.Path.StartsWith("http://", StringComparison.Ordinal) && a.Auth == basic);
            }
            Assert.True(proxy.Connections > before, "Test sent no request through the proxy");

            // A host "No proxy for" names is sent directly, not through the proxy.
            dialog.ProxyNoProxyForBox.Text = "127.0.0.1";
            Ui.Settle();
            before = proxy.Connections;
            Ui.Click(dialog.ProxyTestButton);
            Ui.WaitFor(() => dialog.ProxyTestSaid.Text?.Contains("could not be read", StringComparison.Ordinal) == true,
                () => $"a host named in No proxy for to go directly, where it says {dialog.ProxyTestSaid.Text}");
            Assert.Equal(before, proxy.Connections);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ThemeSource.Variable, null);
            NetworkProxy.Forget("127.0.0.1");
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_407_is_said_as_the_proxy_asking_for_authentication_and_where_to_set_it()
    {
        using StandInHttp proxy = new(exchange => exchange.ReplyAsync(407, "text/plain", "no"));
        MainWindow window = Open();
        try
        {
            window.KeepSettings();
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.Page = SettingsDialog.NetworkPage;
            Ui.Settle();
            dialog.ProxyBox.SelectedIndex = 2;
            dialog.ProxyHostBox.Text = "127.0.0.1";
            dialog.ProxyPortBox.Value = proxy.Port;
            Ui.Settle();
            dialog.Apply();
            Ui.Settle();

            // The themes repository, read through the proxy that answers 407 to the CONNECT it is asked for.
            Environment.SetEnvironmentVariable(ThemeSource.Variable, "https://themes.invalid/themes/");
            Ui.Click(dialog.ProxyTestButton);
            Ui.WaitFor(() => dialog.ProxyTestSaid.Text?.Contains("authentication", StringComparison.Ordinal) == true,
                () => $"a 407 to be said as authentication, where it says {dialog.ProxyTestSaid.Text}");
            Assert.Contains("Settings | General | Network", dialog.ProxyTestSaid.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("tunnel", dialog.ProxyTestSaid.Text, StringComparison.Ordinal);

            // An index answered 407 outright is said the same.
            Environment.SetEnvironmentVariable(ThemeSource.Variable, "http://127.0.0.1:9/themes/");
            dialog.ProxyTestSaid.Text = null;
            Ui.Click(dialog.ProxyTestButton);
            Ui.WaitFor(() => dialog.ProxyTestSaid.Text?.Contains("authentication", StringComparison.Ordinal) == true,
                () => $"a 407 answer to be said as authentication, where it says {dialog.ProxyTestSaid.Text}");
            Assert.Contains("Settings | General | Network", dialog.ProxyTestSaid.Text, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ThemeSource.Variable, null);
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>The path of a request's target: its own for an origin form's, the URL's for a proxy's absolute form.</summary>
    private static string Relative(string path)
    {
        int scheme = path.IndexOf("://", StringComparison.Ordinal);
        if (scheme < 0)
        {
            return path;
        }
        int slash = path.IndexOf('/', scheme + 3);
        return slash < 0 ? "/" : path[slash..];
    }

    private MainWindow Open()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }
}
