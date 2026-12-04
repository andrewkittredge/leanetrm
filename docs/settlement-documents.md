# Counterparty documents

D523 implements the first slice of Phase B of the [counterparty statements
design](superpowers/specs/2026-12-02-counterparty-statements-design.md) (P46) for
physical gas. It builds on the [settlement terms and statement read](settlement-statements.md)
(D515) and adds:

- **Document series**: our legal entity's gapless numbering formats.
- **Billing details**: the address, contact and tax registration each party prints.
- **Issuing**: the numbered invoice or net statement that a statement names next,
  previewed, reviewed and issued exactly as reviewed.
- **The document read**: every document of a delivery month, exactly as issued, with
  a printable page.

A document records which issued gas trade bills it covers. It creates no payable,
moves no payment and changes no determination, bill or valuation. Remittance
instructions, the full credit note and replacement, and dispatch evidence are later
slices of Phase B.

## Document series

A series numbers one legal entity's counterparty documents. It holds:

| Field | Values | Meaning |
| --- | --- | --- |
| `code` | `^[a-z][a-z0-9_]{0,47}$` | Permanent and unique in the catalog. |
| `legalEntityId` | A visible legal entity | The entity whose documents the series numbers. The entity's current revision is pinned as evidence. |
| `prefix` | `^[A-Z0-9/-]{0,16}$`, may be empty | Printed before the number. |
| `width` | 1 to 12 | The number is zero-padded to this width. |
| `firstNumber` | 1 or more, fitting the width | The number of the series' first document. |
| `clock` | One sealed, visible published clock capture | Dates the series' documents. |

**Immutable.** A series never changes. Stating an existing code again with the same
format returns that series; a different format under the same code is refused with
`settlement_series_conflict` (HTTP 409). A changed format is a new series.

**Numbering.** The next number is the largest issued number of the series plus one,
or the first number. It is taken inside the issuing transaction under the billing
lock, so a rolled-back issue consumes nothing and numbers stay consecutive. A series
whose next number would not fit its width is refused with `settlement_series_exhausted`.

**Chronology.** A document's date is the local date of its effective time under the
series' clock capture. An issue dated earlier than the series' latest document is
refused with `settlement_document_date_out_of_order`. A capture's coverage includes
its end instant, as the statement read's clock does; a business time outside it is
refused with `settlement_clock_coverage`.

`POST /api/desk/document-series` takes `{operationId, record}` and needs
`ManageDocumentSeries` on working data. A retried operation returns its first
outcome; the same operation with another record is refused with
`desk_request_conflict`. `POST /api/desk/document-series/read` lists the series
with the legal entities and published clocks a new series may name. It needs
`ReadTradeParties` and offers editing only on working data.

## Billing details

Billing details are revisioned per party, one record for our legal entities and one
for counterparties. Each revision holds:

- an effective instant;
- 1 to 6 address lines, each 1 to 100 trimmed characters;
- a two-letter upper-case country code;
- an invoice contact of 1 to 200 characters;
- an optional tax registration of 1 to 100 characters, printed only. An absent
  registration is stated as `null`, never as an empty string.

Each revision pins the party's current revision as evidence.

**Saving.** `POST /api/desk/billing-details` takes `{operationId, record}` with
`partyKind` (`legal_entity` or `counterparty`), `partyId` and `expectedRevision`,
and needs `ManageBillingDetails` on working data.

- A retried operation returns its first outcome; the same operation with another
  record is refused with `desk_request_conflict`.
- Details identical to the party's current head return that head.
- Any other save is a new revision against `expectedRevision` (0 for the first). A
  stale expected revision is refused with `desk_stale`.
- The refusals are `settlement_billing_details_input` and
  `settlement_billing_details_party`.

**Which revision prints.** A document prints the revision with the latest effective
instant at or before the document's effective time, then the highest revision,
among those known to the issue's context. A revision recorded later, even one
backdated before an issued document, changes nothing on that document. If either
party has no revision in force, issuing is refused with
`settlement_billing_details_required`.

`POST /api/desk/billing-details/read` lists every revision with the legal entities
and counterparties that may be named. It needs `ReadTradeParties` and offers editing
only on working data.

## Which document comes next

The statement read now names each scope's documents and the next one to issue.

**Kinds.** The governing terms' procedure decides who documents the month:

| Procedure | Our document | What it covers |
| --- | --- | --- |
| `gross_each_payee_invoices_v1` | `invoice` | Receive-direction lines only. Pay-direction lines are the counterparty's invoice to us. |
| `net_we_issue_v1` | `net_statement` | Both directions, with a net per due row. |
| `net_counterparty_issues_v1` | None | The counterparty issues; a preview is refused with `settlement_document_procedure`. |

