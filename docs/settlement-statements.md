# Settlement terms and counterparty statements

D515 implements Phase A of the [counterparty statements design](superpowers/specs/2026-12-02-counterparty-statements-design.md)
(P46) for physical gas. It adds two things:

- **Settlement terms**: an election per agreement that states how the agreement's cash is grouped, netted and documented.
- **A statement read**: for one delivery month, what each party owes under each agreement, built from the gas trade bills
  already issued.

Nothing here records a payable or moves a payment. [Counterparty documents](settlement-documents.md) (D523) add the
numbered invoices and net statements, their series and billing details; the statement read names each scope's documents
and the next one to issue. Every amount is a sum of daily determinations the gas ledger already rounded.

## Settlement terms

A terms revision belongs to an agreement by its `code`. It also pins, as evidence, the agreement revision it was recorded
against, which must be that agreement's current revision. Terms are their own record, so adopting or correcting them needs
no new signed agreement revision.

| Field | Values | Meaning |
| --- | --- | --- |
| `effectiveMonth` | First day of a month | The first delivery month the revision governs. |
| `procedure` | `gross_each_payee_invoices_v1`, `net_we_issue_v1`, `net_counterparty_issues_v1` | Each party invoices what it is owed, or one named party issues a net statement. |
| `scopePolicy` | `agreement_delivery_month_v1` | One statement per agreement and delivery month. |
| `products` | `["physical_gas"]` | The only product with a statement consumer. Other products are refused (`settlement_terms_product`). |
| `dueGrouping` | `due_instant_v1`, or `due_date_in_zone_v1` with `clock` | Which lines share a due row and may net: the exact native due instant, or its local date under one exact published clock capture. |
| `taxTreatment` | `no_tax_lines_v1` | No tax lines or legends. |

**Which revision governs a month.** It is the revision with the latest `effectiveMonth` at or before that month, and the
highest revision among those. Only revisions known at the read's knowledge cutoff count. A revision has no business time of
its own: its effective month carries that meaning. So terms recorded today for January 2021 govern a January 2021
statement read at a January business time, once known. A month earlier than every
revision has no terms. Status and `valid_to` restrict new bookings, not settlement, so terms keep governing months
delivered under a terminated or expired agreement.

**Saving.** `POST /api/desk/settlement-terms` takes `{operationId, record}` and needs `ManageAgreements` on working data.

- A retried operation returns its first outcome. The same operation with a changed record is refused with
  `desk_request_conflict`.
- Saving terms identical to the current head returns that head and adds no revision. Identity is the parsed values, so
  the same terms written differently are the same fact.
- Any other save is a new revision, made against `expectedRevision`. A stale expected revision is refused with
  `desk_stale`.
- So terms that were superseded govern again only by being stated again as a new revision.
- The refusals are `settlement_terms_input`, `settlement_terms_product`, `settlement_terms_policy`,
  `settlement_terms_clock` and `settlement_terms_agreement`. A superseded agreement revision is refused with `desk_stale`.
- A clock must be a sealed, visible capture the reader may read, the same set the directory offers.

`POST /api/desk/settlement-terms/read` lists every revision with the supported choices and the published clocks the reader
may use. It needs `ReadTradeParties`, and offers editing only on working data.

## Statement read

`POST /api/settlements/statements/read` takes `{context, month, legalEntityId, counterpartyId}`, with both party filters
optional. It needs `ReadSettlementStatements` and `ReadTradeParties` in addition to the trade read, rechecked before the
result is published. It returns one statement for each legal entity, counterparty and agreement with gas activity in the
month: a delivery period overlapping it, or a visible determination or bill in it. Parties are matched on each trade's
latest visible revision. The read is bounded to 256 active gas trades (`settlement_statement_limit`); choose a legal
entity and counterparty to narrow it.

**Which trades belong to an agreement.**

- Only an admitted trade revision places a trade under an agreement. Matching parties never do.
- A trade belongs to the agreement its latest visible revision was admitted under.
- Each documented determination belongs to the agreement its own trade revision was admitted under.
- Each trade's month is assessed exactly as its monthly bill read assesses it.

**Lines** are the issued monthly bills and adjustment notes of the month. There is one line per document, booked direction
and native due instant. A line's direction is its payment's booked direction, so a pay-direction correction can be positive.

**Due rows** group lines by currency and due group. Each row gives the receive total and the signed pay total. Their sum,
`net`, appears only under a netting procedure. Amounts in different currencies are never added.

**States.**

