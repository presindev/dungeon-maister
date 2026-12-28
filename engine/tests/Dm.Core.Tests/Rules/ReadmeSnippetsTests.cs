using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Ai;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Tests.Rules;

/// <summary>
/// Mirrors every code block of engine/src/Dm.Core/Rules/README.md. If you change a snippet there, change it here
/// (and the other way round): this test is what keeps the guide compilable and true.
/// </summary>
public class ReadmeSnippetsTests
{
    private static string RulepackDir => Kit.RulepackDir;

    [Fact]
    public void Snippet1_LoadTheRulepack()
    {
        // --- README: "1. Load the rulepack"
        Rulepack rules = Rulepack.LoadFrom(RulepackDir);              // throws with every problem listed
        Rulepack? maybe = Rulepack.TryLoad(RulepackDir, out List<string> problems);
        SpellDef fireball = rules.Spell("fireball");
        MonsterDef goblin = rules.Monster("goblin_warrior");
        int page = fireball.Source.Page;                               // every record cites its SRD page
        // ---
        Assert.NotNull(maybe);
        Assert.Empty(problems);
        Assert.Equal(3, fireball.Level);
        Assert.Equal("fey", goblin.Type);
        Assert.True(page > 0);
    }

    [Fact]
    public void Snippet2_BuildCharactersAndMonsters()
    {
        var rules = Kit.Rules;
        // --- README: "2. Build characters and spawn monsters"
        Creature rogue = CharacterBuilder.Quick(rules, "halfling", "rogue", id: "pc.nim", name: "Nim", playerControlled: true);

        var spec = new CharacterSpec
        {
            Id = "pc.brenna", Name = "Brenna", Species = "dwarf", Class = "cleric", Background = "acolyte", Level = 3,
            Abilities = new AbilityScores(14, 8, 13, 10, 15, 12),      // before the background's increases
            Skills = new() { "medicine", "history" },
        };
        Creature? cleric = CharacterBuilder.Build(rules, spec, out List<string> problems);   // null + reasons when illegal

        Creature goblin = rules.SpawnMonster("goblin_warrior", id: "m.goblin1", name: "Snaggle");
        // ---
        Assert.NotNull(cleric);
        Assert.Empty(problems);
        Assert.Equal(3, cleric!.Level);
        Assert.Equal("life", cleric.SubclassId);
        Assert.Equal(10, goblin.Hp);
        Assert.Equal(Size.Small, rogue.Size);

        // --- README: "Level up"
        var ctx = RulesContext.CreateOpenField(rules, new[] { rogue }, new Rng(1));
        Progression.AwardXp(ctx, rogue, 300);
        if (Progression.CanLevelUp(rules, rogue))
        {
            List<string> errors = Progression.LevelUp(rules, rogue, new LevelUpChoices(), ctx);   // empty choices = class defaults
            Assert.Empty(errors);
        }
        // ---
        Assert.Equal(2, rogue.Level);
    }

    [Fact]
    public void Snippet3_ChecksOutsideCombat()
    {
        var rules = Kit.Rules;
        var rogue = CharacterBuilder.Quick(rules, "halfling", "rogue", "pc.nim");
        var guard = rules.SpawnMonster("guard", "npc.guard");
        // --- README: "3. The context, checks and saves"
        var ctx = RulesContext.CreateOpenField(rules, new[] { rogue, guard }, new Rng(seed: 42));

        D20Result pick = Checks.SkillCheck(ctx, rogue, "sleight_of_hand", dc: 15, new RollOptions { ToolId = "thieves_tools" });
        D20Result save = Checks.SavingThrow(ctx, rogue, Ability.Dex, dc: 13);
        int passive = Stats.PassivePerception(rules, guard);
        InfluenceResult talk = Social.Influence(ctx, rogue, guard, "deception", stance: "hesitant");

        foreach (GameEvent e in ctx.Events) { _ = e.Type; _ = e.Text; }   // everything that happened, in order
        // ---
        Assert.Equal(pick.Total >= 15, pick.Success);
        Assert.NotEmpty(pick.AdvantageReasons);                         // skill + tool proficiency
        Assert.NotNull(talk.Check);
        Assert.Equal(12, passive);
        Assert.Equal("save", save.Kind);
        Assert.True(ctx.Events.Count >= 3);
    }

    [Fact]
    public void Snippet4_RunAFight()
    {
        var rules = Kit.Rules;
        // --- README: "4. Run a fight"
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
        // ---
        Assert.Contains(outcome, new[] { "victory", "defeat", "stalemate", "ended" });
        Assert.NotNull(ctx.Events.Last(RuleEvents.CombatEnded));
    }

