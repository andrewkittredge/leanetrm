# Front-to-back practitioner coverage

Product scope: an open source ETRM spanning power, gas, crude, LNG and NGLs,
with multiple currencies, from trade capture through physical operations, risk,
settlements and accounting. This is the intended product scope, not a claim
that every workflow is implemented. Coverage below was reviewed against this
source tree and its [feature inventory](../README.md#feature-inventory) on 2026-11-30.

**Implemented** means a bounded executable consumer exists; its owning guide
defines qualification and deployment limits. **Partial** means some stages work.
**Planned** means no qualified consumer yet. A proposed adapter, reference row or
market-data feed is not a completed product or operating workflow.

## Front office through financial close

| Desk responsibility | Current coverage | Remaining front-to-back work |
| --- | --- | --- |
| Trade capture and commercial control | Supported products, agreements, confirmations, credit clearance, amendments and retained terms | Broader product coverage, general novation/termination and legal netting eligibility |
| Pricing and market risk | Curves, currency-specific discounting, scenario repricing, Greeks, volatility analytics, covariance, VaR/ES and retained jobs | FX-linked products, complete P&L explain, broader lifecycle continuation and stochastic operating flexibility |
| Physical scheduling and quantity accounting | Gas nominations/allocations, facilities, crude receipt lots/dispatch, LNG certificates and REC ownership within their contracts | External operator interfaces, parcel/voyage/terminal accounting, NGL processing and richer movement reconciliation |
| Settlement operations | Gas final billing; crude purchase/sales cash; certified LNG cash; native futures VM and swap cash; cross-trade swap payment netting | Numbered counterparty invoices and cash application ([designed](superpowers/specs/2026-12-02-counterparty-statements-design.md); the gas [statement read and its screens](settlement-statements.md) are merged under D515 and [issued gas invoices and net statements](settlement-documents.md) are merged under D523), one cross-product view of determined obligations and recorded cash ([designed, not built](plan.md#settlements-view-d507)), full physical statement/shadow reconciliation, PPA accepted cash, ISO charge-code processing and wider cross-trade netting |
| Credit, margin and collateral | Booking credit checks and native futures variation-margin lifecycle | Portfolio IM methodologies, bilateral calls, collateral eligibility/custody, broker/clearing statements and cross-margin programs |
| Inventory and cost accounting | Physical quantity ownership and commercial cash are retained separately for supported consumers | WACOG and other selected inventory-cost methods, landed cost, COGS, in-transit cost and cost-based realised margins |
| Financial accounting and treasury | Economic value/cash evidence and proposed accounting-policy boundary | Journals, subledger-to-GL reconciliation, AP/AR close, functional-currency FX, hedge accounting, period control and qualified financial reporting |

Trade date, delivery/service period, custody transfer, title transfer, pricing
fixing, document date, payment due date, bank value date and accounting period
have distinct meanings. The knowledge cutoff determines which revision was known.
A final quantity does not make a price final; a bill does not prove payment.

## Commodity desk vocabulary and actual scope

| Commodity | Implemented foundations | Practitioner workflows still to deliver |
| --- | --- | --- |
| Gas | Fixed/indexed purchases and sales; nominations, confirmations, scheduled/allocated quantities; imbalance statements/cash-out; transport capacity/routes, park-and-loan, custody, storage and owned gas | Operator statement matching, WACOG, inventory/imbalance cost reconciliation, complete shadow P&L, pipeline connectivity and broader storage/transport financial close |
| Power | Physical/virtual PPAs, capacity agreements, shaped energy, captured DA/RT prices, thermal/battery/solar rights, heat-rate calls and REC quantities | ISO schedules and dispatch, DA/RT deviations, ancillary-service and uplift settlements, transmission/admin charges, resettlements/disputes, FTR/ARR and other congestion products, INC/DEC and virtual bids |
| Crude | Certified standard-volume receipts, title, owned receipt lots, reservations/dispatch to sales, fixed cash and assessment-indexed provisional/final purchase cash | Parcel/lifting allocation, tank and in-transit positions, pipeline batches/linefill, commingling/blending, quality adjustments, landed cost, voyage expenses, laytime/demurrage and cost-based realised margins |
| LNG | Forecast cargo terms, separate load/discharge certificates, explicit energy conversion, fixed certified cash, freight/handling, documents and allocated payments | Cargo/parcel splits, heel and boil-off accounting, gas-up/cool-down, ship/shore and energy reconciliation, terminal inventory, send-out/regasification, diversion/reload, voyage costs and cargo cost/P&L |
| NGLs | Non-executable publication placeholder and proposed physical-lifecycle extension points | Qualified Y-grade/purity-product booking, component measurement, processing/fractionation yields, residue gas/fuel/shrinkage allocation, storage/movements, settlement and inventory accounting |

These remaining terms describe the coverage to specify, not executable contract
defaults. Crude receipt allocation is not parcel accounting. LNG certificates
do not create terminal stock or infer voyage loss. NGL product names in a catalog
do not supply composition, conversion or processing economics. See
[parcel, cargo and NGL accounting](parcel-cargo-accounting.md) and
[Scheduling contributions](scheduling-roadmap.md).

## Shadow P&L and physical statements

The intended shadow P&L is an estimate of physical economics mapped to anticipated
counterparty/operator statements, then reconciled to received statements. It must
retain expected versus measured/allocated quantities, provisional versus final
prices, charges, cost basis where required by the selected economic view, and
source revisions. A cash estimate alone is not complete trading P&L when
inventory cost or other economic components are missing.

Present the progression explicitly: forecast/accrual, statement received,
matched/unmatched, disputed, accepted determination, invoiced, paid and posted.
These are separate dimensions where appropriate, not one universal status chain.
Reconcile quantity, price, quality, fee/allocation, FX, timing and rounding effects
only where independently calculated; leave unresolved amounts visible.

Today quantity-aware gas valuation, PPA measures/previews and crude/LNG commercial
cash are useful foundations. No complete estimate-to-statement shadow P&L or
inventory-inclusive financial-accounting workflow is implemented. See
[commodity accounting coverage](accounting-policy-boundary.md).

## Market and methodology modules

ISO settlement charges and recognized margin methodologies are in the intended
product scope. Their implementation should be modular because eligibility,
determinants, formulas, versions and source rights differ by market and method.

- [Exchange and clearing connectors](exchange-connectors.md): unified managed
  interfaces, clean-room CME STP FIXML, ICE Trade Capture FIX 4.4, broker
  drop-copy, settlement, ISO interval, reference-capture and clearing-statement
  adapters with synthetic loopback proxies are merged in PR #468 (D519).
  Persisted PostgreSQL settlement and clearing-statement staging
  (`0478_exchange_intake.sql`), explicit contract mappings, reviewed atomic
  promotion into native `market_data.observations`, clearing-statement
  reconciliation endpoints and the `Markets → Exchange intake` shared-table
  workspace are implemented on branch `exchange-intake-workspace` (D527,
  pending PR #471). Persisted trade-capture STP booking, live internal-book
  clearing reconciliation and live exchange qualification remain planned.
- [ISO settlement modules](iso-settlement-charges.md): statements, charge codes,
  billing determinants, supported estimates, resettlement, disputes and cash
  reconciliation. Imported amounts and independently calculated amounts retain
  different coverage labels.
- [Margin methodology adapters](margin-adapters.md)
  ([design](cross-trade-netting-margin-design.md#margin-methodology-adapters)):
  managed adapter interfaces, centralized `MarginAssessment` facade, native
  `RiskEngine` futures PV scenario-scan adapter (`NativeScenarioScanMarginAdapter`
  and offline `tools/OpenEtrm.ExchangeDemo`), clean-room local SPAN risk-array /
  BCBS–IOSCO schedule / SIMM evaluators and CME SPAN 2, ICE IRM 1/2 and external
  SIMM HTTP proxy clients with synthetic loopback proxies are merged in PR #468
  (D519), and D527 (pending PR #471) exposes local synthetic CME SPAN 2 / ICE
  IRM 2 clearing-statement reconciliation inside `Markets → Exchange intake`
  (disabled in hosted mode). Persisted margin calls, collateral and official
  clearing conformance remain planned.
- [Parcel and cost consumers](parcel-cargo-accounting.md): reuse ownership,
  quantities and documented cash where their contracts fit, then qualify the
  selected movement, costing and accounting policies independently.

These are proposed module boundaries, not an installed plugin framework. Start
with a named market, account/product, operation and synthetic acceptance case.
Financial pricing continues through concrete Instrument/Side contracts; shared
operating scopes and external statements do not become containers of peer trades.
Backend rules, exact-version relationships, temporal evidence, current authority
and idempotent writes apply equally to native and externally integrated methods.

## Multi-currency and accounting close

Separate transaction/quote, settlement, collateral, functional and reporting
currencies. Currency-specific curves and separate native totals are implemented;
FX translation, cross-currency settlement, quanto/compo products and functional-
currency journals are not. Multi-currency pricing is therefore partial coverage
of the intended multi-currency front-to-back workflow.

Financial close still needs selected recognition and measurement policies,
applicable inventory/COGS, unbilled receivables, goods-received-not-invoiced
accruals, accrued charges, AP/AR, reversals/true-ups, journal mapping, periods,
GL acceptance/reconciliation and controlled late corrections. Hedge designation,
effectiveness, tax and reporting-framework treatment need their own qualified
policies; their applicability is not inferred from a physical product or an
economic hedge report.
See [currency boundaries](currency-and-price-units.md) and
[accounting-policy design](accounting-policy-boundary.md).

## What counts as delivering a module

A module records its supported contracts and unsupported cases, independent
quantity/cash oracles, correction history, authority/retry behavior and workload
limits. It must show the ordinary UI and agent operations through the same
authorized backend, plus retained reproduction at the selected historical cutoff.
Market data, proprietary methods and externally provided artifacts require their
own access/distribution rights; open source application code does not grant them.
The [PR documentation requirement](../CONTRIBUTING.md#documentation-is-part-of-every-pr)
keeps this coverage record and the owning guides aligned with shipped behavior.
