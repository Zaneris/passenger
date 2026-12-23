using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Redis, through StackExchange.Redis: its numbered databases' keys, its console in Redis's own commands.</summary>
public sealed partial class RedisEngine : DatabaseEngine
{
    public override DatabaseKind Kind => DatabaseKind.Redis;

    public override Words Title => Words.Verbatim("Redis");

    public override string Offered => "Redis";

    public override int Port => 6379;

    public override bool NamesConnection(string type) => type.Contains("Redis", StringComparison.OrdinalIgnoreCase);

    /// <summary>Its commands' own quoted words.</summary>
    public override int? Skipped(string sql, int at) => RedisCommands.Skipped(sql, at);

    public override List<(int Start, int End)>? OwnStatements(string sql) => RedisCommands.Statements(sql);

    public override SqlEffect OwnEffect(string run) => RedisCommands.EffectOf(run);

    public override bool HoldsKeys => true;
}
