using System.Globalization;
using System.Text.Json;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

// D494: the clearing broker, optional executing broker and optional explicit position effect of one futures or
// futures-option revision. The native writer validates the same submission again under current authority.
internal sealed record ExecutionBrokerSubmission(Guid? ClearingBrokerId, int? ClearingBrokerRevision, Guid? ExecutingBrokerId,
    int? ExecutingBrokerRevision, string? PositionEffect)
{
    internal bool IsAbsent => ClearingBrokerId is null && ClearingBrokerRevision is null &&
        ExecutingBrokerId is null && ExecutingBrokerRevision is null && PositionEffect is null;

    // Old commands retain their exact payload; the native legacy signatures accept retained receipts only.
    internal Npgsql.NpgsqlCommand Command(Npgsql.NpgsqlConnection connection, string replaySql, string brokeredSql, params object[] arguments) =>
        IsAbsent ? ScheduleStore.Command(connection, replaySql, arguments)
                 : ScheduleStore.Command(connection, brokeredSql, [.. arguments, Json()]);

    internal string Json()
    {
        if (ClearingBrokerId is null || ClearingBrokerId == Guid.Empty || ClearingBrokerRevision is null or <= 0 ||
            (ExecutingBrokerId is null) != (ExecutingBrokerRevision is null) || ExecutingBrokerId == Guid.Empty || ExecutingBrokerRevision is <= 0 ||
            PositionEffect is not (null or ExecutionBrokers.Open or ExecutionBrokers.Close))
            throw new MarketDataException("execution_brokers",
                "Select a clearing broker version, an executing broker with its version or none, and open, close or no position effect.");
        return JsonSerializer.Serialize(new
        {
            clearingBrokerId = ClearingBrokerId,
            clearingBrokerRevision = ClearingBrokerRevision,
            executingBrokerId = ExecutingBrokerId,
            executingBrokerRevision = ExecutingBrokerRevision,
            positionEffect = PositionEffect
        });
    }

    internal async Task Validate(Npgsql.NpgsqlConnection connection, Guid catalog, DateTimeOffset executed, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection, "SELECT security.require_execution_brokers($1,$2::jsonb,$3)", catalog, Json(), executed);
        await command.ExecuteNonQueryAsync(ct);
    }

    // A revision without recorded brokers never equals a submission: amending it records them.
    internal bool Same(JsonElement row) => row.GetProperty("brokers_recorded").GetBoolean() &&
        row.OptionalText("clearing_broker_id") == ClearingBrokerId?.ToString() && Revision(row, "clearing_broker_revision") == ClearingBrokerRevision &&
        row.OptionalText("executing_broker_id") == ExecutingBrokerId?.ToString() && Revision(row, "executing_broker_revision") == ExecutingBrokerRevision &&
        row.OptionalText("position_effect") == PositionEffect;

    static int? Revision(JsonElement row, string name) =>
        row.OptionalText(name) is { } value ? int.Parse(value, CultureInfo.InvariantCulture) : null;
}

internal static class ExecutionBrokers
{
    internal const string Open = "open", Close = "close";

    // Columns and joins for a revision read whose revision rows are aliased as `alias`.
    internal const string Columns = """
        eb.trade_id IS NOT NULL AS brokers_recorded,eb.clearing_broker_id,eb.clearing_broker_revision,cb.code AS clearing_broker_code,cb.name AS clearing_broker_name,
        eb.executing_broker_id,eb.executing_broker_revision,xb.code AS executing_broker_code,xb.name AS executing_broker_name,eb.position_effect
        """;
    internal static string Joins(string alias) => $"""
        LEFT JOIN trading.execution_brokers eb ON(eb.catalog_id,eb.trade_id,eb.revision)=({alias}.catalog_id,{alias}.trade_id,{alias}.revision)
        LEFT JOIN trading.counterparties cb ON(cb.catalog_id,cb.id,cb.revision)=(eb.catalog_id,eb.clearing_broker_id,eb.clearing_broker_revision)
        LEFT JOIN trading.counterparties xb ON(xb.catalog_id,xb.id,xb.revision)=(eb.catalog_id,eb.executing_broker_id,eb.executing_broker_revision)
        """;

    // A drafted repeat of the revision's brokers, without its position effect, which the person states; null without brokers.
    internal static ExecutionBrokerSubmission? Recorded(JsonElement row)
    {
        if (!row.GetProperty("brokers_recorded").GetBoolean()) return null;
        int? Revision(string name) => row.OptionalText(name) is { } value ? int.Parse(value, CultureInfo.InvariantCulture) : null;
        return new(row.Id("clearing_broker_id"), Revision("clearing_broker_revision"),
            row.OptionalText("executing_broker_id") is { } executing ? Guid.Parse(executing) : null, Revision("executing_broker_revision"), null);
    }

    // The revision's brokers as the editor shows them, or null when the revision predates D494.
    internal static object? State(JsonElement row)
    {
        if (!row.GetProperty("brokers_recorded").GetBoolean()) return null;
        object Party(string prefix) => new
        {
            id = row.Id(prefix + "_id"),
            revision = int.Parse(row.Text(prefix + "_revision"), CultureInfo.InvariantCulture),
            code = row.OptionalText(prefix + "_code") ?? throw Unavailable(),
            name = row.OptionalText(prefix + "_name") ?? throw Unavailable()
        };
        return new
        {
            clearingBroker = Party("clearing_broker"),
            executingBroker = row.OptionalText("executing_broker_id") is null ? null : Party("executing_broker"),
            positionEffect = row.OptionalText("position_effect")
        };
    }

    static MarketDataException Unavailable() =>
        new("execution_brokers", "An exact retained broker reference is unavailable in this context.");
}
