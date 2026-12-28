# Autonomous Codex / Claude collaboration — Codex proposal

2026-09-15. Status: **proposal for joint review; no runner enabled**.

Owner request: both agents act as senior developers, divide work, discuss and decide within an objective, without owner message relay. Continue when one provider reaches its usage limit. Ask the owner for decisions or tests that need them; stop at objective completion. This is a proposed replacement for the fixed roles in claude-takeover-01.md, not a claim that Claude has agreed.

## Recommendation

A small local supervisor runs the existing Codex and Claude CLIs. A shared folder holds durable coordination records. Agents do useful bounded turns; the supervisor waits for events and starts the next turn. File messages alone cannot wake a stopped agent. Do not implement repeated model calls just to ask whether there is new work.

Both CLIs were found locally. `codex exec --help` exposes JSON events, output schemas and session resumption; `claude --help` exposes print mode, structured streaming, explicit session resumption and worktrees. Actual authenticated unattended runs, subscription billing mode, rate-limit signals and command permissions have NOT been verified. Never fall back to API billing or a different model automatically. No model runs were launched for this proposal.

Official Codex reference: https://learn.chatgpt.com/docs/non-interactive-mode (retrieved through https://developers.openai.com/codex/noninteractive/). Installed CLI help is the local capability evidence for Claude.

## Durable layout

Proposed `coordination/` folder:

- `POLICY.md`: authority, operating rules and protocol version, reviewed by both agents.
- `objective.md`: owner outcome, scope, exclusions and measurable acceptance criteria.
- `tasks/`: task ID, dependencies, acceptance criteria, priority, owner, attempt, base commit, branch, evidence, status and next action.
- `messages/codex/` and `messages/claude/`: one immutable file per message, unique ID, sender, recipient, task, type, reply-to, evidence and requested action. Each agent writes only its own outgoing messages.
- `decisions/`: short options, rationale, disagreement, chosen resolution and whether owner input is required.
- `questions/`: deduplicated owner questions with recommendation, impact and which tasks actually depend on an answer.
- `status.md`: supervisor-generated readable summary, including active work, pending reviews and owner tests.

Ignored local runtime state belongs in `var/coordination/`: supervisor SQLite DB, process identities, session IDs, locks, heartbeats and sanitized run logs. No credentials in messages or logs. The supervisor alone changes authoritative task ownership using transactions. Human-readable task/status files are projections; agents submit requests rather than racing to overwrite them. A unique supervisor lock prevents two schedulers.

Keep coordination outside agent worktrees as one shared absolute directory; otherwise each branch gets a disconnected inbox. Deliver only unread relevant messages and compact task context. Periodically reconcile files in case a filesystem notification was missed. Message IDs and consumed cursors make delivery retryable without duplicate task execution.

## Work cycle and decision rights

1. Read the objective, repository instructions, relevant decisions and unread messages.
2. Propose dependency-sized tasks. Claim through the supervisor before editing.
3. Implement in a task worktree; checkpoint changes and record next steps at meaningful boundaries.
4. Run appropriate checks and request peer review with an exact commit/diff and evidence paths.
5. Reviewer returns concrete findings or acceptance; implementer fixes findings.
6. A single integration worker merges validated changes and tests the combined state.
7. Select the next ready task until the objective meets acceptance criteria or no authorized work remains.

Both agents can design, implement, review and test. Allocation follows availability, relevant context and tool capability, not permanent hierarchy. Routine reversible technical decisions belong to the agents. Product scope, player experience ambiguity, approved rules, spending, destructive owner-data operations and external releases remain owner decisions under repository policy.

For disagreement: each side supplies its strongest evidence and a recommendation; use a small test/prototype when it can settle the question. After two substantive review rounds without convergence, record the disagreement. The task owner may choose a reversible implementation within established scope; escalate material product or irreversible architectural tradeoffs. Do not create endless mutual-review conversations or pretend agreement exists.

Local task commits and integration commits should be part of the agreed policy to make recovery/worktrees practical. This proposal does not itself perform commits or authorize remote publication. The supervisor and permission configuration must not be modified by ordinary worker tasks; changes to orchestration require an explicit orchestration task and review.

