# First-slice scope and review boundary

The expert interview is pending. There are **zero approved rule facts**, no approved ontology and no populated rules graph. This implementation has not extracted SRD prose. The graph manual remains reference material; its full reading and required design notes precede any knowledge-system coding.

The enabled pack is `experimental-situation-v1`, not SRD 5.2.1. It is an original engineering fixture for authority boundaries, consequences and persistence. It must not be described as a legal D&D character build or a conformant D&D combat implementation. No class, spell, monster stat block or death procedure is advertised as supported.

| Feature ID | Authority / anchor | Handler | Dependencies | Tests | Review |
| --- | --- | --- | --- | --- | --- |
| platform.move | Product PLAN §4, §6 | `resolveAction:move` | walkable map, deterministic path | Movement interruption, 1,000-map suite | Engineering fixture |
| platform.interruption | Product PLAN §4 | `pause`, `resume` | event boundary, stable trigger ID | Queue, question, draft, restart cases | Engineering fixture |
| platform.save | Product PLAN §12 | `Store` | SQLite transactions, SHA-256 | Store suite | Engineering fixture |
| fixture.combat | Original fixture: d20 + 3 vs 11, d6 + 1; keeper d20 + 2 vs 11, d4 | `act:attack`, `enemyTurn` | seeded RNG, HP, range | Determinism, retaliation | **Not D&D; replace after K3** |
| fixture.diversion | Original local ruling: d20 + 2, threshold 10 | `acceptRuling` | audible room, stated stakes | Diversion, cancellation, proposal validation | **Not expert reviewed** |
| fixture.rope-stunt | Original local ruling: d20 + 2, threshold 10; fail loses 2 HP | `acceptRuling` | rope, existing frame, proximity | Stunt cases | **Not expert reviewed** |
| fixture.sluice | Original situation: spade + proximity opens water channel | `act:dig` | crate supplies, sluice | Grounding, language/control parity, ending | Original fiction |
| fixture.rescue | Original situation: proximity/rope frees ferryman | `act:rescue` | beam, witness | Rescue, bounded trust, callbacks | Original fiction |
| fixture.negotiation | Scripted response to aid, channel or inscription | `act:negotiate` | factual evidence | Peaceful bell objective | Scripted, not general social adjudication |

Machine-readable gates are in [gates.json](gates.json). They remain pending until an actual reviewer decision or spending authorization occurs. Passing builder-authored tests does not approve knowledge. Synthetic test cases must never be attributed to the expert or used as an invented held-out set.

Next evidence packet: record the expert response without altering its wording; split genuine questions before tuning; propose the dependency-closed supported scope and authority policy; read the full graph manual and draft the vocabulary. Do not populate or enable facts until the corresponding review gate is met.
