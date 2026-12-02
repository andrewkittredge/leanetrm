# Counterparty settlement statements and invoices: design

Status: proposed under P46 on 2 December 2026. Nothing here is implemented. No
migration, operation, permission, role or screen exists, and the names below
are proposals, not APIs. The choices under
[Choices for the owner](#choices-for-the-owner) are unselected; each lists the
maintainer's recommendation. Until the owner selects them, no phase may begin.

## Intent

Today each product keeps its own cash ledger, and every one of them stops at
one trade. Gas has daily determinations and a monthly bill per trade. Crude and
LNG have invoices or documents per trade. Swaps have determinations per trade,
plus netting of observed cash across the trades of one netting agreement. None of
them answers the questions a settlements desk is asked every month:

- What do we owe this counterparty, and what does it owe us, for November under
  this agreement?
- Which trades are not ready to bill, and why?
- What did we send, under which number, and what has been paid against it?

This design adds a counterparty layer above the existing ledgers. It has three
parts, delivered in phases:

1. **Settlement terms** on an agreement: a typed election that states how the
   agreement's cash is stated, netted and documented.
2. **Settlement statements and documents**: for one agreement, delivery month
   and currency, the lines both parties owe, and the numbered invoice or net
   statement issued over them.
3. **Statement of account**: a counterparty's open items across agreements,
   months and products, with aging.

It creates no payable. Every amount on a statement or document is an amount
that a native ledger has already determined and rounded.

## Where this sits

- The [physical lifecycle design](../../physical-lifecycle-design.md) names a
  planned `Invoice` as "a commercial document over eligible existing
  obligations"; issuing one "does not create the same payable a second time and
  never proves payment". This design follows that.
- [Monthly gas bills](../../gas-monthly-bills.md) (D465) state that "the
  conventional invoice for each counterparty and month, and netting, are terms
  of the agreement with the counterparty. They need further scope policies and a
  typed election on the agreement". D465 also rejected voiding and a second
  rounded monthly amount. This design is that follow-up, and keeps both
  rejections.
- [Cross-trade swap netting](../../cross-trade-swap-netting.md) (D501) supplies
  the pattern for one external cash identity allocated to many gross
  obligations. Phase D reuses it. Its constraint stands: each product has its
  own typed application table, with no generic `source_type`/`source_id`
  column and no duplicate obligation registry.
- The [accounting boundary](../../accounting-policy-boundary.md) keeps commercial
  settlement separate from accounting. A document here posts no journal.
- The [settlement plan](../../settlement-plan.md) (P39) covers publication-driven
  fixings, accepted obligations and approvals. This design does not select
  any of its open policies and does not depend on them.

## Facts this design builds on

Checked against the source tree on 2 December 2026.

| Fact | Where |
| --- | --- |
| No gas, crude, LNG or swap cash row stores the legal entity, counterparty or agreement. All three are reached through the trade revision the row references. | `0205`, `0154`, `0423`, `0434`, `0107` migrations |
| A trade revision's agreement is `desk.admissions(trade_id, revision).agreement_id`. The admission is written by a trigger on 12 product revision tables, and booking fails without exactly one executed agreement and a current credit clearance. | `0377_bilateral_agreements.sql` (`desk.resolve`, `desk.admit_revision`) |
| Revisions booked before migration 0377 have no admission, and no backfill exists. | `0377` |
| `desk.agreements.id` names one revision; `code` names the agreement across revisions. Agreements hold type, products, status, procedure, free-text provisions and an optional signed PDF. They hold no payment, invoicing or netting terms. | `0377` |
| Legal entities and counterparties hold only a code and a name: no address, tax registration, contact or remittance details. | `0018_trade_parties.sql` |
| Swap netting agreements are a separate table with no reference to `desk.agreements`. | `0451_cross_trade_swap_netting.sql` |
| The repository has no document rendering, no print stylesheet and no document number series. The only export is client-side CSV. | `web/package.json`, `web/src/csv-export.ts` |
| Gas determinations round daily under `currency_minor_units_to_even_v1`; a correction's contribution is the new rounded total minus the previous one. Gas bills round nothing, keep pay and receive totals apart, and put each determination on at most one document. | `GasCashBilling.cs`, `0413_gas_monthly_bills.sql` |
| Gas payments name one binding, one payment slot and occurrences of its schedule. No read computes what is still owed. | `0216`, `0426`, D476 |
| Authorization is workspace-wide; there are no per-book exceptions. | [security](../../security.md) |

## Principles

These apply to every phase.

- **No second payable.** A statement reads existing determinations. A document
  records which existing amounts it covers and nothing else.
- **No new rounding.** Every total is a sum of amounts the native ledger already
  rounded, as with gas bills. Gas rounds each day, so a counterparty month can
  differ from a month rounded once. The [worked example](#worked-example) shows
  this.
- **No inferred netting.** Netting happens only under an elected netting
  procedure, and only between lines with the same currency and due instant.
  Equal currency, counterparty or dates never imply it.
- **No inferred terms.** The due instant, procedure, tax treatment and numbering
  all come from explicit records. A missing or conflicting one is a structured
  refusal, never a default.
- **No FX.** Amounts in different currencies are never added or converted.
- **No rewrite.** Documents are immutable. A later change goes on a linked
  adjustment document, and a negative adjustment is a credit note. Nothing is
  voided.
- **Exact links.** Parties, agreement revisions, billing details, series and
  native source rows are referenced by exact-version foreign keys.
- **Same operations everywhere.** The screens and the assistant call the same
  authorized backend operations. Totals come from the backend.

## Vocabulary

| Term | Meaning |
| --- | --- |
| Statement scope | One agreement (by `code`), our legal entity, the counterparty, one delivery month and one currency. |
| Settlement line | One native trade document's amount in one direction and one due instant, read for a statement scope. |
| Due row | The totals of a statement scope's lines that share one due instant: receivable, payable and, only under a netting procedure, net. |
| Invoice | A document we issue over our receivable lines of a scope. |
| Net statement | A document over both directions of a scope, with a net amount per due row. |
| Adjustment document | A later document of the same scope and kind, over native adjustments issued after its predecessor. A negative one is presented as a credit note. |
| Statement of account | A counterparty's determined, documented and paid amounts across scopes, as of a business time and knowledge cutoff. |

Sign convention throughout, as in D501: positive means the counterparty owes
us; negative means we owe the counterparty.

## Phase A: settlement terms and the statement read

### Settlement terms

An agreement revision may carry one settlement terms record. It is saved with
the revision through the existing bilateral-desk operation and is part of that
revision's fact, so a terms change is an agreement revision. A new agreement
revision states its terms again. The editor can pre-fill them from the previous
revision, but saving is what records them, and nothing is inherited silently.

| Field | Values proposed for the first consumer | Meaning |
| --- | --- | --- |
| `procedure` | `gross_each_payee_invoices_v1`, `net_we_issue_v1`, `net_counterparty_issues_v1` | Who documents what. Under the gross procedure each party invoices what is owed to it. Under a net procedure one party issues one net statement. |
| `scope_policy` | `agreement_delivery_month_v1` | Lines are grouped into statement scopes by agreement, delivery month and currency. |
| `products` | a subset of the agreement's products that has a supported consumer: `physical_gas` first | Products of the agreement outside this list are listed on every read as not covered. |
| `due_policy` | `native_due_instant_v1` | A line's due instant is its native determination's `due_at`. Payment-term arithmetic (business days, "later of" clauses, receipt of invoice) is not computed. |
| `tax_treatment` | `no_tax_lines_v1` | Documents carry no tax lines. An agreement that needs tax lines cannot elect a supported value, so it cannot be documented. |
| `series` | an exact document series of our legal entity (Phase B) | Required whenever the procedure has us issue documents. |

The terms record references only its agreement revision, and only a contracts
officer can save it: the existing `ManageAgreements` permission.

**Which terms govern a month.** Resolution happens at the operation's knowledge
cutoff:

- The governing revisions are the agreement revision in force at the start of
  the delivery month, plus every revision whose effective time falls inside the
  month.
- If any governing revision has no terms, the read refuses with
  `settlement_terms_required`.
- If two governing revisions disagree, it refuses with
  `settlement_terms_changed_in_period`.
- If the terms resolved for an adjustment differ from those on the original
  document, it refuses with `settlement_terms_changed_after_issue`.

A terminated agreement still governs the months delivered under it.

### Which lines belong to a scope

The first consumer reads gas only. It reads the trade-level documents D465
already issues, rather than reading determinations again:

- **A line** is one gas bill (a monthly bill or an adjustment note), in one
  direction, at one due instant. Its amount is the sum of that bill's lines
  in that direction whose determinations share the due instant.
- **A bill belongs to a scope** when every determination on it resolves, through
  its trade revision's admission, to an agreement with the scope's `code`. A
  bill whose determinations resolve to more than one agreement code is listed
  with `bill_spans_agreements`.
- **Trades expected in the scope** are the gas trades admitted under the
  agreement whose billable payments (under `gas_trade_month_gross_v1`) have days
  in the month. Each trade without an issued monthly bill is listed with
  `trade_bill_missing`, which carries the reason the bill read gives.
- **Trades with no admission**, booked before 0377, are listed with
  `agreement_unresolved`. They are never placed under an agreement by matching
  parties.
- **The parties** of every line's trade revision must equal the agreement's.
  If they do not, the read refuses with `settlement_parties_mismatch`.

### The statement read

`settlement/statements/list` returns the statement scopes visible at the
selected business time and knowledge cutoff, filtered by legal entity,
counterparty, agreement and month. For each scope it gives:

- the state: incomplete, ready, documented, or adjustment due;
- receivable and payable totals per currency;
- document numbers.

It pages on the server.

`settlement/statements/preview` reads one scope and returns:

- its lines;
- its due rows (with net amounts only under a netting procedure);
- the expected trades that are missing and why;
- the products and payments not covered and why;
- the governing terms revision;
- for each document the procedure has us issue, the next document's kind,
  ordinal, lines and content digest.

Under `gross_each_payee_invoices_v1`, the payable lines are shown as the
counterparty's invoice we expect to receive. Under `net_counterparty_issues_v1`,
the net is the statement we expect to receive. Phase E records and matches what
actually arrives.

Phase A writes nothing but terms. It gives the desk the monthly picture across
trades, with each blocking reason named, before any document exists.

## Phase B: documents

### Issuing

`settlement/documents/issue` takes an operation id, the preview's content
digest and evidence text. The database assembles the document itself under the
operation's context and requires it to match the reviewed digest, as gas bills
do. Issuing requires a working (current) context, never a historical one.

- **Ordinal 1** of a scope and kind is the original. Every expected trade must
  hold an issued monthly bill. A scope that is not complete refuses with
  `statement_incomplete` and names what is missing.
- **Each later ordinal** is an adjustment document. It covers trade adjustment
  notes issued since its predecessor and names that predecessor. A negative
  total is labelled a credit note. The label is derived from the sign and is
  not a separate kind.
- **Uniqueness.** A trade bill's direction and due instant appear on at most one
  document we issue. All of a bill's due instants in one direction go on the
  same document, and the conservation check verifies this.
- **Due rows.** A document carries one due row per due instant among its lines.
  Most monthly documents have one. A correction with its own `due_at` gives its
  adjustment document a row of its own.
- **Idempotency (D238).** A retried operation returns its first outcome. A new
  operation over identical content for the next ordinal returns the existing
  document and allocates no number. Different content under an ordinal already
  issued is refused, because new facts belong on the next adjustment.

### Numbering

A document series belongs to one legal entity. It holds a code, prefix,
zero-padded width, first number and the IANA zone that dates its documents.
Series are immutable, and a changed format is a new series.

- **Allocation.** The issuing transaction takes the next number as the largest
  issued number plus one, under a lock on the series. A rolled-back issue
  consumes nothing, so the numbers have no gaps.
- **Uniqueness.** `(series, number)` is unique.
- **Retries.** A retry returns its original number.

### Billing details

A document needs addresses, and an invoice needs our remittance instructions.
The parties hold neither today. Proposed: a revisioned billing details record
per legal entity or counterparty, effective-dated with knowledge time. It holds
address lines, a country code, an invoice contact, a tax registration text
(displayed only) and, for our legal entities only, remittance instructions.

A document references the exact details revisions in force when it is issued.
If either party has none, issuing refuses with `billing_details_required`.

**Remittance instructions are a fraud target.** Redirecting payment by changing
bank details is a common invoice fraud. Changing them therefore needs its own
permission, and an audited separate approval is one of the
[owner's choices](#choices-for-the-owner).

### The document and its rendering

`settlement/documents/read` returns the issued document's canonical model: the
number, kind and label, document date, parties and their details, agreement,
month, lines, due rows and totals. Every value is resolved by the backend.

The browser renders a printable page from that model under a versioned layout.
It computes nothing and adds nothing.

### Dispatch

The application sends nothing. `settlement/documents/dispatch` records that a
document was sent: when, by which channel, to whom, with evidence text and,
optionally, the PDF actually sent. The PDF is stored with the existing
agreement-document store's checks.

Records are append-only, so a resend is a second record.

## Phase C: statement of account

`settlement/accounts/read` gives one counterparty's position as of a business
time and knowledge cutoff, across agreements, months and supported products.
It is read-only and adds no facts. Each product contributes through its own
typed adapter, at the grain at which its ledger discharges cash:

| Product | Determined | Documented | Paid |
| --- | --- | --- | --- |
| Gas | Daily determinations, by binding, slot and payment occurrence | Trade bills, and counterparty documents (Phase B) | Payment allocations to the occurrence |
| Swaps | Determination contributions | Not documented (Phase F) | Payment allocations to the determination |
| Fixed-price crude | The invoice amount, with its direction | The invoice | Payments against the invoice, less reversals |
| Indexed crude | Determination contributions | Documents over determinations | Payment allocations and credit applications |
| LNG | Determination contributions | Documents over determinations | Payment allocations and credit applications |

**Open amount.** Open is determined less paid, at that grain. A gas occurrence
whose days are not all determined is labelled `determination_incomplete`, and
its open amount is labelled partial. This is not what the valuation expects to
be owed, and it is not presented as that. D476 left the expected amount to the
valuation, and this read does not change that.

**Aging.** Aging buckets need an explicit policy (for example
`aging_due_days_30_60_90_v1`), selected on the read and retained in its
response. Totals are per currency and direction. A difference between the two
directions is never shown as a netted amount unless netting is elected.

## Phase D: cash application

This phase records cash received or paid against one issued document and
allocates it to the document's native lines.

- **External cash identity.** As in D501: source, reference and observed instant.
- **Conservation.** Allocations sum exactly to the cash.
- **Native records.** Allocations are written as child records in each native
  ledger, through a group writer. Gas payments today accept one binding per
  call, so this phase adds a gas group writer.
- **Allocation is explicit.** A backend suggestion may fill the inputs, as the
  gas "Suggest split by days" does. Oldest-first, pro-rata and unapplied
  (on-account) cash each need their own selected policy.
- **Amendments and reversals.** These follow D501: zero external cash change on
  repair, and full reversal of a recording.

## Phase E: received invoices and disputes

This phase records the counterparty's invoice or net statement as it arrived:
reference, date, due date, amount and the PDF. It matches that record against
the expected lines of the same scope, retaining each difference per trade and
direction. A line can then be marked accepted or disputed, with reason,
evidence and resolution. A dispute changes no determination. A resolution that
changes cash goes through the native correction operations, and then through an
adjustment document.

## Phase F: further products

Each product adds its own line table and statement consumer, with independent
cases:

- **Swaps.** This needs a decision on how `settlement_data.netting_agreements`
  relates to the legal agreement in `desk.agreements`. Until one is selected,
  swap documents must not be issued, because each implies its own netting
  election.
- **Fixed-price crude, indexed crude and LNG.** Their existing documents are
  already per trade and per event. Whether a counterparty document groups them
  monthly is that agreement's election.

## Persistence

These are proposals; implementation may combine compatible headers.

| Proposed record | Phase | Named consumer | Key relationships |
| --- | --- | --- | --- |
| `desk.agreement_settlement_terms` | A | Statement read and issue | Exact agreement revision; series (B) |
| `settlement_data.document_series` | B | Issue | Our legal entity; unique code |
| `desk.party_billing_details` | B | Issue and document read | Exact legal entity or counterparty; revision chain; knowledge time |
| `settlement_data.counterparty_documents` | B | Issue, document read, statement of account | Series and number; agreement code and governing terms revision; exact party and billing-details revisions; currency; month; kind; ordinal and predecessor; content digest |
| `settlement_data.counterparty_document_due_rows` | B | Document read | Document; due instant; receivable, payable and (netting only) net totals |
| `settlement_data.counterparty_document_gas_lines` | B | Issue and document read | Document; exact `trading.gas_bills` row; direction; due instant; amount. Unique on bill, direction and due instant |
| `settlement_data.counterparty_document_commands` | B | Retries and status | Operation id, actor, request, outcome |
| `settlement_data.counterparty_document_dispatches` | B | Dispatch | Document; append-only; optional stored PDF |

All of them follow the native conventions:

- row-level security with access only through security-definer functions;
- the `immutable_record` trigger;
- `publication_order` knowledge time;
- exact numbers;
- operation receipts;
- a deferred conservation trigger that checks each document's lines, due rows
  and digest.

Phase C adds no table. Phases D and E add their own tables once their consumers
are built.

## Authorization

Proposed permissions and the role that holds them:

| Permission | Allows | Proposed role |
| --- | --- | --- |
| `ReadSettlementStatements` | Statement, document and account reads (also needs `ReadTrades` and `ReadTradeParties`) | `settlement_officer` |
| `IssueSettlementDocuments` | Issue and dispatch | `settlement_officer` |
| `ManageDocumentSeries` | Create series | `settlement_officer` |
| `ManageBillingDetails` | Party addresses and contacts | `settlement_officer` |
| `ManageRemittanceDetails` | Our remittance instructions | none by default; granted explicitly |

Settlement terms stay under `ManageAgreements`. No existing principal gains the
new role. Statement and document reads join the assistant's operation catalog.
Issuing, dispatch and terms do not join it in these phases.

## Screens

Add a **Settlements** group to the sidebar, between Scheduling and Reference
Data. Every list uses the shared filterable tables with server paging; selecting
a row opens its details. Every total comes from the backend.

- **Statements**: one row per statement scope, with its state, totals per
  direction, net when elected, and document numbers. Its details show:
  - the lines, by trade, direction and due instant;
  - what is missing and not covered, with reasons;
  - the governing terms;
  - the next document's preview and the actions the operation catalog offers.
- **Documents**: issued documents with number, kind and label, counterparty,
  agreement, month, due rows and dispatch state. Details show the printable
  document and its dispatch records.
- **Accounts** (Phase C): open items for one counterparty, an aging chart and
  totals per currency.
- **Cash** (Phase D) and **Received** (Phase E) follow with their phases.

Settlement terms are edited in the agreement editor of the bilateral desk.
Billing details are edited on the party record.

## Worked example

This example is synthetic. Synthetic Entity A trades November 2026 gas with
Synthetic Counterparty B under agreement `SYN-GAS-01`, in USD with 2 minor
units. Every trade's payment is due at 2026-12-25 17:00 UTC.

| Trade | Terms | Daily amount | Days | Month |
| --- | --- | --- | --- | --- |
| T1 | We sell 10,000 MMBtu/d at 3.000 | +30,000.00 | 30 | +900,000.00 |
| T2 | We buy 5,000 MMBtu/d at 2.950 | −14,750.00 | 30 | −442,500.00 |
| T3 consideration | We sell 2,000 MMBtu/d at 3.105 | +6,210.00 | 30 | +186,300.00 |
| T3 fee | We pay 0.020 on 2,000 MMBtu/d | −40.00 | 30 | −1,200.00 |

**Gross procedure.** Our invoice has one due row:

- Receivable: 900,000.00 + 186,300.00 = **1,086,300.00**.
- Expected invoice from B: 442,500.00 + 1,200.00 = **443,700.00** payable.
- No net amount is stored or shown.

**Net procedure, we issue.** One net statement, due row 2026-12-25: receivable
1,086,300.00, payable 443,700.00, **net +642,600.00**. B pays us 642,600.00.

**Adjustment.** After issue, T1's allocated quantity on 14 November is
corrected to 9,800 MMBtu. The day restates to 29,400.00, a contribution of
−600.00. T1's adjustment note carries it:

- Gross procedure: our next invoice ordinal is a credit note of −600.00.
- Net procedure: the next net statement has net −600.00, also labelled a credit
  note.

Nothing earlier changes.

**No re-rounding.** Add T4: we sell 1,001 MMBtu/d at 3.0005.

- Each day is 3,003.5005, determined as 3,003.50 under half-to-even minor
  units.
- The statement's month is 30 × 3,003.50 = **90,105.00**.
- Rounding the month once would give 90,105.015 → 90,105.02. The statement
  never does that.

**Refusals.** Suppose T5, admitted under `SYN-GAS-01`, has a November gas day
without a determination. The preview then lists T5 with `trade_bill_missing`
and the missing day, and issuing ordinal 1 refuses with
`statement_incomplete`. Suppose instead a revision of `SYN-GAS-01` effective
15 November states different terms. The read refuses with
`settlement_terms_changed_in_period`.

## Verification

Each phase needs these independent checks before its publication, plus an
independent adversarial review (authorization, temporal behavior and numerical
correctness are all involved):

- **Totals.** Every case's totals match hand-computed expected values, including
  the worked example and the re-rounding case.
- **Completeness and resolution.** Each of these refuses, naming the cause:
  - an incomplete scope;
  - a pre-0377 trade;
  - missing terms, terms that differ within the month, and terms changed
    after issue;
  - mismatched parties;
  - a bill spanning agreements;
  - missing billing details.
- **Netting.** No net amount appears under the gross procedure. Netting never
  crosses currencies or due instants.
- **Uniqueness.** A bill's direction and due instant land on at most one
  document. Concurrent issues for the same scope produce one document.
  Concurrent issues in one series produce consecutive numbers, and a rolled-back
  issue leaves no gap.
- **Idempotency.**
  - A retry returns the original document and number.
  - Identical content returns the existing document.
  - Changed content under an issued ordinal is refused.
- **History.**
  - A knowledge cutoff before an issue does not see the document.
  - A backdated agreement revision does not change a document already issued.
  - Reads under an earlier cutoff reproduce earlier statements.
- **Authority.**
  - Each operation refuses without its permission.
  - Current authority is rechecked after waits.
  - Historical reads never restore old permissions.
- **Isolation.** No determination, trade bill, payment or valuation changes when
  a document is issued.
- **Presentation.** The browser computes no total. The rendered page matches the
  canonical model.

## Known limits

- Payment-term arithmetic is not computed. A document's due instants are its
  lines' native due instants.
- One late trade blocks the original document of its agreement-month. Issuing
  with named exclusions and reasons would be a separate policy.
- No tax lines, FX, interest or late fees.
- Documents are not e-mailed or uploaded anywhere. Dispatch is recorded evidence.
- Only gas is documented in the first phases.
- Pre-0377 trades cannot be stated until an explicit admission backfill is
  designed.

## Choices for the owner

The maintainer recommends the first option of each.

1. **Procedures in the first release.** Support all three procedures, elected
   per agreement. Alternative: the gross procedure only, adding netting later.
2. **Numbering.** One gapless series per legal entity (several allowed), dated
   in the series' declared zone. Alternative: a series per agreement.
3. **Rendering.** A printable page from the canonical model, with the sent PDF
   optionally stored as dispatch evidence. No new dependency. Alternative:
   server-side PDF generation, which needs a library chosen for its license and
   a retained renderer version.
4. **Issue approval.** A single reviewed issue bound to the preview digest, as
   for gas bills. Alternative: maker/checker issue under an explicit approval
   policy.
5. **Remittance changes.** Require approval by a second person with
   `ManageRemittanceDetails` before a change takes effect on documents.
   Alternative: a single editor with an audit trail only.
6. **First product.** Gas, because its per-trade documents and the D465
   follow-up already exist. Alternative: swaps, which first needs the
   netting-agreement link above.
