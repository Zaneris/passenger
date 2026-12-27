using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using System.Web.Hosting;

namespace Passenger.NetFramework;

/// <summary>Serves an ASP.NET app at an address of this machine alone, by ASP.NET's own hosting over Windows' HTTP service,
/// where IIS Express isn't installed: serve FOLDER PATH PORT. What each request came to is a line on the output. ASP.NET
/// lets an app go as its bin or Web.config changes, and it is taken up again.</summary>
internal static class WebHost
{
    public static int Serve(string folder, string path, int port)
    {
        using ManualResetEventSlim ending = new();
        using AutoResetEvent gone = new(initialState: true);
        Console.CancelKeyPress += (_, pressed) =>
        {
            pressed.Cancel = true;
            ending.Set();
        };
        Ended ended = new(gone);
        while (WaitHandle.WaitAny([ending.WaitHandle, gone]) != 0)
        {
            Hosted(folder, path).Serve($"http://localhost:{port}{path.TrimEnd('/')}/", ended);
        }
        ApplicationManager.GetApplicationManager().ShutdownAll();
        return 0;
    }

    /// <summary>The app in an application domain of its own. This program's assembly is named to ASP.NET's own build there
    /// first, which else looks for it in the app's bin, where nothing of Passenger's is put.</summary>
    private static ServedApp Hosted(string folder, string path)
    {
        ApplicationManager applications = ApplicationManager.GetApplicationManager();
        string root = folder.TrimEnd('\\') + "\\";
        using SHA256 hash = SHA256.Create();
        string id = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(path + root.ToUpperInvariant())), 0, 8);
        Type names = typeof(HttpRuntime).Assembly.GetType("System.Web.Compilation.BuildManagerHost", throwOnError: true);
        Assembly mine = typeof(ServedApp).Assembly;
        names.InvokeMember("RegisterAssembly", BindingFlags.InvokeMethod | BindingFlags.NonPublic | BindingFlags.Instance, null,
            applications.CreateObject(id, names, path, root, failIfExists: false), [mine.FullName, mine.Location]);
        return (ServedApp)applications.CreateObject(id, typeof(ServedApp), path, root, failIfExists: false);
    }
}

/// <summary>What the app's domain tells this program's of its end.</summary>
internal sealed class Ended(EventWaitHandle gone) : MarshalByRefObject
{
    public override object? InitializeLifetimeService() => null;

    public void Told() => gone.Set();
}

/// <summary>The app's end in its own domain: it takes requests until ASP.NET lets the domain go.</summary>
internal sealed class ServedApp : MarshalByRefObject, IRegisteredObject
{
    private readonly HttpListener listener = new();

    private Ended? ended;

    public ServedApp() => HostingEnvironment.RegisterObject(this);

    public override object? InitializeLifetimeService() => null;

    public void Serve(string address, Ended told)
    {
        ended = told;
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        listener.Prefixes.Add(address);
        listener.Start();
        new Thread(Take) { IsBackground = true }.Start();
    }

    private void Take()
    {
        while (true)
        {
            HttpListenerContext asked;
            try
            {
                asked = listener.GetContext();
            }
            catch (Exception stopped) when (stopped is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }
            ThreadPool.QueueUserWorkItem(_ => new ServedRequest(asked).Process());
        }
    }

    public void Stop(bool immediate)
    {
        if (listener.IsListening)
        {
            listener.Close();
            ended?.Told();
        }
        HostingEnvironment.UnregisterObject(this);
    }
}
