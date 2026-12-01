using System.Collections.Immutable;
using System.Text.Json;
using Npgsql;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.Shared.Temporal;

internal static class GasCompositionReadChecks
{
    internal static async Task Run()
    {
        using var connection = new NpgsqlConnection();
        using var other = new NpgsqlConnection();
        var at = DateTimeOffset.Parse("2040-01-10T17:00:00Z");
        var frame = new InputFrame(Guid.NewGuid(), "Synthetic read", at, new(2040, 1, 10), [],
            ImmutableDictionary<string, ImmutableArray<Guid>>.Empty, Guid.NewGuid());
        var trade = Guid.NewGuid(); var first = Guid.NewGuid(); var next = Guid.NewGuid();
        JsonElement Row(object value) => JsonSerializer.SerializeToElement(value);
        GasPosition Position(Guid instrument, int revision) => new(Row(new {
            trade_id = trade, instrument_id = instrument, binding_revision = revision }), default, []);
        var read = new GasCompositionReads(connection, frame,
            [Row(new { trade_id = trade, instrument_id = next, revision = 2 }),
             Row(new { trade_id = trade, instrument_id = first, revision = 1 })],
            [Row(new { instrument_id = first, slot = 0, quantity = "10" }),
             Row(new { instrument_id = next, slot = 0, quantity = "20" })]);
        var old = read.Inputs(connection, frame, Position(first, 1));
        var current = read.Inputs(connection, frame, Position(next, 2));
        if (old.Header.GetProperty("revision").GetInt32() != 1 || current.Header.GetProperty("revision").GetInt32() != 2 ||
            old.Terms.Single().GetProperty("quantity").GetString() != "10" || current.Terms.Single().GetProperty("quantity").GetString() != "20")
            throw new Exception("Batching combined the terms of distinct amendment bindings.");
        foreach (var missing in new[] { Position(first, 2), Position(next, 1), Position(Guid.NewGuid(), 1) })
        {
            try { _ = read.Inputs(connection, frame, missing); }
            catch (MarketDataException e) when (e.Code == "gas_composition_input") { continue; }
            throw new Exception("An unread exact revision acquired another binding's terms.");
        }
        foreach (var changed in new[] { frame with { ContextId = Guid.NewGuid() }, frame with { At = at.AddDays(1) }, frame with { ContextId = null } })
            Refuse(() => read.Inputs(connection, changed, Position(first, 1)));
        Refuse(() => read.Inputs(other, frame, Position(first, 1)));
        var fixture = PreviewDataChecks.Fixture(1);
        var data = new PreviewData(fixture.Manifest, fixture.Definitions, fixture.References, []);
        var different = new PreviewData(fixture.Manifest, fixture.Definitions, fixture.References, []);
        var calls = 0;
        Task<ImmutableArray<JsonElement>> Assignments() => Task.FromResult<ImmutableArray<JsonElement>>([Row(new { read = ++calls })]);
        _ = await read.Assignments(connection, frame, data, null, Assignments, CancellationToken.None);
        _ = await read.Assignments(connection, frame, data, null, Assignments, CancellationToken.None);
        _ = await read.Assignments(connection, frame, different, null, Assignments, CancellationToken.None);
        _ = await read.Assignments(connection, frame, data, Guid.NewGuid(), Assignments, CancellationToken.None);
        if (calls != 3 || read.AssignmentReads != 3) throw new Exception("Only the same exact data and setup may share assignments.");
        var cancelledSetup = Guid.NewGuid();
        using var stop = new CancellationTokenSource();
        try
        {
            await read.Assignments(connection, frame, data, cancelledSetup, () => { stop.Cancel(); return Assignments(); }, stop.Token);
            throw new Exception("Cancellation after the database read populated the input cache.");
        }
        catch (OperationCanceledException) { }
        _ = await read.Assignments(connection, frame, data, cancelledSetup, Assignments, CancellationToken.None);
        if (calls != 5 || read.AssignmentReads != 4) throw new Exception("An interrupted assignment read was reused.");
        Console.WriteLine("PASS gas input batching: amendment bindings stay distinct; unknown revisions, another connection or financial context cannot reuse inputs");
        Console.WriteLine("PASS gas setup reuse: exact data/setup isolation and cancellation after loading cannot populate the cache");
    }

    private static void Refuse(Action read)
    {
        try { read(); }
        catch (TemporalException e) when (e.Code == "temporal_context") { return; }
        throw new Exception("Gas inputs crossed an admitted read boundary.");
    }
}
