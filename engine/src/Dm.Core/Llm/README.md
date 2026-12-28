# Dm.Core.Llm — model provider layer

Everything the game needs to talk to a language model, and nothing about what it says. The engine builds
the prompt and validates the answer; this layer delivers one to the other, picks the provider, falls back
when a provider is unavailable, and records each call.

- **Claude** runs through the locally logged-in Claude Code CLI (`claude -p`) on the owner's subscription.
  No API key is used, and the code actively prevents one from being used.
- **Ollama** (`http://127.0.0.1:11434`) is the local fallback, the default for minor NPCs and background
  jobs, and the embedding server.
- Routing lives in [`dm/models.json`](../../../../dm/models.json). The measurements behind the defaults are
  in [`docs/research/llm-provider-spike.md`](../../../../docs/research/llm-provider-spike.md).

## Quick start

```csharp
using Dm.Core.Llm;

var config = ModelRoutingConfig.Load("dm/models.json");
var log = new InMemoryCallLog();                      // the host supplies its own ICallLogSink
var router = ModelRouter.CreateDefault(config, log);  // Claude CLI + Ollama
IEmbedder embedder = ModelRouter.CreateEmbedder(config);

var request = new ModelRequest
{
    Role = "dm_turn",                       // selects the provider chain
    System = dmSystemPrompt,                // stable
    StablePrefix = [dmModules, bibleDigest],// stable, most stable first
    User = contextPacket,                   // volatile, changes every turn
    JsonSchema = turnPlanSchema,            // optional
};

// 1. Typed answer with bounded repair
var plan = await router.CompleteStructuredAsync<TurnPlan>(request, p => engine.Validate(p), maxRepairs: 2, ct);
if (plan.Ok) Use(plan.Value!); else Show(plan.Error, plan.History);
if (plan.FromFallback) ui.Show("The DM is resting — a local stand-in is narrating.");

// 2. Streaming: show the narration while the rest of the plan is still being written
var json = new StringBuilder();
await foreach (var chunk in router.StreamAsync(request, ct))
{
    if (chunk.FromFallback) ui.Show("The DM is resting — a local stand-in is narrating.");
    if (chunk.TextDelta is { } delta)
    {
        json.Append(delta);
        ui.SetNarration(PartialJson.ReadStringField(json.ToString(), "narration") ?? "");
    }
    if (chunk.Final is { } final) Commit(final);   // final.Structured is the schema-checked document
}

float[][] vectors = await embedder.EmbedAsync(["fact one", "fact two"], ct);
```

## Types

| Type | Purpose |
| --- | --- |
| `IChatModel` | `CompleteAsync(ModelRequest, ct)` and `StreamAsync(ModelRequest, ct)`. Provider failures come back as a `ModelResponse` with `ErrorKind`; only cancellation throws. |
| `ModelRequest` | One stateless call: `Role`, `System`, `StablePrefix`, `User`, `JsonSchema`, `MaxOutputTokens`, `Temperature`, `Effort`, `Thinking`, `SchemaMode`, `Model`, `Timeout`. |
| `ModelResponse` | `Text`, `Structured`, `Usage` (input, output, cache read, cache creation, thinking), `Latency`, `ProviderLatency`, `TimeToFirstToken`, `Provider`, `Model`, `FromFallback`, `ErrorKind`, `Error`, `RetryAt`, `Attempts`. |
| `ModelChunk` | `TextDelta` pieces, then exactly one chunk with `Final`. |
| `IEmbedder` | `EmbedAsync(texts, ct)` → one `float[]` per text. Throws `ModelCallException` with an `ErrorKind`. |
| `ClaudeCliModel` | The Claude CLI provider (`"claude"`). Disposable: owns a private temp directory. |
| `OllamaModel`, `OllamaEmbedder` | The Ollama provider (`"ollama"`) and embedder (default `bge-m3`, 1024 dimensions). |
| `ScriptedModel` | Queue- or handler-driven answers; records requests. For tests, replay and offline play. |
| `ModelRouter` | Role → provider chain, fallback, cooldown circuit breaker, call log. Itself an `IChatModel`. |
| `StructuredRepair.CompleteStructuredAsync<T>` | Extension on any `IChatModel`: typed value, semantic validation, bounded repair. |
| `JsonSchemaValidator`, `JsonExtractor`, `PartialJson` | Schema subset check; first balanced JSON object in text; a string field of a JSON document still being streamed. |
| `ICallLogSink`, `ModelCallRecord` | The call log. `InMemoryCallLog`, `NullCallLog`, and `LoggedChatModel` for a provider used without a router. |
| `IProcessRunner`, `SystemProcessRunner` | Child-process seam; injected into `ClaudeCliModel` in tests. |

