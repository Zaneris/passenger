using Passenger.Terminal;

namespace Passenger.UnitTests.Terminal;

/// <summary>The shells Settings offers for the terminal: those /etc/shells names that are there, comments and blank lines
/// passed over, each once in its order; and WSL's distributions as wsl.exe lists them, in UTF-16 or UTF-8, Docker
/// Desktop's own left out.</summary>
public class InstalledShellsTests
{
    [Fact]
    public void The_shells_offered_are_those_the_system_names_that_are_there() => Cases.All(
        ("etc shells names each shell there once in its order passing over comments and blank lines", () =>
        {
            string listed = "# List of acceptable shells\n\n/bin/bash\n/bin/zsh # the default\n/bin/gone\n/bin/bash\n  /usr/local/bin/fish  \n";
            HashSet<string> there = ["/bin/bash", "/bin/zsh", "/usr/local/bin/fish"];
            Assert.Equal(["/bin/bash", "/bin/zsh", "/usr/local/bin/fish"], InstalledShells.Listed(listed, there.Contains));
        }),
        ("wsl lists its distributions in UTF-16 or UTF-8 and docker desktops own are left out", () =>
        {
            Assert.Equal(["Ubuntu-24.04", "Debian"], InstalledShells.Distributions("U\0b\0u\0n\0t\0u\0-\02\04\0.\00\04\0\r\0\n\0D\0e\0b\0i\0a\0n\0\r\0\n\0"));
            Assert.Equal(["Ubuntu"], InstalledShells.Distributions("﻿Ubuntu\r\ndocker-desktop\r\ndocker-desktop-data\r\n"));
        }));
}
