using Passenger.Core;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>The registry a person's Windows Forms apps share off Windows, as it is kept in files (src/Passenger.Win32's RegistryFiles and RegistryText).</summary>
public sealed class RegistryFilesTests : IDisposable
{
    private const string Above = @"HKEY_CURRENT_USER\Software\", Makers = "Software";

    private readonly string folder = Directory.CreateTempSubdirectory("registry-").FullName;
    private readonly List<string> said = [];

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private RegistryFiles Program() => new(folder, said.Add);

    private string FileOf(string maker) => Path.Combine(folder, Makers, maker + ".reg");

    private static bool Put(RegistryFiles program, string[] path, string name, string text) => program.Change(path, key =>
    {
        key.Put(RegistryValue.Of(name, text));
        return true;
    });

    private static string? Text(RegistryFiles program, string[] path, string name) =>
        program.Read(path, key => key?.Values.Find(value => value.IsNamed(name)) is { } found ? System.Text.Encoding.Unicode.GetString(found.Bytes).TrimEnd('\0') : null);

    [Fact]
    public void Any_key_reads_from_its_text_as_it_was_written()
    {
        string[] words = ["", "a", @"C:\a folder\x", "\"quoted\"", "Grüße 你好 😀", "two\r\nlines", "a\0b", ";no remark", "[no key]", "=", "@", " ends with a space "];
        string[] names = ["a", "B", "a b", "[x]", "]", "\"q\"", "你好", ";x", "@", "a=b"];
        Random random = new(7);
        for (int round = 0; round < 300; round++)
        {
            RegistryNode made = Made(0);
            string text = RegistryText.Written(Above + made.Name, made);
            Assert.Equal(Shown(made), Shown(RegistryText.Read(text, Above)));
            Assert.Equal(Shown(made), Shown(RegistryText.Read(text.Replace("\n", "\r\n", StringComparison.Ordinal), Above)));
        }

        RegistryNode Made(int depth)
        {
            RegistryNode key = new(names[random.Next(names.Length)]);
            for (int i = random.Next(5); i > 0; i--)
            {
                byte[] bytes = new byte[random.Next(9)];
                random.NextBytes(bytes);
                string name = random.Next(4) == 0 ? string.Empty : names[random.Next(names.Length)];
                key.Put(random.Next(3) switch { 0 => RegistryValue.Of(name, words[random.Next(words.Length)]), 1 => RegistryValue.Of(name, random.Next(int.MinValue, int.MaxValue)), _ => new RegistryValue(name, random.Next(12), bytes) });
            }
            for (int i = random.Next(depth < 3 ? 4 : 1); i > 0; i--)
            {
                RegistryNode below = Made(depth + 1);
                key.Below[below.Name] = below;
            }
            return key;
        }

        static string Shown(RegistryNode key) => $"{key.Name}({string.Join(',', key.Values.Select(value => $"{value.Name}:{value.Kind}:{Convert.ToHexString(value.Bytes)}"))})[{string.Join(' ', key.Below.Values.Select(Shown))}]";
    }

    [Fact]
    public void A_text_that_is_no_registry_files_is_refused_whole() => Cases.All(new[]
    {
        "", "something else", "\n[K]", "\n[HKEY_CURRENT_USER\\Software]", "\n\"a\"=\"before any key\"", $"\n[{Above}K]\nwords", $"\n[{Above}K]\n\"a\"=\"no end", $"\n[{Above}K]\n\"a\"=\"b\" more", $"\n[{Above}K]\n\"a\"=dword:xyz",
        $"\n[{Above}K]\n\"a\"=hex:1,zz", $"\n[{Above}K]\n\"a\"=hex(:01", $"\n[{Above}K]\n\"a\" \"b\"", $"\n[{Above}K]\n[{Above}Other]", $"\n[{Above}K\\\\L]", $"\n[-{Above}K]",
    }.Select(text => (text, (Action)(() => Assert.Throws<FormatException>(() => RegistryText.Read(text.StartsWith('\n') ? "Windows Registry Editor Version 5.00\n" + text : text, Above))))).ToArray());

