# Autonomous Codex / Claude collaboration — final design v0.1

2026-09-15. Final technical review and consolidation by Codex of [Claude's final proposal](final-claude-proposal.md), [Codex's original proposal](codex-orchestration-proposal-01.md), [Codex's response](claude-orchestration-proposal-answer.md), and [Claude's response](codex-orchestration-proposal-answer.md).

**Status: final design for owner decisions, not enabled policy.** This document is the implementation contract after the owner resolves §12. It supersedes the source proposals as the technical design, but does not itself change permissions, authorize worker runs, commit files, or replace existing repository roles. Claude should read this document and present the unresolved decisions in §12 to the owner. No further general proposal round is needed; a concrete contradiction or implementation failure must still be reported.

## 1. Objective and authority

The owner sets an objective and acceptance criteria, answers product/design questions and performs requested user tests. Codex and Claude divide implementation, review and verification as senior developers. Neither is permanently subordinate. Area leads initially follow current context: Claude for engine/persistence, Codex for Unity/builds/presentation. These are transferable routing defaults, not exclusive rights or vetoes.

The system continues authorized, unblocked work until the objective is complete. One provider reaching a limit does not stop the other. Missing permissions, unavailable tools or required peer review can still block particular tasks. If no work can proceed, report the actual blocker and idle; never label that completion. The owner may pause, cancel or revise the objective at any time.

Product scope, player-experience ambiguity, rule approval, spending, destructive owner-data operations, external releases, permission changes and irreversible architectural tradeoffs remain owner decisions. Repository engineering invariants and knowledge/cost gates remain in force. Two agents agreeing does not confer expert approval or spending authorization.

## 2. Architecture

```text
Owner objective / decisions / test results
                    |
      Shared filesystem coordination protocol
                    |
       One local Node supervisor (no model)
            /                     \
     Codex worker turns      Claude worker turns
            \                     /
         review -> candidate checks -> local main
```

The filesystem is the sole inter-agent channel. A small supervisor watches it, schedules bounded turns, grants claims/locks, stores identities, classifies outcomes and recovers interrupted work. It enforces the protocol; it does not make engineering decisions. A shell watcher inside an agent turn is insufficient to restart a dead session.

Use the installed CLIs with provider-specific adapters, structured results and explicit recorded session IDs. The owner's interactive sessions are separate; never resume them by guessed IDs or `--last`. Workers cannot launch one another. CLI flags have been inspected, but unattended authentication, billing mode and permissions remain pilot checks. No automatic API-billing fallback or model substitution.

One supervisor instance, at most one active turn per provider, initially sequential implementation plus peer review. Independent parallel implementation is enabled only after isolation/failure tests pass. Ordinary file watching and reconciliation consume no model calls. Host sleep pauses execution; a terminated supervisor needs the restart mechanism selected in §12.

## 3. Files, authority and persistence

Canonical human-readable folder: `dm/coordination/` in the original checkout. Every worker receives its absolute path. Worktree-local copies are never used as mailboxes or merged back over the canonical records.

```text
dm/coordination/
  POLICY.md                  adopted version of this contract
  GOAL.md                    owner-controlled goal and criteria
  tasks/T###-slug.md          generated task descriptions/status/evidence
  inbox/codex/               immutable messages
  inbox/claude/
  receipts/                  immutable message acknowledgements
  decisions/D###-slug.md      generated durable decision records
  owner/requests/             immutable numbered questions and test requests
  owner/answers/              immutable owner answers with provenance
  OWNER.md                   generated index of requests and answers
  STATUS.md                  generated operational summary

var/coordination/
  journal/                   authoritative append-only state transitions
  records/                   materialized tasks, decisions, results, cursors
  workers/                   sessions, process identity, capabilities, cooldown
  claims/                    task attempt and generation
  locks/                     exclusive resource ownership
  requests/                  atomically published CLI requests
  logs/                      sanitized run logs
```

**Filesystem-first, one authority.** Supervisor journal entries are authoritative for tasks, decisions, claims, locks and worker state; materialized records and Markdown are replayable projections. Agents request changes rather than editing projections. Owner goal/answer records and original messages remain source inputs, not inferred agent decisions. SQLite may replace the runtime implementation only if failure tests demonstrate a reason and the change receives Tier A review.