| State | Meaning |
| --- | --- |
| `refused` | The statement cannot be stated. `refusal` names why. |
| `incomplete` | Some trade of the agreement has no issued monthly bill for the month. |
| `ready` | Every trade of the agreement holds its issued monthly bill, and no document is issued yet. |
| `documented` | Documents are issued and nothing remains to document (D523). |
| `adjustment_due` | Documents are issued and some line is not on one (D523). |

**Exceptions**, each naming its trade:

| Code | Effect |
| --- | --- |
| `agreement_unresolved` | Refuses every statement of the parties and month. The trade's revision has no admission: it was booked before migration 0377. |
| `bill_spans_agreements` | Refuses every statement it touches. The trade's documented determinations resolve to another agreement than its latest revision. |
| `trade_bill_missing` | Makes the statement incomplete. Its detail is the monthly bill state or refusal. |
| `trade_adjustment_pending` | Does not block. Determinations made after the trade's bill await its adjustment note. |

Refusals take precedence in this order: `agreement_unresolved`, `bill_spans_agreements`, `settlement_terms_required`,
`settlement_statement_later_document` and `settlement_terms_changed_after_issue` (both D523, see
[documents](settlement-documents.md#which-document-comes-next)), `currency_revision_mismatch` (the same currency code under
two reference revisions) and `settlement_clock_coverage` (a due instant outside the governing clock's captured coverage).
A refusal belongs to its statement; the rest of the read is unaffected.

The payments of each trade in the statement that monthly bills do not cover are listed as `notCovered`, with their reason:
charges, imbalance cash-outs, receipt and fuel stages, right-governed payments and unsupported index conventions.

## Screens

**Settlements → Statements** is the Settlements group's first page. It is listed for accounts with `ReadMarketData`,
`ReadTrades`, `ReadTradeParties` and `ReadSettlementStatements`, and reads in the header's context.

- No month is assumed: the page reads nothing until a delivery month is chosen and read.
- The statements appear in the shared filterable table: legal entity, counterparty, agreement, state, reason,
  procedure and due grouping.
- Opening a statement shows its terms revision and these tables, as the backend returned them:
  - due rows, with receive, pay and net (net only where elected);
  - lines by trade document, direction and due, with the counterparty document covering each;
  - the statement's issued documents;
  - exceptions;
  - payments not covered.
- Where the backend names a next document and the reader may issue, the details offer its preview and issue
  ([documents](settlement-documents.md#screens)).
- The page computes no amount. A state, reason or code it does not know is shown exactly as the backend named it.
- A changed header context clears the page until the month is read again.

**Reference Data → Parties → Settlement terms** lists every terms revision. On working data, an agreement manager records
a revision there:

- Agreement, first governed month, procedure and due grouping all start empty and must be chosen.
- A clock is asked for only when due dates group by local date.
- A retried save keeps its operation, so an interrupted save receives its first outcome.

## Authority

Migration 0467 adds `ReadSettlementStatements` and an opt-in `settlement_officer` role. The role holds that permission
plus the trade-reader prerequisites D501's roles carry: `ReadMarketData`, `ReadTrades`, `ReadTradeParties`,
`ReadPhysical`, `ReadRecInventory` and `ReadGasOwnedHoldings`. No existing principal receives the role. Saving terms
stays with `ManageAgreements`. Historical reads use the selected business time and knowledge cutoff and never restore old
permissions. Neither operation is in the assistant's catalog yet. Migration 0474 gives `settlement_officer`
`IssueSettlementDocuments` and adds the opt-in `settlement_administrator` role for series and billing details
([documents](settlement-documents.md#authority)).

## Departures from the design, decided while building

The [design](superpowers/specs/2026-12-02-counterparty-statements-design.md) has been updated to match.

- **Terms take effect by delivery month**, not by instant over gas-day intervals. A terms change therefore never falls
  inside a month, and the `settlement_terms_changed_in_period` refusal is not needed.
- **A statement is per agreement and month.** Currencies are sections of it, through the due rows; documents will be per
  currency in Phase B.
- **Agreement membership comes from admissions:** the latest visible revision for the trade, and each determination's own
  trade revision for its line. The per-binding rule was dropped.
- **One read** returns every statement with its details. The next document's preview is its own operation (D523).

## Remaining work

- **Phase B, later slices:** remittance instructions with second-person approval, the full credit note and
  replacement, and dispatch evidence. Series, billing details and issuing are [implemented](settlement-documents.md)
  under D523.
- **Later phases:** statement of account, cash application, received invoices and disputes, and other products.
- **Old trades:** trades booked before migration 0377 refuse their parties' statements until an admission backfill is
  designed.
- **Scale:** no benchmark has been run. The read assesses each candidate trade separately, up to 256 trades.
