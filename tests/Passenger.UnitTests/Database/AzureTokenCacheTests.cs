using System.Globalization;
using System.Text.Json.Nodes;
using Passenger.App.Database;

namespace Passenger.UnitTests.Database;

/// <summary>Entra's cache kept in a credential store, with no MSAL, native store, window, file or clock: refusals and
/// restarts leave cleanup in reach, while access tokens cause neither persistence nor repeated permission prompts.</summary>
public sealed class AzureTokenCacheTests
{
    [Fact]
    public void Accounts_and_refresh_tokens_round_trip_on_each_platform_without_access_token_writes() => Cases.Each([false, true], chunked =>
    {
        Credentials credentials = new();
        AzureTokenCache cache = credentials.Cache(chunked);
        string signed = Signed("first", 2500);
        Flow.Step("the first sign-in keeps accounts and refresh tokens, without access tokens", () =>
        {
            Assert.Null(cache.Read());
            cache.Keep(signed);
            Assert.Equal(WithoutAccess(signed), credentials.Stored(chunked));
            if (chunked)
            {
                Assert.Equal("3", credentials.Items["cache"]);
                Assert.Equal(1200, credentials.Items["cache.0"].Length);
                Assert.Equal(1200, credentials.Items["cache.1"].Length);
                Assert.InRange(credentials.Items["cache.2"].Length, 1, 1200);
                Assert.DoesNotContain(AzureTokenCache.Cleanup, credentials.Items.Keys);
            }
            else
            {
                Assert.Single(credentials.Items);
            }
        });
        Flow.Step("changing only access tokens asks the store for nothing", () =>
        {
            int writes = credentials.Writes.Count;
            int deletes = credentials.Deletes.Count;
            cache.Keep(Signed("first", 2500, "another access token"));
            Assert.Equal(writes, credentials.Writes.Count);
            Assert.Equal(deletes, credentials.Deletes.Count);
        });
        Flow.Step("a new instance reads the kept cache and leaves unchanged content alone", () =>
        {
            AzureTokenCache restarted = credentials.Cache(chunked);
            Assert.Equal(WithoutAccess(signed), restarted.Read());
            int writes = credentials.Writes.Count;
            restarted.Keep(signed);
            Assert.Equal(writes, credentials.Writes.Count);
        });
    });

    [Fact]
    public void A_single_item_migrates_the_old_pieces_only_after_the_replacement_is_stored()
    {
        Credentials credentials = new();
        string signed = Signed("first", 2500);
        credentials.SeedPieces(WithoutAccess(signed));
        AzureTokenCache cache = credentials.Cache(chunked: false);
        Assert.Equal(WithoutAccess(signed), cache.Read());
        cache.Keep(signed);
        Assert.Equal(WithoutAccess(signed), credentials.Items["cache"]);
        Assert.Single(credentials.Items);
        Assert.Equal(3, JsonNode.Parse(credentials.Writes[0].Value)![AzureTokenCache.LegacyCount]!.GetValue<int>());
        Assert.Equal("store cache", credentials.Operations[0]);
        Assert.Equal("forget cache.0", credentials.Operations[1]);
        Assert.Equal(["cache.0", "cache.1", "cache.2"], credentials.Deletes);
    }

    [Fact]
    public void A_refused_migration_keeps_the_count_without_repeating_prompts_and_a_changed_write_retries()
    {
        Credentials credentials = new();
        string original = Signed("original", 2500);
        string changed = Signed("changed", 2500);
        credentials.SeedPieces(WithoutAccess(original));
        AzureTokenCache cache = credentials.Cache(chunked: false);
        Assert.Equal(WithoutAccess(original), cache.Read());
        Flow.Step("a refused replacement leaves every old piece intact", () =>
        {
            credentials.RefuseStore = (_, _) => true;
            cache.Keep(changed);
            Assert.Equal("3", credentials.Items["cache"]);
            Assert.Empty(credentials.Deletes);
            Assert.Equal(4, credentials.Items.Count);
        });
        Flow.Step("unchanged cache calls do not ask for permission again", () =>
        {
            int writes = credentials.Writes.Count;
            cache.Keep(changed);
            cache.Keep(Signed("changed", 2500, "new access token"));
            Assert.Equal(writes, credentials.Writes.Count);
            Assert.Empty(credentials.Deletes);
        });
        Flow.Step("a later changed successful write removes all tracked fragments", () =>
        {
            credentials.RefuseStore = (_, _) => false;
            string later = Signed("later");
            cache.Keep(later);
            Assert.Equal(WithoutAccess(later), credentials.Items["cache"]);
            Assert.Single(credentials.Items);
        });
    }

