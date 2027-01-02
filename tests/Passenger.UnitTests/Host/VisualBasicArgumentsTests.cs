using Passenger.Host;

namespace Passenger.UnitTests.Host;

/// <summary>A Visual Basic project's defines as MSBuild hands them over off Windows, read back as Vbc wrote them, so the
/// server's compilation has the project's My type and Hot Reload applies to it.</summary>
public sealed class VisualBasicArgumentsTests
{
    [Theory]
    [InlineData("/define:\"CONFIG=/\"Debug/\",DEBUG=-1,_MyType=/\"Empty/\"\"", "/define:\"CONFIG=\\\"Debug\\\",DEBUG=-1,_MyType=\\\"Empty\\\"\"")]
    [InlineData("-d:\"PATH=/\"/srv/data//\"\"", "-d:\"PATH=\\\"/srv/data/\\\"\"")]
    [InlineData("/out:obj/Debug/net10.0/Shop.dll", "/out:obj/Debug/net10.0/Shop.dll")]
    [InlineData("/imports:Microsoft.VisualBasic,System", "/imports:Microsoft.VisualBasic,System")]
    public void A_defines_quotes_are_read_back_as_Vbc_wrote_them_and_every_other_argument_as_it_is(string handed, string written) =>
        Assert.Equal([written], VisualBasicArguments.Unslashed([handed]));
}
