# Dungeon mAIster — current state

**Updated:** 2027-01-02. History before this date: `docs/archive/2026-09/` and git.

## Direction

Restarted on Godot 4.8 .NET (3D) with a new headless C# engine. Owner decisions are in [AGENTS.md](AGENTS.md).
The September Node/Canvas slice and the Unity migration are retired (in git history).

## Resume here (2027-01-02) — written for a session that starts with an empty context

Everything is committed and pushed (`main`); nothing is running. Engine: 2181 tests green, 8 live-model tests skipped.

**What the owner asked for (2027-01-01, AGENTS.md "Memory first").** A perfect memory for each game is the priority: the DM has everything in reach like a
Claude Code session, one file per character for what they learn, characters answer only from what the DM gives them, leaks and knowledge checked by a model and
not by word matching, the engine makes what the DM says true. He said slower answers are fine. The DM runs on the `claude` CLI (Claude Code's own engine, his
subscription), not the Agent SDK library; opencode/deepagents would need a paid key (not rechecked since December). Tests and simulated games: Opus or Sonnet,
never Fable. He runs `/loop keep improving the game...` and wants a plain-language report after each session: score table against the comparison, what
worked, what went wrong, what was changed, what runs now, weekly usage.

**Built for it on 2027-01-01/02 (all on by default; in tests switched off in `Director/Harness.cs`):**
- `TurnDirector.Files.cs`, task `dm/tasks/casefile.md`, role `casefile` (Sonnet): every 5 player turns and at each scene change a model writes, from the
  lines the engine says each character heard (`Utterance.Heard`), what that character took away (`Story.Files`), and what the telling settled about things,
  places and nameless people (`Story.AsTold`). Shown to the DM ("What the people here have learned so far", "As it was told", "Out of whose hearing") and to a
  character's own voice ("YOUR FILE"). Option `CharacterFiles`.
- `TurnDirector.Keeper.cs`, task `dm/tasks/keeper.md`, role `keeper` (Sonnet, about 2.5 s a turn): a second reader of every non-combat answer. Sends back a
  secret told in other words (`SECRET_LEAK`) or a character saying what they did not hear (`KNOWLEDGE_BOUNDARY`); a finding whose quote is not in the answer
  is dropped. It also judges the loose ends the DM claims to have settled: one merely mentioned stays open (`NOT_SETTLED`). Option `Keeper`.
  **The loose-end part and the charter rule "A thing stays the thing it was shown as" (engine weapon names) are tested with a scripted model only, never
  seen in a live session yet.**
- `Options.OneVoice`: every attempt is told by the ruling alone, no blind lead-in (it kept producing still pictures and lines the ruling repeated).
- A foe that has attacked in a fight is shown and can be targeted wherever it is (`Encounter` seat `GaveItselfAway`).

**Sessions with it (coherence/variety/agency/voice/fairness; one session each, so signs, not proof; all in `docs/research/dm-latency.md`, last sections):**
impostor `var/forge/loop-20.json`: 3/2/3/4/2 and 4/3/3/4/3 before, 3/3/4/4/4 with files, 3/3/4/4/3 with the second reader too (it caught the chief secret
told in other words). Sinister host `loop-19.json`: 3/3/4/4/4 before, 3/3/4/4/3 with files and reader, 4/3/4/4/4 with the settled-things record (3 minor
contradictions against 7). New two camps `loop-21.json` (`1798840695`): 3/3/4/4/4; a companion's pruning hook became the engine's greataxe, five threads
dropped because the DM itself marks loose ends "settled" when it has only mentioned them (hence the loose-end check above). No slip about who knows what
since the files exist. Variety is stuck at 3: the same beat told again (a collapse in seven steps, a thing searched twice, one question from three mouths).

Replay of `loop-21.json` (`1798885679`): 2/3/3/3/3, because "one voice" still showed the quick call's blind line on 12 turns (fixed after it: with `OneVoice` nothing written blind is shown; not yet seen live).

Third run (`1798886901`): 3/2/3/4/3, the fix confirmed (no blind line, no line-to-line contradiction), `NOT_SETTLED` ×10 and rightly. Left: a ruling a named person made evaporates (files hold what people learned, not what they themselves ruled or swore), events in another place are forgotten on return, the same stand-off and bargain replayed. Scores of the same seed move by a point between runs. Weekly usage 23 %.

Done after it (`f36d536` and the commit after): `ruled` lines in the files, "Left as it was in other places", and the second reader names secrets revealed on purpose that nothing earned (`SECRET_UNEARNED`; scripted test only). Impostor fifth run (`1798888227`): 3/3/4/4/3, the teacher handed over her secret unasked through `reveal_secret` (hence that check); a surety sword on file as a ruling was never returned.

Sixth impostor run (`1798889231`): 3/3/4/4/4; the unearned check let two reveals through (rule too lax, rewritten in `dm/tasks/keeper.md`: being asked is not enough). Weekly usage 24 % (cap 35 %): about ten sessions were spent since 2027-01-01 evening, so ration them.

Sinister host fourth run (`1798890312`): 3/3/4/4/4 with ONE minor contradiction (7 → 3 → 1 on that adventure); what holds coherence at 3 is repetition and a dropped bargain. Added after it: the second reader names a speech made again (`BEAT_REPEATED`, scripted test only) and a senseless hero perceives nothing. Weekly usage 25 %.

Two camps fourth run (`1798891499`): 3/3/4/3/3, 5 minor contradictions, three of them against a record the DM was shown (key in the hat, pruning hook). Added: the second reader checks the answer against the record (`RECORD_CONTRADICTED`; no test of its own, not yet seen live). `BEAT_REPEATED` has not fired live yet.

