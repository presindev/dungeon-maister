# LLM provider spike — measurements

Date: 2026-12-28. Machine: Mac mini, Apple M4 Pro, 24 GB. Claude Code CLI 2.1.358 (subscription login, no API
key). Ollama 0.32.9. Code: [`engine/src/Dm.Core/Llm`](../../engine/src/Dm.Core/Llm/README.md). Routing
defaults: [`dm/models.json`](../../dm/models.json).

This answers the three open measurements in [dm-architecture.md §3.7](dm-architecture.md) and the local-model
questions in §3.8. All numbers are single runs or small samples on one afternoon; treat them as orders of
magnitude. **Quality was not measured**: nothing here says which model writes the better turn.

## Summary

1. **Latency through the CLI is output tokens, and most output tokens are hidden thinking.** A turn plan
   takes 10–25 s at default effort on any Claude model. `--effort low` brings it to 8–14 s.
2. **Process start is cheap.** About 0.15 s before the request leaves and 0.65 s of shutdown after the answer.
   The provider returns at the result line, so the shutdown is not paid. A long-lived process is not needed.
3. **`--json-schema` works with streaming.** The structured answer arrives as `input_json_delta` fragments,
   so the narration can be shown while the rest of the plan is written. First fragment comes after thinking
   ends: 1.5–7 s at low effort.
4. **Prompt caching works** for a custom system prompt (cache-read tokens are non-zero on the second call).
   It made no measurable difference to latency.
5. **Thinking cannot be reliably turned off.** `MAX_THINKING_TOKENS=0` gave Haiku a first token in under
   1.6 s in 4 of 6 calls, but only without a native schema, and not on Sonnet.
6. **The local fallback DM is slow**: 26–33 s per turn on `qwen3:14b` with a warm prefix, 60 s cold.
   Local models are good at short NPC lines (about 1 s) and reliable at schema-constrained output.
7. **Only one local chat model fits in memory** next to the game (12 GB each at a 16k context).

## Test prompt

One DM-style prompt for every run: a system prompt of rules plus a 60-entry gazetteer (17.2k characters), a
context packet of scene JSON plus a player utterance (4.1k characters), and a moderately nested turn-plan
schema (narration, stakes, checks[], npc_reactions[], calls[] with a nested args object, mood enum).

