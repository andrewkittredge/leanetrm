# Crude parcel, LNG cargo and NGL accounting

Status: practitioner requirements and proposed delivery scope, 2026-11-30.
Existing receipt/certificate/cash consumers are identified below. The parcel,
cost-pool, transformation and journal extensions are not implemented APIs or
selected accounting policies.

## Current implementation

Crude has receipt-owned quantity lots, title acceptance, explicit reservations
and allocation to sales, dispatch, invoices and payments. Indexed purchases add
receipt-based provisional/final pricing and corrections. Receipt totals cannot
exceed the booked zero-tolerance quantity; partial delivery does not extinguish
the remainder. This is not a complete parcel or landed-cost ledger.

LNG has separate load/discharge custody certificates and fixed certified-energy
cash, independent freight/handling, documents, payment allocations and credits.
Certified energy can exceed the unchanged forecast. Those certificates do not
create titled cargo inventory, assign boil-off or allocate a voyage among parcels.

NGLs have no qualified booking, processing, fractionation or settlement consumer.
The `ngl_placeholder_v1` publication explicitly refuses execution. Generic units,
cash and physical-lifecycle responsibilities are future building blocks.

See [crude operations](physical-crude-operations.md),
[indexed crude cash](indexed-crude-cash.md), [LNG certified cash](lng-certified-cash.md)
and [physical-lifecycle extension rules](physical-lifecycle-extension-guide.md).

## Crude: parcel accounting through realised margin

A trade records a booked commercial transaction; a parcel is an identified physical quantity;
a receipt lot records accepted ownership/quantity. Pipeline batches, tanks,
vessels, voyages and charter agreements have their own identities. A parcel may
serve several trades, and a trade may receive several parcels. Splitting or
combining quantities must preserve source lineage and explicit ownership.

| Practitioner area | Required explicit facts and decisions | Current boundary |
| --- | --- | --- |
| Liftings and cargo allocation | Lifting/parcel identity, grade, owner, laycan/loading window, bill of lading, splits, combinations and allocations to purchases/sales | Receipt-to-sale allocation exists; independent parcel/lifting and voyage allocation do not |
| Measurement and quality | Shore/ship or meter certificates; gross/net standard volume, temperature/density basis, water/sediment, quality differentials and permitted tolerances | Certified standard barrels at the selected basis; no general observed-to-standard calculation, assay model or inferred tolerance |
| Custody, title and inventory | Physical location versus legal owner, title/risk event, tank stock, inventory in transit, pipeline linefill, third-party custody and opening/closing stock | Bounded receipt title and owned lots; no complete tank/transit/linefill accounting |
| Movement reconciliation | Receipts, transfers, dispatches, returns, measured gain/loss, shortages/overages and source corrections | Qualified receipts/dispatches; broader transfer/return/loss contracts remain open |
| Blending and commingling | Source parcels/components, input/output quantities, quality evidence, retained ownership and cost allocations | No qualified cross-trade blending or transformation consumer |
| Pricing and invoice true-up | Pricing period, assessment/differential, provisional invoice, final price, quantity/quality adjustments, debit/credit notes and payment matching | Monthly assessment provisional/final cash exists; event-related pricing and unrestricted quantity/quality revisions do not |
| Landed cost and cargo P&L | Purchase cost, freight, pipeline/terminal/storage, inspection, handling, insurance, port/agency charges, duties and delay claims where contracted | Cash facts exist for selected components; no qualified landed-cost allocation or complete parcel P&L |
| Cost of sales and close | Cost pool/lot method, cost layers, withdrawal allocation, unsold stock, late freight accrual true-up and period treatment | No inventory-cost/COGS or financial-posting engine |

Cost inclusion, capitalization versus expense, and allocation bases are selected
accounting policies. An expense being associated with a voyage does not automatically
make it inventory cost. Volume, mass, energy, time and value are different possible
allocation bases; none is a silent default. Weighted-average costing, specific-lot
costing and other methods must be admitted for an explicit book and scope.

