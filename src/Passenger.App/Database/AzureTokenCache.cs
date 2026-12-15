using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Passenger.App.Database;

/// <summary>MSAL's accounts and refresh tokens kept through a credential store. The caller holds its cache lock;
/// the supplied operations hold no files. A refused write is tried again only when the cache changes, while failed
/// cleanup remains recorded in the store for this instance and the next.</summary>
internal sealed class AzureTokenCache(Func<string, string?> read, Func<string, string, bool> store, Func<string, bool> forget, bool chunked)
{
    internal const int Piece = 1200;
    internal const string LegacyCount = "PassengerLegacyPieces";
    internal const string Cleanup = "cache.cleanup";

    private string? persisted;
    private string? refused;
    private int pieces;
    private int pending;
    private bool marked;

    /// <summary>Reads either the former pieces or a single item, taking Passenger's cleanup metadata out before MSAL
    /// sees it. Missing pieces give no cache, but their count is retained so a later sign-in can clean them up.</summary>
    public string? Read()
    {
        string? stored = read("cache");
        if (chunked)
        {
            pending = Count(read(Cleanup));
            marked = pending > 0;
        }
        int count = Count(stored);
        if (count > 0)
        {
            pieces = count;
            pending = Math.Max(pending, chunked ? 0 : count);
            StringBuilder joined = new();
            for (int at = 0; at < count; at++)
            {
                if (read(Key(at)) is not { } part)
                {
                    return null;
                }
                joined.Append(part);
            }
            stored = joined.ToString();
        }
        if (stored is null)
        {
            return null;
        }
        JsonObject cache;
        try
        {
            cache = JsonNode.Parse(stored) as JsonObject ?? [];
        }
        catch (System.Text.Json.JsonException) when (chunked && marked)
        {
            // A refused chunk write can mix versions; durable cleanup metadata lets a later sign-in replace them.
            return null;
        }
        if (!chunked && cache[LegacyCount] is JsonValue legacy && legacy.TryGetValue(out int remaining) && remaining > 0)
        {
            pending = Math.Max(pending, remaining);
            marked = true;
        }
        cache.Remove(LegacyCount);
        cache.Remove("AccessToken");
        persisted = cache.ToJsonString();
        return persisted;
    }

    /// <summary>Access-token changes alone write nothing. The replacement is stored before any old piece is deleted;
    /// cleanup can be retried without rewriting the unchanged cache or asking for access to it again.</summary>
    public void Keep(string serialized)
    {
        JsonObject cache = JsonNode.Parse(serialized) as JsonObject ?? [];
        cache.Remove("AccessToken");
        cache.Remove(LegacyCount);
        string kept = cache.ToJsonString();
        if (kept == refused)
        {
            return;
        }
        if (refused is not null)
        {
            // A changed answer replaces session fallback or partial Windows pieces left by the refusal.
            persisted = null;
        }
        if (kept == persisted && pending == 0 && !marked)
        {
            return;
        }
        if (chunked)
        {
            KeepPieces(kept);
            return;
        }
        if (kept != persisted || pending > 0 && !marked)
        {
            if (pending > 0)
            {
                cache[LegacyCount] = pending;
            }
            if (!store("cache", cache.ToJsonString()))
            {
                refused = kept;
                return;
            }
            persisted = kept;
            refused = null;
            marked = pending > 0;
        }
        if (!Clean(0))
        {
            return;
        }
        if (marked)
        {
            if (!store("cache", kept))
            {
                refused = kept;
                return;
            }
            marked = false;
        }
    }

    private void KeepPieces(string kept)
    {
        if (kept != persisted)
        {
            int next = (kept.Length + Piece - 1) / Piece;
            // A separate small count fits Credential Manager and also tracks pieces written before a refusal.
            pending = Math.Max(pending, Math.Max(pieces, next));
            if (!store(Cleanup, pending.ToString(CultureInfo.InvariantCulture)))
            {
                refused = kept;
                return;
            }
            marked = true;
            for (int at = 0; at < next; at++)
            {
                if (!store(Key(at), kept.Substring(at * Piece, Math.Min(Piece, kept.Length - at * Piece))))
                {
                    refused = kept;
                    return;
                }
            }
            if (!store("cache", next.ToString(CultureInfo.InvariantCulture)))
            {
                refused = kept;
                return;
            }
            persisted = kept;
            refused = null;
            pieces = next;
        }
        if (Clean(pieces) && marked && forget(Cleanup))
        {
            marked = false;
        }
    }

    private bool Clean(int from)
    {
        bool cleaned = true;
        for (int at = from; at < pending; at++)
        {
            cleaned &= forget(Key(at));
        }
        if (cleaned)
        {
            pending = 0;
        }
        return cleaned;
    }

    private static int Count(string? text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) && count > 0 ? count : 0;

    private static string Key(int at) => string.Create(CultureInfo.InvariantCulture, $"cache.{at}");
}
