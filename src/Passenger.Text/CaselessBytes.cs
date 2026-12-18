using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.Text;

/// <summary>An ASCII run looked for in bytes with each of its letters in either case, a vector of places at a time: a place
/// is a candidate only where the bytes at the run's first and last places both match, a letter's byte with its case bit
/// set matching only that letter in either case, and only a candidate is compared whole. The run is given with its letters
/// in lower case (<see cref="Lowered"/>).</summary>
internal static class CaselessBytes
{
    /// <summary>An ASCII run with its letters in lower case, as <see cref="IndexOf"/> takes it.</summary>
    public static byte[] Lowered(ReadOnlySpan<byte> ascii)
    {
        byte[] lowered = ascii.ToArray();
        for (int i = 0; i < lowered.Length; i++)
        {
            lowered[i] |= Fold(lowered[i]);
        }
        return lowered;
    }

    /// <summary>Where bytes first hold a run (ASCII, its letters lowered), each letter in either case; -1 for nowhere.</summary>
    public static int IndexOf(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> run)
    {
        int end = bytes.Length - run.Length;
        if (run.Length <= 1 || end < 0)
        {
            return run.Length == 0 ? 0 : end < 0 ? -1 : Fold(run[0]) == 0 ? bytes.IndexOf(run[0]) : bytes.IndexOfAny(run[0], (byte)(run[0] & ~0x20));
        }
        int at = 0;
        int found = Vector.IsHardwareAccelerated ? Vectored(bytes, run, ref at) : -1;
        if (found >= 0)
        {
            return found;
        }
        for (; at <= end; at++)
        {
            if (Ascii.EqualsIgnoreCase(bytes.Slice(at, run.Length), run))
            {
                return at;
            }
        }
        return -1;
    }

    /// <summary>The case bit where a byte is a letter's, which sets it to the lower case; 0 for any other.</summary>
    private static byte Fold(byte b) => char.IsAsciiLetter((char)b) ? (byte)0x20 : (byte)0;

    /// <summary>The run's first place a vector of places at a time, from <paramref name="at"/> while the bytes hold a
    /// vector's more after the run's length; -1 where none, <paramref name="at"/> left where those end.</summary>
    internal static int Vectored(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> run, ref int at)
    {
        int last = run.Length - 1;
        ref byte start = ref MemoryMarshal.GetReference(bytes);
        Vector<byte> first = new(run[0]);
        Vector<byte> final = new(run[last]);
        Vector<byte> firstFold = new(Fold(run[0]));
        Vector<byte> finalFold = new(Fold(run[last]));
        for (; at <= bytes.Length - last - Vector<byte>.Count; at += Vector<byte>.Count)
        {
            Vector<byte> heads = Vector.LoadUnsafe(ref start, (nuint)at) | firstFold;
            Vector<byte> tails = Vector.LoadUnsafe(ref start, (nuint)(at + last)) | finalFold;
            Vector<byte> hits = Vector.Equals(heads, first) & Vector.Equals(tails, final);
            if (hits == Vector<byte>.Zero)
            {
                continue;
            }
            for (int place = 0; place < Vector<byte>.Count; place++)
            {
                if (hits[place] != 0 && Ascii.EqualsIgnoreCase(bytes.Slice(at + place, run.Length), run))
                {
                    return at + place;
                }
            }
        }
        return -1;
    }
}
