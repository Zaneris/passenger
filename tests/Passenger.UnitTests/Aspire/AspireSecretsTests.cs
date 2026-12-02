using Passenger.App.Aspire;

namespace Passenger.UnitTests.Aspire;

/// <summary>An AppHost of another language's Aspire secrets are found under the id the aspire CLI keeps them under, which
/// Aspire 17.0.0's <c>aspire secret path</c> named for each spelling of one AppHost's path: on macOS and Linux whatever its
/// letter case or a <c>.</c> in it, on Windows whatever its drive letter's case or its separators.</summary>
public sealed class AspireSecretsTests
{
    [Fact]
    public void An_AppHosts_secrets_id_is_the_one_the_aspire_CLI_names_for_each_spelling_of_its_path() => Cases.Each<(string, string)>(
        OperatingSystem.IsWindows()
            ? [
                (@"C:\Shop\AppHost\apphost.mts", "aspire-7c88d61f2efeec7b2f425cee9f0b78a3"),
                (@"c:\shop\apphost\APPHOST.mts", "aspire-7c88d61f2efeec7b2f425cee9f0b78a3"),
                ("C:/Shop/AppHost/apphost.mts", "aspire-7c88d61f2efeec7b2f425cee9f0b78a3"),
                (@"C:\Shop\AppHost\.\apphost.mts", "aspire-7c88d61f2efeec7b2f425cee9f0b78a3"),
            ]
            : [
                ("/Users/Shared/Shop/AppHost/apphost.mts", "aspire-856e34ea07671b8c42b38d433b299598"),
                ("/Users/Shared/Shop/AppHost/./apphost.mts", "aspire-856e34ea07671b8c42b38d433b299598"),
                ("/Users/Shared/shop/apphost/APPHOST.mts", "aspire-856e34ea07671b8c42b38d433b299598"),
            ],
        row => Assert.True(AspireSecrets.IdOf(row.Item1) == row.Item2,
            $"{row.Item1} gave {AspireSecrets.IdOf(row.Item1)}, not the CLI's {row.Item2}, so a parameter set there is one the AppHost never reads"));
}
