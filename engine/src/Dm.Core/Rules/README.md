# Dm.Core.Rules — API guide

The deterministic, headless rules engine for the game: D&D SRD 5.2.1 (the 2024 rules), character levels 1–5.
It has no I/O beyond loading the rulepack, no clock and no static mutable state: **the same inputs and the same
`Rng` state always produce the same outputs**. A language model never touches state directly; it proposes
commands and declarative effects, and this code validates them, rolls the dice and commits the result.

- Data: [`rulepack/srd-5.2.1/`](../../../../rulepack/srd-5.2.1/README.md) (schema, errata patches, deviations).
- What is implemented, with SRD pages and tests: [`COVERAGE.md`](../../../../rulepack/srd-5.2.1/COVERAGE.md).
- Every code block below is mirrored, line for line, in
  [`ReadmeSnippetsTests.cs`](../../../tests/Dm.Core.Tests/Rules/ReadmeSnippetsTests.cs), so it compiles and runs.

Namespaces: `Dm.Core.Rules` (creatures, checks, health, spells, rests), `Dm.Core.Rules.Data` (rulepack records),
`Dm.Core.Rules.Effects` (declarative effects), `Dm.Core.Rules.Combat` (encounters and commands),
`Dm.Core.Rules.Ai` (tactical AI), plus `Dm.Core.Common` (`Rng`, `GridPos`, `GameEvent`, `Json`).

## The model in one minute

| Thing | Type | Notes |
| --- | --- | --- |
| Static rules data | `Rulepack` | Loaded once from JSON; immutable in play. |
| Anyone in the world | `Creature` | ONE serialisable class for player characters, companions, NPCs and monsters. Plain data; derived numbers (AC, save DC, speed…) come from `Stats`. |
| The situation | `RulesContext` | Rulepack + creatures + `LocationMap` + `Rng` + world clock + the current `Encounter` + the event log. Every rules call takes it. |
| A fight | `Encounter` | Initiative order, round, turn state, pending reaction. Serialisable at any moment. |
| What happened | `GameEvent` | Appended to `ctx.Events`; `Type` is one of the `RuleEvents` constants, `Text` is a neutral English line, `Data` holds the numbers. |
| Something a creature can do | `Effect` | A closed vocabulary (damage, heal, condition, modify, move…) executed by `EffectExecutor`. Spells, features, items, monster abilities and DM rulings are all lists of these. |

Grid: one cell is 5 feet; diagonals cost 5 feet; distance is the larger of the X and Y differences.

## 1. Load the rulepack

```csharp
Rulepack rules = Rulepack.LoadFrom(RulepackDir);              // throws with every problem listed
Rulepack? maybe = Rulepack.TryLoad(RulepackDir, out List<string> problems);
SpellDef fireball = rules.Spell("fireball");
MonsterDef goblin = rules.Monster("goblin_warrior");
int page = fireball.Source.Page;                               // every record cites its SRD page
```

## 2. Build characters and spawn monsters

```csharp
Creature rogue = CharacterBuilder.Quick(rules, "halfling", "rogue", id: "pc.nim", name: "Nim", playerControlled: true);

var spec = new CharacterSpec
{
    Id = "pc.brenna", Name = "Brenna", Species = "dwarf", Class = "cleric", Background = "acolyte", Level = 3,
    Abilities = new AbilityScores(14, 8, 13, 10, 15, 12),      // before the background's increases
    Skills = new() { "medicine", "history" },
};
Creature? cleric = CharacterBuilder.Build(rules, spec, out List<string> problems);   // null + reasons when illegal

Creature goblin = rules.SpawnMonster("goblin_warrior", id: "m.goblin1", name: "Snaggle");
```

`CharacterSpec` fields left empty fall back to the class's `defaults` in `classes.json` (ability array, background,
skills, equipment package, spells, weapon masteries, feature options), so "a halfling rogue" is a complete, legal
character. `Build` checks every choice (point-buy or standard array, background increases, skill lists, spell lists
and counts, masteries) and returns the reasons when it refuses.

Level up:

```csharp
var ctx = RulesContext.CreateOpenField(rules, new[] { rogue }, new Rng(1));
Progression.AwardXp(ctx, rogue, 300);
if (Progression.CanLevelUp(rules, rogue))
{
    List<string> errors = Progression.LevelUp(rules, rogue, new LevelUpChoices(), ctx);   // empty choices = class defaults
    Assert.Empty(errors);
}
```

