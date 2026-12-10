using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>The SDK a folder's dotnet names (<see cref="Dotnet.SdkAsync"/>), where the folder is gone: deleted since it was
/// asked of, it starts no dotnet, which could only fail there or name the SDK of somewhere else, and is said gone. And the
/// switches of MSBuild's own a build's command line gives the SDK named, each only where that SDK takes it.</summary>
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

    [Fact]
    public void A_build_turns_the_terminal_logger_off_and_gives_a_program_MSBuilds_switches_only_on_an_SDK_that_takes_them() => Cases.Each<(string? sdk, bool terminalLogger, bool besideProgram)>(
    [
        ("3.1.426", false, false),
        ("7.0.410", false, false),
        ("8.0.100-rc.2.23502.2", false, false),
        ("8.0.100", true, false),
        ("10.0.113", true, false),
        ("10.0.400", true, true),
        (null, true, false),
        ("not a version", true, false),
    ], row =>
    {
        (string? sdk, bool terminalLogger, bool besideProgram) = row;

        Assert.True(Dotnet.TakesTerminalLoggerSwitch(sdk) == terminalLogger, terminalLogger
            ? $"The SDK {sdk ?? "unnamed"} was taken to refuse -tl:off, so its builds leave it out and one whose environment turns MSBuild's terminal logger on draws its animation in the Build window"
            : $"The SDK {sdk} was taken to know -tl:off, which its MSBuild refuses as an unknown switch (MSB1001), so a folder whose global.json pins it builds nothing");
        Assert.True(Dotnet.ProgramsTakeMSBuildSwitches(sdk) == besideProgram, besideProgram
            ? $"The SDK {sdk} was taken to read a file-based program as a project file beside MSBuild's switches, so a program's build there repeats MSBuild's summary"
            : $"The SDK {sdk ?? "unnamed"} was given MSBuild's switches beside a file-based program, which it reads as a project file (MSB4025), so the program builds nothing");
    });
}
