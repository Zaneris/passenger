using System.Collections;

namespace System.Security.Principal;

/// <summary>Several, in their order, which may be turned into another kind together.</summary>
public class IdentityReferenceCollection : ICollection<IdentityReference>
{
    private readonly List<IdentityReference> all;

    public IdentityReferenceCollection() => all = [];

    public IdentityReferenceCollection(int capacity) => all = new(capacity);

    public int Count => all.Count;

    bool ICollection<IdentityReference>.IsReadOnly => false;

    public IdentityReference this[int index]
    {
        get => all[index];
        set => all[index] = value ?? throw new ArgumentNullException(nameof(value));
    }

    public void Add(IdentityReference identity) => all.Add(identity ?? throw new ArgumentNullException(nameof(identity)));

    public void Clear() => all.Clear();

    public bool Contains(IdentityReference identity) => all.Contains(identity ?? throw new ArgumentNullException(nameof(identity)));

    public void CopyTo(IdentityReference[] array, int offset) => all.CopyTo(array, offset);

    public IEnumerator<IdentityReference> GetEnumerator() => all.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Remove(IdentityReference identity) => all.Remove(identity ?? throw new ArgumentNullException(nameof(identity)));

    public IdentityReferenceCollection Translate(Type targetType) => Translate(targetType, forceSuccess: false);

    /// <summary>Each as the other kind, one nobody has as it is, or all of those told in one refusal.</summary>
    public IdentityReferenceCollection Translate(Type targetType, bool forceSuccess)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        IdentityReferenceCollection made = new(Count), unmapped = [];
        foreach (IdentityReference each in all)
        {
            try
            {
                made.Add(each.Translate(targetType));
            }
            catch (IdentityNotMappedException)
            {
                made.Add(each);
                unmapped.Add(each);
            }
        }
        return forceSuccess && unmapped.Count > 0 ? throw new IdentityNotMappedException(unmapped) : made;
    }
}