    [Fact]
    public void A_refused_migration_can_also_retry_after_a_restart()
    {
        Credentials credentials = new();
        string signed = Signed("first", 2500);
        credentials.SeedPieces(WithoutAccess(signed));
        AzureTokenCache cache = credentials.Cache(chunked: false);
        cache.Read();
        credentials.RefuseStore = (_, _) => true;
        cache.Keep(signed);
        credentials.RefuseStore = (_, _) => false;
        AzureTokenCache restarted = credentials.Cache(chunked: false);
        Assert.Equal(WithoutAccess(signed), restarted.Read());
        restarted.Keep(signed);
        Assert.Single(credentials.Items);
        Assert.Equal(WithoutAccess(signed), credentials.Items["cache"]);
    }

    [Fact]
    public void Failed_cleanup_remains_in_the_single_item_across_restarts_and_retries_without_rewriting_first()
    {
        Credentials credentials = new();
        string signed = Signed("first", 2500);
        credentials.SeedPieces(WithoutAccess(signed));
        AzureTokenCache cache = credentials.Cache(chunked: false);
        cache.Read();
        credentials.RefuseForget = account => account == "cache.1";
        Flow.Step("a failed deletion leaves its count in the replacement JSON", () =>
        {
            cache.Keep(signed);
            Assert.Equal(3, JsonNode.Parse(credentials.Items["cache"])![AzureTokenCache.LegacyCount]!.GetValue<int>());
            Assert.Contains("cache.1", credentials.Items.Keys);
            Assert.DoesNotContain("cache.0", credentials.Items.Keys);
            Assert.DoesNotContain("cache.2", credentials.Items.Keys);
            Assert.Single(credentials.Writes);
        });
        Flow.Step("unchanged calls retry deletion without writing the cache again", () =>
        {
            int writes = credentials.Writes.Count;
            int deletes = credentials.Deletes.Count;
            cache.Keep(Signed("first", 2500, "new access token"));
            Assert.Equal(writes, credentials.Writes.Count);
            Assert.True(credentials.Deletes.Count > deletes);
        });
        Flow.Step("a restarted instance strips private metadata and completes cleanup", () =>
        {
            AzureTokenCache restarted = credentials.Cache(chunked: false);
            Assert.Equal(WithoutAccess(signed), restarted.Read());
            credentials.RefuseForget = _ => false;
            credentials.Operations.Clear();
            restarted.Keep(signed);
            Assert.Equal("forget cache.0", credentials.Operations[0]);
            Assert.Single(credentials.Items);
            Assert.Equal(WithoutAccess(signed), credentials.Items["cache"]);
        });
    }

    [Fact]
    public void Refusing_to_remove_the_private_marker_does_not_repeat_writes_and_a_restart_can_finish()
    {
        Credentials credentials = new();
        string signed = Signed("first", 2500);
        credentials.SeedPieces(WithoutAccess(signed));
        AzureTokenCache cache = credentials.Cache(chunked: false);
        cache.Read();
        credentials.RefuseStore = (_, value) => JsonNode.Parse(value)![AzureTokenCache.LegacyCount] is null;
        cache.Keep(signed);
        Assert.Single(credentials.Items);
        Assert.NotNull(JsonNode.Parse(credentials.Items["cache"])![AzureTokenCache.LegacyCount]);
        int writes = credentials.Writes.Count;
        cache.Keep(signed);
        Assert.Equal(writes, credentials.Writes.Count);
        credentials.RefuseStore = (_, _) => false;
        AzureTokenCache restarted = credentials.Cache(chunked: false);
        Assert.Equal(WithoutAccess(signed), restarted.Read());
        restarted.Keep(signed);
        Assert.Equal(WithoutAccess(signed), credentials.Items["cache"]);
    }

    [Fact]
    public void Signing_out_keeps_an_empty_cache_and_pending_cleanup_can_finish_after_a_restart() => Cases.Each([false, true], chunked =>
    {
        Credentials credentials = new();
        credentials.SeedPieces(WithoutAccess(Signed("first", 2500)));
        AzureTokenCache cache = credentials.Cache(chunked);
        cache.Read();
        const string Empty = "{\"Account\":{},\"RefreshToken\":{},\"IdToken\":{},\"AppMetadata\":{}}";
        credentials.RefuseForget = account => account == "cache.2";
        cache.Keep(Empty);
        Assert.Contains("cache.2", credentials.Items.Keys);
        AzureTokenCache restarted = credentials.Cache(chunked);
        Assert.Equal(Empty, restarted.Read());
        credentials.RefuseForget = _ => false;
        restarted.Keep(Empty);
        Assert.Equal(Empty, credentials.Stored(chunked));
        Assert.DoesNotContain("cache.2", credentials.Items.Keys);
        Assert.DoesNotContain(AzureTokenCache.Cleanup, credentials.Items.Keys);
        Assert.Equal(chunked ? 2 : 1, credentials.Items.Count);
        int writes = credentials.Writes.Count;
        restarted.Keep(Empty);
        Assert.Equal(writes, credentials.Writes.Count);
    });

