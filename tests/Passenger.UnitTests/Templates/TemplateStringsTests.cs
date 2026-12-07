using System.Globalization;
using Passenger.App.Templates;
using Passenger.Core;

namespace Passenger.UnitTests.Templates;

/// <summary>A template's words are read in the culture it carries nearest the language in force: the culture asked or a
/// parent of it, else a region's of the language reached (the SDK's templates carry pt-BR, never pt), and none for English.</summary>
public class TemplateStringsTests
{
    /// <summary>The cultures the SDK's own templates carry their words in.</summary>
    private static readonly string[] SdkCarries = ["cs", "de", "en", "es", "fr", "it", "ja", "ko", "pl", "pt-BR", "ru", "tr", "zh-Hans", "zh-Hant"];

    private static readonly IReadOnlyList<CultureInfo> Passengers = [.. new[] { "de", "es", "fr", "hi", "it", "ja", "pa", "pt", "zh-Hans" }.Select(CultureInfo.GetCultureInfo)];

    [Fact]
    public void A_templates_words_are_read_in_the_culture_it_carries_nearest_the_language_in_force() => Cases.Each<(string Asked, string? Read)>(
    [
        ("de", "de"),
        ("de-AT", "de"),
        ("ja", "ja"),
        ("zh-Hans", "zh-Hans"),
        ("pt", "pt-BR"),
        ("pt-PT", "pt-BR"),
        ("hi", null),
        ("en", null),
    ], row =>
    {
        UiLanguage language = UiLanguage.Of(row.Asked, Passengers) ?? throw new InvalidOperationException($"{row.Asked} reaches no language Passenger carries");
        string? read = TemplateStrings.Nearest(SdkCarries, language);
        Assert.True(read == row.Read, $"Passenger in {row.Asked} reads a template's words in {read ?? "its own English"}, where it carries {row.Read ?? "none nearer"}");
    });

    [Fact]
    public void A_templates_label_is_shown_without_its_access_key_as_written_or_as_a_translation_names_it_apart() => Cases.Each<(string Written, string Shown)>(
    [
        ("Do not use _top-level statements", "Do not use top-level statements"),
        ("_native-AOT-Veröffentlichung aktivieren", "native-AOT-Veröffentlichung aktivieren"),
        ("最上位レベルのステートメントを使用しない(_T)", "最上位レベルのステートメントを使用しない"),
        ("不使用顶级语句(_T)", "不使用顶级语句"),
        ("Use the__double underscore", "Use the_double underscore"),
    ], row => Assert.True(TemplateStrings.Plain(row.Written) == row.Shown,
        $"New Project shows the label {row.Written} as {TemplateStrings.Plain(row.Written)}, where a person reads {row.Shown}"));
}
