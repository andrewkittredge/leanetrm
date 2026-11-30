# Certified LNG cargo cash

D485 adds the selected `fixed_certified_cargo_cash_v1` contract alongside the
unchanged `fixed_gross_discharge_energy_v1` forecast contract. It records separate
custody certificates and fixed-price cash after booking. It does not extend LNG
valuation beyond the start of loading.

For the wider planned cargo accounting workflow—heel, boil-off, ship/shore
reconciliation, partial cargoes, terminal inventory and landed cost—see
[LNG practitioner requirements](parcel-cargo-accounting.md#lng-cargo-energy-title-terminal-balance-and-cost).

## Settlement quantities, inventory cost and shadow P&L

The selected certificate's actual energy determines cargo/handling cash even
when it differs from, or exceeds, booked forecast energy. This is full-cargo
replacement under an explicit billable-stage policy; it is not crude's capped
receipt-allocation contract. Fixed freight keeps its independent amount.
Documents, signed payment allocations and credit applications reconcile accepted
commercial obligations and corrections.

Those capabilities do not provide a retained shadow P&L estimate matched to
anticipated/received external statements. There is no cargo/terminal inventory
cost ledger, cost-of-sales allocation, boil-off/loss attribution or financial
journal posting. The title clauses do not create owned inventory, and certified
cash does not extend valuation beyond loading start. See
[commodity accounting coverage](accounting-policy-boundary.md#power-crude-and-lng-accounting-coverage).

## Selected terms and composition

The ticket retains the billable certificate stage, full-cargo certified-energy
quantity policy, explicit initial due instant, explicit correction due policy,
currency minor-unit ties-to-even rounding, and independent load/discharge title
and risk clauses. These are explicit selections; Incoterms do not supply them.
The title/risk clauses are retained contract terms, not an inventory ledger.

The original cargo and consideration remain separate Sides. The contract may
select no charges, fixed freight, energy-based handling, or both. Each fee has
its own Side, sign, certificate stage, calendar policy and payment instant.
Freight retains the literal full-cargo amount and an exact rational membership
of one divided by booked forecast energy. Applying the trade quantity once then
produces that amount exactly. Handling retains its per-energy rate. No decimal
approximation of the freight rate is stored.

This profile deliberately retains the existing voyage cash schedule: **every
initial payment date is on or after the UTC date on which the discharge window
ends**, including a sale billed from the load certificate. The comparison follows
the shared payment-date policy, rather than ordering instants within that date.
It does not implement payment due at
loading or a completion-plus-days rule. Correction determinations require a new
explicit supported UTC due instant. A broader event-triggered payment contract
needs its own schedule and admission tests.

## Certificates and cash

Load and discharge have independent contiguous revision chains. A certificate
retains its original quantity, exact quantity specification and unit, explicit
conversion where applicable, gross energy, quality disposition and evidence,
completion instant, effective instant, business reference and predecessor.
Load accepts direct gross energy. Discharge also accepts the exact selected
versioned discharge-mass-to-energy factor. A discharge factor cannot convert
loaded mass. Actual energy may exceed the unchanged booked forecast.

Conforming, off-specification and unassessed measurements remain facts. Only
conforming certificates can determine cash in this profile. Off-spec acceptance,
price discounts and tolerance elections are separate future policies. A later
certificate does not silently rewrite an accepted cash determination.

Each independently signed component selects its latest certificate at the
booked stage. Initial determination retains the booked due instant. A correction
uses a later certificate revision, replaces that component's full entitlement,
rounds the new total once and contributes the difference from its prior rounded
total. Fixed freight therefore has a zero contribution after an energy-only
correction. Repeating the same certificate cannot charge a component again.

Documents cover each accepted contribution once and retain the precise prior
documents they adjust. External payments have one signed parent amount and
one to 128 distinct, same-sign allocations to documented open obligations of
the same trade, component and currency. Allocations conserve the payment exactly
and cannot exceed the gross balances. An explicit positive credit application
can connect opposing documented balances in that same component. Credits and
bank payments remain different facts. No cross-trade or cross-component netting
is implied.

Crude indexed settlement and this LNG contract reuse `DocumentedCashLedger` for
document, allocation and credit reconciliation. The commodity-specific component
first validates its own determination history. Native admission independently
checks the same numerical and relationship contracts, and managed previews
reproduce native calculations before recording.

## Operating screens and temporal admission

Delivery shows the unchanged forecast and both certificate histories, including
quality evidence and corrections. Billing & corrections shows component terms,
determinations, document coverage, signed external cash, gross open obligations
and explicit credit applications. The browser displays backend quantities and
amounts; it performs no conversion, valuation or cash arithmetic.

Operating reads select an explicit business date using
`facility_business_date_end_utc_v1` and a certified knowledge cutoff. They need
no post-loading price frame. Historical views resolve the facts visible at that
cutoff and retain current authority; they cannot prepare or record writes.

Every command has an operation identity, expected trade revision and operating
version. Review hashes cover exact source identities and calculated values.
Admission rechecks current authority and all current trade/certificate/cash
publications under the serialized publication lock. An older knowledge prefix,
changed source head or competing accepted payment refuses. Commands retain their
first raw request and outcome. An identical business fact is a no-op; an uncertain
response is recovered by status or retry of the original command.

The assistant discovers the same closed typed operations, with explicit nullable
conversion selection for direct-energy certificates. A working question keeps
its captured operating date and cutoff. Approval preserves the operation identity
covered by the preview; execution still requires native current-head admission.

Delivery and Billing show the authorized histories in shared filterable tables,
with 25-row pages and row selection for evidence. Document determinations,
adjusted documents and payment allocations remain separate rows. The displayed
cash and energy summaries come from the backend; the browser does not net them.

Migrations 0433–0435 retain legacy rows and program bytes. Certified terms and fee
rows must join the instrument's original publication. Operational events require
their exact typed children, owned Side and schedule links, original publication
and immutable command receipt. Document lines and payment allocations cannot be
attached in later transactions. Upgrade guards pin complete predecessor function
metadata before altering shared entry points.

## Independent numerical example

With 980 tonnes, an explicit 50 MMBtu/tonne factor, a cargo price of USD 10/MMBtu,
USD 20,000 freight and USD 0.10/MMBtu handling, the purchase has these amounts:

| Component | Original cash | Corrected cash at 982 tonnes | Contribution |
| --- | ---: | ---: | ---: |
| Cargo | -490,000 | -491,000 | -1,000 |
| Fixed freight | -20,000 | -20,000 | 0 |
| Handling | -4,900 | -4,910 | -10 |
| Total | -514,900 | -515,910 | -1,010 |

Corrected discharge energy is 49,100 MMBtu. The forecast stays 49,000 MMBtu and
an independent load certificate can remain 50,000 MMBtu. A separate load-billed
sale at USD 10/MMBtu invoices USD 500,000 even when its discharge certificate is
49,000 MMBtu. Its selected due instant still follows the discharge-date bound.

Shipping, parcel allocation, boil-off attribution, terminal inventory, event
pricing, quality acceptance, in-term PV and cost recognition remain separate
milestones. The current certificates do not infer loss or create owned stock.