## 3. The context, checks and saves

```csharp
var ctx = RulesContext.CreateOpenField(rules, new[] { rogue, guard }, new Rng(seed: 42));

D20Result pick = Checks.SkillCheck(ctx, rogue, "sleight_of_hand", dc: 15, new RollOptions { ToolId = "thieves_tools" });
D20Result save = Checks.SavingThrow(ctx, rogue, Ability.Dex, dc: 13);
int passive = Stats.PassivePerception(rules, guard);
InfluenceResult talk = Social.Influence(ctx, rogue, guard, "deception", stance: "hesitant");

foreach (GameEvent e in ctx.Events) { _ = e.Type; _ = e.Text; }   // everything that happened, in order
```

`RulesContext.CreateOpenField` makes an empty walkable map for tests and quick scenes. In the game, build the
context with `new RulesContext(rules, creatures, map, rng)` using the real `LocationMap`; line of sight, cover and
light are read from it through `IBattlefield` (replaceable in the constructor).

`RollOptions` carries situational input: `Advantage`/`Disadvantage` (+ `Reason`), a flat `Bonus`, `ToolId`,
`UseInspiration`, `UseTacticalMind`, `Sight`/`Hearing`. Conditions, exhaustion, armor, features and active effects
are applied by the engine; do not add them yourself.

## 4. Run a fight

```csharp
var fighter = CharacterBuilder.Quick(rules, "human", "fighter", "pc.asha", playerControlled: true);
var goblin = rules.SpawnMonster("goblin_warrior", "m.g1");
fighter.Pos = new GridPos(5, 5);
goblin.Pos = new GridPos(8, 5);
var ctx = RulesContext.CreateOpenField(rules, new[] { fighter, goblin }, new Rng(7));

Encounter enc = CombatEngine.StartEncounter(ctx, new[] { "pc.asha", "m.g1" }, surprisedIds: new[] { "m.g1" });

while (!enc.Over)
{
    string actor = enc.Pending?.DeciderId ?? enc.ActiveId;
    if (ctx.Get(actor).PlayerControlled)
    {
        // Show the player what is possible, then turn their choice into a command…
        List<LegalAction> legal = CombatEngine.GetLegalActions(ctx, actor);
        // …here the AI stands in for the player.
        CombatCommand cmd = legal.Count > 0 ? TacticalAi.Decide(ctx, actor) : CombatCommand.EndTurn(actor);
        CommandResult r = CombatEngine.Execute(ctx, cmd);
        if (!r.Ok) throw new InvalidOperationException(r.Error);   // nothing changed; r.Error says why
    }
    else
    {
        TacticalAi.TakeTurn(ctx, actor);                         // monsters and NPCs play themselves
    }
}
string outcome = enc.Outcome!;                                   // "victory", "defeat", "stalemate" or "ended"
```

- `CombatEngine.StartEncounter(ctx, participantIds, surprisedIds, settings)` rolls Initiative (surprise =
  Disadvantage on that roll, nothing else) and starts round 1. `CombatEngine.Join` adds reinforcements.
- `CombatEngine.GetLegalActions(ctx, actorId)` lists what the creature may do now: one `LegalAction` per option, with
  cost, valid targets, range, slot levels and remaining movement; `legal.ToCommand(actorId, targetId)` builds the command.
- `CombatEngine.Execute(ctx, command)` returns `CommandResult { Ok, Error, Events, AwaitingReaction, EncounterOver }`.
  A rejected command changes nothing.
- Sides come from `Creature.Kind` and `Creature.Attitude`: player characters, companions and Friendly creatures are
  the party; Hostile creatures are enemies; Indifferent ones are neutral and are attacked by nobody's AI.
- When a player-controlled creature could use a reaction that needs a decision (Shield, Uncanny Dodge), `Execute`
  returns `AwaitingReaction = true` and `enc.Pending` names who must answer with a `Reaction` command
  (`Option` = the reaction id, or `"decline"`). Set `EncounterSettings.AutoReactions` to let the engine decide.
