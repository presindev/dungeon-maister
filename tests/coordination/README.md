# Coordinator acceptance tests (Claude-owned)

Independent acceptance suite for the supervisor in `tools/coordination/` (Codex-owned). Scenarios come from
`docs/review/coordination-test-plan-01.md`; the interface they bind to is `tools/coordination/README.md`.

Run: `node --test tests/coordination/*.test.mjs`

Rules

- Dependency-free Node ESM. No package.json or tsconfig edits from this directory.
- Every test creates a unique temporary root with `fs.mkdtemp` and removes it afterwards. Nothing writes to `var/`,
  to owner saves or to the real `dm/coordination/`.
- Tests assert observable protocol behaviour (journal, projections, worker states, launches, Git heads), never
  implementation internals.
- Fakes are executable worker scripts launched through the real adapter path, so process handling is exercised.
- Virtual time only. A test that needs real timers is a test bug.

## Scenario spec (`scenarios/*.json`)

```jsonc
{
  "id": "A1",
  "title": "concurrent claim yields one attempt",
  "goal": { "id": "G1", "criteria": ["c1", "c2"] },
  "tasks": [ { "id": "T1", "tier": "B", "deps": [] } ],
  "workers": {
    "codex":  { "turns": [ { "outcome": "completed", "steps": [ { "op": "lock", "data": { "resources": ["unity"] } } ],
                             "result": { "status": "yielded", "next_action": "implement" } } ], "repeatLast": true },
    "claude": { "turns": [ { "outcome": "completed", "result": { "status": "yielded", "next_action": "implement" } } ] }
  },
  "faults": [],                       // e.g. [{ "at": "journal.append", "onCall": 1 }]
  "processes": {},                    // e.g. { "codex": "unknown" } for D-group
  "expect": { ... }                    // assertions live in the .test.mjs; this block is documentation
}
```

Turn outcomes the fake worker can produce: `completed`, `quota_limited` (optional `retryAfterMinutes`),
`permission_denied` (with `operation`), `malformed_result`, `transport_error`, `crashed`, `hang`.
`steps` are protocol calls the fake performs before emitting its envelope: each `{op, data}` becomes a request
envelope (attempt scope from `DM_COORD_CONTEXT`) sent through `node coord.mjs --root … --worker … request <file>`
with argument arrays, never a shell string. The scheduler assigns tasks before launching, so fakes do not claim.
`allowance` (turns per worker, window and minimum interval in minutes) is recorded by the harness through the
owner `allowance.set` request; the implementation never reads scenario JSON.

Two clocks: scheduling, cooldown, pacing and allowance windows use the injected virtual clock; subprocess
timeouts (`adapters.<w>.timeoutMs`) use real elapsed time, so `hang` scenarios keep `timeoutMs` short.
`writes` is an optional list of `{path, content}` written into the attempt worktree to simulate partial work.

## Fake worker contract (`fakes/worker.mjs`)

Invoked by the adapter under test as an executable. Reads:

- `DM_FAKE_SCENARIO` path to the scenario JSON
- `DM_FAKE_WORKER` `codex` | `claude`
- `DM_FAKE_TURN_FILE` path to a counter file the fake increments to pick its turn (one file per worker per root)
- `DM_COORD_ROOT` coordination root handed over by the supervisor
- `DM_COORD_CLI` path to `coord.mjs` (defaults to `tools/coordination/coord.mjs` relative to cwd)

Emits exactly one result envelope on stdout for `completed`; exits non-zero without envelope for `crashed`;
prints garbage for `malformed_result`; prints the provider-shaped limit/permission message for the classified
outcomes; sleeps until killed for `hang`. Exact provider message shapes are bound once Codex's README documents
what the adapters classify.

Injected `processStatus` answers prove state transitions; they do not prove that production descendant
processes were actually terminated. That is covered by the real `hang` timeouts (E9, D1, F3) only for the
supervisor-created process group.
