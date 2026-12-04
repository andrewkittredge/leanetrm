# Exchange, market-data and clearing connectors

Status: managed domain interfaces (`OpenEtrm.MarketData.Connectors`), clean-room wire
adapters (`OpenEtrm.Api.Connectors`), explicitly synthetic loopback proxies and
managed verification checks are **implemented locally on this branch** (D519).
Database staging/persistence tables, automated booking/publication workers, UI
screens, live exchange sandbox qualification and hosted deployment remain
**planned** work; this implementation adds no schema migrations or external
runtime dependencies.

## Licensing and clean-room boundary

LeanETRM is published under the Apache-2.0 license. That source license grants
**no exchange API access, market-data redistribution rights, clearing-house
connectivity or vendor methodology license**.

- **Zero proprietary artifacts:** this repository ships no proprietary exchange
  SDKs, binaries, restricted XSD/FIX data dictionaries, copyrighted parameter
  files, real settlement histories or credentials.
- **Public-convention clean-room adapters:** wire parsers implement clean-room
  handling of public protocol concepts (FIXML 5.0 SP2 `TrdCaptRpt`, FIX 4.4
  `35=AE` framing with `BodyLength`/`CheckSum` verification, bounded HTTPS/JSON
  intake) alongside wrappers over existing reference and ISO power collectors.
- **Explicit synthetic loopback proxies:** each connector family ships with an
  in-process synthetic `HttpMessageHandler` proxy (`Synthetic*ProxyHandler`)
  containing only neutral, explicitly synthetic future-dated examples. Synthetic
  proxies require explicit opt-in (`AllowSyntheticLoopback: true`), restrict
  endpoints to loopback hosts (`127.0.0.1` / `localhost`), emit
  `X-OpenEtrm-Synthetic-Proxy: true` and stamp
  `ConnectorProvenanceKind.SyntheticProxy`. Official-mode adapters refuse any
  response carrying `X-OpenEtrm-Synthetic-Proxy` rather than accepting a proxy
  as an official exchange feed.
- **Non-affiliation:** references to CME, NYMEX, ICE, IFED, IFEU, CME Clearing,
  ICE Clear, PJM and ERCOT identify public markets and venues only; no
  affiliation, endorsement or certification is implied.

## Unified connector interfaces

All provider-agnostic contracts live in `src/OpenEtrm.MarketData/Connectors/` so
domain code stays isolated from HTTP, XML, FIX or provider-specific DTOs:

| Interface | Domain responsibility | Implemented adapters (`src/OpenEtrm.Api/Connectors/`) | Synthetic loopback proxy |
| --- | --- | --- | --- |
| `IExchangeTradeCaptureConnector` | Execution / STP trade capture intake (`TradeCaptureQuery` -> `TradeCaptureBatch`) | `CmeStpTradeCaptureAdapter` (FIXML `TrdCaptRpt`), `IceTradeCaptureAdapter` (FIX 4.4 `35=AE`), `BrokerDropCopyTradeCaptureAdapter` (`openetrm_trade_capture_v1` JSON for arbitrary venues/FCMs) | `SyntheticCmeStpProxyHandler`, `SyntheticIceTradeCaptureProxyHandler`, `SyntheticBrokerDropCopyProxyHandler` |
| `IMarketSettlementConnector` | Daily settlement, final contract settlement and index-fixing intake (`SettlementPriceQuery` -> `SettlementPriceBatch`) | `CmeSettlementPriceAdapter`, `IceSettlementPriceAdapter` | `SyntheticCmeSettlementProxyHandler`, `SyntheticIceSettlementProxyHandler` |
| `IIntervalPriceConnector` | Sub-hourly / hourly ISO/RTO power price intake (`IntervalPriceQuery` -> `IntervalPriceBatch`) | `IsoPowerIntervalConnector` (wraps existing [`PowerPriceClient`](../src/OpenEtrm.Api/PowerPriceClient.cs) for PJM & ERCOT and future ISOs) | Loopback `HttpMessageHandler` in checks |
| `IReferenceDataConnector` | Unqualified venue product/contract reference intake (`ReferenceCaptureRequest` -> `ReferenceCaptureResult`) | `CmeReferenceDataConnector` (wraps [`CmeReferenceCapture`](../src/OpenEtrm.Api/CmeReferenceCapture.cs)), `IceReferenceDataConnector` (wraps [`IceReferenceCapture`](../src/OpenEtrm.Api/IceReferenceCapture.cs)) | Existing CME/ICE offline capture fixtures |
| `IClearingStatementConnector` | EOD clearing-house / FCM position, VM and IM statement intake (`ClearingStatementQuery` -> `ClearingStatementBatch`) | `CmeClearingStatementAdapter`, `IceClearingStatementAdapter` | `SyntheticCmeClearingStatementProxyHandler`, `SyntheticIceClearingStatementProxyHandler` |

## Shared safety, provenance and D238 idempotency contracts

Every connector intake follows the same fail-closed guarantees, enforced centrally
by [`ExchangeConnectors`](../src/OpenEtrm.MarketData/Connectors/ExchangeConnectors.cs)
for both built-in adapters and future installation-owned plugins:

1. **Exact provenance receipts (`ConnectorBatchReceipt`):** every batch records
   `ConnectorId`, `ProviderCode`, `ProvenanceKind` (`OfficialExchangeApi`,
   `OperatorRetainedFile`, `SyntheticProxy`), explicit `RequestId`, strict UTC
   `StartedAtUtc` / `CompletedAtUtc` (`>= 1970-01-01T00:00:00Z`, microsecond
   precision), canonical `InputSha256` / `OutputSha256`, retained raw
   `ConnectorEvidenceDocument` SHA-256 digests and `TradingEnabled = false`.
   Raw intake never activates products, books trades or publishes market closes
   by itself.
