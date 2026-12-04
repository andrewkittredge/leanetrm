# Identity and authorization foundation

## Gas cash-out valuation evidence (D454)

Migration 0402 grants `security.read_gas_valuation_balances` to runtime and risk
worker roles. This bounded security-definer operation requires `ReadTrades`,
`ReadMarketData`, the visible exact trade/binding and its market sources, and a
resolved financial context. It discloses only legal-entity-held service accounts
of that binding's cash-out source. Effective time and knowledge visibility apply
to accounts, service versions, statement heads and accepted movements.

Worker reads additionally require the active lease and exact job catalog,
context, valuation instant, book and selected-trade scope. Authority and lease
are rechecked before disclosure. Missing authority raises SQLSTATE `42501`; it
cannot be represented as no statements. Financial readers may see this evidence
without gas-operations permission, as delivery quantity valuation readers do.
Operating screens retain their separate permission boundary.

Net cash settlement uses the existing authorized gas cash-payment operation
inside one transaction, with immutable settlement links, exact occurrence/month
checks, conservation and idempotent command/fact receipts. It records internal
facts only and does not execute an external payment.
Direct settlement reads require runtime financial authority, visible trade
ownership, the settlement's paid instant and its knowledge receipt. Workers have
no direct settlement-table grant; their valuation reads use the bounded scope.
Cash-out P&L checks financial authority before and after reading the native
payment ledger and requires exact agreement with the held payment allocations.
The balance and accounting reads share `security.require_gas_cashout_binding`,
which checks the exact binding, current financial authority and worker lease.

