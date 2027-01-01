using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>Losing a fight is never free (policy pack, section "defeat"; research-provisional).</summary>
public class DefeatTests
{
    private static string Ambush(string statBlock)
    {
        var plan = PlanObject("It comes at you out of the dark between the sledges.", "none");
        var effects = (JsonArray)plan["effects"]!;
        effects.Add(Effect("spawn_creature", ("new_id", "new:foe"), ("stat_block", statBlock), ("where", "near:pc:mara_voss"), ("attitude", "hostile")));
        effects.Add(Effect("start_encounter", ("hostile_ids", Ids("new:foe")), ("tactics", "aggressive")));
        return plan.ToJsonString();
    }

    /// <summary>The protagonist stands there at 1 hit point, passing every turn, until the fight is lost.</summary>
    private static void Lose(GameSession s)
    {
        s.State.Player.Hp = 1;
        foreach (var foe in s.State.Creatures.Values.Where(c => c.Attitude == Attitude.Hostile)) { foe.Hp = 500; foe.MaxHp = 500; }
        for (int guard = 0; guard < 400 && s.Mode == GameMode.Combat; guard++)
        {
            if (s.View().Combat!.Reaction is not null) { s.AnswerReaction(false); continue; }
            if (s.ActorToCommand() is null) break;
            s.State.Player.Hp = Math.Min(s.State.Player.Hp, 1);
            Assert.True(s.EndTurn().Ok);
        }
        Assert.NotEqual(GameMode.Combat, s.Mode);
    }

    [Fact]
    public async Task People_who_win_spare_the_fallen_and_the_dm_must_name_a_real_price()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(Ambush("bandit"));
        Assert.Equal(GameMode.Combat, (Result(await h.Text("I step between the sledges.")).View!).Mode);
        long before = s.State.WorldMinutes;
        long coins = s.State.Player.CoinsCp;
        Assert.True(coins > 100);
        Lose(s);

        Assert.Null(s.State.Ended);
        Assert.False(s.State.Player.Dead);
        Assert.Equal(1, s.State.Player.Hp);
        Assert.Equal(before + s.Packs.Policy.Defeat.HoursLost * 60, s.State.WorldMinutes);
        var beat = Assert.Single(s.State.PendingBeats, b => b.Kind == "defeat");
        Assert.Equal("at_mercy", beat.Detail);

