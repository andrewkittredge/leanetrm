# Exchange, market-data and clearing connectors

Status:
- Managed domain interfaces (`OpenEtrm.MarketData.Connectors`), clean-room wire
  adapters (`OpenEtrm.Api.Connectors`), explicitly synthetic loopback proxies
  and managed verification checks are merged in PR #468 (D519).
- Persisted PostgreSQL staging for settlements and clearing statements
  (`db/migrations/0477_exchange_intake.sql`), explicit contract mappings,
  reviewed atomic promotion into native `market_data.observations` (with linked
  `corrects_id` chains), clearing-statement reconciliation endpoints and the
  `Markets → Exchange intake` shared-table workspace are **implemented locally
  on stacked branch `exchange-intake-workspace`** (D527), verified against stock
  PostgreSQL 19.0 and headless Chrome.
- This branch includes pending PR #469; its EOD migrations precede intake
  migration 0477. PRs #468 and #463 are already merged. Merge #469 first; see
  [integration qualification](verification.md#exchange-intake-integration-and-frontend-ci-d527).
- Persisted trade-capture STP staging and reviewed trade booking, live
  book-position clearing reconciliation, persistent FIX sessions, live exchange
  sandbox qualification and hosted deployment remain **planned** work.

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
  containing only neutral, explicitly synthetic examples. Synthetic proxies
  require explicit opt-in (`AllowSyntheticLoopback: true`), restrict endpoints
  to loopback hosts (`127.0.0.1` / `localhost`), emit
  `X-OpenEtrm-Synthetic-Proxy: true` and stamp
  `ConnectorProvenanceKind.SyntheticProxy`. Official-mode adapters refuse any
  response carrying `X-OpenEtrm-Synthetic-Proxy` rather than accepting a proxy
  as an official exchange feed. In hosted mode (`hosted-pilot`), all synthetic
  exchange intake and synthetic margin-proxy API routes are disabled
  (`403 exchange_synthetic_forbidden`) and hidden from the UI.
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

## Persisted exchange intake, native promotion and workspace (D527, local)

Migration [`0477_exchange_intake.sql`](../db/migrations/0477_exchange_intake.sql),
[`ExchangeIntakeStore`](../src/OpenEtrm.Api/ExchangeIntakeStore.cs),
[`ExchangeIntakeRoutes`](../src/OpenEtrm.Api/ExchangeIntakeRoutes.cs) and
[`web/src/exchange-intake.ts`](../web/src/exchange-intake.ts) provide an
end-to-end persisted settlement and clearing-statement staging workflow inside
the `Markets → Exchange intake` workspace:

- **Immutable private relational storage:** six append-only tables in
  `market_data` (`exchange_contract_mappings`, `exchange_intake_batches`,
  `exchange_settlement_revisions`, `exchange_settlement_promotions`,
  `exchange_clearing_statements`, `exchange_intake_requests`) are protected by
  `ROW LEVEL SECURITY` (`private_storage` denying direct runtime `SELECT`) and
  immutability triggers refusing `UPDATE` and `DELETE`.
- **Authority and temporal isolation (D375):** reads require `ReadMarketData`;
  all writes require `ImportObservations` in an editable working context
  (historical contexts return `422 exchange_intake_historical`). Every new row
  allocates a `trading.publications` ordinal so historical knowledge cutoffs
  (`security.operation_trading` + `security.operation_knowledge` +
  `trading.knowledge_receipts`) expose only records certified at or before the
  selected cutoff. Cross-workspace catalog isolation prevents separate
  workspaces from seeing each other's staged intake.
- **D238 command and natural-key idempotency:** write routes decouple retries
  from ephemeral page snapshots (`snapshotId = null` on write pin) and return
  `503 exchange_intake_outcome_unknown` on transport interruption or
  cancellation. Replaying an unchanged `requestId` returns the exact first
  outcome; conflicting payloads for the same `requestId` fail (`409
  exchange_request_conflict`); re-importing unchanged facts under a new
  `requestId` returns existing IDs without inserting phantom batch or
  `trading.publications` rows; revision `N > 1` requires predecessor `N - 1`
  (`409`).
- **Explicit contract mappings and atomic native observation promotion:**
  operators map an external contract key (`providerCode`, `exchangeCode`,
  `productCode`, `contractCode`, `maturityPeriod`, `instrumentKind`, plus
  `optionRight` and `strikePrice` for `FuturesOption`) to a sealed native
  `(definitionRevisionId, seriesId)` and reference `sourceCode` with optimistic
  concurrency (`expectedRevision`). Promoting a staged settlement requires an
  explicit non-future UTC cut instant within 1 day of `businessDate` (matching
  any provider-supplied `observedAtUtc`), verifies quote currency, quote
  multiplier `= 1`, and quote unit compatibility (`422 exchange_promote_unit`
  on mismatch), and writes atomically into native `market_data.observations`
  (invoking native `guard_observation()` clearing-increment and bounds checks).
  Promoting revision `N > 1` requires revision `N - 1` to be promoted first and
  links `corrects_id` on the same series, source and observed UTC instant.
- **Clearing-statement reconciliation API:**
  `POST /api/exchange-intake/clearing-statements/reconcile` reads a single
  visible statement (`read_exchange_clearing_statement`) and runs
  `ClearingStatementReconciler.Reconcile` in `ExplicitInputs` mode or local-only
  `SyntheticMarginProxy` mode (CME SPAN 2 / ICE IRM 2 synthetic proxies).
  `SyntheticMarginProxy` requires either explicit `bookPositions` or explicit
  `useStatementPositionsForMarginProxy: true` (surfacing
  `positionBasis: "StatementReportedPositionsOnly"` in both API and UI),
  enforces USD currency and bounded inputs, and binds the D375 margin cutoff to
  `pin.Context.KnownAt` when pinned.
- **Shared-table workspace (`Markets → Exchange intake`):** uses the shared
  `renderDataGrid` component across four tabs (**Settlements**, **Contract
  mappings**, **Clearing statements**, **Intake batches**), keeping revision
  deltas (`SignedRatio` / `HalfEven18`), totals, validation and reconciliation
  in the managed backend while passing raw numeric values alongside formatted
  `displayRows` for clean numeric sorting and filtering.

### API routes (D527)

| Method & route | Required authority | Purpose |
| --- | --- | --- |
| `GET /api/exchange-intake?snapshotId=…` | `ReadMarketData` | Read visible summary counts, contract mappings, batches, staged settlements (with backend revision deltas and promotion receipts), clearing statements and sealed native series/source choices |
| `POST /api/exchange-intake/mappings/save` | `ImportObservations` (working) | Save/revise an explicit exchange-contract-to-native-series mapping (`expectedRevision` optimistic concurrency) |
| `POST /api/exchange-intake/synthetic/settlements` | `ImportObservations` (working, local preview only) | Import synthetic CME or ICE settlement batches (Rev 1 or Rev 2 correction) via the loopback proxy adapters (`403` in hosted mode) |
| `POST /api/exchange-intake/settlements/promote` | `ImportObservations` (working) | Atomically promote a staged settlement revision into native `market_data.observations` (and linked `corrects_id` chain for Rev `N > 1`) |
| `POST /api/exchange-intake/synthetic/clearing-statements` | `ImportObservations` (working, local preview only) | Import synthetic CME or ICE clearing statements via the loopback proxy adapters (`403` in hosted mode) |
| `POST /api/exchange-intake/clearing-statements/reconcile` | `ReadMarketData` | Reconcile a visible clearing statement using `ExplicitInputs` or (local preview only) `SyntheticMarginProxy` |

## Integrating an additional exchange, broker or ISO

- **New execution venue or FCM:** implement `IExchangeTradeCaptureConnector` (or
  configure `BrokerDropCopyTradeCaptureAdapter` if a bridge emits
  `openetrm_trade_capture_v1` JSON), validate exact scope and UTC timestamps,
  and pass batches through `TradeCaptureReconciler.Classify`.
- **New settlement feed:** implement `IMarketSettlementConnector`, map exact
  `ObservationRole` and `PublicationState`, preserve `null` for date-only feeds,
  and keep `TradingEnabled = false` until reviewed promotion through
  `promote_exchange_settlement`.
- **New ISO/RTO power market:** implement `IIntervalPriceConnector` reusing
  `PowerClock`, `PriceUnit` and complete DST-aware operating-day interval checks.
- **New clearing house:** implement `IClearingStatementConnector` and reconcile
  explicitly with `ClearingStatementReconciler.Reconcile`.

## Remaining work (not implemented by D519–D527)

- Persisted trade-capture STP staging tables (`IExchangeTradeCaptureConnector`),
  external-account-to-book mapping and reviewed trade-booking workflows.
- Live internal book-position extraction into clearing-statement reconciliation
  (the UI explicit-input action currently self-checks the statement baseline
  while custom book positions are accepted via API `ExplicitInputs`).
- Persisted bilateral/cleared margin calls, collateral inventory/custody and
  scheduled connector polling jobs.
- Persistent FIX session management (logon/heartbeat/sequence-gap resend) for
  streaming ICE/CME sessions beyond HTTP batch/file intake.
- Live qualification against licensed CME/ICE/FCM sandboxes with private
  installation credentials and verified data entitlements.
