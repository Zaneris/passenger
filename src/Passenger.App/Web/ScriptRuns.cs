using System.Diagnostics;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Web;

/// <summary>How a Node package's script starts: by its own package manager (<see cref="NodePackage.Manager"/>), never npm
/// for a package pnpm, Yarn or Bun runs, found beside the Node.js in use (where its installer, nvm and corepack put it)
/// before the PATH, with that Node.js's folder first on the PATH the script is given, so what it runs as <c>node</c> is the
/// one checked. npm runs as its own script on that Node.js, so a Windows npm.cmd needs no shell.</summary>
public static class ScriptRuns
{
    /// <summary>The start of a package's script with these arguments after it in its folder, or why it cannot start: no
    /// Node.js (Bun runs scripts without one), or no package manager it runs with.</summary>
    public static (ProcessStartInfo? Start, Words? Problem) Start(NodePackage package, string script, IReadOnlyList<string> arguments, NodeRuntime node) =>
        node.Problem is { } noNode && package.Manager != NodeManager.Bun
            ? (null, WebWords.ScriptsNeedNode(package.Name, noNode))
            : Of(package, NodeProjects.RunArguments(package.Manager, script, arguments), node);

    /// <summary>A Node package's manifest read as it is now, off the window's thread, the Node.js Settings names
    /// (<paramref name="configured"/>, else the PATH's) found, and what the package, or its workspace's root
    /// (<paramref name="root"/>), asks of Node.js that this one is not: what a run's script or Install part and the banners'
    /// install start from.</summary>
    public static Task<(NodePackage? Package, NodeRuntime Node, IReadOnlyList<Words> Needs)> ReadAsync(string top, string manifest, string? configured, string? root) =>
        BackgroundWork.Run(async () =>
        {
            NodePackage? read = NodeProjects.Read(top, [manifest]).FirstOrDefault();
            NodeRuntime found = await NodeRuntime.FindAsync(configured);
            IReadOnlyList<Words> needs = read is null ? [] : [.. ((Words?[])[found.TooOldFor(read.Manifest, read.Name),
                root is null ? null : found.TooOldFor(root, WebWords.PackageWorkspace(Path.GetFileName(Path.GetDirectoryName(root))!))]).OfType<Words>().Distinct()];
            return (read, found, needs);
        });

    /// <summary>The start of the install of a package's dependencies in its folder by its own package manager, so they are
    /// laid out as it lays them (pnpm's store, Yarn's Plug'n'Play), or why it cannot start, as a script's.</summary>
    public static (ProcessStartInfo? Start, Words? Problem) Install(NodePackage package, NodeRuntime node) =>
        node.Problem is { } noNode && package.Manager != NodeManager.Bun
            ? (null, WebWords.InstallNeedsNode(NodeProjects.ProgramOf(package.Manager), noNode))
            : Of(package, ["install"], node);

    /// <summary>A package manager's command with these words in a package's folder, on the Node.js in use.</summary>
    private static (ProcessStartInfo? Start, Words? Problem) Of(NodePackage package, IReadOnlyList<string> words, NodeRuntime node)
    {
        string? folder = node.Path is { } path && node.Problem is null ? Path.GetDirectoryName(path) : null;
        ProcessStartInfo? start = package.Manager == NodeManager.Npm && node.Path is { } runtime && folder is not null && Npm.Cli(runtime) is { } cli
            ? ChildProcesses.Command(runtime, [cli, .. words], package.Folder)
            : Program(package.Manager, folder) is { } program ? ChildProcesses.Command(program, words, package.Folder)
            : null;
        if (start is null)
        {
            return (null, Missing(package));
        }
        if (folder is not null)
        {
            string inherited = start.Environment.TryGetValue("PATH", out string? set) && set is not null ? set : string.Empty;
            start.Environment["PATH"] = $"{folder}{Path.PathSeparator}{inherited}";
        }
        return (start, null);
    }

    /// <summary>The words a start's command line is said in, as a run names what it runs ("pnpm run dev").</summary>
    public static string Said(NodePackage package, string script, IReadOnlyList<string> arguments) =>
        string.Join(' ', [NodeProjects.ProgramOf(package.Manager), .. NodeProjects.RunArguments(package.Manager, script, arguments)]);

    /// <summary>A package manager's program beside the Node.js in use, else on the PATH, each found as a terminal finds a
    /// command (<see cref="Programs.CommandIn"/>): on Windows its .exe or its .cmd.</summary>
    private static string? Program(NodeManager manager, string? nodeFolder)
    {
        string name = NodeProjects.ProgramOf(manager);
        return (nodeFolder is null ? null : Programs.CommandIn([nodeFolder], name)) ?? Programs.Command(name);
    }

    /// <summary>Why a package's manager cannot run it, with how to get it.</summary>
    private static Words Missing(NodePackage package)
    {
        string name = NodeProjects.ProgramOf(package.Manager);
        Words how = package.Manager switch
        {
            NodeManager.Npm => WebWords.NpmHow,
            NodeManager.Pnpm => WebWords.PnpmHow,
            NodeManager.Yarn => WebWords.YarnHow,
            _ => WebWords.BunHow,
        };
        return WebWords.ManagerMissing(package.Name, name, package.ManagerSource, how);
    }
}
