using System.Reflection;
using Passenger.App.Web;
using Passenger.Languages;

namespace Passenger.Tests;

/// <summary>Each family of members Passenger grows (a served web language, an agent, a device's platform, a carried theme)
/// grows by one entry, which what follows from it is read from: a member written outside its entry, or a place an entry
/// cannot make held out of step with it, fails here, named.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class RegistrationRulesTests
{
    [Fact]
    public void Each_family_grows_by_one_entry() => Cases.All(
        ("a served web language is its Language entry, its kind and its WebServers entry", A_served_web_language_is_one_entry));

    /// <summary>Every server kind has one entry, each serving a service a Language entry names, no two the same; and no
    /// switch or list of kinds is written outside WebServers.cs, so a new server's facts are its entry's alone. Read from
    /// the code as written, comments passed over.</summary>
    private static void A_served_web_language_is_one_entry()
    {
        Assert.Equal(Enum.GetValues<WebServerKind>().Order(), WebServers.All.Select(server => server.Kind).Order());
        Assert.True(WebServers.All.Select(server => server.Service).Distinct().Count() == WebServers.All.Count,
            "Two web servers' entries serve one language service, so which a file of it opens in is their order's");
        Language[] languages = [.. typeof(Language).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == typeof(Language))
            .Select(field => (Language)field.GetValue(null)!)];
        foreach (WebServer server in WebServers.All)
        {
            Assert.True(languages.Any(language => language.Service == server.Service),
                $"{server.Name}'s entry serves {server.Service}, which no Language entry names, so no file opens in it");
            Assert.Same(server, WebServers.Of(server.Kind));
        }
        List<string> found = SourceFiles.Lines(@"WebServerKind\.\w+\s*(=>|or\b)|case\s+WebServerKind\.|\(WebServerKind\.\w+,[^)]*\)\s*=>",
            homes: ["src/Passenger.App/Web/WebServers.cs"]);
        Assert.True(found.Count == 0, "A web server's fact chosen by its kind outside its entry is one more place a new server must be written into, "
            + $"by hand and in step: give it to WebServer and set it in the server's entry in WebServers.All:\n{string.Join('\n', found)}");
    }
}
