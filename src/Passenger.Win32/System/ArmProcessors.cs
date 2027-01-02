namespace Passenger.Win32;

/// <summary>Arm's processors by the numbers each has for itself (MIDR_EL1, in Arm's manuals), as Linux tells no name of theirs: who made it, and which of Arm's own designs it is.</summary>
internal static class ArmProcessors
{
    private const int Arm = 0x41;

    private static readonly Dictionary<int, string> Makers = new()
    {
        [Arm] = "Arm", [0x42] = "Broadcom", [0x43] = "Cavium", [0x46] = "Fujitsu", [0x48] = "HiSilicon", [0x4E] = "NVIDIA", [0x50] = "Applied Micro", [0x51] = "Qualcomm", [0x53] = "Samsung", [0x56] = "Marvell", [0x61] = "Apple", [0x6D] = "Microsoft",
        [0xC0] = "Ampere",
    };

    private static readonly Dictionary<int, string> Designs = new()
    {
        [0xD03] = "Cortex-A53", [0xD04] = "Cortex-A35", [0xD05] = "Cortex-A55", [0xD07] = "Cortex-A57", [0xD08] = "Cortex-A72", [0xD09] = "Cortex-A73", [0xD0A] = "Cortex-A75", [0xD0B] = "Cortex-A76", [0xD0C] = "Neoverse N1", [0xD0D] = "Cortex-A77",
        [0xD40] = "Neoverse V1", [0xD41] = "Cortex-A78", [0xD44] = "Cortex-X1", [0xD46] = "Cortex-A510", [0xD47] = "Cortex-A710", [0xD48] = "Cortex-X2", [0xD49] = "Neoverse N2", [0xD4D] = "Cortex-A715", [0xD4E] = "Cortex-X3", [0xD4F] = "Neoverse V2",
    };

    public static string? Maker(int? maker) => maker is { } made ? Makers.GetValueOrDefault(made) : null;

    /// <summary>Its maker and its design, or its maker alone where the design is the maker's own; null for a maker nobody here knows.</summary>
    public static string? Name(int? maker, int? part) => maker is not { } made || !Makers.TryGetValue(made, out string? by) ? null
        : made == Arm && part is { } design && Designs.TryGetValue(design, out string? named) ? $"{by} {named}" : $"{by} processor";
}