2. **D238 execution idempotency (`TradeCaptureReconciler.Classify`):**
   - Exact same `(ProviderCode, ExchangeCode, ExecutionId, RevisionNumber)` with
     identical canonical `EconomicPayloadSha256` -> `IdempotentDuplicate` (no-op).
   - Same `(ProviderCode, ExchangeCode, ExecutionId, RevisionNumber)` with a
     different economic payload -> structured refusal `connector_execution_conflict`.
   - Higher `RevisionNumber` (across prior known records or within the same
     batch) -> `RevisionUpdate`.
   - Earlier `RevisionNumber` behind a higher known or earlier in-batch revision
     -> `connector_execution_conflict`.
3. **Date-only vs UTC instant fidelity:** `CapturedTradeExecution.ExecutedAtUtc`
   and `ExternalClearingStatement.AsOfUtc` parse strictly via `TradingInstant.Parse`
   (requiring explicit `Z` or `+00:00`, never date-only or host-local strings).
   `CapturedSettlementPrice.ObservedAtUtc` remains `null` when an exchange feed
   reports only a business date; connectors never invent a midnight UTC instant.
4. **Scope & immutability enforcement:** domain query/record types are getter-only
   immutable records (preventing partial `with`-expression invariant bypasses).
   Adapters and `ExchangeConnectors` reject returned executions, settlements or
   statements whose provider, exchange, account, clearing house, clearing firm,
   product list, business date or UTC window disagrees with the caller's explicit
   query, and never silently default missing revision numbers or price units.
5. **Transport and parser hardening (`ConnectorHttpGuard`):**
   - Official endpoints require non-loopback HTTPS without embedded URL
     credentials (blocking `localhost`, `*.localhost`, IPv4-mapped IPv6
     loopback, `0.0.0.0`, and `::`, and re-validating final URIs across any
     HTTP redirect); `ExchangeApiConnectionSettings.ToString()` hides secrets
     and credentials reject colons in `ClientId` or control characters.
   - Only complete HTTP `200 OK` responses are accepted; HTTP 401/403/429/204/206/5xx,
     network errors, mid-stream interruptions and client timeouts map to
     `connector_authentication`, `connector_entitlement`,
     `connector_rate_limit` and `connector_unavailable` without leaking raw
     provider error bodies.
   - Official mode refuses `X-OpenEtrm-Synthetic-Proxy` in response, content or
     trailing headers (including wrapped `PowerPriceClient` and
     `CmeReferenceCapture` paths).
   - JSON responses reject duplicate object properties, validate nested array
     element object kinds and obey explicit byte and record limits.
   - XML (FIXML) parsing disables DTD processing and external resolvers
     (`DtdProcessing.Prohibit`, `XmlResolver = null`), rejects unrecognized or
     mixed `<FIXML>`/`<Batch>` elements (such as ack/error elements), requires
     an explicit `Complete="true"|"false"` attribute, rejects multiple
     `<Batch>`/`<Instrmt>`/`<RptSide>` elements and rejects duplicate party roles.
   - FIX 4.4 parsing verifies exact `8=FIX.4.4`, canonical positive `9=BodyLength`,
     third-field `35=AE`, canonical positive tag numbers without leading zeros,
     explicit clearing house tag `9002` (never silently defaulted), and mod-256
     `10=CheckSum` over wire bytes, rejecting empty bodies, duplicate tags and
     unsupported pagination cursors.
   - `ExchangeConnectors.FetchIntervalsAsync` and `IntervalPriceBatch` enforce
     provider parity, exact `IntervalMinutes` duration, `PowerClock` operating-day
     window containment and non-overlapping UTC intervals; `CaptureReferenceAsync`
     verifies provider and requested product scope.
6. **Clearing statement reconciliation (`ClearingStatementReconciler.Reconcile`):**
   verifies exact clearing house, clearing firm, account, segregation class
   (`ClearingAccountClass`) and business date before comparing positions
   (`Matched`, `QuantityMismatch`, `PriceMismatch`, `VariationMarginMismatch`,
   `MissingInStatement`, `MissingInBook`) and margin components per
   `(Component, Currency)`. Missing coverage yields `CoverageIncomplete` rather
   than inventing zero; mismatches never silently substitute an internal estimate
   for an external statement.

## Integrating an additional exchange, broker or ISO

- **New execution venue or FCM:** implement `IExchangeTradeCaptureConnector` (or
  configure `BrokerDropCopyTradeCaptureAdapter` if a bridge emits
  `openetrm_trade_capture_v1` JSON), validate exact scope and UTC timestamps,
  and pass batches through `TradeCaptureReconciler.Classify`.
- **New settlement feed:** implement `IMarketSettlementConnector`, map exact
  `ObservationRole` and `PublicationState`, preserve `null` for date-only feeds,
  and keep `TradingEnabled = false` until reviewed publication.
- **New ISO/RTO power market:** implement `IIntervalPriceConnector` reusing
  `PowerClock`, `PriceUnit` and complete DST-aware operating-day interval checks.
- **New clearing house:** implement `IClearingStatementConnector` and reconcile
  explicitly with `ClearingStatementReconciler.Reconcile`.

## Remaining work (not implemented by this increment)

- Persisted intake queues, reference-code-to-`ReferenceKey` mapping tables and
  reviewed trade-booking / observation-publication workflows (requires separate
  PostgreSQL migrations and authorization gates).
- Persistent FIX session management (logon/heartbeat/sequence-gap resend) for
  streaming ICE/CME sessions beyond HTTP batch/file intake.
- Live qualification against licensed CME/ICE/FCM sandboxes with private
  installation credentials and verified data entitlements.