- The encounter ends by itself when one side has nobody left standing (dead, dying, unconscious, fled or
  surrendered). On `"victory"` the XP of defeated enemies is split among the surviving party (`xp.awarded`).

## 5. Commands

```csharp
CommandResult r;
r = CombatEngine.Execute(ctx, CombatCommand.Move("pc", new[] { new GridPos(6, 5), new GridPos(7, 5) }));
r = CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "ogre", "mace"));
r = CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "healing_word", new[] { "ally" }, slotLevel: 1));
r = CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "guiding_bolt", new[] { "ogre" }));
//   → r.Ok == false, r.Error == "Only one spell slot can be expended per turn."
r = CombatEngine.Execute(ctx, CombatCommand.EndTurn("pc"));
```

`CommandType` values: `Move`, `Attack` (weapon, monster action, or unarmed with `Option` = `grapple` /
`shove_prone` / `shove_push`), `Dash`, `Disengage`, `Dodge`, `Help`, `Hide`, `Search`, `Study`, `Influence`,
`Utilize` (an item or a map object), `Magic` (cast a spell), `Ready`, `UseFeature`, `UseAction` (monster special),
`SummonAttack` (Spiritual Weapon), `Escape` (a grapple), `Stabilize`, `Equip`, `Improvised`, `Reaction`, `Flee`,
`Surrender`, `EndTurn`. Set `Bonus = true` to take Dash/Disengage/Hide as a Bonus Action (Cunning Action, Nimble
Escape). Set `KnockOut = true` on a melee attack to leave the target at 1 HP and Unconscious instead of killing it.

## 6. Improvised actions (the DM's free-form rulings)

```csharp
var effects = new List<Effect>
{
    new() { Type = EffectType.Damage, Dice = "2d6", DamageType = "fire",
            Save = new SaveSpec { Ability = Ability.Dex, OnSuccess = SaveSuccess.Half } },
    new() { Type = EffectType.Condition, Condition = "blinded", Duration = DurationSpec.Rounds(1),
            Save = new SaveSpec { Ability = Ability.Con } },
};
List<string> problems = EffectExecutor.Validate(ctx, "pc", effects, new[] { "ogre" });   // check a ruling before offering it

var cmd = new CombatCommand
{
    Type = CommandType.Improvised, ActorId = "pc", Label = "kicks the brazier into the ogre's face",
    Cost = "action",                                             // "action", "bonus" or "free"
    Check = new ImprovisedCheck { Ability = Ability.Dex, Skill = "acrobatics", Dc = 12 },   // optional gate
    Dc = 13,                                                     // save DC for the effects
    TargetIds = { "ogre" },
    Effects = effects,
};
CommandResult r = CombatEngine.Execute(ctx, cmd);
```

This is how the Dungeon Master model turns "I kick the brazier at him" into mechanics without inventing rules
code: it picks a cost, an optional ability check, and effects from the closed `EffectType` vocabulary. The engine
refuses anything malformed (`EffectExecutor.Validate`: unknown dice, damage types, conditions, creatures; missing
durations) before any cost is paid. Outside combat use `EffectExecutor.Apply(ctx, new EffectContext {…}, effects, targets)`.

## 7. Rests, travel and time

```csharp
RestResult shortRest = Resting.ShortRest(ctx, new[] { wizard, fighter },
    new Dictionary<string, RestChoices> { ["pc.f"] = new() { HitDice = 1 } });
TravelResult leg = Exploration.Travel(ctx, "normal", minutes: 120);       // 6 miles; the clock advances
RestResult longRest = Resting.LongRest(ctx, new[] { wizard, fighter });
Lifecycle.AdvanceTime(ctx, 10);                                             // expires minute-based effects
```

Also here: `Resting.Prepare` (change prepared spells), `Exploration.GroupCheck`, `Exploration.SneakPast` (Stealth
against passive Perception), `Items.Use`, `Items.RecoverAmmunition`, `Health.Fall`, `Health.ApplyDamage`,
`Health.Heal`, `Spellcasting.Cast(ctx, new CastRequest {…})` for spells and rituals outside combat.
Call the rest functions when the rest *completes*; an interrupted Short Rest confers nothing, so do not call.

## 8. Saving and loading

