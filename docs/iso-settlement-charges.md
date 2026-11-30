# ISO/RTO settlement charges and reconciliation

Status: proposed market-specific settlement scope, 2026-11-30. This belongs to
the intended [front-to-back ETRM](front-to-back-coverage.md); it is not an
implemented statement interface, charge engine or accounting module.

Current power consumers supply captured DA/RT prices, an unsaved interval-value
calculation, fixed/indexed PPA cash previews and a bounded contractual price-change
bridge. They do not supply ISO statement ingestion, charge-code reconciliation,
resettlements, disputes or accepted ISO cash. See [power scope](power-curve-composition.md),
[interval values](power-preview.md#collected-interval-delivery-value),
[PPA previews](settlement-preview.md) and [close comparisons](power-booked-roll.md).

## Settlement components are broader than fees

| Practitioner family | Examples to scope by market and participant role |
| --- | --- |
| Energy and deviations | Day-ahead purchases/sales; real-time deviations/imbalance; location, interval, schedule and meter revisions |
| Ancillary services | Regulation, reserves and other service awards, performance, procurement allocations and related charges/credits |
| Uplift and make-whole | Eligibility, make-whole credits, operating-cost recovery and allocation of the recovered amounts |
| Transmission and congestion | Applicable transmission service, congestion/loss components and FTR/ARR or other rights-related amounts |
| Capacity and performance | Applicable capacity obligations/revenues, performance charges and penalties under a selected program |
| Administration and other allocations | Market-administration fees, scheduling-related charges, interest and other tariff-defined adjustments |

These are navigation categories, not a universal chart of charge codes or a set
of equivalent formulas. A payment to a generator may be a credit; a participant
allocation can be account-wide rather than trade-specific. Retain the actual
market's sign convention and native scope before presenting a payable/receivable.
Importing an FTR-related line does not implement FTR trading or risk.
The [PJM billing guide](https://www.pjm.com/markets-and-operations/billing-settlements-and-credit/guide-to-billing)
illustrates the range of economic amounts beyond administrative fees.

## Proposed module boundaries

| Responsibility | Required retained contract |
| --- | --- |
| Charge definition | Market, charge code, account role, effective rule/version, authoritative reference, units, currency, sign, rounding and run applicability |
| Billing determinants | Native account/resource/location, operating day/interval, schedules, meters, awards, price revisions, supplied allocation factors and rates; distinguish private participant data from public prices |
| Source statements | Original artifact/source identity, statement/run/revision, line identity, covered period, publication/knowledge time and signed source amount |
| Calculation coverage | Distinguish an independent forecast estimate, recalculation using operator-supplied determinants and imported official amount; identify uncalculated/unmapped coverage |
| Reconciliation | Match compatible scopes/versions; retain quantity, price, allocation, rule, timing and rounding differences, with unmatched lines and review evidence |
| Resettlement and dispute | Predecessor, replacement-total versus incremental-delta semantics, initial/revised calculations, dispute evidence/deadlines and reviewed resolution |
| Commercial cash | Explicit acceptance of supported obligations, invoice/payment advice, conserved payment allocations, due/paid balances and corrections |
| Attribution and accounting | Separate authorized book/trade allocation policy and financial posting policy; retain the native charge owner even when reporting allocations |

Account-, resource- or system-level charges must not be forced onto a fabricated
trade. A booked hedge does not establish who bears a market allocation. Keep
physical schedules, operator settlement, bilateral counterparty settlement and
accounting postings distinct, with explicit links where the selected contract
requires them. Gross line detail remains available even when an invoice nets cash.
Operator credit/security requirements also need their own market rules and
collateral workflow; an ISO invoice is not an exchange initial-margin calculation.

Statement revisions require explicit semantics: a revised total replaces its
predecessor for the same claim; a billed difference is a separate adjustment.
Summing replacement totals would double count. Retries return existing facts;
each billed delta links its exact restatement so the total and adjustment cannot
both be recognized as additional cash. Matched, disputed, accepted and paid states
remain independent where the market contract requires them.
Corrections append history and earlier knowledge views retain their original result.
Do not impose one final-only rule on all markets: some initial runs use preliminary
prices and later runs reconcile them, as illustrated by
[ISO-NE real-time energy settlement](https://www.iso-ne.com/markets-operations/settlements/understand-bill/item-descriptions/rt-energy).
Supported finality belongs to the exact
market/run/charge contract.

## Useful modules without universal formula replication

Statement import and commercial reconciliation can ship before every charge has
an independent calculator. An imported official amount can be retained as source
evidence and, under a qualified acceptance contract, processed commercially.
It must not be labelled independently verified or silently become the expected
shadow amount. Unknown/unmapped lines remain visible and block claims of complete
coverage; a partial estimate must state what it excludes.

Each calculator is a qualified managed implementation with explicit versioned
inputs. Do not infer executable formulas from tariff prose, charge names or
arbitrary uploaded expressions. Shared code can handle exact amounts, evidence,
matching and correction invariants after they have real consumers. Existing
`DocumentedCashLedger` handles an authorized component/currency; it is not an
ISO account ledger. Existing swap determinations are also product-specific.

The same native authorization, historical context, idempotency, review and
publication rules apply to imported and manually entered evidence. Imports do
not publish journals, submit disputes or dispatch payments by themselves.
All application calculations remain in the managed backend. Public examples use
synthetic statements; public documentation is not permission to redistribute participant
data, tariff content or fee feeds.

## First proposed delivery slice

Select one market, participant role, account, statement format/version and bounded
charge set. Existing price captures can inform that choice, but do not select it.
Start with an energy charge whose independent inputs are available and a separately
identified allocation charge that can initially remain imported-only.

An independent synthetic case must show the energy estimate, both statement
lines, explicit coverage, invoice reconciliation and a corrected statement.
Prove replacement totals versus billed deltas, missing/unknown charges, mismatched
meter or price versions, DST intervals, duplicate imports, review invalidation,
dispute/payment independence and old-cutoff reproduction. Only then add accepted
cash and one selected accounting consumer; a chart or total is not this gate.

## Official reference map

The links identify distinct market contracts to investigate, not installed support.
Pin the effective version used by each executable module rather than selecting
the newest downloaded document automatically.

- [PJM Guide to Billing](https://www.pjm.com/markets-and-operations/billing-settlements-and-credit/guide-to-billing):
  energy, losses, congestion, reserves, transmission, administrative and rights-related lines.
- [CAISO settlements](https://www.caiso.com/market-operations/settlements): charge-code
  matrix, statements, invoices/payment advices, billing determinants and disputes.
- [ERCOT Settlements Charge Matrix](https://www.ercot.com/mp/data-products/data-product-details?id=NP9-605-M):
  charge types, names and formulas for selected market versions.
- [ISO-NE real-time energy](https://www.iso-ne.com/markets-operations/settlements/understand-bill/item-descriptions/rt-energy)
  and [billing process](https://www.iso-ne.com/participate/support/faq/billing-process):
  metered deviations, allocated components and subsequent reconciliation billing.
- [MISO invoice reconciliation](https://help.misoenergy.org/knowledgebase/article/KA-01531/en-us)
  and [business-practice manuals](https://www.misoenergy.org/legal/rules-manuals-and-agreements/business-practice-manuals/):
  asset-owner/day statements, determinants, invoices and dispute handling.
- [NYISO Accounting and Billing Manual](https://www.nyiso.com/documents/20142/2923231/acctbillmnl.pdf):
  meter revisions, settlement processing, invoicing, resettlement and challenges.
- [SPP Integrated Marketplace Settlements Calculation Guide](https://www.spp.org/Documents/77799/Integrated%20Marketplace%20Settlements%20Calculation%20Guide%203.1.zip):
  a versioned calculation reference; later proposed revisions are not automatically effective.
