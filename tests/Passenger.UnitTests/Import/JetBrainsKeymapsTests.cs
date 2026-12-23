using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.UnitTests.Import;

/// <summary>Rider's and IntelliJ IDEA's custom keymaps found under a JetBrains folder: each product's keymaps listed, a
/// settingsSync copy passed over, the active one marked, a custom parent followed through a sibling file, and a picked
/// file read even outside that folder.</summary>
public sealed class JetBrainsKeymapsTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"jetbrains-keymaps-{Guid.NewGuid():N}")).FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>Rider's and IntelliJ IDEA's keymaps are found; another product's and a settingsSync copy are not.</summary>
    [Fact]
    public void Rider_and_IntelliJ_keymaps_are_found_and_another_products_and_a_settingsSync_copy_are_not()
    {
        WriteKeymap("Rider2026.3", "keymaps", "IntelliJ copy.xml", "IntelliJ copy", "Mac OS X 10.5+", "GotoAction");
        WriteKeymap("IntelliJIdea2026.3", "keymaps", "Mine.xml", "Mine", "$default", "GotoAction");
        WriteKeymap("PyCharm2026.3", "keymaps", "Py.xml", "Py", "$default", "GotoAction");
        WriteKeymap("Rider2026.3", Path.Combine("settingsSync", "keymaps"), "IntelliJ copy.xml", "IntelliJ copy", "Mac OS X 10.5+", "GotoAction");
        IReadOnlyList<FoundKeymap> found = JetBrainsKeymaps.Found(root);
        Assert.Equal(["IntelliJ copy", "Mine"], found.Select(k => k.Keymap.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(found, k => k.Product.StartsWith("PyCharm", StringComparison.OrdinalIgnoreCase));
        Assert.All(found, k => Assert.DoesNotContain("settingsSync", k.Path, StringComparison.Ordinal));
    }

    /// <summary>The keymap a product has active is marked.</summary>
    [Fact]
    public void The_keymap_a_product_has_active_is_marked()
    {
        WriteKeymap("Rider2026.3", "keymaps", "IntelliJ copy.xml", "IntelliJ copy", "Mac OS X 10.5+", "GotoAction");
        WriteKeymap("Rider2026.3", "keymaps", "Visual Studio copy.xml", "Visual Studio copy", "Visual Studio OSX", "GotoAction");
        WriteActive("Rider2026.3", "mac", "IntelliJ copy");
        IReadOnlyList<FoundKeymap> found = JetBrainsKeymaps.Found(root);
        Assert.True(found.Single(k => k.Keymap.Name == "IntelliJ copy").Active,
            "The keymap Rider has active was not marked");
        Assert.False(found.Single(k => k.Keymap.Name == "Visual Studio copy").Active,
            "A keymap Rider does not have active was marked");
    }

    /// <summary>A custom parent is followed through a sibling file, its listed changes under the child's.</summary>
    [Fact]
    public void A_custom_parent_is_followed_through_a_sibling_file()
    {
        WriteKeymap("Rider2026.3", "keymaps", "Base.xml", "Base", "Mac OS X 10.5+", "GotoAction", "meta shift A");
        WriteKeymap("Rider2026.3", "keymaps", "Child.xml", "Child", "Base", "SaveAll", "meta S");
        FoundKeymap child = JetBrainsKeymaps.Found(root).Single(k => k.Keymap.Name == "Child");
        Assert.Equal("Mac OS X 10.5+", child.Keymap.Parent);
        Assert.Equal(["meta shift A"], ShortcutsOf(child.Keymap, "GotoAction"));
        Assert.Equal(["meta S"], ShortcutsOf(child.Keymap, "SaveAll"));
    }

    /// <summary>A custom parent with no sibling file stays the parent, so the import asks which preset to put it over.</summary>
    [Fact]
    public void A_custom_parent_with_no_sibling_file_stays_the_parent()
    {
        WriteKeymap("Rider2026.3", "keymaps", "Child.xml", "Child", "Missing", "GotoAction");
        FoundKeymap child = JetBrainsKeymaps.Found(root).Single();
        Assert.Equal("Missing", child.Keymap.Parent);
    }

    /// <summary>A picked file is read even outside the JetBrains folder, its custom parent followed in the same folder.</summary>
    [Fact]
    public void A_picked_file_is_read_even_outside_the_JetBrains_folder()
    {
        string folder = Path.Combine(root, "picked");
        Directory.CreateDirectory(folder);
        WriteFile(Path.Combine(folder, "Base.xml"), KeymapXml("Base", "$default", "GotoAction", "meta shift A"));
        string child = Path.Combine(folder, "Child.xml");
        WriteFile(child, KeymapXml("Child", "Base", "SaveAll", "meta S"));
        IntelliJKeymap keymap = JetBrainsKeymaps.Read(child);
        Assert.Equal("Child", keymap.Name);
        Assert.Equal("$default", keymap.Parent);
        Assert.Equal(["meta shift A"], ShortcutsOf(keymap, "GotoAction"));
        Assert.Equal(["meta S"], ShortcutsOf(keymap, "SaveAll"));
    }

    /// <summary>A picked file that is no keymap is refused.</summary>
    [Fact]
    public void A_picked_file_that_is_no_keymap_is_refused()
    {
        string path = Path.Combine(root, "notes.xml");
        WriteFile(path, "<html />");
        Assert.Equal(ImportWords.KeymapFileUnread, Assert.Throws<MalformedException>(() => JetBrainsKeymaps.Read(path)).Why);
    }

    private void WriteKeymap(string product, string under, string file, string name, string parent, string action, string? shortcut = "meta A")
    {
        string folder = Path.Combine(root, product, under);
        Directory.CreateDirectory(folder);
        WriteFile(Path.Combine(folder, file), KeymapXml(name, parent, action, shortcut));
    }

    private void WriteActive(string product, string place, string name)
    {
        string folder = Path.Combine(root, product, "options", place);
        Directory.CreateDirectory(folder);
        WriteFile(Path.Combine(folder, "keymap.xml"), $"""
            <application>
              <component name="KeymapManager">
                <active_keymap name="{name}" />
              </component>
            </application>
            """);
    }

    private static void WriteFile(string path, string text) => File.WriteAllText(path, text);

    private static string KeymapXml(string name, string parent, string action, string? shortcut) => shortcut is null
        ? $"""<keymap version="1" name="{name}" parent="{parent}"><action id="{action}" /></keymap>"""
        : $"""
            <keymap version="1" name="{name}" parent="{parent}">
              <action id="{action}">
                <keyboard-shortcut first-keystroke="{shortcut}" />
              </action>
            </keymap>
            """;

    private static IReadOnlyList<string> ShortcutsOf(IntelliJKeymap keymap, string id) =>
        keymap.Actions.Single(a => a.Id == id).Shortcuts;
}