Two camps fifth run (`1798892504`): 3/3/4/4/4; `RECORD_CONTRADICTED` (the axe), `BEAT_REPEATED` ×2 and `NOT_SETTLED` all fired live and rightly. Left: the telling against the engine's own state (a prisoner elsewhere than where he was left, an item in other hands than the engine put it). Weekly usage 26 % of 35 %: few sessions left this week, make several changes per session.

Done after it (`e6a1af6`): the second reader is told where the named people are by the engine; `owes` lines in the files shown as "Owed now" for 10 turns (none filed yet live); charter rule that a won roll stands until used. New lost party `loop-22.json` (`1798894170`): 3/3/3/4/3; the checks fired eleven times and rightly, and what is left is outside their reach (fight narration against the engine's hit or miss; who holds what). **Coherence has stayed at 3 through twelve sessions of memory work: each check removes its kind of error and the judge finds the next kind.** Weekly usage 27 % of 35 %.

Added after it: a line of fight colour is read against what the dice did and dropped if it tells another result (`AgreesWithTheDiceAsync` in `TurnDirector.Keeper.cs`, `AGAINST_THE_DICE`; no test of its own, not seen live). The player's own fight turns (`combat_turn`) are still not read by the second reader.

Lost party replay (`1798895373`): 3/3/4/4/4; a fact on record was missed because recall goes by words ("the letter" against "the paper"); recall widened to the words of the text. Recall by meaning (a model picking the relevant settled lines) would be the real fix.

Done after it: the second reader gets the whole settled record (last 80 lines) and finds what bears on the answer by meaning; a defeat is told what the earlier defeats were (`Drama.DefeatsTold`); the engine's label of a nameless foe is marked as a label. None seen live yet.

Lost party third run (`1798896511`): 3/3/4/4/4; `SECRET_UNEARNED` ×2 live for the first time. The score sits at 3/3/4/4/4 on three adventures running. Recurring in three sessions: armed friendly people present do nothing in a fight and are forgotten after it; a hidden identity (one man who is also the masked master) told as two people.

Done after it: the DM is told which armed people are present and not in the fight (`StandingBy()` in `TurnDirector.cs`; friends with role `ally` already join through `FriendsWhoFight` in `GameSession.World.cs`). Not seen live. Weekly usage 28 % of 35 %.

Impostor seventh run (`1798897575`): 3/3/3/4/3; four major dropped threads (things announced that never arrive: a noon reading, a charge, a crisis left). Added: "two names, one body" in the charter and the second reader's task. **Weekly usage 29 % of 35 %: stop spending a session per change. Do several code steps, then one session; the owner's own play impression is the measurement still missing.**

Done after it, none seen live: the filing call keeps what was announced with a time or condition (`Story.Announced`, shown as "Announced and not yet come", marked OVERDUE after 10 turns, closed by the filing call's `came`); the DM can write into a file itself (`learned` in the plan → a `note` line; owner's wish); charter rule that a failed roll never tells the player what the character thinks. A malformed schema for the filing call was caught by the scripted test before it went live: after touching `FilingSchema` or `KeeperSchema`, run `LedgerTests`.

Two camps sixth run (`1798899370`): **2**/3/3/4/3: five major contradictions about things in hands around a fight (a stolen key still turns, a roped prisoner has a spear and a bow, a blow by an NPC told as the player's). Announced record: six good items, none closed (`came` never used: check the filing prompt shows the list and that closing works live). Added after it: the second reader is shown what each person here is armed with by the engine. **Weekly usage 30 % of 35 %: about four sessions left; keep at least two for the owner's own play.**

Two camps seventh run (`1798901235`): 3/3/3/4/3, no fight in it. Announced record works both ways (8 taken, 4 closed). **Weekly usage 31 % of 35 %: no more sessions by the loop this week except one to check a finished batch; the rest is the owner's.**

**Next, in this order:** (0) a bible person's weapon: the card says a drawknife, a short sword, an axe, and the stat block hands them a scimitar or a greatsword (three sessions). At spawn of a bible NPC, arm them with the weapon their card names (`GameSession.ArmWith`, `WeaponTold` in `GameSession.World.cs`; `armed_with` exists for spawned strangers); a guarantee given aloud ("no hand goes on him") is an announced item too and whoever gave it answers when it is broken; a stand-off or bargain already played twice must change (the second reader's `said_before` sees speeches, not situations);
(1) the telling of a fight against the engine: the second reader does not read `combat_turn` answers or the after-roll lines (`RunFlavourAsync`: its calls are not written to `turn_log`, so nothing shows whether the dice check ran; the check was never told who "you" is, fixed, and the line writer is told only the protagonist is "you"; log these calls next);
a companion taken into the party gets the stat block's weapons whatever the story says (a roped prisoner had a spear and a shortbow by the engine): for now the DM is shown what each companion fights with by the engine and told to show them freed or armed first; taking the attacks away until the story arms them would be the firmer fix. After-roll lines are now in `turn_log` as task `combat_flavour`; who holds which story item (`Predicates.HeldBy`) given to the second reader for every item the answer names; `StandingBy` and the second defeat still unseen; a person with a hidden second identity is marked on their card as one body; the second reader on `combat_turn` answers too, and who holds which item; the stricter unearned-secret check has not been seen to fire; a bargain whose one side was done becomes due for the other; hold the DM to conditions that have been met ("until she has stood on the scales": when met, the file line becomes a due item like a promise); (2) repetition, using the new records (what was
already searched or asked, with its result, is in `Story.AsTold` and the files); (3) let the DM write into a file itself (a `write_note`-like proposal);
(4) look-up tools on by default (`DM_TABLE=agent`, measured again now that there is a memory to look into); (5) hold the DM to open promises.

