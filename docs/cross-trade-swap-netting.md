# Cross-trade swap payment netting

D501 selects `explicit_cross_trade_swap_net_v1` for a bounded payment-netting
release. The implementation adds a managed calculation, native
records, review/record/status operations and a Lifecycle actions workspace. It does not
implement portfolio margin, collateral, close-out netting or automated payment
execution. The [broader design](cross-trade-netting-margin-design.md) and
[phased plan](cross-trade-netting-margin-plan.md) retain those later milestones.

## Selected financial contract

An agreement explicitly enrolls at least two exact financial swap trade
revisions. Every member has the same exact legal entity and counterparty.
Eligibility evidence, a finite effective interval, active/withdrawn state and a
stable cash-source identity are mandatory. Matching parties never creates an
agreement automatically. Agreements are immutable revisions; the migrations seed
no executable agreements or financial amounts.

A payment selects between two and 256 nonzero gross allocations across at least
two enrolled trades. Allocations must share the exact currency reference
revision, rounding, recognition/correction policies and due instant. They must
be due by the entered settlement time. Each allocation has its obligation's sign
and cannot exceed its remaining amount. Their exact signed sum equals the
observed cash; no FX conversion or inferred allocation is performed. Negative
amounts pay, positive amounts receive. Partial and zero-net discharges are
supported; zero cash still has explicit, balanced gross applications.

The policy rejects effective times earlier than affected trade/settlement
activity. It does not rebuild intervening balances for backdated changes.
Existing single-trade cash and determination writers also refuse insertions
before a later cross-trade application affecting their trade.

## Records and conservation

`netting_sources` names the cash-evidence namespace and exact owning entity.
`netting_agreements` and `netting_members` retain eligibility and membership.
`netting_payments` holds the single observed cash fact, keyed by catalogue,
source, source reference and observed instant. A conflicting amount, currency,
agreement or original application/evidence is refused, never treated as a new
payment under the same source key. A new agreement revision may explicitly select
a different cash source. Equal references and observed times in different source
namespaces identify distinct payments; retries still recover each original fact.

`netting_events` retains record, allocation amendment and reversal revisions.
`netting_lines` stores each event's complete current application set.
`netting_attributions` links each changed trade to its native allocation record.
The native trade ledgers hold application deltas; their sum equals the external
cash change. The external payment header is not added again to trade cash, PV or
P&L totals. Existing trade valuation/history readers consume the same native
allocation ledger as before.

For an observed +50 payment applied -300/+350:

| Operation | External cash change | Native allocation change | Remaining gross balances |
| --- | ---: | --- | --- |
| Record | +50 | -300 / +350 | 0 / 0 |
| Repair to -250/+300 | 0 | +50 / -50 | -50 / +50 |
| Reverse repaired payment | -50 | +250 / -300 | -300 / +350 |

An allocation repair preserves original cash identity and currency. It restores
old applications and applies replacements atomically, including removed owners.
A correction with different cash requires reversal and a new observed fact with
its own evidence. Reversal derives the entire current application set and
cannot be split through the single-trade payment API. A reversal corrects the
recorded settlement; it does not initiate a bank transfer or assert a real refund.

New applications and allocation repairs require the payment's agreement revision
to remain active and current, with its enrolled trade revisions still current.
After an agreement/trade revision changes, reversing the original group remains
available under current authority and current trade sequence fences; its original
agreement and source identity remain unchanged. Re-enroll changed trades in an
explicit new agreement revision before recording a new settlement. Migrating an
old payment's applications to a successor agreement is outside this release.

Exact command retry returns the first outcome for the same actor/request bytes.
An equivalent observed fact under a fresh request ID acknowledges the existing
fact without adding cash or changing financial sequences. Equivalent correction
facts preserve their original application revision. Agreement A/B/A
acknowledgements do not reactivate revision A. New correction evidence/effective
time can create an event revision even if the applied amounts are unchanged.

## Admission and time

The native writer independently checks allocations and current heads. The managed
preview hash is a review identity, not database write authority. Existing and
cross-trade writers share the settlement transaction lock and trade sequences.
All affected owners are fenced, including owners removed by an application repair.

Source admission, original write deadlines and current permission checks are
separate. Native writers capture their deadlines before waiting. Deferred guards
recheck the original deadline, source admission, receipt ownership and current
permission at commit, including fresh acknowledgements and exact command retries.
Historical reads use explicit business time and the resolved knowledge cutoff;
later payments or corrections do not enter earlier views. Current authority
continues to apply to referenced members and sources.

