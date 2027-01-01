namespace Passenger.Win32;

/// <summary>Something a picture's file says of it beside its pixels (PropertyItem): what, by its number, of which kind, and its bytes.</summary>
internal sealed record PictureProperty(uint Id, ushort Kind, byte[] Value)
{
    public const ushort Bytes = 1, Shorts = 3, Longs = 4;
}
