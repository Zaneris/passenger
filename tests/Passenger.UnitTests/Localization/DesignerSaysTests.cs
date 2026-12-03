using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using Passenger.Core;

namespace Passenger.UnitTests.Localization;

/// <summary>Every word Windows Forms' designer answers for a person to read (<see cref="DesignerSays"/>) is its key's in Core's
/// FormDesignerWords, which says it as the designer writes it in English, so the window says it in the person's language;
/// words the designer says as written stay so.</summary>
public sealed class DesignerSaysTests
{
    [Fact]
    public void Every_word_the_designer_answers_is_its_keys_in_the_windows_resources_which_say_it_as_the_designer_writes_it()
    {
        MemberInfo[] members = [.. typeof(DesignerSays).GetMembers(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m is PropertyInfo { PropertyType: var type } && type == typeof(DesignerSaid)
                || m is MethodInfo { IsSpecialName: false, ReturnType: var returned } && returned == typeof(DesignerSaid) && m.Name != nameof(DesignerSays.AsWritten))];
        ResourceSet english = new ResourceManager(typeof(FormDesignerWords)).GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        Assert.Equal([.. english.Cast<DictionaryEntry>().Select(e => (string)e.Key).Order(StringComparer.Ordinal)], [.. members.Select(m => m.Name).Order(StringComparer.Ordinal)]);
        foreach (MemberInfo member in members)
        {
            foreach (int count in (int[])[1, 3])
            {
                DesignerSaid said = member is PropertyInfo property ? (DesignerSaid)property.GetValue(null)!
                    : (DesignerSaid)((MethodInfo)member).Invoke(null, [.. ((MethodInfo)member).GetParameters().Select(p => p.ParameterType == typeof(int) ? (object)count : "Order")])!;
                Assert.False(said.Said.IsVerbatim, $"{member.Name} is said as the designer writes it, its key or arguments not FormDesignerWords.resx's");
                Assert.Equal(said.English, said.Said.English);
            }
        }
        Assert.True(DesignerSays.AsWritten("Object reference not set to an instance of an object.").Said.IsVerbatim, "Windows Forms' own words are said as it wrote them");
    }
}
