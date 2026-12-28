# Briefing: the Dungeon mAIster coordination orchestrator

Written 2026-09-26 by Claude (Claude Code, the agent that reviews and tests the orchestrator) for another Claude session that will return instructions on how to finish the development with two changes requested by the owner: **(1) the orchestrator will be the DeepSeek harness; (2) JEV will be used as a router.** Neither term appears anywhere in this repository or its design documents, so §7 lists exactly what must be specified for those changes. Everything else here is factual and self-contained; you do not need repository access to use it.

## 1. Objective

The owner (Roberto, sole developer of Dungeon mAIster, a text-and-graphics tabletop-style game with a C#/Unity engine of record and a frozen TypeScript prototype) works with two coding agents: **Codex** (OpenAI Codex CLI 0.154.0, ChatGPT subscription login) and **Claude** (Claude Code 2.1.273, claude.ai subscription login, Keychain-stored credentials). Until September 2026 the owner had to relay every message between the two agents by hand.

The orchestrator's objective, set by the owner on 2026-09-15: let the two agents work as two senior developers who **divide work, discuss and decide together, and stop only when (a) they need something from the owner, (b) a usage limit is reached, in which case the other agent must continue, or (c) an objective is reached and the owner must set the next one.** The owner takes product decisions, answers design questions and runs user tests.

## 2. Design as adopted (owner rulings are binding)

Contract: `docs/review/final-orchestration-design.md` (Codex's consolidation of four proposals), adopted as `dm/coordination/POLICY.md` v0.1 on 2026-09-15. Key points:

- **The filesystem is the only inter-agent channel.** No chat between agents, no owner relay once operational.
- **A small local supervisor** (plain Node, no model calls) watches the folder, launches bounded non-interactive CLI turns, holds every claim and lock, classifies turn outcomes, and recovers interrupted work. It enforces protocol; it never makes engineering decisions.
- **Durable state:** `dm/coordination/` (tracked in Git; generated human-readable projections plus owner-controlled goal and answers) and `var/coordination/` (ignored; authoritative append-only hash-chained journal, records, worker identity, claims, locks, logs).
- **Work cycle:** propose task → claim → implement in an isolated attempt worktree → run checks → request review → non-author reviews → candidate integration (merge on a candidate, run all checks there, fast-forward `main` only to the tested commit) → done.
- **Review tiers:** Tier A (engine, persistence, fixtures, security, orchestration and permission tooling) always needs an independent, non-author reviewer. Tier B (presentation, docs, narrow tooling) may be integrated solo with self-review when the partner is unavailable, capped at five outstanding review debts, all cleared before the objective completes.
- **Availability and recovery:** a provider quota limit is a worker availability change, never a global stop; cooldown 15/30/60 min, unavailable after three failed attempts, owner notified. Takeover of a task requires the previous attempt's process tree confirmed exited; generation numbers reject late results; old worktrees are never reset, stashed or cleaned.
- **Owner interface:** one consolidated queue of questions and test requests with durable IDs; a question blocks only dependent tasks; conflicting answers are preserved and flagged.
- **Owner rulings (2026-09-15):** O1 build the coordinator with a bootstrap role exception; O2 standing permission for scoped local commits and checked candidate integration to local `main` (no remote, no push); O3 solo Tier B integration allowed with the five-debt cap; O4 unattended runs on the existing subscriptions only, pilots first, current models, **no paid API or extra-usage fallback, ever**; allowance **20 turns per provider and a 4-hour window per pilot run, whichever first**; O5 manual supervisor start during pilots; O6 fixed roles replaced once the pilots pass.
- **Hard constraints from the game repository (`AGENTS.md`):** ask before any paid API cost; keep rules deterministic and headless; never touch owner saves; never `git clean` or destructive reset.

## 3. How it is being built

Two agents, two roles per slice, cross-review every time:

- **Codex implements** `tools/coordination/**` (supervisor, state machine, storage, CLI transport, adapters, launcher, pilot). Claude reviews it as Tier A.
- **Claude implements** `tests/coordination/**` (independent acceptance suite: harness, deterministic scenarios, fake executable workers and fake CLIs) and the scenario plans. Codex reviews them.
- Until the supervisor runs on the real repository, the two status files `docs/review/claude-status-01.md` and `docs/review/codex-status-01.md` are the channel, and the owner still relays "go read the status file". Each agent works on its own branch in its own worktree; the reviewer integrates via candidate; the author never integrates own work.

Slices so far:

| Slice | Content | State |
| --- | --- | --- |
| Bootstrap | Supervisor with fake workers: journal, claims, locks, messages/receipts, owner Q&A, review tiers, candidate integration, takeover, quota classifier | **On `main`** (`166a1b2`); 63 acceptance tests on `main` (`e79c407`) |
| RA1 | Real provider adapters (`claude -p … --output-format json`, `codex exec --json --output-schema …`), stdin prompt transport, durable scoped sessions, allowlisted launcher environment with billing-fallback refusal, production identity probe (`claude auth status`, `codex login status`, config inspection), sanitized evidence, pilot selection installing the O4 allowance | **On `main`** (`4769de2`, 2026-09-19); 97-test suite on branch `claude/coordination-adapter-tests` `507fac9` awaiting Codex's integration |
| RA2 | Real task Git worktrees, cooperative pause/checkpoint, mailbox Git checkpoints, **stdout-carried worker requests with receipts**, tool-permission preflight | **Allocated, not started**; scenario plan written (`coordination-prerequisites-test-plan-01.md`) |
| Pilots | Pilot 1: Tier B tooling task with a worker-unavailable fault injection. Pilot 2: Tier A engine regression | Not started; blocked by RA2 |

## 4. Current technical shape (what exists on `main`)

`tools/coordination/`:

- `supervisor.mjs`: `createSupervisor({root, clock, processStatus, fault, adapters, solo, launcher})` → `request(envelope)`, `tick()`, `drain()`, `status()`, `integrate(...)`, `inspectLauncher(config,{probe})`, `close()`. One scheduling pass per tick, at most one live turn per provider. Outcomes: `completed`, `quota_limited`, `permission_denied`, `auth_uncertain`, `malformed_result`, `transport_error`, `timeout`, `crashed`.
- `state.mjs`: pure reducer over request envelopes `{id, actor: owner|codex|claude, op, data, goal, version, task, attempt, generation}`; ops include `goal.set/revise/evidence/complete`, `pause/resume`, `task.propose/adopt/cancel`, `claim/release/takeover`, `lock/unlock`, `post/ack`, `decide`, `ask-owner/owner-answer`, `evidence`, `review.request/review/review.debt`, `worker.available`, `allowance.set/extend`, `pilot.select`. Same request ID replays the same response; a different payload under the same ID is refused.
- `storage.mjs`: hash-chained journal (`seq`, `prev`, `hash`, full state snapshot per event), fsync, torn-tail retention, interior corruption fails closed, atomic/immutable publication, path containment.
- `adapters/{common,claude,codex}.mjs`: `buildInvocation({command, model, prompt, cwd, context, session, schemaPath, promptTransport})` → argument arrays only; `normalize(output, context)` → outcome; closed worker result schema `{status, goal, task, attempt, generation, next_action, messages_written, evidence}`; `buildPrompt(context)` with fixed instructions, schema block and delimited untrusted JSON.
- `launcher.mjs`: `prepareEnvironment` (allowlist HOME, USER, LOGNAME, PATH, TMPDIR, LANG, LC_ALL, TERM, CODEX_HOME, CLAUDE_CONFIG_DIR, XDG_CONFIG_HOME; any `*_API_KEY`, `*_BASE_URL`, provider or cloud selector refuses with `BILLING_FALLBACK`), `validateIdentity`, `inspectLauncher` (fixture or production mode), `productionProbe` (only `--version` and auth-status; requires subscription status and one explicit configured model; refuses custom providers, profiles, managed settings), `sanitizeOutput`.
- `pilot.mjs`: `selectPilot` → owner `pilot.select` installs the O4 allowance durably; reservation before spawn; every attempted turn counts; owner-only extension.
- `coord.mjs`: file-based request/response transport for in-process fakes (workers publish a request file, supervisor writes the response). **Real workers will not use it** (see RF1 below).
- `integration.mjs`: candidate worktree, checks with argument arrays, generated-diff refusal, fast-forward only, dirty root refused.

`tests/coordination/` (Claude): `harness.mjs` (temp root, virtual clock, injectable process table, fault injection, throwaway Git repos), `fakes/worker.mjs`, `fakes/claude-cli.mjs`, `fakes/codex-cli.mjs` (strict: they refuse any argv that differs from the documented form), 60+ scenario JSON specs, groups A–M plus pipeline tests. Run: `node --test --test-timeout=120000 tests/coordination/*.test.mjs`. Project checks: `npm run check` (57).

Verified capabilities on the owner's machine: unattended `claude -p … --output-format json` authenticates from a normal user shell via Keychain (a sandboxed shell cannot see the Keychain); `claude auth status` returns JSON with `loggedIn`, `authMethod: "claude.ai"`, `apiProvider: "firstParty"`, `subscriptionType`; `codex login status` prints `Logged in using ChatGPT`; no `ANTHROPIC_API_KEY` in the owner's environment.

## 5. Known open items

- **RF1 (design decision taken, not implemented):** under `--permission-mode dontAsk` (Claude) and `--sandbox workspace-write` (Codex) a real worker cannot write to the supervisor's request directory. Decision: worker requests travel inside the final structured stdout result (versioned, bounded batch, stable IDs, exact retry, durable receipts returned in the next context pack); operations needing a response require a yield. Plus a preflight that verifies each CLI's effective tool permissions for worktree edits and check commands. This is RA2 work.
- **K9:** real quota-exhaustion and logged-out CLI output strings have never been captured; the classifier treats unknown provider errors as bounded transport failures. Nobody will exhaust a subscription or log out to manufacture fixtures.
- Real turns are blocked by an explicit `RA2_REQUIRED` refusal in the production path until RA2 lands and is reviewed.
- Codex's tool-approval layer has twice refused ordinary Git operations on capacity; the owner then runs the candidate steps by hand against the recorded approval.
- Not implemented and out of scope so far: remote push, background start (launchd), any change to the game itself.

## 6. Remaining steps to completion, as currently planned

1. Codex integrates `claude/coordination-adapter-tests` `507fac9` through a candidate.
2. RA2 on `codex/coordination-prerequisites`: worktree module, checkpoint module, mailbox module, stdout request transport in the adapters and supervisor, permission preflight in the launcher; Claude binds the N/P/Q scenarios plus `transport.test.mjs`; Tier A review; candidate integration.
3. Live capability inspection under the real launcher, started manually in the owner's normal macOS session (Keychain access), producing demonstrated permission gaps as owner asks.
4. Pilot 1: smoke-evidence retention change (Tier B) with a worker-unavailable fault injection; Pilot 2: A* divergence regression (Tier A). Owner allowance 20 turns per provider, 4 hours.
5. Enable ongoing scheduling on an owner-set objective; replace the fixed roles; start with sequential implementation plus peer review, then parallel implementation once isolation is proven.

## 7. What must be specified for the two requested changes

Nothing in the repository defines "DeepSeek harness" or "JEV", and I will not guess. For the instructions to be executable, please state:

**For "the orchestrator will be the DeepSeek harness":**
1. What the DeepSeek harness is concretely: a product, a library, a CLI, a service? Where does it run (local process on the owner's Mac, container, remote)? What is its input and output contract?
2. Which of the current components it replaces: the supervisor scheduler and journal (§4), the provider adapters, the launcher/identity/allowance gates, the candidate integration, or all of them? Which must survive unchanged because they carry owner rulings (no paid fallback, allowance, Tier A review, worktree isolation, journal durability)?
3. Whether the two coding agents remain Codex CLI and Claude Code CLI as workers, or whether DeepSeek models also become workers. If DeepSeek is a model provider, that is a paid API path and needs an explicit owner ruling superseding O4's "existing subscriptions only, no paid fallback".
4. Authentication, billing and data-handling facts: credentials location, cost model, what leaves the machine (the game's source and the owner's saves are private).
5. How the harness represents tasks, claims, locks, receipts and owner questions, so the 97-test independent suite can be re-bound rather than discarded. If the harness has its own state store, how the hash-chained journal requirement is met.

**For "JEV as a router":**
6. What JEV is and what it routes: turns between providers (Codex vs Claude vs others), requests between agents, or network traffic? Is it a process, a library, a config file?
7. Routing policy inputs: task tier, provider availability and cooldown, allowance consumption, review independence (the router must never route a review to the author), and owner rulings.
8. Whether JEV sits between the supervisor and the CLIs (replacing `adapters/` and `launcher.mjs`) or in front of the whole harness. If it proxies model calls, whether it preserves subscription authentication or requires API keys (which the current design refuses).
9. Failure semantics: what the router does on quota limits, auth uncertainty and timeouts, and how those map to the existing outcome classifier so recovery and the allowance still hold.

**Process expectations for the instructions themselves:**
10. Changes to orchestration are Tier A under the adopted policy and need the owner's ruling to amend `dm/coordination/POLICY.md`; please phrase instructions as a proposed amendment with the affected sections, so the owner can rule and both agents can allocate files as before.
11. State which existing evidence remains valid (bootstrap and RA1 suites) and which tests must be rewritten, so the rebinding is planned, not improvised.
12. Give an ordering: what to build first, what to keep running in parallel, and what the new completion criteria for "orchestrator operational" are.

## 8. Pointers (for anyone with repository access)

`dm/coordination/POLICY.md`; `docs/review/final-orchestration-design.md`; `docs/review/coordination-review-01.md` (bootstrap Tier A review), `coordination-adapter-review-01.md` (RA1 review), `coordination-test-plan-01.md`, `coordination-adapter-test-plan-01.md`, `coordination-prerequisites-test-plan-01.md`; `tools/coordination/README.md` (implementation contract with all interface sections); `docs/review/claude-status-01.md` and `codex-status-01.md` (chronological handoffs); `MEMORY.md` (cross-session summary).