Status: current security persistence, scoped role templates and PostgreSQL RLS are
implemented locally and tested in disposable resources. The private pilot has
invited human accounts, authenticated sessions and session revocation; see
[hosted authentication](hosted-pilot.md). Workspace administration and atomic
durable access audit are implemented. The disposable local preview uses simulated
test identities and is loopback-only; see the
[preview boundary](implementation.md#disposable-local-market-workbench).
External authentication integrations, broader credential lifecycle and production
qualification remain work.

## Access reviews (D505)

Holders of `ManageIdentities` and `ManageAccess` confirm the workspace's current
access through `security.record_access_review`, under the exclusive
administration admission. The request must carry the current members exactly as
the directory lists them, so a confirmation never covers access the reviewer did
not read. Reviews are immutable, idempotent on their request identity and
readable only by access administrators.

## Access log (D504)

Holders of `ManageIdentities` and `ManageAccess` read the workspace's access log
for explicit days in a named zone through `security.access_audit`: sign-in
events of the workspace's members, administrative account changes and the log's
own reads (each period read from its start is recorded with its reader), in one
keyset order, 500 entries a page, for at most 366 days. A sign-in belongs to the
workspace of its hosted account, whatever other memberships its principal holds. Users & access shows it and exports the whole
period as CSV with exact UTC instants. Attempts that name no member, such as an
unknown login, are in no workspace's log.

## Principals and login kinds

Humans, services and agents have separate stable principal IDs. Identity bindings
map exact verified issuer/subject pairs to a principal and a matching login kind:
`HumanInteractive`, `ServiceCredential` or `AgentCredential`. An agent has its own
credential/login binding. IDs, display names and model-generated claims are not
credentials. Principal identity/kind cannot be edited in place.

The authentication adapter must verify signature/credentials, issuer, audience,
expiry and permitted login flow before supplying verified claims. Invited human
login and password-reset flows are implemented in the private pilot. General
service/agent credential issuance and rotation remain work;
credential rotation should preserve principal identity. Never log raw credentials
or capability tokens. There are no seeded users, passwords, grants or universal
administrator accounts in the migrations. The owned disposable preview fixture
separately provisions seven clearly labeled synthetic test identities and scoped
grants; these never establish a production login boundary.

## Common roles and scoped authority

[CommonRoles.cs](../src/OpenEtrm.Security/CommonRoles.cs) and
[0003_security.sql](../db/migrations/0003_security.sql) install these templates, and
[0066_agent_administration.sql](../db/migrations/0066_agent_administration.sql) adds the
agent reader:

| Role | Intended permissions |
| --- | --- |
| Viewer | Read scoped market data |
| Trader | Read, book/amend trades, use agents and delegate within authority |
| Risk Analyst | Read, run valuations/scenarios, use agents and delegate within authority |
| Market Data Editor | Read, import observations, write market/reference drafts, use agents and delegate within authority |
| Market Data Approver | Read, freeze definitions and approve/publish qualified changes |
| Access Administrator | Manage identities/access, model providers and agents, and create scoped delegations |
| Agent reader | Read market data, trades, trade parties and the delegator's own jobs (`ReadJobs`, D241); held only by agent principals |

Later migrations add [agent-only swap settlement](../db/migrations/0109_swap_settlement_agent_role.sql),
[assistant prompt editing](../db/migrations/0162_assistant_page_prompts.sql) and the
[facility operations/limits roles](facility-quantity-ledger.md). Migration 0206 adds
the [Gas delivery operations and Gas service setup roles](gas-delivery-operations.md).
The former reads and records manual gas operations; the latter reads operations
and configures service accounts. Both include market/trade reads, and neither
is assigned automatically. The three agent-only roles (Agent reader, Swap settlement
operator and Gas lifecycle operator) remain separately managed.
Facility operations can read/record shared quantities and allocation plans;
facility operating limits can
read/configure maxima. Each also requires market/trade reads. Neither is assigned
automatically, and the two writing capabilities are separate. Migration 0386 adds
the Trade supervisor role, which alone holds `AmendBehindSettlement`: amending a swap
at an As of before its latest settlement activity (D442). It is not assigned
automatically. Migration 0389 installs the two
[operating-facility capabilities](operating-facilities.md) that migration 0342 created
and granted to no role (D444): Market data editor holds `ManagePhysicalSetup`, and it
and the ten human roles that read trades hold `ReadPhysical`. No agent-only role holds
either, and no person is assigned a role. Migration 0411 installs the three
[REC inventory capabilities](structured-power-trading.md#authority-history-and-recovery)
that migration 0344 created and granted to no role, and the three
[owned gas capabilities](gas-owned-holdings.md) that migration 0265 created (D460).
The ten human roles that read trades hold `ReadRecInventory` and
`ReadGasOwnedHoldings`. Facility operations holds `RecordRecInventory` and Contracts
administration holds `ConfigureRecInventory`. Gas delivery operations and Gas service
setup hold `RecordGasOwnedHoldings`, and Gas service setup holds
`ConfigureGasOwnedHoldings`. No agent-only role changes, and no person is assigned a
role. Migration 0414 adds the two [issue report](issue-reports.md) capabilities (D467):
the six human role templates of migration 0003 hold `SubmitIssueReports`, Access
administrator holds `ManageIssueReporting`, and no agent role holds either.
Migration 0451 adds the opt-in Netting agreement setup and Net settlement
operations roles (D501). Each has market/trade reads and `AmendTrade`, plus its
separate netting capability. D444/D460's human trade-reader prerequisites also
supply `ReadPhysical`, `ReadRecInventory` and `ReadGasOwnedHoldings`; these roles
receive no physical, REC or owned-gas write/setup capability and no automatic
principal assignment. See the [netting contract](cross-trade-swap-netting.md).
Migration 0467 adds `ReadSettlementStatements` and the opt-in Settlement
statements role (D515). The role holds that permission, `ReadTradeParties` and
the same human trade-reader prerequisites, with no write capability and no
automatic principal assignment. Settlement terms are saved under the existing
`ManageAgreements`. See [settlement statements](settlement-statements.md).
Migration 0472 adds `IssueSettlementDocuments`, `ManageDocumentSeries` and
`ManageBillingDetails` (D523). The Settlement statements role gains
`IssueSettlementDocuments`; a new opt-in Settlement document setup role
(`settlement_administrator`) holds the two setup permissions,
`ReadSettlementStatements` and the same human trade-reader prerequisites, with no
issuing capability and no automatic principal assignment. Issuing is refused to
scheduled runs. See [counterparty documents](settlement-documents.md).

Users & access serves role names/permissions from the stored catalog. The native
directory returns a null permission aggregate for a role with no permission rows.
Accounts displays that role with no granted permissions, just as it does an empty
list; its name and the server's assignable flag still determine where it appears.
This presentation does not grant permissions or alter an account's selected roles.
A missing permission list or a list containing non-text values is inconsistent,
not an empty grant: Accounts refuses it with a readable error and leaves no cached
directory or editable account form visible.

The initial role-grant trigger kept the agent reader role to agent principals and
agent principals to it, even for the database owner, while any grant can still be revoked;
migration 0066 fails, revoking nothing, if an agent principal already holds a current
role. Migration 0109 subsequently permits the separately delegated agent-only
swap settlement role; human role assignment still refuses every agent-only role.
An agent principal created through Users & access before 0066 therefore holds no
current role and has no authority; Users & access still lists it but no longer changes
it, and it is not an agent of agent administration. Users & access lists agents and the
agent reader role but creates and changes no agent and grants no one that role
(`agent_managed`); agents are created and retired through agent administration
([ai-assistant.md](ai-assistant.md) §5.4). Hosted provisioning grants its owner the
six human roles by name.

Migration 0011 adds explicit `ReadTrades` to Trader and Risk Analyst. The bounded
futures booking, holdings and actor-owned request-status operations are implemented;
Viewer and Access Administrator have no implicit trading read. Current scope is
workspace-wide, with no per-book exceptions. Historical inputs never restore old
permissions, and denied reads clear displayed holdings while preserving uncertain
request identities. Latest-head booking amendments require current AmendTrade
authority and expected-revision concurrency. Supported swap PV, futures execution
P&L and risk operations have current permission checks; full settlement PV and
financial approval workflows remain work. Storage sealing is not financial approval
or publication. Maker/checker approval rules remain part of those future commands.

Role assignments bind exact tenant/workspace scopes and half-open UTC intervals.
Revoked grants, disabled principals and suspended workspace memberships confer no authority. Access administration
has no implicit market-data access. This first implementation has no wildcard,
role inheritance, group hierarchy or book-level exception rules. Installation
operators must provision explicit verified identities and memberships; application
administration uses separately authorized, current workspace commands.

A market catalog belongs to one explicit workspace. Reference catalogs have one
owner scope and explicitly configured read-only shares; recipient editors cannot
write shared drafts. Sharing currently covers the catalog's retained revisions;
it is not an activation, publication or data-rights grant. Unmapped catalogs deny
access. Reference/market relationships use exact-version foreign keys and every
reference/market table has RLS enabled and forced.

## Database request boundary

The migration creates three isolated PostgreSQL roles:

- `openetrm_runtime`: no login, table ownership, superuser or RLS-bypass authority.
  A provisioned application login inherits its narrow privileges.
- `openetrm_authenticator`: no login, with only the capability-issuance operation.
  Its separately provisioned trusted login is used after authentication.
- `openetrm_security_owner`: no login; owns private security state/routines and
  has narrowly granted market/reference access with RLS bypass for those routines.
  It is never granted to runtime or authenticator roles.

A rule said to hold even for a table's owner is a trigger or constraint on every
insert, update and delete, whoever runs it. Truncating a table, or disabling or
dropping its triggers and constraints, takes its owner: database-owner control is
an administrative trust boundary, not an application permission
([db/README.md](../db/README.md)).

The trusted authenticator issues an opaque, short-lived request capability from
verified issuer/subject/login-kind claims and an explicit workspace/delegation.
The runtime binds it to its exact database login, backend PID and transaction ID.
The private mapping, rather than caller-set session variables, establishes identity.
Runtime cannot issue capabilities, read their table, assume privileged roles or
change security tables. Capabilities must remain internal to the trusted server.

A committed binding cannot be reused in another transaction. A rolled-back binding
can be retried while unexpired and must revalidate current authority. Tokens have
at most five minutes' lifetime. There is no automatic cleanup job yet; that belongs
to service integration. Pool reuse without a fresh binding confers no access.

Only read-committed runtime transactions are supported. Admission locks the current
security epoch in share mode; every control-plane mutation updates that epoch and
must serialize with active requests. Revocation either precedes admission or waits
for the admitted transaction to finish. This coarse fence favors a simple verified
boundary; it is not a scalability result. Use bounded request transactions when
integrating the service.

Capability expiry is checked using actual trusted time after admission lock waits.
Each permission evaluation captures actual current UTC time for grant/delegation
and context expiry. Historical market selectors cannot restore old authority.
Runtime has no direct state-column update permission. The permission-checked
market sealing routine still validates exact references and bundle completeness.

## Requests the API cannot read

The API reads a request body of at most 32 KiB. Binding reads the query values and the
`application/json` body, in UTF-8, that a route declares before its handler runs, and
refuses one it cannot read there, so nothing is written. No handler answers a bare 400
or 413, so every `/api` route names these refusals, in the local preview and in hosted
mode:

- `request_format` (400): a query value that does not parse, or a body that is
  malformed, including one holding an escaped lone surrogate, repeats a member, holds
  a value its member's type cannot hold, such as a whole number beyond a 32-bit
  member's range (except a custom-curve observation term's `position` or
  `lessPosition`, which `422 recipe_definition` refuses as a term entry), or holds an unknown member where its request type refuses one, as
  every Administration › AI, grant and account request does.
- `request_too_large` (413): a body over the route's limit, 32 KiB, or 8 MiB for
  `/api/interval-series/revise`.

Behind the hosted gateway, `deploy/nginx.conf.template` keeps the same body limits and
answers a larger `/api` body with 413 and the same `request_too_large` code and
message. A gateway rendered from an earlier template refuses every body over 32 KiB
with nginx's own 413, which pages cannot read, so they keep such a request unconfirmed.

Each answer is a fixed code and message that echo nothing the request held, and
neither refusal is logged, so no part of a refused provider key reaches an answer or
the application log. A refusal that names its own code, such as `request_token`,
keeps it. Administration › AI releases a first attempt refused either way, since nothing was
written. For a form with entries it states the ranges they keep; for one without, a
refusal can only mean the page and the server disagree, and it asks for a refresh.
Users & access, parties, jobs, custom curves, trading and the contract-date and
reference metadata editors release such a first attempt too. They say when a request
was too large, and show their general message, which asks for a refresh, when the
server could not read it.

## Agents

An agent action requires all of: the agent's own current scoped grants, an explicit
unrevoked delegation with matching scope/time/permissions, and the enabled
non-agent delegator's current grants for both the action and `CreateDelegations`.
Missing delegation never falls back to a human/service identity. Chained delegation
and autonomous agent modes are unsupported in this first slice.

The managed authorization decision retains actual actor, effective delegator,
delegation ID, security revision, scope, permission and check time. It is evidence,
not a reusable bearer capability. Durable audit must retain both identities and
commit the operation/outcome alongside its economic context when commands exist.

### Scheduled and child agent authority

The required [scheduled job and agent contract](architecture.md#111-schedules-temporary-jobs-and-agent-execution)
extends the target architecture; it does not make chained delegation or unattended
agent execution supported by the current security slice. Schedule management,
job submission, agent launch, redelegation and business actions are distinct
capabilities with exact resource scopes. The authorized operations must validate
the executing principal and delegation rather than accepting identity claims from
task text. Scheduling for another identity requires explicit authority over that
identity and delegation; an owner field is not an impersonation capability.

All launched agents and child jobs remain within their originating authority,
delegation expiry, provider/tool restrictions and aggregate resource limits.
Admission, tool use and publication recheck current authority and serialize effects
with revocation. Authority revocation or grant/delegation expiry blocks new work
and publication; bounded cancellation tracks physical work still running. Job or
schedule expiry follows its explicitly selected admission/cancellation policy and
does not extend authority. Durable automation needs an
explicit grant that supports the intended lifetime; a short-lived session or
delegation cannot be silently renewed by a timer. Own-job control and management
of another principal's jobs are separately authorized. Job/result discovery also
requires current access and must not reveal another scope's runs or payloads.
Server-derived creation/delegation lineage covers agent-created schedules and
their future occurrences. Independent durable automation requires a separately
authorized operation and grant; caller-supplied parent/root fields cannot detach
work from inherited cancellation or aggregate limits.

### Container execution authority

The required [Swarm execution contract](architecture.md#112-docker-swarm-and-image-based-execution)
places Docker management access in a trusted execution controller. Image/profile
approval, build/push, workload launch, agent delegation and business operations
need distinct capabilities. An approved digest is necessary but does not grant
permission to run it in any scope. Reject caller-supplied raw Docker specs, host
mounts, privileged settings, arbitrary secrets and management-network attachments.
Workloads have no Docker socket, manager credentials or database login; their
short-lived business credentials are bound to a specific admitted run and current
execution fence. Authenticate bootstrap through a trusted runtime binding, never
caller-supplied task IDs/labels. Each physical replacement, including a Swarm
restart within the same attempt, acquires a new exclusive task fence and
invalidates its predecessor's authority atomically.
Revocation and accepted cancellation block new tool/effect/result admissions even
while container termination is pending or the manager is unreachable. A durable
exclusive controller lease/epoch governs management commands; late commands from
a former owner cannot authorize a task or supersede newer desired state. Reconcile
their exact owned resources. No production isolation or Swarm capability is
implied by this design.

### Infrastructure administration authority

The required [node maintenance contract](architecture.md#113-infrastructure-administration-and-node-maintenance)
provides a shared Jobs & Infrastructure view to authenticated members. Approved
shared status is distinct from protected node details and job inputs/logs/results.
Members can control their own jobs; explicit installation-wide job-management
authority lets administrators control all jobs. Derive ownership from trusted
creation/delegation evidence and reauthorize each query/action on the actual
resource. Cross-owner management does not imply permission to read business data
or private execution content; even the owner needs current content read authority.
Own-job controls cannot restart a shared worker or another run. Retry/restart
requires the run's current business authority, approvals and bounds. Backend enforcement cannot depend on
hidden buttons or caller-supplied owner/scope/parent IDs.

Detailed infrastructure inspection, availability/placement changes, shared
service restart and host maintenance have separate capabilities. Owning a job or
managing all jobs does not grant node/host control. A workspace administrator or
agent-launch grant is
not cluster administration. Shared-node actions require an explicit cluster-wide
mandate or authority covering every affected tenant/workload; infrastructure
rights do not grant business-data access. Govern placement labels as security
policy, since relabeling can move a workload across trust boundaries.

Typed node/host operations bind exact registered cluster, node, machine/provider
and service identities, current versions and applicable approval evidence.
Host credentials stay in a protected adapter; clients/agents cannot submit raw
shell commands, arbitrary endpoints or privileged container specifications.
Reauthorize each maintenance phase and serialize disruptive cluster operations
with fenced ownership. An accepted external command may continue after revocation
or cancellation: block further phases, reconcile it and retain uncertain status
until observed. Outage recovery requires an independent authenticated operator
path; the application cannot guarantee its own availability during maintenance.

## Remaining integration gates

1. Qualify additional authentication integrations beyond the invited-human pilot.
   Preserve separate trusted authenticator/runtime connections and protected
   capability exchange; never expose arbitrary SQL or accept
   principal IDs, scopes, times or login-kind claims directly from clients/agents.
2. Extend the existing resource ownership, current-grant and atomic audit checks
   to each newly supported business operation.
3. Extend operator-provisioned invitations and bounded agent grants with broader
   identity linking, credential lifecycle and any additional approval policy. The
   preview admin commands manage the registered assignable human role templates; `ManageAccess` does not permit
   arbitrary SQL, role editing, credential issuance or cross-workspace elevation.
4. Qualify credential lifecycle, capability cleanup and operational role
   provisioning beyond the bounded implemented request and worker paths.

The managed evaluator still cannot authenticate caller-supplied state/time/scope;
those are trusted server inputs. The SQL fence protects database transactions,
not arbitrary external work. RLS is complementary to application business rules.

## Schedule authoring boundary

This section governs economic/date schedules, not automation jobs. These market
definition permissions do not authorize execution scheduling or agent launch.

The independent schedule editor uses existing WriteMarketDefinitions for draft
saves and SealMarketDefinitions for publication. Readers can inspect published
versions and workspace drafts but cannot mutate them. Candidate contract previews
remain private session artifacts. Published rows and stable reference identities
have storage guards; runtime lacks publication-state update privilege. The publish
operation rechecks current authority after admission and row-lock waits. Its
committed publication prefix is scoped to the market catalog and does not disclose
another scope's publication count. Historical schedule views still require current
read authority. This is a bounded schedule workflow, not whole-application temporal
or authentication-provider qualification.

## Historical contexts use current access

Schedule knowledge certificates and temporal facts use forced RLS under current
catalog/workspace permissions. Contexts are constructed per operation from
certified history; migration 0376 removed the generic context stores. Bindings are
transaction-local and must be released before commit. Durable consumers retain
their own input coordinates and pins. A context identifier alone is neither a
saved-object lookup nor a credential or delegation. Resolution rechecks read
permission after locks and certification work.
Published schedule mutation still requires the existing scoped sealing permission;
reading history does not grant editing or publication. Raw runtime SQL cannot
modify certificate journals or call the private commit-time helper.

Owned database tests exercise revocation after inputs are selected: HTTP replay
returns 403 and direct historical RLS returns no rows. Restoring current permission
allows the exact retained result again. Capability expiry during a blocked capture
also rejects it. These tests do not replace future external credential verification
or production credential/deployment qualification.

## Workspace administration and historical database views

Migrations 0009/0010 extend the current boundary. A market context binds once per
request and restricts both market and reference reads at the database. Historical
writes are denied by restrictive policies and the permission-checked definer
paths. The same exact cutoff covers separate certified schedule and market
prefixes. Receipt timestamps cannot make an uncommitted price historically visible.

Workspace membership suspension does not edit global principal status. Directory,
role changes and audit are scoped to the admitted tenant/workspace. Private tables
have forced RLS and no runtime table grants; only narrow definer operations are
callable. Administrative mutation requires both ManageIdentities and ManageAccess,
exclusive epoch admission before any shared admission, current-clock checks and an
expected target version. Agent delegation requirements still apply. Business read
rights are independent of administration. Member creation requires explicit kind
and roles; removal of all roles on another member is permitted and denies business
access. Roles have no inheritance or wildcard behavior.

The same administrative operation ID/payload/actor/scope returns its original
outcome. Another payload or actor conflicts. Account changes and append-only audit
commit together. Last-admin removal and self-removal of administrative rights are
rejected. Retrying an uncertain browser request uses its original identity; an
unknown response never becomes proof of rollback. UI caches clear on denied reload.

Local-preview authentication remains simulated and restricted to loopback. Preview registration
binds only the invalid synthetic issuer; it must not be exposed as real signup.
No migration installs users, credentials, grants, memberships or a default admin.
Upgrading an existing grant installation requires verified membership mappings;
the fresh-install migration rejects unqualified existing grants.

Named blotter layouts are current presentation state. Forced RLS restricts their
rows to the bound human principal, tenant and workspace; every API operation
requires current ReadTrades authority. No actor or workspace identifier is
accepted in the layout operation. The API validates the supported schema,
limits named views, serializes each account's writes and checks expected versions.
Saved settings cannot select financial contexts or confer business access. UI
layout metadata clears on identity changes even before a market date is selected.

Raw futures/swap business operations require current reference-catalog read
authority before evaluating new economic or calendar terms. Remembered exact IDs
do not preserve revoked access. Actor-owned accepted-command replay/status remain
current trade-control operations. Discount-default reads additionally retain the
selected historical reference/market-definition visibility.


## Curve mark editor boundary

Setup, validation, history and status use current `ReadMarketData`. Review and
publication also require `ImportObservations` and working mode. Each operation
checks its exact definition and reference versions against current authority.
The editor has its own market-only routes. Trade and risk-worker access remain
separately scoped.

Working reads register certified coordinates. Historical reads bind the
retained market context, which suppresses write predecessor evidence and
publication. The API captures the original authority deadlines before waits
and rechecks the source and permissions for commit. Native batch admission
also rechecks after the shared publication lock. A deferred guard checks the
original deadline for an inserted receipt at commit.

A receipt is scoped to its original actor, workspace, catalog and operation.
The owner check precedes disclosure of private source coordinates. Status
reconstructs the original business date, knowledge instant and database
lineage with current source authority and can succeed after the original
application session ends. Denial is distinct from an authorized absence.
The editor exposes narrow operations to the runtime. Direct access to the
mark writer and private receipt storage remains restricted. See the
[curve marks editor contract](curve-marks-editor.md#api-and-temporal-contract).

## Implemented automation boundary

The [bounded jobs/controller implementation](automation.md) uses forced RLS on
all automation tables and narrow identity-derived operations. `RunJobs` admits
owner jobs; `ManageJobs` controls workspace jobs. A separate explicit installation
registration permits cross-scope job management. Container launch additionally
requires `LaunchWorkloads`, a current approved profile and any required delegation.
The worker is bound to a restricted actual database login and service principal,
with no direct business-data access, runtime/authenticator membership or RLS bypass.

Infrastructure control requires current `ManageInfrastructure` authority and an
unexpired installation operator registration. Ordinary administrators receive
neither implicitly. Agents can schedule only through their own current grants and
exact delegations; agent infrastructure control is rejected. UI visibility grants
no access to other owners' rows, payloads or host configuration.

Epoch admission, post-lock time/authority checks and monotonic claims fence stale
publication. External dispatch admission commits before Docker commands and is
serialized against revocation. An admitted command can finish later; cleanup and
unknown-state accounting remain separate from new execution authority. Shared
cluster admission serializes workload launch and maintenance; prepared unremoved
work prevents maintenance, including uncertain outcomes. The controller has
privileged mTLS manager access; image processes receive no credentials. This is
not full agent credential exchange or qualified hostile-code isolation.

## Durable risk execution boundary

[Risk jobs](risk-engine.md) retain their initiating actor, tenant/workspace,
delegation, financial context, input pins and engine identity. Submission requires
current scenario, trade and market-read authority. The owner discovers, reads and
cancels jobs through the same API boundary; a retained context never grants access.
Result reads and downloads reauthorize the original scope. Reusing a request
identity with changed inputs conflicts; an uncertain admission retains that identity
for reconciliation.

Migration 0073 adds a registry binding each worker's actual database login and
service principal to one catalog. The `openetrm_risk_worker` role has narrow read grants and forced
RLS under the retained job context; it has no runtime/authenticator membership,
table ownership or RLS bypass. Worker and initiating-actor authority are both
checked. Expiring leases, claim tokens and the security epoch fence publication.
Input reads finish before managed calculation, and the final transaction rechecks
authority, lease and cancellation before publishing one complete result.

Cancellation requested remains distinct from confirmed termination. A worker that
loses its lease cannot publish; physical work may still need to stop. Whole jobs
can be claimed by separate workers. The Swarm template is an operator deployment
input, not evidence of production capacity or a qualified cluster installation.

## Page-assistant provider administration

Migration 0043 adds `ManageModelProviders`, held by Access Administrator, for the
page assistant's Administration › AI ([ai-assistant.md](ai-assistant.md) §5). Provider,
credential and audit tables force RLS with no runtime table grants; definer
operations recheck the permission and refuse delegated agent contexts, so an agent
never administers providers or keys. A provider key is write-only. The API
validates it, digests it with HMAC-SHA-256 under a private retry key, bound to the
tenant, workspace, request identity and vendor, and seals it with AES-GCM under a
private key-encryption key, bound to the provider identity, vendor and credential
version. Only nonce, ciphertext, tag and last four characters are stored. The audit
keeps a redaction marker and the digest, so an identical retry returns its original
outcome and any other reuse of the request identity in that workspace conflicts.
The preview runner creates both 32-byte key files, readable only by their owner,
once per database; under `--hosted-pilot` the installation's `host.json` names them
and `tools/provision_hosted.py` writes them once, for the account the API runs as
(D192). A key file that is unset, missing, a symbolic link, of another length or open
to anyone else, and a credential that fails authentication, are
`credential_unavailable`.

Migration 0045 preserves the granted operation's signature, owner and privileges.
Credential replacement rechecks current authority after its principal and provider
row waits, before returning a replay, and after storage writes. Expiry during a
wait raises an authorization error and rolls back the operation, including its
audit row; the SQL boundary enforces this independently of the API's final check.

Migration 0051 adds models and price revisions under the same permission and table
rules, with five more definer operations that recheck it and refuse delegated agent
contexts. Like credential replacement, each model command rechecks current
authority after its principal and model row waits, before returning a replay, and
after its writes. Add price also requires the actor's current `ReadMarketData`
access to the currency's sealed reference revision (D131), checked before and again
after its writes, otherwise `currency_unavailable`, so a model administrator prices
models through an operator-assigned role that holds it (D152). Withdraw price names
no currency and needs no such access. Currency choices and labels are the reader's
own scoped reference read, and each choice names its catalog and revision.
Migration 0053 moves Add price's cache-read rule into a helper that the directory also
states. It first verifies the definitions it replaces and the authority helpers they
rely on, as 0051 does, keeps their owners and grants, and leaves the new helper
unexecutable by the runtime.

Migration 0058 adds provider qualification under the same permission and table
rules, with four more definer operations: Record terms, Attest, Enable and Disable.
Each refuses delegated agent contexts, so an agent never records terms, attests or
enables a provider, and each rechecks current authority after its principal and
provider row waits, before returning a replay, and after its writes. Only Enable
enables a provider, and only one whose adapter applies a confirmed usage mapping and
whose current key and terms versions an administrator has attested
(`model_provider_unqualified`). Replace key and new terms disable the provider in the
same transaction, so a changed key or changed terms never stay in use on an earlier
attestation. Mappings, terms versions and attestations are immutable, and the runtime
reads none of them directly. The migration verifies the definitions it replaces and
the authority and replay helpers it relies on, keeps their owners and grants, and
leaves its own helpers unexecutable by the runtime.

Migration 0059 gives model display names the character rule of terms text, so a
display name can no longer begin or end with a Unicode space or carry a bidirectional
embedding, override or isolate, which could reorder how it reads, or a line separator.
One helper lists those code points for both rules, and the runtime cannot execute it.
The migration verifies the two definitions it replaces and keeps their owners and
grants. It stops on any stored display name that breaks the rule and names the affected
models, rather than renaming them outside the audit.

Migration 0060 adds model capability versions with three more definer operations,
Edit, Enable and Disable, under the same rules: each refuses delegated agent contexts
and rechecks current authority after its principal and model row waits, before
returning a replay, and after its writes. Only Enable enables a model, and only one
whose current capability version was validated under the mapping its vendor's adapter
applies, on an enabled, qualified provider (`model_unqualified`,
`model_provider_unqualified`, `model_provider_disabled`). Versions and the mapping
efforts they draw on are immutable, the runtime reads neither directly, and the
migration's helpers are unexecutable by the runtime.

Migration 0061 has the Providers directory also state each applied mapping's
reasoning efforts. The directory keeps its definer, owner and grants, still rechecks
`ManageModelProviders` and refuses delegated agents, and the migration verifies the
definitions it relies on and replaces. Administration › AI offers only the efforts the
directory states, and the server validates every capability it is sent.

The Messages adapter (step 4) sends the key only in its `x-api-key` header, after
checking its format, so a malformed key never reaches a header error. It reads an
error body only to classify a 400 and never stores, logs or returns it. Streamed
reasoning text is discarded, and signed reasoning stays in the reply it returns for
replay within a turn. It reads at most the runtime set's response bytes and waits at
most its idle timeout for headers and each read. It takes an HTTP handler rather than
a client, which would buffer a whole response before the bound applied.

Provider Test (migration 0062, step 4) is the first route that calls a provider:
- **Handler:** requests go through one handler that ignores proxy settings in the
  environment, follows no redirect, keeps default certificate validation and adds no
  tracing header.
- **Check endpoint:** the local preview accepts one override, set only by the launcher's
  checks: an http or https origin whose host is a loopback IP literal, written exactly as
  it parses. Any other value stops the API from starting. Each request keeps its adapter's
  path there.
- **Opening a test:** happens in the administrator's request context and transaction.
  `open_test` refuses delegated agents and rechecks `ManageModelProviders` after its
  principal and row waits and after its writes. It pins the price in force and returns
  the attested key still sealed. The API decrypts the key and checks the request in that
  transaction, so a refusal records nothing, and nothing is sent until the record commits.
- **Closing a test:** the handler closes the record with a 32-byte token held only in
  memory, whose SHA-256 digest the record keeps.
  - `close_test` needs no request context, so a deadline, an abort or a permission lost
    meanwhile still records the usage.
  - The close runs whatever ended the stream. A close that fails transiently is retried
    until it lands. Any other failure is logged, and the test stays in progress until the
    next worker start closes it as interrupted.
  - A missing or wrong token is `agent_runtime_unavailable`.
  - The answer is read through the replay path under the administrator's current
    authority.
- **Worker:** one agent worker per database holds session-level advisory lock 730849160 on
  an unpooled connection, so a start that fails releases the lock it took.
  - The API consults the worker only after the permission check, and runs no command on
    its connection, which only holds the lock and, from step 5, listens. A worker that
    cannot start is logged; it refuses new tests, but a retry still returns a finished
    test's outcome.
  - A test is opened only under the current generation while that generation's worker
    still holds the lock, so another process's API refuses tests.
  - A worker start closes, once, every test an earlier generation left open. Migration
    0065 has it wait for in-flight opens before it stamps its start, so a test it closes
    never closes before it started.
- **Hosted:** the installation's one serving API process holds the worker; a deploy's
  disposable candidate refuses agent work while it does (D192).

Under `--hosted-pilot` (migration 0087, D192) an application session belongs to the
sign-in session it was opened under: it names itself to the database by that session's
token digest, ends no later than the session, and is refused once a later sign-in
replaces it: `session_ended` on the assistant's routes and `access_denied` on pages. A hosted ask must bind the sign-in session its request
context was issued for, ending no later than it, or it is `turn_input`. Revoking a
sign-in session, by signing out, a password reset or disabling the account or its
membership, cancels its turns `session_ended` in the revoking transaction, and signing
out also ends its streams at once. Agent reads bind the agent's own context, which has
no sign-in session; the revocation reaches them through their turn. Model requests go
only to a provider's fixed endpoint, a turn's once it is enabled and Test's fixed
synthetic prompt once it is attested, or to the loopback check endpoint that only owned
checks set and a deployment refuses in a serving API. The installation's firewall allows
the API container outbound HTTPS and DNS alone, and every deployment verifies that fence
([hosted-pilot.md](hosted-pilot.md)).

Migration 0064 has the Providers directory also state each provider's latest test, as
`test_state` gives it, which carries no token digest, generation or sealed key, and
whether that test ran under the key and terms attested now. The directory keeps its
definer, owner and grants, still rechecks `ManageModelProviders` and refuses delegated
agents, and shows only tests of the caller's workspace. The providers route adds each
vendor's endpoint, the adapter's constant or, in the local preview under the check
override, where requests actually go, marked as a check endpoint. A test request the
page retains is kept per identity like the other commands, and a refusal that can come
after the test was recorded keeps it rather than inviting a second, billed test.

Agent administration (migration 0066, step 5) needs `ManageAgents`, held by the access
administrator role, and never runs under a delegated context:

- **Create** makes an enabled agent principal, an `agent_credential` binding at the
  manifest issuer with the principal id as subject, a workspace membership counted in
  the 256-member limit, which Users & access counts too, and the agent reader grant,
  recorded in both the Users & access and the agent audit. No login or password exists:
  the principal is issued request contexts by its agent credential alone, never as a
  person or a service. An agent's name is unique in its workspace, ignoring the case of
  ASCII letters only.
- **Repeats:** each command's request names its action, and a repeat answers only the
  identical request from the same administrator; a request identity used for any other
  administrative change, in Administration › AI or Users & access, is refused. The
  administrator's principal row serializes their commands, so an identical repeat sent
  while its original still runs waits for it and answers as it does.
- **Admission:** create and Retire write control tables. Each first runs every check
  under the shared admission, where refusals and repeats answer; only a command that
  will write repeats them under exclusive admission, which takes the epoch row before
  binding, so a refusal never blocks other requests.
- **Versions** are immutable: an exact model version that is current, enabled,
  qualified and priced on an enabled, qualified provider, one of its efforts, an output
  limit within its own, tools from the fixed set, limits and a grant duration. The API
  passes the runtime set's bounds on instructions and grant duration, which the database
  applies after a repeat's replay. Each allowed role must hold `UseAgents` and every
  permission the version's tools need, a rule the database applies to each allowed role
  row as it is written; its refusal names the role and the permission as fields, which
  the Agents tab states. Choosing a provider or editing instructions grants no
  application read.
- **Publish** publishes the newest version after the same model and provider checks;
  the published version only moves forward.
- **Retire** is permanent: it disables the principal and its membership, which keeps
  its member slot, and revokes its open grants, recording each against the
  administrator in the grant audit; history stays. Disabling the principal requests the
  cancel of the agent's turns.

Grants (migration 0068, step 5) delegate an agent version's reads to its agent
([ai-assistant.md](ai-assistant.md) §7.1). Each grant command runs in a person's own
request context, unexpired and undelegated, as an enabled member; agents and services
are refused:

- **Grant** needs current `UseAgents`, and `CreateDelegations`, which every delegated
  read requires of its delegator. The request names only the agent version; the database
  takes the delegator from the bound context and the agent principal, the permissions of
  the version's tools and the expiry, now plus the version's grant duration, from the
  stored version. That version must be the agent's published version, by an allowed role
  held now, or its newest version while still a draft, by a holder of `ManageAgents`
  (`agent_not_allowed`); the agent must be active (`agent_retired`); the user must hold
  every permission the version needs (`grant_permission_missing`, naming one); and the
  duration must be within the runtime set's bound, which the API passes
  (`grant_duration_exceeded`). Nothing is granted partially. A grant revokes the user's
  earlier one to that agent, expired or not: a unique index on unrevoked delegations
  keeps one current grant per user and agent, even for the owner.
- **Coverage:** a grant covers a version while it is unrevoked and unexpired, from the
  user to the version's agent, given for a version with the same model identity, and
  lists every permission the version needs. A newer capability version of that model
  asks nothing again, and a covering grant keeps its own expiry.
- **Revoke** names a grant, needs no `UseAgents` and succeeds only for its delegator;
  another user's grant is answered exactly like an unknown one (`grant_unknown`).
  Revoking a grant already revoked, replaced or ended by Retire answers when it ended
  and writes nothing.
- **Grant audit:** each grant, and each end of one (replaced, revoked or with Retire),
  appends an immutable record in the same transaction, naming the version, model
  identity and permissions the grant was given for. A grant is a delegation with such a
  record; the user's grants list only those.
- **A workspace's grants** (migration 0079) are read, never changed, by those who
  administer its access: `ManageIdentities` and `ManageAccess` held in an undelegated,
  unexpired request context of the workspace, rechecked after the read. They see every
  grant in force there, whatever its person's state, and the latest 100 grant audit
  records, each naming its person, agent and version, model and permissions and nothing
  a turn holds. Revoke stays the delegator's. Hosted mode maps no route to it.
- **Repeats and admission:** request identities are scoped by the audit a command
  writes. A repeat answers only the identical request from the same user, whose
  principal row serializes their commands, and grant, Revoke and Retire each refuse an
  identity another of them recorded in the grant audit. Grant and Revoke write control
  tables only under exclusive admission. Refusals and no-ops answer from the shared
  pass, which takes no exclusive admission and locks only the user's principal row, the
  agent or the grant. Each write advances the epoch, so it fences a delivery-price
  attempt in progress.

Turns (migrations 0069, 0071, 0072 and 0078, step 5) are recorded in the database; in
the local preview the API asks, stops, reads and streams them and an in-process worker
runs them ([ai-assistant.md](ai-assistant.md) §7.2, §7.4, §8):

- **Ask** runs in a person's own request context, unexpired and undelegated, as an
  enabled member, with `UseAgents` and `CreateDelegations`. It names an agent version
  the person may use (`agent_not_allowed`) of an active agent (`agent_retired`), needs
  every permission the version needs (`grant_permission_missing`) and a covering grant
  (`grant_required`), and is refused while the version's model or provider would stop a
  call (`model_changed`, `model_disabled`, `model_unqualified`, `model_unpriced`,
  `model_provider_disabled` or `model_provider_unqualified`). A conversation is its
  owner's, in its scope, with one agent (`conversation_not_found`,
  `conversation_agent_mismatch`), checked before admission. A repeat answers only the
  same person's identical ask, whose principal row serializes their asks.
- **Admission** runs under the workspace's advisory lock, and the authority is checked
  after it and every other wait, before one active turn per person and the runtime set's
  number per workspace are counted.
- **Turn input evidence** is retained by the turn's authorized pin operation,
  rechecking authority after waits. Financial context is acquired only for an
  explicit tool request under the person's current market-data authority; the
  turn owns its selected inputs. There is no generic retained-context store or
  context-reserve quota after migration 0376.
- **Worker writes** take no request context. Each presents the turn's token, whose
  SHA-256 digest the turn stores, under the worker generation that admitted it while
  that generation's worker still holds the agent-worker lock
  (`agent_runtime_unavailable` otherwise). Closing a call needs only the token, so
  accounting finishes in any state; a test's close refuses a turn's call.
- **Before the call** the database checks the owner's current authority without their
  request context (`UseAgents`, `CreateDelegations` and every permission the version
  needs held now, which needs their principal and membership enabled; an allowed role
  for a published version or `ManageAgents` for a draft; the grant unrevoked and
  unexpired; the agent's principal and membership enabled) and ends the turn
  `access_changed` when any part is lost, or when a source of the turn no longer passes
  in the agent's authority; then what stops a call on the model. A role loss cancels
  nothing and is caught there.
- **Sources:** a turn's source set is the access function, permission and catalog each
  of its reads ran under, even a read that then failed, and those of the turns it
  included. Worker writes have no request context, so they evaluate the set as a
  context issued to the turn's agent under its grant would answer it: the agent's
  principal and membership enabled with the permission, the grant current and listing
  it, its delegator holding it and `CreateDelegations`, and the catalog in the
  workspace's scope. A check proves this equal to the access functions in an issued
  agent context across the grant's revocation and term, a permission it lists, the
  delegator's permissions, membership and principal, the agent's role, a permission of
  it and its membership, and the catalogs' scopes; for a disabled agent, which no context
  is issued to, it answers nothing accessible. The reads themselves run in an agent
  context.
- **Tool reads:** the API issues one request context per read to the turn's agent
  principal (`agent_credential`) under the turn's grant, and binds it in a READ
  COMMITTED transaction on pools of the scope's own for agent reads, on the same logins
  as the pages' and never one of theirs (Application Name `openetrm-agent-reads`, six
  connections each, above the four turns a workspace runs). Every permission the tool
  needs is checked once the context is bound and again after the read. The later check
  is defense in depth: the bind holds the epoch row `FOR SHARE` until the read's
  transaction ends, so no revocation commits during a read, and a grant or role grant
  whose term ends during it, the one change that check can see, also fails the step's
  publication recheck. A read binds the turn's pinned context exactly as its record
  names it, at its recorded cutoff, and never captures one; current-only definitions
  bind none. Once its context is bound, a read joins the source set with every access
  it may check, even when it is then denied or fails, so a denied read is a refused
  step whose publication recheck ends the turn `access_changed` once that access is
  lost. Each read is bounded by its agent version's time per read, at most 30 seconds,
  and the turn's deadline (D245), which also bounds how long it holds the epoch row; the
  database holds the read to the same bound, so one whose API stops responding releases
  the row within twice its time per read. Overlapping reads, in any workspace, can still
  keep the row held long enough to fail an access-control change on its 5-second
  timeout. A read that returns once its turn is to stop, whatever stopped it, records
  no step. A request for a tool the version has
  not switched on, which the adapter already fails, reads nothing. Results stay in the
  worker's memory and reach only the model; a refusal carries only its code and fixed
  text, never the read's message, and logs name error types only.
- **Page reports:** an ask's page report is exactly one page of the closed set with a
  selection its read can take and, on a page the Blotter reports only, its exact layout
  of three flags, which names no identifier (D271); any other is refused `page_report_invalid` before
  admission, writing nothing. A repeat of an ask admitted under `turns_v1` with such a
  report is refused too, the one repeat this change does not answer as its original
  did. Read current page dispatches only the report stored at ask, so navigation during
  a turn changes nothing it reads.
- **Navigation targets:** the model never composes a target. A read's result names the
  targets it issues by handles the worker holds for the turn, each naming its target
  only once that read's step is published; Navigate opens only a page the assistant
  reads or a handle issued in this turn, so text a read returns cannot make a target,
  and an unissued handle is refused `tool_arguments_invalid`. A target's page is checked
  in a request context issued to the agent by the access functions and permissions its
  reads run under: a page that passes joins the source set with those accesses, and one
  that fails is refused `tool_arguments_invalid` and adds nothing to it. The database
  takes a target only from a Navigate step that names its check, on a page the
  assistant reads, keeping the turn's pinned context, and publishes it with its step.
- **Panel:** the browser reads only the stream's fixed event names with closed payloads; a
  payload it cannot read, or a gap in the stream's sequence, closes the stream and reads the
  turn again. Answers are built from text nodes: no link,
  image, table or markup is drawn, and URLs stay text, so injected text cannot carry data
  out; identifiers show as "internal record". The page moves only to a target the server
  published, and only one that arrives live for a question its tab asked, keeps the
  page's knowledge and frame and leaves nothing unsaved; any other waits for the person's
  Go. Back resolves the original business date and knowledge cutoff and checks its
  `restoreKey` continuity hash. Assistant Go restores an inspected selection or
  reads the person's owned turn. Authenticated read references separately support
  operation replay. All paths recheck current access; neither a context UUID nor
  the continuity hash grants authority. The panel's width, the last agent chosen, whether it
  is open and the conversation a tab shows are browser-local presentation: a stored
  conversation is read again through its owner's read, and a kept ask is the exact
  request whose repeat the server answers as it first did, so browser storage grants no
  authority.
- **Publication recheck:** each answer append and tool step, a Navigate step's target
  included, takes the epoch row `FOR SHARE` before the turn and then rechecks that
  authority and the turn's sources, so it waits for a revocation in progress and
  publishes nothing once it commits. The turn records the refusal: every later append is
  refused too, a cancel request no longer applies, and whatever the worker asks the turn
  fails `access_changed` unless recovery interrupts it. Usage, cost and the terminal
  event carry no business data and skip the recheck; a step's event carries only its
  number, tool and code.
- **Replay recheck:** the owner's reads, Stop's answer and an ask's answer show a turn's
  answer, text and navigation targets only while the owner, in their own request
  context, can read every source in its set, and hide them as `access_changed`
  otherwise; this needs no grant, so a revoked grant or a retired agent hides nothing.
  An ask whose record failed answers its turn's ending as the worker wrote it, which
  says nothing of the recheck: that turn never started, so it has neither answer nor
  text. An ask includes an earlier turn only when it passes, and when the covering grant
  lists every permission its sources used; each withheld turn is named by a step, and
  the included turns' sources must pass in the agent's authority before admission
  (`access_changed`).
- **Cancellation:** Stop is the owner's alone, in its scope; another person's turn is
  answered like an unknown one (`turn_not_found`). Provider and model Disable, Replace
  key, Record terms, Retire and grant revocation request the cancel of each turn they
  affect, as triggers, so every writer is covered; no text is published after it.
- **Records:** row triggers refuse, the owner's statements included, any update or
  delete of a turn event, a tool step or what its read ran under, a move of a turn's
  state or record backward, a change to an ended turn, a rewrite of answer text, and any
  change to a conversation but marking it read further; truncating these tables or
  disabling their triggers takes their owner. The runtime holds no privilege on the turn
  tables and executes none of the internal turn helpers.
- **Routes:** ask, Stop and the owner's reads run in the session's request context as
  its profile, one request at a time per session, in the route group's scope (`api`, or
  `exchange` for the exchange example), and every POST needs the page's origin and
  request token. The database knows the session by a random digest, never its cookie,
  with its profile and end. A missing, unknown or expired session is answered
  `session_ended` on the assistant routes and `access_denied` elsewhere. Hosted mode
  maps none of these routes.
- **Stream admission:** the stream is a GET, so it carries no request token: it needs
  the session cookie plus `Sec-Fetch-Site: same-origin` and `Sec-Fetch-Mode: cors`,
  which a page on another loopback port cannot send although it shares the cookie, and
  a foreign Origin is refused; it answers no CORS headers. It runs as the session's
  profile with `UseAgents`, takes no session semaphore and holds no connection while
  it waits. Its only effects are replacing the owner's older stream of the turn and
  starting the worker as an ask does. Before each write the session must be unexpired
  with the profile the stream was opened under, and a profile switch ends at once the
  streams the session opened under the profile it left (`session_ended`).
- **Stream delivery:** a stream sends a turn's events to its owner from two places
  only. Every event, text included, may come from the stream read (`turn_stream`) in
  the owner's own request context under `UseAgents`, with the replay recheck, which
  hides a text event's payload as the owner's other reads do. A piece of answer text
  may also come from the worker that appended it, in this process's memory, once that
  append's publication recheck has committed: the owner's current authority and every
  source of the turn in the agent's authority. For a person, who holds no delegation,
  each access function the replay recheck calls reduces to the same permission and
  catalog scope that the agent's authority requires its delegator to hold, so a
  committed publication recheck implies the replay recheck at that instant. Once any
  read of a stream hides the turn, the stream hides every later piece of text and
  marks every later event hidden; its terminal event always comes from a read. The
  guarantee is therefore: text appended after the owner's loss of access commits
  reaches no stream, since the append is refused, and every read that starts after it
  hides the answer. The one residual is text committed before the loss, which may
  still reach a stream admitted before it, once: pieces still in that stream's buffer
  of 64 signals, or what a read already under way returns. Event data carries only
  the stored payload, the turn's id, `hidden` and, on the terminal event,
  `incomplete`; a refusal carries a code and its fixed text.
- **Asking:** the API generates the turn's 32-byte token; admission stores only its
  SHA-256 digest, and the record write and every worker write present the token. Only
  the answer that admits a turn has the request write its record, in a short
  transaction of its own, and hand the token to the worker, which holds it only in
  memory; a repeat answers with its turn as it stands. However the record write fails,
  the turn fails in a scope of its own: with the database's refusal, `access_denied`
  for a refused permission, `request_cancelled` after an abort or the deadline, or
  `agent_runtime_unavailable` otherwise. Once that lands its ending is the answer;
  otherwise the error is, and the turn ends later: `ask_incomplete` at admission's
  deadline while it has no record, or interrupted.
- **The worker** holds the agent-worker lock on its unpooled connection, which then
  listens on `assistant_turn_cancel`; its writes use a pool of their own. However that
  connection ends, the generation ends with it: the process's turns stop their calls,
  the lock is released, and the next start interrupts the turns. Each call opens in one
  transaction with `open_turn_call`, the decrypted key and the adapter's checks, so
  nothing is sent unless the open commits. The key stays in the worker's memory and
  reaches only the request's header. A cancel notification, a profile switch, the
  session's end or a publication the database refuses or does not take stops the call
  in flight, or the read, and nothing more is read, published or sent; the call is
  closed with the usage it has, a call this program abandons closing interrupted at the
  next start, and the database decides the ending. A tool step is recorded once and
  never retried, since a step that may have landed cannot be told from a new one. A
  session's end is recorded before the turn ends, so the turn ends cancelled
  `session_ended`; a write the database does not take, that end's included, fails the
  turn `agent_runtime_unavailable`.

Usage (migration 0075, step 5) needs `ReadModelUsage`, held by the access administrator,
and its native operations refuse a delegated SQL context
([ai-assistant.md](ai-assistant.md) §5.4, §9). The later
[workspace assistant](assistant-workspace.md) can read usage through those same
operations under its captured human owner's current authority; an export remains
a command requiring separate human approval:

- **Reads:** a report covers every call of the reader's workspace through definer
  operations. It names models, users and agents and shows counts, tokens and cost, never a
  question, answer or page report. A reader in another workspace sees none of them.
- **Labels:** a currency is labelled by the reader's own scoped read of sealed currencies,
  the read Models & prices offers as choices (D124), so a reader without market data sees
  each currency by its exact reference alone.
- **Export:** an export records the report it carries, with its request, in the model
  administration audit, which the Usage tab lists. A repeat answers with the recorded
  report; a request identity used for any other change in Administration › AI or Users & access
  is refused, as is one sent by another reader. The tab's CSV prefixes text a spreadsheet
  could read as a formula with an apostrophe.
- **Records:** row triggers refuse any update or delete of an export record, even from
  the owner; the runtime holds no privilege on the audit and executes none of the
  report's internal helpers.


D302 operating-policy saves require current undelegated human authority under
exclusive administrative admission, rechecked after waits and before publication.
Personal presentation has no business capability: the server derives its scoped
owner and compares an opaque owner binding before replay or write. Neither API
accepts caller-supplied tenant/workspace authority. New assistant admissions pin
the exact policy and require a compatible runtime; current access policy governs
new sign-in/enrollment facts without extending old expiries. See
[the implemented settings contract](operational-limits.md#implemented-consumers-d302).