Laytime/demurrage requires notice of readiness, statement of facts, allowed time,
counting exceptions and contractual rates. Charter hire, off-hire, bunkers and
voyage expenses have separate obligations. These are planned contracts, not one
generic freight field. The [Scheduling roadmap](scheduling-roadmap.md#crude-and-shipping-separate-scopes)
keeps their operational scopes distinct.

The [published crude delivery provisions](https://www.spr.doe.gov/reports/SSPs/PART625.html)
illustrate separate title/risk, measurement, delivery documents and reconciliation
invoicing. They are one contract example, not default terms for LeanETRM.

## LNG: cargo energy, title, terminal balance and cost

LNG practitioners need cargo accounting in both physical and energy terms, with
the commercial entitlement and custody evidence kept separate. A loading/discharge
difference is not automatically an attributable loss, fuel charge or receivable.

| Practitioner area | Requirements to preserve | Current boundary |
| --- | --- | --- |
| Custody transfer and energy | Loaded/discharged quantities, certificate revision, density/composition/heating-value basis and declared conversion procedure | Gross-energy certificates and selected discharge-mass conversion; no general composition-based custody calculation |
| Ship/shore and voyage balance | Opening/closing heel, loaded/discharged cargo, boil-off, fuel use, gas-up/cool-down and returned gas where applicable | Certificates retain facts; no inferred voyage mass/energy balance or loss attribution |
| Title and commercial delivery | Selected load/discharge title/risk terms, cargo ownership, partial lifting/discharge, parcel split, diversion/reload and trade allocations | Terms are retained; title clauses do not create an inventory ledger; broader events/allocations remain open |
| Terminal accounting | Unloaded stock, tank balances, commingling, terminal fuel/losses, regasification/send-out, capacity and service charges | No qualified terminal inventory or send-out consumer |
| Price and settlement | Contractual billable stage/energy, provisional/final pricing where agreed, off-spec acceptance, tolerance elections, documents and payment allocation | Fixed certified cash and certificate corrections exist; indexed/provisional-price and off-spec/tolerance policies remain separate |
| Cargo cost and margin | Acquisition cost, charter/freight, bunkers, port/terminal and regasification charges, demurrage, loss treatment and inventory-to-sales allocation | Fixed freight/handling cash exists; no full cargo landed cost, cost-of-sales or realised cargo-margin bridge |

The [GIIGNL custody-transfer resources](https://www.giignl.org/resources) cover
measurement practice, including partial operations and gas-up/cool-down. A
[public LNG agreement](https://www.sec.gov/Archives/edgar/data/3570/000119312507106384/dex102.htm)
illustrates separately negotiated quantity, quality, shipping, title/risk and
payment terms. These references guide requirements; neither selects a measurement
algorithm, commercial loss allocation or accounting policy for this application.

## NGLs: component and processing accounting

The proposed scope includes mixed NGLs (Y-grade) and purity products: ethane,
propane, normal butane, isobutane and natural gasoline. Their composition and
processing cannot be supplied by renaming a gas or crude instrument. See the
[EIA processing and fractionation overview](https://www.eia.gov/energyexplained/hydrocarbon-gas-liquids/where-do-hydrocarbon-gas-liquids-come-from.php).

Required contracts include component analysis and sampling, mass/volume/energy
bases, component inventories, fractionation yields, residue gas, fuel/shrinkage,
plant imbalance, recovery/ethane-rejection elections, processing/fractionation
fees, transport/storage and plant/processor statements. Fee-based,
percent-of-proceeds, keep-whole and other processing economics require separately
specified rights and obligations; these are proposed coverage, not supported forms.
The [published processing-contract descriptions](https://www.sec.gov/Archives/edgar/data/1061219/000106121915000007/form10k.htm)
illustrate these distinctions without selecting their accounting treatment here.
Joint-product costs and output allocations need an explicit cost policy.

A [public processing agreement](https://www.sec.gov/Archives/edgar/data/1599222/000119312514180344/d658814dex1010.htm)
illustrates residue gas, component allocations, fuel/shrinkage, fees and statements.
It is evidence of contract-specific requirements, not a reusable default tariff.
The first NGL increment needs a named product/operation and independent component
balance and cash examples before adding catalogs or conversion rules.

## Proposed shared boundaries and first acceptance cases

Reuse existing receipt/title and documented-cash behavior where semantics match.
Introduce each extension only with a current consumer: shared parcel/movement
quantities and explicit trade allocations; custody/measurement evidence; cost
claims and allocation; inventory cost; commercial cash; accounting journals.
The [facility quantity ledger](facility-quantity-ledger.md) is a reuse candidate
for suitable shared flows, not an existing parcel or transformation ledger.

| Proposed first consumer | Independent acceptance case |
| --- | --- |
| Crude parcel allocation and cost | One synthetic received parcel serves two sales and remaining stock. Quantity is conserved; selected acquisition/freight costs allocate exactly once; a late freight correction preserves the old close and follows the selected treatment for sold versus unsold quantities. |
| LNG cargo balance and cost | Separate opening heel, load/discharge evidence and declared consumption. A measured residual stays visible rather than becoming automatic boil-off. Allocations to sales and remaining stock conserve the selected basis; a certificate correction changes only supported entitlements. |
| NGL processing statement | One synthetic feed and explicit component assay/yield contract produce named outputs, residue and loss/fuel quantities. The independently specified balance and fees reconcile; absent composition or conversion refuses calculation. |

Each needs exact owner/location/unit/currency references, source revisions,
correction and period policy, idempotent commands, current authority, qualified
Instrument/Side pricing where relevant and independent review. No new generic
ledger, arbitrary formula interpreter or universal commodity switch is selected.
Financial accounting remains under the [accounting-policy boundary](accounting-policy-boundary.md).