    [Fact]
    public void What_one_program_writes_another_reads_and_neither_loses_the_others()
    {
        const int Each = 40;
        (RegistryFiles one, RegistryFiles other) = (Program(), Program());
        Assert.True(one.Make([Makers, "Maker", "App"], isPassing: false));
        Assert.False(other.Make([Makers, "MAKER", "app"], isPassing: false), "a key is there whatever the case of its letters");
        ApartScheduler.ForEach("registry program", [(Program: one, Name: "one"), (Program: other, Name: "other")], 2, TestContext.Current.CancellationToken, each => Fill(each.Program, each.Name));
        foreach (RegistryFiles program in new[] { one, other, Program() })
        {
            Assert.Equal(2 * Each, program.Read([Makers, "Maker", "App"], key => key!.Values.Count));
        }
        Assert.True(other.Remove([Makers, "Maker"]));
        Assert.Null(one.Read([Makers, "Maker", "App"], key => key));
        Assert.Empty(Directory.GetFiles(Path.Combine(folder, Makers)));

        static void Fill(RegistryFiles program, string name)
        {
            for (int i = 0; i < Each; i++)
            {
                Assert.True(Put(program, [Makers, "Maker", "App"], $"{name}{i}", "x"));
            }
        }
    }

    [Fact]
    public void A_file_that_cant_be_read_is_put_aside_and_costs_no_other_maker_anything()
    {
        const string Wrong = "Windows Registry Editor Version 5.00\n\n[HKEY_CURRENT_USER\\Software\\Broken]\n\"kept\"=\"a word\"\nno line of its\n";
        RegistryFiles program = Program();
        foreach (string maker in new[] { "Broken", "Whole" })
        {
            program.Make([Makers, maker], isPassing: false);
            Put(program, [Makers, maker], "kept", "a word");
        }
        File.WriteAllText(FileOf("Broken"), Wrong);
        Assert.Null(Text(program, [Makers, "Broken"], "kept"));
        Assert.Equal(["Whole"], program.Read([Makers], key => key!.Below.Keys.ToArray()));
        Assert.Equal("a word", Text(program, [Makers, "Whole"], "kept"));
        Assert.Contains(FileOf("Broken"), Assert.Single(said), StringComparison.Ordinal);

        // What the program writes then goes in a new file, and the old one is as it was.
        program.Make([Makers, "Broken"], isPassing: false);
        Assert.Equal(Wrong, File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(folder, Makers), "*.unread*"))));
        Assert.True(File.Exists(FileOf("Broken")));
    }

    [Fact]
    public void A_maker_of_any_name_has_a_file_and_is_listed_by_it()
    {
        string[] makers = ["a/b", "..", ".hidden", "a:b", "50%", "ends.", "你好", new string('n', 255), new string('你', 255), "Mu\u0308ller", "M\u00FCller"];
        RegistryFiles program = Program();
        foreach (string maker in makers)
        {
            Assert.True(program.Make([Makers, maker], isPassing: false), $"{maker} is taken for another");
            Assert.True(Put(program, [Makers, maker], "name", maker));
        }
        Assert.Equal(makers.Order(StringComparer.OrdinalIgnoreCase), Program().Read([Makers], key => key!.Below.Keys.ToArray()));
        Assert.All(makers, maker => Assert.Equal(maker, Text(Program(), [Makers, maker], "name")));
    }

    [Fact]
    public void A_key_kept_until_the_program_ends_is_in_no_file_and_outlasts_what_another_writes()
    {
        (RegistryFiles program, RegistryFiles other) = (Program(), Program());
        program.Make([Makers, "Maker", "Lasting"], isPassing: false);
        program.Make([Makers, "Maker", "Passing"], isPassing: true);
        Put(program, [Makers, "Maker", "Passing"], "a", "b");
        Assert.Throws<InvalidOperationException>(() => program.Make([Makers, "Maker", "Passing", "Lasting"], isPassing: false));
        Put(other, [Makers, "Maker", "Lasting"], "c", "d");
        Assert.Equal("d", Text(program, [Makers, "Maker", "Lasting"], "c"));
        Assert.Equal("b", Text(program, [Makers, "Maker", "Passing"], "a"));
        Assert.DoesNotContain("Passing", File.ReadAllText(FileOf("Maker")), StringComparison.Ordinal);
    }
}