**How to run things.** `. tools/env.sh` first. Tests: build `engine/Dm.sln`, then `dotnet test engine/tests/Dm.Core.Tests --no-build --nologo --filter ...` in
four parallel parts (`FullyQualifiedName~Tests.Rules`; `~Tests.World.MapGeneratorTests`; `~Tests.World&FullyQualifiedName!~MapGeneratorTests`; the rest).
Judged session (about 15 min, about 1 % of the week, one at a time, in the background): `tools/judge-session.sh var/forge/loop-N.json adventurer 31 "Ivra
Coldwater, a human ranger and former smuggler's guide"` → `var/dev/judge/<time>/` (`run.log`, `audit.md`, `l.sqlite`: `branches.state_json`,
`turn_log`). New adventure (about 5 min): build `engine/src/Dm.Cli/Dm.Cli.csproj -o <temp dir>`, then `dotnet <temp dir>/Dm.Cli.dll forge --form <id> --seed
loop-N --history var/forge/history.json --party "Ivra Coldwater, a human ranger and former smuggler's guide, level 1" --out var/forge/loop-N.json` (next:
loop-22; all 16 kinds have been played at least once). Weekly usage was 21 % on 2027-01-02, cap `DM_WEEK_CAP` 0.35. Never edit source while a session runs.

Earlier notes follow. The owner's goal stands: The owner's goal stands: keep improving the game on your own towards "a game that makes me
wow" (decisions in AGENTS.md, do not re-ask).

