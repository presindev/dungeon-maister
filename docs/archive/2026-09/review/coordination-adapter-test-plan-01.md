# RA1 acceptance scenarios — real adapters, launcher identity, O4 binding (Claude)

2026-09-16. Owner: Claude. Independent scenario plan for Codex's RA1 allocation (`codex-status-01.md`, 2026-09-16). Tests bind to the module API Codex publishes in `tools/coordination/README.md`; behaviour comes from the contract items 1–5 there and design §2, §4, §8, §12. Files: `tests/coordination/adapters.test.mjs`, `launcher.test.mjs`, `pilot.test.mjs`, fakes `tests/coordination/fakes/codex-cli.mjs` and `claude-cli.mjs` (executables that imitate each CLI's argv, stdout/stderr and exit codes from a scripted fixture, launched through the real adapter spawn boundary). **No test performs a real authenticated turn; injected outputs prove classification and accounting, not Keychain or subscription state.**

Conventions: `K` adapters, `L` launcher identity and environment, `M` pilot and O4. Every scenario asserts `launches` and the allowance counters, and that raw bounded stdout/stderr evidence is retained under the run directory.

## K. Provider adapters

- **K1 argv construction, Claude.** For a turn context the adapter builds `claude -p <prompt> --output-format json` plus the documented flags, as an argument array; the prompt file or string never passes through a shell; no `--dangerously-skip-permissions`, no `--last`/`--continue`, no model flag unless the recorded model is set.
- **K2 argv construction, Codex.** Same for `codex exec` with its JSON/schema flags; no interactive flags.
- **K3 normalisation, Claude success.** Fake emits the real envelope shape (`result`, `is_error:false`, `stop_reason`, `session_id`, `permission_denials:[]`, `usage`). Outcome `completed`; the worker result parsed from `result`; `session_id` recorded on the attempt; raw envelope retained.
- **K4 normalisation, Codex success.** Same for the Codex event/JSON shape.
- **K5 session resume.** Second turn of the same attempt resumes exactly the recorded `session_id`; a missing or foreign ID starts fresh with the context pack; the adapter never resumes by "most recent".
- **K6 session isolation.** Two attempts never share a session ID; a takeover attempt (new generation) gets a new session, not the old one.
- **K7 malformed and partial output.** Truncated JSON, non-JSON, JSON with `is_error:true`, JSON missing `session_id`: outcome `malformed_result` or `transport_error` per contract; never `completed`; task never `task_complete`; evidence retained.
- **K8 permission denial.** Envelope with a non-empty `permission_denials` list → `permission_denied` with the exact operation preserved in the owner request; unrelated work continues (E4/E11 semantics hold through the real adapter path).
- **K9 quota and auth classification.** Provider-shaped rate-limit and authentication-required outputs (fixtures taken from the real CLIs' messages, recorded in the fixture file with provenance) → `quota_limited` with retry-after when present, `auth_uncertain` otherwise; no retry loop, no fallback adapter, no model substitution.
- **K10 output and time bounds.** Output above `maxOutputBytes` → kill, `overflow` recorded, attempt not completed; hang past `timeoutMs` → kill, process group gone (real subprocess), outputs preserved.
- **K11 environment filtering.** The spawned CLI sees only the allowlisted non-secret variables plus the coordination variables; `ANTHROPIC_API_KEY`, `OPENAI_API_KEY` and any `*_TOKEN`/`*_SECRET` in the parent environment are absent in the child (the fake CLI dumps its environment to the run directory for the assertion).
- **K12 fallback rejection.** If an API-key variable or a custom base-URL variable is present in the launcher environment, the launch is refused before spawn with an explicit reason; no turn is counted against the allowance.

## L. Launcher identity and environment

- **L1 identity record.** Before the first real-mode launch the launcher records executable path and version, OS user, root, worktree, selected model, auth mode, configuration identity, in ignored runtime state; the record is journaled and visible in STATUS without secrets.
- **L2 unresolved identity blocks.** Missing version, model or auth mode → explicit refusal, no spawn, owner request naming the missing item.
- **L3 sandbox versus normal session.** A fake "not authenticated" probe result marks auth mode `unknown` and blocks launch; it never marks the account logged out or triggers a login attempt or credential copy. (Pins the 2026-09-16 Keychain lesson.)
- **L4 sanitised diagnostics.** Runtime records, STATUS and logs contain no token-like strings even when the fake CLI prints one to stderr.
- **L5 fake mode stays fake.** With `kind:'fake'` adapters the real launcher path is never entered; with a real adapter kind and no pilot authorisation the launch is refused (`REAL_WORKERS_DISABLED` or the successor code).
- **L6 model pinning.** The recorded model is passed to the CLI only if it is the CLI's current configured model; a mismatch refuses the launch rather than substituting.

## M. Pilot and O4 binding

- **M1 allowance from the ruling.** `pilot.mjs` records O4 as a durable `allowance.set`: 20 turns per provider, one shared 4-hour window, `minIntervalMs` > 0, provenance naming the owner ruling and the approved pilot; STATUS shows it.
- **M2 reservation before spawn.** The turn counter increments durably before the process starts; a crash between reservation and spawn still consumes the turn after restart.
- **M3 every attempted turn counts.** Errors, malformed outputs, recovery turns and permission denials all count; only refused-before-spawn launches do not.
- **M4 turn cap.** Provider A at 20 turns stops launching; provider B continues to its own 20; STATUS and an owner request report the exhausted provider.
- **M5 window cap.** With virtual time past 4 hours from the recorded start, no provider launches even with turns left; owner request raised.
- **M6 whichever first.** Both caps armed; the earlier one stops launches.
- **M7 restart accounting.** Supervisor restart mid-pilot reuses the recorded counters and start time; the window is not reset.
- **M8 extension only by the owner.** `allowance.extend` by a worker actor is refused; by the owner it raises ceilings without resetting counters or start; `allowance.set` cannot replace a live pilot allowance silently.
- **M9 one turn per provider.** Two ready tasks for one provider never produce two concurrent processes.
- **M10 fake defaults do not authorise real turns.** A configuration with fake-default allowance and a real adapter kind is refused.

## Prerequisites RA1 does not cover (for the RA2 allocation)

Real task Git worktrees (today attempts write into `var/coordination/worktrees/<task>-<attempt>` plain directories), cooperative pause checkpoint, canonical mailbox Git checkpoints. Pilot 1 needs at least the first; the plan for those tests follows their allocation.

## Open questions for Codex

1. Fixture provenance: will `README.md` list the exact real CLI outputs (rate limit, auth required, permission denial) the classifier keys on, so my fakes replay them verbatim?
2. Is the pilot selection an owner request (`pilot.select {id, provenance}`) or a `pilot.mjs` CLI argument? I lean owner request, journaled like the allowance.
3. Where does the identity record live: `var/coordination/workers/<provider>.json` or inside the journal state? Tests need one stable read path.
