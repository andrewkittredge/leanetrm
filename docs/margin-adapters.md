# Margin methodology adapters and synthetic proxies

Status: managed margin adapter interfaces, clean-room local evaluators
(`OpenEtrm.MarketData.Margin`), external HTTP/JSON proxy clients and
explicitly synthetic loopback proxies (`OpenEtrm.Api.Margin`) are
**merged on master in PR #468** (D519), without hosted deployment. This fulfills the managed adapter
boundary proposed in
[cross-trade netting and cross margining](cross-trade-netting-margin-design.md#margin-methodology-adapters).
On branch `exchange-intake-workspace` (D527, pending PR #471), persisted clearing
statements and local-only synthetic CME SPAN 2 / ICE IRM 2 statement
reconciliation are wired into `Markets → Exchange intake` (gated off in hosted
mode). Database persistence of bilateral margin agreements, clearing accounts,
retained assessments, margin calls, collateral movements, dedicated margin/collateral
UI screens and official clearing-house conformance certification remain
**planned** work (Phases D–G of the
[netting and margin plan](cross-trade-netting-margin-plan.md)).

## Licensing, provenance and non-fallback rules

1. **Zero proprietary software or parameters:** this public Apache-2.0
   repository ships no PC-SPAN binaries, CME CORE / SPAN 2 SDKs or parameter
   files, ICE IRM SDKs or parameter packages, copyrighted ISDA SIMM calibration
   weights, or real clearing portfolios.
2. **Explicit provenance on every receipt (`MarginResultKind`):**
   - `ExternalMethodologyCalculation` — returned by a user-configured, licensed
     HTTPS external engine (CME SPAN 2 / CORE, ICE IRM 1/2, external SIMM).
   - `ExternalStatedRequirement` — imported from an official clearing/FCM
     statement (`IsOfficialClearingStatement = true` is allowed **only** for
     this kind).
   - `QualifiedLocalReproduction` — reserved for a separately certified local
     reproduction that passes official reference-portfolio conformance.
   - `InternalEstimate` — internal analytical calculation (e.g., BCBS–IOSCO
     standardized schedule or internal scenario scan).
   - `SyntheticProxy` — explicitly synthetic loopback proxy or synthetic
     parameter evaluation for local development and TDD.
3. **Strict non-fallback and centralized validation (`MarginAssessment`):**
   - Calling any synthetic proxy adapter requires `request.AllowSyntheticProxy == true`;
     otherwise it refuses with `margin_proxy_not_permitted`.
   - An official-mode external adapter (`AllowSyntheticLoopback == false`)
     requires non-loopback HTTPS, refuses HTTP 401/403/429/204/5xx
     (`margin_authentication`, `margin_entitlement`, `margin_rate_limit`,
     `margin_provider_unavailable`) and refuses any response carrying
     `X-OpenEtrm-Synthetic-Proxy` in response, content or trailing headers.
   - [`MarginAssessment.CalculateAsync`](../src/OpenEtrm.MarketData/Margin/MarginAdapterRegistry.cs)
     and `MarginAdapterRegistry.CalculateAsync` dispatch strictly by exact
     `(adapterId, MethodFamily)`, verify request/receipt identity, input digest,
     declared provenance, synthetic opt-in and knowledge-cutoff bounds, and
     **never** fall back from a failing official adapter to a local evaluator or
     synthetic proxy.
4. **Clearing statements and collateral remain separate:** every calculator
   receipt sets `IsOfficialClearingStatement = false`. Margin calculators do not
   settle trades, alter native futures variation-margin basis, issue calls or
   move collateral.

## Supported adapters and contracts

| Method family | Adapter | Where | Permitted `MarginResultKind` | Notes |
| --- | --- | --- | --- | --- |
| `CmeSpanLegacy` | `SpanRiskArrayEvaluator` + `SpanRiskArrayParser` | `OpenEtrm.MarketData.Margin` | `SyntheticProxy`, `InternalEstimate` | Clean-room 16-scenario exact-rational (`SignedRatio`) risk-array evaluator (`clean_room_span_risk_array_v1`): scanning risk, explicit extreme-move cover fraction, intra-commodity calendar spread tiers, spot/delivery charges, inter-commodity spread credits, net-short Short Option Minimum (SOM) floor, optional explicit NOV policy (per-leg isolated in gross accounts without customer cross-netting), maintenance-to-initial ratio, exact `MaturityPeriod`/option-term verification, strict `EffectiveDate` and `RetrievedAtUtc <= KnowledgeCutoffUtc` validation. Parses clean-room `OPENETRM_SYNTHETIC_SPAN_PA_V1` packages; integrators with licensed exchange files map them privately into `SpanRiskArrayPackage`. |
| `CmeSpan2` | `CmeSpan2MarginAdapter` + `SyntheticCmeSpan2ProxyHandler` | `OpenEtrm.Api.Margin` | `ExternalMethodologyCalculation` (non-loopback HTTPS live), `SyntheticProxy` (loopback) | Clean-room REST/JSON proxy client for a user-configured licensed CME SPAN 2 / CORE API (`cme_span2_api_v1`), transmitting explicit `valuationAtUtc`/`knowledgeCutoffUtc`, checking negative amounts before rounding, enforcing `publishedAtUtc <= knowledgeCutoffUtc` (or strictly prior `publicationDate` when untimestamped) and verifying complete offset-group coverage. Synthetic loopback proxy models intra-group diversification strictly within declared `OffsetGroupCode`, plus liquidity and concentration add-ons, with zero cross-group offsetting. |
| `IceIrm1`, `IceIrm2` | `IceIrmMarginAdapter` + `SyntheticIceIrmProxyHandler` | `OpenEtrm.Api.Margin` | `ExternalMethodologyCalculation` (non-loopback HTTPS live), `SyntheticProxy` (loopback) | Clean-room REST/JSON proxy client for user-configured licensed ICE Clear IRM 1 (`ice_irm1_api_v1`) and IRM 2 (`ice_irm2_api_v1`) margin engines sharing the same pre-rounding negativity, `publishedAtUtc` cutoff and full group-coverage parser, paired with a deterministic synthetic loopback proxy supporting both IRM 1 (scan + calendar spread) and IRM 2 (filtered historical risk + liquidity/concentration add-ons). |
| `InternalScenarioScan` | `NativeScenarioScanMarginAdapter` + `SyntheticScenarioMarginDemo` | `OpenEtrm.MarketData.Margin` | `SyntheticProxy`, `InternalEstimate` | Binds explicitly to dated contract coordinates (`ExchangeCode`/`ProductCode`/`ContractCode`/`MaturityPeriod`), verifies D375 `MarketSnapshot` vs `FuturesSettlementFact` observation coherence, and reprices real `FuturesMarketBinding` / `FuturesMarginState` holdings once through LeanETRM's native `RiskEngine.Prepare` + `RiskEngine.CalculateExact` under shared `QuoteBump` shocks (`native_futures_pv_scenario_scan_v1`), taking `max(0, Base - Up, Base - Down)` with separate gross vs net handling. Exercised offline via `dotnet run --project tools/OpenEtrm.ExchangeDemo -- both both` (synthetic CME `80 → 84` = `160 → 168 XTS`; synthetic ICE `50 → 55` = `75 → 82.5 XTS` across explicit D375 knowledge cutoffs). |
| `IsdaSimm` | `IsdaSimmMarginAdapter` (local Delta) & `ExternalSimmMarginAdapter` + `SyntheticSimmProxyHandler` (HTTP CRIF) | `OpenEtrm.MarketData.Margin` & `OpenEtrm.Api.Margin` | Local: `SyntheticProxy` / `InternalEstimate`; HTTP: `ExternalMethodologyCalculation` / `SyntheticProxy` | Local adapter implements scale-normalized variance-covariance Delta sensitivity bucket aggregation with concentration scaling using deterministic 30-digit fixed-point `LatticeDecimal.Sqrt()` (converted directly to `ExactMoney` without double rounding) over caller-supplied `SimmParameterSchedule` (`PublishedAtUtc <= KnowledgeCutoffUtc`, zero ISDA calibration weights); refuses `Vega`/`Curvature` and multi-tenor IR/Credit curve netting instead of collapsing them. Both local and external HTTP adapters require netted bilateral scope (`grossPositionMargined = false`), separate `Posted` and `Received` directions, currency parity and at least one sensitivity per manifest position (`CoveredPositionIds` never stamps uncovered positions). |
| `BilateralStandardizedSchedule` | `StandardizedScheduleMarginAdapter` | `OpenEtrm.MarketData.Margin` | `InternalEstimate`, `SyntheticProxy` | Public BCBS–IOSCO standardized schedule formula `NetIM = GrossWeight * GrossIM + NgrWeight * NGR * GrossIM` computed in exact rational `ExactMoney`, binding `NetToGrossRatio` explicitly to netted `Posted` or `Received` direction (`grossPositionMargined = false`) with explicit `PublishedAtUtc <= KnowledgeCutoffUtc`. |

## Offline synthetic demo CLI

Run the zero-database, zero-credential temporal settlement-correction and native
futures PV scenario-scan demo locally:

```sh
dotnet run --project tools/OpenEtrm.ExchangeDemo -- both both
```

Arguments: `<cme|ice|both> <original|corrected|both>`. Prints JSON receipts with
synthetic `XTS` prices, D375 knowledge cutoffs, native `base-pv`/`down-pv`/`up-pv`
breakdowns, `SyntheticProxy` provenance and canonical SHA-256 digests.

## Receipt and reconciliation contract

Every `MarginAssessment.CalculateAsync` / `IMarginMethodologyAdapter.CalculateAsync` call produces an immutable
`MarginAssessmentReceipt` carrying:

- Exact `RequestId`, `AdapterId`, `MethodFamily`, `MethodVersion`,
  `ParameterSetVersion`, `SoftwareVersion` and `ResultKind`.
- Distinct `EffectiveDate` and `PublicationDate`, plus strict UTC
  `ValuationAtUtc` and `KnowledgeCutoffUtc`.
- Exact `MarginAccountScope` (legal entity, clearing house, clearing firm,
  counterparty, account code, segregation class, program version, direction and
  gross/net flag).
- Exact currency-checked `ExactMoney` totals (`InitialMargin`, optional
  `MaintenanceMargin`, optional `IntermediaryAddOn`, `TotalRequirement`),
  per-group `MarginGroupBreakdown` (displaying standalone, portfolio and signed
  offset difference `Portfolio - Standalone`, never a promised saving) and
  component lines.
- Complete `CoveredPositionIds`, canonical `InputSha256`, `OutputSha256` and
  retained `SourceDocuments`.

External clearing statements fetched via `IClearingStatementConnector` reconcile
against assessed margin receipts via
`ClearingStatementReconciler.Reconcile`, keeping position coverage, segregation
class, business date and `(Component, Currency)` variances explicit.

## Clean-room local SPAN risk-array format (`OPENETRM_SYNTHETIC_SPAN_PA_V1`)

`SpanRiskArrayParser.Parse` accepts a line-delimited text format for synthetic
fixtures or private post-mapping of licensed risk-array files:

- `HEADER|OPENETRM_SYNTHETIC_SPAN_PA_V1|<exchangeGroup>|<effectiveDate>|<publicationDate>|<paramVersion>|<ISO-currency>|<extremeMoveCover>|<maintToInitialRatio>|<EXCLUDE_NOV|APPLY_NOV_CREDIT>`
- `CC|<combinedCommodityCode>|<shortOptionMinimumPerLot>|<spotMonthChargePerLot>`
- `CONTRACT|<ccCode>|<exchange>|<product>|<contract>|<maturity>|<FUT|OPT|SWAP>|<C|P|empty>|<strike|empty>|<tierInt>|<Y|N>|<compositeDelta>|<16 comma-separated exact scenario losses>`
- `INTRA_SPREAD|<ccCode>|<tierA>|<tierB>|<chargePerSpread>`
- `INTER_CREDIT|<groupA>|<groupB>|<ratioA>|<ratioB>|<creditRateIn0To1>`

Malformed records, wrong scenario counts, duplicate contracts, invalid cover
fractions or undeclared combined commodities fail closed with
`margin_parameter_format`.

## Remaining work (not implemented by D519 / D527)

- PostgreSQL persistence for bilateral margin agreements, clearing accounts,
  retained margin assessments, margin calls, disputes and collateral movements
  (Phases D–F; external clearing statements and local synthetic CME/ICE
  reconciliation are persisted in D527).
- Official qualification of live CME SPAN 2, ICE IRM 2 or licensed ISDA SIMM
  endpoints against authorized reference portfolios and data entitlements
  (Phase G).
- Dedicated bilateral/cleared margin-call and collateral browser UI workspaces
  and scheduled/queued margin assessment jobs.
