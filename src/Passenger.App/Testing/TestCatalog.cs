using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Testing;

/// <summary>The tests a runner found, each told as the IDE's (<see cref="TestItem"/>) and kept by its id
/// (<see cref="TestItem.ById"/>) with what the runner runs it by (VSTest's test case, a Testing Platform node). An assembly looked at again replaces what it had; a
/// test it names twice by its id is told once; tests of one method that its runner names as the method (an MSTest data
/// row given a DisplayName) are each a row named as the runner shows it, two shown alike told apart by the order they came
/// in. Touched only by one discovery or run at a time, as the controller asks.</summary>
public sealed class TestCatalog<THandle>
    where THandle : class
{
    private readonly Dictionary<TestItem, THandle> handles = new(TestItem.ById);
    private readonly Dictionary<string, List<TestItem>> byAssembly = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> canonical = new(StringComparer.Ordinal);

    /// <summary>What runs a test told; null for one no look found.</summary>
    public THandle? Of(TestItem test) => handles.GetValueOrDefault(test);

    /// <summary>Tells what a look at some assemblies found, in place of what each had: every test with its assembly, its
    /// id, what it is told as and what runs it, in the order they came.</summary>
    public IReadOnlyList<TestItem> Tell<T>(IEnumerable<TestAssembly> looked, IEnumerable<(TestAssembly Assembly, T Test)> found, Func<T, string> id,
        Func<TestAssembly, T, TestItem> item, Func<TestAssembly, T, THandle> handle)
    {
        canonical.Clear();
        foreach (TestAssembly assembly in looked)
        {
            foreach (TestItem test in byAssembly.GetValueOrDefault(assembly.Path) ?? [])
            {
                handles.Remove(test);
            }
            byAssembly[assembly.Path] = [];
        }
        HashSet<(string, string)> ids = [];
        List<(TestAssembly Assembly, T Test, TestItem Made)> each = [];
        Dictionary<(string, string), int> ofMethod = [];
        foreach ((TestAssembly assembly, T test) in found)
        {
            if (ids.Add((assembly.Path, id(test))))
            {
                TestItem made = item(assembly, test);
                each.Add((assembly, test, made));
                ofMethod[(assembly.Path, made.Method)] = ofMethod.GetValueOrDefault((assembly.Path, made.Method)) + 1;
            }
        }
        List<TestItem> told = [];
        foreach ((TestAssembly assembly, T test, TestItem named) in each)
        {
            TestItem made = named.Row is null && ofMethod[(assembly.Path, named.Method)] > 1 ? named with { Row = TestItem.Shown(named.Method, named.DisplayName) } : named;
            string row = made.Row ?? made.DisplayName;
            for (int again = 2; handles.ContainsKey(made); again++)
            {
                made = made with { Row = string.Create(CultureInfo.InvariantCulture, $"{row} ({again})") };
            }
            handles[made] = handle(assembly, test);
            byAssembly[assembly.Path].Add(made);
            told.Add(made);
        }
        return told;
    }

    /// <summary>A path as a runner names it (as it was given, or as the PDB or the compiler had it), canonical as the
    /// tree's are; a share's or a device's as named, never asked.</summary>
    public string Canonical(string path)
    {
        if (!canonical.TryGetValue(path, out string? made))
        {
            canonical[path] = made = FoundPaths.Askable(path) ? PathNames.Canonical(path) : path;
        }
        return made;
    }
}
