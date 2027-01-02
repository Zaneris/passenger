using System.Net;
using Avalonia.Remote.Protocol;
using Avalonia.Remote.Protocol.Designer;
using Passenger.App.Xaml;

namespace Passenger.Tests;

/// <summary>Of the connections any program of the machine may make to a previewer's port, the previewer's alone is taken: by
/// what the system says, and where it says nothing by the session id only the previewer was given.</summary>
[Collection(Beside.Name)]
public sealed class PreviewerConnectionTests
{
    [Fact]
    public async Task The_previewers_connection_is_taken_past_others_made_before_it_and_by_its_session_id_where_the_system_names_no_one()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        foreach (bool? said in (bool?[])[true, null])
        {
            using PreviewerConnection port = new();
            Queue<bool?> verdicts = new([false, .. said is null ? (bool?[])[null] : [], said]);
            TaskCompletionSource<string> begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
            int taken = 0;
            Task taking = Waiting.Apart(() => port.TakeAsync((_, _) => Task.FromResult(verdicts.Dequeue()), _ => taken++,
                (_, message) => begun.TrySetResult(message is StartDesignerSessionMessage start ? start.SessionId : message.GetType().Name), _ => { }, cancel), cancel);
            List<IAvaloniaRemoteTransportConnection> made = [];
            foreach (string session in (string[])["a program's own", .. said is null ? (string[])["another program's own"] : [], port.SessionId])
            {
                IAvaloniaRemoteTransportConnection connection = await new BsonTcpTransport().Connect(IPAddress.Loopback, port.Port);
                made.Add(connection);
                try
                {
                    await connection.Send(new StartDesignerSessionMessage { SessionId = session });
                }
                catch (Exception closed) when (session != port.SessionId && closed is IOException or ObjectDisposedException)
                {
                    // Closed already, unheard.
                }
            }
            await taking.WaitAsync(cancel);
            Assert.Equal(port.SessionId, await begun.Task.WaitAsync(cancel));
            Assert.True(taken == 1 && verdicts.Count == 0, $"{taken} connections were taken, {verdicts.Count} never asked about, where the system says {said?.ToString() ?? "nothing"} of the previewer's");
            made.ForEach(connection => connection.Dispose());
        }

        // A preview closed before its port is waited on ends the wait, which has nothing to say.
        using CancellationTokenSource gone = new();
        PreviewerConnection early = new();
        await gone.CancelAsync();
        early.Dispose();
        await early.TakeAsync((_, _) => Task.FromResult<bool?>(true), _ => { }, (_, _) => { }, _ => { }, gone.Token);
    }
}