**Ordinals.** Documents are kept per agreement, delivery month, exact currency
revision and kind.

- Ordinal 1 is the original. It needs every trade of the agreement to hold its issued
  monthly bill; otherwise it is refused with `settlement_statement_incomplete`.
- Each later ordinal is an adjustment that names its predecessor. It covers every
  in-scope gas bill direction that no document covers yet: an adjustment note, or the
  monthly bill of a trade booked or backdated into the month after the original.
- A gas bill's direction is on at most one document, with all its due instants.

**Labels.** An invoice-kind document is labelled `invoice` when its receive total is
positive, `credit_note` when negative and `nil_statement` when zero. A net statement
is always labelled `net_statement`; the sign of its net states who pays.

**Statement states.** D515's states gain two:

| State | Meaning |
| --- | --- |
| `refused` | The statement cannot be stated. `refusal` names why. |
| `incomplete` | Some trade of the agreement has no issued monthly bill for the month. |
| `ready` | Every trade holds its monthly bill and no document is issued yet. `next` is empty when we issue nothing: the counterparty issues, or a gross month has only lines we pay. |
| `documented` | Documents are issued and nothing remains to document. |
| `adjustment_due` | Documents are issued and some line is not on one. |

**Statement refusals.** Two refusals join D515's order:
`agreement_unresolved`, `bill_spans_agreements`, `settlement_terms_required`,
`settlement_statement_later_document`, `settlement_terms_changed_after_issue`,
`currency_revision_mismatch`, `settlement_clock_coverage`.

- `settlement_statement_later_document`: a document of the month takes effect after
  the read's business time. The read cannot state the month without it.
- `settlement_terms_changed_after_issue`: the governing terms differ from those of
  the month's issued documents in procedure, scope policy, products, due grouping,
  clock or tax treatment. Re-stating the same election as a new revision is allowed.

Each statement also returns:

- `documents`: the scope's issued documents the view sees, each with its number,
  kind, label, ordinal, predecessor, currency, date, late flag and totals;
- each line's `documentNumber`, or `null` while no document covers it;
- `next`: one entry per currency with lines to document, naming the kind, ordinal,
  predecessor and any refusal;
- `canIssue`: whether the reader may issue an unrefused next document now, on working
  data with `IssueSettlementDocuments`.

## Preview and issue

**Preview.** `POST /api/settlements/documents/preview` takes `{context, month,
legalEntityId, counterpartyId, agreementCode, currency, seriesId}` and records
nothing. It reads working data only (`historical_read_only` otherwise) and needs
`ReadSettlementStatements` and `ReadTradeParties` beside the trade read, rechecked
before the result is published.

- The statement read is assessed first. A refused statement, a currency the
  statement names no next document for, or a refused next entry is refused with that
  reason.
- The database then assembles the document from the facts the context knows and
  checks it is the one the statement named.
- The result is the document's canonical model, the number the series would
  allocate (`nextNumber`, not reserved), the `contentDigest` and a `previewHash`.

**The digest** covers everything the document prints or is governed by:

- the kind, the agreement revision, the month and the exact currency revision;
- the governing terms revision and the series;
- the document date;
- both parties' revisions and the billing details revisions it prints;
- the set of bill directions covered;
- the payments listed as not included, each with the code and reason it prints.

Covered bills are immutable, so their lines, amounts and due rows follow from that
set and the terms. The **preview hash** binds the request, the working context and
business time, the next kind, ordinal and predecessor, and the digest.

**Issue.** `POST /api/settlements/documents/issue` takes `{preview, operationId,
previewHash, contentDigest, expectedPreviousId, evidence}`. It needs
`IssueSettlementDocuments`, with the reader permissions, on working data, and is
refused to scheduled runs. `expectedPreviousId` is required, `null` for an original.
Evidence is 1 to 500 characters.

1. Under the billing lock, a retry of the operation returns its first outcome. The
   same operation with another request is refused with `settlement_document_conflict`.
2. A new operation by the same person over an identical request returns that
   request's document. A new operation over a document already issued after
   `expectedPreviousId` returns it when its digest, evidence and series match, and
   is refused with `settlement_document_conflict` otherwise. No number is allocated.
3. Otherwise the preview is prepared again under a context pinned for the operation.
   A changed hash or digest is refused with `settlement_document_stale_preview`; a
   different predecessor with `settlement_document_conflict`.
4. The database assembles the document once more under that context, requires the
   reviewed digest and predecessor, allocates the number and inserts the document.

