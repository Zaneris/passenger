using Passenger.App.Updates;

namespace Passenger.UnitTests.Updates;

/// <summary>How a Linux install for everyone this user cannot write is put in place as root, from what an update's
/// readying found: sudo where it asks for no password, pkexec only where polkit answers that it would ask, else the
/// command the person runs; each row a place Passenger is installed in (#3081).</summary>
public sealed class RootInstallsTests
{
    [Fact]
    public void An_install_for_everyone_goes_through_sudo_where_it_asks_nothing_and_pkexec_only_where_polkit_can_ask() =>
        Cases.Each<(string Place, bool Sudo, bool Pkexec, bool Desktop, int? Polkit, RootInstall Way)>(
        [
            ("a distrobox, its sudo asking no password and its pkexec no polkit daemon", true, true, true, 126, RootInstall.Sudo),
            ("a desktop whose polkit would ask for a password", false, true, true, RootInstalls.Challenge, RootInstall.Pkexec),
            ("a container whose pkexec reaches no polkit daemon", false, true, true, 126, RootInstall.ByHand),
            ("a desktop whose polkit refuses this user", false, true, true, 1, RootInstall.ByHand),
            ("a session with no desktop to show pkexec's question", false, true, false, null, RootInstall.ByHand),
        ],
        row => Assert.Equal(row.Way, RootInstalls.Of(row.Sudo, row.Pkexec, row.Desktop, row.Polkit)),
        row => row.Place);
}