Two opt-in roles are available: `netting_agreement_admin` and `netting_operator`.
They grant `ManageNettingAgreements` and `RecordNetSettlements`, respectively,
with the existing human trade-reader prerequisites: `ReadMarketData`, `ReadTrades`,
`AmendTrade`, `ReadPhysical`, `ReadRecInventory` and `ReadGasOwnedHoldings`
(D444/D460). These reads allow complete mixed-book inspection; the netting roles
grant no physical, REC or owned-gas mutation capabilities. No existing principal is
automatically granted either role. The repository's catalogue permission model
continues to apply; this feature does not introduce per-book ACLs.

## API and workspace

UI and other callers use these authorized business operations:

| Operation | Implemented purpose |
| --- | --- |
| `POST /api/swaps/netting/read` | Read the agreement directory or an exact agreement revision with obligations, trade versions and settlement history. |
| `POST /api/swaps/netting/preview` | Review `agreement`, `record`, `amend` or `reverse` details against the selected context. |
| `POST /api/swaps/netting/record` | Commit the reviewed operation with its preview hash and operation ID. Repairs and reversals use this same endpoint. |
| `POST /api/swaps/netting/status` | Recover the current actor's retained command outcome. |

Read and preview take an explicit financial-swap context; writes require current
working knowledge. Monetary values travel as exact strings. The managed backend
calculates eligibility, balances, allocations and net totals. The implementation
is in [CrossTradeNettingStore](../src/OpenEtrm.Api/CrossTradeNettingStore.cs),
[CrossTradeSwapNetting](../src/OpenEtrm.MarketData/Trading/CrossTradeSwapNetting.cs)
and migrations [0451](../db/migrations/0451_cross_trade_swap_netting.sql) and
[0452](../db/migrations/0452_cross_trade_swap_settlement.sql).

### Workspace walkthrough

Prepare supported booked financial swaps and record their final determinations
through the existing [swap lifecycle](swap-settlement.md). Netting consumes those
native obligations; opening an agreement does not determine a price or create a
payable. Use synthetic data for local review. The standard preview's sample
trades alone do not supply a netting agreement, role grants or a due settlement
date with the necessary inputs.

1. Grant `netting_agreement_admin` for agreement setup and `netting_operator` for
   settlement recording to the appropriate account. Existing principals receive
   neither role automatically. Select a financial snapshot with current knowledge
   at or after the intended settlement or correction time.
2. Open **Lifecycle → Cross-trade netting**. Select an agreement row to inspect
   its obligations and settlements, or choose **New agreement**. Enter eligibility
   evidence, effective-from/until times, status, cash-source identity and at least
   two exact trade revisions. Choose **Review details**, then **Save agreement**.
   Use **Edit agreement** to create a new revision of an existing agreement.
3. Select an **Obligations** row to inspect its original contribution, outstanding
   amount, due time, Side, delivery period and exact trade/currency references.
   A selected table row is for inspection; it does not authorize an allocation.
4. Choose **Record net settlement**. Enter the observed signed net amount, source
   reference, settlement time and evidence; choose the exact currency revision.
   Explicitly select each obligation to apply and enter its signed amount.
   The allocations must span at least two enrolled trades and satisfy the common
   due and currency terms. No amount or allocation priority is inferred.
5. Choose **Review details**. Check the backend's net cash, gross paid/received
   values and each outstanding-before/change/after result. Choose
   **Record settlement** to commit. A stale or invalid review must be corrected and reviewed
   again. Editing an input withdraws the previous review.
6. Select a **Settlement history** row to inspect its source reference, original
   cash, agreement revision and retained application history. **Repair allocations**
   preserves the original cash and reference while replacing its applications;
   **Reverse settlement** restores the current applications and records the inverse
   cash correction. Each requires evidence, a correction time and a new review.

