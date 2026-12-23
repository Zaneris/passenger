using System.Globalization;
using System.Text;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>A person's window that lets no agent in (started with <c>--no-mcp</c>, always a process of its own, or one that
/// cannot listen for them), which has no socket to be found by: its folder said in a file beside the others' sockets
/// (<c>PID-WINDOW.shut</c>), so what the person keeps from agents there is not answered about round it
/// (<see cref="WorktreeRouter"/>). UI thread only, but for <see cref="IsOn"/>.</summary>
internal sealed class ShutWindow : IDisposable
{
    private const string Extension = ".shut";

    private static int opened;

    private string? file;

    /// <summary>Says the window's open folder, as it opens and changes; nothing where the folder takes no file.</summary>
    public void Describe(string? folder)
    {
        UiThread.Check();
        try
        {
            if (file is null)
            {
                file = Path.Combine(McpHost.OwnSocketFolder(), string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{++opened}{Extension}"));
                McpHost.LetGoAtExit();
            }
            AtomicFile.Write(file, Encoding.UTF8.GetBytes(folder ?? string.Empty));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Agents: that the window on {folder ?? "no folder"} lets no agent in is not said to other Passengers: {error.Message}");
        }
    }

    /// <summary>Whether a window of any Passenger that lets no agent in is on a worktree: on its folder, or one in it that is
    /// no other checkout's. A canonical path; any thread.</summary>
    public static bool IsOn(string worktree)
    {
        McpHost.RemoveStale();
        return McpHost.FoundSocketFolder() is { } sockets && Directory.EnumerateFiles(sockets, "*" + Extension)
            .Any(each => Said(each) is { Length: > 0 } folder && WorkspaceTrust.WorkTreeOf(folder) is { } tree && PathNames.Same(tree, worktree));
    }

    public void Dispose()
    {
        if (file is null)
        {
            return;
        }
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Left behind, it goes with this process's others, or as the next Passenger looks for what is stale.
        }
        file = null;
    }

    private static string? Said(string file)
    {
        try
        {
            return File.ReadAllText(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Its window closed meanwhile.
            return null;
        }
    }
}
