using System.Security.Claims;

namespace System.Security.Principal;

/// <summary>What a person may do, by the groups they are in.</summary>
public class WindowsPrincipal : ClaimsPrincipal
{
    private readonly WindowsIdentity identity;

    public WindowsPrincipal(WindowsIdentity ntIdentity)
        : base(ntIdentity ?? throw new ArgumentNullException(nameof(ntIdentity))) => identity = ntIdentity;

    public override IIdentity Identity => identity;

    public virtual IEnumerable<Claim> UserClaims => Identities.OfType<WindowsIdentity>().SelectMany(each => each.UserClaims);

    public virtual IEnumerable<Claim> DeviceClaims => Identities.OfType<WindowsIdentity>().SelectMany(each => each.DeviceClaims);

    /// <summary>By a group's or a person's name, else by what the app itself has said they are.</summary>
    public override bool IsInRole(string role) => !string.IsNullOrEmpty(role) && (Accounts.SidOf(role) is { } sid && IsInRole(sid) || base.IsInRole(role));

    public virtual bool IsInRole(WindowsBuiltInRole role) => role is >= WindowsBuiltInRole.Administrator and <= WindowsBuiltInRole.Replicator ? IsInRole((int)role) : throw new ArgumentException($"{(int)role} is no group every Windows has.", nameof(role));

    public virtual bool IsInRole(int rid) => IsInRole(WellKnown.Group(rid));

    public virtual bool IsInRole(SecurityIdentifier sid)
    {
        ArgumentNullException.ThrowIfNull(sid);
        return identity.User == sid && identity.IsAuthenticated || identity.Groups?.Contains(sid) == true;
    }
}
