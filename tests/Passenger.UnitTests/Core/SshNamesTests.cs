using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What ssh is given as a host and a user, told from what a shell or ssh would take for more.</summary>
public sealed class SshNamesTests
{
    [Fact]
    public void A_host_is_a_name_an_address_or_an_alias() => Cases.Each(
        ((string Host, bool Is)[])
        [
            ("bastion.example.com", true), ("bastion_1", true), ("10.0.0.8", true), ("::1", true), ("fe80::1", true), ("work/db", true), ("bücher.example", true),
            ("", false), ("-oProxyCommand=x", false), ("/etc/passwd", false), ("a b", false), ("a;b", false), ("$(b)", false), ("`b`", false), ("a|b", false), ("a&b", false),
            ("a\nb", false), ("a%hb", false), ("'a'", false), ("ann@bastion", false), ("a\\b", false), ("a>b", false),
        ],
        row => Assert.Equal(row.Is, SshNames.IsHost(row.Host)));

    [Fact]
    public void A_user_is_a_name_with_its_domain() => Cases.Each(
        ((string User, bool Is)[])
        [
            ("ann", true), ("ann.lee", true), ("CORP\\ann lee", true), ("ann@corp.example", true), ("BUILD01$", true),
            ("", false), ("-l", false), ("$(b)", false), ("a;b", false), ("a`b`", false), ("a\nb", false), ("a$b", false), ("a\"b", false),
        ],
        row => Assert.Equal(row.Is, SshNames.IsUser(row.User)));
}