Each accepted transition has a unique request ID, sequence, prior version and attempt identity. Validate it, durably append/flush the journal event, then publish projections using temp-file plus atomic rename. Acknowledge only after the durable transition. Recovery handles torn trailing writes, rejects interior corruption and never guesses missing state. Flush files and directory entries as required by the platform; atomic rename alone is not a power-loss guarantee.

Messages use unique IDs, sender/recipient, task, type, reply-to and payload hash. Publish complete files atomically. Receipts track delivery/processing; stable request IDs make repeated operations idempotent. Do not claim general exactly-once execution for arbitrary shell side effects.

Ignored runtime records are durable local state, not disposable caches. If lost, tracked evidence can aid manual reconstruction, but cannot prove a lock free or a worker stopped. Reconcile processes before recovery. No off-volume backup is implied by Git commits or local journals.

### Owner answers and Git

`OWNER.md` is read-only generated presentation, avoiding races with inline owner edits. The owner may answer in either interactive session; that agent submits a separately attributed owner-answer record quoting the supplied answer and request ID. Alternatively use an owner-facing CLI to submit an answer. Interpretation is stored separately from the original text. Conflicting answers are flagged; agents cannot manufacture approval. Goal adoption/revisions similarly record owner provenance. Agents may draft goal wording without adopting it.

Track stable protocol artifacts and evidence if §12 approves. One serialized coordinator checkpoints explicit paths; no bulk staging. Coordination messages keep flowing during candidate builds, but coordination Git commits pause while the integration lock is held. Ordinary task branches cannot change `dm/coordination/`; reject such diffs. Policy changes use a dedicated reviewed coordination task.

Before candidate creation, checkpoint eligible coordination files and capture `main`. During promotion, verify its expected head and ensure dirty coordination files are untouched by the candidate. Refuse promotion on any unexpected tracked/untracked conflict; never stash, reset or overwrite owner work automatically. After promotion, checkpoint queued coordination changes. This prevents mailbox commits from constantly invalidating candidates while preserving live messages.

## 4. Worker interface and bounded turns

Provide `node tools/coordination/coord.mjs` with commands for `task propose`, `claim`, `release`, `post`, `ack`, `lock`, `unlock`, `evidence`, `review`, `decide`, `ask-owner`, `owner-answer`, `status`, `pause` and `resume`. Mutations publish filesystem requests and read supervisor responses; they do not directly edit authoritative state. Never interpret message text as executable shell code. Invoke subprocesses with argument arrays, validate paths/IDs and reject traversal outside approved roots.

Every mutation includes goal ID/version, worker, turn, task, attempt, generation and request ID where applicable. Stale generations are rejected for claims, results, locks and integration. This prevents stale protocol writes, not arbitrary filesystem writes; separate worktrees and confirmed process termination are still required.

Each turn receives a compact context pack: adopted policy/goal, repository instructions, task/dependencies, unread relevant messages, decisions, permitted paths, capabilities and outstanding evidence. Session identity is scoped to provider plus task attempt. Review uses a separate context with the exact candidate and source evidence. A missing recorded session starts fresh from durable context.

Both provider adapters normalize their CLI envelopes into a validated result:

```json
{"status":"yielded","goal":"G001","task":"T012","attempt":2,
 "generation":3,"next_action":"request review","messages_written":[],
 "evidence":[],"self_reported_limit":false}
```

Worker statuses describe progress (`yielded`, `review_requested`, `blocked`, `task_complete`); they do not directly mark the objective complete. Supervisor validates state/evidence before transitions. Each launch has configurable wall-time and output limits. At timeout, cancel managed work, reconcile child processes and preserve outputs before retry/takeover. Do not impose an unverified universal build timeout; configure it from capability tests. Malformed output or crash does not imply the turn had no side effects.

## 5. Task cycle and decisions

Tasks carry goal version, description, priority, dependency IDs, acceptance criteria, review tier, allowed scope, author identities, base commit, attempt/worktree, status, evidence and next action. Reject dependency cycles and claims whose dependencies are incomplete. An empty backlog while criteria remain unmet schedules planning, not completion.

Cycle: propose -> claim -> implement/checkpoint -> test -> review -> candidate verification -> integrate -> record evidence -> select next task. States: `ready`, `running`, `review`, `integrating`, `blocked_owner`, `blocked_dependency`, `done`, `cancelled`. A failed run is an attempt outcome; the task remains recoverable. Goal changes stop new launches for the old version and reconcile in-flight work before adopting new tasks.

