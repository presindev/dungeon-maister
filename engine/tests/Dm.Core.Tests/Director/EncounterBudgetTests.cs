using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Director;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>
/// A fight the DM starts fits the policy pack's encounter budget (section "encounter_budget": the SRD 5.2.1 p.202
/// table; the lower ceiling for one or two low-level characters is research-provisional).
/// </summary>
public class EncounterBudgetTests
{
    private static string Ambush(params string[] statBlocks)
    {
        var plan = PlanObject("They come at you out of the dark between the sledges.", "none");
        var effects = (JsonArray)plan["effects"]!;
        var ids = new List<string>();
        for (int i = 0; i < statBlocks.Length; i++)
        {
            string id = $"new:foe{i}";
            ids.Add(id);
            effects.Add(Effect("spawn_creature", ("new_id", id), ("stat_block", statBlocks[i]), ("where", "near:pc:mara_voss"), ("attitude", "hostile")));
        }
        effects.Add(Effect("start_encounter", ("hostile_ids", Ids(ids.ToArray())), ("tactics", "aggressive")));
        return plan.ToJsonString();
    }

    [Fact]
    public void The_budget_is_the_rulepack_table_under_the_packs_ceilings()
    {
        using var h = StartAsync().GetAwaiter().GetResult();
        var enc = h.Session.Packs.Policy.Encounters;
        var table = h.Session.Packs.Rules.Tables.EncounterXpBudgets;
        Assert.True(enc.Enabled);
        Assert.Equal(20, table.Count);   // SRD 5.2.1 p.202, from the rulepack
        // one level 1 character: Low, and never more than two to one
        Assert.Equal((50, "low", 2), enc.BudgetFor(table, 1, 1));
        Assert.Equal((100, "low", 4), enc.BudgetFor(table, 1, 2));
        // three characters, or level 3: the SRD ceiling
        Assert.Equal((300, "high", 0), enc.BudgetFor(table, 1, 3));
        Assert.Equal((400, "high", 0), enc.BudgetFor(table, 3, 1));
    }

    [Fact]
    public async Task A_lone_level_one_hero_is_not_ambushed_by_more_than_the_budget()
    {
        using var h = await StartAsync();
        var s = h.Session;
        Assert.Single(s.State.PartyIds);
        // a tough is 100 XP: twice the budget of one level 1 character. The repair brings one giant rat instead.
        h.Model.Enqueue(Ambush("tough"));
        h.Model.Enqueue(Ambush("giant_rat"));
        var r = Result(await h.Text("I step between the sledges."));
        Assert.True(r.Ok, r.Error);
        Assert.Contains("ENCOUNTER_OVER_BUDGET", r.Rejections);
        Assert.Equal(GameMode.Combat, r.View!.Mode);
        Assert.Single(s.State.Creatures.Values, c => c.Attitude == Dm.Core.Rules.Attitude.Hostile && !c.Dead);
    }

    [Fact]
    public async Task Three_weak_foes_against_one_are_too_many_even_inside_the_xp()
    {
        using var h = await StartAsync();
        var s = h.Session;
        s.State.Player.Level = 2;   // budget 100 XP: three giant rats (75 XP) fit the XP but not the two-to-one cap
        h.Model.Enqueue(Ambush("giant_rat", "giant_rat", "giant_rat"));
        h.Model.Enqueue(Ambush("giant_rat", "giant_rat"));
        var r = Result(await h.Text("I step between the sledges."));
        Assert.True(r.Ok, r.Error);
        Assert.Contains("ENCOUNTER_OVER_BUDGET", r.Rejections);
        Assert.Equal(2, s.State.Creatures.Values.Count(c => c.Attitude == Dm.Core.Rules.Attitude.Hostile && !c.Dead));
    }

    [Fact]
    public async Task The_dm_is_told_the_budget_before_it_plans()
    {
        using var h = await StartAsync();
        string prompt = h.Session.PreviewPrompt("I look around.");
        Assert.Contains("Encounter budget: a fight you start may bring at most 50 XP", prompt);
        Assert.Contains("giant_rat 25", prompt);
    }

    private static string Hooks()
    {
        var plan = PlanObject("A man comes over the sledges, hook first.", "none");
        var effects = (JsonArray)plan["effects"]!;
        effects.Add(Effect("spawn_creature", ("new_id", "new:dog"), ("stat_block", "mastiff"), ("where", "near:pc:mara_voss"), ("attitude", "friendly")));
        effects.Add(Effect("spawn_creature", ("new_id", "new:hooker"), ("stat_block", "bandit"), ("where", "near:pc:mara_voss"), ("attitude", "hostile"), ("armed_with", "fleshing hook")));
        effects.Add(Effect("start_encounter", ("hostile_ids", Ids("new:hooker"))));
        return plan.ToJsonString();
    }

