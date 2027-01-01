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

    [Theory]
    [InlineData("A hired man, wet to the thighs, with a bare curved blade.", "Curved blade")]
    [InlineData("A hired man of the hall with a crossbow.", "Crossbow")]
    [InlineData("A man with a knife and a bow.", null)]
    public async Task A_newcomer_fights_with_the_one_weapon_he_is_described_with(string look, string? weapon)
    {
        using var h = await StartAsync();
        h.Session.State.Story.Bible.ContentBounds.StatBlocks.Add("bandit");
        var come = PlanObject("Somebody wades up.", "none");
        ((JsonArray)come["effects"]!).Add(Effect("spawn_creature", ("new_id", "new:man"), ("stat_block", "bandit"), ("one_line", look), ("where", "near:pc:mara_voss"), ("attitude", "indifferent")));
        h.Model.Enqueue(come.ToJsonString());
        Assert.True(Result(await h.Text("I wait.")).Ok);
        var attacks = h.Session.State.Creatures.Values.Single(c => c.TemplateId == "bandit").Actions.Where(a => a.Attack is not null).Select(a => a.Name).ToList();
        if (weapon is null) Assert.Equal(2, attacks.Count); else Assert.Equal(weapon, Assert.Single(attacks));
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

    /// <summary>A passage one cell wide: the hero, the drover in the middle, a man with a hook; one free cell behind the hero.</summary>
    private static async Task<Harness> Passage(bool nook)
    {
        var h = await StartAsync();
        var s = h.Session;
        s.State.Story.Bible.ContentBounds.StatBlocks.Add("bandit");
        var come = PlanObject("A man with a hook stands across the sledges.", "none");
        ((JsonArray)come["effects"]!).Add(Effect("spawn_creature", ("new_id", "new:hooker"), ("stat_block", "bandit"), ("where", "near:pc:mara_voss"), ("attitude", "indifferent"), ("armed_with", "fleshing hook")));
        h.Model.Enqueue(come.ToJsonString());
        Assert.True(Result(await h.Text("I step between the sledges.")).Ok);
        var foe = s.State.Creatures.Values.Single(c => c.TemplateId == "bandit");
        s.State.Story.DrewBlood.Add(foe.Id);
        var map = s.State.Map;
        var hero = s.State.Player.Pos;
        int step = hero.X + 6 < map.Width ? 1 : -1;
        Dm.Core.Common.GridPos At(int dx) => new(hero.X + step * dx, hero.Y);
        var floor = new HashSet<Dm.Core.Common.GridPos> { At(0), At(1), At(2), At(3) };
        if (nook) floor.Add(At(-1));
        var ground = map.At(hero);
        map.Objects.Clear();
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                var p = new Dm.Core.Common.GridPos(x, y);
                map.At(p) = ground;
                if (!floor.Contains(p)) map.At(p).Kind = Dm.Core.World.TileKind.Wall;
            }
        foreach (var c in s.State.Creatures.Values.Where(c => c.Id != s.State.PlayerId && c.Id != foe.Id && c.Id != "npc:drover")) c.LocationId = "";
        s.State.Creatures["npc:drover"].Pos = At(1);
        s.State.Creatures["npc:drover"].Attitude = Dm.Core.Rules.Attitude.Friendly;
        foe.Pos = At(3);
        var fight = PlanObject("He comes on, hook first.", "auto_success", actor: "pc:mara_voss");
        ((JsonArray)fight["effects"]!).Add(Effect("start_encounter", ("hostile_ids", Ids(foe.Id))));
        h.Model.Enqueue(fight.ToJsonString());
        var r = Result(await h.Text("I wave him on."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        return h;
    }

    [Fact]
    public async Task A_bystander_in_the_only_way_makes_room_for_the_fight()
    {
        using var h = await Passage(nook: true);
        var s = h.Session;
        for (int i = 0; i < 3 && s.Mode == GameMode.Combat; i++) s.EndTurn();
        Assert.Contains(h.Store.ReadEvents(s.CampaignId, s.BranchId, 0, 100000), e => e.Type == "move" && e.Json.Contains("scrambles out of the way"));
        Assert.Contains(h.Store.ReadEvents(s.CampaignId, s.BranchId, 0, 100000), e => e.Type == "attack.rolled");
    }

    [Fact]
    public async Task A_fight_in_which_nobody_can_reach_anybody_ends_by_itself()
    {
        using var h = await Passage(nook: false);
        var s = h.Session;
        int rounds = 0;
        while (s.Mode == GameMode.Combat && rounds++ < 12) s.EndTurn();
        Assert.NotEqual(GameMode.Combat, s.Mode);
        Assert.InRange(rounds, 1, 8);
        Assert.Contains(s.State.PendingBeats, b => b.Kind == "combat_end" && b.Detail == "stalemate");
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

    [Fact]
    public async Task A_foe_the_player_goes_for_need_not_be_in_the_maps_line_of_sight()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var map = s.State.Map;
        var hero = s.State.Player.Pos;
        int step = hero.X + 5 < map.Width ? 1 : -1;
        Dm.Core.Common.GridPos At(int dx) => new(hero.X + step * dx, hero.Y);
        var ground = map.At(hero);
        map.Objects.Clear();
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                var p = new Dm.Core.Common.GridPos(x, y);
                map.At(p) = ground;
                if (p != At(0) && p != At(3)) map.At(p).Kind = Dm.Core.World.TileKind.Wall;
            }
        foreach (var c in s.State.Creatures.Values.Where(c => c.Id != s.State.PlayerId && c.Id != "npc:drover")) c.LocationId = "";
        var drover = s.State.Creatures["npc:drover"];
        drover.Pos = At(3);
        drover.XpValue = 200;
        s.State.Story.DrewBlood.Add("npc:drover");
        h.Model.Enqueue(PlanObject("Stone grates.", "none").ToJsonString());
        await h.Text("I listen.");
        Assert.Contains("NOT SEEN by the party", s.PreviewPrompt("I call out."));
        h.Model.Enqueue(Strike());
        var ask = PlanObject("She is twice your weight, and the axe is already up.", "ask_player", actor: "pc:mara_voss");
        ask["question"] = "She is stronger than you and you may well lose. Do you go through with it?";
        h.Model.Enqueue(ask.ToJsonString());
        var first = Result(await h.Text("I'm rushing the drover, blade first."));
        Assert.True(first.Ok, first.Error + string.Join(" ", first.Rejections));
        Assert.Contains("OUTMATCHED", first.Rejections);
        Assert.DoesNotContain("ENCOUNTER_OVER_BUDGET", first.Rejections);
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
