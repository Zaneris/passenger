using System.IO.Compression;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.UnitTests.Import;

/// <summary>A Rider install's built-in keymaps read under a custom keymap: a parent Passenger has no preset for still
/// names its own parent, an action the custom file does not list keeps the parent's shortcut, a listed action replaces
/// it, a built-in keymap listing the same action more than once is read, and several reads at once share that one read.
/// A test names the install, so it never reads the person's.</summary>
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

    /// <summary>A built-in keymap that lists the same action more than once, as Rider's Mac keymap does, is read, the last
    /// listing kept, so importing a custom keymap over it can go on to ask what to keep.</summary>
    [Fact]
    public void A_built_in_keymap_listing_an_action_more_than_once_is_read_and_keeps_the_last_listing()
    {
        IntelliJKeymap file = new("IntelliJ copy", "Mac OS X 10.5+",
            [new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"])], []);
        IntelliJKeymap resolved = JetBrainsIdeKeymaps.Resolved("Rider2026.3", file);
        Assert.Equal(["control shift R"], ShortcutsOf(resolved, "RunClass"));
    }

    /// <summary>Several reads of the same install at once, as a second click on Import Keymap starts, each get the
    /// built-in parent's shortcuts.</summary>
    [Fact]
    public async Task Several_reads_of_the_same_install_at_once_each_get_the_built_in_parents_shortcuts()
    {
        IntelliJKeymap file = new("IntelliJ copy", "Mac OS X 10.5+",
            [new IntelliJKeymapAction("GotoAction", ["meta alt shift F24"])], []);
        Task<IntelliJKeymap>[] asks = [.. Enumerable.Range(0, 8).Select(_ => BackgroundWork.Run(() => JetBrainsIdeKeymaps.Resolved("Rider2026.3", file)))];
        IntelliJKeymap[] resolved = await Task.WhenAll(asks);
        Assert.All(resolved, keymap => Assert.Equal(["control shift R"], ShortcutsOf(keymap, "RunClass")));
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
            Write(zip, "keymaps/Mac OS X 10.5+.xml", """
                <keymap version="1" name="Mac OS X 10.5+" parent="$default">
                  <action id="RunClass" />
                  <action id="RunClass">
                    <keyboard-shortcut first-keystroke="control shift F10" />
                  </action>
                  <action id="RunClass">
                    <keyboard-shortcut first-keystroke="control shift R" />
                  </action>
                </keymap>
                """);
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