## Request conventions

- **Stateless.** Send the full context every time. No provider keeps a conversation.
- **Stable first.** `System`, then `StablePrefix` blocks, then `User`. Providers send `System` + prefix as the
  system prompt, byte for byte (`ModelRequest.ComposeSystem()`), and `User` as the single user message.
  Claude's prompt cache then reads the system part back on later turns (measured: about 7,150 of 9,600 input
  tokens were cache reads when only the user packet changed). Keep timestamps, random IDs and unordered JSON
  out of the prefix.
- **Schema.** `JsonSchema` is JSON Schema text. Put the field you want to show first (e.g. `narration`) at
  the top of `properties`; models write properties in schema order, which is what makes streaming useful.
  `SchemaMode.Auto`/`Native` uses the provider's enforcement (Claude `--json-schema`, Ollama `format`).
  `SchemaMode.Prompt` appends the schema to the user packet and relies on the engine-side validator.
  Every structured answer is checked by `JsonSchemaValidator` whatever the mode.
- **Claude ignores `MaxOutputTokens` and `Temperature`** (the CLI has no flags for them). Ask for a length in
  the prompt. Ollama honours both.
- **`Effort`** (Claude): `low`, `medium`, `high`, `xhigh`, `max`. It is the main latency control.
- **`Thinking = false`**: Ollama sends `think:false` (also the default). Claude sets `MAX_THINKING_TOKENS=0`,
  which was only observed to work for Haiku in `SchemaMode.Prompt`; Sonnet and Opus still think, and so does
  Haiku with a native schema.

## Errors

`ModelErrorKind`: `NotInstalled`, `NotLoggedIn`, `RateLimited` (also usage limit and overload), `Timeout`,
`SchemaFailure`, `Unavailable` (server down, network, 5xx), `ModelMissing`, `Other`.

A `SchemaFailure` response keeps `Text`, so a repair prompt can quote the rejected answer.

## ClaudeCliModel

Each call starts one child process:

```
claude -p --model <m> --system-prompt-file <private file> --tools "" --setting-sources ""
       --strict-mcp-config --disable-slash-commands --no-session-persistence
       --output-format stream-json --include-partial-messages --verbose
       [--effort <e>] [--json-schema <schema>]
```

- Started with `ProcessStartInfo.ArgumentList`; no shell and no string concatenation. The user packet goes
  through **stdin**, never argv.
- The system prompt is written to a file in a per-process `0700` temp directory and deleted after the call;
  the directory is removed on `Dispose` and at process exit.
- The working directory is an empty folder inside that temp directory. The call is refused if any ancestor
  holds `.git`, `CLAUDE.md`, `AGENTS.md` or `.claude`, so repository instructions cannot reach the DM.
- The child's environment is the parent's **minus** every `ANTHROPIC_*` variable, every `CLAUDE*` variable
  except `CLAUDE_CONFIG_DIR` and `CLAUDE_CODE_OAUTH_TOKEN`, `AWS_BEARER_TOKEN*` and `MAX_THINKING_TOKENS`.
- The CLI's init event reports `apiKeySource`. Anything other than `none` kills the process and fails the
  call. The kill is best effort: the first request may already have left.
- Timeout or cancellation kills the whole process tree. stderr is captured into the error message.
- The response is returned as soon as the `result` line arrives; the CLI takes another ~0.6 s to exit and
  is left to do so in the background.
- With a native schema the CLI answers through a `StructuredOutput` tool call. Its `input_json_delta` events
  are the stream, so `TextDelta` carries fragments of the JSON document. Without a native schema `TextDelta`
  carries text. Thinking is never surfaced.
- CLI path: `ClaudeCliOptions.CliPath`, else the first `claude` on `PATH`, else `~/.local/bin/claude`,
  `~/.claude/local/claude`, `/opt/homebrew/bin/claude`, `/usr/local/bin/claude`.

