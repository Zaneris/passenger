using System.Runtime.Serialization;
using System.Security.Claims;
using Microsoft.Win32.SafeHandles;

namespace System.Security.Principal;

/// <summary>The person signed in, whom this program runs as: their name, SID and groups. There is no token here to ask or to act by, so those are refused by name.</summary>
/// <remarks>Only root is an administrator. A person who may become one by a password isn't one until then, as on Windows without "Run as administrator".</remarks>
public class WindowsIdentity : ClaimsIdentity, IDisposable, IDeserializationCallback, ISerializable
{
    public new const string DefaultIssuer = "AD AUTHORITY";

    /// <summary>What Windows says of an account of the machine's own.</summary>
    private const string OfMachine = "NTLM";

    private readonly Lazy<Person>? person;
    private bool isGone;

    /// <summary>Who somebody is: asked of the system once, as an app shows a name far more often than it asks for groups.</summary>
    private sealed record Person(string Name, SecurityIdentifier Sid, SecurityIdentifier Group, IReadOnlyList<SecurityIdentifier> Groups);

    private WindowsIdentity(Lazy<Person>? person)
        : base(null, null, null, ClaimTypes.Name, ClaimTypes.GroupSid) => this.person = person;

    protected WindowsIdentity(WindowsIdentity identity)
        : base(identity ?? throw new ArgumentNullException(nameof(identity)), null, null, ClaimTypes.Name, ClaimTypes.GroupSid) => person = identity.person;

    public WindowsIdentity(IntPtr userToken)
        : this(userToken, null!)
    {
    }

    public WindowsIdentity(IntPtr userToken, string type)
        : this(userToken, type, WindowsAccountType.Normal)
    {
    }

    public WindowsIdentity(IntPtr userToken, string type, WindowsAccountType acctType)
        : this(userToken, type, acctType, isAuthenticated: false)
    {
    }

    public WindowsIdentity(IntPtr userToken, string type, WindowsAccountType acctType, bool isAuthenticated) =>
        throw (userToken == 0 ? new ArgumentException("There is no token.", nameof(userToken)) : Refusals.Of("An identity made from a token"));

    public WindowsIdentity(string sUserPrincipalName) => throw Refusals.Of("An identity made from a name");

    public WindowsIdentity(SerializationInfo info, StreamingContext context) => throw Refusals.Of("An identity read from a stream");

    private static Person Current()
    {
        IReadOnlyList<uint> groups = Accounts.GroupsOfPerson();
        List<SecurityIdentifier> all = [.. groups.Select(Accounts.OfGroup), new(WellKnownSidType.WorldSid, null)];
        if (Accounts.Person == 0)
        {
            all.Add(new(WellKnownSidType.BuiltinAdministratorsSid, null));
        }
        all.AddRange(new[] { WellKnownSidType.BuiltinUsersSid, WellKnownSidType.InteractiveSid, WellKnownSidType.WinConsoleLogonSid, WellKnownSidType.AuthenticatedUserSid, WellKnownSidType.ThisOrganizationSid, WellKnownSidType.LocalSid }.Select(kind => new SecurityIdentifier(kind, null)));
        return new($"{Accounts.MachineName}\\{Environment.UserName}", Accounts.OfPerson(Accounts.Person), all[0], all);
    }

    public static WindowsIdentity GetCurrent() => new(new Lazy<Person>(Current));

    /// <summary>The person acted as, where the program acts as another: it never does here.</summary>
    public static WindowsIdentity? GetCurrent(bool ifImpersonating) => ifImpersonating ? null : GetCurrent();

    public static WindowsIdentity GetCurrent(TokenAccessLevels desiredAccess) => GetCurrent();

    public static WindowsIdentity GetAnonymous() => new((Lazy<Person>?)null);

    /// <summary>What an identity says, unless it was let go of.</summary>
    private Person? Asked() => isGone ? throw new ObjectDisposedException(GetType().FullName) : person?.Value;

    public override string Name => Asked()?.Name ?? string.Empty;

    public sealed override string? AuthenticationType => Asked() is null ? string.Empty : OfMachine;

    public override bool IsAuthenticated => Asked() is not null;

    public virtual bool IsAnonymous => Asked() is null;

    public virtual bool IsGuest => false;

    public virtual bool IsSystem => false;

    public TokenImpersonationLevel ImpersonationLevel => Asked() is null ? TokenImpersonationLevel.Anonymous : TokenImpersonationLevel.None;

    public SecurityIdentifier? User => Asked()?.Sid;

    public SecurityIdentifier? Owner => Asked()?.Sid;

    public IdentityReferenceCollection? Groups => Asked() is { } asked ? [.. asked.Groups] : null;

    public virtual IntPtr Token => throw Refusals.Of("A person's token");

    public SafeAccessTokenHandle AccessToken => throw Refusals.Of("A person's token");

    public override IEnumerable<Claim> Claims => base.Claims.Concat(UserClaims).Concat(DeviceClaims);

    public virtual IEnumerable<Claim> DeviceClaims => [];

    public virtual IEnumerable<Claim> UserClaims => Asked() is not { } asked ? [] :
    [
        Said(ClaimTypes.Name, asked.Name, null), Said(ClaimTypes.PrimarySid, asked.Sid.Value, asked.Sid), Said(ClaimTypes.PrimaryGroupSid, asked.Group.Value, asked.Group),
        .. asked.Groups.Select(group => Said(ClaimTypes.GroupSid, group.Value, group)),
    ];

    private Claim Said(string type, string value, SecurityIdentifier? sid)
    {
        Claim claim = new(type, value, ClaimValueTypes.String, DefaultIssuer, DefaultIssuer, this);
        if (sid is not null)
        {
            claim.Properties[ClaimTypes.WindowsSubAuthority] = sid.Value.Split('-')[2] switch { "1" => "WorldAuthority", "2" => "LocalAuthority", "3" => "CreatorAuthority", _ => "NTAuthority" };
        }
        return claim;
    }

    public override ClaimsIdentity Clone() => new WindowsIdentity(this);

    public static void RunImpersonated(SafeAccessTokenHandle safeAccessTokenHandle, Action action) => AsOneself(safeAccessTokenHandle, action)();

    public static T RunImpersonated<T>(SafeAccessTokenHandle safeAccessTokenHandle, Func<T> func) => AsOneself(safeAccessTokenHandle, func)();

    public static Task RunImpersonatedAsync(SafeAccessTokenHandle safeAccessTokenHandle, Func<Task> func) => AsOneself(safeAccessTokenHandle, func)();

    public static Task<T> RunImpersonatedAsync<T>(SafeAccessTokenHandle safeAccessTokenHandle, Func<Task<T>> func) => AsOneself(safeAccessTokenHandle, func)();

    /// <summary>What is asked to be done as another, where that other is the program itself: no token at all.</summary>
    private static T AsOneself<T>(SafeAccessTokenHandle token, T does) where T : Delegate
    {
        ArgumentNullException.ThrowIfNull(does);
        return token is null || token.IsInvalid ? does : throw Refusals.Of("Acting as another person");
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing) => isGone = true;

    void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context) => throw Refusals.Of("An identity written to a stream");

    void IDeserializationCallback.OnDeserialization(object? sender) => throw Refusals.Of("An identity read from a stream");
}
