using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Editors;

/// <summary>Which files a Markdown page's links and images name, and which of them the page may draw: its folder's and the
/// open folder's alone, whoever draws the page.</summary>
internal static class MarkdownFiles
{
    /// <summary>The file a link or an image names from the page's folder, or from the open folder's root for one that begins
    /// with a slash; null for a link that names none.</summary>
    public static string? Of(string page, string? root, string written)
    {
        string relative = Uri.UnescapeDataString(written.Split('?', 2)[0]);
        string rest = relative.TrimStart('/');
        // Still rooted (a drive, a share's \\host): none of the folder's, and resolving it would reach that host.
        if (Path.IsPathRooted(rest) || rest.StartsWith('\\'))
        {
            return null;
        }
        string? from = relative.StartsWith('/') ? root : Path.GetDirectoryName(page);
        if (from is null)
        {
            return null;
        }
        try
        {
            // Climbed out by its dots to an automount root (../../net/host), it is no file of the folder's to ask about.
            string combined = Path.Combine(from, rest);
            return FoundPaths.Askable(combined, [from]) ? PathNames.Canonical(combined) : null;
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The file of an image the page draws: one of an image type, there, inside the open folder once its links are
    /// resolved; never a web address, which nothing here fetches.</summary>
    public static string? ImageOf(string page, string? root, string target)
    {
        if (root is null || MarkdownPage.Local(target) is not { } written)
        {
            return null;
        }
        return Of(page, root, written) is { } file && AssetPreview.KindOf(file) == AssetKind.Image && PathNames.IsUnder(file, PathNames.Canonical(root)) && File.Exists(file)
            ? file
            : null;
    }
}
