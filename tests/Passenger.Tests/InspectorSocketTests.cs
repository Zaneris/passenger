using System.Net.Sockets;
using System.Text;
using Avalonia.Headless.XUnit;
using Passenger.App.Debugging;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Inspector;

namespace Passenger.Tests;

/// <summary>Who takes the one place on the socket an app's inspector connects to (#3858), the test standing in for the app
/// by what its start's environment gives it: whoever comes first and is not the app leaves the place free, the app that
/// says hello takes it, and an inspector that fails once it has connected still says why.</summary>
public sealed class InspectorSocketTests : IDisposable
{
    private readonly string folder = TestFolders.Create("inspector-socket-");

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void The_place_on_an_inspectors_socket_is_the_apps_alone()
    {
        Flow.Step("whoever connects before the app and can't say its launch's token leaves the place free for it", Whoever_connects_before_the_app_leaves_the_place_free_for_it);
        Flow.Step("an inspector that fails after it connected says why, and the app is refused for that and not said to have ended", An_inspector_that_fails_after_it_connected_says_why);
        Flow.Step("the update handlers' hook is waited for though somebody else connects before it", The_update_handlers_hook_is_waited_for_though_somebody_else_connects_first);
    }

    private void Whoever_connects_before_the_app_leaves_the_place_free_for_it()
    {
        using LiveApp app = Launched();
        (string token, string path) = Wire.Parted(app.Plan!.Environment[Wire.SocketVariable]);
        Assert.Equal(app.SocketPath, path);
        using Socket silent = Connected(path);
        Connected(path).Dispose();
        using Socket guessing = Connected(path);
        guessing.Send(Encoding.UTF8.GetBytes(new string('0', token.Length) + "\n" + Hello(null)));
        Ui.WaitFor(() => Closed(guessing), "the one that said another token turned away");
        Assert.True(app.State == LiveAppState.Waiting && File.Exists(path), $"Before the app came it was {app.State}, its socket {(File.Exists(path) ? "there" : "gone")}: somebody else had its place");

        using Socket inspector = Connected(path);
        inspector.Send(Encoding.UTF8.GetBytes(token + "\n" + Hello(null)));
        Ui.WaitFor(() => app.State == LiveAppState.Connected, () => $"the app connected though others came first, where it is {app.State} ({app.Problem?.English})");
        Ui.WaitFor(() => !File.Exists(path), "the socket gone once the app has its place, so nobody else connects");
        inspector.Dispose();
        Ui.WaitFor(() => app.State == LiveAppState.Ended, () => $"the app said to have ended as its connection went, where it is {app.State}");
    }

    private void An_inspector_that_fails_after_it_connected_says_why()
    {
        using LiveApp app = Launched();
        (string token, string path) = Wire.Parted(app.Plan!.Environment[Wire.SocketVariable]);
        using (Socket first = Connected(path))
        {
            first.Send(Encoding.UTF8.GetBytes(token + "\n"));
        }
        const string Why = "no such method";
        using (Socket again = Connected(path))
        {
            again.Send(Encoding.UTF8.GetBytes(token + "\n" + Hello(Why)));
        }
        Ui.WaitFor(() => app.State != LiveAppState.Waiting, "what became of the app");
        Ui.Settle();
        Assert.True(app.State == LiveAppState.Refused && app.Problem?.English == Why,
            $"An app whose inspector failed, and which runs on, is {app.State} ({app.Problem?.English}), so nobody learns why it has no tree");
    }

    private void The_update_handlers_hook_is_waited_for_though_somebody_else_connects_first()
    {
        (UpdateHandlerHook hook, LaunchPlan plan) = UpdateHandlerHook.For(Plan() with { RunsOn = "net10.0" }) ?? throw new InvalidOperationException("The program takes no update handlers' hook");
        using UpdateHandlerHook open = hook;
        string path = plan.Environment[UpdateHandlers.Wire.SocketVariable];
        using Socket silent = Connected(path);
        Connected(path).Dispose();
        using Socket real = Connected(path);
        Assert.False(open.Connected, "Somebody who said nothing has the hook's place, so the program's update handlers are never called");
        real.Send(Encoding.UTF8.GetBytes(plan.Environment[UpdateHandlers.Wire.TokenVariable] + "\n"));
        Ui.WaitFor(() => open.Connected, "the hook to be taken once it says the start's token, others standing there before it");
        Ui.WaitFor(() => !File.Exists(path), "the socket gone once the hook has come");
    }

    /// <summary>An Avalonia app's start as a window would make it, never run.</summary>
    private LaunchPlan Plan()
    {
        string assembly = Path.Combine(folder, "App.dll");
        File.WriteAllText(assembly, "");
        File.WriteAllText(Path.Combine(folder, "Avalonia.Controls.dll"), "");
        File.WriteAllText(RuntimeConfig.FileOf(assembly), "{ \"runtimeOptions\": { \"tfm\": \"net10.0\", \"framework\": { \"name\": \"Microsoft.NETCore.App\", \"version\": \"10.0.0\" } } }");
        return new() { Name = "App", Program = Dotnet.Host(), WorkingDirectory = folder, Arguments = [assembly] };
    }

    /// <summary>Its Live Visual Tree's end, waiting for its inspector.</summary>
    private LiveApp Launched()
    {
        LiveApp app = LiveApp.For(Plan()) ?? throw new InvalidOperationException("The app is no Avalonia app to the window");
        Assert.True(app.State == LiveAppState.Waiting, $"The app has no socket to connect to: {app.State} ({app.Problem?.English})");
        return app;
    }

    private static string Hello(string? problem) =>
        $"{{\"event\":\"{Wire.Hello}\",\"hello\":{{\"protocol\":{Wire.Version},\"processId\":1{(problem is null ? "" : $",\"problem\":\"{problem}\"")}}}}}\n";

    private static Socket Connected(string path)
    {
        Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Connect(new UnixDomainSocketEndPoint(path));
        return socket;
    }

    /// <summary>Whether the other end closed a connection.</summary>
    private static bool Closed(Socket socket)
    {
        try
        {
            return socket.Poll(0, SelectMode.SelectRead) && socket.Receive(new byte[1]) == 0;
        }
        catch (SocketException)
        {
            return true;
        }
    }
}