    [Fact]
    public void Windows_cleanup_metadata_and_partial_write_refusals_remain_in_reach() => Cases.Each(
        [AzureTokenCache.Cleanup, "cache.1", "cache"], refusedAccount =>
        {
            Credentials credentials = new();
            string original = Signed("original", 2500);
            credentials.SeedPieces(WithoutAccess(original));
            AzureTokenCache cache = credentials.Cache(chunked: true);
            cache.Read();
            credentials.RefuseStore = (account, _) => account == refusedAccount;
            string changed = Signed("changed", 3700);
            cache.Keep(changed);
            Assert.Empty(credentials.Deletes);
            Assert.Equal("3", credentials.Items["cache"]);
            int writes = credentials.Writes.Count;
            cache.Keep(changed);
            Assert.Equal(writes, credentials.Writes.Count);
            credentials.RefuseStore = (_, _) => false;
            string later = Signed("later");
            cache.Keep(later);
            Assert.Equal(WithoutAccess(later), credentials.Stored(chunked: true));
            Assert.Equal(2, credentials.Items.Count);
        });

    [Fact]
    public void Windows_cleanup_marker_deletion_is_retried_after_a_restart_without_cache_writes()
    {
        Credentials credentials = new();
        AzureTokenCache cache = credentials.Cache(chunked: true);
        cache.Read();
        string signed = Signed("first");
        credentials.RefuseForget = account => account == AzureTokenCache.Cleanup;
        cache.Keep(signed);
        Assert.Contains(AzureTokenCache.Cleanup, credentials.Items.Keys);
        AzureTokenCache restarted = credentials.Cache(chunked: true);
        Assert.Equal(WithoutAccess(signed), restarted.Read());
        credentials.RefuseForget = _ => false;
        int writes = credentials.Writes.Count;
        restarted.Keep(signed);
        Assert.Equal(writes, credentials.Writes.Count);
        Assert.DoesNotContain(AzureTokenCache.Cleanup, credentials.Items.Keys);
    }

    [Fact]
    public void A_restart_after_a_partial_Windows_write_can_replace_the_cache_and_remove_orphan_pieces()
    {
        Credentials credentials = new();
        AzureTokenCache cache = credentials.Cache(chunked: true);
        Assert.Null(cache.Read());
        credentials.RefuseStore = (account, _) => account == "cache";
        cache.Keep(Signed("first", 3700));
        Assert.DoesNotContain("cache", credentials.Items.Keys);
        Assert.Equal("4", credentials.Items[AzureTokenCache.Cleanup]);
        AzureTokenCache restarted = credentials.Cache(chunked: true);
        Assert.Null(restarted.Read());
        credentials.RefuseStore = (_, _) => false;
        string later = Signed("later");
        restarted.Keep(later);
        Assert.Equal(WithoutAccess(later), credentials.Stored(chunked: true));
        Assert.Equal(2, credentials.Items.Count);
    }

    [Fact]
    public void Returning_to_the_previous_cache_after_a_refusal_replaces_partly_written_pieces() => Cases.Each([false, true], chunked =>
    {
        Credentials credentials = new();
        string original = Signed("original", 2500);
        if (chunked)
        {
            credentials.SeedPieces(WithoutAccess(original));
        }
        else
        {
            credentials.Items["cache"] = WithoutAccess(original);
        }
        AzureTokenCache cache = credentials.Cache(chunked);
        cache.Read();
        credentials.RefuseStore = (account, _) => account == "cache";
        cache.Keep(Signed("refused", 3700));
        credentials.RefuseStore = (_, _) => false;
        int writes = credentials.Writes.Count;
        cache.Keep(original);
        Assert.True(credentials.Writes.Count > writes);
        Assert.Equal(WithoutAccess(original), credentials.Stored(chunked));
        Assert.Equal(chunked ? 4 : 1, credentials.Items.Count);
    });

