using Avalonia.Input;

namespace Passenger.Editor;

/// <summary>Avalonia's keys by where each is on a US keyboard: the editor's and the inspector's one table, linked into the
/// inspector, which can reference no project of the IDE's.</summary>
internal static class QwertyKeys
{
    /// <summary>Each key by its place, the first place for a key on two.</summary>
    public static Dictionary<Key, PhysicalKey> Places()
    {
        Dictionary<Key, PhysicalKey> keys = [];
        foreach (PhysicalKey physical in Enum.GetValues<PhysicalKey>())
        {
            if (physical != PhysicalKey.None)
            {
                keys.TryAdd(physical.ToQwertyKey(), physical);
            }
        }
        return keys;
    }
}
