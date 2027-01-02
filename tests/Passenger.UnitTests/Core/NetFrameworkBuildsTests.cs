using System.Diagnostics;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What a start that runs MSBuild is given for .NET Framework's older projects, and what becomes of a file the
/// person's environment names there already.</summary>
public class NetFrameworkBuildsTests
{
    [Fact]
    public void A_start_is_given_each_file_and_keeps_the_one_its_environment_named()
    {
        string folder = Directory.CreateTempSubdirectory("netframework-").FullName;
        try
        {
            foreach ((_, string file, _) in NetFrameworkBuilds.Files)
            {
                File.WriteAllText(Path.Combine(folder, file), "<Project />");
            }
            (string property, string named, string theirs) = NetFrameworkBuilds.Files[^1];
            ProcessStartInfo start = Bare();
            start.Environment[property] = "/person/after.targets";
            NetFrameworkBuilds.Give(start, folder);
            Assert.All(NetFrameworkBuilds.Files, f => Assert.Equal(Path.Combine(folder, f.File), start.Environment[f.Property]));
            Assert.Equal("/person/after.targets", start.Environment[theirs]);
            Assert.False(start.Environment.ContainsKey(NetFrameworkBuilds.Files[0].Theirs), "A file nobody named was given to be read, so MSBuild's own default there is lost");

            // Given twice, or started by another Passenger, whose files read the person's already.
            start.Environment[property] = Path.Combine("/other", named);
            NetFrameworkBuilds.Give(start, folder);
            Assert.Equal(Path.Combine(folder, named), start.Environment[property]);
            Assert.Equal("/person/after.targets", start.Environment[theirs]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_passenger_that_carries_no_files_gives_none()
    {
        ProcessStartInfo start = Bare();
        NetFrameworkBuilds.Give(start, Path.Combine(Path.GetTempPath(), "no such folder"));
        Assert.All(NetFrameworkBuilds.Files, f => Assert.False(start.Environment.ContainsKey(f.Property)));
    }

    private static ProcessStartInfo Bare()
    {
        ProcessStartInfo start = new("dotnet");
        foreach ((string property, _, string theirs) in NetFrameworkBuilds.Files)
        {
            start.Environment.Remove(property);
            start.Environment.Remove(theirs);
        }
        return start;
    }
}
