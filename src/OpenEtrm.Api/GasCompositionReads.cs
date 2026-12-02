using System.Collections.Immutable;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

internal sealed record GasPreparationWork(int ComposedBindings, int HeaderBatches, int TermBatches, int AssignmentReads);

// A bounded batch inside one admitted Blotter read. Native RLS still admits
// every selected revision and component; programs and their authority are read
// separately for every binding. Only exact setup metadata is shared in the batch.
internal sealed class GasCompositionReads(NpgsqlConnection connection, InputFrame frame,
    ImmutableArray<JsonElement> headers, ImmutableArray<JsonElement> terms)
{
    internal const int BatchSize = 32;
    private readonly Dictionary<(PreviewData Data, Guid? Setup), ImmutableArray<JsonElement>> assignments = [];
    internal int AssignmentReads { get; private set; }

    internal static async Task<GasCompositionReads> Read(NpgsqlConnection c, PreviewDatabase database, InputFrame frame,
        ImmutableArray<GasPosition> positions, CancellationToken ct)
    {
        if (positions.Length > BatchSize) throw new ArgumentOutOfRangeException(nameof(positions));
        var selected = positions.Where(p => p.Head.GetProperty("composition").GetBoolean())
            .DistinctBy(p => (p.Trade, p.Binding, p.BindingRevision)).ToArray();
        if (selected.Length == 0) return new(c, frame, [], []);
        var heads = await Headers(c, database.Manifest.CatalogId, selected, ct);
        var members = await Members(c, database.Manifest.CatalogId, selected.Select(p => p.Binding).Distinct().ToArray(), ct);
        return new(c, frame, heads, members);
    }

    internal static Task<ImmutableArray<JsonElement>> Headers(NpgsqlConnection c, Guid catalog, IReadOnlyCollection<GasPosition> selected, CancellationToken ct) =>
        PreviewDatabase.Rows(c, """
            SELECT row_to_json(x)::text FROM (
              SELECT r.*, i.definition_revision_id, i.gas_setup_id,
                trading.gas_exercise_terms(r.catalog_id,r.instrument_id) exercise_rights,
                trading.gas_swing_terms(r.catalog_id,r.instrument_id) swing_terms,
                CASE WHEN r.revision=1 AND t.operation_id=r.operation_id THEN t.request ELSE a.request END request
              FROM unnest($2::uuid[],$3::uuid[],$4::integer[]) wanted(trade_id,instrument_id,revision)
              JOIN trading.gas_trade_revisions r ON r.catalog_id=$1
                AND (r.trade_id,r.instrument_id,r.revision)=(wanted.trade_id,wanted.instrument_id,wanted.revision)
              JOIN trading.gas_instruments i ON (i.catalog_id,i.instrument_id)=(r.catalog_id,r.instrument_id)
              JOIN trading.trades t ON (t.catalog_id,t.id)=(r.catalog_id,r.trade_id)
              LEFT JOIN trading.gas_amendment_commands a ON
                (a.catalog_id,a.operation_id,a.trade_id,a.result_revision,a.changed)=(r.catalog_id,r.operation_id,r.trade_id,r.revision,true)
              WHERE i.composition
            ) x
            """, [catalog, selected.Select(p => p.Trade).ToArray(), selected.Select(p => p.Binding).ToArray(),
                selected.Select(p => p.BindingRevision).ToArray()], ct);

    internal static Task<ImmutableArray<JsonElement>> Members(NpgsqlConnection c, Guid catalog, Guid[] instruments, CancellationToken ct) =>
        PreviewDatabase.Rows(c,
            "SELECT row_to_json(x)::text FROM trading.gas_component_terms x WHERE catalog_id=$1 AND instrument_id=ANY($2::uuid[]) ORDER BY instrument_id,slot",
            [catalog, instruments], ct);

    private void Require(NpgsqlConnection c, InputFrame selected)
    {
        if (!ReferenceEquals(c, connection) || frame.ContextId is null || selected.ContextId != frame.ContextId || selected.At != frame.At)
            throw new OpenEtrm.Shared.Temporal.TemporalException("temporal_context", "Gas input reuse requires the same admitted connection and exact financial context.");
    }

    internal (JsonElement Header, ImmutableArray<JsonElement> Terms) Inputs(NpgsqlConnection c, InputFrame selected, GasPosition position)
    {
        Require(c, selected);
        var matching = headers.Where(h => h.Id("trade_id") == position.Trade && h.Id("instrument_id") == position.Binding &&
            h.Text("revision") == position.BindingRevision.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        if (matching.Length != 1) throw new MarketDataException("gas_composition_input", "The composed gas trade is unavailable.");
        return (matching[0], [.. terms.Where(t => t.Id("instrument_id") == position.Binding)]);
    }

    internal async Task<ImmutableArray<JsonElement>> Assignments(NpgsqlConnection c, InputFrame selected, PreviewData data,
        Guid? setup, Func<Task<ImmutableArray<JsonElement>>> read, CancellationToken ct)
    {
        Require(c, selected); ct.ThrowIfCancellationRequested();
        if (assignments.TryGetValue((data, setup), out var prior)) return prior;
        var rows = await read(); ct.ThrowIfCancellationRequested();
        assignments.Add((data, setup), rows); AssignmentReads++;
        return rows;
    }
}
