using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>The SDK a folder's dotnet names (<see cref="Dotnet.SdkAsync"/>), where the folder is gone: deleted since it was
/// asked of, it starts no dotnet, which could only fail there or name the SDK of somewhere else, and is said gone.</summary>
public sealed class DotnetSdkTests
{
    [Fact]
    public async Task An_SDK_asked_of_a_folder_deleted_since_is_said_gone_and_no_dotnet_runs_for_it()
    {
        string gone = Path.Combine(Path.GetTempPath(), $"passenger-gone-{Guid.NewGuid():N}", "Hello");

        RefusedOperationException refused = await Assert.ThrowsAsync<RefusedOperationException>(() => Dotnet.SdkAsync(gone, TestContext.Current.CancellationToken));

        Assert.True(refused.Message == $"dotnet --version was not run in {gone}, which is not there",
            $"The SDK asked of a folder that is gone was refused as \"{refused.Message}\", not as the folder gone: a person reads why no SDK was named as a failure of .NET's");
    }
}
