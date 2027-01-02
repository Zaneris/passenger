namespace System.Security.Principal;

/// <summary>An account or a group by its name, <c>MACHINE\name</c> or the name alone, in any letter case.</summary>
public sealed class NTAccount : IdentityReference
{
    private const int LongestName = 256, LongestDomain = 255, Longest = LongestDomain + 1 + LongestName;

    private readonly string name;

    public NTAccount(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        this.name = name.Length <= Longest ? name : throw new ArgumentException("The name is too long.", nameof(name));
    }

    public NTAccount(string domainName, string accountName)
    {
        ArgumentException.ThrowIfNullOrEmpty(accountName);
        if (accountName.Length > LongestName || domainName?.Length > LongestDomain)
        {
            throw new ArgumentException("The name is too long.", accountName.Length > LongestName ? nameof(accountName) : nameof(domainName));
        }
        name = string.IsNullOrEmpty(domainName) ? accountName : $"{domainName}\\{accountName}";
    }

    public override string Value => name;

    public override bool IsValidTargetType(Type targetType) => IsKind(targetType);

    public override IdentityReference Translate(Type targetType) => To(targetType, () => Accounts.SidOf(name) ?? throw new IdentityNotMappedException(this));

    public override bool Equals(object? o) => o is NTAccount other && this == other;

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(name);

    public override string ToString() => name;

    public static bool operator ==(NTAccount? left, NTAccount? right) => string.Equals(left?.name, right?.name, StringComparison.OrdinalIgnoreCase);

    public static bool operator !=(NTAccount? left, NTAccount? right) => !(left == right);
}
