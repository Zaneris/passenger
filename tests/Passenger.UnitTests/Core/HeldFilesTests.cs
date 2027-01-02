using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A file a connection of this process has open is read through a handle kept for the next reader, never closed, as that would drop the connection's lock.</summary>
public sealed class HeldFilesTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("held-").FullName;

    public HeldFilesTests() => Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' locks belong to a handle, so nothing is held there");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static string Read(string file)
    {
        using StreamReader reader = new(HeldFiles.OpenRead(file));
        return reader.ReadToEnd();
    }

    [Fact]
    public void However_often_a_held_file_is_read_as_many_handles_are_kept_as_read_at_once()
    {
        string file = Path.Combine(folder, "shop.db"), text = string.Concat(Enumerable.Repeat("0123456789", 2_000));
        File.WriteAllText(file, text);
        using (HeldFiles.Hold(file))
        {
            for (int i = 0; i < 1_000; i++)
            {
                // Each from its start, whole or left off in the middle.
                using (Stream part = HeldFiles.OpenRead(file))
                {
                    byte[] some = new byte[7_777];
                    part.ReadExactly(some);
                    Assert.Equal((byte)'0', some[0]);
                }
                Assert.Equal(text, Read(file));
            }
            Assert.Equal(1, HeldFiles.HandlesOn(file));

            using (Stream first = HeldFiles.OpenRead(file))
            using (Stream second = HeldFiles.OpenRead(file))
            {
                first.Seek(100, SeekOrigin.Begin);
                Assert.Equal(('0', '0'), ((char)second.ReadByte(), (char)first.ReadByte()));
                Assert.Equal('1', (char)second.ReadByte());
            }
            Assert.Equal(text, Read(file));
            Assert.Equal(2, HeldFiles.HandlesOn(file));
        }
        Assert.Equal((0, false), (HeldFiles.HandlesOn(file), HeldFiles.IsHeld(file)));
    }

    [Fact]
    public void A_file_put_in_the_place_of_a_held_one_is_the_one_read()
    {
        string file = Path.Combine(folder, "shop.db"), next = Path.Combine(folder, "next.db");
        File.WriteAllText(file, "first");
        using (HeldFiles.Hold(file))
        {
            Assert.Equal("first", Read(file));
            File.WriteAllText(next, "second");
            File.Move(next, file, overwrite: true);
            Assert.Equal("second", Read(file));
            File.Delete(file);
            Assert.Throws<FileNotFoundException>(() => Read(file));
            File.WriteAllText(file, "third");
            Assert.Equal("third", Read(file));
            Assert.Equal("third", Read(file));
            // One for each file there was: the connection may still have any of them open.
            Assert.Equal(3, HeldFiles.HandlesOn(file));
        }
    }

    [Fact]
    public void A_reader_from_before_the_connection_closes_nothing_under_it()
    {
        string file = Path.Combine(folder, "shop.db");
        File.WriteAllText(file, "text");
        Stream before = HeldFiles.OpenRead(file);
        IDisposable connection = HeldFiles.Hold(file);
        before.Dispose();
        Assert.Equal(1, HeldFiles.HandlesOn(file));
        Stream after = HeldFiles.OpenRead(file);
        connection.Dispose();
        // Its reader still has it, closed once that is done.
        Assert.True(HeldFiles.IsHeld(file));
        Assert.Equal('t', (char)after.ReadByte());
        after.Dispose();
        Assert.False(HeldFiles.IsHeld(file));
    }
}
