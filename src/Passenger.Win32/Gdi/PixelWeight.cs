using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What pixels weigh, which lie where .NET knows nothing of them: it is told, so that it collects those a program forgot to give back before they fill the memory.</summary>
internal static class PixelWeight
{
    private static readonly ConditionalWeakTable<SKBitmap, Weight> Told = [];
    private static long held;

    /// <summary>How many bytes of pixels .NET was told of that nobody gave back yet.</summary>
    public static long Held => Interlocked.Read(ref held);

    public static void Add(long bytes)
    {
        Interlocked.Add(ref held, bytes);
        GC.AddMemoryPressure(bytes);
    }

    public static void Lift(long bytes)
    {
        Interlocked.Add(ref held, -bytes);
        GC.RemoveMemoryPressure(bytes);
    }

    /// <summary>A picture whose weight is told from now on.</summary>
    public static SKBitmap Weighed(this SKBitmap picture)
    {
        // Below a page it weighs no more than what .NET keeps of it itself.
        const int Page = 4096;
        if (picture.ByteCount > Page && !Told.TryGetValue(picture, out _))
        {
            Told.Add(picture, new Weight(picture.ByteCount));
        }
        return picture;
    }

    /// <summary>Gives a picture's pixels back now.</summary>
    public static void Free(SKBitmap picture)
    {
        if (Told.TryGetValue(picture, out Weight? weight))
        {
            Told.Remove(picture);
            weight.Lift();
        }
        picture.Dispose();
    }

    private sealed class Weight
    {
        private long bytes;

        public Weight(long bytes)
        {
            this.bytes = bytes;
            Add(bytes);
        }

        ~Weight() => Lift();

        public void Lift()
        {
            if (Interlocked.Exchange(ref bytes, 0) is > 0 and long lifted)
            {
                PixelWeight.Lift(lifted);
                GC.SuppressFinalize(this);
            }
        }
    }
}

/// <summary>Memory a program writes a bitmap's rows into itself (CreateDIBSection): given back with that bitmap, or once nobody holds it.</summary>
internal sealed unsafe class OwnBits
{
    private readonly long length;
    private nint at;

    public OwnBits(int length)
    {
        this.length = length;
        at = (nint)NativeMemory.AllocZeroed((nuint)length);
        PixelWeight.Add(length);
    }

    ~OwnBits() => Free();

    public nint At => at;

    public void Free()
    {
        if (Interlocked.Exchange(ref at, 0) is not 0 and nint held)
        {
            NativeMemory.Free((void*)held);
            PixelWeight.Lift(length);
            GC.SuppressFinalize(this);
        }
    }
}
