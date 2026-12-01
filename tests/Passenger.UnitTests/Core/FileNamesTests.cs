using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A name Passenger keeps on disk from a hash (Local History's stored texts, a container's owner) is the same in every
/// process and version, or what was kept under it is lost.</summary>
public class FileNamesTests
{
    [Fact]
    public void A_hash_name_is_the_first_digits_of_the_SHA256_of_a_text_or_its_bytes()
    {
        const string Abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        Assert.True(FileNames.Hash("abc", 64) == Abc, $"A text's name is {FileNames.Hash("abc", 64)}, so the containers labelled before by it are no longer found");
        Assert.True(FileNames.Hash("abc"u8, 32) == Abc[..32], $"A file's content is named {FileNames.Hash("abc"u8, 32)}, so Local History's kept texts are no longer found");
    }
}