For a synthetic -300 payable and +350 receivable, enter allocations -300/+350
and net amount +50. A partial -100/+120 application records +20 and leaves
-200/+230. To test repair on that partial settlement, replace its applications
with -80/+100: cash stays +20 and the outstanding balances become -220/+250.
Reversing the repaired settlement restores -300/+350 and records -20 cash.
The [conservation examples](#records-and-conservation) also cover a full payment.
These are entered test facts, not seeded financial defaults.

### Shared tables and row details

The [netting workspace](../web/src/cross-trade-netting.ts) uses the existing
[data grid](../web/src/data-grid.ts) for all four record lists:

| Table | Selecting a row opens |
| --- | --- |
| Agreements | The selected agreement's evidence, membership counts, obligations and settlement history. |
| Obligations | Native determination, original/outstanding cash, due and delivery terms, trade sequence and exact currency references. |
| Settlement history | The original payment, retained application revisions and permitted repair/reversal actions. |
| Allocation history, within settlement details | One exact application revision, evidence, effective instant and its trade/obligation amount; events with no applications remain inspectable. |

The workspace uses the shared theme tokens for colors and contrast. Each table
supports text search, column filters, sorting and keyboard selection.
Lists with more than 25 rows use 25-row pages. Paging and filtering affect the
already-authorized display, not financial eligibility or command membership.
Within the mounted workspace, filters and column layouts survive form navigation
and are separate for each agreement; allocation-history filters also identify
the payment. Changing actor/context or remounting the workspace starts fresh table
state. Dates display in the user's timezone and sort by exact UTC keys, including
sub-millisecond precision. Time entry uses the existing backend timezone resolver.

Historical views allow filtering, selection and inspection while disabling
writes. If a write's outcome is uncertain, **Check outcome** reads the retained
receipt and **Retry original request** resends its original bytes. The pending
command survives editor remounts per actor, including a denied browser-storage
fallback. A delayed response from an older editor cannot clear or overwrite a
newer pending request. Creating a different payment is not a way to resolve an uncertain one.

## Planned cross-margining and other limits

This release implements swap payment netting only. The
[design](cross-trade-netting-margin-design.md) and
[delivery plan](cross-trade-netting-margin-plan.md) keep the remaining work explicit:

| Phase | Planned capability; not implemented here |
| --- | --- |
| D — Bilateral assessments | Separate margin agreements and complete eligible portfolios; current exposure, a VM target and an internal scenario-based IM estimate. |
| E — Calls and cash collateral | Issue/supersede/dispute calls, record transfers and returns, reconcile partial settlement and unapplied cash; keep posted/received IM separate. |
| F — Cleared accounts | Explicit account/program enrollment, internal assessments, external requirement statements and position/requirement reconciliation. Account VM cash netting needs its own qualified adapter. |
| G — Qualified methods and extensions | Contractual/official model qualification, permitted cross-account offsets, additional collateral/products and separately authorized external integrations. |

No margin assessment, margin call or collateral account is created by payment
netting. Existing futures variation-margin settlement remains a separate native
lifecycle; it does not implement portfolio IM or cross-margin offsets. The proposed
synthetic margin examples do not select live agreement terms or an official model.

Cross-currency settlement, gas/crude netting, early payment, inserted backdated
balance transitions, default close-out netting, bank dispatch and automated group
settlement are outside the current profile. An expired swap amendment through the
fresh-instrument booking pricer is not qualified by this feature. General treasury
reporting and production deployment require their own verification.

## Verification

Use an isolated, unmodified PostgreSQL instance and synthetic fixtures:

```sh
dotnet run --project tests/OpenEtrm.MarketData.Checks -- --swap-settlement
dotnet build tests/OpenEtrm.Api.Checks
python3 tools/check_cross_trade_netting.py --pg-bin /path/to/postgresql/bin
npm --prefix web run build
node --test web/tests/cross-trade-netting-browser.test.mjs \
  web/tests/lifecycle-swap-net-browser.test.mjs \
  web/tests/regular-table.test.mjs web/tests/user-time.test.mjs \
  web/tests/pending-command.test.mjs
```

The native runner requires the repository's supported Python version and a
`dotnet` executable on PATH (or `DOTNET`). It owns and removes its disposable
cluster. It reuses the existing swap lifecycle fixture and exercises group
cash conservation, managed preview/commit/status, historical knowledge views,
commit expiry, revoked retries, shared-ledger concurrency, separate cash-source
identities and guarded migration refusals. The lifecycle verification partition
invokes this runner; the orchestration regression checks that registration. The browser command requires an installed Chromium-compatible browser
(`CHROME_BIN`, or the test helper's local browser path); confirm the browser checks
ran rather than being skipped. Its fixtures own a disposable browser and mocked
synthetic API; they do not attach to an existing application or database.

The focused frontend checkpoint passed 40 checks across the five files above,
covering review/retry behavior, historical write guards, filters, row details,
paging, exact chronological sorting, draft preservation, timezone resolution and
delayed success/refusal/failure responses after a newer request has started.
A separate browser pass against an owned synthetic API/database verified agreement
and obligation reads, a +50 settlement review, and the recorded +20 partial
payment's repair/reversal controls. Live API previews confirmed zero cash change
for repair and -20 for reversal. Those checks did not send external cash.

The managed calculation checks, native integration and guarded-upgrade checks,
API build, web build and browser regression suite pass locally. Independent
review findings concerning admission, history and asynchronous UI behavior have
been resolved. These checks do not qualify later margin phases or an expired
swap amendment through the existing fresh-instrument booking pricer.

The [verification record](verification.md#cross-trade-swap-payment-netting-d497)
distinguishes local PostgreSQL 19/browser checks, CI results and later base
integration checks. All use isolated synthetic data.
No live agreements, production migrations, external payments or margin models
are activated by these changes.
