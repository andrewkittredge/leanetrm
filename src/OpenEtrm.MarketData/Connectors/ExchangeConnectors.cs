namespace OpenEtrm.MarketData.Connectors;

/// <summary>
/// Centralized contract-enforcement facades for all exchange, settlement, interval, clearing and reference connectors.
/// Guarantees that any built-in or private installation-owned adapter obeys provenance, scope, limit, and temporal rules.
/// </summary>
public static class ExchangeConnectors
{
    public static async Task<TradeCaptureBatch> FetchExecutionsAsync(
        IExchangeTradeCaptureConnector connector,
        TradeCaptureQuery query,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (connector is null || connector.Descriptor is null)
            throw new MarketDataException("connector_configuration", "Supply a valid trade capture connector.");
        if (query is null)
            throw new MarketDataException("connector_query", "Supply an explicit trade capture query.");
        if (!connector.Descriptor.SupportedCapabilities.Contains(ConnectorCapability.TradeCapture))
            throw new MarketDataException("connector_configuration", "Connector does not declare TradeCapture capability.");

        var batch = await connector.FetchExecutionsAsync(query, ct);
        ct.ThrowIfCancellationRequested();
        if (batch is null)
            throw new MarketDataException("connector_response", "Connector returned no trade capture batch.");
        ValidateReceipt(connector.Descriptor, batch.Receipt, query.RequestId);
        if (batch.Executions.Length > query.MaximumRecords)
            throw new MarketDataException("connector_limit", "Returned executions exceeded the requested record bound.");
        foreach (var exec in batch.Executions)
        {
            if (exec.ProviderCode != connector.Descriptor.ProviderCode ||
                exec.ExchangeCode != query.ExchangeCode ||
                exec.AccountCode != query.AccountCode ||
                exec.ExecutedAtUtc < query.FromUtc || exec.ExecutedAtUtc > query.ThroughUtc)
                throw new MarketDataException("connector_response", "Returned execution disagrees with descriptor provider or requested scope.");
        }
        return batch;
    }

    public static async Task<SettlementPriceBatch> FetchSettlementsAsync(
        IMarketSettlementConnector connector,
        SettlementPriceQuery query,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (connector is null || connector.Descriptor is null)
            throw new MarketDataException("connector_configuration", "Supply a valid settlement connector.");
        if (query is null)
            throw new MarketDataException("connector_query", "Supply an explicit settlement price query.");
        if (!connector.Descriptor.SupportedCapabilities.Contains(ConnectorCapability.SettlementPrices))
            throw new MarketDataException("connector_configuration", "Connector does not declare SettlementPrices capability.");

        var batch = await connector.FetchSettlementsAsync(query, ct);
        ct.ThrowIfCancellationRequested();
        if (batch is null)
            throw new MarketDataException("connector_response", "Connector returned no settlement batch.");
        ValidateReceipt(connector.Descriptor, batch.Receipt, query.RequestId);
        if (batch.Prices.Length > query.MaximumRecords)
            throw new MarketDataException("connector_limit", "Returned settlements exceeded the requested record bound.");
        var products = query.ProductCodes.ToHashSet(StringComparer.Ordinal);
        foreach (var price in batch.Prices)
        {
            if (price.ProviderCode != connector.Descriptor.ProviderCode ||
                price.ExchangeCode != query.ExchangeCode ||
                !products.Contains(price.ProductCode) ||
                price.BusinessDate != query.BusinessDate ||
                price.Role != query.Role)
                throw new MarketDataException("connector_response", "Returned settlement disagrees with descriptor provider or requested scope.");
        }
        return batch;
    }

    public static async Task<IntervalPriceBatch> FetchIntervalsAsync(
        IIntervalPriceConnector connector,
        IntervalPriceQuery query,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (connector is null || connector.Descriptor is null)
            throw new MarketDataException("connector_configuration", "Supply a valid interval price connector.");
        if (query is null)
            throw new MarketDataException("connector_query", "Supply an explicit interval price query.");
        if (!connector.Descriptor.SupportedCapabilities.Contains(ConnectorCapability.IntervalPrices))
            throw new MarketDataException("connector_configuration", "Connector does not declare IntervalPrices capability.");
        if (!string.Equals(connector.Descriptor.ProviderCode, query.MarketOperator, StringComparison.Ordinal))
            throw new MarketDataException("connector_query", $"Interval connector serves '{connector.Descriptor.ProviderCode}', not '{query.MarketOperator}'.");

        var batch = await connector.FetchIntervalsAsync(query, ct);
        ct.ThrowIfCancellationRequested();
        if (batch is null)
            throw new MarketDataException("connector_response", "Connector returned no interval price batch.");
        ValidateReceipt(connector.Descriptor, batch.Receipt, query.RequestId);

        var expectedDuration = TimeSpan.FromMinutes(query.IntervalMinutes);
        var windowStartUtc = query.Clock.StartOfDay(query.FromDate);
        var windowEndUtc = query.Clock.StartOfDay(query.ThroughDate.AddDays(1));
        var ordered = batch.Intervals.OrderBy(i => i.StartUtc).ToArray();
        for (var i = 0; i < ordered.Length; i++)
        {
            var interval = ordered[i];
            if (interval.Price.Unit != query.Unit)
                throw new MarketDataException("connector_response", "Returned interval price unit disagrees with the requested unit.");
            if ((interval.EndUtc - interval.StartUtc) != expectedDuration)
                throw new MarketDataException("connector_response", "Returned interval duration disagrees with requested IntervalMinutes.");
            if (interval.StartUtc < windowStartUtc || interval.EndUtc > windowEndUtc)
                throw new MarketDataException("connector_response", "Returned interval lies outside the requested operating-date clock window.");
            if (i > 0 && ordered[i - 1].EndUtc > interval.StartUtc)
                throw new MarketDataException("connector_response", "Returned interval price batch contains overlapping intervals.");
        }
        return batch;
    }

