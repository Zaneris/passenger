namespace Passenger.App.Updates;

/// <summary>How an install for everyone that this user cannot write is put in place as root on Linux: through sudo
/// where sudo runs it without a password (a distrobox's or a toolbox's own rule, NOPASSWD), else through pkexec where
/// polkit can ask for one, else by a command the person runs.</summary>
public enum RootInstall
{
    ByHand,
    Sudo,
    Pkexec,
}

/// <summary>The one decision of <see cref="RootInstall"/>, from what was found as an update was made ready.</summary>
public static class RootInstalls
{
    /// <summary>pkcheck's answer for a process that polkit authorizes without a question.</summary>
    public const int Authorized = 0;

    /// <summary>pkcheck's answer for a process that polkit would authorize once an administrator's password is given.</summary>
    public const int Challenge = 2;

    /// <summary>The way, given whether <c>sudo -n true</c> succeeded, whether pkexec is on the PATH, whether a desktop is
    /// there to show its question, and pkcheck's exit code for this process (null where it is not run): pkexec only where
    /// polkit answers that it authorizes or would ask, as no polkit daemon answers in a container (126 there).</summary>
    public static RootInstall Of(bool sudoAsksNothing, bool pkexec, bool desktop, int? polkit) =>
        sudoAsksNothing ? RootInstall.Sudo
        : pkexec && desktop && polkit is Authorized or Challenge ? RootInstall.Pkexec
        : RootInstall.ByHand;
}