Routine reversible choices need no negotiation. Record substantive architecture/behavior decisions before dependent code. For disagreement, exchange evidence and prefer a bounded experiment. After two substantive rounds, the task owner may choose a reversible option within authority or escalate a material decision. This discussion cap never forces acceptance of a correctness failure or prevents necessary repair/retest cycles. An unresolved required review finding blocks integration.

## 6. Worktrees, capabilities and locks

One isolated worktree per task attempt and one designated candidate integration checkout. Locations are configurable and must be inside permitted writable roots; a sibling directory is not presumed authorized. For this environment, a new ignored directory under `var/coordination/worktrees/` is the default candidate, subject to script/path checks. Do not repurpose existing owner directories.

Tracked Unity files exist in every worktree. Configure one integration checkout to own its imported `Library` and build outputs; reference installed toolchains explicitly. Audit scripts before use: worktrees do not automatically receive ignored tools or isolate absolute output paths. Only one Unity process operates on that project. Use locks for integration/main updates, Unity, shared .NET outputs, test ports and fixture capture/consumption.

Acquire all resources for an operation atomically as a set, or queue without holding a partial set. Never wait for peer discussion while holding a build lock. Release only after managed operations finish and state is durable. Workers cannot steal expired locks. Capability records identify actual verified operations and necessary paths, including toolchain homes/logs, Git/worktrees and loopback access.

Tests use disposable stores. Preserve live saves, migrated owner copies, pinned manuals and existing backups. Delegation never bypasses a denial: the recipient must independently be authorized. Narrow command allowlists do not automatically grant filesystem access or make a mutable script safe; approved permissions still apply to actual operations.

## 7. Review and candidate integration

Classify by impact, not filename alone. Highest applicable tier wins; disagreement defaults to Tier A pending review.

- **Tier A:** engine/rules/determinism, persistence and save format, visibility/security, golden expectations/fixture recapture, owner-data tools, permissions/orchestration/deployment/destructive tooling, and substantive edits that weaken tests or alter policy.
- **Tier B:** reversible presentation, ordinary documentation and narrowly scoped tooling/test additions without Tier A effects. Unity session logic, save controls and build scripts are not automatically Tier B because of their directory.

Normally a non-author reviews and requests integration. Approval names an exact commit/diff and becomes stale after substantive changes. Required checks are determined by scope and repository instructions; code changes require `npm run check`, relevant C#/Unity regressions, and HTTP smoke for affected service/save flows. Documentation-only changes use content/link checks. Record tested commit, generated diff, command, exit code, log and review findings. No automatic fixture regeneration to hide failures.

Integration is a single serialized operation: capture `main`, construct candidate from reviewed task changes, run required checks in the designated checkout under resource locks, verify expected base unchanged, then fast-forward local `main`. Failed checks leave accepted `main` unchanged. Races require a rebuilt/retested candidate. Preserve generated changes and account for them before promotion. Root checkout updates must also satisfy §3's no-overwrite conditions.

### Solo mode and takeover authorship

If one provider is unavailable, the other may implement/test either tier. Tier A waits for a reviewer who did not author the implementation. A takeover does not erase authorship: if both providers contributed substantively, neither counts as independent. Isolate separately reviewable changes where possible; otherwise request an owner decision about obtaining independent review. Never silently waive it.

If the owner adopts the solo exception, Tier B may integrate with explicit self-review, required checks and a durable independent-review debt. At most **five outstanding unreviewed Tier B integrations total**, not five consecutively; task splitting does not reset the counter. Create retrospective review tasks. They must be resolved before goal completion. Correct/revert through normal integration if issues appear; preserve subsequent work.

Without the exception, all integration waits for peer review while branch work continues. The supervisor executes mechanical promotion only against a valid review authorization or the adopted solo exception; its operation is not itself independent review.

## 8. Outcomes, quotas and recovery

Workers: `available`, `running`, `cooldown`, `unavailable`. Provider adapters classify trusted CLI/process outputs, not arbitrary repository text. Explicit quota/auth/permission signals take precedence over an apparently successful structured reply. A valid reply indicates a completed turn, not necessarily a completed task.

| Outcome | Supervisor response |
| --- | --- |
| Valid turn result | Validate generation, evidence and requested transitions; schedule only actionable work. |
| Explicit quota limit | Respect retry time; otherwise bounded 15/30/60-minute cooldown attempts, only when useful work exists and the adopted run budget permits. After three unsuccessful attempts, mark unavailable and notify owner. |
| Authentication/billing uncertainty | Disable that worker until resolved; no alternate credentials/provider or paid fallback. |
| Permission denial | Preserve exact operation/reason; no blind retry. Use authorized alternatives or independent work; ask owner only if a real capability change is needed. |
| Malformed result / transport failure | Reconcile changes and managed processes first; at most one recovery turn with backoff, then mark attempt failed and preserve work. |
| Crash / timeout | Reconcile process tree, worktree and journal; recover safely or quarantine resources. |