## OllamaModel

- `POST /api/chat` with `format` = the schema, `think` = false, `keep_alive`, `options.num_ctx`,
  `options.num_predict`, optional `options.temperature`.
- **`num_ctx` matters.** Ollama's default context is smaller than a DM packet and truncates silently. The
  default here is 16384. Use one value per model: a different value reloads the model (about 7 s).
- A model that rejects the `think` field is retried once without it and remembered.
- Connection refused → `Unavailable` (message says to run `ollama serve`); HTTP 404 → `ModelMissing`.
- Give the `HttpClient` an infinite timeout; each request carries its own (`ModelRouter.CreateDefault` does this).

## ModelRouter

`dm/models.json` maps each role to an ordered list of steps. A step names a provider and model and may set
`effort`, `thinking`, `schema_mode`, `timeout_s`, `max_output_tokens`, `temperature`; those override the
request for that step only. A role without an entry uses `default_role`.

Fallback rules:

- An availability failure moves on to the next step. The answer has `FromFallback = true` and `Attempts`
  lists what failed or was skipped.
- A `SchemaFailure` is returned as is, with no fallback and no cooldown. Repair it with
  `CompleteStructuredAsync`.
- When streaming, fallback only happens before any text was emitted.
- Cancellation always throws.

Cooldowns (`breaker` in the config, seconds):

| Failure | Scope | Default |
| --- | --- | --- |
| `RateLimited` | provider:model | 300, or the provider's reset time (capped at 6 h) |
| `NotLoggedIn` | whole provider | 300 |
| `NotInstalled` | whole provider | 600 |
| `Unavailable` | whole provider | 30 |
| `ModelMissing` | provider:model | 600 |
| `Timeout` | provider:model | 60, after 2 consecutive timeouts |

Rate limits are tracked per model so that a limited Opus can still fall back to Sonnet. A success clears the
provider's cooldowns. `OpenBreakers()` tells the UI what is resting and until when; `ResetBreakers()` clears
everything (for example after the player logs in again).

## Repair loop

`CompleteStructuredAsync<T>(request, validate, maxRepairs = 2, ct)`:

1. Calls the model.
2. Takes `Structured`, or extracts the first JSON object from the text.
3. Deserialises to `T` with `Dm.Core.Common.Json.Options` (snake_case).
4. Runs `validate`, which returns a list of problems (empty = fine).
5. On problems, calls again with the original user packet plus the rejected answer and the problem list.
   The system prompt and prefix are unchanged, so the cache still applies.

It returns `StructuredResult<T>` with `Ok`, `Value`, `History` (every attempt and its problems), `Repairs`,
`FromFallback` and `Error`. Availability failures end the loop immediately.

## JSON Schema subset

Enforced: `type` (name or list), `properties`, `required`, `additionalProperties` (boolean or schema),
`enum`, `const`, `items`, `minItems`, `maxItems`, `minimum`, `maximum`, `minLength`, `maxLength`.
`JsonSchemaValidator.UnsupportedKeywords(schema)` lists anything else (`pattern`, `oneOf`, `$ref`, ...), which
is **not** enforced. Check your schemas with it in a unit test.

## Call log

Every provider attempt made by the router appends a `ModelCallRecord`: time, role, provider, model, latency,
provider latency, time to first token, tokens (input, output, cache read, cache creation), ok / error kind /
error message, `PromptHash` (SHA-256 of system + prefix + user + schema), `PrefixHash` (system + prefix only),
`FromFallback`, `Streamed`, `Structured`. Prompt and answer text are never recorded. Two turns with the same
`PrefixHash` should show cache reads on the second.

## Tests

`dotnet test engine/Dm.sln` runs the unit tests offline with a fake process runner and a fake HTTP handler.
Live tests are opt-in:

```sh
DM_LIVE_LLM=1 dotnet test engine/Dm.sln --filter LiveLlm
```

One live run makes five small Claude calls on the subscription and a few local Ollama calls.

## Not built

- A long-lived Claude process (`--input-format stream-json`). It works and saves about 0.5 s per turn, but it
  is one growing conversation, which breaks stateless calls. See the spike document.
- Tool calling. The DM proposes tool calls inside its JSON plan; the engine executes them.
- A persistent call-log sink. The host provides one.
