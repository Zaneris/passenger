using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A folder open from a drive whose host really doesn't answer (#3774), where <see cref="AwayShareTests"/> has a stand-in
/// answer for one: a drive letter of this logon session's own leads to a folder of this machine's, then to an address nothing
/// answers at (192.0.2.0/24, kept for documentation), which Windows tries for 21 s at the first question. Each act is the first
/// thing done as the host goes, so whatever in it asks the disk on the window's thread keeps it standing.</summary>
[Collection(Alone.Name)]
public sealed partial class AwayHostTests
{
    private const uint Raw = 1, Remove = 2, Exact = 4, Untold = 8;

    /// <summary>Far less than Windows tries a host for, and far more than any act takes on a slow machine.</summary>
    private static readonly TimeSpan Standstill = TimeSpan.FromSeconds(8);

    private const string Drive = "Q:";

    private MainWindow window = null!;
    private int host = 100;

    [LibraryImport("kernel32.dll", EntryPoint = "DefineDosDeviceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DefineDosDevice(uint flags, string name, string target);

    private static void Define(uint flags, string target) =>
        Assert.True(DefineDosDevice(flags | Raw | Untold, Drive, target), $"{Drive} was not given {target}: error {Marshal.GetLastPInvokeError()}");

    [AvaloniaFact]
    public void The_window_never_stands_still_as_the_host_of_its_folder_goes()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Only Windows gives a drive letter to one logon session alone");
            return;
        }
        Assert.SkipUnless(Kernel32.DosDevice(Drive) is null, $"{Drive} is taken on this machine");
        string top = PathNames.Canonical(TestFolders.Create("away-host-"));
        TestFolders.Write(top, "code/Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n</Solution>\n");
        TestFolders.Write(top, "code/App/App.csproj", TestProjects.Library());
        foreach (string name in new[] { "One", "Two", "Three" })
        {
            TestFolders.Write(top, $"code/App/{name}.cs", $"class {name};\n");
        }
        string here = $@"\??\{top}";
        Define(0, here);
        try
        {
            RemoteVolumes.StandIn = $@"{Drive}\";
            window = Ui.OpenFolder($@"{Drive}\code", languageServer: false, autosaves: false);
            Assert.Null(window.OpenFile(At("One")));
            Assert.Null(window.OpenFile(At("Two")));
            Ui.Settle();

            Flow.Step("a key typed", () => AsTheHostGoes(() => window.KeyTextInput("// two ")));
            Flow.Step("another tab shown", () => AsTheHostGoes(() => window.EditorArea.Activate(window.EditorArea.Find(At("One"))!)));
            Flow.Step("a file double-clicked in the Explorer", () => AsTheHostGoes(() => Ui.DoubleClickUnsettled(
                window.ExplorerView.Rows().ContainerFromItem(window.ExplorerView.Rows().Items.OfType<ExplorerNode>().First(n => n.Name == "Three.cs"))!)));
            Flow.Step("a save", () =>
            {
                window.EditorArea.Activate(window.EditorArea.Find(At("One"))!);
                window.EditorArea.CodeEditor.Focus();
                window.KeyTextInput("// one ");
                AsTheHostGoes(() => window.Perform(AppActions.Save));
                Ui.WaitFor(() => File.ReadAllText(Path.Combine(top, "code", "App", "One.cs")) == "// one class One;\n", "the save landed once the host is back");
            });
            window.Close();
        }
        finally
        {
            RemoteVolumes.StandIn = null;
            DefineDosDevice(Raw | Untold | Remove | Exact, Drive, here);
        }
    }

    private static string At(string name) => $@"{Drive}\code\App\{name}.cs";

    /// <summary>Does an act as the host goes, the window running on until it is known to be away; then brings the host back.</summary>
    private void AsTheHostGoes(Action act)
    {
        window.EditorArea.CodeEditor.Focus();
        // Another address each time, as Windows remembers for a while one that didn't answer.
        string dead = $@"\??\UNC\192.0.2.{++host}\code";
        TimeSpan longest = TimeSpan.Zero;
        Define(0, dead);
        try
        {
            Timed(act);
            RemoteVolume volume = RemoteVolume.Of($@"{Drive}\code")!;
            volume.Doubt();
            Ui.PumpUntil(() =>
            {
                Timed(() => Ui.Hold(TimeSpan.FromMilliseconds(20), "a frame of the window"));
                return volume.IsAway;
            }, "the drive's host known to be away");
        }
        finally
        {
            Define(Remove | Exact, dead);
        }
        Assert.True(longest < Standstill, $"The window stood still {longest.TotalSeconds:0.0} s as its folder's host went: something asked the disk on its thread");
        Ui.WaitFor(() => !RemoteVolume.Of($@"{Drive}\code")!.IsAway, "the drive's host known to be back", TimeSpan.FromMinutes(2));
        Assert.Equal($@"{Drive}\code", window.Folder);

        void Timed(Action done)
        {
            long at = Stopwatch.GetTimestamp();
            done();
            TimeSpan took = Stopwatch.GetElapsedTime(at);
            longest = took > longest ? took : longest;
        }
    }
}
