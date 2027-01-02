using System.Reflection;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>What a Windows Forms app gets less of off Windows is told to whoever runs it, whichever way it is written: nothing in the layer writes such a line where nobody
/// hears it.</summary>
[Collection(Hearing)]
public sealed class FailuresTests
{
    /// <summary>The classes that put a hearer of their own in the one place, in turn.</summary>
    public const string Hearing = "what is told";

    [Fact]
    public void Whatever_is_written_of_a_limit_is_heard()
    {
        (Action<string>? said, Func<string, bool>? toCaller, Action<string, Exception>? broke) = (Answers.Said, Answers.SaidToCaller, Failures.Broke);
        // What answers a question, as whose code threw, writes nothing.
        MethodInfo[] ways = [.. typeof(Failures).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(way => !way.IsSpecialName && way.ReturnType == typeof(void))];
        Assert.NotEmpty(ways);
        try
        {
            foreach (MethodInfo way in ways)
            {
                string mine = $"Asked{Guid.NewGuid():N}";
                int heard = 0;
                Answers.Said = told => heard += told.Contains(mine, StringComparison.Ordinal) ? 1 : 0;
                Answers.SaidToCaller = told =>
                {
                    Answers.Said(told);
                    return true;
                };
                Failures.Broke = (name, _) => Answers.Said(name);
                object?[] given = [.. way.GetParameters().Select(each => each.ParameterType == typeof(string) ? (object)mine : new InvalidOperationException())];
                way.Invoke(null, given);
                way.Invoke(null, given);
                Assert.True(heard == 1, $"what is written by {way.Name} is heard {heard} times and not once");
            }
        }
        finally
        {
            (Answers.Said, Answers.SaidToCaller, Failures.Broke) = (said, toCaller, broke);
        }
    }

    /// <summary>A place of its own to write lines to is how one goes unheard: what takes a text and is set from outside is the two that are heard, and where a panel was.</summary>
    [Fact]
    public void There_is_no_other_place_to_write_a_line_to()
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
        IEnumerable<string> takers = typeof(Answers).Assembly.GetTypes().SelectMany(type => type.GetProperties(All)).Where(each => each.CanWrite && each.PropertyType == typeof(Action<string>)).Select(each => $"{each.DeclaringType!.Name}.{each.Name}");
        Assert.Equal([$"{nameof(Answers)}.{nameof(Answers.PanelUsed)}", $"{nameof(Answers)}.{nameof(Answers.Said)}"], takers.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Each_is_told_once_and_no_more_than_so_many()
    {
        OnceEach told = new(most: 2);
        Assert.True(told.Takes("one"));
        Assert.False(told.Takes("one"), "the same is told twice");
        Assert.False(told.EndsNow());
        Assert.True(told.Takes("two"));
        Assert.True(told.EndsNow());
        Assert.False(told.EndsNow(), "that there is more is told twice");
        Assert.False(told.Takes("three"), "more is told than the most");
    }
}
