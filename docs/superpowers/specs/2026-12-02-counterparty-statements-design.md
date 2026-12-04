# Counterparty settlement statements and invoices: design

Status: proposed under P46 on 2 December 2026 and revised the same day after an
independent adversarial review. The owner then selected the eight policies under
[Selected policies](#selected-policies), each the maintainer's recommendation.
Phase A's terms, statement read and screens are implemented and merged under D515
(PR #455); see [the contract](../../settlement-statements.md). Phase B's first
slice (series, billing details, issuing and reading documents) is implemented on
its branch under D523, pending review; see [the documents
contract](../../settlement-documents.md). Everything else here is proposed: names
in later phases are not APIs, and each phase needs its own checks and review before
publication.

## Intent

Today each product keeps its own cash ledger, and every one of them stops at
one trade:

- gas has daily determinations and a monthly bill per trade;
- crude and LNG have invoices or documents per trade;
- swaps have determinations per trade, plus netting of observed cash across the
  trades of one netting agreement.

None of them answers the questions a settlements desk is asked every month:

- What do we owe this counterparty, and what does it owe us, for November under
  this agreement?
- Which trades are not ready to bill, and why?
- What did we send, under which number, and what has been paid against it?

This design adds a counterparty layer above the existing ledgers, in three
parts delivered over several phases:

1. **Settlement terms.** A typed, effective-dated election per agreement that
   states how its cash is grouped, netted and documented.
2. **Settlement statements and documents.** For one agreement, delivery month
   and currency: the lines both parties owe, and the numbered invoice or net
   statement issued over them.
3. **Statement of account.** One legal entity's open items with one
   counterparty, across agreements, months and products, with aging.

It creates no payable. Every amount on a statement or document is an amount a
native ledger has already determined and rounded.

## Where this sits

- The [physical lifecycle design](../../physical-lifecycle-design.md) names a
  planned `Invoice` as "a commercial document over eligible existing
  obligations"; issuing one "does not create the same payable a second time and
  never proves payment". This design follows that.
- [Monthly gas bills](../../gas-monthly-bills.md) (D465) state that "the
  conventional invoice for each counterparty and month, and netting, are terms
  of the agreement with the counterparty. They need further scope policies and a
  typed election on the agreement". D465 also rejected a second, once-rounded
  monthly amount and void-and-reissue. This design is that follow-up, and it
  keeps both rejections. Its full credit note (policy 7) leaves the original
  document standing.
- [Cross-trade swap netting](../../cross-trade-swap-netting.md) (D501) supplies
  the pattern for one external cash identity allocated to many gross
  obligations, and Phase D reuses it. This design also keeps the
  [netting design's](../../cross-trade-netting-margin-design.md) persistence
  constraint: each product has its own typed application table, with no generic
  `source_type`/`source_id` column and no duplicate obligation registry.
- The [accounting boundary](../../accounting-policy-boundary.md) keeps commercial
  settlement separate from accounting. A document here posts no journal.
- The [settlement plan](../../settlement-plan.md) (P39) covers publication-driven
  fixings, accepted obligations and approvals. This design selects none of its
  open policies and does not depend on them.
- D507 asks for one view of cash in and out across products and counterparties.
  Its proposal, P47, is a [cross-product read](../../plan.md#settlements-view-d507)
  in this workspace that shares Phase C's product adapters and adds the sources
  Phase C does not list. It adds no table, role or document store. Its read is
  the list of the Cash page below, to which Phase D adds its recording actions.

## Facts this design builds on

Checked against the source tree on 2 December 2026.

| Fact | Where |
| --- | --- |
| No gas, crude, LNG or swap cash row stores the legal entity, counterparty or agreement. All three are reached through the trade revision the row references. | Migrations `0205`, `0154`, `0423`, `0434`, `0107` |
| A trade revision's agreement is `desk.admissions(trade_id, revision).agreement_id`, written by a trigger on 12 product revision tables. Booking fails unless one executed agreement covering the product is resolved, either uniquely or by the booker's explicit choice, together with a current credit clearance. A revision that changes only book or memo carries its predecessor's admission. | `0377_bilateral_agreements.sql` (`desk.resolve`, `desk.admit_revision`); `0383_carried_commercial_terms.sql` |
| Revisions booked before migration 0377 have no admission, and no backfill exists. | `0377` |
| `desk.agreements.id` names one revision and `code` names the agreement across revisions. A code is bound to one legal entity and counterparty (`desk_party`). Saving an executed revision requires its signed PDF. Agreements hold no payment, invoicing or netting terms. | `0377` |
| Legal entities and counterparties hold only a code and a name: no address, tax registration, contact or remittance details. | `0018_trade_parties.sql` |
| Swap netting agreements are a separate table with no reference to `desk.agreements`. | `0451_cross_trade_swap_netting.sql` |
| The repository has no document rendering, no print stylesheet and no document number series. The only export is client-side CSV. | `web/package.json`, `web/src/csv-export.ts` |
| Gas determinations are signed by booked direction and round each day under `currency_minor_units_to_even_v1`. A correction's contribution is the new rounded total minus the previous one, and carries its own explicit due instant. | `GasCashBilling.cs`, [gas billing](../../gas-cash-billing.md) |
| Gas bills round nothing. Their pay total, the sum of pay-direction lines, is negative and is never netted with the receive total. A determination is on at most one bill. An ordinal-1 bill can be issued at any time; later ordinals are adjustment notes, issued against `expectedPreviousId`. Reads return a month as `refused` with a code. | `0413_gas_monthly_bills.sql`, [monthly bills](../../gas-monthly-bills.md) |
| Gas payments name one binding, one payment slot and occurrences of its schedule. No read computes what is still owed. | `0216`, `0426`, D476 |
| Permissions reach people only through roles. A permission that no role holds reaches no one (D444). Authorization is workspace-wide, with no per-book exceptions. | `0003_security.sql`, [security](../../security.md) |

## Principles

These apply to every phase.

- **No second payable.** A statement reads existing determinations. A document
  records which existing amounts it covers and nothing else.
- **No new rounding.** Every total is a sum of amounts the native ledger has
  already rounded, as with gas bills. Gas rounds each day, so a counterparty
  month can differ from a month rounded once. The
  [worked example](#worked-example) shows this.
- **No inferred netting.** Netting happens only under an elected netting
  procedure, between lines with the same exact currency and the same elected
  due group. Equal currency, counterparty or dates alone never imply it.
- **No inferred terms.** The procedure, due grouping, tax treatment, series and
  document date all come from explicit records or requests. A missing or
  conflicting one is a structured refusal, never a default.
- **No FX.** Amounts in different currencies, or under different exact currency
  reference revisions, are never added or converted.
- **No rewrite.** Documents are immutable. Later amounts go on linked adjustment
  documents. A wrong document is corrected only by a separate
  [full credit note](#full-credit-and-replacement) that leaves the original
  standing.
- **Exact links.** Parties, terms, billing details, series and native source
  rows are referenced by exact-version foreign keys.
- **Same operations everywhere.** Screens and the assistant call the same
  authorized backend operations. Totals come from the backend. Scheduled runs
  never issue or dispatch.

## Vocabulary and signs

| Term | Meaning |
| --- | --- |
| Statement scope | Our legal entity, one counterparty, one agreement (by `code`) and one delivery month. The agreement code fixes both parties. Currencies are sections of a scope, through its due rows; documents are per currency. |
| Settlement line | One native trade document's amount in one booked direction, within one due group. |
| Due group | The lines of a scope that share a due group under the elected `due_grouping`: either one exact due instant, or one due date in a declared zone. |
| Due row | A due group's totals: receive, pay and, only under a netting procedure, net. |
| Invoice | A document we issue over the receive-direction lines of a scope. |
| Net statement | A document over both directions of a scope, with a net per due row. |
| Adjustment document | A later ordinal of the same scope and kind, over native trade documents that no earlier document of that kind covers. |
| Statement of account | One legal entity's determined, documented and paid amounts with one counterparty, as of a business time and knowledge cutoff. |

**Signs** follow the native ledgers and D501:

- Positive means the counterparty owes us; negative means we owe the
  counterparty.
- A line's **direction** is the booked payment direction of its component, not
  the sign of its amount. A receive-direction line at a negative price is
  therefore negative, and it still goes on our invoice.
- The pay total is the signed sum of pay-direction lines, and so normally
  negative. Net is receive total plus pay total.

**Document labels** derive from the total; they are not separate kinds:

| Total | Label |
| --- | --- |
| Positive | Invoice |
| Negative | Credit note |
| Zero | Nil statement |

A net statement keeps its own label. The label states the sign of its net per
due row.

## Phase A: settlement terms and the statement read

### Settlement terms

Settlement terms are a record of their own, not a field of the agreement
revision. They are effective-dated, revisioned and keyed by agreement `code`.
Each terms revision also pins, as evidence, the exact agreement revision it was
recorded against.

Keeping them separate means three things:

- an agreement does not need a new signed revision (and its PDF again) to adopt
  or correct terms;
- the agreement's fingerprint is unchanged;
- numbering is not tied to agreements.

Terms take effect by delivery month. A month is governed by the revision with
the latest effective month at or before it, then the highest revision, among
the revisions known at the knowledge cutoff. An agreement adopts terms with a
revision effective from any earlier month. Saving terms requires the existing
`ManageAgreements` permission, and a save is idempotent under D238.

| Field | Values proposed for the first consumer | Meaning |
| --- | --- | --- |
| `procedure` | `gross_each_payee_invoices_v1`, `net_we_issue_v1`, `net_counterparty_issues_v1` | Who documents what. Under the gross procedure each party invoices the lines payable to it. Under a net procedure one named party issues one net statement. |
| `scope_policy` | `agreement_delivery_month_v1` | How lines group into statement scopes. |
| `products` | `physical_gas` first | The products these terms cover. Each must be one of the agreement's products and have a supported consumer. |
| `due_grouping` | `due_date_in_zone_v1` with an IANA zone, or `due_instant_v1` | Which lines share a due row and may net. A line's due instant is always its native determination's `due_at`. Payment-term arithmetic is not computed. |
| `tax_treatment` | `no_tax_lines_v1` | Documents carry no tax lines and no tax legends. An agreement that needs either cannot elect a supported value. |

**Which terms govern a scope.** Exactly one revision governs a month, so a terms
change never falls inside a month. (Revised while building Phase A under D515.
The first draft resolved terms over the instants of each trade's gas days,
which needed every trade's gas-day clock and a `settlement_terms_changed_in_period`
refusal.)

1. **Refusals.** A month with no governing revision, or whose revision does not
   cover the product, is `refused` with `settlement_terms_required`.
2. **Retention.** A document retains its governing terms revision.
3. **Adjustments.** An adjustment whose governing terms differ, on a field that
   applies to the scope's product, from those its scope's original retained is
   refused with `settlement_terms_changed_after_issue`.

**Agreement status.** An agreement's status and `valid_to` restrict new
bookings, not the settlement of trades already admitted. Terms therefore govern
months delivered under a terminated or expired agreement.

### Which lines belong to a scope

The first consumer reads gas only, through the trade-level documents D465
already issues:

- **Lines.** A line is one gas bill (a monthly bill or an adjustment note), in
  one booked direction, within one due group. Its amount is the sum of that
  bill's lines in that direction and due group.
- **A line's agreement** is the admission of its determinations' trade revision.
  When a bill's determinations resolve to more than one agreement code, or some
  have no admission, the bill is listed with `bill_spans_agreements` or
  `agreement_unresolved`, and every scope it touches is `refused`. These have
  no remedy in the first release.
- **Expected trades.** A scope expects every gas trade with activity in the
  month (under `gas_trade_month_gross_v1`) whose latest visible revision was
  admitted under the agreement. Each expected trade without an issued monthly
  bill is listed with `trade_bill_missing`, together with the reason the bill
  read gives.
- **Unresolved trades.** A gas trade of the same legal entity and counterparty
  that has billable days in the month but no admission (booked before 0377) is
  listed with `agreement_unresolved`. It also refuses every scope of that
  entity, counterparty and month. Such a trade is never placed under an
  agreement by matching parties or omitted silently.
- **Currency.** The scope's currency is the exact currency reference revision.
  Lines of the same code under different reference revisions refuse the scope
  with `currency_revision_mismatch`.
- **Not covered.** Payments that monthly bills do not cover (charges, imbalance
  cash-outs, receipt and fuel stages, right-governed payments) are listed per
  scope, with their reason, and the next document retains that list.
  - The printed document has a "Not included" section, and the issue digest
    binds the list. Omitting them is therefore reviewed and recorded, never
    silent.
  - [Policy 1](#selected-policies) allows a scope with uncovered payments to be
    documented, provided they are listed on the document.

### The statement read

**`settlement/statements/read`** returns the statement scopes visible at the
selected business time and knowledge cutoff for one month, filtered by legal
entity and counterparty, each with its details. (Phase A merged the proposed
list and preview into this one bounded read; the next document's preview
arrives with Phase B.) Each scope has a state:

| State | Meaning |
| --- | --- |
| `refused` | The scope cannot be stated; the state carries the code. |
| `incomplete` | Some expected trade has no issued monthly bill. |
| `ready` | The original document can be issued. |
| `documented` | Every line is on a document (Phase B). |
| `adjustment_due` | Some line is not yet on a document of that kind (Phase B). |

A refusal belongs to its scope. It never fails the whole list.

The list also returns, per scope, the receive and pay totals and the document
numbers. It returns a net amount only under a netting procedure.

Each scope also returns:

- its lines and due rows;
- expected trades that are missing, unresolved trades, and payments not covered,
  each with its reason;
- the governing terms revision;
- from Phase B, for each document the procedure has us issue, the next
  document's ordinal and content, and its digest.

Under the gross procedure, pay-direction lines are shown as the counterparty
invoice we expect. Under `net_counterparty_issues_v1`, the net is the statement
we expect. Phase E records and matches what actually arrives.

Phase A writes nothing but terms. It gives the desk the monthly picture across
trades, with each blocking reason named, before any document exists.

## Phase B: documents

The first slice is implemented under D523; remittance instructions, dispatch and
the full credit note are not. Building it changed these points, and the sections
below are revised to match:

- a series dates its documents by an exact published clock capture, as the terms'
  due grouping does, not by a zone name;
- a document pins its one governing terms revision, since terms take effect by
  delivery month, so no terms table is needed;
- a net statement keeps its label whatever the sign of its net;
- refusal codes keep their operation's prefix: `settlement_statement_incomplete`,
  `settlement_statement_later_document`, `settlement_document_stale_preview`,
  `settlement_document_date_out_of_order` and `settlement_billing_details_required`;
- the preview names the series and reads working data only;
- until the full credit note exists, a bill direction is on at most one document
  outright.

### Issuing

`settlement/documents/issue` takes these inputs:

- an operation id;
- the series;
- the preview hash and content digest;
- `expectedPreviousId`;
- evidence text.

The issue rules:

- **Context.** The database assembles the document itself under the operation's
  working context and requires it to equal the reviewed one. Issuing requires a
  current working context and is never available to scheduled runs.
- **Digest.** The content digest covers every input that appears on, or governs,
  the document:
  - the lines, due rows and "not included" list;
  - the governing terms revisions;
  - the series;
  - the party revisions and billing-details revisions it will print;
  - the document date;
  - the layout version.

  A change to any of them between review and issue refuses with
  `settlement_document_stale_preview`.
  Nobody can issue bank details they did not review.
- **Coverage is a set, not a time.**
  - Ordinal 1 of a scope and kind is the original. Every expected trade must hold
    an issued monthly bill; otherwise issue refuses with
    `settlement_statement_incomplete`.
  - Each later ordinal is an adjustment document. It covers every in-scope gas
    bill (monthly bill or adjustment note) that no current document of that kind
    covers, and names its predecessor. A trade booked or backdated into the
    month after the original therefore lands on the next adjustment.
  - Issuing takes the gas billing lock, so it serializes with gas bill issuance.
- **Uniqueness.** These are unique:
  - `(scope, kind, ordinal)`;
  - `(predecessor)`;
  - `(gas bill, direction)` among current documents.

  A bill's direction is therefore on one current document with all of its due
  groups. "Current" excludes a document that a full credit note reverses.
- **Time and order.**
  - A document's effective time is the issue's working business time.
  - Its document date is that instant's local date under the series' clock
    capture.
  - A working view older than an existing document of the scope refuses with
    `settlement_statement_later_document`.
- **Idempotency (D238).** As for gas bills:
  - a retried operation returns its first outcome;
  - a new operation over identical content and evidence for the next ordinal
    returns the existing document and allocates no number;
  - anything else under an issued ordinal is refused.
- **Late issue.** A document whose due rows are already past at issue is allowed,
  and is flagged `issued_after_due` on reads and on the document.

### Numbering

A series belongs to one of our legal entities. It holds a code, a prefix, a
zero-padded width, a first number and the exact published clock capture that
dates its documents.
An entity may hold several series, each independently gapless.

- **Immutable.** Series never change; a changed format is a new series.
- **Explicit choice.** The issuer names the series on preview and issue.
- **Allocation.** The issuing transaction takes the next number as the largest
  issued number plus one, under a lock on the series. A rolled-back issue
  consumes nothing, and a retry returns its original number.
- **Chronology.** Numbers follow document dates. An issue whose document date
  is earlier than the series' latest document date refuses with
  `settlement_document_date_out_of_order`.

### Parties and billing details

**Parties.** Parties are compared by id; the agreement code already binds them.
The document prints, and pins, the party revisions visible in the issue's
context. A rename therefore needs no other change.

**Billing details.** Two typed, revisioned records: one per legal entity, one per
counterparty. Each is effective-dated with knowledge time and holds:

- address lines and a country code;
- an invoice contact;
- a tax registration text, displayed only;
- for legal entities only, remittance instructions.

A document pins the exact details revisions in force at its effective time. If
either party has none, issuing refuses with `settlement_billing_details_required`.

**Remittance instructions** are a fraud target: redirecting payment by changing
bank details is a common invoice fraud.

- Changing them needs `ManageRemittanceDetails`, held only by an opt-in role.
- A change takes effect only after a different person with
  `ManageRemittanceDetails` approves it (policy 6). The revision retains the
  proposer and the approver. Until approval, documents keep printing the
  previous approved revision, and a scope whose entity has none refuses with
  `billing_details_required`.
- The issue digest binds the revision that will print.
- Assistant reads never include remittance instructions, tax registrations or
  contacts.

### Rendering

`settlement/documents/read` returns the issued document's canonical model,
every value resolved by the backend:

- number, label and document date;
- parties and billing details;
- agreement, month and currency;
- lines, due rows, the "not included" list and totals;
- layout version.

The browser renders a printable page from that model under the retained layout
version. It computes nothing and adds nothing.

### Dispatch

The application sends nothing. `settlement/documents/dispatch` records that a
document was sent: when, through which channel and to whom, with evidence text
and, optionally, the PDF actually sent. The PDF is stored under the
agreement-document store's checks.

Records are append-only; a resend is another record.

### Full credit and replacement

A wrong document, such as one with the wrong address or series, is corrected
by a full credit note (policy 7), never by voiding it:

- **What it is.** The credit note is a numbered document of its own, linked to
  the document it reverses. It negates every line and due row of that document.
- **Order.** Only the latest current document of a scope and kind can be
  credited. Later documents are credited first.
- **Cash.** A document with applied cash (Phase D) cannot be credited until
  that cash is reversed.
- **Effect.** The credited document stays visible but is no longer current, so
  its lines become uncovered. The next ordinal is the replacement. It covers
  them again under the current billing details and series, through the same
  reviewed issue.
- **Retries.** Crediting is idempotent like issuing, and a retry returns the
  original credit note.

## Phase C: statement of account

`settlement/accounts/read` gives one of our legal entities' position with one
counterparty, as of a business time and knowledge cutoff, across agreements,
months and supported products. It is read-only and adds no facts.

Each product contributes through its own typed adapter, at the grain at which
its ledger discharges cash:

| Product | Determined | Documented | Paid |
| --- | --- | --- | --- |
| Gas | Daily determinations, each placed by its gas day in the payment occurrence of its binding and slot | Trade bills and counterparty documents | Payment allocations to the occurrence |
| Swaps | Determination contributions | Not documented until Phase F | Payment allocations to the determination |
| Fixed-price crude | Invoice amount, signed by its direction | The invoice | Payments against the invoice, less reversals |
| Indexed crude | Determination contributions | Documents over determinations | Payment allocations and credit applications |
| LNG | Determination contributions | Documents over determinations | Payment allocations and credit applications |

**Open amounts.** Open is determined less paid, at that grain. A gas occurrence
whose days are not all determined is labelled `determination_incomplete`, and
its open amount is labelled partial. It is not what the valuation expects to be
owed, and is never presented as that. D476 left the expected amount to the
valuation.

**Aging.** Aging needs an explicit bucket policy, for example
`aging_due_days_30_60_90_v1`, selected on the read and retained in its
response. Totals are per exact currency and direction. A difference between the
directions is never shown as netted unless netting is elected.

## Phase D: cash application

Phase D records cash received or paid against one issued document and allocates
it to the document's native lines:

- **Cash identity.** The external cash identity is a source, a reference and an
  observed instant, as in D501.
- **Conservation.** The allocations sum exactly to the cash.
- **Native ledgers.** Allocations are written as child records in each native
  ledger by a group writer. A gas line maps through each determination's gas day
  to the payment occurrence of its binding and slot that contains that day. A
  correction's own due instant does not change its occurrence. Gas payments
  accept one binding per call today, so this phase adds a gas group writer and
  qualifies that mapping.
- **Allocation policy.** Allocation is explicit, and a backend suggestion may
  fill the inputs. Oldest-first, pro-rata and unapplied (on-account) cash each
  need their own selected policy.
- **Repairs and reversals.** These follow D501. A repair changes no external
  cash, and a reversal reverses the whole recording.
- **Credit notes.** A document with applied cash cannot be fully credited until
  that cash is reversed.

## Phase E: received invoices and disputes

Phase E records the counterparty's invoice or net statement as it arrived:
reference, date, due date, amount and the PDF. It matches that record against
the expected lines of the same scope and retains each difference by trade and
direction. A line can be marked accepted or disputed, with a reason, evidence
and resolution.

A dispute changes no determination. A resolution that changes cash goes through
the native correction operations, and then onto an adjustment document.

## Phase F: further products

Each further product adds its own line table and statement consumer, with
independent cases:

- **Swaps.** Swaps need a decision on how `settlement_data.netting_agreements`
  relates to the legal agreement in `desk.agreements`. Until then, no swap
  document may be issued, because each document implies its own netting
  election.
- **Fixed-price crude, indexed crude and LNG.** These already document per
  trade and per event. Whether a counterparty document groups them monthly is
  the agreement's election.

## Persistence

These are proposals; implementation may combine compatible headers.

| Proposed record | Phase | Named consumer | Key relationships |
| --- | --- | --- | --- |
| `desk.settlement_terms` | A | Statement read and issue | Agreement code; exact agreement revision as evidence; revision chain; effective time; knowledge time |
| `settlement_data.document_series` | B | Issue | Our legal entity; unique code; exact clock capture |
| `desk.legal_entity_billing_details`, `desk.counterparty_billing_details` | B | Issue and document read | Exact party; revision chain; effective time; knowledge time |
| `settlement_data.counterparty_documents` | B | Issue, credit, document read, statement of account | Series and number; scope; exact currency revision; kind; ordinal and predecessor; the document a credit note reverses (unique); exact party and billing-details revisions; document date; layout version; content digest |
| `settlement_data.counterparty_document_due_rows` | B | Document read | Document; due group; receive, pay and (netting only) net totals |
| `settlement_data.counterparty_document_gas_lines` | B | Issue and document read | Document; exact `trading.gas_bills` row; direction; due group; amount; unique on bill and direction among current documents |
| `settlement_data.counterparty_document_exclusions` | B | Document read | Document; each payment not covered, with its reason |
| `settlement_data.counterparty_document_commands` | B | Retries and status | Operation id; actor; request; outcome |
| `settlement_data.counterparty_document_dispatches` | B | Dispatch | Document; append-only; optional stored PDF |

All of these follow the native conventions:

- row-level security, with access only through security-definer functions;
- the `immutable_record` trigger;
- `publication_order` knowledge time;
- exact numbers;
- operation receipts;
- a deferred conservation trigger that checks each document's lines, due rows,
  exclusions and digest.

Phase C adds no table. Phases D and E add their own tables with their
consumers.

## Authorization

Setup and operations are separate roles, as in D501. Every role below also
carries the reader permissions D501 gave its roles: `ReadMarketData`,
`ReadTrades`, `ReadTradeParties`, `ReadPhysical`, `ReadRecInventory` and
`ReadGasOwnedHoldings`. Gas bill reads require `ReadMarketData`.

| Permission | Allows | Role |
| --- | --- | --- |
| `ReadSettlementStatements` | Statement, document and account reads | `settlement_officer`, `settlement_administrator` |
| `IssueSettlementDocuments` | Issue and dispatch | `settlement_officer` |
| `ManageDocumentSeries` | Create series | `settlement_administrator` |
| `ManageBillingDetails` | Addresses, contacts and tax registration text | `settlement_administrator` |
| `ManageRemittanceDetails` | Our remittance instructions | `remittance_administrator` (opt-in) |

Settlement terms stay under `ManageAgreements`. No existing principal gains a
new role.

Statement reads, and document reads without billing details, join the
assistant's operation catalog. Issuing, dispatch, terms, series and billing
details do not join it in these phases.

## Screens

Add a **Settlements** group to the sidebar, between Scheduling and Reference
Data. Every list uses the shared filterable tables with server paging. Selecting
a row opens its details. Every total comes from the backend.

- **Statements.** One row per statement scope, with its state or refusal,
  receive and pay totals, net when elected, and document numbers. The details
  show:
  - lines by trade, direction and due group;
  - what is missing, unresolved or not covered, with reasons;
  - the governing terms;
  - the next document's preview;
  - the actions the operation catalog offers.
- **Documents.** Issued documents with number, label, counterparty, agreement,
  month, due rows and dispatch state. The details show the printable document
  and its dispatch records.
- **Accounts** (Phase C). One entity's open items with one counterparty, an
  aging chart and totals per currency.
- **Cash** (Phase D) and **Received** (Phase E) follow with their phases.

Settlement terms are edited from the agreement in the bilateral desk. Billing
details are edited from the party record.

## Worked example

This example is synthetic. Synthetic Entity A trades November 2026 gas with
Synthetic Counterparty B under agreement `SYN-GAS-01`, in USD with 2 minor
units, under `due_date_in_zone_v1` with zone `America/Chicago`. Every original
payment is due at 2026-12-25 17:00 UTC, which is 25 December in that zone.

| Trade | Component and direction | Daily amount | Days | Month |
| --- | --- | --- | --- | --- |
| T1 | We sell 10,000 MMBtu/d at 3.000 (receive) | +30,000.00 | 30 | +900,000.00 |
| T2 | We buy 5,000 MMBtu/d at 2.950 (pay) | −14,750.00 | 30 | −442,500.00 |
| T3 | We sell 2,000 MMBtu/d at 3.105 (receive) | +6,210.00 | 30 | +186,300.00 |
| T3 | Fee of 0.020 on 2,000 MMBtu/d (pay) | −40.00 | 30 | −1,200.00 |

**Gross procedure.** One due row for 25 December:

- Our invoice: receive total +900,000.00 + 186,300.00 = **+1,086,300.00**.
- Expected invoice from B: pay total −442,500.00 − 1,200.00 = **−443,700.00**.
- No net amount is stored or shown.

**Net procedure, we issue.** One net statement. The due row for 25 December is:

- receive +1,086,300.00;
- pay −443,700.00;
- **net +642,600.00**.

B pays us 642,600.00.

**Adjustment.** After the original, T1's allocated quantity on 14 November is
corrected to 9,800 MMBtu:

- The day restates to 29,400.00, a contribution of −600.00, entered with due
  instant 2027-01-15 17:00 UTC.
- T1's adjustment note carries it. The next ordinal has one due row, for
  15 January, with total −600.00. Under either procedure it is labelled a credit
  note.
- Nothing earlier changes.

**Late trade.** T6 is booked in December, backdated into November, and receives
its ordinal-1 monthly bill after the original. No current document covers that
bill, so the next adjustment ordinal carries it.

**No re-rounding.** Add T4: we sell 1,001 MMBtu/d at 3.0005.

- Each day is 3,003.5005, which is determined as 3,003.50. This is ordinary
  rounding, not a tie.
- The statement's month is 30 × 3,003.50 = **90,105.00**.
- Rounding the month once would give 90,105.015, which half-to-even rounds to
  90,105.02. The statement never does that.

**Refusals.**

- T5, admitted under `SYN-GAS-01`, has a November gas day without a
  determination. The scope is `incomplete`; the preview lists T5 with
  `trade_bill_missing` and the missing day, and issuing ordinal 1 refuses with
  `settlement_statement_incomplete`.
- A terms revision effective from December elects `due_instant_v1`. November
  keeps its earlier revision; December uses the new one.
- A further revision for December with a higher revision number, restating
  `due_date_in_zone_v1`, supersedes it for December onwards.

## Verification

Each phase needs these independent checks before publication, plus an
independent adversarial review. Authorization, temporal behavior, concurrency
and numerical correctness are all involved.

- **Totals.** Every case's totals match independently computed expected values,
  including the worked example, the signs and the re-rounding case.
- **Refusals.** Each of these refuses, naming the cause:
  - missing terms, terms that do not cover the product, and terms changed after issue;
  - a pre-0377 trade;
  - a bill that spans agreements;
  - a currency revision mismatch;
  - an incomplete scope;
  - missing billing details;
  - a stale preview;
  - a document date out of order;
  - a later document;
  - a refusal in one scope never fails the list.
- **Supersession.** A later effective month, or a higher revision for the same
  month, supersedes earlier terms. An agreement adopts terms by a revision
  effective from an earlier month.
- **Netting.** No net appears under the gross procedure. Netting never crosses
  currencies, currency revisions or due groups.
- **Coverage and concurrency.**
  - A late or backdated trade bill lands on the next adjustment.
  - A gas bill issued concurrently with a counterparty document is either on it
    or left for the next one, never lost or doubled.
  - Concurrent issues for one scope produce one document.
  - Concurrent issues in one series produce consecutive numbers.
  - A rolled-back issue leaves no gap.
- **Idempotency.**
  - A retry returns the original document and number.
  - Identical content and evidence return the existing document.
  - Changed content under an issued ordinal is refused.
- **History.**
  - A knowledge cutoff before an issue does not see the document.
  - A backdated terms or details revision changes no issued document.
  - Reads under an earlier cutoff reproduce earlier statements.
- **Authority.**
  - Each operation refuses without its permission.
  - Current authority is rechecked after waits.
  - Historical reads never restore old permissions.
  - Assistant reads omit remittance, tax and contact data.
- **Credit and replacement.** A full credit note negates exactly its document.
  It refuses for a document that is not the latest current one, or that has
  applied cash. Its released lines land once on the replacement.
- **Remittance approval.** A change proposed and approved by the same person
  refuses, and an unapproved change never prints.
- **Isolation.** No determination, trade bill, payment or valuation changes when
  a document is issued.
- **Presentation.** The browser computes no total, and the rendered page matches
  the canonical model for its layout version.

## Known limits

- **Payment terms.** Payment-term arithmetic is not computed. A document's due
  rows come from its lines' native due instants.
- **One late trade blocks the month.** It blocks the original document of its
  agreement-month. Issuing with named exclusions would be a separate policy.
- **Monthly bills first.** Each trade's monthly bill must be issued before its
  counterparty document. One reviewed step that issues a scope's missing trade
  bills would be a separate operation.
- **Prior months.** A prior-month adjustment is its own document in that
  month's scope, not a line on the current month's invoice.
- **Fees on the gross procedure.** A fee we owe on our own sale goes on the
  counterparty's expected invoice; it is not deducted on ours. Deducting fees on
  the seller's invoice is a different procedure, not selected under policy 1.
- **Not handled.** No tax lines or legends, FX, interest, late fees,
  prepayments or credit support.
- **Dispatch.** Documents are not e-mailed or uploaded anywhere; dispatch is
  recorded evidence.
- **Products.** Only gas is documented in the first phases.
- **Old trades.** Trades booked before 0377, and bills spanning agreements,
  refuse their scopes until an explicit admission backfill is designed.

## Selected policies

The owner selected these on 2 December 2026, each the maintainer's
recommendation. The rejected alternatives are kept for the record.

1. **Procedures and coverage.** Support all three procedures, elected per
   agreement. A scope with payments not covered may be documented, provided
   they are listed on the document.
   - Rejected: the gross procedure only; refusing any scope with uncovered
     payments; a procedure in which the seller documents the trade and deducts
     fees.
2. **Due grouping.** Offer both `due_date_in_zone_v1`, under which lines due on
   the same local date net together, and `due_instant_v1`. Each agreement elects
   one.
   - Rejected: `due_instant_v1` only, as D501 does for swaps. Corrections with
     separately entered instants would then never net.
3. **Numbering.** Gapless, chronological series owned by our legal entity and
   named on each issue.
   - Rejected: a series per agreement.
4. **Rendering.** A printable page from the canonical model. The PDF actually
   sent may be stored as dispatch evidence. No new dependency.
   - Rejected for now: server-side PDF generation, which would need a library
     chosen for its license and a retained renderer version.
5. **Issue approval.** A single reviewed issue, bound to the full content
   digest, as for gas bills.
   - Rejected: maker/checker issue under an approval policy.
6. **Remittance changes.** A change takes effect only after a different person
   with `ManageRemittanceDetails` approves it.
   - Rejected: a single editor with an audit trail.
7. **Wrong documents.** A [full credit note](#full-credit-and-replacement)
   reverses one document and releases its lines for a replacement. D465's
   no-void rule holds.
   - Rejected: no remedy beyond adjustments.
8. **First product.** Gas, because its per-trade documents and the D465
   follow-up already exist.
   - Rejected for now: swaps, which first need the netting-agreement link.
