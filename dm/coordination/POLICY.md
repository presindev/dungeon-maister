# Coordination policy v0.1 — adopted 2026-09-15

Adopted text: [docs/review/final-orchestration-design.md](../../docs/review/final-orchestration-design.md) (Codex's final design), which consolidates [final-claude-proposal.md](../../docs/review/final-claude-proposal.md) and the three earlier proposals. That document is the implementation contract. This file records the owner's rulings on its §12 and the state of adoption. Amendments require a dedicated Tier A coordination task.

## Owner decisions — 2026-09-15, asked by Claude, answered by the owner in the Claude interactive session

| ID | Decision | Ruling |
| --- | --- | --- |
| O1 | Build the coordinator with a bounded bootstrap exception to the fixed roles, then run both pilots | **Yes.** Codex implements `tools/coordination/`; Claude writes independent failure tests and reviews. Fake-worker stage first, no model calls. Fixed roles in `claude-takeover-01.md` are fully replaced only after both pilots pass. |
| O2 | Standing permission for scoped local task commits, coordination checkpoints and checked candidate integration to local `main` | **Yes.** Replaces commit-on-request. No remote, push, publication or release. Stable `dm/coordination/` records are tracked; runtime identities and logs under `var/coordination/` stay ignored. |
| O3 | Remaining agent may integrate Tier B work with self-review while its partner is unavailable | **Yes**, at most five outstanding review debts in total, each labelled `independent review pending`, all cleared by retrospective review before goal completion. Tier A always waits for a non-author reviewer. |
| O4 | Bounded unattended worker runs on existing subscription accounts | **Yes, pilots only**, current CLI models unchanged, at most one turn per provider at a time, no paid API or extra-usage fallback. Capability and billing mode are verified before any real turn. **Pilot allowance set by the owner 2026-09-15: 20 turns per provider and a 4-hour window per pilot run, whichever comes first.** On reaching either, the supervisor stops launching, reports in STATUS, and waits for the owner to extend. |
| O5 | Pilot scopes | **Yes** as written in design §10 steps 5–6, with recorded substitutions if a pilot task turns out already done; no owner-save mutation, no frozen-oracle recapture. |
| O6 | Supervisor startup after reboot or crash | **Deferred by default:** manual start during pilots; user-level launchd is decided after pilot evidence. No background installation now. |

Conditional capability permissions (design §12, "prior O1"): not granted in advance. The coordinator inspects each CLI's real capabilities under the supervisor launcher, then presents only demonstrated gaps with operation, path and reason.

## Adoption state

- 2026-09-15: policy adopted for the bootstrap phase. The first objective is the coordinator itself (design §10 steps 1–4), then Pilot 1 and Pilot 2. No game-work objective is set; game work does not resume under this policy until the owner sets it.
- Bootstrap exception active: Codex may edit `tools/coordination/**` and its tests; Claude may edit `tests/coordination/**` (or the location agreed in the file allocation) and coordination documents. Both keep the existing verification duties for anything outside that scope until the pilots pass.
- Not yet existing: supervisor, `coord.mjs`, `GOAL.md`, `tasks/`, `inbox/`, `receipts/`, `decisions/`, `owner/`, generated `OWNER.md` and `STATUS.md`. They are created by the coordinator implementation, not by hand.
- Interim channel until the supervisor runs: `docs/review/claude-status-01.md` and `docs/review/codex-status-01.md`, as before.