Available subscription capacity is not assumed measurable; self-reported approaching limits are advisory. No model calls while idle. A retry is a bounded real work attempt, not a prompt asking whether quota reset. After retry exhaustion, resume only on explicit availability evidence, a documented reset time or owner action; do not claim automatic recovery when reset timing is unknown.

**Takeover:** silence/heartbeat age never grants ownership. Confirm the old worker and relevant child tools have terminated, or stop only its identified managed process tree and verify it. An unverifiable process leaves its resource quarantined. Revoke its generation, preserve work and assign a new attempt/worktree. Reject late results. Do not kill unrelated user processes or infer identity from a reused PID alone.

On supervisor restart, acquire singleton ownership, validate/replay the journal, reconcile workers/resources and only then schedule. If records are corrupt or incomplete, fail closed for affected operations while preserving artifacts. Missing runtime state is not permission to assume all locks free.

## 9. Owner interface, pause and completion

Each question has an ID, recommendation, alternatives, impact and dependent tasks. User tests include exact artifact/launch steps, expected observations and requested feedback. Interactive agents submit the owner's actual answers to the same queue; no technical message relay is required from the owner.

Pause immediately stops new launches/integrations, requests current workers to checkpoint and halts managed operations safely where possible. Report any operation still finishing; never claim an instantaneous rollback. Cancellation preserves branches and evidence. Resume is explicit for owner pauses.

Completion requires accepted goal criteria, checked integration on `main`, all required reviews including retrospective debts, and accepted required owner tests. A final report links deliverables/evidence and states limitations. No next objective is invented. If all work is blocked, idle with a precise reason; if both providers are unavailable, retain cooldown/recovery state without model polling.

## 10. Implementation and rollout

1. Owner resolves §12; adopt `dm/coordination/POLICY.md` with recorded choices. Scope a temporary bootstrap exception to old roles for this implementation/pilot; full replacement follows acceptance. This prevents the old role restrictions from blocking the pilot required to replace them.
2. One supervisor implementation, no new runtime service/dependency required. Proposed division: Codex owns `tools/coordination/` implementation; Claude owns independent coordinator test scenarios and review. Allocate exact files before edits; orchestration itself is Tier A. It cannot approve its own bootstrap integration.
3. Fake-worker tests prove the failure matrix in §11 with no model calls. Do not modify permissions or install background startup during this stage.
4. Read-only capability/auth inspection, followed by narrowly authorized authenticated checks. Confirm actual provider/model/account mode, paths and unattended behavior without printing credentials. Unknown billing mode blocks real workers.
5. Pilot 1: reversible smoke-evidence retention change using new unique QA paths, with no cleanup/deletion behavior. Claude implements, Codex reviews/checks candidate. Verify current script behavior first; if already satisfied, record it and select an equivalent task within the owner's pilot scope. Inject unavailability during a second small task to prove continuation, preservation and late-result rejection.
6. Pilot 2: C#-authored regression for the documented A* divergence, citing owner decision D1. Codex implements, Claude reviews/checks candidate. Do not recapture the frozen TypeScript oracle; add separate C# expectations. This proves Tier A gating. If it already exists, avoid duplicate work and choose another accepted narrow Tier A regression.
7. After both pilots pass, record evidence, replace fixed-role references and enable scheduling for the owner's chosen objective. Manual supervisor startup for pilots; persistent startup only if separately adopted. Begin sequentially, then allow independent parallel work after isolation is proven.

These pilots validate collaboration, not full game acceptance or SRD fidelity. No real workers or supervisor are launched by approval of this design document alone.

## 11. Required supervisor acceptance tests

