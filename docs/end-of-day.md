# End of day

Implemented on `codex/lifecycle-eod`, pending review and merge. This is an
operational status view, not financial sign-off or deployment qualification.

## Inspect a day

Administration → End of day reads one explicitly chosen business day. The
session lanes visualize recorded prices and processing of enrolled books;
summary cards show recorded and overdue closes, attention, review and missing
enrollment. Select a lane or session row for the job details and waiting reasons.
All totals come from the backend. The session ledger is filterable and paged at
50 sessions; cards describe only the current page. Large detail tables render
100 rows per page; their filters apply to the displayed page. The native report
classifies the complete visible enrolled scope, including rows beyond that page.

The close session's exact published calendar decides whether a close is due.
Holidays and weekends remain calendar-closed, before-cutoff dates upcoming,
and missing calendar coverage or ambiguous clocks unavailable. The currently
recorded close in force is shown independently of later calendar configuration;
an inaccessible head is unavailable, without falling back to an older close.
A replacement is never combined with the previous close. Configuration and processing status are current operational
reads regardless of the financial valuation header. Historical reconstruction
of operational job status is not implemented.

`POST /api/jobs/end-of-day` requires `ReadJobs` and `ReadMarketData`, an explicit
`businessDate` and zero-based `page`. Job rows and all job-derived totals use
the same owner/workspace job-management scope as Jobs, frozen at admission so a
management grant activating during a read cannot widen its scope. Exception
details expose operational reasons without trade identifiers. “No sweep enrolled”
means none is visible to this reader for that session and day. Original permission
deadlines are checked during the native read and again at managed commit. Scheduler
registrations are configuration evidence, not a live heartbeat.

## Processing states

| State | Meaning |
| --- | --- |
| No sweep enrolled | No visible current enrollment covers this session and day |
| Waiting for close | Enrollment exists; a close has not been recorded |
| Processing pending | Enrolled scanning or a child task remains outstanding |
| Needs attention | A job is paused, blocked, expired or cancelled; a scheduler observed a permission wait; an occurrence needs configuration or was excluded; or child dispatch was refused/deferred |
| Review required | A child retained a manual action or review proposal |
| Enrolled scope assessed | Receipts prove the current visible enrollment profiles scanned this close and their visible children completed without those exceptions |

The last state qualifies the enrolled scope only. It does not prove all trades
are configured, all product actions are supported, payments were received, or
the books were signed off. Futures without margin adoption and swaps without
profiles do not enter a close sweep. An expired unconfigured option is reported
by its sweep. Users must explicitly choose books, actions, product profiles,
policies and physical-delivery participation in Jobs and Lifecycle.

This view covers lifecycle close-sweep enrollments and their children. The
separate D521 volatility surface sweeps and their fitting jobs remain in Jobs
and their sweep reports; they do not contribute to these EOD totals.

## Stalled tasks

Each scheduler traverses due lifecycle tasks using its own observations. Every
inspected task advances that worker's bounded 32-task window; another worker's
permissions and polling do not reset its traversal. Only its registered market
catalog participates. Polling never waits for a runtime holding its run lock.
Expiry and exhausted-lease cleanup do not require the ability to execute the
financial operation; they preserve fences and never extend deadlines.

A missing owner/delegator or worker capability leaves the task active for a
qualified worker or later restoration. Jobs displays which worker observed the
wait and when. Observations are invalidated by a job revision or security epoch
change, and a successful claim clears their reasons. They are operational
observations, not financial outcomes or an assertion that every worker failed.

## Product setup versus the demo seed

The scheduler, enrollment APIs and forms, fair polling, authorized diagnostics,
and this status view are open-source product features. Each installation must
explicitly register its service/runtime logins, market scope, service grants,
close sessions/calendars, books and product policies, then enroll its work.
Hosted scheduler activation remains a separate deployment qualification.

The interactive seed supplies disposable service identities and synthetic action
policies: option expiry automatic; margin, swap determination and daily gas
billing on review. These are demonstration choices, not installation defaults.
The local D526 seed now configures supported seeded futures and swap periods,
two listed gas options and a daily fixed-entry gas billing example, and enrolls
their work. The ordinary public product contains this seed code; its instances
remain private, disposable synthetic previews. It changes no hosted installation.

