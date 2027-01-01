extern alias FormsBuild;
using System.Buffers.Binary;
using System.Xml.Linq;
using FormsBuild::Passenger.WindowsForms.Build;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.UnitTests.Core;
using Passenger.Win32;
using SkiaSharp;

namespace Passenger.UnitTests.Forms;

/// <summary>What a published Windows Forms app is given beside its files for a Mac's Finder or a Linux desktop to show it by, of what its assembly and its icon say.</summary>
public sealed class GivenAppsTests
{
    private readonly string folder = Directory.CreateTempSubdirectory("given-").FullName;

    [Theory]
    [InlineData("""AssemblyTitle("Shop  Till"), AssemblyCompany("Córner & Sons"), AssemblyDescription("Sells\nthings"), AssemblyInformationalVersion("2.3.1-beta+5f3e"), AssemblyFileVersion("9.9.9.9")""", "Shop Till", "corner-sons.till.app", "2.3.1", "Sells things")]
    [InlineData("""AssemblyTitle(""), AssemblyCompany(""), AssemblyDescription("Package Description"), AssemblyFileVersion("1.2.0.5")""", "Till.App", "till.app", "1.2.0", "")]
    [InlineData("""AssemblyTitle("In/Out: \"now\""), AssemblyCompany("Till.App"), AssemblyVersion("4.5.0.1")""", "In/Out: \"now\"", "till.app", "4.5.0", "")]
    public void An_app_is_known_by_what_its_assembly_says_whoever_wrote_it_there(string says, string name, string identifier, string version, string about)
    {
        AppFacts app = Facts(says);
        Assert.Equal(("Till.App", name, identifier, version, about), (app.Program, app.Name, app.Identifier, app.Version, app.About));
        Assert.DoesNotContain(app.FileName, each => "/\\:*?\"<>|".Contains(each, StringComparison.Ordinal));
    }