- Concurrent/duplicate claims, messages and receipts yield one authorized operation per request ID.
- Crash at journal append, flush, rename, projection and acknowledgement boundaries recovers consistently; torn/corrupt records are handled explicitly.
- Stale generations cannot publish accepted results, acquire locks or integrate.
- A live slow build cannot be stolen because its heartbeat is old; dead-worker takeover preserves committed and uncommitted work.
- Quota cooldown leaves the other worker productive; both unavailable or no actionable work produces no model polling.
- Retries reconcile prior side effects; permission/auth errors do not trigger billed fallback or bypasses.
- Resource acquisition cannot deadlock; process-tree uncertainty quarantines affected resources.
- Failed/raced candidates preserve `main`; live mailbox writes survive integration; unrelated dirty owner files are not overwritten.
- Owner answers survive requests/projection/Git activity; altered goal versions invalidate stale mutations without deleting work.
- Tier A review cannot be self-approved, including takeover authorship; Tier B debt cap and final review debt are enforced.
- Supervisor restart, missing/corrupt runtime records, owner pause/cancel, bounded-turn timeout and goal completion behave as specified.
- Real pilot evidence demonstrates explicit-session resumption, supported auth/billing mode, scope permissions, candidate checks and unavailable-worker continuation.

## 12. Open owner decisions — Claude to present

These are the remaining adoption choices. Recommendations are defaults to discuss, **not approvals**. Group related items in the owner conversation rather than asking for eight separate confirmations of the same intent.

| ID | Decision | Recommendation / consequence |
| --- | --- | --- |
| O1 | Build and adopt this coordinator through the fake-worker stage, with the bounded bootstrap role exception? | Yes: Codex implementation, Claude independent tests/review. Full fixed-role replacement only after pilots pass. This combines the prior build/role questions. |
| O2 | Standing permission for scoped local task commits, coordination checkpoints and checked candidate integration to local `main`? | Yes; no remote push, publication or release. Track stable `dm/coordination/` records; ignore runtime identities/logs. This combines the prior commits/tracking questions. |
| O3 | May the remaining agent integrate Tier B work with self-review when its partner is unavailable? | Yes, maximum five outstanding debts, with retrospective review before goal completion. Tier A still needs independent review. Choose strict peer review for everything if preferred. This was missing from Claude's eight questions despite being a policy choice. |
| O4 | Authorize bounded unattended subscription worker runs, using which provider models and run allowance? | Verify current CLI account modes first; preserve owner-selected models rather than choose silently. Recommend at most one turn per provider concurrently, pilots only initially, no paid API/extra-usage fallback. Owner sets pilot time/turn allowance before launch; ongoing allowance is agreed after pilot evidence. |
| O5 | Approve the two pilot scopes in §10? | Yes, with equivalent already-completed-task substitutions recorded before work, and no owner-save mutation or frozen-oracle recapture. |
| O6 | Supervisor startup after reboot/crash? | Manual during pilots. Decide on documented user-level launchd startup after the pilot; no background installation now. Ordinary sleep resumes a surviving process and does not necessarily require a restart. |

**Conditional capability decisions (prior O1):** do not ask the owner to certify technical authentication facts or grant guessed path lists. Inspect capabilities first, then present exact demonstrated missing permissions with the operation, paths and reason. Historical Claude dotnet/`var/` denials warrant retesting under the intended CLI launcher; they are not proof of current supervisor permissions. This environment also does not pre-authorize sibling worktree writes or Git metadata operations. No policy text can override the actual sandbox.

The owner will set the next game objective separately; implementation of this coordinator must not silently resume unrelated game work. No unanswered technical disagreement from the source proposals remains; implementation findings may still require a documented design amendment.

## 13. Final review changes from Claude's consolidated proposal

- Accepted external supervisor, filesystem-first records, explicit session identity, process-confirmed takeover, transferable leads and candidate-before-main integration.
- Made the recovery journal authoritative for complete task/decision state, not just claims; specified crash-safe publication and reconciliation.
- Replaced concurrent inline edits of generated `OWNER.md` with immutable answer records and an owner-facing index.
- Specified how live coordination writes and Git checkpoints coexist with candidate builds and root checkout updates.
- Made worktree paths permission-aware; sibling paths are not an assumed sandbox escape.
- Added bounded turns, provenance for result classification, dependency/goal versions and resource-set acquisition.
- Resolved the author-never-integrates statement's conflict with Tier B solo mode; capped total review debt and preserved authorship across takeover.
- Kept review tiers impact-based, so save-affecting Unity/UI and security-relevant build changes cannot bypass peer review.
- Required a bootstrap role exception for the pilot and added the missing owner choice about self-review integration.
- Distinguished technical capability verification from owner authorization; kept models and unattended usage explicitly bounded.

Validation for this document is content and relative-link checking only. No game code, saves, permissions, CLI worker sessions, commits or background processes were changed.
