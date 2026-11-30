# Close-triggered lifecycle sweep (D486)

Status: design for owner review, 2026-11-29; migration 0431 and its native checks implemented. Synthetic examples only. Nothing
here is implemented until the verification section records it.

## Intent

Today a lifecycle task is saved by hand, one occurrence of one trade at a time,
against a close that already exists (D401). End of day needs the opposite: when
a close session's close is recorded, every due futures margin occurrence, listed
option expiry and swap period determination in the chosen books is found and
dispatched under each trade's saved policy, and whatever cannot be dispatched is
reported, never defaulted.

## Decided by the owner (2026-11-29)

1. **Trigger.** A recorded close in force for an enrolled close session. Recording
   a close raises no notification, so the enrollment polls.
2. **Window.** An explicit business-day window of at most 366 days, matched
   against each close's session business date. Holidays need no separate
   calendar: the session's calendar already admits closes only on its business
   days, and the next close covers anything that fell due before it.
3. **Replaced closes.** When a newer close replaces the one in force for a session
   and day, the new close is swept again. Occurrences already dispatched for an
   earlier close are reported; native idempotency acknowledges identical facts
   and refuses conflicting ones visibly.
4. **Actions.** `futures.margin`, `option.expiry` and `swap.determine`; an
   enrollment selects any non-empty subset.
5. **Cadence.** An explicit polling interval of 60 to 3,600 seconds per enrollment.
6. **Swap due policy** `swap_period_ended_by_close_business_day_v1`: a configured
   swap payment period is due when the close's business date is on or after the
   period's `delivery_to`. If a fixing is still unpublished, the native
   determination refuses with its structured code and the next close retries.

## Where this sits

- Reuses the D459 recurring scope machinery (jobs, runs, `claim_lifecycle_next`,
  run contexts, `lifecycle_results` discovery mode, the worker route) and the
  D401 one-off child task, unchanged in meaning.
- Generalizes the gas-only parent branch of `automation.create_lifecycle_job_scoped`
  and the shared helpers that branch on `gas_billing_scope`, so a second scope
  kind can dispatch children. Each replaced helper is digest-guarded as in 0410.
- Per-trade configuration stays required: an option profile, a margin adoption,
  a swap profile. Book- or desk-level policies are later work.

## Enrollment

`POST /api/lifecycle/sweeps/enroll`, saved by `automation.save_close_sweep_enrollment`.
The owner needs `RunJobs`, `ReadMarketData`, `ReadTrades`, `AmendTrade` and, when
`option.expiry` is selected, `BookTrade`. Source fields, all required:

| Field | Meaning |
| --- | --- |
| `session` | Close session code |
| `from`, `to` | Business-day window, `from < to`, at most 366 days |
| `bookIds` | 1–64 books visible to the owner |
| `actions` | Non-empty subset of the three actions |
| `futuresPolicyId`, `futuresPolicyRevision` | The `futures.margin` policy (discovery supplies none); null unless futures are selected |
| `swapDuePolicy` | `swap_period_ended_by_close_business_day_v1`; null unless swaps are selected |
| `physicalDelivery` | Whether occurrences whose margin policy delivers physically may be dispatched; true requires `ReadGasOwnedHoldings` and `RecordGasOwnedHoldings` (design call below) |
| `discoveryPolicy` | `lifecycle_close_sweep_v1` |
| `pageLimit`, `dispatchLimit` | 1–8; dispatch ≤ page |
| `childTimeoutSeconds`, `childMaximumAttempts` | 1–30; 1–3 |

The schedule carries `intervalSeconds` 60–3,600. Saves are idempotent by request
id; a new revision cancels idle children and refuses while any run is in flight.

## Each cycle

The worker claims the due enrollment like any lifecycle task and, for a sweep, calls
`automation.run_close_sweep_page()` and publishes its outcome as the run's discovery
result in the same transaction. SQL alone computes and dispatches the page; the worker
submits nothing it derived itself.

1. **The close.** The close in progress, else the oldest close in force for the session
   whose business date is in the window and whose `publication_order` is above the
   enrollment's cursor. A close replaced before it is reached is skipped; its
   replacement has a higher order and is swept in turn.
2. **Candidates**, in a fixed order (action, trade, binding, occurrence) after the page
   cursor, reading trades at the run's admitted context and the close instant:
   - futures: adopted margin occurrences with `at <= close.at` in enrolled books;
   - options: held option trades whose contract `expiry_at <= close.at`;
   - swaps: configured swap periods with `delivery_to <= close.business_date`.
3. **Assessment** of each candidate, recorded before any dispatch:
   `already_processed` (a native outcome exists: an expiry event or no remaining lots,
   a margin determination, a swap determination), `configuration_required` (no option
   profile), `physical_delivery_excluded`, or `ready` with the exact child definition.
4. **Dispatch.** A ready candidate without a child for (enrollment, close, action,
   trade, binding, occurrence) becomes a one-off child anchored to that close, under the
   trade's own policy (futures: the enrollment's). Child admission accepts only that
   exact assessment of the running page. The dispatch limit and owner quota defer the
   rest with backpressure; a product refusal of one child is recorded and the page
   continues; authority and fence failures abort the page and keep its cursor.
5. **Progress.** A deferred page keeps its cursor and retries in 60 seconds; a full page
   moves the cursor and continues in a second; a finished close advances the
   enrollment past it, and the next page follows in a second if another close waits,
   otherwise at the enrollment's interval.

Scan runs have trading writes denied, as gas scans do; children run under the
ordinary owner, delegator and service intersection.

### Design call: physical delivery is explicit

A child inherits the scan's capability set, so a sweep that may dispatch occurrences
whose margin policy delivers physically must hold the gas holdings permissions.
Requiring them of every futures or options sweep would block financial-only users;
deriving them from the currently booked trades would change a running job's
authority. The enrollment therefore states `physicalDelivery`, and a sweep enrolled
without it reports such occurrences as `physical_delivery_excluded`.

## Persistence

New tables in `automation`, owned by `openetrm_security_owner`, forced RLS,
immutable except progress: `close_sweep_enrollments`, `close_sweep_books`,
`close_sweep_progress` (close cursor and in-close page cursor),
`close_sweep_assessments`, `close_sweep_dispatch_results`, `close_sweep_children`
(unique per enrollment, close, action, trade, binding, occurrence) and
`close_sweep_scan_results`. Migration 0431 also extends the shared lifecycle helpers
for the `lifecycle_close_sweep` handler, each guarded by the digest it replaces.

## Reads and UI

Jobs gains **Close lifecycle sweep** beside Daily gas processing: books, session,
window, actions, futures policy, limits and interval, with Preview before Enroll.
The job's details list each swept close with its assessments and dispatched
children. An EOD status view across sessions is the next step, not this one.

## Verification

- Native: enrollment admission and idempotency; authority (owner, service,
  missing `BookTrade`); cursor across closes; a replaced close swept again;
  child uniqueness; dispatch limit and quota backpressure; refused page
  tampering; guarded helper digests.
- Real worker: a recorded close dispatches an automatic option expiry and a
  review futures margin child, both completed by the scheduler.
- Preview HTTP: enroll over HTTP, record a close, observe the children complete.
- Browser: the Jobs form, preview and enrollment.

## Known limits

- One close session per enrollment; several sessions need several enrollments.
- Missing closes (a business day past its cutoff with none recorded) are not
  detected here; that belongs to the EOD status view.
- The service/claim starvation issue recorded under D485 applies to children too.
