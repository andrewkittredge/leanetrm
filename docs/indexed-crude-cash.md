# Indexed crude purchase and receipt settlement

Status: local implementation with bounded synthetic qualification, extending
checkout `ecac5a38fd48c01bb938a12a22a060e366400a0e`. This is not a production
activation record. Existing fixed-price contracts retain their original behavior.

## Commercial reconciliation and accounting boundary

Provisional/final cash, documented obligations, explicit payment allocations,
refund balances and reviewed credits are implemented. Their reconciliation does
not calculate inventory cost, COGS or realised trading margin, and does not bridge
a retained shadow P&L estimate to received external statements. Price corrections
retain the accepted receipt quantity; they do not silently revise physical stock.
The pre-delivery valuation boundary remains separate from these operating cash
records. See [crude quantity/cost scope](physical-crude-operations.md#quantity-inventory-cost-and-pl-boundary)
and [accounting coverage](accounting-policy-boundary.md#power-crude-and-lng-accounting-coverage).

## Selected contract

One purchase receives a positive contractual quantity of one grade at one custody
point, in standard barrels at 60°F, with explicit title acceptance on certified
receipts. Consideration is the arithmetic mean of one assessment series on the
eligible publication dates of one named month, plus a signed differential.
The physical mark and the consideration's forecast inputs remain independent.
The exact calendar, publication clock, source, quote, forecast mapping, eligible
dates and equal observation weights are retained at booking. Missing, preliminary
or conflicting due evidence cannot determine final cash. Financial reads retain
the requested business time and knowledge cutoff and enforce current authority.

Assessment entry offers only clocks with published captures in the exact pricing
reference revision. Present captures are validated; duplicate or malformed captures
still refuse. When no captures exist, the ticket explains the missing reference
publication and disables loading dates. It never substitutes installed timezone
rules or chooses a clock on the operator's behalf. Fixed-price crude delivery
clock eligibility is unchanged.

A sealed reference revision cannot be repaired by appending captures. Enabling
assessment entry for such an installation requires a new, complete reference
publication with explicit clock coverage, compatible successor market definitions
and reviewed source selections. Existing bookings and historical contexts retain
their original exact revisions. The entry correction itself performs no reference
publication or installation upgrade.

Delivery mappings retain their exact setup and reference versions. Grade,
facility and custody refer to the delivery catalog. Quote, currency and pricing
quantity refer to the pricing catalog. Their saved standard-volume equivalence
is validated against both unit tables without conversion. Booked legal entities
and counterparties retain their existing exact-version foreign keys. Typed price,
observation, determination, document and allocation rows have composite foreign
keys to their owning trade, Side, schedule, source and predecessor facts.

The profile selects one currency, unit quote multiplier, exact arithmetic,
currency minor units, ties-to-even cumulative rounding and undiscounted
pre-delivery valuation. Booking retains the explicitly agreed provisional unit
price and separate provisional and final due instants. Signed prices are allowed;
a purchaser may owe cash or be owed a refund. Independently signed fees retain
their own cash component and cannot be netted with consideration.

## Receipt coverage and cash

Each accepted receipt has an independent price-determination chain. A final
determination or correction replaces that receipt's prior exact entitlement
within the cumulative total; it never consumes its quantity again. Other receipts
retain their latest accepted stage and price. The component's next contribution
is its new rounded cumulative exact total less its preceding rounded total.
An explicit component sequence serializes concurrent rounding decisions.
Receipt quantities already used in a determination cannot be silently revised.

Determination, document issue and cash payment are separate facts. Documents
reference existing contributions and introduce no further rounding or entitlement.
Payments retain signed gross allocations to the obligations they discharge.
One external transfer may explicitly allocate to several documented obligations
of this trade and consideration Side. The entered total must equal the exact
sum of distinct, same-signed allocations; each is bounded by its documented open
amount. A single bank fact retains all allocations. The legacy single-obligation
wire form and stored rows remain valid.
Source revisions, original determinations, issued documents and recorded payments
remain immutable when a later correction is accepted.

The selected credit-application policy permits a reviewed, explicit allocation
between opposite-signed open obligations on the same trade, consideration
component and currency. It retains both target identities and the applied amount.
It changes their open balances without recording external cash. It cannot exceed
either remaining amount, cross trades/components/currencies, or be inferred from
a net zero total. Any remaining credit requires a separately recorded receipt of
cash. Each late final correction or refund obligation retains an explicitly
entered due instant; the original final due date is not silently reused.

Commands retain actor-scoped request identities and first outcomes. Equivalent
business facts are no-ops; conflicting retries refuse. Reviewed commands fence
the complete applicable receipt, determination, document, cash and market-evidence
heads. Native admission independently checks exact relationships and calculations.

## Acceptance and boundaries

Independent examples cover a 1,000 bbl purchase at provisional 75, final 76,
60,000 paid, one 1,000 adjustment and 16,000 remaining payable; payment of that
balance clears the cash. A later final price of 74 leaves a 2,000 receivable
without changing the 76,000 actually paid. A downward correction before full
payment needs an explicit credit application. Split 400/600 receipts reconcile
to the same final total. Two exact half-cent entitlements contribute zero and
one cent under the retained cumulative sequence. Zero/negative final prices,
mixed provisional/final receipts, concurrent distinct receipts, rational means,
replayed commands, corrected observations and revoked authority have independent
checks. Payments and credit applications cannot change owned barrels.

The existing pre-delivery valuation boundary remains in force. In-term physical
value, inventory costing, generated closes, event-relative pricing, marine
movements, pipeline operations and external invoice dispatch remain open.
[Fixed-price certified LNG cash](lng-certified-cash.md) is separately implemented;
in-term valuation and richer logistics are subsequent milestones.

## Operating workflow

New physical crude trades offer the explicit monthly assessment purchase
profile. The ticket loads eligible publication dates from the backend and
requires an actual source and a forecast selection for every date. Preview and
booking retain that exact program and its independent physical mark.

Scheduling → Trade deliveries → Delivery opens indexed receipts and cash. The
operator selects an operating business date independently of contractual PV.
Every write is reviewed first. Ordinary payment dates preserve the booked UTC
coordinate, including a non-midnight time; entered correction dates use the
explicit UTC payment-day policy. Reads and commands accept equivalent `Z` and
`+00:00` UTC notation without rounding sub-microsecond inputs. Changing actor,
context, operating date or edited terms invalidates the applicable review.
Scheduling → Crude → Receipts & dispatches shows the same owned inventory,
retained price evidence, documents, gross obligations, payments, reviewed credits
and separate fee as Trade deliveries. Its indexed action opens the exact trade
revision and carries the selected operating date into that workflow. Fixed-price
trades retain their existing dispatch and correction view. Historical reads stay
read only, and an account or context change clears the indexed inspection.

Both screens use one managed projection and one shared presentation component.
Amounts and rational price components cross the browser boundary as strings,
with currency and volume labels from the retained database references. Cash is
never recalculated or netted in the browser. Payment dates keep their contractual
UTC day when the display time zone changes.

The assistant exposes the read and all seven preview/command pairs through
closed typed contracts and the same authorized native operations. Questions
retain the explicitly applied operating date and exact knowledge cutoff without
a pricing frame. Historical questions can read but cannot prepare writes.
Approval preserves the reviewed command identity, and recording rechecks current
evidence. Existing raw request retries retain their first outcomes.

After a stale source rejection, reviewing again compares against the rejected
preview, including exact source identities when the price itself is unchanged.
Changing inputs, account, trade or context clears that comparison.

## Qualification

The owned synthetic environment uses unmodified PostgreSQL 19, .NET SDK
10.0.402, Node 24.22.0 and Chrome for Testing 158.0.8127.88 on macOS arm64.
No existing application database is used.

- The managed suite passes 812 core checks, including independent assessment,
  receipt coverage, exact rounding, signed cash and Instrument composition cases.
- API checks pass, including strict terminal-final assessment selection and
  preservation of the pre-existing observation policies.
- Native checks cover retained booking/reload, generic and queued risk parity,
  partial receipts, corrections, gross cash, reviewed credits and independent
  fees. Concurrent determinations require a fresh review of the changed
  cumulative rounding; concurrent document issue accepts exactly one command.
- Populated upgrades preserve original fixed-price trade, receipt, invoice,
  payment, command outcome and retained program rows. Changes to the lifecycle
  helper's body, owner, configuration or grants refuse the upgrade atomically.
- Historical reads retain original price pins and cash. Missing/preliminary or
  conflicting actuals, stale reviews, cross-trade references and revoked delivery
  access refuse. Another valid quote cannot satisfy a mismatched Side foreign key.
- Focused presentation and navigation checks cover exact decimal evidence,
  historical context, stale accounts, supported profiles and the existing
  binding-specific delivery screens. Twenty-five full application browser checks
  cover the maintained-delivery ticket, Scheduling handoff, rejected first-final
  evidence, final adjustment, one allocated 16,000 payment, lost-response retry,
  late correction and a separately recorded 2,000 refund.
- The initial macOS web suite records 2,469 passes and ten existing deal-ticket keyboard
  focus failures. All ten also reproduce in an untouched archive of the baseline
  checkout under the same browser. Subsequent Linux frontend CI passes all 2,492
  tests without failures or skips.
- Local assistant browser qualification reaches a `knowledge_coverage` refusal
  when following a live job target. The same failure reproduces on the untouched
  `5d62c5f7` checkout before the profile-timezone changes. This local run does not
  establish full assistant qualification; the required CI group remains separate.

Reproduce with `dotnet run --project tests/OpenEtrm.MarketData.Checks`,
`dotnet run --project tests/OpenEtrm.Api.Checks`, and the owned preview runner:

```sh
python3 tools/run_preview.py --indexed-crude-check --crude-lifecycle-check \
  --browser-check --browser /path/to/chrome --pg-bin /path/to/stock-postgresql/bin \
  --dotnet /path/to/dotnet
python3 tools/run_preview.py --contract-observation-curve-check \
  --pg-bin /path/to/stock-postgresql/bin --dotnet /path/to/dotnet
```

The contract-observation curve regression passes independently. Use the pinned
Node version on `PATH`, Python 3.13, and `CHROME_BIN` when running `npm --prefix
web test`. Qualification is bounded to these contracts and synthetic cases.
The separately implemented [certified LNG cash profile](lng-certified-cash.md)
has its own qualification. In-term valuation and installation-specific production
activation remain separate work.
