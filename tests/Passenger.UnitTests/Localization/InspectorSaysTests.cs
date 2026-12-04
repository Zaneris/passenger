using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using Passenger.App.LiveTree;
using Passenger.Inspector;

namespace Passenger.UnitTests.Localization;

/// <summary>Every word an app's inspector answers for a person to read in the Live Visual Tree (<see cref="InspectorSays"/>)
/// is its key's in the App's InspectorWords, which says it as the inspector writes it in English, so the window says it in
/// the person's language: a value's source and a style's kind by their own names, the rest by the member's; words an
/// inspector says as written stay so.</summary>
public sealed class InspectorSaysTests
{
    [Fact]
    public void Every_word_an_inspector_answers_is_its_keys_in_the_windows_resources_which_say_it_as_the_inspector_writes_it()
    {
        string[] mapping = [nameof(InspectorSays.AsWritten), nameof(InspectorSays.Source), nameof(InspectorSays.Kind), nameof(InspectorSays.Giver)];
        MemberInfo[] members = [.. typeof(InspectorSays).GetMembers(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m is PropertyInfo { PropertyType: var type } && type == typeof(InspectorSaid)
                || m is MethodInfo { IsSpecialName: false, ReturnType: var returned } && returned == typeof(InspectorSaid) && !mapping.Contains(m.Name))];
        string[] sources = Constants(typeof(ValueSources));
        string[] kinds = Constants(typeof(StyleKinds));
        ResourceSet english = new ResourceManager(typeof(InspectorWords)).GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        Assert.Equal([.. english.Cast<DictionaryEntry>().Select(e => (string)e.Key).Order(StringComparer.Ordinal)],
            [.. members.Select(m => m.Name).Concat(sources).Concat(kinds).Distinct().Order(StringComparer.Ordinal)]);
        List<(string Name, InspectorSaid Said)> said = [.. sources.Select(s => (s, InspectorSays.Source(s))), .. kinds.Select(k => (k, InspectorSays.Kind(k))),
            .. sources.Append("Order").Select(s => ($"{nameof(InspectorSays.Giver)}({s})", InspectorSays.Giver(s)))];
        foreach (MemberInfo member in members)
        {
            foreach (int count in (int[])[1, 3])
            {
                said.Add((member.Name, member is PropertyInfo property ? (InspectorSaid)property.GetValue(null)!
                    : (InspectorSaid)((MethodInfo)member).Invoke(null, [.. ((MethodInfo)member).GetParameters().Select(p => p.ParameterType == typeof(int) ? count
                        : p.ParameterType == typeof(InspectorSaid) ? InspectorSays.ItsTemplatedParent("Button#Save") : (object)"Order")])!));
            }
        }
        foreach ((string name, InspectorSaid words) in said)
        {
            Assert.False(words.Said.IsVerbatim, $"{name} is said as the inspector writes it, its key or arguments not InspectorWords.resx's");
            Assert.Equal(words.English, words.Said.English);
        }
        Assert.True(InspectorSays.AsWritten("Application.Styles").Said.IsVerbatim, "A selector or a framework's own words are said as written");
    }

    /// <summary>The names a class of the wire's constants gives, each a key of the words it names.</summary>
    private static string[] Constants(Type holder) =>
        [.. holder.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)];
}
