using System.IO.Compression;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.UnitTests.Import;

/// <summary>A Rider install's built-in keymaps read under a custom keymap: a parent Passenger has no preset for still
/// names its own parent, an action the custom file does not list keeps the parent's shortcut, and a listed action
/// replaces it. A test names the install, so it never reads the person's.</summary>
public sealed class JetBrainsIdeKeymapsTests : IDisposable
{
    private readonly string ide = PathNames.Canonical(Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"jetbrains-ide-{Guid.NewGuid():N}")).FullName);
    private readonly string? keptIde = Environment.GetEnvironmentVariable(JetBrainsIdeKeymaps.Variable);
    private readonly string? keptJetbrains = Environment.GetEnvironmentVariable(JetBrainsKeymaps.Variable);

    public JetBrainsIdeKeymapsTests()
    {
        Environment.SetEnvironmentVariable(JetBrainsIdeKeymaps.Variable, ide);
        Environment.SetEnvironmentVariable(JetBrainsKeymaps.Variable, ide);
        WriteIde();
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(JetBrainsIdeKeymaps.Variable, keptIde);
        Environment.SetEnvironmentVariable(JetBrainsKeymaps.Variable, keptJetbrains);
        Directory.Delete(ide, recursive: true);
    }

    /// <summary>A custom keymap whose parent is ReSharper OSX takes Visual Studio OSX as the closest preset, and Build
    /// keeps the shortcut that parent gives it though the file does not list it.</summary>
    [Fact]
    public void A_custom_keymap_takes_its_built_in_parents_shortcuts_and_the_closest_preset()
    {
        IntelliJKeymap file = new("ReSharper copy", "ReSharper OSX",
            [new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"])], []);
        IntelliJKeymap resolved = JetBrainsIdeKeymaps.Resolved("Rider2026.3", file);
        Assert.Equal("Visual Studio OSX", resolved.BuiltInParents?["ReSharper OSX"]);
        Assert.Equal(["meta shift B"], ShortcutsOf(resolved, "BuildSolutionAction"));
        Assert.Equal(["meta alt shift F24"], ShortcutsOf(resolved, "GotoAction"));
        Assert.Equal(["meta F"], ShortcutsOf(resolved, "Find"));
    }

    /// <summary>An action the custom file lists replaces the built-in parent's shortcuts for it.</summary>
    [Fact]
    public void A_listed_action_replaces_the_built_in_parents_shortcuts()
    {
        IntelliJKeymap file = new("ReSharper copy", "ReSharper OSX",
            [new IntelliJKeymapAction("BuildSolutionAction", ["meta alt B"])], []);
        IntelliJKeymap resolved = JetBrainsIdeKeymaps.Resolved("Rider2026.3", file);
        Assert.Equal(["meta alt B"], ShortcutsOf(resolved, "BuildSolutionAction"));
    }

    private void WriteIde()
    {
        File.WriteAllText(Path.Combine(ide, "product-info.json"), """{"dataDirectoryName":"Rider2026.3"}""");
        string lib = Path.Combine(ide, "lib");
        Directory.CreateDirectory(lib);
        string jar = Path.Combine(lib, "platform.jar");
        using (ZipArchive zip = ZipFile.Open(jar, ZipArchiveMode.Create))
        {
            Write(zip, "keymaps/$default.xml", Keymap("$default", null, ("Find", "control F"), ("BuildSolutionAction", "control F9")));
            Write(zip, "keymaps/Mac OS X 10.5+.xml", Keymap("Mac OS X 10.5+", "$default"));
            Write(zip, "keymaps/Visual Studio OSX.xml", Keymap("Visual Studio OSX", "Mac OS X 10.5+"));
            Write(zip, "keymaps/ReSharper OSX.xml", Keymap("ReSharper OSX", "Visual Studio OSX"));
            Write(zip, "plugin.xml", """
                <idea-plugin>
                  <actions>
                    <action id="BuildSolutionAction">
                      <keyboard-shortcut keymap="Visual Studio OSX" first-keystroke="meta shift B" replace-all="true" />
                    </action>
                  </actions>
                </idea-plugin>
                """);
        }
    }

    private static void Write(ZipArchive zip, string name, string text)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name);
        using StreamWriter writer = new(entry.Open());
        writer.Write(text);
    }

    private static string Keymap(string name, string? parent, params (string Id, string Shortcut)[] actions)
    {
        string listed = string.Join("", actions.Select(a =>
            $"<action id=\"{a.Id}\"><keyboard-shortcut first-keystroke=\"{a.Shortcut}\" /></action>"));
        string takes = parent is null ? "" : $" parent=\"{parent}\"";
        return $"<keymap version=\"1\" name=\"{name}\"{takes}>{listed}</keymap>";
    }

    private static IReadOnlyList<string> ShortcutsOf(IntelliJKeymap keymap, string id) =>
        (keymap.Effective ?? keymap.Actions).Single(a => a.Id == id).Shortcuts;
}
