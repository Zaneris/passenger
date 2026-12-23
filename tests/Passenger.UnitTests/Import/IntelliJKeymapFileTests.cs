using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.UnitTests.Import;

/// <summary>A Rider or IntelliJ IDEA keymap file read as those IDEs write it: its name and parent, each action's shortcuts
/// in Passenger's notation, an action listed with none unbinding it, a later listing of the same action replacing the
/// earlier one, a shortcut Passenger has no notation for left unread, and a file that is no keymap refused.</summary>
public sealed class IntelliJKeymapFileTests
{
    private const string IntelliJCopy = """
        <keymap version="1" name="IntelliJ copy" parent="Mac OS X 10.5+">
          <action id="BuildWholeSolutionAction">
            <keyboard-shortcut first-keystroke="shift meta b" />
          </action>
          <action id="CommentByLineComment">
            <keyboard-shortcut first-keystroke="meta e" second-keystroke="c" />
          </action>
          <action id="EditorLineEnd">
            <keyboard-shortcut first-keystroke="meta right" />
            <keyboard-shortcut first-keystroke="end" />
          </action>
          <action id="GotoTypeDeclaration">
            <keyboard-shortcut first-keystroke="shift ctrl b" />
            <mouse-shortcut keystroke="shift meta button1" />
          </action>
          <action id="NextEditorTab" />
        </keymap>
        """;

    /// <summary>A custom keymap's name, parent and each listed action come through, shortcuts in Passenger's notation.</summary>
    [Fact]
    public void A_custom_keymap_lists_its_name_parent_and_each_actions_shortcuts_in_Passenger_notation()
    {
        IntelliJKeymap keymap = IntelliJKeymapFile.Read(IntelliJCopy);
        Assert.Equal("IntelliJ copy", keymap.Name);
        Assert.Equal("Mac OS X 10.5+", keymap.Parent);
        Assert.Equal(["meta shift B"], ShortcutsOf(keymap, "BuildWholeSolutionAction"));
        Assert.Equal(["meta E , C"], ShortcutsOf(keymap, "CommentByLineComment"));
        Assert.Equal(["meta RIGHT", "END"], ShortcutsOf(keymap, "EditorLineEnd"));
        Assert.Equal(["control shift B", "meta shift button1"], ShortcutsOf(keymap, "GotoTypeDeclaration"));
        Assert.Empty(ShortcutsOf(keymap, "NextEditorTab"));
        Assert.Empty(keymap.Unreadable);
    }

    /// <summary>A modifier's double tap and a mouse double click come through as Passenger writes them.</summary>
    [Fact]
    public void A_double_tap_and_a_mouse_double_click_come_through_as_Passenger_writes_them()
    {
        IntelliJKeymap keymap = IntelliJKeymapFile.Read("""
            <keymap version="1" name="Taps" parent="$default">
              <action id="GotoAction">
                <keyboard-gesture-shortcut modifier="dblClick" keystroke="shift shift" />
              </action>
              <action id="GotoDeclaration">
                <mouse-shortcut keystroke="alt button1 doubleClick" />
              </action>
            </keymap>
            """);
        Assert.Equal(["shift , shift"], ShortcutsOf(keymap, "GotoAction"));
        Assert.Equal(["alt button1 doubleClick"], ShortcutsOf(keymap, "GotoDeclaration"));
    }

    /// <summary>A later listing of the same action replaces the earlier one, as a shipped keymap writes it.</summary>
    [Fact]
    public void A_later_listing_of_the_same_action_replaces_the_earlier_one()
    {
        IntelliJKeymap keymap = IntelliJKeymapFile.Read("""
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
        Assert.Equal(["control shift R"], ShortcutsOf(keymap, "RunClass"));
        Assert.Single(keymap.Actions);
    }

    /// <summary>A shortcut Passenger has no notation for is left unread, the rest of the file still read.</summary>
    [Fact]
    public void A_shortcut_Passenger_has_no_notation_for_is_left_unread_and_the_rest_of_the_file_is_read()
    {
        IntelliJKeymap keymap = IntelliJKeymapFile.Read("""
            <keymap version="1" name="Odd" parent="$default">
              <action id="GotoAction">
                <keyboard-shortcut first-keystroke="meta a b" />
                <keyboard-shortcut first-keystroke="ctrl shift a" />
              </action>
            </keymap>
            """);
        Assert.Equal(["control shift A"], ShortcutsOf(keymap, "GotoAction"));
        Assert.Single(keymap.Unreadable);
    }

    /// <summary>A file that is no keymap, one with no name, and one past the size read are refused.</summary>
    [Fact]
    public void A_file_that_is_no_keymap_is_refused()
    {
        Assert.Equal(ImportWords.KeymapFileUnread, Assert.Throws<MalformedException>(() => IntelliJKeymapFile.Read("<html />")).Why);
        Assert.Equal(ImportWords.KeymapFileNoName, Assert.Throws<MalformedException>(() => IntelliJKeymapFile.Read("<keymap version=\"1\" />")).Why);
        Assert.Equal(ImportWords.KeymapFileTooLarge,
            Assert.Throws<MalformedException>(() => IntelliJKeymapFile.Read(new string('x', IntelliJKeymapFile.MostBytes + 1))).Why);
    }

    private static IReadOnlyList<string> ShortcutsOf(IntelliJKeymap keymap, string id) =>
        keymap.Actions.Single(a => a.Id == id).Shortcuts;
}