The document's effective time is the working business time and its knowledge time is
the issue's publication. A deferred conservation check rejects any document that is
not consistent with what it covers and pins (`settlement_document_integrity`): each
covered bill direction's lines must equal that bill's determinations per due instant
in the document's currency; due groups, due rows, totals, label, late flag, kind,
display number and document date must follow from those lines, the terms and the
series; the predecessor must be the previous ordinal; and the digest must be that of
its pinned references. Which bills a document covers, whether an original is
complete and which number it takes are decided by the issue under the billing lock;
the check does not repeat them.

**Late issue.** A document carrying a line already due at its effective time is
allowed and flagged `issuedAfterDue`.

Conflicts and stale previews return HTTP 409; the other refusals return 422.

## Document read

`POST /api/settlements/documents/read` takes `{context, month, legalEntityId,
counterpartyId}`, with both party filters optional, and needs the preview's
permissions. It returns the month's documents visible at the selected business time
and knowledge cutoff, exactly as issued, and `later`: the agreements whose known
documents take effect after that business time. A document's model carries its
number, label, kind, ordinal and predecessor, document date, the late flag, both
parties with the billing details revisions it printed, the agreement, currency,
terms and series, its lines, due rows, totals and the payments not included, the
layout version, digest and evidence. The read is bounded to 500 documents
(`settlement_document_limit`).

## Screens

**Settlements → Statements.** Opening a statement also shows its documents and
each line's document number. Where the backend names a next document and the reader
may issue, the details offer, for each currency:

- a series choice, from the legal entity's series, that starts empty;
- **Preview**, which shows the document laid out as it would print, with the number
  the series would allocate;
- an evidence field and **Issue**. Issue sends exactly what was previewed. A retry
  keeps its operation, so an interrupted issue receives its first outcome.

**Settlements → Documents** lists a chosen month's documents in the shared filterable
table: number, label, date, counterparty, agreement, currency, totals, sequence and
timing. No month is assumed. Opening a document lays it out from its model under
`counterparty_document_layout_v1` with its evidence and digest; **Print** prints
that document alone. The page computes no amount and adds nothing to the model.

**Reference Data → Parties** gains two cards. **Document series** lists the series
and, for `ManageDocumentSeries`, creates one; every field starts empty. **Billing
details** lists every revision and, for `ManageBillingDetails`, records the next
revision of the chosen party against its current head. A blank tax registration is
sent as none.

## Authority

Migration 0474 adds `IssueSettlementDocuments`, `ManageDocumentSeries` and
`ManageBillingDetails`.

- `settlement_officer` gains `IssueSettlementDocuments`.
- A new opt-in `settlement_administrator` role holds `ManageDocumentSeries`,
  `ManageBillingDetails`, `ReadSettlementStatements` and the human trade-reader
  prerequisites: `ReadMarketData`, `ReadTrades`, `ReadTradeParties`, `ReadPhysical`,
  `ReadRecInventory` and `ReadGasOwnedHoldings`.
- No existing principal receives the new role.
- Every operation rechecks current authority before publishing its result. Historical
  reads use the selected business time and knowledge cutoff and never restore old
  permissions.
- None of these operations is in the assistant's catalog.

## Departures from the design, decided while building

The [design](superpowers/specs/2026-12-02-counterparty-statements-design.md) has been
updated to match.

- **A series dates by an exact published clock capture**, not an IANA zone name, as
  the terms' due grouping already does.
- **One governing terms revision per document.** Terms take effect by delivery month
  (D515), so a document pins one revision rather than a terms table.
- **A net statement keeps its label** whatever its sign; only invoice-kind documents
  become credit notes or nil statements.
- **Refusal codes keep their operation's prefix**, for example
  `settlement_statement_incomplete` and `settlement_document_stale_preview`.
- **The preview names the series**, so the reviewed number format and document date
  are those issued.
- **Previews read working data only.** A preview reviews an issue, and an issue is on
  working data.
- **Bill coverage is unique outright.** Without the full credit note, no document
  stops being current, so `(bill, direction)` is unique across all documents.

## Remaining work

- **Phase B, later slices:** remittance instructions with second-person approval,
  the full credit note and replacement (which must relax the outright coverage
  uniqueness to current documents), and dispatch evidence.
- **Later phases:** statement of account, cash application, received invoices and
  disputes, and other products.
- **Assistant:** statement and document reads are not yet in the operation catalog.
- **Document dates follow the working business time.** As the design states, a
  document's effective time, date and late flag are those of the working business time
  it is issued at. Nothing compares that time with the wall clock, so an officer who
  selects an earlier working business time issues a document dated then; only the
  series' date order and the clock's coverage bound it. Whether to bound it further is
  an open policy question.
- **Scale:** no benchmark has been run. The statement read assesses each candidate
  trade separately, up to 256 trades, and each document is assembled from the
  month's visible bills.