    /// <summary>Two apps whose names and makers are in another script than Latin are still two, and each the same in every version; one in Latin letters is called as it always was (#4090).</summary>
    [Fact]
    public void Apps_are_told_apart_whatever_script_their_names_are_in()
    {
        static string Called(string company, string program) => new AppFacts(program, program, company, "", "", "1.0.0").Identifier;
        (string Company, string Program)[] others = [("", "Склад"), ("", "Касса"), ("", "Склад2"), ("", "Касса2"), ("Ромашка", "Till"), ("Василёк", "Till"), ("Ромашка", "Склад"), ("", "在庫"), ("", "재고"), ("", "ＳＨＯＰ"), ("", "ＢＡＮＫ"), ("", "Αποθήκη"), ("", "Shop在庫"), ("", "Shop재고"), ("", "𠮷野家")];
        string[] called = [.. others.Select(app => Called(app.Company, app.Program))];
        Assert.Equal(others.Length, called.Distinct(StringComparer.Ordinal).Count());
        Assert.All(called, each => Assert.Matches("^[a-z0-9]+([.-][a-z0-9]+)*$", each));
        // Kept by who installed it: another sum would put the next version beside this one. A name's accents written apart are the same name.
        Assert.Equal("app-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("Склад"u8)[..4]), Called("", "Склад"));
        Assert.Equal(Called("", "Василёк"), Called("", "Василёк".Normalize(System.Text.NormalizationForm.FormD)));
        Assert.Equal(Called("", "Склад"), Called("Склад", "Склад"));
        Assert.Equal(["till", "strasse-o.lager", "cafe", "nho", "app"], [Called("", "Till"), Called("Strasse & Ö", "Lager"), Called("", "Café"), Called("", "Nhớ"), Called("", "!")]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(24)]
    [InlineData(32)]
    public void A_bitmap_in_an_icon_is_read_with_its_colors_and_its_mask(int depth)
    {
        const int Side = 16;
        IconPictures read = IconPictures.Of(Ico((Side, depth, Dib(Side, depth))))!;
        using SKBitmap shown = Decoded(read.Png());
        for (int i = 0; i < Side * Side; i++)
        {
            (SKColor color, bool isShown) = (shown.GetPixel(i % Side, i / Side), i / Side > 0);
            Assert.Equal(isShown, color.Alpha == byte.MaxValue);
            Assert.True(isShown || color.Alpha == 0);
            Assert.True(!isShown || color == (i % Side < Side / 2 ? SKColors.Red : SKColors.Blue));
        }
    }

    [Fact]
    public void A_picture_kept_as_a_png_is_read_as_others_read_it_and_one_cut_short_is_no_picture()
    {
        using SKBitmap drawn = GdiIcon.Blank(48, 48);
        for (int i = 0; i < 48 * 48; i++)
        {
            drawn.SetPixel(i % 48, i / 48, new SKColor((byte)(i % 48 * 5), (byte)(i / 48 * 5), (byte)(i % 251), 255));
        }
        // Its encoder takes a filter for each row, so every one is met.
        byte[] png = drawn.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        using SKBitmap read = Decoded(IconPictures.Of(Ico((48, 32, png)))!.Png());
        Assert.Equal(drawn.Pixels, read.Pixels);
        Assert.Null(IconPictures.Of(Ico((48, 32, png[..^40]))));
        Assert.Null(IconPictures.Of(Ico((48, 32, png))[..30]));
        Assert.Null(IconPictures.Of("no icon"u8));
    }

    [Theory]
    [InlineData(new[] { 16, 32 }, new[] { 32, 64, 128 })]
    [InlineData(new[] { 48, 256 }, new[] { 32, 64, 128, 256, 256 })]
    public void A_mac_has_every_size_of_an_icon_up_to_the_largest_made_of_what_is_there(int[] has, int[] gets)
    {
        byte[] icns = IconPictures.Of(Ico([.. has.Select(side => (side, 32, Dib(side, 32)))]))!.Icns();
        Assert.True(icns.AsSpan().StartsWith("icns"u8));
        Assert.Equal(icns.Length, BinaryPrimitives.ReadInt32BigEndian(icns.AsSpan(4)));
        List<int> sides = [];
        for (int at = 8; at < icns.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(icns.AsSpan(at + 4));
            using SKBitmap picture = Decoded(icns[(at + 8)..(at + length)]);
            sides.Add(picture.Width);
            // The same picture at each size: its halves' colors, and the row that lets the ground through.
            Assert.Equal((SKColors.Red, SKColors.Blue), (picture.GetPixel(picture.Width / 4, picture.Height * 3 / 4), picture.GetPixel(picture.Width * 3 / 4, picture.Height * 3 / 4)));
            at += length;
        }
        Assert.Equal(gets, sides);
    }

    [Fact]
    public void A_mac_is_told_the_apps_name_version_and_languages_in_a_file_it_can_read()
    {
        string host = Path.Combine(folder, "host");
        File.WriteAllBytes(host, MachOBytes.Thin("/usr/lib/libSystem.B.dylib"));
        AppFacts app = Facts("""AssemblyTitle("Till & <Co>"), AssemblyCopyright("© us")""");
        MacBundle.Write(folder, app, "org.example.till", IconPictures.Of(Ico((16, 32, Dib(16, 32)))), host, ["de", "zh-Hans"]);

        XElement said = XDocument.Load(Path.Combine(folder, "Info.plist")).Root!.Element("dict")!;
        Dictionary<string, XElement> values = said.Elements("key").ToDictionary(key => key.Value, key => (XElement)key.NextNode!);
        Assert.Equal(("Till & <Co>", "Till.App", "org.example.till", "© us"), (values["CFBundleName"].Value, values["CFBundleExecutable"].Value, values["CFBundleIdentifier"].Value, values["NSHumanReadableCopyright"].Value));
        Assert.Equal(["en", "de", "zh-Hans"], values["CFBundleLocalizations"].Elements().Select(each => each.Value));
        Assert.True(File.Exists(Path.Combine(folder, values["CFBundleIconFile"].Value)));
    }

    [Fact]
    public void An_earlier_app_goes_but_what_it_wrote_or_changed_is_set_aside_each_time_in_a_folder_of_its_own()
    {
        const string Own = "Contents/Resources/app/";
        string published = Path.Combine(folder, "out"), bundle = Path.Combine(published, "Till.app");
        DateTime now = new(2026, 12, 28, 16, 5, 9);
        Publish();
        Put(Own + "orders.db", "entered");
        Put(Own + "data/of/mine.txt", "mine");
        // Shipped with the app, and written to since; the seal and the program it is on are nobody's data.
        Put(Own + "shop.db", "shipped, and sold from");
        Put("Contents/MacOS/Till", "sealed since");
        Put("Contents/_CodeSignature/CodeResources", "seal");
        // Signed by its author, library by library, and stapled; a library the app itself brought since is on no list.
        File.WriteAllBytes(Path.Combine(bundle, Own + "libshop.dylib"), [.. MachOBytes.Thin("/usr/lib/libSystem.B.dylib"), 1, 2, 3]);
        File.WriteAllBytes(Path.Combine(bundle, Own + "plugin.dylib"), MachOBytes.Thin("/usr/lib/libSystem.B.dylib"));
        Put("Contents/CodeResources", "ticket");
        (IReadOnlyList<string> files, string aside) = EarlierBundle.Clear(bundle, now);
        Assert.Equal(["data/of/mine.txt", "orders.db", "plugin.dylib", "shop.db"], files.Order(StringComparer.Ordinal));
        Assert.Equal(("entered", "mine", "shipped, and sold from"), (Read(aside, "orders.db"), Read(aside, "data/of/mine.txt"), Read(aside, "shop.db")));
        Assert.Equal(published, Path.GetDirectoryName(Path.GetDirectoryName(aside)));
        Assert.False(Directory.Exists(bundle));

        // Nothing written: nothing set aside, and no folder made; one shipped read-only goes as the others do.
        Publish();
        File.SetAttributes(Path.Combine(bundle, Own + "shop.db"), FileAttributes.ReadOnly);
        Assert.Empty(EarlierBundle.Clear(bundle, now).Files);
        Assert.False(Directory.Exists(bundle));
        Assert.Single(Directory.GetDirectories(Path.GetDirectoryName(aside)!));

        // One that says nothing of a publish is somebody's, whole; within the same second too, it takes no other's place.
        Put(Own + "theirs.txt", "theirs");
        (files, string whole) = EarlierBundle.Clear(bundle, now);
        Assert.Equal(["Till.app"], files);
        Assert.NotEqual(aside, whole);
        Assert.Equal("theirs", Read(whole, "Till.app", Own + "theirs.txt"));
        Assert.Equal("entered", Read(aside, "orders.db"));

        void Publish()
        {
            Put("Contents/Info.plist", "plist");
            Put("Contents/MacOS/Till", "program");
            Put(Own + "Passenger.WindowsForms/Layer.dll", "layer");
            Put(Own + "shop.db", "shipped");
            File.WriteAllBytes(Path.Combine(bundle, Own + "libshop.dylib"), MachOBytes.Thin("/usr/lib/libSystem.B.dylib"));
            Put(Own + "with a space.txt", "text");
            EarlierBundle.Write(bundle);
        }

        void Put(string name, string text)
        {
            string file = Path.Combine(bundle, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        static string Read(params string[] at) => File.ReadAllText(Path.Combine(at));
    }

    private AppFacts Facts(string says)
    {
        string path = Path.Combine(folder, "Till.App.dll");
        CSharpCompilation made = CSharpCompilation.Create("Till.App", [CSharpSyntaxTree.ParseText($"using System.Reflection; [assembly: {says}]", cancellationToken: TestContext.Current.CancellationToken)], PlatformReferences.System, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.True(made.Emit(path, cancellationToken: TestContext.Current.CancellationToken).Success);
        return AppFacts.Of(path);
    }

    private static SKBitmap Decoded(byte[] png) => SKBitmap.Decode(png, SKBitmap.DecodeBounds(png) with { ColorType = SKColorType.Bgra8888, AlphaType = SKAlphaType.Unpremul }) ?? throw new InvalidOperationException("not a picture Skia reads");

    /// <summary>A picture whose left half is red and right half blue, its first row see-through: by its own pixels where they say so, else by its mask.</summary>
    private static byte[] Dib(int side, int depth)
    {
        int colors = depth > 8 ? 0 : 1 << depth, stride = ((side * depth) + 31) / 32 * 4, masks = (side + 31) / 32 * 4, rows = 40 + (colors * 4);
        byte[] bits = new byte[rows + ((stride + masks) * side)];
        BinaryPrimitives.WriteInt32LittleEndian(bits, 40);
        BinaryPrimitives.WriteInt32LittleEndian(bits.AsSpan(4), side);
        BinaryPrimitives.WriteInt32LittleEndian(bits.AsSpan(8), side * 2);
        BinaryPrimitives.WriteInt16LittleEndian(bits.AsSpan(12), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bits.AsSpan(14), (short)depth);
        byte[] blue = [255, 0, 0, 255], red = [0, 0, 255, 255];
        if (colors > 0)
        {
            blue[..3].CopyTo(bits, 40);
            red[..3].CopyTo(bits, 44);
        }
        for (int i = 0; i < side * side; i++)
        {
            (int x, int y) = (i % side, i / side);
            bool isRed = x < side / 2;
            Span<byte> line = bits.AsSpan(rows + ((side - 1 - y) * stride), stride);
            if (depth > 8)
            {
                (isRed ? red : blue)[..(depth / 8)].CopyTo(line[(x * depth / 8)..]);
                if (depth == 32 && y == 0)
                {
                    line.Slice(x * 4, 4).Clear();
                }
            }
            else if (isRed)
            {
                line[x * depth / 8] |= (byte)(1 << (8 - depth - (x * depth % 8)));
            }
            if (y == 0)
            {
                bits[rows + (stride * side) + ((side - 1) * masks) + (x / 8)] |= (byte)(0x80 >> (x % 8));
            }
        }
        return bits;
    }

    private static byte[] Ico(params (int Side, int Depth, byte[] Bits)[] pictures)
    {
        using MemoryStream file = new();
        using BinaryWriter writer = new(file);
        Numbers(0, 1, pictures.Length);
        int at = 6 + (16 * pictures.Length);
        foreach ((int side, int depth, byte[] bits) in pictures)
        {
            writer.Write((byte[])[(byte)side, (byte)side, 0, 0]);
            Numbers(1, depth);
            writer.Write(bits.Length);
            writer.Write(at);
            at += bits.Length;
        }
        foreach ((_, _, byte[] bits) in pictures)
        {
            writer.Write(bits);
        }
        return file.ToArray();

        void Numbers(params int[] numbers) => Array.ForEach(numbers, each => writer.Write((short)each));
    }
}
