using System.Globalization;
using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.UnitTests.Lsp;

/// <summary>The languages of Roslyn's server the build leaves out of roslyn/ are those no language Passenger carries has it
/// speak, by the rule it is started in a language by.</summary>
public sealed class ServerLocalesTests
{
    /// <summary>The cultures Roslyn's server carries words of, as its package lays them out.</summary>
    private static readonly string[] ServerCultures = ["cs", "de", "es", "fr", "it", "ja", "ko", "pl", "pt-BR", "ru", "tr", "zh-Hans", "zh-Hant"];

    [Fact]
    public void The_servers_languages_left_out_are_those_none_of_passengers_has_it_speak()
    {
        IReadOnlyList<CultureInfo> passengers = UiLanguage.CarriedBy(typeof(UiLanguage).Assembly);
        IReadOnlyList<string> left = ServerLocales.NeverSpoken(passengers, ServerCultures);

        Assert.Equal(["cs", "ko", "pl", "ru", "zh-Hant"], left);
        foreach (CultureInfo language in passengers)
        {
            string spoken = ServerLocales.Of(UiLanguage.Of(language.Name, passengers)!, ServerCultures);
            Assert.True(spoken == ServerLocales.English || !left.Contains(spoken),
                $"Passenger in {language.Name} starts the server in {spoken}, a language the build leaves out of roslyn/");
        }
    }
}
