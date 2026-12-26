namespace System.Security.Principal;

/// <summary>Who somebody is, by a SID or by a name.</summary>
public abstract class IdentityReference
{
    internal IdentityReference()
    {
    }

    public abstract string Value { get; }

    public abstract bool IsValidTargetType(Type targetType);

    public abstract IdentityReference Translate(Type targetType);

    public abstract override bool Equals(object? o);

    public abstract override int GetHashCode();

    public abstract override string ToString();

    public static bool operator ==(IdentityReference? left, IdentityReference? right) => ReferenceEquals(left, right) || (left is not null && left.Equals(right));

    public static bool operator !=(IdentityReference? left, IdentityReference? right) => !(left == right);

    /// <summary>The reference as another kind; itself where it is of that one.</summary>
    private protected IdentityReference To(Type targetType, Func<IdentityReference> other)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        return targetType == GetType() ? this : IsValidTargetType(targetType) ? other() : throw new ArgumentException($"A {GetType().Name} is no {targetType.Name}.", nameof(targetType));
    }

    private protected static bool IsKind(Type targetType) => targetType == typeof(NTAccount) || targetType == typeof(SecurityIdentifier);
}