### Seeded end-of-day walkthrough (D526, pending merge)

Start a standard preview with `--with-exchange`. In Administration → End of day,
inspect **1 February 2021** in the baseline example and **1 December 2026** in
the exchange example, selecting the **Synthetic end of day** session.

- Baseline futures have exact dated margin policies and adoption. Each existing
  swap payment period has a saved determination profile. Their close-driven
  jobs produce review proposals. A separate recurring Daily gas processing
  enrollment uses an explicit scheduled quantity and final allocated quantity
  for one synthetic gas day; its review is available in Jobs.
- The exchange example supplies separate, labelled synthetic daily and final
  settlement observations. Original trader marks retain their original roles.
  At the 24 November close a one-lot gas call with strike 3.15 exercises against
  the supplied 3.25 settlement; a call with strike 3.35 expires. Both use the
  saved automatic expiry policy. The exercise creates its strike-basis future
  with exact margin and physical-continuation adoption. The 1 December close
  can then discover that new future and retain its margin review.
- Qualified futures use V2 margin policies: include the opening instant, an
  explicit daily occurrence and final occurrence, payment due at each occurrence,
  0.01 cash increment, half-even rounding at the held-binding payment total.
  Native swap profiles select the existing nominal-due, completed-period P&L
  and explicit-correction contracts. These are stated synthetic example terms,
  never installation defaults.
- Gas continuation uses an owned account, a longer-dated exact asset mark,
  currency-curve carrying, retained UTC delivery bounds and principal due at
  noon one calendar day after delivery ends. Its physical-delivery action policy
  is manual. Automatic option expiry creates no physical title or payment.
- The existing physical crude future is reported as
  `physical_continuation_adapter_unavailable`. It is not adopted to a gas
  account or treated as cash-settled. See Lifecycle's futures setup and the
  startup setup-gap count. Wider crude futures continuation is product work.

The real workers process at most eight sweep items per run at a 60-second
interval. Populated scopes can take several minutes to finish. **Review
required** is the expected terminal processing state under these policies;
financial determination and payment remain unapproved. Other price-browsing
sessions are separate from the explicitly enrolled synthetic EOD session.
Both catalogs' service registrations, grants and product setup finish before
either worker starts, so startup does not change authorization while a first
sweep is running.

Seed operations use ordinary authenticated product operations and preserve
their exact request IDs and timed bodies in private preview files. Accepted
bookings and quantity records reconcile by their public status operations;
configuration commands retain native receipt replay. No session cookie or
credential is included in the repository.

| Work | Product capability | Required setup / seed gap |
| --- | --- | --- |
| Futures margin and final margin | Native operation and one-off/close-sweep tasks | Exact dated margin policy, adoption, final evidence and action policy |
| Listed-option expiry | One-off/close-sweep tasks; native exercise into a future | Option profile and underlying margin/delivery continuation; final settlement |
| Swap determination | One-off/close-sweep tasks | Saved period profile, action policy and all required fixings |
| Daily fixed-entry gas billing | Recurring bounded Daily gas processing | Explicit books, fixed date window, quantity sources and billing policy |
| Indexed/monthly gas billing | Product-specific billing and review | Does not inherit daily fixed-entry scheduling by association |
| Close recording | Authorized session operation | Session calendar, cutoff, curves, permissions and complete marks; recording remains explicit |
| Risk reports | Retained risk workers and selected existing-close jobs | Separate worker/profile and exact close inputs; not an automatic EOD sign-off stage |
| Market/interval collection | Explicit source-specific collection | Entitled source configuration; synthetic marks are not an official live feed |
| Physical delivery, elections and cash payment | Evidence-based product operations | An elapsed timer cannot invent a nomination, receipt, title transfer, assignment notice or payment |
| Volatility surfaces | Explicit fit jobs and D521 close-triggered sweep enrollments | Surface sweeps stay in Jobs and their sweep reports; they do not enter EOD totals |

Remaining work includes trade-level setup completeness by book, a deployment
provisioning workflow, live worker heartbeats, additional qualified recurring
product adapters and a retained end-of-day approval/sign-off workflow.