```csharp
string creatureJson = Json.Serialize(wizard);
Creature sameWizard = Json.Deserialize<Creature>(creatureJson);
string rngJson = Json.Serialize(ctx.Rng);                                   // the dice stream is state too
string? encounterJson = ctx.Encounter is null ? null : Json.Serialize(ctx.Encounter);
// Restore: new RulesContext(rules, creatures, map, rng) { Encounter = …, WorldMinutes = …, NextSeq = … }
```

Persist together: every `Creature`, the `Encounter` (if any), the `Rng`, `WorldMinutes`, `NextSeq` and the map.
`WorldProceduresTests.MidCombat_SaveAndRestore_ContinuesIdentically` proves that a fight saved mid-round and
restored continues with exactly the same events as the uninterrupted one.

## Tactical AI

`TacticalAi.TakeTurn(ctx, actorId)` plays a whole turn and returns its events; `TacticalAi.Decide(ctx, actorId)`
returns only the next command (it never rolls dice). It is a deterministic scorer: expected damage (hit chance ×
average damage, finishing blows and wounded or concentrating targets weighted up), healing a dying ally first,
area spells where they catch several enemies and no friends, then bonus actions, with a penalty for leaving an
enemy's reach. Hints, on `Creature.Tactics` or per fight on `Combatant.Tactics`:

| Mode | Behaviour |
| --- | --- |
| `aggressive` (default) | Close in and attack the most valuable target. |
| `defensive` | Hold position; use what works from there; Dodge when nothing does. |
| `protect:<creature id>` | Stay beside the ward; engage only enemies within 30 ft of it. |
| `capture` | Melee blows that would kill knock out instead. |
| `flee_when_bloodied` | At half HP or less: Disengage/Dash away and leave the fight when possible. |
| `Tactics.FleeBelowHpPct` | The same, at a chosen percentage. |

## Events

`RuleEvents` lists every `GameEvent.Type` the engine emits: `check.rolled`, `save.rolled`, `attack.rolled`,
`damage.applied`, `heal.applied`, `temp_hp.gained`, `condition.applied/removed`, `effect.applied/removed/resisted`,
`creature.downed/died/stabilized/revived/left_combat`, `death_save.rolled`, `concentration.started/ended`, `move`,
`stand_up`, `fall`, `initiative.rolled`, `combat.started/round_started/turn_started/turn_ended/ended`,
`action.used`, `spell.cast`, `feature.used`, `item.used`, `resource.changed`, `reaction.offered/taken`,
`mastery.applied`, `rider.applied`, `hidden.changed`, `recharge.rolled`, `summon.changed`, `improvised.resolved`,
`influence.resolved`, `rest.finished`, `rest.hit_dice_spent`, `xp.awarded`, `level.up`, `inspiration.changed`,
`exhaustion.changed`, `equipment.changed`. Roll events carry the full breakdown (natural die, the other die when
rolled with Advantage/Disadvantage, every modifier with its label, bonus dice, DC or AC, reasons), so the
presentation layer can show exactly how a number came about.

## Where things live

| File | Contents |
| --- | --- |
| `Data/Records.cs`, `Data/Rulepack.cs` | Rulepack record types, loader, validation, errata patches. |
| `Creature.cs`, `Stats.cs` | The creature model and every derived number. |
| `Checks.cs` | d20 tests: ability checks, saves, modifiers collection, Heroic Inspiration, Luck, Tactical Mind. |
| `Health.cs`, `Lifecycle.cs` | Damage, healing, temp HP, death saves, conditions, durations, concentration, time. |
| `Effects/` | `Effect` vocabulary, shape validation, areas of effect, `EffectExecutor`. |
| `Attacks.cs` | Attack resolution, weapon masteries, Sneak Attack, reactions (opportunity attacks, Shield, Parry, Uncanny Dodge). |
| `Spellcasting.cs` | Casting, slots, rituals, targeting, summons. |
| `Combat/` | `Encounter`, commands, `CombatEngine` (flow, movement, actions, legal actions). |
| `Ai/` | `Pathfinder`, `TacticalAi`. |
| `CharacterBuilder.cs`, `Progression.cs`, `Spawner.cs` | Characters, levels, XP, monsters from templates. |
| `Resting.cs`, `Exploration.cs`, `Social.cs` | Rests and items, group checks, stealth, travel, the Influence action. |
