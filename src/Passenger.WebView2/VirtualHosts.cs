namespace Microsoft.Web.WebView2.Core;

/// <summary>Folders a program shows pages of under a name on the web: the page is the file, and the program is told the address it knows.</summary>
internal sealed class VirtualHosts
{
    private readonly Dictionary<string, string> folders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gives a name a folder, or takes it back.</summary>
    public void Set(string host, string? folder)
    {
        folders.Remove(host);
        if (folder is not null)
        {
            folders[host] = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        }
    }

    /// <summary>The file an address under such a name stands for, by its own place in it; null for any other, and for what leads out of the folder.</summary>
    public Uri? FileOf(Uri address)
    {
        if (address.Scheme is not ("https" or "http") || !folders.TryGetValue(address.Host, out string? folder))
        {
            return null;
        }
        string path = Path.GetFullPath(Path.Combine(folder, Uri.UnescapeDataString(address.AbsolutePath).TrimStart('/')));
        return path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? new Uri(new Uri(path).AbsoluteUri + address.Query + address.Fragment) : null;
    }

    /// <summary>An address as the program knows it.</summary>
    public string Shown(Uri address, Func<Uri, string> written)
    {
        if (address.IsFile)
        {
            foreach ((string host, string folder) in folders)
            {
                if (address.LocalPath.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                {
                    return $"https://{host}{address.AbsolutePath[new Uri(folder).AbsolutePath.Length..]}{address.Query}{address.Fragment}";
                }
            }
        }
        return written(address);
    }
}
