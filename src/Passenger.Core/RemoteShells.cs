namespace Passenger.Core;

/// <summary>The programs that run a shell on another machine in a terminal, so what is printed there while one runs names
/// that machine's files: ssh, mosh's client, telnet, wsl from Windows, and docker, podman, kubectl or oc where they exec
/// into a container.</summary>
public static class RemoteShells
{
    /// <summary>Those that run one whatever they are given.</summary>
    private static readonly string[] Always = ["ssh", "mosh", "mosh-client", "telnet", "wsl"];

    /// <summary>Those that run one only where told to exec into a container.</summary>
    private static readonly string[] Exec = ["docker", "podman", "kubectl", "oc"];

    /// <summary>Whether a process started with these arguments, its program first as it was started, runs a shell on another
    /// machine. Its program is told by its name alone, without its folder or its extension (ssh.exe).</summary>
    public static bool Runs(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
        {
            return false;
        }
        string name = Path.GetFileNameWithoutExtension(arguments[0].Replace('\\', '/'));
        return Always.Contains(name, StringComparer.OrdinalIgnoreCase)
            || Exec.Contains(name, StringComparer.OrdinalIgnoreCase) && arguments.Skip(1).Contains("exec", StringComparer.Ordinal);
    }
}
