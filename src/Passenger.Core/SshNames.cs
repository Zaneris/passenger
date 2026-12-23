namespace Passenger.Core;

/// <summary>What may stand for a host, a user and a port where ssh is given them, or a command of its configuration (a
/// ProxyCommand, a Match exec) is, which a shell reads: told by the characters each may have, so none is quoted and hoped
/// for. Names read from a file others write are asked here before anything of ssh's sees them.</summary>
public static class SshNames
{
    /// <summary>What no user's name has: what a shell takes for more than a name.</summary>
    private const string NoUsers = "'\"`$;&<>|(){}*?!#";

    /// <summary>Whether a text can be a host: a name, an address, or an alias of ssh's configuration.</summary>
    public static bool IsHost(string host) => host.Length is > 0 and < 256 && host[0] is not ('-' or '/')
        && host.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or '+' or ':' or '/');

    /// <summary>Whether a text can be a user: a name, a domain's among them (CORP\ann, ann@corp, a machine's account ending in $).</summary>
    public static bool IsUser(string user) => user.Length is > 0 and < 256 && user[0] != '-'
        && !(user[^1] == '$' ? user.AsSpan(0, user.Length - 1) : user).ContainsAny(NoUsers) && !user.Any(char.IsControl);

    public static bool IsPort(int port) => port is > 0 and < 65536;
}
