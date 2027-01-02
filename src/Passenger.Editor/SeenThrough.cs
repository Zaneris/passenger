using Avalonia.Media;

namespace Passenger.Editor;

/// <summary>A quiet colour chosen for one ground, made one that is as quiet, and as easy to see, on any other.</summary>
public static class SeenThrough
{
    /// <summary>The most see-through colour that looks as <paramref name="shown"/> does over <paramref name="ground"/>: over
    /// another ground it stands out from that one alike, where the solid colour may be nearly the ground's own. One that is
    /// see-through already, or the ground's own, is left as it is.</summary>
    public static Color Of(Color shown, Color ground)
    {
        if (shown.A < byte.MaxValue || ground.A < byte.MaxValue || shown == ground)
        {
            return shown;
        }
        double least = Math.Max(Share(shown.R, ground.R), Math.Max(Share(shown.G, ground.G), Share(shown.B, ground.B)));
        // Rounded up, as with less no channel's colour reaches what it is to look like.
        byte alpha = (byte)Math.Ceiling(least * byte.MaxValue);
        return Color.FromArgb(alpha, Channel(shown.R, ground.R), Channel(shown.G, ground.G), Channel(shown.B, ground.B));

        static double Share(byte to, byte from) =>
            to == from ? 0 : to > from ? (to - from) / (double)(byte.MaxValue - from) : (from - to) / (double)from;

        byte Channel(byte to, byte from) =>
            (byte)Math.Clamp(Math.Round((((to - from) * (double)byte.MaxValue) / alpha) + from), byte.MinValue, byte.MaxValue);
    }
}
