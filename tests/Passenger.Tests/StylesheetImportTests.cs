using System.Text;
using Avalonia.Headless.XUnit;
using Passenger.App.Web;

namespace Passenger.Tests;

/// <summary>A page's stylesheet read alike from its downloaded copy and the same file on disk, a byte order mark at its
/// start left out of both, so neither loses the @import on its first line.</summary>
public sealed class StylesheetImportTests : IDisposable
{
    private readonly string folder = TestFolders.Create("stylesheet-import-");

    [AvaloniaFact]
    public void A_byte_order_mark_does_not_hide_the_first_stylesheet_import()
    {
        const string import = "@import \"imported.css\";\n";
        const string imported = ".imported-colour { color: teal; }";
        using StandInHttp server = new(exchange => exchange.ReplyAsync(200, "text/css",
            exchange.Path == "/main.css" ? "\uFEFF" + import : imported));
        TestFolders.Write(folder, "remote.html", $"<link rel=\"stylesheet\" href=\"{server.Root}/main.css\" />");
        TestFolders.Write(folder, "local.html", "<link rel=\"stylesheet\" href=\"main.css\" />");
        File.WriteAllText(Path.Combine(folder, "main.css"), import, Encoding.UTF8);
        TestFolders.Write(folder, "imported.css", imported);
        PageStylesheets stylesheets = new()
        {
            Files = () => (folder, Directory.GetFiles(folder)),
            Remote = new(() => true),
        };

        PageClasses local = Ui.Landed(stylesheets.ClassesAsync(Path.Combine(folder, "local.html"), CancellationToken.None),
            "classes imported by the local stylesheet");
        PageClasses remote = Ui.Landed(stylesheets.ClassesAsync(Path.Combine(folder, "remote.html"), CancellationToken.None),
            "classes imported by the downloaded stylesheet");

        Assert.Contains("imported-colour", local.Classes.Keys);
        Assert.Contains("imported-colour", remote.Classes.Keys);
    }

    public void Dispose() => TestFolders.Delete(folder);
}