    [Fact]
    public void Snippet5_CommandsByHand()
    {
        var rules = Kit.Rules;
        var cleric = CharacterBuilder.Quick(rules, "human", "cleric", "pc", level: 3);
        var ally = CharacterBuilder.Quick(rules, "human", "fighter", "ally");
        var ogre = rules.SpawnMonster("ogre", "ogre");
        cleric.Pos = new GridPos(5, 5); ally.Pos = new GridPos(5, 6); ogre.Pos = new GridPos(8, 5);
        var ctx = RulesContext.CreateOpenField(rules, new[] { cleric, ally, ogre }, new Rng(3));
        cleric.InitiativeBonusOverride = 100;
        CombatEngine.StartEncounter(ctx, new[] { "pc", "ally", "ogre" });
        ally.Hp = 2;
        // --- README: "5. Commands"
        CommandResult r;
        r = CombatEngine.Execute(ctx, CombatCommand.Move("pc", new[] { new GridPos(6, 5), new GridPos(7, 5) }));
        r = CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "ogre", "mace"));
        r = CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "healing_word", new[] { "ally" }, slotLevel: 1));
        r = CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "guiding_bolt", new[] { "ogre" }));
        //   → r.Ok == false, r.Error == "Only one spell slot can be expended per turn."
        r = CombatEngine.Execute(ctx, CombatCommand.EndTurn("pc"));
        // ---
        Assert.True(r.Ok);
        Assert.True(ally.Hp > 2);
        Assert.Equal(new GridPos(7, 5), cleric.Pos);
    }

    [Fact]
    public void Snippet6_ImprovisedActions()
    {
        var rules = Kit.Rules;
        var rogue = CharacterBuilder.Quick(rules, "halfling", "rogue", "pc");
        var ogre = rules.SpawnMonster("ogre", "ogre");
        rogue.Pos = new GridPos(5, 5); ogre.Pos = new GridPos(6, 5);
        var ctx = RulesContext.CreateOpenField(rules, new[] { rogue, ogre }, new Rng(11));
        rogue.InitiativeBonusOverride = 100;
        CombatEngine.StartEncounter(ctx, new[] { "pc", "ogre" });
        // --- README: "6. Improvised actions (the DM's free-form rulings)"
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
        // ---
        Assert.Empty(problems);
        Assert.True(r.Ok, r.Error);
        Assert.NotNull(r.Events.Last(RuleEvents.ImprovisedResolved));
    }

    [Fact]
    public void Snippet7_RestsAndSaveGames()
    {
        var rules = Kit.Rules;
        var wizard = CharacterBuilder.Quick(rules, "elf", "wizard", "pc.w", level: 3);
        var fighter = CharacterBuilder.Quick(rules, "orc", "fighter", "pc.f", level: 3);
        var ctx = RulesContext.CreateOpenField(rules, new[] { wizard, fighter }, new Rng(5));
        fighter.Hp = 9;
        // --- README: "7. Rests, travel and time"
        RestResult shortRest = Resting.ShortRest(ctx, new[] { wizard, fighter },
            new Dictionary<string, RestChoices> { ["pc.f"] = new() { HitDice = 1 } });
        TravelResult leg = Exploration.Travel(ctx, "normal", minutes: 120);       // 6 miles; the clock advances
        RestResult longRest = Resting.LongRest(ctx, new[] { wizard, fighter });
        Lifecycle.AdvanceTime(ctx, 10);                                             // expires minute-based effects
        // ---
        Assert.True(shortRest.Ok && longRest.Ok);
        Assert.Equal(6.0, leg.Miles, 3);
        Assert.Equal(fighter.MaxHp, fighter.Hp);

        // --- README: "8. Saving and loading"
        string creatureJson = Json.Serialize(wizard);
        Creature sameWizard = Json.Deserialize<Creature>(creatureJson);
        string rngJson = Json.Serialize(ctx.Rng);                                   // the dice stream is state too
        string? encounterJson = ctx.Encounter is null ? null : Json.Serialize(ctx.Encounter);
        // Restore: new RulesContext(rules, creatures, map, rng) { Encounter = …, WorldMinutes = …, NextSeq = … }
        // ---
        Assert.Equal(creatureJson, Json.Serialize(sameWizard));
        Assert.NotEmpty(rngJson);
        Assert.Null(encounterJson);
    }

    [Fact]
    public void EveryReadmeCodeBlock_IsMirroredInThisFile()
    {
        string root = Path.GetFullPath(Path.Combine(Kit.RulepackDir, "..", ".."));
        string readme = File.ReadAllText(Path.Combine(root, "engine", "src", "Dm.Core", "Rules", "README.md"));
        string self = File.ReadAllText(Path.Combine(root, "engine", "tests", "Dm.Core.Tests", "Rules", "ReadmeSnippetsTests.cs"));
        static string Squash(string text) => string.Join("\n", text.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
        string mine = Squash(self);
        var blocks = System.Text.RegularExpressions.Regex.Matches(readme, "```csharp\n(.*?)```", System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(blocks.Count >= 8, "The API guide lost its code blocks.");
        foreach (System.Text.RegularExpressions.Match b in blocks)
            Assert.True(mine.Contains(Squash(b.Groups[1].Value)), "README code block not mirrored in ReadmeSnippetsTests.cs:\n" + b.Groups[1].Value);
    }
}