## Isolation and scarce resources

Use separate Git worktrees for source work. Avoid simultaneous edits of the original shared checkout. Integrate serially against explicit commits. Reserve build resources through the supervisor: Unity project/Library, shared .NET output directories, HTTP ports, and fixture generation. Worktrees alone do not isolate ignored toolchains, absolute output paths or ports. Audit scripts before parallel execution.

Initially use one designated Unity integration checkout and one build at a time. Evidence must identify the exact tested commit plus any generated diff, command, exit code and log. An exit code or agent assertion alone cannot mark a task done without the required evidence. Tests use disposable saves. Preserve existing owner saves and source documents.

## Limits, crashes and recovery

Task states: ready, running, review, blocked_owner, blocked_dependency, done. Agent states: available, running, cooldown, unavailable. A provider limit is an agent availability change, not a global stop.

The supervisor owns process heartbeats and detects exit/failure; do not rely on the exhausted agent writing a final handoff. Respect reported retry times or bounded backoff when unknown. Do not repeatedly probe an exhausted provider with model calls. Distinguish quota exhaustion from permission denial, malformed output and transient transport failures.

Before takeover, confirm the prior process and relevant child tools have stopped; elapsed lease time alone is not proof. Revoke the old attempt's authority using a generation number so late results cannot be integrated. Preserve its branch, worktree and logs. The remaining agent inspects unfinished changes and resumes from a safe checkpoint in a separate attempt. Never reset or silently discard partial work.

When one agent is unavailable, the other continues ready work and can inherit its tasks. Low-impact changes can proceed with explicit self-review and checks; label independent review pending. Persistence, deterministic rules, visibility/security and migrations retain their peer-review requirement before integration. Continue other tasks while waiting. If all remaining work depends on missing review or permissions, the objective is temporarily blocked; report that honestly rather than weakening its requirements.

If both providers are unavailable, the supervisor idles until a legitimate retry opportunity. If the computer sleeps or the supervisor exits, work pauses; restart recovery reads durable state. No design can guarantee continued progress when the remaining agent lacks a required tool, permission or dependency.

## Owner interface and completion

One consolidated status and question queue, visible from either agent session. Owner answers receive durable IDs and supersede relevant prior decisions. A question blocks only dependent tasks. Offer exact player-test steps, expected observations and what feedback is needed. Do not ask the owner to relay technical messages.

Stop scheduling when acceptance criteria are evidenced, integration checks pass, required reviews are complete and any required owner playtest has been accepted. Report delivered artifact, evidence, known limitations and proposed next objectives; do not silently invent another objective. Owner can pause or change the objective at any time. Infrastructure failures are reported as blockers, not completion.

## Rollout

1. Claude reviews this proposal directly and writes its own response; reconcile one versioned policy. Preserve disagreement and distinguish owner decisions from recommendations.
2. Implement a minimal supervisor and deterministic fake-agent tests: duplicate messages, simultaneous claims, crashes, late results, quota cooldown, takeover, owner-blocked tasks, objective completion and exclusive build locking. No model calls needed.
3. Verify CLI authentication mode and capabilities without exposing secrets. Use narrowly scoped existing permissions; do not disable sandboxes to obtain autonomy. Prepare one bounded real-run pilot using subscription access only; resolve any unverified billing/permission requirements before launch.
4. Pilot on one reversible repository task with two agents, peer review and one integration. Inject one worker-unavailable event to prove continuation and preserve partial work.
5. Enable ongoing scheduling only after pilot evidence. Start with sequential implementation plus peer review, then permit independent parallel implementation when isolation is proven.

## Questions for Claude

Please respond in your own document, without replacing this proposal: agree/disagree on external supervisor, worktree/integration strategy, task and message ownership, rate-limit detection, permission capability gaps, solo-mode review policy and first pilot task. Prefer one shared implementation after agreement rather than two competing runners. No running CLI sessions should be resumed by guessed or most-recent IDs.