    [Fact]
    public void A_restart_after_a_refused_Windows_count_reads_no_mixed_cache_but_keeps_cleanup_tracking()
    {
        Credentials credentials = new();
        credentials.SeedPieces(WithoutAccess(Signed("original", 2500)));
        AzureTokenCache cache = credentials.Cache(chunked: true);
        cache.Read();
        // The replacement ends in its first piece. Refusing its count leaves the old tail beside it.
        credentials.RefuseStore = (account, _) => account == "cache";
        cache.Keep(Signed("shorter"));
        AzureTokenCache restarted = credentials.Cache(chunked: true);
        Assert.Null(restarted.Read());
        credentials.RefuseStore = (_, _) => false;
        string later = Signed("later");
        restarted.Keep(later);
        Assert.Equal(WithoutAccess(later), credentials.Stored(chunked: true));
        Assert.Equal(2, credentials.Items.Count);
    }

    [Fact]
    public void Pieces_two_Passengers_wrote_at_once_hold_no_sign_in_and_the_next_one_replaces_them() => Cases.Each([false, true], chunked =>
    {
        Credentials credentials = new();
        credentials.SeedPieces(WithoutAccess(Signed("first", 2500)));
        // Another write's piece ends the refresh token's text where it stands.
        credentials.Items["cache.1"] = "\"";
        AzureTokenCache cache = credentials.Cache(chunked);
        Assert.Null(cache.Read());
        string later = Signed("later");
        cache.Keep(later);
        Assert.Equal(WithoutAccess(later), credentials.Stored(chunked));
        Assert.Equal(chunked ? 2 : 1, credentials.Items.Count);
    });

    [Fact]
    public void A_missing_legacy_piece_does_not_discard_the_cleanup_count()
    {
        Credentials credentials = new();
        credentials.SeedPieces(WithoutAccess(Signed("first", 2500)));
        credentials.Items.Remove("cache.1");
        AzureTokenCache cache = credentials.Cache(chunked: false);
        Assert.Null(cache.Read());
        string later = Signed("later");
        cache.Keep(later);
        Assert.Single(credentials.Items);
        Assert.Equal(WithoutAccess(later), credentials.Items["cache"]);
    }

    private static string Signed(string refresh, int padding = 0, string access = "access token") => new JsonObject
    {
        ["Account"] = new JsonObject { ["account"] = new JsonObject { ["username"] = "ann@example.test" } },
        ["RefreshToken"] = new JsonObject { ["refresh"] = new JsonObject { ["secret"] = refresh + new string('x', padding) } },
        ["IdToken"] = new JsonObject(),
        ["AppMetadata"] = new JsonObject(),
        ["AccessToken"] = new JsonObject { ["access"] = new JsonObject { ["secret"] = access } },
    }.ToJsonString();

    private static string WithoutAccess(string serialized)
    {
        JsonObject cache = (JsonObject)JsonNode.Parse(serialized)!;
        cache.Remove("AccessToken");
        return cache.ToJsonString();
    }

    private sealed class Credentials
    {
        public Dictionary<string, string> Items { get; } = [];
        public List<(string Account, string Value)> Writes { get; } = [];
        public List<string> Deletes { get; } = [];
        public List<string> Operations { get; } = [];
        public Func<string, string, bool> RefuseStore { get; set; } = (_, _) => false;
        public Func<string, bool> RefuseForget { get; set; } = _ => false;

        public AzureTokenCache Cache(bool chunked) => new(account => Items.GetValueOrDefault(account), Store, Forget, chunked);

        public void SeedPieces(string serialized)
        {
            int pieces = (serialized.Length + 1199) / 1200;
            Items["cache"] = pieces.ToString(CultureInfo.InvariantCulture);
            for (int at = 0; at < pieces; at++)
            {
                Items[Key(at)] = serialized.Substring(at * 1200, Math.Min(1200, serialized.Length - at * 1200));
            }
        }

        public string Stored(bool chunked) => chunked ? string.Concat(Enumerable.Range(0, int.Parse(Items["cache"], CultureInfo.InvariantCulture))
            .Select(at => Items[Key(at)])) : Items["cache"];

        private bool Store(string account, string value)
        {
            Writes.Add((account, value));
            Operations.Add("store " + account);
            if (RefuseStore(account, value))
            {
                return false;
            }
            Items[account] = value;
            return true;
        }

        private bool Forget(string account)
        {
            Deletes.Add(account);
            Operations.Add("forget " + account);
            if (RefuseForget(account))
            {
                return false;
            }
            Items.Remove(account);
            return true;
        }

        private static string Key(int at) => string.Create(CultureInfo.InvariantCulture, $"cache.{at}");
    }
}
