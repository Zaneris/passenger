using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.Tests;

/// <summary>What a feed that takes an account (Negotiate, NTLM) is sent, and where: a nuget.config's user and password as that
/// account, only by the ways the file gives them for; the person's own account only where no file gives credentials, only
/// from a trusted folder, and only to the feed's own address, never to a host it sends a request on to (#3139); and what it
/// refused, once a session (#3261).</summary>
public sealed class FeedAccountTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("feed-account-"));

    public void Dispose() => TestFolders.Delete(folder);

    [Fact]
    public Task A_feed_that_takes_an_account_is_sent_it_at_its_own_address_alone() => Cases.AllAsync(
        ("a nuget.config's user signs in as the account it names", A_configured_user_signs_in_as_the_account_it_names),
        ("credentials go only by the ways their nuget.config gives them for", Credentials_go_only_by_the_ways_they_are_given_for),
        ("the person's own account signs in from a trusted folder alone", The_persons_account_signs_in_from_a_trusted_folder_alone),
        ("a host a feed sends a request on to is never signed in to", A_host_a_feed_sends_a_request_on_to_is_never_signed_in_to),
        ("a host a feed's answers name is sent nothing of the feed's, though it sends the request back to the feed", A_host_a_feeds_answers_name_is_sent_nothing_of_the_feeds),
        ("a feed that takes a password alone is never offered the account", A_feed_that_takes_a_password_alone_is_never_offered_the_account),
        ("credentials a feed refused are tried once a session, until the person refreshes", Credentials_a_feed_refused_are_tried_once_a_session_until_the_person_refreshes));

    private async Task A_configured_user_signs_in_as_the_account_it_names()
    {
        SkipWithoutNtlm();
        await using AccountFeed feed = new(["NTLM"], "alice");
        FeedClient client = Client(feed, new FeedCredentials("CORP\\alice", "secret"));
        Assert.Equal("3.0.0", await VersionAsync(client));
        Assert.True(feed.SignedIn.SequenceEqual(["CORP\\alice"]), $"The feed was signed in to as [{string.Join(", ", feed.SignedIn)}]");
        int asked = feed.Sent.Count;
        Assert.Equal("3.0.0", await VersionAsync(client));
        Assert.True(feed.Sent.Skip(asked).All(s => !s.StartsWith("Basic", StringComparison.Ordinal)), $"Signed in, the client sent the password again: {string.Join(" | ", feed.Sent.Skip(asked))}");
    }

    private async Task Credentials_go_only_by_the_ways_they_are_given_for()
    {
        await using AccountFeed feed = new(["NTLM"], "alice");
        await Assert.ThrowsAsync<FeedUnanswered>(() => VersionAsync(Client(feed, new FeedCredentials("alice", "secret", ["basic"]))));
        Assert.True(feed.Sent.All(s => s.StartsWith("Basic", StringComparison.Ordinal)), $"Credentials for Basic alone were sent as {string.Join(" | ", feed.Sent)}");

        await using AccountFeed another = new(["NTLM"], "alice");
        Task<string?> asking = VersionAsync(Client(another, new FeedCredentials("alice", "secret", ["ntlm"])));
        await asking.Ended();
        _ = asking.Exception;
        Assert.True(another.Sent.All(s => !s.StartsWith("Basic", StringComparison.Ordinal)), $"Credentials for NTLM alone were sent as {string.Join(" | ", another.Sent)}");
    }

    private async Task The_persons_account_signs_in_from_a_trusted_folder_alone()
    {
        await using AccountFeed feed = new(["Negotiate", "NTLM"], user: null);
        using (WorkspaceTrust.Ask(folder))
        {
            FeedUnanswered refused = await Assert.ThrowsAsync<FeedUnanswered>(() => VersionAsync(Client(feed, null)));
            Assert.True(feed.Sent.Count == 0, $"From a folder not trusted the feed was sent {string.Join(" | ", feed.Sent)}");
            Assert.Contains("your account isn't sent from a folder you haven't trusted", refused.Message, StringComparison.Ordinal);
        }
        Task<string?> asking = VersionAsync(Client(feed, null));
        await asking.Ended();
        _ = asking.Exception;
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("3.0.0", await asking);
            Assert.True(feed.SignedIn.All(a => a.EndsWith("\\" + Environment.UserName, StringComparison.OrdinalIgnoreCase)) && feed.SignedIn.Count > 0,
                $"The feed was signed in to as [{string.Join(", ", feed.SignedIn)}], not as the person, {Environment.UserName}");
        }
        else
        {
            // With no Kerberos ticket here there is nothing to sign in with.
            Assert.Contains("it refused your account", asking.Exception!.InnerException!.Message, StringComparison.Ordinal);
        }
        Assert.True(feed.Sent.All(s => !s.StartsWith("Basic", StringComparison.Ordinal)), $"The feed was sent {string.Join(" | ", feed.Sent)}");
    }

    private async Task A_host_a_feed_sends_a_request_on_to_is_never_signed_in_to()
    {
        await using AccountFeed elsewhere = new(["Negotiate", "NTLM"], "alice");
        foreach (FeedCredentials? given in new[] { null, new FeedCredentials("alice", "secret") })
        {
            await using AccountFeed feed = new(["Negotiate", "NTLM"], user: null) { SendsOnTo = elsewhere.Index };
            FeedUnanswered refused = await Assert.ThrowsAsync<FeedUnanswered>(() => VersionAsync(Client(feed, given)));
            Assert.Contains(elsewhere.Index.Authority, refused.Message, StringComparison.Ordinal);
        }
        Assert.True(elsewhere.Asked > 0 && elsewhere.Sent.Count == 0, $"The host the feed sent its requests on to was asked {elsewhere.Asked} times and sent {string.Join(" | ", elsewhere.Sent)}");
    }

    private async Task A_host_a_feeds_answers_name_is_sent_nothing_of_the_feeds()
    {
        await using AccountFeed feed = new(["Basic realm=\"feed\"", "NTLM"], "alice");
        await using AccountFeed elsewhere = new(["NTLM"], user: null) { SendsOnTo = feed.Index };
        foreach (FeedCredentials? given in new[] { new FeedCredentials("alice", "secret"), null })
        {
            Task<HttpResponseMessage> asking = Client(feed, given).GetAsync(elsewhere.Index, TestContext.Current.CancellationToken);
            await asking.Ended();
            Assert.True(elsewhere.Asked > 0 && elsewhere.Sent.Count == 0, $"The host the feed's answers named was asked {elsewhere.Asked} times and sent {string.Join(" | ", elsewhere.Sent)}");
            string came = asking.IsCompletedSuccessfully ? "the feed's answer" : asking.Exception?.InnerException?.Message ?? "nothing";
            Assert.True(asking.Exception?.InnerException is FeedUnanswered && came.Contains(elsewhere.Index.Authority, StringComparison.Ordinal),
                $"A request to a host the feed's answers named, which sent it back to the feed, came to {came}, not to a refusal naming {elsewhere.Index.Authority}");
        }
    }

    private async Task A_feed_that_takes_a_password_alone_is_never_offered_the_account()
    {
        await using AccountFeed feed = new(["Basic realm=\"feed\"", "Bearer"], user: null);
        FeedUnanswered refused = await Assert.ThrowsAsync<FeedUnanswered>(() => VersionAsync(Client(feed, null)));
        Assert.True(feed.Asked == 1 && feed.Sent.Count == 0, $"A feed that takes a password alone was asked {feed.Asked} times and sent {string.Join(" | ", feed.Sent)}");
        Assert.DoesNotContain("account", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A domain counts each failed logon toward locking the account out: a browse's many requests at once, and the
    /// clients made again as the sources are read again, cost a feed that refuses a nuget.config's account one (#3261).</summary>
    private async Task Credentials_a_feed_refused_are_tried_once_a_session_until_the_person_refreshes()
    {
        SkipWithoutNtlm();
        await using AccountFeed feed = new(["NTLM"], "alice");
        FeedClient client = Client(feed, new FeedCredentials("CORP\\mallory", "stale"));
        Task<string?>[] browse = [.. Enumerable.Range(0, 8).Select(_ => VersionAsync(client))];
        // Each one's end, as a WhenAll of the requests themselves would hold their refusals again, seen by no one.
        await Task.WhenAll(browse.Select(asked => asked.Ended()));
        Assert.All(browse, asked => Assert.Contains("refused the credentials its nuget.config gives", asked.Exception?.InnerException?.Message ?? "answered", StringComparison.Ordinal));
        // The sources read again give the same credentials anew, as a nuget.config read again does.
        Task<string?> again = VersionAsync(Client(feed, new FeedCredentials("CORP\\mallory", "stale")));
        await again.Ended();
        _ = again.Exception;
        Assert.True(again.IsFaulted && feed.SignedIn.Count == 1 && feed.Sent.Count(s => s.StartsWith("Basic", StringComparison.Ordinal)) == 1,
            $"Nine requests with credentials the feed refused signed in {feed.SignedIn.Count} times and sent the password as Basic "
            + $"{feed.Sent.Count(s => s.StartsWith("Basic", StringComparison.Ordinal))} times, where the first refusal holds for the session: {string.Join(" | ", feed.Sent)}");
        FeedSignIns.Forget();
        Task<string?> refreshed = VersionAsync(client);
        await refreshed.Ended();
        _ = refreshed.Exception;
        Assert.True(feed.SignedIn.Count == 2, $"After the person's Refresh the refused credentials signed in {feed.SignedIn.Count - 1} times more, where Refresh tries them once again");
    }

    private FeedClient Client(AccountFeed feed, FeedCredentials? credentials) =>
        new("corp", feed.Index, credentials: credentials, allowInsecure: true) { AccountFor = credentials is null ? folder : null };

    /// <summary>The version the feed's service index says, read as the feed client reads any answer.</summary>
    private static async Task<string?> VersionAsync(FeedClient client)
    {
        using JsonDocument? index = await client.GetJsonAsync<JsonDocument>(client.Index, JsonSerializerOptions.Web, TestContext.Current.CancellationToken);
        return JsonMembers.Text(index!.RootElement, "version");
    }

    private static void SkipWithoutNtlm() =>
        Assert.SkipWhen(OperatingSystem.IsLinux(), "NTLM with a user and a password needs the gss-ntlmssp package on Linux, which a machine may lack");

    /// <summary>A stand-in feed that answers its index only to an account (any, where none is named) signed in on the
    /// connection, by NTLM's three messages, and keeps what each request was sent as.</summary>
    private sealed class AccountFeed : IAsyncDisposable
    {
        private readonly StandInHttp http;
        private readonly string[] ways;
        private readonly string? user;
        private readonly HashSet<int> signed = [];
        private readonly List<string> sent = [];
        private readonly List<string> accounts = [];
        private int asked;

        public AccountFeed(string[] ways, string? user)
        {
            (this.ways, this.user) = (ways, user);
            http = new StandInHttp(AnswerAsync, keepAlive: true);
        }

        public Uri Index => new($"{http.Root}/v3/index.json");

        /// <summary>Another host's address it sends every request on to.</summary>
        public Uri? SendsOnTo { get; init; }

        public int Asked => Volatile.Read(ref asked);

        /// <summary>Each Authorization header it was sent, in order.</summary>
        public IReadOnlyList<string> Sent => Copied(sent);

        /// <summary>Each account signed in, its domain first.</summary>
        public IReadOnlyList<string> SignedIn => Copied(accounts);

        public ValueTask DisposeAsync() => http.DisposeAsync();

        private async Task AnswerAsync(StandInHttp.Exchange exchange)
        {
            Interlocked.Increment(ref asked);
            string? authorization = exchange.Header("Authorization");
            if (authorization is not null)
            {
                lock (sent)
                {
                    sent.Add(authorization);
                }
            }
            if (SendsOnTo is { } elsewhere)
            {
                await exchange.ReplyAsync(302, null, string.Empty, $"Location: {elsewhere}\r\n");
                return;
            }
            string[] given = authorization?.Split(' ', 2) ?? [];
            byte[] message = given is ["NTLM" or "Negotiate", { } token] ? Convert.FromBase64String(token) : [];
            int at = message.AsSpan().IndexOf("NTLMSSP\0"u8);
            byte[] ntlm = at < 0 ? [] : message[at..];
            if (ntlm.Length > 8 && ntlm[8] == 1)
            {
                await exchange.ReplyAsync(401, null, string.Empty, $"WWW-Authenticate: {given[0]} {Convert.ToBase64String(Challenge(ntlm))}\r\n");
                return;
            }
            if (ntlm.Length > 8 && ntlm[8] == 3)
            {
                string named = Field(ntlm, 36);
                lock (sent)
                {
                    accounts.Add($"{Field(ntlm, 28)}\\{named}");
                }
                if (named.Length > 0 && (user is null || named == user))
                {
                    signed.Add(exchange.Connection);
                }
            }
            if (signed.Contains(exchange.Connection))
            {
                await exchange.ReplyAsync(200, "application/json", "{ \"version\": \"3.0.0\" }");
                return;
            }
            await exchange.ReplyAsync(401, null, string.Empty, string.Concat(ways.Select(way => $"WWW-Authenticate: {way}\r\n")));
        }

        private IReadOnlyList<string> Copied(List<string> list)
        {
            lock (sent)
            {
                return [.. list];
            }
        }

        /// <summary>One of an NTLM message's texts, by where its length and offset stand.</summary>
        private static string Field(byte[] message, int at) =>
            Encoding.Unicode.GetString(message, BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(at + 4)), BinaryPrimitives.ReadInt16LittleEndian(message.AsSpan(at)));

        /// <summary>NTLM's second message for a first: what it asked for granted, with a challenge and the names of a server.</summary>
        private static byte[] Challenge(byte[] first)
        {
            const int Head = 56;
            byte[] target = Encoding.Unicode.GetBytes("CORP");
            byte[] server = Encoding.Unicode.GetBytes("FEED");
            byte[] info = [2, 0, (byte)target.Length, 0, .. target, 1, 0, (byte)server.Length, 0, .. server, 0, 0, 0, 0];
            byte[] message = new byte[Head + target.Length + info.Length];
            "NTLMSSP\0"u8.CopyTo(message);
            Span<byte> head = message;
            BinaryPrimitives.WriteInt32LittleEndian(head[8..], 2);
            Place(head[12..], target.Length, Head);
            // The client's flags, with a server's names as the target.
            BinaryPrimitives.WriteUInt32LittleEndian(head[20..], BinaryPrimitives.ReadUInt32LittleEndian(first.AsSpan(12)) | 0x00820004);
            "passenge"u8.CopyTo(head[24..]);
            Place(head[40..], info.Length, Head + target.Length);
            "\x0A\0\x61\x4A\0\0\0\x0F"u8.CopyTo(head[48..]);
            target.CopyTo(head[Head..]);
            info.CopyTo(head[(Head + target.Length)..]);
            return message;

            static void Place(Span<byte> field, int length, int offset)
            {
                BinaryPrimitives.WriteInt16LittleEndian(field, (short)length);
                BinaryPrimitives.WriteInt16LittleEndian(field[2..], (short)length);
                BinaryPrimitives.WriteInt32LittleEndian(field[4..], offset);
            }
        }
    }
}
