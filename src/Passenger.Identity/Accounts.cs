using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Passenger.Win32;

namespace System.Security.Principal;

/// <summary>The people and groups this system has, as SIDs of this machine's and as names (<c>MACHINE\name</c>). An account's last number is its own here, doubled so that
/// people and groups never meet, past the thousand Windows keeps for itself; root is 500, the Administrator there.</summary>
internal static unsafe partial class Accounts
{
    private const uint First = 1000, Administrator = 500;

    /// <summary>What this program is told apart by where it takes the machine's id, so that no other can have the same number of it.</summary>
    private static readonly byte[] Purpose = "Passenger.Identity: this machine's SID, 1"u8.ToArray();

    private static readonly Lazy<SecurityIdentifier> Own = new(() => OfMachine(Machine.Identity() ?? Kept("/etc/machine-id") ?? Kept("/var/lib/dbus/machine-id") ?? Environment.MachineName));

    /// <summary>The machine's name before each account of its own.</summary>
    public static string MachineName => Environment.UserDomainName;

    /// <summary>The SID of a machine: its id is no program's to give away, so what is made of it is a hash with it as the key, from which nobody has it back.</summary>
    internal static SecurityIdentifier OfMachine(string id)
    {
        byte[] hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(id), Purpose);
        return new(WellKnown.Authority, [WellKnown.Machines, BitConverter.ToUInt32(hash, 0), BitConverter.ToUInt32(hash, 4), BitConverter.ToUInt32(hash, 8)]);
    }

    /// <summary>An id a system keeps in a file; null where it has none yet, as an image of one hasn't.</summary>
    private static string? Kept(string file)
    {
        const int Letters = 32;
        try
        {
            return File.ReadAllText(file).Trim() is { Length: Letters } id ? id : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static SecurityIdentifier OfPerson(uint user) => Own.Value.Below(user == 0 ? Administrator : unchecked(First + (user * 2)));

    public static SecurityIdentifier OfGroup(uint group) => Own.Value.Below(unchecked(First + (group * 2) + 1));

    /// <summary>Who runs this program, by the system's number.</summary>
    public static uint Person => EffectiveUser();

    /// <summary>The groups the person is in, the one they have from their account first.</summary>
    public static IReadOnlyList<uint> GroupsOfPerson()
    {
        const int Most = 1 << 16;
        uint own = EffectiveGroup();
        if (Entry(PersonBy(Person)) is not { } person)
        {
            return [own];
        }
        for (int room = 64; room <= Most; room *= 4)
        {
            uint[] groups = new uint[room];
            int count = room;
            fixed (uint* into = groups)
            {
                if (GroupsOf(person.Name, own, into, &count) >= 0)
                {
                    return [own, .. groups.Take(count).Where(group => group != own).Distinct()];
                }
            }
        }
        return [own];
    }

    /// <summary>A name's SID: one that is the same on every machine, a person's or a group's of this one; null for nobody's.</summary>
    public static SecurityIdentifier? SidOf(string name)
    {
        if (name.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                return new SecurityIdentifier(name);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
        if (WellKnown.SidOf(name) is { } known)
        {
            return known;
        }
        int parted = name.IndexOf('\\', StringComparison.Ordinal);
        if (parted >= 0 && !(name[..parted] is "." || name[..parted].Equals(MachineName, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        string own = name[(parted + 1)..];
        // A system that tells letter case apart has most names in small letters.
        foreach (string each in new[] { own, own.ToLowerInvariant() }.Distinct(StringComparer.Ordinal))
        {
            if (Entry(PersonNamed(each)) is { } person)
            {
                return OfPerson(person.Number);
            }
            if (Entry(GroupNamed(each)) is { } group)
            {
                return OfGroup(group.Number);
            }
        }
        return own.Equals(Environment.UserName, StringComparison.OrdinalIgnoreCase) ? OfPerson(Person) : null;
    }

    /// <summary>A SID's name; null for one that is nobody's here.</summary>
    public static string? NameOf(SecurityIdentifier sid)
    {
        if (WellKnown.NameOf(sid) is { } known)
        {
            return known;
        }
        if (sid.Account is not { } account || !sid.IsEqualDomainSid(Own.Value))
        {
            return null;
        }
        if (sid == OfPerson(Person))
        {
            return $"{MachineName}\\{Environment.UserName}";
        }
        bool isGroup = (account & 1) != 0;
        uint half = unchecked(account - First - (isGroup ? 1u : 0)) / 2;
        // Doubled, a number of the upper half came to the same as one of the lower.
        foreach (uint number in account == Administrator ? new[] { 0u } : [half, half | 0x8000_0000])
        {
            if (Entry(isGroup ? GroupBy(number) : PersonBy(number)) is { } found && (isGroup ? OfGroup(number) : OfPerson(number)) == sid)
            {
                return $"{MachineName}\\{found.Name}";
            }
        }
        return null;
    }

    private delegate int Asked(byte* into, byte* room, nuint length, byte** found);

    private static Asked PersonBy(uint number) => (into, room, length, found) => getpwuid_r(number, into, room, length, found);

    private static Asked GroupBy(uint number) => (into, room, length, found) => getgrgid_r(number, into, room, length, found);

    private static Asked PersonNamed(string name) => (into, room, length, found) => getpwnam_r(name, into, room, length, found);

    private static Asked GroupNamed(string name) => (into, room, length, found) => getgrnam_r(name, into, room, length, found);

    /// <summary>A person's or a group's entry: its name is what each begins with, its number the first after the two texts.</summary>
    private static (string Name, uint Number)? Entry(Asked asked)
    {
        const int Room = 256, NumberAt = 16, TooSmall = 34, Most = 1 << 20;
        byte* entry = stackalloc byte[Room];
        for (int length = 1 << 12; length <= Most; length *= 4)
        {
            byte[] texts = new byte[length];
            fixed (byte* into = texts)
            {
                byte* found = null;
                int ended = asked(entry, into, (nuint)length, &found);
                if (ended != TooSmall)
                {
                    return ended == 0 && found != null && Marshal.PtrToStringUTF8(*(nint*)found) is { } name ? (name, *(uint*)(found + NumberAt)) : null;
                }
            }
        }
        return null;
    }

    [LibraryImport("libc", EntryPoint = "geteuid")]
    private static partial uint EffectiveUser();

    [LibraryImport("libc", EntryPoint = "getegid")]
    private static partial uint EffectiveGroup();

    [LibraryImport("libc", EntryPoint = "getgrouplist", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int GroupsOf(string name, uint own, uint* into, int* count);

    [LibraryImport("libc")]
    private static partial int getpwuid_r(uint number, byte* into, byte* room, nuint length, byte** found);

    [LibraryImport("libc")]
    private static partial int getgrgid_r(uint number, byte* into, byte* room, nuint length, byte** found);

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int getpwnam_r(string name, byte* into, byte* room, nuint length, byte** found);

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int getgrnam_r(string name, byte* into, byte* room, nuint length, byte** found);
}
