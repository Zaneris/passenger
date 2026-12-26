using System.Buffers.Binary;
using System.Globalization;

namespace System.Security.Principal;

/// <summary>A SID: an authority of six bytes and up to fifteen numbers below it, written S-1-5-32-544.</summary>
public sealed class SecurityIdentifier : IdentityReference, IComparable<SecurityIdentifier>
{
    private const int MostParts = 15, Head = 8, Revision = 1;

    private const ulong MostAuthority = 0xFFFF_FFFF_FFFF;

    public static readonly int MinBinaryLength = Head;

    public static readonly int MaxBinaryLength = Head + (MostParts * sizeof(uint));

    private readonly ulong authority;
    private readonly uint[] parts;

    internal SecurityIdentifier(ulong authority, uint[] parts) => (this.authority, this.parts) = (authority, parts);

    public SecurityIdentifier(string sddlForm)
    {
        ArgumentNullException.ThrowIfNull(sddlForm);
        (authority, parts) = Read(sddlForm) ?? throw new ArgumentException("The text is no SID.", nameof(sddlForm));
    }

    public SecurityIdentifier(byte[] binaryForm, int offset)
    {
        ArgumentNullException.ThrowIfNull(binaryForm);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (binaryForm.Length - offset < MinBinaryLength)
        {
            throw new ArgumentOutOfRangeException(nameof(binaryForm), "The bytes are too few for a SID.");
        }
        (authority, parts) = Read(binaryForm.AsSpan(offset));
    }

    public unsafe SecurityIdentifier(IntPtr binaryForm)
    {
        if (binaryForm == 0)
        {
            throw new ArgumentException("There is no SID there.", nameof(binaryForm));
        }
        byte* at = (byte*)binaryForm;
        (authority, parts) = Read(new ReadOnlySpan<byte>(at, Head + (Math.Min(at[1], (byte)MostParts) * sizeof(uint))));
    }

    public SecurityIdentifier(WellKnownSidType sidType, SecurityIdentifier? domainSid) => (authority, parts) = WellKnown.Of(sidType, domainSid) is var known ? (known.authority, known.parts) : default;

    public SecurityIdentifier? AccountDomainSid => IsAccountSid() ? new(authority, parts[..4]) : null;

    public int BinaryLength => Head + (parts.Length * sizeof(uint));

    public override string Value => ToString();

    /// <summary>The number that tells an account from others of the same machine; none for another kind of SID.</summary>
    internal uint? Account => IsAccountSid() && parts.Length == 5 ? parts[4] : null;

    /// <summary>One below this, as an account is below its machine.</summary>
    internal SecurityIdentifier Below(uint part) => new(authority, [.. parts, part]);

    private static (ulong, uint[]) Read(ReadOnlySpan<byte> bytes)
    {
        int count = bytes[1];
        if (bytes[0] != Revision || count > MostParts)
        {
            throw new ArgumentException("The bytes are no SID.", "binaryForm");
        }
        if (bytes.Length < Head + (count * sizeof(uint)))
        {
            throw new ArgumentException("The bytes are too few for a SID.", "binaryForm");
        }
        uint[] parts = new uint[count];
        for (int i = 0; i < count; i++)
        {
            parts[i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(Head + (i * sizeof(uint)))..]);
        }
        return (BinaryPrimitives.ReadUInt64BigEndian(bytes) & MostAuthority, parts);
    }

    private static (ulong, uint[])? Read(string text)
    {
        if (WellKnown.OfLetters(text) is { } known)
        {
            return (known.authority, known.parts);
        }
        string[] written = text.Split('-');
        if (written.Length is < 4 or > MostParts + 3 || !written[0].Equals("S", StringComparison.OrdinalIgnoreCase) || Number(written[1]) != Revision || Number(written[2]) is not (<= MostAuthority and var authority))
        {
            return null;
        }
        uint[] parts = new uint[written.Length - 3];
        for (int i = 0; i < parts.Length; i++)
        {
            if (Number(written[i + 3]) is not (<= uint.MaxValue and var part))
            {
                return null;
            }
            parts[i] = (uint)part;
        }
        return (authority, parts);

        static ulong? Number(string written) => written.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.TryParse(written.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong hexadecimal) ? hexadecimal : null
            : ulong.TryParse(written, NumberStyles.None, CultureInfo.InvariantCulture, out ulong number) ? number : null;
    }

    public void GetBinaryForm(byte[] binaryForm, int offset)
    {
        ArgumentNullException.ThrowIfNull(binaryForm);
        Span<byte> into = binaryForm.AsSpan(offset, BinaryLength);
        BinaryPrimitives.WriteUInt64BigEndian(into, authority);
        (into[0], into[1]) = (Revision, (byte)parts.Length);
        for (int i = 0; i < parts.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(into[(Head + (i * sizeof(uint)))..], parts[i]);
        }
    }

    public int CompareTo(SecurityIdentifier? sid)
    {
        if (sid is null)
        {
            return 1;
        }
        int order = authority.CompareTo(sid.authority);
        order = order != 0 ? order : parts.Length.CompareTo(sid.parts.Length);
        return order != 0 ? order : parts.AsSpan().SequenceCompareTo(sid.parts);
    }

    /// <summary>Whether it is of a machine or a domain, or of an account of one (S-1-5-21-…).</summary>
    public bool IsAccountSid() => authority == WellKnown.Authority && parts.Length is 4 or 5 && parts[0] == WellKnown.Machines;

    public bool IsEqualDomainSid(SecurityIdentifier sid) => sid is not null && AccountDomainSid is { } mine && mine == sid.AccountDomainSid;

    public bool IsWellKnown(WellKnownSidType type) => WellKnown.Is(this, type);

    public override bool IsValidTargetType(Type targetType) => IsKind(targetType);

    public override IdentityReference Translate(Type targetType) => To(targetType, () => Accounts.NameOf(this) is { } name ? new NTAccount(name) : throw new IdentityNotMappedException(this));

    public override bool Equals(object? o) => o is SecurityIdentifier other && this == other;

    public bool Equals(SecurityIdentifier sid) => this == sid;

    public override int GetHashCode()
    {
        HashCode code = default;
        code.Add(authority);
        foreach (uint part in parts)
        {
            code.Add(part);
        }
        return code.ToHashCode();
    }

    public override string ToString() => string.Join('-', [string.Create(CultureInfo.InvariantCulture, $"S-1-{authority}"), .. parts.Select(part => part.ToString(CultureInfo.InvariantCulture))]);

    public static bool operator ==(SecurityIdentifier? left, SecurityIdentifier? right) => ReferenceEquals(left, right) || (left is not null && right is not null && left.authority == right.authority && left.parts.AsSpan().SequenceEqual(right.parts));

    public static bool operator !=(SecurityIdentifier? left, SecurityIdentifier? right) => !(left == right);
}
