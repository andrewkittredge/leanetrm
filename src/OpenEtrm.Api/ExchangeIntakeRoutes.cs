namespace OpenEtrm.Api;

public static class ExchangeIntakeRoutes
{
    public static void MapExchangeIntake(
        this RouteGroupBuilder api,
        PreviewDatabase database,
        CustomCurveOperation operation,
        bool syntheticImportEnabled)
    {
        api.MapGet("/exchange-intake", (Func<HttpContext, Task<IResult>>)((HttpContext context) =>
            operation(context, "ReadMarketData", ContextVersions.CatalogueSnapshot(context.Request.Query),
                async (connection, pin, ct) => Results.Ok(await new ExchangeIntakeStore(database, syntheticImportEnabled).Read(connection, pin, ct)))));

        api.MapPost("/exchange-intake/mappings/save", (HttpContext context, ExchangeContractMappingSaveRequest request) =>
            operation(context, "ImportObservations", null,
                async (connection, _, ct) =>
                {
                    context.Items["exchange_intake_attempted"] = true;
                    return Results.Ok(await new ExchangeIntakeStore(database, syntheticImportEnabled).SaveMapping(connection, request, ct));
                }));

        api.MapPost("/exchange-intake/synthetic/settlements", (HttpContext context, SyntheticSettlementImportRequest request) =>
            operation(context, "ImportObservations", null,
                async (connection, _, ct) =>
                {
                    context.Items["exchange_intake_attempted"] = true;
                    return Results.Ok(await new ExchangeIntakeStore(database, syntheticImportEnabled).ImportSyntheticSettlements(connection, request, ct));
                }));

        api.MapPost("/exchange-intake/settlements/promote", (HttpContext context, PromoteExchangeSettlementRequest request) =>
            operation(context, "ImportObservations", null,
                async (connection, _, ct) =>
                {
                    context.Items["exchange_intake_attempted"] = true;
                    return Results.Ok(await new ExchangeIntakeStore(database, syntheticImportEnabled).PromoteSettlement(connection, request, ct));
                }));

        api.MapPost("/exchange-intake/synthetic/clearing-statements", (HttpContext context, SyntheticClearingStatementImportRequest request) =>
            operation(context, "ImportObservations", null,
                async (connection, _, ct) =>
                {
                    context.Items["exchange_intake_attempted"] = true;
                    return Results.Ok(await new ExchangeIntakeStore(database, syntheticImportEnabled).ImportSyntheticClearingStatement(connection, request, ct));
                }));

        api.MapPost("/exchange-intake/clearing-statements/reconcile", (HttpContext context, ReconcileClearingStatementRequest request) =>
            operation(context, "ReadMarketData", request.SnapshotId,
                async (connection, pin, ct) => Results.Ok(await new ExchangeIntakeStore(database, syntheticImportEnabled).ReconcileClearingStatement(connection, pin, request, ct))));
    }
}