    public static async Task<ClearingStatementBatch> FetchStatementsAsync(
        IClearingStatementConnector connector,
        ClearingStatementQuery query,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (connector is null || connector.Descriptor is null)
            throw new MarketDataException("connector_configuration", "Supply a valid clearing statement connector.");
        if (query is null)
            throw new MarketDataException("connector_query", "Supply an explicit clearing statement query.");
        if (!connector.Descriptor.SupportedCapabilities.Contains(ConnectorCapability.ClearingStatements))
            throw new MarketDataException("connector_configuration", "Connector does not declare ClearingStatements capability.");

        var batch = await connector.FetchStatementsAsync(query, ct);
        ct.ThrowIfCancellationRequested();
        if (batch is null)
            throw new MarketDataException("connector_response", "Connector returned no clearing statement batch.");
        ValidateReceipt(connector.Descriptor, batch.Receipt, query.RequestId);
        if (batch.Statements.Length > query.MaximumStatements)
            throw new MarketDataException("connector_limit", "Returned clearing statements exceeded the requested limit.");
        foreach (var stmt in batch.Statements)
        {
            if (stmt.ClearingHouseCode != query.ClearingHouseCode ||
                stmt.ClearingFirmCode != query.ClearingFirmCode ||
                stmt.AccountCode != query.AccountCode ||
                stmt.BusinessDate != query.BusinessDate)
                throw new MarketDataException("connector_response", "Returned clearing statement disagrees with requested clearing house, firm, account or date.");
        }
        return batch;
    }

    public static async Task<ReferenceCaptureResult> CaptureReferenceAsync(
        IReferenceDataConnector connector,
        ReferenceCaptureRequest request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (connector is null || connector.Descriptor is null)
            throw new MarketDataException("connector_configuration", "Supply a valid reference data connector.");
        if (request is null)
            throw new MarketDataException("connector_query", "Supply an explicit reference capture request.");
        if (!connector.Descriptor.SupportedCapabilities.Contains(ConnectorCapability.ReferenceData))
            throw new MarketDataException("connector_configuration", "Connector does not declare ReferenceData capability.");

        var result = await connector.CaptureAsync(request, ct);
        ct.ThrowIfCancellationRequested();
        if (result is null)
            throw new MarketDataException("connector_response", "Connector returned no reference capture result.");
        ValidateReceipt(connector.Descriptor, result.Receipt, request.RequestId);
        if (result.Kind != request.Kind)
            throw new MarketDataException("connector_response", "Reference capture result kind disagrees with the request.");
        var requestedProducts = request.Products.IsEmpty
            ? null
            : request.Products.Select(p => (p.ExchangeCode, p.ProductId)).ToHashSet();
        foreach (var item in result.Items)
        {
            if (item.ProviderCode != connector.Descriptor.ProviderCode)
                throw new MarketDataException("connector_response", "Returned reference item provider disagrees with connector descriptor.");
            if (request.Kind == "instruments" && requestedProducts is not null &&
                !requestedProducts.Contains((item.ExchangeCode, item.ProductId)))
                throw new MarketDataException("connector_response", "Returned reference instrument disagrees with the requested exchange/product scope.");
        }
        return result;
    }

    private static void ValidateReceipt(ConnectorDescriptor descriptor, ConnectorBatchReceipt receipt, Guid expectedRequestId)
    {
        if (receipt.RequestId != expectedRequestId ||
            receipt.ConnectorId != descriptor.ConnectorId ||
            receipt.ProviderCode != descriptor.ProviderCode ||
            receipt.ProvenanceKind != descriptor.ProvenanceKind ||
            receipt.TradingEnabled)
            throw new MarketDataException("connector_receipt", "Batch receipt identity, provenance or non-trading invariant disagrees with connector descriptor and request.");
    }
}
