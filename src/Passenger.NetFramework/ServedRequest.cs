using System.Net;
using System.Web;
using System.Web.Hosting;
using Microsoft.Win32.SafeHandles;

namespace Passenger.NetFramework;

/// <summary>One request as ASP.NET reads and answers it, with what IIS does before and after it: a folder's default page, the
/// folders it never serves, and the kinds of the files ASP.NET knows none for.</summary>
internal sealed class ServedRequest : HttpWorkerRequest
{
    private static readonly string[] DefaultPages = ["Default.htm", "index.htm", "index.html", "default.aspx"];

    private static readonly HashSet<string> Hidden = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "App_Code", "App_Data", "App_GlobalResources", "App_LocalResources", "App_WebReferences", "App_Browsers",
    };

    private const string UnknownKind = "application/octet-stream";

    /// <summary>The kinds of files IIS Express knows and ASP.NET doesn't.</summary>
    private static readonly Dictionary<string, string> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        [".json"] = "application/json", [".map"] = "application/json", [".webmanifest"] = "application/manifest+json", [".js"] = "text/javascript", [".mjs"] = "text/javascript",
        [".wasm"] = "application/wasm", [".svg"] = "image/svg+xml", [".webp"] = "image/webp", [".avif"] = "image/avif", [".ico"] = "image/x-icon",
        [".woff"] = "font/woff", [".woff2"] = "font/woff2", [".ttf"] = "font/ttf", [".otf"] = "font/otf", [".mp4"] = "video/mp4", [".webm"] = "video/webm",
    };

    private readonly HttpListenerContext asked;

    /// <summary>The address's path as ASP.NET is told it, its file and what follows the file in it (/Hello.svc, /Say).</summary>
    private string path, file, rest = string.Empty;

    private bool left;

    public ServedRequest(HttpListenerContext asked)
    {
        this.asked = asked;
        path = file = Uri.UnescapeDataString(asked.Request.Url.AbsolutePath);
    }

    public void Process()
    {
        if (path.Split('/').Any(Hidden.Contains))
        {
            asked.Response.StatusCode = 404;
            EndOfRequest();
            return;
        }
        if (Directory.Exists(MapPath(path)))
        {
            if (!path.EndsWith("/", StringComparison.Ordinal))
            {
                asked.Response.Redirect(asked.Request.Url.AbsolutePath + "/" + asked.Request.Url.Query);
                EndOfRequest();
                return;
            }
            if (DefaultPages.FirstOrDefault(page => File.Exists(MapPath(path + page))) is { } own)
            {
                path = file = path + own;
            }
        }
        else
        {
            for (int at = path.IndexOf('/', 1); at > 0; at = path.IndexOf('/', at + 1))
            {
                if (File.Exists(MapPath(path.Substring(0, at))))
                {
                    file = path.Substring(0, at);
                    rest = path.Substring(at);
                    break;
                }
            }
        }
        HttpRuntime.ProcessRequest(this);
    }

    public override string GetUriPath() => path;

    public override string GetFilePath() => file;

    public override string GetFilePathTranslated() => MapPath(file);

    public override string GetPathInfo() => rest;

    public override string GetQueryString() => asked.Request.Url.Query.TrimStart('?');

    public override string GetRawUrl() => asked.Request.RawUrl;

    public override string GetHttpVerbName() => asked.Request.HttpMethod;

    public override string GetHttpVersion() => $"HTTP/{asked.Request.ProtocolVersion}";

    public override string GetRemoteAddress() => asked.Request.RemoteEndPoint.Address.ToString();

    public override int GetRemotePort() => asked.Request.RemoteEndPoint.Port;

    public override string GetLocalAddress() => asked.Request.LocalEndPoint.Address.ToString();

    public override int GetLocalPort() => asked.Request.LocalEndPoint.Port;

    public override string GetServerName() => asked.Request.Url.Host;

    public override string GetAppPath() => HttpRuntime.AppDomainAppVirtualPath;

    public override string GetAppPathTranslated() => HttpRuntime.AppDomainAppPath;

    public override string MapPath(string virtualPath)
    {
        string app = HttpRuntime.AppDomainAppVirtualPath.TrimEnd('/');
        string below = virtualPath.StartsWith(app, StringComparison.OrdinalIgnoreCase) ? virtualPath.Substring(app.Length) : virtualPath;
        string mapped = Path.Combine(HttpRuntime.AppDomainAppPath, below.TrimStart('/').Replace('/', '\\'));
        return mapped.Length > 3 ? mapped.TrimEnd('\\') : mapped;
    }

    public override string GetKnownRequestHeader(int index) => asked.Request.Headers[GetKnownRequestHeaderName(index)];

    public override string GetUnknownRequestHeader(string name) => asked.Request.Headers[name];

    public override string[][] GetUnknownRequestHeaders() =>
        [.. asked.Request.Headers.AllKeys.Where(name => GetKnownRequestHeaderIndex(name) < 0).Select(name => (string[])[name, asked.Request.Headers[name]])];

    public override int ReadEntityBody(byte[] buffer, int size) => asked.Request.InputStream.Read(buffer, 0, size);

    public override int ReadEntityBody(byte[] buffer, int offset, int size) => asked.Request.InputStream.Read(buffer, offset, size);

    public override bool IsClientConnected() => !left;

    public override void SendStatus(int statusCode, string statusDescription)
    {
        asked.Response.StatusCode = statusCode;
        asked.Response.StatusDescription = statusDescription;
    }

    public override void SendKnownResponseHeader(int index, string value)
    {
        switch (index)
        {
            // Windows' HTTP service writes these itself.
            case HeaderContentLength or HeaderConnection or HeaderTransferEncoding or HeaderServer or HeaderDate:
                break;
            case HeaderContentType:
                asked.Response.ContentType = value.StartsWith(UnknownKind, StringComparison.OrdinalIgnoreCase) && Kinds.TryGetValue(Path.GetExtension(file), out string? known) ? known : value;
                break;
            default:
                asked.Response.AppendHeader(GetKnownResponseHeaderName(index), value);
                break;
        }
    }

    public override void SendUnknownResponseHeader(string name, string value) => asked.Response.AppendHeader(name, value);

    public override void SendResponseFromMemory(byte[] data, int length) => Send(output => output.Write(data, 0, length));

    public override void SendResponseFromFile(string filename, long offset, long length)
    {
        using FileStream held = new(filename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Send(held, offset, length);
    }

    public override void SendResponseFromFile(IntPtr handle, long offset, long length)
    {
        using FileStream held = new(new SafeFileHandle(handle, ownsHandle: false), FileAccess.Read);
        Send(held, offset, length);
    }

    private void Send(FileStream held, long offset, long length) => Send(output =>
    {
        held.Position = offset;
        byte[] buffer = new byte[81920];
        while (length > 0 && held.Read(buffer, 0, (int)Math.Min(buffer.Length, length)) is > 0 and int read)
        {
            output.Write(buffer, 0, read);
            length -= read;
        }
    });

    /// <summary>Writes to who asked, unless it left meanwhile.</summary>
    private void Send(Action<Stream> write)
    {
        if (left || asked.Request.HttpMethod == "HEAD")
        {
            return;
        }
        try
        {
            write(asked.Response.OutputStream);
        }
        catch (Exception gone) when (gone is HttpListenerException or ObjectDisposedException)
        {
            left = true;
        }
    }

    public override void FlushResponse(bool finalFlush)
    {
        if (!finalFlush)
        {
            Send(output => output.Flush());
        }
    }

    public override void EndOfRequest()
    {
        Console.WriteLine($"{asked.Request.HttpMethod} {asked.Request.RawUrl} {asked.Response.StatusCode}");
        try
        {
            asked.Response.Close();
        }
        catch (Exception gone) when (gone is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            asked.Response.Abort();
        }
    }
}