It came out larger than the target of 3k + 1.5k tokens: Claude counted **9.6k input tokens** (7.15k in the
stable part, 2.4k in the packet; the count includes the CLI's structured-output tool). Ollama counted 5.2–5.5k.
The "long" answer (230–260-word narration) is 950–1,100 visible output tokens; the "short" answer
(80–90-word narration) is 600–750. Both are above the 400-token target, so real turns with a tighter plan
should be somewhat faster than the tables.

Invocation, from an empty directory outside the repository, with `ANTHROPIC_*` and `CLAUDE*` variables removed:

```
claude -p --model <m> --system-prompt-file system.txt --tools "" --setting-sources "" --strict-mcp-config
       --disable-slash-commands --no-session-persistence --json-schema '<schema>' --output-format json   (packet on stdin)
```

About 50 Claude calls were made in total, including five from the live tests.

## Claude

### Whole-answer latency (native schema, not streamed)

Wall = process start to process exit. Out = output tokens including thinking.

| Model | Effort | Run | Wall s | Out tokens | Thinking tokens | Cache read / written |
| --- | --- | --- | --- | --- | --- | --- |
| haiku | default | cold | 18.6 | 3,599 | 2,546 | 0 / 9,648 |
| haiku | default | identical prompt again | 20.7 | 4,310 | 3,417 | 9,648 / 0 |
| haiku | default | same system, new packet | 22.0 | 5,335 | 4,412 | 7,151 / 2,439 |
| haiku | low | same system, new packet | 11.2 | 2,092 | 1,225 | 7,151 / 2,470 |
| sonnet | default | cold | 18.7 | 2,496 | 1,368 | 0 / 9,626 |
| sonnet | default | identical prompt again | 15.2 | 1,917 | 777 | 9,626 / 0 |
| sonnet | default | same system, new packet | 23.8 | 3,388 | 2,320 | 7,150 / 2,418 |
| sonnet | low | same system, new packet | 12.4 | 1,549 | 493 | 7,150 / 2,449 |
| sonnet | high | same system, new packet | 27.0 | 3,585 | 2,575 | 9,210 / 389 |
| opus | default | cold | 18.7 | 2,008 | 1,048 | 0 / 9,622 |
| opus | default | identical prompt again | 19.2 | 2,049 | 1,053 | 9,622 / 0 |
| opus | low | same system, new packet | 11.5 | 1,136 | 0 | 7,150 / 2,414 |

Short answer (80–90-word narration), same system, new packet:

| Model | Effort | Wall s | Out tokens | Thinking tokens |
| --- | --- | --- | --- | --- |
| haiku | low | 10.4 | 2,110 | 1,511 |
| sonnet | low | 10.1 | 1,284 | 543 |
| sonnet | medium | 15.1 | 1,952 | 1,244 |
| opus | low | 13.9 | 1,486 | 861 |

Readings:

- Generation speed was about 200–215 tokens/s for Haiku, 135 for Sonnet, 110 for Opus. Wall time is roughly
  1 s plus output tokens divided by that rate.
- Haiku is not the fast option at the same effort: it thinks more than Sonnet or Opus, which cancels its speed.
- Effort is the main control. Sonnet: low 12 s, default 15–24 s, high 27 s on the same job.
- Opus at low effort (8–14 s) is in the same latency range as Sonnet at low effort (10–16 s). Latency does not
  decide between them; an eval and the subscription quota should.
- Run-to-run variance is large because the amount of thinking varies (Sonnet default: 777 to 2,320 tokens).

### Process overhead

| Measure | Value |
| --- | --- |
| Wall minus the CLI's own `duration_ms`, across runs | 0.55–0.85 s |
| Trivial call ("reply OK"), Haiku, no schema | wall 1.5–1.6 s; `duration_ms` 0.67–0.88 s; `duration_api_ms` 0.49–0.62 s |
| Spawn → CLI init event | 0.11–0.19 s |
| Spawn → first API stream event | about 0.9 s |
| Result line → process exit | about 0.65 s |
| Small NPC answer through `ClaudeCliModel` (returns at the result line) | 1.2–1.7 s wall, of which 0.9–1.3 s is the API |

So the overhead splits into ~0.15 s of start-up and ~0.65 s of shutdown. `ClaudeCliModel` reads stream-json
and returns when the `result` line arrives, which removes the shutdown from the player's wait.

### Prompt cache

Cache reads appear on the second call with the same system prompt, both for an identical prompt (all 9.6k
tokens read) and for a new packet (7.15k read, 2.4k written). The system prompt and the user packet are cached
as separate segments, so the stable → volatile ordering works as intended. Entries are written with a 1-hour
lifetime (`ephemeral_1h_input_tokens`).

Latency effect: none visible. Cold and warm calls differ by less than the thinking variance (Opus: 18.7 s
cold, 19.2 s warm). Caching matters for the subscription's usage accounting, not for response time. Changing
the tool set changes the cache key: a call without `--json-schema` did not reuse the entry written by a call
with it.

### Streaming with `--json-schema`

`--output-format stream-json --include-partial-messages --verbose` works together with `--json-schema`. The
CLI exposes the schema as a `StructuredOutput` tool; the answer streams as `content_block_delta` events with
`input_json_delta.partial_json` fragments, and the final `result` event still carries `structured_output`.
Thinking streams first as empty `thinking_delta` updates.

| Model | Effort | Answer | First JSON fragment s | Complete s | Thinking tokens |
| --- | --- | --- | --- | --- | --- |
| sonnet | low | long | 7.2 | 15.6 | 879 |
| sonnet | low | short | 6.0 | 10.7 | 532 |
| opus | low | short | 1.55 | 8.3 | 0 |
| haiku | low | long | 14.7 | 18.4 | 2,842 |
| sonnet | default | long | 8.4 | 15.9 | 955 |
| sonnet | default | short | 8.9–10.6 | 13.6–14.9 | 1,032–1,323 |
| opus | default | long | 17.1 | 23.1 | 1,556 |
| opus | default | short | 10.0 | 15.8 | 1,044 |
| haiku | default | long | 21.5 | 25.0 | 4,315 |
| haiku | default | short | 7.1 | 10.3 | 1,017 |

The default-effort rows were run with `MAX_THINKING_TOKENS=0` set, which had no effect with a native schema
(see the next section). Time to first fragment is the thinking time. Once the document starts it arrives in 3–8 s. With `narration`
first in the schema, `PartialJson.ReadStringField` shows it growing. The delimited-format fallback proposed in
§3.7 is not needed.

Without a schema, text streams as `text_delta` (Sonnet low: first text 5.5 s, complete 11.6 s). Asking for JSON
in the prompt instead of `--json-schema` produced valid, unfenced, schema-conforming JSON in 5 of 5 samples
(Haiku and Sonnet).

### Turning thinking off

| Setup | Calls with zero thinking | First token s | Complete s |
| --- | --- | --- | --- |
| Haiku, low, schema in prompt, `MAX_THINKING_TOKENS=0` | 4 of 6 | 0.8–1.6 (others 5.5, 9.2) | 5.7–7.6 |
| Haiku, low, schema in prompt, no variable (control) | 0 of 1 | 9.2 | 13.0 |
| Haiku, native schema, `MAX_THINKING_TOKENS=0` | 0 of 3 | 7.1–21.5 | 10.3–25.0 |
| Haiku, native schema, `--settings '{"alwaysThinkingEnabled":false}'` | 0 of 1 | 14.1 | 17.7 |
| Sonnet, low, schema in prompt, `MAX_THINKING_TOKENS=0` | 0 of 1 | 8.0 | 14.5 |
| Sonnet / Opus, native schema, `MAX_THINKING_TOKENS=0` | 0 of 5 | 8.4–17.1 | 13.6–23.1 |
| Opus, low, native schema, no variable | 2 of 3 | 1.55 when it did not think | 8.3–13.9 |

The variable is not a switch. It appears to help Haiku when the schema is in the prompt, and the sample is too
small to say more. The fast path is exposed as `thinking: false` + `schema_mode: "prompt"` on a route step; the
engine validator does the schema check.

Small prompts do not trigger thinking at all: the live NPC-bark tests on Haiku and Sonnet (about 1k input
tokens, native schema, low effort) used zero thinking tokens and returned in 1.2–1.7 s.

### Long-lived process (`--input-format stream-json`)

It works. The process starts, prints nothing, and waits; each JSON line on stdin is a user turn and produces
a normal event stream and `result`. Haiku, low, schema in prompt, `MAX_THINKING_TOKENS=0`:

| Turn | First text s | Complete s | Thinking | Cache read |
| --- | --- | --- | --- | --- |
| 1 | 9.15 | 12.0 | 1,462 | 9,267 |
| 2 | 1.04 | 5.5 | 0 | 9,267 |
| 3 | 1.28 | 6.0 | 0 | 13,971 |

Compared with one process per call in the same configuration (first text 0.8–1.6 s, complete 5.7–7.6 s wall,
of which 0.65 s is avoidable shutdown), the warm process saves a few tenths of a second.

It is not used, because it is one conversation: every turn carries the previous packets and answers (cache
reads grew from 9.3k to 14k tokens in three turns), which breaks the stateless-packet design and grows without
bound. If the last 0.15 s ever matters, pre-starting a single-use process (spawn it while the player types,
send the packet when ready) keeps calls independent.

### Errors observed

| Situation | What the CLI returns | Classified as |
| --- | --- | --- |
| No login (empty `CLAUDE_CONFIG_DIR`) | exit 1; `is_error: true`, `result: "Not logged in · Please run /login"`; 0.3 s | `NotLoggedIn` |
| Unknown model | exit 1; `is_error: true`, `api_error_status: 404`, "There's an issue with the selected model…"; 0.75 s | `ModelMissing` |
| 400 ms timeout | process tree killed after 0.44 s | `Timeout` |
| CLI missing | process cannot start | `NotInstalled` |

A **usage limit or rate limit was not reached**, so that shape is unverified. Classification uses HTTP 429/529,
message patterns ("usage limit", "rate limit", "hit your limit", "overloaded") and the stream's
`rate_limit_event`, whose `status` was `allowed` in every run and which carries `resetsAt`, the limit type and
utilisation per window. When the status is not `allowed`, the reset time becomes the cooldown. Check this
against the first real limit.

Every init event reported `apiKeySource: "none"`.

## Ollama

All with `think:false`, `num_ctx` 16384, `keep_alive` 10 m, the same prompt and schema passed as `format`.
All three models accepted `think:false`.

| | qwen3:14b | gemma3:12b | phi4:14b |
| --- | --- | --- | --- |
| Load time (cold) | 7.3 s | 7.5 s | 7.0 s |
| Memory at 16k context (`ollama ps`) | 12 GB | 8.9 GB | 12 GB |
| Prompt evaluation, cold, ~5.4k tokens | 30.1 s | 24.5 s | 31.0 s |
| Prompt evaluation, same system, new packet | 7.4–8.1 s | 24.6–25.6 s | 7.7–7.8 s |
| Prompt evaluation, identical prompt | 0.05 s | 0.08 s | not run |
| Generation speed | 22 tokens/s | 25 tokens/s | 21 tokens/s |
| DM turn, cold (load + prompt + answer) | 59 s (480 tokens out) | 44 s (292) | 72 s (726) |
| DM turn, warm, new packet | 26–33 s (414–527) | 43–45 s (469–505) | 41–42 s (708–726) |
| First streamed token, warm, new packet | 8.2 s | 24.9 s | 7.8 s |
| Structured output, 10 tries, ~1.4k-token prompt | 10 / 10 valid | 9 / 10 valid | 10 / 10 valid |
| Time per structured try | 8.9–16.6 s | 8.4–17.5 s | 13.5–21.3 s |
| NPC bark (≤ 60 tokens), total | 0.75–1.6 s | 1.55–2.6 s | 0.7–2.2 s |
| NPC bark, first token | 0.27–0.65 s | 0.78–1.3 s | 0.25–0.67 s |

Readings:

- **Structured output is reliable.** 29 of 30 answers parsed and matched the schema (types, required, enums,
  no extra properties), including one Spanish utterance. The gemma3 failure was an answer cut off in the middle
  of a string, not a wrong shape; `OllamaModel` reports that as a schema failure with a truncation note, and the
  repair loop handles it.
- **gemma3 does not reuse a partly matching prompt.** It re-evaluated all 5.4k tokens (25 s) whenever the
  packet changed and only skipped evaluation for an identical prompt. qwen3 and phi4 reuse the common prefix
  (about 8 s for the changed part). For anything with a long stable prefix gemma3 is the wrong model.
- **qwen3:14b is the best single local model here**: prefix reuse, 10/10 structured, the shortest turn and the
  fastest first bark token. Through `OllamaModel` a streamed bark took 1.0 s with the first token at 0.13 s.
- **Two chat models do not fit.** Each takes 9–12 GB at a 16k context on a 24 GB machine that also runs the
  game. Alternating between two means a 7 s reload each time. The default routing therefore uses qwen3:14b for
  every local role, including minor NPCs, instead of gemma3:12b as §3.8 proposed. gemma3's barks read a
  little more colourful in this small sample; that was not measured.
- The default Ollama context would have truncated the prompt. `num_ctx` must be set, and kept constant per model.

### Embeddings

| | bge-m3 (1024-d) | nomic-embed-text (768-d) |
| --- | --- | --- |
| First call after load | 1.2 s | 0.4 s |
| One short text | 113–121 ms | 17–18 ms |
| 64 short texts in one request | 0.92 s | 0.34 s |
| 256 short texts in one request | 1.9–2.0 s (about 130 texts/s) | 0.68–0.70 s (about 370 texts/s) |

Texts were facts of roughly 25 tokens. bge-m3 is fast enough to embed facts as they are written and to
re-embed a whole campaign in seconds. It stays the default because it is multilingual; a live test confirmed
that a Spanish paraphrase scores closer than an unrelated English fact. It takes about 0.7 GB.

## Recommended routing

As written in [`dm/models.json`](../../dm/models.json):

| Role | Chain | Expected latency |
| --- | --- | --- |
| `dm_turn` | claude sonnet, low effort, native schema, streamed → claude haiku, low, thinking off, schema in prompt → ollama qwen3:14b | Sonnet: first narration text 6–7 s, complete 10–16 s. Local stand-in: first text ~8 s, complete 26–33 s (60 s if the model must load). |
| `dm_fast` | claude haiku, low, thinking off, schema in prompt → ollama qwen3:14b | First text usually 0.8–1.6 s, complete 6–8 s for a 1,000-token answer; about 1.2 s for a short answer. One call in three still thinks and takes 5–9 s to start. |
| `bible` | claude opus, high effort → claude sonnet, high effort | Not measured for long outputs. Sonnet at high effort took 27 s on the turn prompt; expect minutes for a campaign bible. |
| `npc_minor` | ollama qwen3:14b → claude haiku, low, thinking off | Local: first word 0.1–0.6 s, whole line 0.7–1.6 s when loaded. Haiku: 1.2–1.7 s. |
| `summary`, `critic` | ollama qwen3:14b → claude haiku, low | 9–17 s for a 150–300-token structured result on a short prompt; add 8 s (warm prefix) to 30 s (cold) for a 5k-token prompt. Run in the background. |
| embeddings | ollama bge-m3 | 0.12 s per text, about 130 texts/s in batches. |

Notes for the design:

- A full turn is 10–16 s on Claude even at low effort. Streaming the narration is what makes that playable,
  so the turn-plan schema should put `narration` (and the stakes line) first.
- Keep the plan small. Every 100 output tokens cost about 0.75 s on Sonnet.
- `dm_fast` exists for moments where a 1-second start matters more than depth. Whether Haiku without thinking
  is good enough for which moments needs an eval.
- Sonnet versus Opus for `dm_turn` is open. Their latency at low effort is similar. Sonnet is the default
  because it draws less on the subscription limits; the model-quality experiment in PLAN §7 should decide.
- The Claude rate-limit cooldown is per model, so a limited Opus falls back to Sonnet for the bible, and a
  limited Sonnet tries Haiku before going local. If the limit is account-wide, each model costs one failed
  call (about 1 s) per cooldown period.
- Keep qwen3:14b loaded during play (`keep_alive` 30 m) so the fallback and the NPC lines do not pay the 7 s load.

## What did not work or is still unknown

- Thinking cannot be switched off reliably through the CLI (see above).
- Prompt caching gives no visible latency benefit.
- The CLI has no flag for maximum output tokens or temperature; `ClaudeCliModel` ignores both.
- The rate-limit and usage-limit error shape is unverified.
- The test prompt and answers were larger than the targets (about 2× on input, 1.5–2.5× on output).
- gemma3:12b cannot reuse a stable prefix when the packet changes.
- Model quality, Opus at high effort on a long generation, and behaviour under real rate limits were not measured.