**The working loop.** `tools/judge-session.sh <adventure 1-3> <persona> <turns> "<hero>" [scenario]` plays and judges a live session (about 10 min, in
the background; owner's subscription, one at a time). Read the verdict in `audit.md` and the whole `run.log`, fix the real faults in the engine or the
prompts, `dotnet test engine/Dm.sln`, record the session in `docs/research/dm-latency.md` and the test count below, commit, push, play again. For a
question about a prompt, `turn_log` in the session's `l.sqlite` holds every prompt and answer (`under_way`, `loose_end`, `settled` are cleared first).

**Last sessions** (coherence/variety/agency/voice/fairness): BA 3/2/3/3/3, BB 4/3/4/4/4, BC 3/3/4/4/4, BD 3/3/4/4/4, BE 4/3/4/4/4, BF 3/2/4/4/4.
BG 3/2/3/3/3, BH 4/3/4/5/4.

**Kinds of game** (`worldpack/oracle/forms.json`, 16: siege, heist, hunt, impostor...; `dm forge --form ID`): drawn first, built in by the forge, told to the DM, with four prepared
`moves` the engine sets off (`TurnDirector.Moves.cs`). Forged: siege, the host, a killer among the snowed-in (`var/forge/loop-1..3.json`, not in git). Use persona `adventurer`; the talkative ones make
any adventure look still. Results: `docs/research/dm-latency.md`, "Kinds of game". **Live play is rationed**: one session at a time, `DM_WEEK_CAP` stops it (the week ran out on 2027-01-01).

**What play changes about a place** (`changed` in the plan, `TurnDirector.Changes.cs`) goes before the cards in every prompt. Siege before/after it: 2/3/3/4/3 and 3/3/4/4/3 (one session each). Frozen camp murder (`var/forge/loop-3.json`): 2/3/3/3/3 with two of three moves lost to our own validator, 3/3/4/4/4 after the fix. A first heist got 2/3/4/4/3: its first move came before any scouting and the loot existed twice; both fixed (3/3/4/4/4), but the player was never told the job; the opening now says it (third session 3/3/4/4/4, cut short by a fight that could not end, fixed). A first impostor got 2/3/3/3/3: a secret identity was given away by its name label; strangers now keep a description (`seen_as`) until named (again 2/3/4/4/3: the label held, but a sister could not recognise her brother; fixed). A hunt got 3/3/4/4/3 without a fight: a lunge with a scimitar was ruled a skill check; fixed (`BLOW_AS_CHECK`, `DrewBlood`). Again 3/3/4/4/3, no fight: the encounter budget (50 XP for a lone level 1) forbade every armed foe; the player may now pick any fight after one plain warning (`OUTMATCHED`). A `run` story got 2/3/3/3/3 with the first real fight (lost; the story went on); friends now join fights and newcomers use the weapon told (`armed_with`). Again 3/3/4/4/4 in 11 turns, then the fight froze behind bystanders in a doorway; fixed (`LetThemAtEachOther`, stalemate after 3 still rounds). An `escape` got 2/2/4/4/3 with the first fight won; wounds, handed-over things and people led away are now put before the DM (`TurnDirector.Ledger.cs`). A `contest` got 2/3/4/4/3 (the random event brought a locked-up NPC along; fixed). A `haunting` got 2/3/4/3/4; reminders must ask once and expire, or they become tics. `two_camps` got 3/3/4/4/3. A `descent` got 2/3/4/3/4 with a fight won. `lost_party` got 3/4/4/4/4. Over five sessions 7 of 17 grave contradictions were prepared moves told against the adventure's own truths: moves now have a place (`at`) and bring the truths they touch. A `rising` got 3/2/4/4/4: no move among the contradictions, but 32 of 39 turns in one tent; scenes are now brought to a head from their 14th turn. A `race` got 3/3/4/4/4 with no major contradiction. A `parley` got 3/3/4/4/4; all 16 kinds have now been played once. The old escape replayed unchanged stayed at coherence 2, and so did a newly forged one (2/3/3/4/3): coherence 3 is not yet settled. Found there: lead-in and ruling, written blind to each other, contradict; a dead woman in a move was told alive (both changed). Replayed, it got 3/3/4/4/4 with 2 contradictions against 7 (one run, a sign only). The old haunting replayed got 3/3/3/4/3 (coherence up, agency down: the hero lay at 0 hp outside a fight for five turns; now settled at once). The descent replayed got 3/3/4/4/3: three replays in a row went from coherence 2 to 3 since the lead-in stopped deciding things (`3c804cf`). What is found most now is threads let go, the opening errand among them (now put before the DM after 12 turns). A newly forged contest got 4/3/4/4/4, the first coherence 4. Variety stays at 3: worn beats (the same warning from nine mouths) and things let go are next. A new dark_host got 3/3/4/4/4: five whole sessions in a row at coherence 3 or better. Owner asked (2027-01-01) how the DM's knowledge works and thinks perfecting it is the way to coherence and variety; offered three steps (who heard and saw what as typed facts, NPC knowledge kept current in play, leak check by meaning) and no answer yet. A new impostor got 3/2/3/4/2 (shot nine times by an unseen bowman, now fixed; a secret told unasked; a whisper known to bystanders). Memory first (owner decision, AGENTS.md). Done: a file per character (`TurnDirector.Files.cs`, task `casefile`, Sonnet, every 5 turns and at scene change; shown to the DM for those present and to the character's own voice) and a note of which lines somebody present did not hear; first session 3/3/4/4/4, files accurate, no who-knows-what slip. Also done: a second reader (`TurnDirector.Keeper.cs`, task `keeper`, Sonnet, about 2.4 s a turn) sends back a secret told in other words or a character quoting what they did not hear; it caught the chief secret once in its first session (3/3/4/4/3). Since `08348fb` every attempt is told in one voice (`Options.OneVoice`, no blind lead-in). The filing call also keeps what was settled about things and nameless people (`Story.AsTold`, shown as "As it was told"). Sinister host with files and second reader: 3/3/4/4/3; with the settled-things record too: 4/3/4/4/4, 3 minor contradictions against 7 (one session each). Next: the DM writing into a file itself, look-up tools on by default, where invented extras are; open: order of rooms on arrival, messages between places that come to nothing.

**The DM as a continuing Claude session (owner's wish: as close to a real Claude session as possible).** Built, off by default: `DM_TABLE=1` (memory, closed
with a handoff), `DM_TABLE=agent` (also look-up tools, notes, and preparation between turns). Eight judged runs: not clearly better than the old way, most threads dropped
with preparation (`docs/research/dm-latency.md`, last two sections). Not tried: Godot, a fight, a reload mid-session. Next: fewer new events and finishing what was begun;
the owner's own impression of both. opencode and deepagents were ruled out: Claude there would need a paid key.
In every mode the engine refuses a major secret told without a roll or enough clues (`SECRET_UNEARNED`).

**Built on 2026-12-31, and what has been seen of it**
- Seen live: the blow that ends a fight is told first (`BeatTrigger.Facts` on `combat_end`); grazes told as grazes, on screen too; a promise without a day is claimed (`DramaManager.Claimable`).
- Seen on screen with the scripted DM: a declared blow is struck as the fight begins if the hero is quickest (`StrikeAsDeclared`, `CombatOrder.Declared`, `AttackIntent`).
- Tests only: fight colour from the spot (`CombatScenery`); promises claimed at most twice; a question to somebody absent waits for them (`SaidToAbsent`, `AskedWhileAway`); "Shh." inside a line and numbered points
  rationed (`PetOpening`); returning person is the same one (`ReturningIntoPlan`); errands return (`TurnDirector.Errands.cs`); `HoldTheDifficulty`.
- One session clean, keep watching: keepers of a secret do not half-slip (dm-core). Scolding nicknames rationed (`PetName`), but food ones still often heard in BF. Omens never state a secret (forge charter; no adventure forged since).

**Open faults, most useful first**
- Variety is the lowest score nearly every time: stock tags per person (baby on the back, floury hands, pies about to come out), the same pursuit or block restaged, "nobody saw" from one witness after another.
- An object's place told two ways (a stone in its socket and still to be set; a hive in somebody's arms without being fetched); "three charges" of which two are named; the same moment told twice, by lead-in and ruling.
- Losses never `under_way` leave no trace; people in a scene drop out without leaving; a public confession nobody reacts to; dropped clues.
- Not seen on screen: a storm in a fight, Metamagic buttons, a monk in a fight, a reaction card with several options, a ferry with a party, a bound hero walking. `combat2.txt` autoplay no longer reaches its spell shots cleanly.
- Visual leftovers: all bodies placed on load share one pose; child faces look adult; black slivers at some temple wall tops; dark swirl under jetties; low-poly bats. Audio has never been listened to (owner only).

## State (2026-12-29)

- Toolchain is user-local: .NET 10 in `~/.dotnet`, Godot 4.8 mono in `~/.local/godot`. **Launch Godot only as
  `"$GODOT"`** (silent wrapper, one instance, 30 fps); the owner plays with `tools/play.sh`. See AGENTS.md
  "Quiet and cool". The Mac's system output was muted at the owner's request.
- Engine: 2181 tests green. Rules (SRD 5.2.1 levels 1-5), World, Story, Llm, Knowledge, Campaign store, forge,
  GameSession + Director. CLI: `dm new | play | script | simulate | audit | forge | list`.
- Turn protocol is split: lean call (talk) / ruling (stakes, DC, binding consequence per outcome, before the dice) /
  outcome telling after the roll. Talk ~5 s; the dice at 9.3 s median on the `rolls` script (9 of 12 under the 12 s target), later in
  long conversations. Weigh a change of prompt wording with `dm replay` (same logged turns, before and after).
  Numbers and rejected experiments: `docs/research/dm-latency.md`.
- Long play: three 42-44 turn simulated sessions; memory failures found and fixed with tests. Model judge still
  gives coherence 3, variety 2-4, agency 3-4, voice 4-5, fairness 3-4 of 5 (sessions F to I). Dice: when words work on somebody the engine puts the question of a roll, and
  asks for one after 8 dry turns (`WorksOnSomebody`); replies framed by chores are asked for bare (`FramedReplies`);
  worn props, repeated costs of failure and equal DCs are named to the DM (`WornThings`, `FreshCosts`), refusals last a day (`RefusedToday`).
- Look follows the story: an adventure without a recorded season reads winter from its hook and opening (`ThemeKit.SeasonFromText`); water that a
  public truth says never freezes runs open, dark and steaming in winter (`WarmWater`). Ruin walls and way-out posts make way for the party (`LevelView.CutRadius`, `Signposts`).
- **The cast (owner idea, 2026-12-30):** `TurnDirector.Cast.cs`. After the DM lets a named character speak, it writes them a private brief in the background
  (`npc_brief`, `dm/tasks/npc_brief.md`); plain talk is then answered by that character's own call (`npc_voice`, acting rules in `dm/tasks/npc_voice.md`)
  from their card, what they know, the brief and what they heard (`Utterance.Heard`). Anything to decide goes back to the DM. A brief lasts 5 turns or until
  a ruling touches the character. First live talk: 2.5 s an answer. `SessionOptions.Cast` turns it off.
- Several people addressed in one line answer side by side (up to 3 calls). A line that ends on a question is talk even if it says "I'll go"; parts are renewed at age 4.
- **The notebook:** `TurnDirector.Notebook.cs`, every 8 player turns in the background: small facts only the telling established (each needs a verbatim quote, which
  the engine looks up) and what absent people did meanwhile. Shown as "Told before" and "Meanwhile". `SessionOptions.Notebook` turns it off.
- Whoever is called by name or looked for in this place, out of earshot, is walked to first (`TurnDirector.Seek.cs`); also on arrival ("I climb up and find Nannard").
- Dawn ends at 7:00 (`Daylight.TimeOfDay`, `WorldTime.Format`); `Daylight.Sky` gives the DM finer light. Lead-ins must bear on the player's deed, never scenery.
- Companions play their own part too (`AsCompanion`: values, fears, their own version of what was done); their part holds across scenes. Asking somebody along
  names `companion_join` in the prompt, and a companion candidate who travels with the party of their own will joins even if the DM forgets the effect.
- Actors see their own last lines and must break the pattern; after 4 rounds they may end the talk (`OwnLastLines`, `WearyAfter`).
- On screen: weapons are worn at the hip or on the back outside fights (`CharacterFactory.Stow`, `ActorView.AtEase`), street lamps go out by day (`Ambience.LampsFor`),
  daytime fires are dimmer, one campfire per camp on new maps, nobody stops in a fire.
- Calling somebody who is elsewhere goes to the DM, who says where they are (`NotHere`); after 4 turns voiced only by characters the DM makes something happen (`StirAfter`, beat `stir`);
  a new scene is written with recent failed rolls in view (`DidNotWork`, not yet judged). Session R: the events work, but the talk after them ignored them. Since then, not yet judged:
  the DM answers the turn after an event (`StirFresh`), the next event brings what the last one announced (`LastStir`), and "I'll wait" lets time pass (`Waits`).
- Actors do not know a name nobody said in their hearing (`KnowTheName`), do not repeat a recent gesture (`SeenBefore`), and are told not to echo the player's word or see what is not there.
- That somebody is elsewhere is told once a scene (`SaidToBeAway`) and not by the lead-in; the DM sees who missed which places (`WereNotThere`); actors who were at the opening
  keep its situation in their part; events may pick up clues found and not followed. Session U: the refrain is gone and the opening holds.
- An arrival scene is told what the player said as they set out (`setOutSaying`); one roll settles a whole job (`FreshCosts`, dm-core). Not yet judged.
- New maps put down as many of a requested object as the zone's description tells of ("seven stones", "five graves in a row"), capped by room and 14, in a line when told so
  or when the zone is tagged `boundary` (`ToldCounts`, rule `line`). Seen on screen in wow-002. Only requested props are counted; the location's own summary is not read.
- Nobody is placed in an open fire (`MapObject.IsOpenFire`): the generator keeps fires off spawn cells, `FreeCellNear` skips them, and old saves are put right on load.
- Setting off for a spot of the same map goes to the DM with that spot named (`GetsGoing`, `OnTheirWay`); a person who harps on one thing is told to let it go (`HarpsOn`).
- What the protagonist did and the world has not answered (a false oath, a thing kept too long) is noted by the notebook as `owed` and comes back first (`StoryThread.Comes`, `PayOffDue`).
- The DM answers in the language the player writes in, whatever the campaign was made in (`Tongue`). Worn tricks of speech are named to be left out (`WornTricks`).
- "You said…" is looked up in the record before anybody agrees (`WhatWasReallySaid`); a ruling sentence that repeats the lead-in is dropped (`ToldTwice`).
- Cellars, cupboards and lofts that are on no map: who is inside is read from the telling (`TurnDirector.Nook.cs`). Stakes forms are examples, never abstract wording: the model copies it.
- Five turns with nothing changed bring a `stir` whatever path answered them (`MarkStill`); two empty answers make the next one useful (`WorthAsking`).
- `TurnDirector.Open.cs`: what a page was read to say is shown again when somebody asks for it (`AlreadyWritten`); whoever asked something and was passed over acts on it (`LeftStanding`).
- `TurnDirector.Lie.cs`: which neighbouring place is above and which below, read from the adventure's entrances and silent when unsure; gestures worn out per person (`WornLook`).
- **Typed blows are struck by the rules** (`CombatOrder`, `TurnDirector.Orders.cs`): "I hit her with my fist", "ataco al bandido con el hacha", "I end my turn". Stunts still go to the DM.
  Spells, potions, dash, disengage and closing in too (`CombatOrder.Magic.cs`); an area that would catch a friend is refused with the reason.
- `SelfQuote`: a speaker's sentence, or its tail, already said word for word is cut, unless the player asked to hear it again.
- `AlternateLeadIn`: every other attempt has no lead-in (one voice, first words at about 8 s instead of 3.5). `StockThings`: worn-out onlookers per place.
- Nameless people get a plain description from `PlainNames` ("the hired hand"), never the stat block's name. Typed spells seen on screen (fire bolt, magic missile).
- Portraits: hat brims no longer bury the face; a player's orc has a person's head with tusks (`head_orc` is for raiders); fur collars and kerchiefs are sculpted (`MonsterParts`);
  body regions are flat in `character_surface.gdshader` (blending them cut strips out of necks) and hips are a region of their own. To look:
  `DM_LAB=portraits DM_ARCH=wizard,rogue+orc DM_SEED=1,2,3 DM_OUT=<dir>` with `scenes/lab/ActorLab.tscn` (`DM_WINTER=1`: winter dress).
- Scarves and fur caps are sculpted too, one thing round the neck per person; weapon steel is the shader's `forged` (hammer marks, scratches, pits). Speakers' faces fill in once painted (`PortraitFrame.AwaitKey`).
- Events of the world are of a kind drawn by the engine, all eight before any repeats (`StirKind`).
- Zones told as holding carved writing get an `inscription` on the nearest wall (`ToldCounts.Writing`); cloaks, capes and robes hang in woven folds (`SkinnedCloth.Sheet`, `cloth_weave`);
  cave floors have drifts, pools and crusts (`cave_floor` in `terrain.gdshader`). All seen on screen; no measurable cost at 1080p.
- `dm audit --judge` sends premise, truths and cast to the judge: scores before session Z are not comparable; read any score as give or take one.
- By default the DM is still stateless calls; the 2026-12-30 decision against a session is reopened by the owner (see above).
- Temples told as open to the sky become `ruin/open_shrine` maps (`MapGenerator.UnderTheSky`).
- Frame rate: `AdaptiveResolution` lowers the 3D resolution (MetalFX, never below half) only while frames are missed and gives it back later. Village on
  High: 60 fps at 1600x900 full resolution, and at 1080p with x0.85. A simulated Retina load (`supersample 1.9`) settles at 18 ms. `DM_FIXED_RES=1` turns it off for measuring.
- Forge: Opus medium, 4-8 min; three adventures in `docs/showcase/`. Repairs are pointer edits (`BiblePatch`).
- Godot game is playable title to ending on GameSession (`game/scripts/Game`); gallery `docs/gallery/game-*.png`
  is regenerated by `tools/autoplay.sh game/scripts/Game/autoplay/gallery.txt scripted` (`DM_OUT` must be absolute).
  The client reads `EndingSummary`, shows milestones and the draft of the stakes, and can wait two hours (camp menu).
  Arriving indoors opens the door and puts the party inside. Audio exists but nobody has listened to it.
- All 55 rulepack monsters have a deliberate model (`ActorLooks.Templates`); bears, owlbear, boars, crocodile and
  centipede are sculpted and moved in code (`SculptBeast.cs`). Skeletons are sculpted on the human rig (`BoneBody.cs`).
- All nine rulebook species (`SpeciesTests`; deviation 50) have their own build (`fighter+dwarf`, `fighter+dragonborn+scale_red`, `Archetypes.AsSpecies`), in the world and in portraits.
- Spanish: interface, rule names, combat log and sheet are translated (`game/README.md` "Localisation"); rules
  descriptions stay in SRD English.
- Claude CLI sign-in on this machine expires 2027-01-03..06 (`claude auth login`).

- Wounds are real: `spawn_creature` takes `state: hurt | badly_hurt` and a bible person `health` (`GameSession.ArriveWounded`), so healing them restores
  hit points (seen live). Touch magic and "I kneel beside them" bring the hero to the person; nobody stops standing in a bed (`OnFurniture`).

- Repairs (each costs the player 5-7 s): most `NAME_UNKNOWN` were false alarms; `CanonValidator.NameResolves` now knows sentence openers, short forms, joints and
  weekdays, and a tired phrase alone is let through. Two short live sessions on 2026-12-30: a druid in rat shape (one repair, since fixed) and a Spanish monk (none).
  Still caught, rightly or not: pet names and endearments ("Biscuit", "Buttercup").
- A turn's time passes before its effects (`TurnDirector.Turn.cs`); `dm new --level N` starts a party above level 1.

## Next

- Art: every animal is sculpted in code (`SculptBeast*.cs`); helmets and hats too (`Headgear.cs`); some weapons and bats are the low-poly parts left. (Forest on High now holds 60 fps: solid shadow stand-ins for trees, `game/README.md` "Performance".)
- Game: a live Spanish session in the client. Opportunity attacks are automatic for everyone
  (`EncounterSettings.AutoOpportunityAttacks`), so there is no prompt for them; offering the choice is open. Level-1
  lethality is bounded by the policy's `encounter_budget` (research-provisional).
- DM: endings are reached live, with an epilogue. The third judged session scored 3/3/3/4/3 on a 1-5 scale (no gain:
  session A had 3/2/4/4/3). Open: checks take 10-14 s (ruling now starts early: `SpeculativeRuling`); Spanish, liar and forgetful sessions on the current code; no
  level-up seen live.
- DM pacing: older 40-turn sessions found 0-3 clues and hardly a secret. Clues now come due after 8 dry turns and earn
  XP (`DramaManager.ClueDue`, `clue_xp_per_level`); four live sessions found 2-4 clues each and no secret;
  a secret with two clues now comes within reach after 4 dry turns, with its text and reveal conditions in the note.
  No roll may withhold it. Seen live once: confronted with the clues, the culprit confessed (100 XP). When nobody here
  can tell it, the DM is told who can and where (seen live: the player went). Improvised clues earn XP too. First level-up
  seen live (`docs/showcase/session-the-loaf-and-the-lock.md`). The journal has a Clues page: the words the player read, when
  and where, never which secret they belong to. `PlayerJournal` decides what the
  journal may say: jobs, never drama roles ("antagonist" used to show); open questions with their notes, checked for
  leaks; scenes with place and time. Check client pages against a real long save, not only the lab's mock data. The bible's one-liners and
  location summaries are DM notes: players see appearance and the place's description only (`PlayerJournal.Look`).
  Nameless people (`LocationSpec` zone `folk`, `GameSession.Folk.cs`): the forge says who fills a place, the engine puts them on real beds, seats
  and work spots, the DM is told each one's id and look, and `spawn_creature` with `from_id: folk:n` makes that very figure a person. In a
  fight only the bedridden stay; at night the streets empty. They gather where the life is (fire, well, counter, named people), in the first scene
  round the party. All three showcase adventures and the demo have them. A village building looked into has its own lamp
  (`LevelView.LightRoom`) and no rain inside (`rain.gdshader`, `EnvironmentDirector.Indoors`).
  The first scene opens beside the people the opening names (`StepIntoOpening`), not at the map's edge,
  in the zone `opening.zone_id` names (required when forging; no opening afloat or moving, no quay inside a temple). By day, roofed places
  above ground are daylit (`EnvironmentDirector.Daylit`); outdoor fog stays outside; temples in use have no moss. Going to another spot of
  the same place is the `walk_to` effect (a talk turn adds it by itself when the player goes back to somebody). A minor
  NPC's local model gets 3.5 s; a cold one keeps loading while the DM answers. First words wait on the model's hidden thinking (correlation 0.75), not on prompt length (-0.06).
  A purpose nobody mentions for 10 turns is brought up again (`DramaManager.Unspoken`); seen working in
  one 28-turn live session.
- Story library (`worldpack/stories/`, 8 cards): building adventures on it was tested twice and **rejected**, because
  readers recognised the originals (`docs/research/story-library.md`). Its twists and concepts are rows of the dice tables.
- DM memory: the verbatim window was 12 lines (two turns); now 30, plus what the people present said and were told earlier
  (`ContextAssembler.SaidEarlier`). A peak nothing led up to is one event (`turning_point`), seen working live.
- A scene still going on is summed up again every five player lines (`QueueRunningSummary`): the DM reads it as "this scene so
  far" and the journal shows it. Summaries now go to Haiku first, the local model second. In an outcome telling, words given to
  somebody unknown or absent become quoted text in the narration instead of discarding the telling (not yet seen live).
- Fights in the client: the camera comes in to the size of the fight (the wheel overrides it), foes carry a red ring, and
  Surrender has no number key and asks twice (it used to be key 1). Earlier scripted `fight` runs without an action name
  surrendered instead of fighting; fixed. Rehearse any foe with `DM_SCRIPT_FOES`.
- **Saves moved to `var/adventures.sqlite`** (2026-12-29). `var/campaigns.sqlite` holds saves of the first prototype in another
  format; opening it failed with "no such column" (seen in the CLI, which uses the same store as the game). An old CLI build
  also added empty new-format tables to it on 2026-12-29; its 6 branches and checkpoints are intact. `CampaignStore` now refuses
  such a file without touching it.
- `dotnet test engine/Dm.sln` does **not** rebuild the CLI: run `dotnet build engine/src/Dm.Cli` before using `Dm.Cli.dll`.
- Theme names that share a base file have their own look in `game/assets/themes/_looks.json` (stone, water, light, tree species, leaf, bark
  and grass colours), merged before the season: autumn, birch, desert, burnt, ice, crystal and so on. Checked in lab
  renders for every kind; not yet walked through in play. The oracle draws two themes per place (`LocationSetDraw.DrawLooks`) and the forge takes one.
- Trades: rooms `mill`, `hammer_mill`, `dye_house` and yards `kiln_yard`, `salt_works`, with turning waterwheels and millstones, vats, kilns,
  charcoal clamps and salt pans (`ProcProps.Trades.cs`). A workshop named "the corn mill" becomes a mill (`MapGenerator`).
- Seasons: the oracle draws one (player's wish and the drawn places first), `AdventureBible.Season` -> `CampaignMeta.Season` -> the DM's table line
  and the client (`ThemeKit.DefaultSeason`): orange autumn, flowery spring, snowy winter. Older saves guess from text. Forged live once (autumn).
- All twelve classes, levels 1–5: druid (`WildShape.cs`, `Creature.Form`, `DruidTests`; deviation 52), monk (`MartialArts.cs`, `MonkTests`; deviation 51), sorcerer (`Metamagic.cs`, `SorcererTests`), warlock (`WarlockTests`; pact slots, invocations in groups), barbarian, ranger and paladin (`MartialClassTests`), bard (`BardTests`; deviations 42–45) with some 35 new spells,
  many of them for the story (illusions, charms, Knock, Detect Thoughts). Each class has its own outfit (`Archetypes.PlayerClasses`; render: ActorLab `DM_LAB=classes`).
- What a spell calls stands in the world (`SceneView.Summons`, `WorldScene.Magic.cs`, `VfxEffects.Nature.cs`); a change of shape swaps the body, the portrait and the sheet. Autoplay: `level <n> [spells]` raises the hero; `DM_SCRIPT_FOES` only takes stat blocks the adventure allows (wow-001: `tough`).
- Magic between fights (`GameSession.Magic.cs`): the sheet's spell and feature rows unfold into buttons; story spells go to the composer. The DM
  casts through the `cast_spell` / `use_feature` effects; the prompt says which named spells are castable, and a spell told but not paid is sent back.
- A tree whose foot is close to the camera is cut whole (`occ_tree` in `occlude.gdshaderinc`), so branches no longer crowd the picture.
- People look as described: `PersonTraits` (engine) reads age, build, hair and dress out of the public description, the client
  draws them (`AsDescribed`), and nobody changes face by joining the party.
- Ages are also read from the one-line summary when it opens with one ("Seventeen, …"). A new companion changes from their own
  clothes into class gear on joining; face checked before and after. The scripted "join me" lever picks whoever is there.
- Live fight played through the client on 2026-12-29 (attack on a guard: the DM asks first, walks the hero in with `walk_to`, two rounds,
  aftermath with consequences). Trees clear in a wider cone during fights. A drop's outline is its own smooth line and the bank keeps its height
  (`chasmq` in `LevelBuilder.Terrain.cs`); `DM_LAB_STATS=1` prints any walkable cell drawn too low.
- A stat-block occupant ("guard") may stand once in each zone that asks for it; the DM is told which spot each person is in. A typed
  "Yes. We attack them." over an open roll card rolls it (`ReadGoAhead`, unit-tested, not yet seen live). Companions change into their gear on joining.
- The campaign clock lights every place (`World/Daylight.cs`, `GameSession.SyncDaylight`): a location's written `time_of_day` only sets the
  opening hour of the adventure. The client rebuilds the level under a fade when the light changes (not in combat). A road keeps the length
  of its first journey (`MapExit.TravelMinutes`). Seen at day, dusk, night and dawn in the snow gate only.
- Knocked out = down (`Creature.KnockedOut`, part of `IsDown`): enemies leave them alone, a side with nobody standing loses, they wake after
  an hour or when healed. Played live end to end (struck a reeve, beaten
  down by `capture` tactics, woke prone and in irons with the story carrying on from it).
- What the hero holds on screen is what the sheet says (`ActorLooks.Held` → kind suffix `#main,off` → `Archetypes.InHand`).
- Weather: the DM may turn it with the `set_weather` effect (`GameSession.SetWeather`, passes after `SkyUntil`); it may not tell of any other.
  Storm and fog seen on screen with the scripted DM ("I watch the sky turn to storm"); not yet chosen by the live DM. Snow only in winter.
- Harbour town at High, 1600x900, Mac mini: about 18 ms clear, 20 ms in storm (~55/50 fps; target 60 missed). Weigh an effect in
  autoplay under `DM_BENCH=1` with `vsync off`, then `off <effect>` + `fps` (with vsync on the chip idles and the numbers mislead).
  Grass is the largest single cost (~3.4 ms). Tried without gain: opaque grass shader, cheaper or no soft sun shadow.
- Feature `ferry`: two landings, a raft on a cable (`GameSession.Ferry.cs`, event `ferry.crossed`). The first crossing is the DM's to
  allow, then a click takes it; seen on screen end to end. The scene card now lists landmarks out of sight and names the zones.
  In villages "the far bank" zone really is over the water now.
- Bound (speed 0) heroes who click to walk or leave try to get loose instead: the DM rules (`HeldFast`); fallen ones stand up to walk.
  A pointed question with an argument behind it may be rolled for (`PlanValidator.Presses`). Showcase: `docs/showcase/session-the-bridge.md`.
- Before a roll, a hero whose words lay hands on or step up to somebody is walked there (`PlanValidator.GoneUpTo`); "Named lately but NOT
  here" in the packet keeps people of the last place out of this one.
- Combat colour lines get the resolved blows (`BeatTrigger.Facts`) and the last lines told; near-repeats are dropped. Spear throwers close in.
  Live two-guard fight with a companion played through (2 on 2, companion down, victory). Open: bodies placed on load all share one pose.
- Bath halls: zone purpose `bath` in interiors, manors, temples, houses and ruins (sunken pools, tiles, rim, steam). A hall or room named like a
  bath becomes one. Rendered in the level lab only, not yet played in.
- Declared attacks: `AttackIntent` tells the DM up front to ask, or that the player already confirmed (live: 2.9 s to the question, 6.7 s to
  the fight, one run each; it used to take about 20 s with a rejected first answer).
- Landmarks (`MapDescriber.IsLandmark`: bridge, gate, well, altar…) are always named to the DM with their id, however far; other
  objects are still cut by distance. Before this the DM put the hero on a bridge the engine had not walked them to.
- Sights (2026-12-30): `harbour`, `waterfall`, `quarry` (`World/Gen/Landmarks.cs`, client notes in `game/README.md`), four oracle place sets that
  use them, and a line in the forge charter. `broken_bridge`: a deep river, two stumps, a chain, every trail led to it, "The far bank" over
  the water; `opening.elsewhere` puts present people in another zone within call. A live forge (seed port-001: dam, herring port, falls)
  used harbour and waterfall unprompted beyond the premise; its opening was played live: called across the river, found the pulled pins, crossed by the chain on a high-stakes
  Athletics roll, reached the harbour town. Walks keep out of deep water; a click across it hands the words to the DM.
  Outdoors, ground out of sight is only shaded, open water never; the sun's glare on water levels off (`light()` in `water.gdshader`).
- "A bridge over a gorge" in the story makes one on the map (`OutdoorTools.Gorge`, feature `chasm` outdoors). Bridges are
  one structure per crossing and carry people (they used to stand on the ground underneath).
- People only spoken of (`presence`: elsewhere | dead) get a name but no body in the scene.