    [Fact]
    public async Task A_friendly_beast_fights_beside_the_party_and_a_foe_fights_with_what_the_story_put_in_his_hand()
    {
        using var h = await StartAsync();
        var s = h.Session;
        s.State.Story.Bible.ContentBounds.StatBlocks.AddRange(new[] { "mastiff", "bandit" });
        h.Model.Enqueue(Hooks());
        var r = Result(await h.Text("I step between the sledges."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Equal(GameMode.Combat, r.View!.Mode);
        var dog = s.State.Creatures.Values.Single(c => c.TemplateId == "mastiff");
        var foe = s.State.Creatures.Values.Single(c => c.TemplateId == "bandit");
        Assert.Equal("party", s.State.Encounter!.Find(dog.Id)!.Side);
        Assert.Null(s.State.Encounter.Find("npc:drover"));   // a bystander is not drawn in
        var attack = Assert.Single(foe.Actions, a => a.Attack is not null);
        Assert.Equal("Fleshing hook", attack.Name);
        Assert.DoesNotContain(foe.Inventory, i => i.ItemId is "scimitar" or "light_crossbow");
    }

    [Fact]
    public async Task A_friend_who_falls_at_the_partys_side_is_knocked_out_and_not_killed()
    {
        using var h = await StartAsync();
        var s = h.Session;
        s.State.Story.Bible.ContentBounds.StatBlocks.AddRange(new[] { "mastiff", "bandit" });
        h.Model.Enqueue(Hooks());
        await h.Text("I step between the sledges.");
        var dog = s.State.Creatures.Values.Single(c => c.TemplateId == "mastiff");
        var ctx = new Dm.Core.Rules.RulesContext(s.Packs.Rules, s.State.Creatures, s.State.Map, s.State.Rng.Get(Dm.Core.Common.RngStreams.Mechanics)) { Encounter = s.State.Encounter };
        Dm.Core.Rules.Health.ApplyDamage(ctx, dog, new[] { new Dm.Core.Rules.DamagePacket(dog.Hp, "slashing") }, new Dm.Core.Rules.DamageOptions());
        Assert.False(dog.Dead);
        Assert.True(dog.KnockedOut);
    }

    private static string Strike(string resolution = "auto_success")
    {
        var plan = PlanObject("You go in low, blade first.", resolution, actor: "pc:mara_voss");
        ((JsonArray)plan["interpretation"]!["acts"]!)[0]!["target_ids"] = Ids("npc:drover");
        ((JsonArray)plan["effects"]!).Add(Effect("start_encounter", ("hostile_ids", Ids("npc:drover"))));
        return plan.ToJsonString();
    }

    [Fact]
    public async Task The_player_may_pick_a_fight_above_the_budget_once_they_know_what_they_face()
    {
        using var h = await StartAsync();
        var s = h.Session;
        s.State.Creatures["npc:drover"].XpValue = 200;
        s.State.Story.DrewBlood.Add("npc:drover");
        h.Model.Enqueue(Strike());
        var ask = PlanObject("She is twice your weight, and the axe is already up.", "ask_player", actor: "pc:mara_voss");
        ask["question"] = "She is stronger than you and you may well lose. Do you go through with it?";
        h.Model.Enqueue(ask.ToJsonString());
        var first = Result(await h.Text("I'm lunging at the drover, blade low."));
        Assert.True(first.Ok, first.Error + string.Join(" ", first.Rejections));
        Assert.Contains("OUTMATCHED", first.Rejections);
        Assert.DoesNotContain("ENCOUNTER_OVER_BUDGET", first.Rejections);
        Assert.NotEqual(GameMode.Combat, s.Mode);
        h.Model.Enqueue(Strike());
        var second = Result(await h.Text("Yes, I go through with it."));
        Assert.True(second.Ok, second.Error + string.Join(" ", second.Rejections));
        Assert.Empty(second.Rejections);
        Assert.Equal(GameMode.Combat, s.Mode);
    }
}

/// <summary>A reaction offered to a player-controlled creature during an enemy's turn waits for the player.</summary>
public class PlayerReactionTests
{
    [Fact]
    public async Task The_ai_does_not_answer_the_players_shield_prompt()
    {
        using var h = await StartAsync("wizard");
        var s = h.Session;
        var hero = s.State.Player;
        if (!hero.PreparedSpells.Contains("shield")) hero.PreparedSpells.Add("shield");
        var plan = PlanObject("Something grey and fast comes out from under the sledge.", "none");
        var effects = (JsonArray)plan["effects"]!;
        effects.Add(Effect("spawn_creature", ("new_id", "new:rat"), ("stat_block", "giant_rat"), ("where", "near:" + hero.Id), ("attitude", "hostile")));
        effects.Add(Effect("start_encounter", ("hostile_ids", Ids("new:rat")), ("tactics", "aggressive")));
        h.Model.Enqueue(plan.ToJsonString());
        Assert.Equal(GameMode.Combat, Result(await h.Text("I step between the sledges.")).View!.Mode);

        int slots = hero.ResourceLeft("spell_slot_1");
        bool offered = false;
        for (int guard = 0; guard < 200 && s.Mode == GameMode.Combat && !offered; guard++)
        {
            hero.Hp = hero.MaxHp;   // stay standing: this is about the prompt, not the fight
            if (s.View().Combat!.Reaction is { } prompt)
            {
                offered = true;
                Assert.Equal(hero.Id, prompt.DeciderId);
                Assert.Contains("shield", prompt.Options);
                // nothing was decided for the player: no Shield is up, and declining is still possible
                Assert.DoesNotContain(hero.Effects, e => e.Label == "Shield" || e.Key == "shield");
                Assert.Equal(slots, hero.ResourceLeft("spell_slot_1"));
                Assert.True(s.AnswerReaction(false).Ok);
                break;
            }
            Assert.True(s.EndTurn().Ok);
        }
        Assert.True(offered, "the rat never hit inside Shield's window in 200 turns");
    }
}
