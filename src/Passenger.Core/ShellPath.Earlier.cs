using System.Text;

namespace Passenger.Core;

/// <summary>Lines Passenger's 0.5 releases wrote into a shell's startup file, exactly as they stand there: they name one .NET
/// whatever else the person sets up, so they outweigh what the file, or one read before it, names earlier.</summary>
/// <param name="File">The startup file.</param>
/// <param name="Lines">The three lines, each with its end.</param>
/// <param name="Root">The .NET installation they name.</param>
public sealed record EarlierLines(string File, string Lines, string Root)
{
    /// <summary>The .NET they stand in the way of; null where the one they name is gone, and they name nothing.</summary>
    public DotnetFound? Other { get; init; }

    /// <summary>Takes the lines out of their file, the rest of it left byte for byte; one that is a link stays one. A
    /// <see cref="RefusedOperationException"/> where the lines no longer stand there as they were read.</summary>
    public void TakeOut()
    {
        string target = AtomicFile.Target(File);
        byte[] held = System.IO.File.ReadAllBytes(target);
        byte[] lines = Encoding.UTF8.GetBytes(Lines);
        int at = held.AsSpan().IndexOf(lines);
        if (at < 0 || at > 0 && held[at - 1] != (byte)'\n')
        {
            throw new RefusedOperationException(ShellPathWords.EarlierLinesMoved(PathNames.Shown(File, null)));
        }
        AtomicFile.Write(target, [.. held.AsSpan(0, at), .. held.AsSpan(at + lines.Length)]);
    }
}

public sealed partial record ShellPath
{
    /// <summary>What the 0.5 releases' lines began with.</summary>
    private const string EarlierSaid = "# The .NET SDK Passenger installed";

    /// <summary>The first of the 0.5 releases' lines, in any startup file they were written to, that stand in the way: of
    /// another .NET on the PATH past theirs or one dotnetup keeps, or of nothing, the .NET they name being gone. Null where
    /// there are none, or a shell finds the .NET they name first without them too (the only one set up, or on the system's own
    /// PATH); on Windows, where no lines were written. Off the window's thread.</summary>
    public static EarlierLines? InTheWay()
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }
        ShellEnvironment.Ready();
        foreach (string file in StartupFiles(Home, Zdotdir))
        {
            string text;
            try
            {
                text = System.IO.File.Exists(file) ? System.IO.File.ReadAllText(file) : string.Empty;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            foreach ((string lines, string root) in EarlierIn(text, Home))
            {
                // What a shell finds first with the lines gone, by the PATH, else dotnetup's.
                string? next = Dotnet.PathWithout(root).Where(at => at.Length > 0).Select(at => Path.Combine(at, Dotnet.HostName)).FirstOrDefault(Programs.Runs) ?? Dotnet.DotnetupHost(Home);
                string? other = next is null || PathNames.Same(new DotnetFound(next, DotnetPlace.Path).Root, PathNames.Canonical(root)) ? null : next;
                if (other is not null || !Programs.Runs(Path.Combine(root, Dotnet.HostName)))
                {
                    return new EarlierLines(file, lines, root) { Other = other is null ? null : new DotnetFound(other, DotnetPlace.Installed) };
                }
            }
        }
        return null;
    }

    /// <summary>Each startup file the 0.5 releases may have written to, whichever shell was the login one then.</summary>
    private static IEnumerable<string> StartupFiles(string home, string? zdotdir) =>
        [.. zdotdir is { Length: > 0 } ? [Path.Combine(zdotdir, ".zshrc")] : Array.Empty<string>(),
            .. ((string[])[".zshrc", ".bash_profile", ".bash_login", ".profile", ".bashrc"]).Select(name => Path.Combine(home, name)), Path.Combine(home, ".config", "fish", "conf.d", "dotnet.fish")];

    /// <summary>The 0.5 releases' lines in a startup file's text, to the letter, with the installation each names: three lines
    /// on end, the folder between them written as they wrote it. Lines a person changed are theirs, and none of these.</summary>
    internal static IEnumerable<(string Lines, string Root)> EarlierIn(string text, string home)
    {
        string[] lines = text.Split('\n');
        for (int at = 0; at + 3 < lines.Length; at++)
        {
            if (lines[at] != EarlierSaid)
            {
                continue;
            }
            foreach ((string before, string after, string read) in new[]
            {
                ("export DOTNET_ROOT=\"", "export PATH=\"$DOTNET_ROOT:$PATH\"", PosixRead),
                ("set -gx DOTNET_ROOT \"", "set -gx PATH \"$DOTNET_ROOT\" $PATH", FishRead),
            })
            {
                if (lines[at + 1].StartsWith(before, StringComparison.Ordinal) && lines[at + 1].EndsWith('"') && lines[at + 1].Length > before.Length && lines[at + 2] == after
                    && Outside(lines[at + 1][before.Length..^1], home) is { } root && Inside(root, home, read) == lines[at + 1][before.Length..^1])
                {
                    yield return ($"{lines[at]}\n{lines[at + 1]}\n{lines[at + 2]}\n", root);
                }
            }
        }
    }

    /// <summary>The folder <see cref="Inside"/> wrote, read back; null for one written with anything else a shell reads.</summary>
    private static string? Outside(string written, string home)
    {
        bool below = written.StartsWith("$HOME/", StringComparison.Ordinal);
        StringBuilder folder = new();
        for (int at = below ? "$HOME/".Length : 0; at < written.Length; at++)
        {
            at += written[at] == '\\' ? 1 : 0;
            if (at == written.Length)
            {
                return null;
            }
            folder.Append(written[at]);
        }
        return below ? Path.Combine(home, folder.ToString()) : Path.IsPathRooted(folder.ToString()) ? folder.ToString() : null;
    }
}
