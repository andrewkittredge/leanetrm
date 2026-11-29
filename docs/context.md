# Historical context and temporal data

Status: baseline approved for implementation and publication on 2026-10-16.
The broad baseline below remains a product contract. Shared contexts for existing
market observations, commodity/rate curves, exact definition/reference bundles,
schedules and contract-date candidates are qualified in owned previews; see
[implemented scope](implementation.md#shared-historical-market-view-and-administration).
Immutable synthetic futures booking history now shares the certified cutoff and
adds exact effective-instant selection. Latest-head futures and financial swap
amendments retain prior effective/knowledge views. Custom-curve effective
timelines now resolve under that same certified context (D189); exact booked
references remain pinned. General lifecycle transitions, native-curve activation
and production recovery remain unimplemented.

D375 removes the D334 after-cutoff close exception. A historical view uses the
recorded close known in force for its selected regional session and business day.
Neither a later close nor its price pins bypasses the cutoff. Current authority
still governs access. Saved results retain their original exact close without
silent recomputation. See [the decision](decisions.md#d375--exact-source-resolution-under-business-and-knowledge-time)
for the local qualification status.

This is a baseline product requirement, not an optional reporting feature. Read
with [architecture](architecture.md), [lifecycle](lifecycle.md) and [plan](plan.md).

## 1. Two independent historical coordinates

The application must answer both:

- What was effective at a business date/instant?
- What did this installation know at a selected point in its retained history?

Use `effective_from` / `effective_to` for the effective interval and `known_from` /
`known_to` for the knowledge interval. Point queries use `effective_at` and
`known_at`: "what was effective on this date, as known on that date?"
These are different coordinates. Bitemporal behavior is implemented in the
application's retained data model over an unmodified database; a database fork
or a different database product is not required.

Use the same effective/known terminology for operations/risk users, quants,
developers and AI agents. The UI can say "Effective on" and "As known on" while
the API/schema keeps precise identifiers. Separate contract attributes use explicit
names such as `contract_effective_date`, `delivery_start` and `delivery_end`.
They are not aliases for the row's historical effective interval.

An illustrative amendment:

```text
May 1:  Book a trade with quantity 100.
May 10: Record an amendment to quantity 120, effective May 5.
```

| effective_at | known_at | Selected quantity |
| --- | --- | --- |
| May 7 | May 7 | 100: the amendment was not known yet |
| May 7 | May 11 | 120: the later amendment changes the corrected view of May 7 |
| May 3 | May 11 | 100: the amendment is not effective on May 3 |

The example assumes resolved instants and sufficient retained coverage. Production
date/time selection must specify the applicable clock and boundary convention.

An instrument's future delivery dates are not its existence/effective-time filter.
A trade booked in May for November delivery can exist in the May environment.
Keep trade existence, effective terms and future scheduled delivery distinct.

## 2. Requested context and resolved context

The [valuation-layer contract](valuation-context-layers.md) specifies how to
separate source admission from hypothetical calculation time at the existing
valuation boundary. The executable ordinary-history restrictions below remain
in force. A clock layer is not a newly certified historical source context.

The user selects a requested business environment. The server resolves it once
into an immutable context token used throughout that environment.

Proposed request coordinates:

```text
RequestedContext
  scope
  effective_at
  known_at
  valuation_at       # explicit resolved instant
  market_as_of       # explicit resolved instant
  scenario           # explicit base selection or versioned scenario reference
```

An explicitly selected ordinary historical mode uses the selected instant for business
time, knowledge cutoff, valuation time and market cutoff. Advanced controls can
separate them, with explicit labels; changing one coordinate must not silently
change another.

This named mode is an explicit selection rule, not a missing-field fallback.
Expand it to complete visible coordinates and an explicit scenario selection
before evaluation; retain them in the resolved context. Without complete inputs
or an explicitly selected supported expansion rule, reject the request. Never
silently assume base scenario, current market, a valuation date or a cutoff.

The first historical valuation mode requires `effective_at = valuation_at` and
`market_as_of <= valuation_at`. A supported advanced mode may relax those constraints
only with explicit semantics. Selecting a pre-expiry trade state and valuing it
after expiry requires a defined lifecycle roll/projection and its necessary
fixing/exercise facts under the same knowledge cutoff; otherwise reject it.
`market_as_of > valuation_at` is hindsight, permitted only as an explicitly labeled
counterfactual analysis rather than ordinary historical valuation.

`market_as_of` limits market observation times; `known_at` limits what information was
available to this installation. These are not interchangeable. A forward price
observed in May may describe a delivery period in November.

The resolved context contains stable identifiers, including:

- Effective/valuation/market coordinates and the requested knowledge cutoff.
- Resolved committed revision/prefix pins for all participating data scopes.
- The market snapshot, actual contract aliases and curve/reference bindings.
- Applicable lifecycle state, rules, model and numerical policy versions.
- Scope, completeness/coverage status and context schema version.
- A context identifier/fingerprint carried by requests, responses and results.

Current permissions are validated separately; a historical token is not a
permanent access grant. The context is an immutable value, not an ambient mutable
clock or a long-lived database transaction.

Revision pins must form one causally consistent cut with complete dependency
closure across participating scopes. Individually valid prefixes fetched at
different times are insufficient. A trade referencing a shared curve or model
version requires that dependency to be included under the same knowledge
contract. A lazy reference discovered later must resolve within those pins or
fail; it cannot introduce a current dependency into the historical environment.

## 3. Business records and relationships

Retain logical facts/versions with half-open effective and knowledge intervals:

```text
effective_from <= effective_at AND effective_at < effective_to
known_from <= known_at AND known_at < known_to
```

Both axes use `_from` / `_to` consistently, with inclusive starts and exclusive
ends `[from, to)`. Document this in column comments and query contracts. Do not use
inclusive `BETWEEN` for temporal containment: it selects both versions at a shared
boundary. Validate `from < to` and reject incompatible overlapping history.

The knowledge columns are UTC timestamps (`timestamptz`), never calendar dates.
Retain supported subsecond precision for multiple corrections in one day. The
effective timeline also uses explicit instants; date-only contractual fields stay
separate dates and require an explicit clock/boundary when mapped to the timeline.
Database connections explicitly pin UTC timestamp transport, independently of
server defaults or process time-zone settings. API timestamps carry an offset
and normalize to UTC; display zones do not change
the selected instant.

Use one reserved finite end marker for open-ended timeline rows, consistently in
storage and API serialization. The proposed exact marker is
`9999-12-31T00:00:00Z`; each supported implementation must enforce this exact
timestamp bound. It is an exclusive
end, not a real business date or the last instant of an inclusive day. Reject real
timestamps/context selections at or beyond the reserved marker. Do not mix null,
database infinity and a finite sentinel within this convention. Lower bounds and
coverage remain explicit; an open end does not prove history existed indefinitely.

Knowledge endpoints are assigned by the trusted knowledge/publication protocol,
not by clients or imported source timestamps. Retained revision/commit identities
still provide ordering, concurrency and replay proof behind the timestamp query.
Equal timestamps and clock regressions require the qualified resolution rules
in section 5; precision alone cannot establish commit order or remove ambiguity.
Do not synthesize a claimed wall-clock availability time merely to make it unique.
Qualification must also define valid stored knowledge intervals under ties and
regressions. Revision ordering alone does not prevent zero-width or reversed
timestamp ranges. One candidate is complete publication batches whose final
projection is timestamp-addressable, with intermediate revisions retained for
journal/replay access; no representation is selected until its semantics pass
the resolver and storage tests together.

Retain replaced facts and the amendment/correction links. Serialize revision
allocation and validate that
no two incompatible states apply to the same logical record at the same pair of
coordinates. Range columns/indexes or equivalent indexed predicates and
transactional constraints are implementation tools, not substitutes for semantics.

Apply temporal selection to relationships as well as scalar fields:

- Portfolio-to-book membership and book-to-trade membership.
- Trade instrument bindings, quantities, terms and lifecycle state.
- Instrument/side definition references and any effective binding intervals.
- Price-index/location associations, curve recipes and calendar/convention binds.
- Relevant reference data and model-selection bindings.

Immutable instrument/side definitions can be retained once. The temporal fact is
which definition the trade or other relationship referenced under the context.
Do not resolve a historical trade through today's book membership, curve recipe
or calendar merely because the referenced object ID still exists.

Each instrument/quantity binding is held directly by Trade. Retain stable binding
and obligation keys inside Trade for history when necessary; this does not add
another quantity-bearing business class. Economic equivalence allows definition
reuse, not automatic netting of distinct lifecycle/settlement histories.

## 4. Market observations and corrections

Market data retains separate coordinates:

| Coordinate | Meaning |
| --- | --- |
| Factor/contract identity | The actual dated market input, including quote kind and units |
| Observation time | The market time the observation represents |
| Delivery period | The future or historical period being priced |
| Source publication metadata | What the source reports about publication/correction |
| Installation knowledge revision | When this installation retained the observation/correction |

Select ordinary observations under the context's market cutoff and knowledge
revision, then apply the explicit source-selection/staleness/correction policy.
Recorded-close pins obey that same cutoff. A quote correction imported later
never overwrites the original observation. The policy and its
dependencies are retained inputs.

For example, a May 6 observation imported on May 8 is not information this
installation knew on May 7 merely because its observation/source date is May 6.
A corrected May 6 observation received on May 10 is excluded from a May 7
knowledge context while remaining available in a corrected view using later
knowledge.

Imported archives cannot silently backdate this installation's knowledge. If
trusted source archives support a reconstruction of externally available history,
that is an explicitly labeled source-history mode with separate provenance.
It does not claim to reproduce what this installation actually knew.

Never fall back to newer data when a historical input is missing. Distinguish known-empty results, a missing input,
an unavailable historical archive and an unauthorized result. Do not reveal private history through those distinctions to
an unauthorized caller.

## 5. Mapping a date to durable knowledge

Committed application revisions are the authoritative ordering of knowledge.
Users still need a date/time selector: resolving `known_at` into those revisions
is mandatory before the baseline historical environment is accepted.

A pre-commit row timestamp, transaction start time or client-supplied source date
does not prove information was committed/available at that instant. An ordinary
MVCC transaction snapshot is also not a durable archive after the transaction
ends. Do not use either as an undocumented historical-visibility shortcut.

The implemented resolver uses certified engine-recorded database commit time on
the qualified primary, retained through immutable publication/commit receipts.
Migration 0376 constructs runtime contexts from that history; migration 0416 adds
the explicitly admitted PostgreSQL 18-to-19 continuity path. The distinction
between the two possible promises remains material:

- Application-publication time: when an explicit publication protocol made a
  complete retained knowledge prefix available to the application.
- Database commit time: the recorded commit coordinate of the source transaction,
  captured and durably retained through supported database mechanisms.

These are different promises. Selecting one does not justify labeling it as the
other. A publication implementation must prove availability and a stable complete
prefix, not merely insert a timestamp into the original write transaction.

The resolver must handle publication/capture lag, crashes, gaps, equal timestamps,
clock regressions, recovery/source lineage and retention boundaries. It returns
an immutable prefix/manifest only after its cutoff is certified complete. If it
cannot prove the requested cutoff, it reports pending/unavailable/ambiguous as
appropriate rather than including later facts or silently selecting current data.
During an ordinary read the resolved cutoff and source selections belong to that
operation. Pass them to child work and release them when it ends. A later read
can resolve the same cutoff from committed publication history. A durable job or
saved result owns the evidence needed for its replay. D434 applies this lifetime to the working custom-curve close calendar and
the browser's shared As of selector. A tab owns its applied selection for the
signed-in session. Closing the session releases it. Refresh can reattach the
page using an opaque view identifier. The browser keeps Back history in
document memory. A restore verifies the original certified history and close
under the user's current access.

The implemented path certifies stock PostgreSQL commit timestamps under the
publication gate and retains exact commit evidence. It does not use logical
replication as a second history store. Missing or expired uncertified metadata
refuses; it is not reconstructed from row timestamps. Alternative capture,
replication and recovery paths need their own proof and qualification. See
[runtime contexts](ephemeral-context-cutover.md) and
[major-upgrade continuity](postgresql-upgrade.md).

The database's transient old-row/commit-timestamp storage must not be assumed to
be the permanent application history. Backups and restores must retain facts,
revision/publication metadata and source lineage together. Missing knowledge
metadata is a loss of historical coverage, not permission to invent timestamps.

## 6. Consistency across the environment

All business reads and calculations use the resolved context:

- Portfolio/book trees, trade blotters, searches, filters and counts.
- Trade details, instrument/side terms and composed schedules.
- Quotes, curves, fixings, volatility/FX/discount data where supported.
- PV, risk, scenario runs, explain, reports and exports.
- Agent tools, previews and retained workflows that read business data.

The same token flows from API operations to domain methods and every lazy/paged
read. Shared scenarios are overlays on this context's market snapshot; they do not
refresh inputs from current data. Jobs retain the resolved token when queued.

Pure schedule resolution may be shared when its relevant inputs agree, but
context-dependent lifecycle decisions and quantities remain pinned. Calculation
keys include the actual economic state and context dependencies. Cache hits must
not cross temporal coordinates accidentally or bypass current access checks.

Changing the UI context creates a new environment generation. Cancel/discard old
requests and accept responses only for both the active context ID and active
generation/request identity. Returning A to B to A does not let an old request
for A overwrite the new A environment. Clear or
partition caches, selections and pagination cursors; do not display mixed-context
rows or charts. Another browser tab can retain its own context.

`Current` is an explicit mode that resolves a fresh coherent snapshot on refresh.
An individual calculation still freezes its inputs. Show the selected times,
resolved snapshot/revision and any capture lag so a label does not imply data
newer than the actual certified prefix.

Historical business views are read-only by default. The application can calculate
and retain a new historical analysis without altering old business facts. A
backdated amendment is a separately authorized current command with an explicit
effective interval; it records new knowledge now rather than rewriting the past.

Account security, current permissions, credentials and provider secrets remain
current. Historical context never restores a disabled identity or an old grant.
Administrative audit can inspect retained policy history through a separately
authorized operation without using historical grants to authorize ordinary reads.

The proposed default evaluates record access against the current security
classification/control-plane policy, separately from historical business
membership. If a trade moves from book A to private book B, access to historical
book A alone does not authorize reading that trade's old state. Any policy
granting former-book access must be an explicit current grant/rule, not an
accidental consequence of a historical join. Current policy must also govern
searches, counts, aggregates and dependent definitions without leaking hidden data.

## 7. Valuation and replay modes

Keep these requests distinguishable:

| Mode | Meaning |
| --- | --- |
| Historical environment | Business state and market information under the selected two-time context |
| Corrected historical view | A past business date using a later explicitly selected knowledge cutoff |
| Exact saved replay | Reproduce a retained receipt with its captured inputs and implementation |
| Historical revaluation | Value historical inputs under a separately selected newer model/policy |
| Counterfactual scenario | Apply explicitly selected shocks or assumptions to a pinned environment |

Do not substitute current model behavior for a saved historical implementation
and call it exact replay. If the required implementation or source facts are
unavailable, return that limitation explicitly. Model upgrades and reference
corrections must not change the meaning of a retained receipt/context.

## 8. Date/time controls and coverage

The UI can present one simple historical date/time selection that sets the
ordinary coordinates together, with advanced controls for separate business,
knowledge, valuation and market times. Exact names/layout remain a UI decision.

Use an explicit account/display time zone and normalize instants to UTC. Reject
nonexistent local instants; require disambiguation of repeated instants. Date-only
contract terms stay dates. A selected date needs a visible time/boundary rule;
do not silently assume exchange close, a holiday calendar or end of day.

Display zones are separate from contract/market clocks and source-feed clocks.
Recurring TOU rules retain their local clock semantics; only resolved delivery
endpoints are UTC instants. Keep contractual operating dates and hour labels
visible in their own clock. See [time-and-schedules.md](time-and-schedules.md).

Display the start of provable retained coverage. Contexts before that coverage
are unavailable, unless a separate trusted reconstruction mode is selected.
Absence of data must not silently become proof that no trades or prices existed.

## 9. Qualification gates

Before offering the historical environment:

1. Reproduce the amendment table above and preserve every captured old result.
2. Verify later closes, market imports and corrections stay outside an earlier
   context. Replacement must not rewrite a saved result's exact close.
3. Verify future delivery contracts remain visible if they were already known.
4. Change portfolio/book membership, curve dependencies and calendars later;
   historical joins must retain the prior bindings.
5. Race writes, cutoff resolution, publication lag and crash/recovery; a context
   must never include a transaction that misses its stated knowledge contract.
6. Exercise equal timestamps, clock regressions, retained-coverage gaps and
   source recovery/lineage changes with fail-closed results.
7. Verify pagination, concurrent jobs, browser navigation and agent tools share
   one context. Switching contexts must discard late responses.
8. Revoke current access and deny historical/cached/exported results accordingly.
9. Distinguish historical revaluation from exact saved replay and verify upgrades.
10. Verify backup/restore retains temporal facts and their knowledge metadata.
11. Publish shared dependencies concurrently with referencing trades across scopes;
    verify consistent-cut/dependency closure, including lazy reads.
12. Move a trade from accessible book A to private book B and verify historical
    membership does not bypass the current record-access policy.
13. Switch A to B to A with delayed responses; require context and generation
    identity, not context identity alone.
14. Reject unsupported lifecycle roll/hindsight coordinate combinations and test
    every explicitly supported projection mode against its required facts.

This is a core storage/API/UI contract. The bounded commit-time resolver is
implemented; remaining O07 coverage and recovery qualification must be resolved
and tested for each supported path. The current implementation is not evidence
that every recovery or historical consumer is qualified.


## Retained risk execution

The risk UI uses this same header context. Its temporary scenario stack derives
immutable children with explicit parent-relative quote shifts. Popping a child
resumes its parent without restoring mutable data. Each durable risk occurrence
retains the resolved context, selected books, exact observation/definition pins,
scenario contract and engine fingerprint. A worker never follows a later UI
selection or an unresolved "current" date. Current execution authority is checked
separately, including revocation since admission. Recurring date-selection rules
and future valuation regimes require supported typed contracts before execution.

Frozen observation uses are retained alongside exact observation IDs. Workers read
those pins under the captured financial context and current authority; they never
resolve latest corrections again. See [risk scenarios and jobs](risk-engine.md).

## Shared context header and selected fact reads (D354)

The header names the selected recorded price inputs **Market close** and shows
them as the close's business day, without a time of day; a working snapshot,
which no convention times, keeps its instant (D384). **As of details** sits
beneath it, collapsed, and its collapsed line names the close convention in
use. Expanding it reveals **Close convention**, the selected close's instant
and **As known on**. The convention
selects the published closing calendar/cutoff; choosing it does not run a close.
Profile stores an explicitly chosen default for opening the workspace; a header
override applies only to the current view. Saving a default leaves that view unchanged.
A missing or unavailable default does not select another convention. Pages that
use effective records show Business date instead of market-close controls. Knowledge selects the information cutoff; changing it requires Apply.
Working data returns to current knowledge and the latest available close.

The implemented D375 policy selects the close known in force for its session/day
at the knowledge cutoff, and its prices obey that cutoff. The keyboard-accessible
help disclosure explains this rule and remains in document flow. The header
uses the person's display time zone. Its controls retain native edit guards,
explicit context capture, source authority and read-only historical behavior.

While knowledge edits are unapplied, Dashboard widgets discard prior visible
values and say to Apply or return to Working data. A failed Apply retains that
guidance rather than mislabelling the draft as a missing latest-close calendar.
Returning to a selected curve after a context change must read that curve at the
new context before displaying prices.

Context aliases need only selected facts and their corrections. Their managed
read uses the [bounded observation contract](exact-observation-reads.md#selected-fact-history-and-calendar-frames-d354)
instead of enumerating unrelated history. The close calendar uses exact frame
pins under the same point-reader authority. No values or close availability are
calculated in the browser.

## Selected correction-history planning

Migration 0227 gives `security.read_observation_facts` a function-scoped generic
plan. The 32,768-pin recorded-close check exceeded the ordinary five-second
deadline under a custom caller plan in CI; the generic plan passed. This reader
uses indexed exact-identity probes independent of request cardinality. Its body,
shared authorized anchor/correction set, five-key fact identity and authority
checks remain unchanged. The caller's planning mode is restored on return.
The scale check exercises both caller modes, native-RLS row parity and bounded
knowledge-receipt work with the same deadline.

## Selected observation event probes

Migration 0238 keeps each selected observation's knowledge-event lookup ahead of
its certified receipt lookup. A generic plan previously enumerated unrelated
receipts before matching the selected identity, causing calendar reads to exceed
their existing deadline. The migration changes only that join boundary, attests
the helper's original definition and privileges, and retains every knowledge,
effective-date and current-authority predicate. Both caller planning modes read
144 event/receipt tuples for 72 selected pins despite 4,096 unrelated facts;
large-close and correction-history checks retain native-RLS row parity.

## Reference version receipt probes

Migration 0249 resolves each candidate market revision's bundle publication, and
then that publication's certified receipt, by key in
`security.reference_version_visible`. A generic plan previously enumerated the
catalog's receipts in publication order, and its bundle publications for each
candidate revision, to find one revision's publication and receipt. One
visibility check then cost as much as the catalog had receipts whenever a
later-published market revision preceded an earlier one in identifier order,
and custom-curve calendar reads, which make that check for every saved curve
row of every candidate close, exceeded their existing deadline. The migration
changes only those two join boundaries, attests the helper's original
definition and privileges, and retains every knowledge, effective-date and
current-authority predicate. On the check's freshly loaded tables, with sixteen
later-published revisions first in identifier order, a view captured before
their publication reads 18 event/receipt tuples for seventeen market revisions
and one captured after it reads 2; the earlier view read 49,235 before. A
reference version that only a later publication uses stays unknown to the
earlier view.

## Physical delivery settings probes

Migration `0313_futures_delivery_settings_probes.sql` resolves receipt, book, exact
legal-entity revision, mark contract, curve and quote metadata from each eligible
owned account. Correlated inner
probes prevent the planner from combining unrelated catalogue rows before
matching accounts. The original permission deadlines, source checks, certified
publication cutoff, business-effective filter and complete profile-revision
history remain unchanged, as do output ordering and scope limits. The migration
attests the existing function body, owner, privileges and execution settings.

`tools/check_futures_delivery_settings.py` checks bounded tuple work under both
generic and custom plans for six visible accounts. It independently checks every
returned metadata field, both retained profile revisions, exclusion of a later
effective account and later-published backdated accounts, and refusal after
reference access is revoked. Existing selected-physical-authority checks cover
original grant deadlines, ordered revocation and delegated permission subsets.