        // A telling with no cost is sent back; one that takes the purse is accepted and the coins really go.
        h.Model.Enqueue(Plan("You wake under the sledge. Nothing seems to be missing."));
        var robbed = PlanObject("You wake under the sledge with your purse cut from your belt and a boot print on your chest.", "none");
        ((JsonArray)robbed["effects"]!).Add(Effect("transfer_coins", ("from_id", "pc:mara_voss"), ("coins_cp", 100)));
        h.Model.Enqueue(robbed.ToJsonString());
        var told = Result(await h.Beats());
        Assert.True(told.Ok, told.Error);
        Assert.Equal(1, told.Repairs);
        Assert.Contains("DEFEAT_NO_COST", told.Rejections);
        Assert.Contains("lies at the mercy", h.Model.Requests[^1].User);
        Assert.Contains("robbed", h.Model.Requests[^1].User);
        Assert.Equal(coins - 100, s.State.Player.CoinsCp);
        Assert.Contains("purse cut", string.Join(" ", told.Narration));
    }

    [Fact]
    public async Task If_the_dm_cannot_tell_the_defeat_the_engine_still_exacts_a_price()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(Ambush("bandit"));
        await h.Text("I step between the sledges.");
        Lose(s);
        int filled = s.State.Story.Trackers.Clocks.Sum(c => c.Filled);
        long coins = s.State.Player.CoinsCp;
        // No queued answers: the model is unavailable for this beat.
        var told = Result(await h.Beats());
        Assert.NotEmpty(told.Narration);
        Assert.True(s.State.Story.Trackers.Clocks.Sum(c => c.Filled) > filled || s.State.Player.CoinsCp < coins);
    }

    [Fact]
    public async Task A_friend_standing_by_does_not_watch_the_fallen_die()
    {
        using var h = await StartAsync();
        var s = h.Session;
        s.State.Creatures["npc:drover"].Attitude = Attitude.Friendly;
        h.Model.Enqueue(Ambush("wolf"));
        await h.Text("I step between the sledges.");
        s.State.Creatures["npc:drover"].Pos = s.State.Player.Pos;
        Lose(s);
        Assert.False(s.State.Player.Dead);
        Assert.Null(s.State.Ended);
        Assert.Equal(1, s.State.Player.Hp);
        var beat = Assert.Single(s.State.PendingBeats, b => b.Kind == "defeat");
        Assert.Equal("tended", beat.Detail);
        Assert.Contains("npc:drover", beat.EntityIds);
        Assert.DoesNotContain(h.Store.ReadEvents(s.CampaignId, s.BranchId), e => e.Type == RuleEvents.DeathSaveRolled);
        Assert.DoesNotContain(s.State.Creatures.Values, c => c.TemplateId == "wolf" && c.LocationId == s.State.CurrentLocationId);
    }

    [Fact]
    public async Task A_hero_who_drops_with_no_fight_running_does_not_lie_there_turn_after_turn()
    {
        using var h = await StartAsync();
        var s = h.Session;
        s.State.Player.Hp = 1;
        var fall = PlanObject("The ice gives and the sledge comes down on you.", "auto_success", actor: "pc:mara_voss");
        ((System.Text.Json.Nodes.JsonArray)fall["effects"]!).Add(Effect("damage", ("target_ids", Ids("pc:mara_voss")), ("dice", "1d4"), ("damage_type", "bludgeoning")));
        h.Model.Enqueue(fall.ToJsonString());
        var r = Result(await h.Text("I step onto the ice."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.NotEqual(GameMode.Combat, s.Mode);
        Assert.False(s.State.Player.Dead);
        Assert.Equal(1, s.State.Player.Hp);
        var beat = Assert.Single(s.State.PendingBeats, b => b.Kind == "defeat");
        Assert.Equal("tended", beat.Detail);
    }

    [Fact]
    public async Task What_gores_the_hero_in_the_dark_can_be_struck_at()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(Ambush("wolf"));
        await h.Text("I step between the sledges.");
        Assert.Equal(GameMode.Combat, s.Mode);
        var wolf = s.State.Creatures.Values.Single(c => c.TemplateId == "wolf");
        wolf.Hp = 500; wolf.MaxHp = 500;
        for (int guard = 0; guard < 40 && wolf.Pos.DistanceFeet(s.State.Player.Pos) > 5; guard++) Assert.True(s.EndTurn().Ok);
        s.State.Map.Ambience.BaseLight = "dark";
        foreach (var o in s.State.Map.Objects) o.State["lit"] = "false";
        foreach (var c in s.State.Creatures.Values) c.Effects.RemoveAll(e => e.Bright > 0 || e.Dim > 0);
        Assert.True(s.EndTurn().Ok);
        Assert.Contains(s.View().Creatures, c => c.Id == wolf.Id);
        var strike = s.GetLegalActions().First(a => a.Type == Dm.Core.Rules.Combat.CommandType.Attack && a.TargetIds.Contains(wolf.Id));
        var cmd = strike.ToCommand(s.ActorToCommand()!);
        cmd.TargetId = wolf.Id;
        var done = s.ExecuteCombat(cmd);
        Assert.True(done.Ok, done.Error);
        Assert.Contains(h.Store.ReadEvents(s.CampaignId, s.BranchId), e => e.Type == "attack.rolled" && e.Json.Contains("cannot see target"));
        // It has bitten: wherever it backs off to in the dark, it has given itself away.
        Assert.Contains(h.Store.ReadEvents(s.CampaignId, s.BranchId), e => e.Type == "attack.rolled" && e.Json.Contains($"\"actor_id\":\"{wolf.Id}\""));
        var hero = s.State.Player.Pos;
        wolf.Pos = new Dm.Core.Common.GridPos(hero.X + 8 < s.State.Map.Width ? hero.X + 8 : hero.X - 8, hero.Y);
        Assert.Contains(s.View().Creatures, c => c.Id == wolf.Id);
    }

    [Fact]
    public async Task Beasts_leave_the_fallen_to_their_death_saves()
    {
        // Same seed, same dice: the outcome is whatever the death saving throws say, and it is one of exactly two.
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(Ambush("wolf"));
        await h.Text("I step between the sledges.");
        // Nobody here is a friend: with one standing by, the fallen are tended instead.
        foreach (var c in s.State.Creatures.Values.Where(c => c.Id != s.State.PlayerId && c.Attitude == Attitude.Friendly)) c.Attitude = Attitude.Indifferent;
        Lose(s);
        if (s.State.Player.Dead)
        {
            Assert.NotNull(s.State.Ended);
            Assert.Equal("end:fallen", s.State.Ended!.EndingId);
            Assert.DoesNotContain(s.State.PendingBeats, b => b.Kind == "defeat");
        }
        else
        {
            Assert.Null(s.State.Ended);
            Assert.Equal(1, s.State.Player.Hp);
            var beat = Assert.Single(s.State.PendingBeats, b => b.Kind == "defeat");
            Assert.Equal("left_for_dead", beat.Detail);
            // The wolf did not wait around.
            Assert.DoesNotContain(s.State.Creatures.Values, c => c.TemplateId == "wolf" && c.LocationId == s.State.CurrentLocationId);
        }
        // Either way the dice were rolled in the open.
        Assert.Contains(h.Store.ReadEvents(s.CampaignId, s.BranchId), e => e.Type == RuleEvents.DeathSaveRolled || e.Type == RuleEvents.CreatureDied || e.Type == RuleEvents.CreatureStabilized);
    }
}
