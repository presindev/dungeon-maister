using Dm.Core.Director;
using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Story.Memory;
using Xunit;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>The whole loop with a scripted model: new campaign → exploration → free text → travel → combat → rest → save → fork.</summary>
public class SessionFlowTests
{
    private const string Hero = "pc:mara_voss";

    [Fact]
    public async Task New_campaign_builds_everything_and_delivers_the_opening()
    {
        using var h = await StartAsync();
        var s = h.Session;
        Assert.Empty(h.Created.Notes);
        Assert.True(h.Created.Opening!.Ok);
        Assert.Equal("open_scene", h.Created.Opening.Task);
        Assert.Contains(OpeningNarration, h.Created.Opening.Narration);
        Assert.True(s.State.OpeningDelivered);
        Assert.False(s.HasPendingBeats);
        // The DM is asked to tell the player what their character came for.
        Assert.Contains(h.Model.Requests, r => r.User.Contains("what they have come to do") && r.User.Contains(s.State.Story.Bible.Opening.OpeningThread));
        Assert.Equal(GameMode.Exploration, s.Mode);
        Assert.Equal("loc:moorings", s.State.CurrentLocationId);
        Assert.Single(s.State.Locations);
        var view = s.View();
        Assert.Single(view.Party);
        Assert.Equal("Mara Voss", view.Party[0].Sheet.Name);
        Assert.Equal("fighter", view.Party[0].Sheet.ClassId);
        // The people the opening names stand where the protagonist can see them.
        foreach (var id in s.State.Story.Bible.Opening.PresentNpcIds) Assert.Contains(view.Creatures, c => c.Id == id);
        // Companion candidates are full characters but have not joined.
        var drover = s.State.Creatures["npc:drover"];
        Assert.NotNull(drover.ClassId);
        Assert.DoesNotContain("npc:drover", s.State.PartyIds);
        // The opening went through the stable prefix (charter first) and was recorded.
        var first = h.Model.Requests[0];
        Assert.Equal("dm_turn", first.Role);
        Assert.StartsWith("# You are the Dungeon Master", first.StablePrefix[0]);
        Assert.Contains(s.State.Story.Transcript.Items, u => u.Text == OpeningNarration);
        Assert.Contains(s.View().RecentJournal, j => j.Text == OpeningNarration);
        // Saved: a second session sees the same state.
        using var again = h.Reopen();
        Assert.Equal(s.State.Serialize(), again.State.Serialize());
    }

    [Fact]
    public async Task Moving_walks_the_leader_reveals_the_map_and_saves()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var start = s.State.Leader.Pos;
        int exploredBefore = s.State.Map.Explored.Count(x => x);
        long rev = s.Revision;
        var o = h.Walk(4);
        Assert.NotEqual(start, s.State.Leader.Pos);
        Assert.Contains(o.Events, e => e.Type == RuleEvents.Moved && e.ActorId == Hero);
        Assert.Equal(rev + 1, s.Revision);
        Assert.True(s.State.Map.Explored.Count(x => x) >= exploredBefore);
        Assert.Equal(s.Revision, o.View.Revision);
        // Off the map and unreachable targets are refused without changing anything.
        var bad = s.MoveTo(new GridPos(-3, 2));
        Assert.False(bad.Ok);
        Assert.Equal(rev + 1, s.Revision);
        using var again = h.Reopen();
        Assert.Equal(s.State.Leader.Pos, again.State.Leader.Pos);
    }

    private static string CheckPlan(int dc, string risk = "low")
    {
        var plan = PlanObject("You set your shoulder to the frozen sledge and heave.", "check", actor: Hero);
        var success = Branch("The runners crack free of the ice and the sledge lurches forward.",
            Effect("grant_inspiration", ("target_ids", Ids(Hero)), ("reason", "a fine heave")));
        ((JsonArray)success["proposals"]!).Add(new JsonObject
        {
            ["kind"] = "establish_fact", ["subject"] = "loc:moorings", ["predicate"] = "describes", ["value"] = "one sledge has been broken free of the ice",
            ["visibility"] = "party", ["quote"] = "The runners crack free of the ice",
        });
        var failure = Branch("Your boots skid; the sledge does not move and your shoulder pays for it.",
            Effect("damage", ("target_ids", Ids(Hero)), ("dice", "1d4"), ("damage_type", "bludgeoning")));
        plan["check"] = Check(Hero, "str", "athletics", dc, risk, success, failure);
        return plan.ToJsonString();
    }

    [Fact]
    public async Task A_check_rolls_after_both_branches_are_fixed_and_applies_the_success_branch()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(CheckPlan(5));
        var updates = await h.Text("I put my shoulder to the stuck sledge and shove it free.");
        var r = Result(updates);
        Assert.True(r.Ok, r.Error);
        Assert.Equal("check", r.Resolution);
        Assert.Equal("success", r.Outcome);
        Assert.NotNull(r.Roll);
        Assert.True(r.Roll!.Success);
        Assert.Null(r.Roll.Dc);   // DC numbers are hidden unless the setting is on
        Assert.Equal("Very easy", r.Check!.Difficulty);
        // Order: lead-in narration, the check, the roll, then the outcome.
        var kinds = updates.Select(u => u.Kind).Where(k => k is TurnUpdateKind.Narration or TurnUpdateKind.CheckRolling or TurnUpdateKind.RollResult).ToList();
        Assert.Equal(new[] { TurnUpdateKind.Narration, TurnUpdateKind.CheckRolling, TurnUpdateKind.RollResult, TurnUpdateKind.Narration }, kinds);
        Assert.True(s.State.Player.HeroicInspiration);
        Assert.Equal(s.State.Player.MaxHp, s.State.Player.Hp);
        // The fact from the success branch is canon; the failure branch left no trace.
        Assert.Contains(s.State.Story.Facts.Live(), f => f.Subject == "loc:moorings" && f.Value == "one sledge has been broken free of the ice");
        Assert.Contains(r.Events, e => e.Type == RuleEvents.CheckRolled);
        Assert.Single(s.State.Rulings);
        Assert.Equal("athletics", s.State.Rulings[0].Skill);
        // The model was never shown a roll: one call, made before the dice.
        Assert.Equal(2, h.Model.Requests.Count);
        Assert.DoesNotContain("d20", h.Model.Requests[1].User);
    }

    [Fact]
    public async Task A_failed_check_applies_only_the_failure_branch()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(CheckPlan(30));
        var r = Result(await h.Text("I put my shoulder to the stuck sledge and shove it free."));
        Assert.True(r.Ok, r.Error);
        Assert.Equal("failure", r.Outcome);
        Assert.False(s.State.Player.HeroicInspiration);
        Assert.True(s.State.Player.Hp < s.State.Player.MaxHp);
        Assert.DoesNotContain(s.State.Story.Facts.Live(), f => f.Value == "one sledge has been broken free of the ice");
        Assert.Contains(r.Narration, n => n.StartsWith("Your boots skid"));
        Assert.DoesNotContain(r.Narration, n => n.StartsWith("The runners crack"));
    }

    [Theory]
    [InlineData("I walk over and stand between them and the door.", true)]
    [InlineData("I grab them by the wrist.", true)]
    [InlineData("I shout across the room: \"Come over to me!\"", false)]
    public async Task Laying_hands_on_someone_across_the_scene_walks_there_before_the_dice(string words, bool walks)
    {
        using var h = await StartAsync();
        var s = h.Session;
        var seen = s.View().Creatures.Select(c => c.Id).ToHashSet();
        var who = s.State.Creatures.Values.First(c => seen.Contains(c.Id) && c.Id != s.State.PlayerId && !s.State.Party.Contains(c) && !c.Dead && c.Attitude != Dm.Core.Rules.Attitude.Hostile);
        var from = s.State.Leader.Pos;
        var view = s.View();
        who.Pos = Enumerable.Range(0, view.Width * view.Height).Where(i => view.Visible[i]).Select(i => new GridPos(i % view.Width, i / view.Width))
            .First(p => s.State.Map.At(p).Walkable && p.DistanceFeet(from) is >= 20 and <= 40 && !s.State.Creatures.Values.Any(c => c.LocationId == s.State.CurrentLocationId && c.Pos == p)
                && !s.State.Map.ObjectsAt(p).Any());
        var plan = System.Text.Json.Nodes.JsonNode.Parse(CheckPlan(15, "high"))!;
        plan["interpretation"]!["acts"]![0]!["target_ids"] = Ids(who.Id);
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text(words));
        Assert.True(r.AwaitingStakes, r.Error + " " + string.Join(",", r.Rejections) + " " + r.Resolution + " " + string.Join(" | ", h.Model.Requests.TakeLast(1).Select(q => q.User[^Math.Min(900, q.User.Length)..])));
        Assert.Equal(walks, s.State.Leader.Pos.DistanceFeet(who.Pos) <= 5);
        Assert.Equal(!walks, s.State.Leader.Pos == from);
    }

    [Fact]
    public async Task A_bound_hero_must_get_loose_first_and_a_fallen_one_stands_up_to_walk()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var hero = s.State.Player;
        var plan = PlanObject("The irons close and a boot takes your legs away.", "auto_success");
        plan["effects"] = new System.Text.Json.Nodes.JsonArray(
            Effect("condition", ("target_ids", Ids(hero.Id)), ("condition", "restrained"), ("duration_minutes", 60)),
            Effect("condition", ("target_ids", Ids(hero.Id)), ("condition", "prone")));
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Result(await h.Text("I hold out my wrists.")).Ok);

        var from = hero.Pos;
        var goal = GridPos.Neighbours8.Select(d => from + d + d).First(p => s.State.Map.InBounds(p) && s.State.Map.At(p).Walkable && !s.State.Map.ObjectsAt(p).Any()
            && !s.State.Creatures.Values.Any(c => c.LocationId == hero.LocationId && c.Pos == p));
        var bound = s.MoveTo(goal);
        Assert.Contains("get loose", bound.Escalate ?? "");
        Assert.Equal(from, hero.Pos);

        var freed = PlanObject("The irons come off.", "auto_success");
        freed["effects"] = new System.Text.Json.Nodes.JsonArray(Effect("remove_condition", ("target_ids", Ids(hero.Id)), ("condition", "restrained")));
        h.Model.Enqueue(freed.ToJsonString());
        Assert.True(Result(await h.Text("I wait for the key.")).Ok);
        Assert.Contains("prone", s.View().Party[0].Conditions);
        Assert.True(s.MoveTo(goal).Ok);
        Assert.NotEqual(from, hero.Pos);
        Assert.DoesNotContain("prone", s.View().Party[0].Conditions);
    }

    [Fact]
    public async Task Weather_the_dm_brings_on_is_really_there_and_passes()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string own = s.View().Ambience.Weather;
        string turned = own == "storm" ? "rain" : "storm";
        var plan = PlanObject("The sky closes and it begins.", "none");
        plan["effects"] = new System.Text.Json.Nodes.JsonArray(Effect("set_weather", ("state", turned), ("duration_minutes", 60)));
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Result(await h.Text("I look at the sky.")).Ok);
        Assert.Equal(turned, s.View().Ambience.Weather);
        Assert.Equal(turned, CampaignState.Deserialize(s.State.Serialize()).Map.Ambience.Weather);

        var wait = PlanObject("You wait it out.", "auto_success");
        wait["effects"] = new System.Text.Json.Nodes.JsonArray(Effect("advance_time", ("minutes", 90)));
        h.Model.Enqueue(wait.ToJsonString());
        Assert.True(Result(await h.Text("I wait until it has passed.")).Ok);
        Assert.Equal(own, s.View().Ambience.Weather);
        Assert.Null(s.State.Map.Ambience.OwnWeather);
    }

    [Fact]
    public async Task Someone_lately_spoken_of_who_is_elsewhere_is_listed_as_not_here()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var who = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && !s.State.Party.Contains(c) && !c.Dead && s.State.Story.Register.Get(c.Id) is not null);
        s.State.Story.Transcript.Add("narration", null, "", $"{who.Name} turns toward you.", 0, "", 0);
        h.Model.Enqueue(Plan("Snow falls."));
        Assert.True(Result(await h.Text("I look around.")).Ok);
        Assert.DoesNotContain("Named lately but NOT here", h.Model.Requests[^1].User);
        who.LocationId = "loc:somewhere_else";
        h.Model.Enqueue(Plan("Snow falls still."));
        Assert.True(Result(await h.Text("I look around again.")).Ok);
        Assert.Contains($"brings them): {who.Name}", h.Model.Requests[^1].User);
    }

    [Fact]
    public async Task High_stakes_pause_and_withdrawing_changes_nothing()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(CheckPlan(30, "high"));
        var r = Result(await h.Text("I shove the sledge."));
        Assert.True(r.AwaitingStakes);
        Assert.Null(r.Roll);
        Assert.Equal(GameMode.Conversation, s.Mode);
        Assert.Equal("stakes", s.View().Pending!.Kind);
        Assert.Equal(s.State.Player.MaxHp, s.State.Player.Hp);
        // The stored plan never leaves the session.
        Assert.DoesNotContain("Your boots skid", Json.Serialize(s.View()));
        Assert.DoesNotContain("Your boots skid", Json.Serialize(r));

        var w = Result(await h.Stakes(false));
        Assert.Equal("withdrawn", w.Outcome);
        Assert.Null(s.State.Pending.Check);
        Assert.Equal(s.State.Player.MaxHp, s.State.Player.Hp);
        Assert.DoesNotContain(s.State.Rulings, x => x.Outcome is "failure" or "success");
        Assert.Equal(2, h.Model.Requests.Count);   // no model call for the withdrawal

        // Offered again and accepted: the dice decide, and the branch fixed beforehand is applied.
        h.Model.Enqueue(CheckPlan(30, "high"));
        Assert.True(Result(await h.Text("I shove the sledge after all.")).AwaitingStakes);
        var go = Result(await h.Stakes(true));
        Assert.Equal("failure", go.Outcome);
        Assert.True(s.State.Player.Hp < s.State.Player.MaxHp);
        Assert.Equal(3, h.Model.Requests.Count);   // and none for the go-ahead either
    }

    [Fact]
    public async Task Saying_go_in_words_accepts_the_stakes_and_other_actions_drop_them()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(CheckPlan(5, "high"));
        Assert.True(Result(await h.Text("I shove the sledge.")).AwaitingStakes);
        var go = Result(await h.Text("Go ahead"));
        Assert.Equal("success", go.Outcome);

        h.Model.Enqueue(CheckPlan(5, "high"));
        Assert.True(Result(await h.Text("I shove the next sledge.")).AwaitingStakes);
        h.Walk(2);
        Assert.Null(s.State.Pending.Check);
    }

    [Fact]
    public async Task An_answer_to_a_newcomer_is_not_heard_before_what_it_answers()
    {
        using var h = await Harness.StartAsync();
        var plan = PlanObject("A barge boy skids up from the gangplank.", "auto_success", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("spawn_creature", ("new_id", "new:boy"), ("stat_block", "commoner"), ("where", "near:" + Hero), ("name", "the barge boy")));
        ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = "new:boy", ["text"] = "Your oxen are not to be fetched. You can't say no." });
        ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = "npc:barge_mother", ["text"] = "Can't I? Watch me." });
        h.Model.Enqueue(plan.ToJsonString());
        var result = Result(await h.Text("I look for my other glove."));
        Assert.True(result.Ok, result.Error + string.Join(" ", result.Rejections));
        Assert.Equal(2, result.Speech.Count);
        Assert.StartsWith("Your oxen", result.Speech[0].Text);
        Assert.StartsWith("Can't I", result.Speech[1].Text);
    }

    [Fact]
    public async Task Somebody_who_went_away_comes_back_as_the_same_person()
    {
        using var h = await StartAsync();
        var s = h.Session;
        const string Barge = "npc:barge_mother";
        string name = s.State.Creatures[Barge].Name;
        var leaving = PlanObject("She stumps off down the gangway.", "auto_success", actor: Hero);
        ((JsonArray)leaving["effects"]!).Add(Effect("move_creature", ("target_ids", Ids(Barge)), ("where", "leave")));
        h.Model.Enqueue(leaving.ToJsonString());
        Assert.True(Result(await h.Text("I look at the ice.")).Ok);
        Assert.NotEqual(s.State.CurrentLocationId, s.State.Creatures[Barge].LocationId);

        var back = PlanObject("She stumps back up the gangway.", "auto_success", actor: Hero);
        ((JsonArray)back["effects"]!).Add(Effect("spawn_creature", ("new_id", "new:her"), ("stat_block", "commoner"), ("where", "near:" + Hero), ("name", name), ("role", "barge woman")));
        ((JsonArray)back["speech"]!).Add(new JsonObject { ["speaker_id"] = "new:her", ["text"] = "Still here, are you." });
        h.Model.Enqueue(back.ToJsonString());
        var r = Result(await h.Text("I look at the ice again."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Single(s.State.Creatures.Values, c => c.Name == name);
        Assert.Equal(s.State.CurrentLocationId, s.State.Creatures[Barge].LocationId);
        Assert.Equal(Barge, Assert.Single(r.Speech).SpeakerId);

        // At hand she is simply there; a good way off, the DM is told how far.
        string first = name.Split(' ')[0];
        Assert.DoesNotContain("not at the protagonist's side", s.PreviewPrompt($"{first}, stay close to me."));
        var her = s.State.Creatures[Barge];
        var far = Enumerable.Range(0, s.State.Map.Width).SelectMany(x => Enumerable.Range(0, s.State.Map.Height).Select(y => new Dm.Core.Common.GridPos(x, y)))
            .OrderByDescending(p => p.DistanceFeet(s.State.Leader.Pos)).First();
        her.Pos = far;
        Assert.Contains("not at the protagonist's side", s.PreviewPrompt($"{first}, stay close to me."));
    }

    [Fact]
    public async Task Effects_change_the_world_and_narration_alone_does_not()
    {
        using var h = await StartAsync();
        var s = h.Session;
        long coins = s.State.Player.CoinsCp;
        long theirs = s.State.Creatures["npc:barge_mother"].CoinsCp;

        // Narration that claims a payment without an effect moves no money.
        h.Model.Enqueue(Plan("You count three silver into her palm and she nods."));
        Assert.True(Result(await h.Text("I pay her three silver.")).Ok);
        Assert.Equal(coins, s.State.Player.CoinsCp);

        var plan = PlanObject("You count three silver into her palm; she tucks a brass tally into your glove and jerks her chin at the gangway. A boy with a boat-hook comes running.", "auto_success", actor: Hero);
        var effects = (JsonArray)plan["effects"]!;
        effects.Add(Effect("transfer_coins", ("coins_cp", 30), ("from_id", Hero), ("to_id", "npc:barge_mother")));
        effects.Add(Effect("give_item", ("to_id", Hero), ("item_name", "a brass tally"), ("one_line", "a stamped brass token the barge families honour")));
        effects.Add(Effect("set_attitude", ("target_ids", Ids("npc:barge_mother")), ("attitude", "friendly"), ("reason", "paid without haggling")));
        effects.Add(Effect("spawn_creature", ("new_id", "new:boy"), ("stat_block", "commoner"), ("where", "near:npc:barge_mother"), ("name", "the boat-hook boy"), ("one_line", "a barge boy with a boat-hook")));
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I pay her three silver for passage."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Equal(coins - 30, s.State.Player.CoinsCp);
        Assert.Equal(theirs + 30, s.State.Creatures["npc:barge_mother"].CoinsCp);
        Assert.Equal(Dm.Core.Rules.Attitude.Friendly, s.State.Creatures["npc:barge_mother"].Attitude);
        var tally = s.View().Party[0].StoryItems.Single();
        Assert.Equal("a brass tally", tally.Name);
        Assert.Equal(Hero, s.State.Story.Facts.LiveValue(tally.Id, Predicates.HeldBy));
        var boy = s.State.Creatures.Values.Single(c => c.Name == "the boat-hook boy");
        Assert.Equal(s.State.CurrentLocationId, boy.LocationId);
        Assert.True(s.State.Story.Register.Contains(boy.Id));
        Assert.Contains(r.Events, e => e.Type == SessionEvents.CoinsTransferred);
        Assert.Contains(r.Events, e => e.Type == SessionEvents.ItemTransferred);
        Assert.Contains(r.Events, e => e.Type == SessionEvents.CreatureSpawned);
        Assert.Contains(r.Events, e => e.Type == SessionEvents.AttitudeChanged);
    }

    [Theory]
    [InlineData("dead", "her husband, a lock-hand", "dead")]
    [InlineData(null, "Her late husband, a lock-hand drowned the night the gate gave way.", "dead")]
    [InlineData("elsewhere", "a cousin upriver", "alive")]
    public async Task Somebody_only_spoken_of_gets_a_name_but_no_body(string? presence, string oneLine, string status)
    {
        using var h = await StartAsync();
        var s = h.Session;
        int bodies = s.State.Creatures.Count;
        var plan = PlanObject("She counts on her fingers and says {new:kin} still owes her a step.");
        var p = new JsonObject { ["kind"] = "introduce_entity", ["entity_id"] = "new:kin", ["entity_kind"] = "npc", ["one_line"] = oneLine, ["role"] = "lock-hand" };
        if (presence is not null) p["presence"] = presence;
        ((JsonArray)plan["proposals"]!).Add(p);
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("Who owes you a step?"));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        var kin = s.State.Story.Register.Get("npc:lock_hand")!;
        Assert.Equal(bodies, s.State.Creatures.Count);
        Assert.DoesNotContain(kin.Id, s.State.Story.Scene.Present);
        Assert.Equal(status, s.State.Story.Facts.LiveValue(kin.Id, Predicates.Status));
        if (status == "dead") return;

        plan = PlanObject("The door bangs, and there he is.");
        ((JsonArray)plan["effects"]!).Add(Effect("spawn_creature", ("new_id", "new:arrival"), ("stat_block", "commoner"), ("where", "near:" + Hero), ("name", kin.Name)));
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Result(await h.Text("I wait by the door.")).Ok);
        Assert.True(s.State.Creatures.ContainsKey(kin.Id));
        Assert.Contains(kin.Id, s.State.Story.Scene.Present);
    }

    [Fact]
    public async Task The_engine_mints_names_for_people_the_dm_introduces()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var plan = PlanObject("A lamplighter comes down the towpath with her ladder. \"{new:lamp.short} to them as owe me,\" she says, and the name is {new:lamp}.", "none");
        ((JsonArray)plan["effects"]!).Add(Effect("spawn_creature", ("new_id", "new:lamp"), ("stat_block", "commoner"), ("role", "lamplighter"), ("where", "near:" + Hero)));
        ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = "new:lamp", ["text"] = "Mind the ice by the third barge." });
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I look down the towpath."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        var lamp = s.State.Creatures.Values.Single(c => s.State.Story.Register.Get(c.Id)?.Sheet?.Role == "lamplighter");
        Assert.DoesNotContain("{", r.Narration[0]);
        Assert.Contains(lamp.Name, r.Narration[0]);
        Assert.True(s.State.Story.Names.IsUsed(lamp.Name));
        Assert.Equal(lamp.Id, r.Speech.Single().SpeakerId);
        Assert.Equal(lamp.Name, r.Speech.Single().SpeakerName);

        // A name the model made up itself is refused, and with no repair available the turn falls back safely.
        h.Options.MaxRepairs = 0;
        h.Model.Enqueue(Plan("Old Zorbadok Fenwillow waves from the far barge."));
        var bad = Result(await h.Text("Who is on the far barge?"));
        Assert.False(bad.Ok);
        Assert.Contains("NAME_UNKNOWN", bad.Rejections);
    }

    [Fact]
    public async Task The_adventure_opens_among_its_people_and_the_way_in_is_remembered()
    {
        using var h = await StartAsync();
        var s = h.Session;
        foreach (string id in s.State.Story.Bible.Opening.PresentNpcIds)
        {
            var c = s.State.Creatures[id];
            Assert.Equal(s.State.CurrentLocationId, c.LocationId);
            Assert.True(c.Pos.DistanceTo(s.State.Leader.Pos) <= 8, $"{id} stands {c.Pos.DistanceTo(s.State.Leader.Pos)} cells away");
            Assert.Contains(id, s.State.Story.Scene.Present);
        }
        var map = s.State.Map;
        Assert.Contains(map.Spawns.Where(x => x.Tag == "party"), x => map.Explored[map.Index(x.Pos)]);
    }

    /// <summary>"The bridge is down; the reeve calls from the far bank": the party stands on this side, the reeve on that one, and nobody is an enemy on sight.</summary>
    [Fact]
    public async Task A_scene_over_the_water_has_its_people_on_both_banks()
    {
        string bible = File.ReadAllText(Path.Combine(Dm.Core.Tests.Story.TestPaths.RepoRoot, "docs", "showcase", "adventure-wow-001.json"));
        var node = System.Text.Json.Nodes.JsonNode.Parse(bible, documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })!;
        string start = (string)node["start_location_id"]!;
        var spec = node["locations"]!.AsArray().First(l => (string)l!["id"]! == start)!["spec"]!;
        string here = (string)node["opening"]!["zone_id"]!, caller = (string)node["opening"]!["present_npc_ids"]!.AsArray()[0]!;
        spec["features"] = new System.Text.Json.Nodes.JsonArray("broken_bridge");
        spec["zones"]!.AsArray().Add(System.Text.Json.Nodes.JsonNode.Parse("""{"id":"over","name":"The far bank","kind":"clearing","description":"Two bare posts.","size":"small"}"""));
        node["opening"]!["elsewhere"] = System.Text.Json.Nodes.JsonNode.Parse($$"""[{"npc_id":"{{caller}}","zone_id":"over"}]""");
        node["npcs"]!.AsArray().First(n => (string)n!["id"]! == caller)!["attitude_to_party"] = "hostile";
        string path = Path.Combine(Path.GetTempPath(), $"bible-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, node.ToJsonString());
        try
        {
            using var h = await StartAsync(biblePath: path);
            var map = h.Session.State.Map;
            string Zone(GridPos p) => map.At(p).Zone is >= 0 and var z ? map.Zones[z].Id : "";
            Assert.Contains(map.Objects, o => o.Kind == "broken_bridge");
            Assert.Equal(here, Zone(h.Session.State.Leader.Pos));
            var c = h.Session.State.Creatures[caller];
            Assert.Equal("over", Zone(c.Pos));
            Assert.Equal(Dm.Core.Rules.Attitude.Indifferent, c.Attitude);

            // Walking up to the wreck ends on this bank; the other bank is something to attempt, unless the DM has ruled on it.
            var s = h.Session;
            bool Dry() => map.At(s.State.Leader.Pos).Kind != Dm.Core.World.TileKind.DeepWater;
            var wreck = map.Objects.First(o => o.Kind == "broken_bridge").Pos;
            s.WalkWithin(wreck);
            Assert.True(Dry() && s.State.Leader.Pos.DistanceTo(wreck) <= 3, $"{s.State.Leader.Pos} for {wreck}");
            var at = s.State.Leader.Pos;
            var click = s.MoveTo(c.Pos + new GridPos(1, 0));
            Assert.Contains("cross the water", click.Escalate ?? "");
            Assert.Equal(at, s.State.Leader.Pos);
            s.WalkWithin(c.Pos);
            Assert.True(s.State.Leader.Pos.DistanceTo(c.Pos) <= 1, "the DM's word takes them over");
        }
        finally { File.Delete(path); }
    }

    /// <summary>The first crossing is the DM's to allow; after it the raft is there to be used, and it lies where it was left.</summary>
    [Fact]
    public async Task A_ferry_takes_the_party_over_once_the_dm_has_said_so_and_then_whenever_they_click()
    {
        string bible = File.ReadAllText(Path.Combine(Dm.Core.Tests.Story.TestPaths.RepoRoot, "docs", "showcase", "adventure-wow-001.json"));
        var node = System.Text.Json.Nodes.JsonNode.Parse(bible, documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })!;
        string start = (string)node["start_location_id"]!;
        var spec = node["locations"]!.AsArray().First(l => (string)l!["id"]! == start)!["spec"]!;
        spec["features"] = new System.Text.Json.Nodes.JsonArray("ferry");
        spec["zones"]!.AsArray().Add(System.Text.Json.Nodes.JsonNode.Parse("""{"id":"over","name":"The far bank","kind":"clearing","description":"Two bare posts.","size":"small"}"""));
        string path = Path.Combine(Path.GetTempPath(), $"bible-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, node.ToJsonString());
        try
        {
            using var h = await StartAsync(biblePath: path);
            var s = h.Session;
            var map = s.State.Map;
            string Zone(GridPos p) => map.At(p).Zone is >= 0 and var z ? map.Zones[z].Id : "";
            var raft = map.Objects.Single(o => o.Kind == "ferry");
            var berth = raft.Pos;
            var over = map.Zones.Single(z => z.Id == "over").Center;
            var home = s.State.Leader.Pos;

            string told = s.PreviewPrompt("Is there a way over?");
            Assert.Contains("lies at the party's bank", told);
            Assert.Contains("over (The far bank", told);

            var click = s.MoveTo(over);
            Assert.Contains("ferry", click.Escalate ?? "");
            Assert.Equal(home, s.State.Leader.Pos);
            Assert.Equal(berth, raft.Pos);

            for (int i = 0; i < 4 && raft.Pos == berth; i++) s.WalkWithin(over);   // somebody may stop them for a word on the way
            Assert.NotEqual(berth, raft.Pos);
            for (int i = 0; i < 4 && Zone(s.State.Leader.Pos) != "over"; i++) s.WalkWithin(over);
            Assert.Equal("over", Zone(s.State.Leader.Pos));

            CommandOutcome back = s.MoveTo(home);
            for (int i = 0; i < 4 && raft.Pos != berth; i++) back = s.MoveTo(home);
            Assert.Null(back.Escalate);
            Assert.Equal(berth, raft.Pos);
            var ride = back.Events.Last(e => e.Type == SessionEvents.FerryCrossed);
            Assert.True(ride.Data["riders"]!.AsObject().ContainsKey(s.State.Leader.Id));
            Assert.All(s.State.Party, m => Assert.NotEqual(Dm.Core.World.TileKind.DeepWater, map.At(m.Pos).Kind));

            // Chained up, it is a matter for the DM again.
            raft.SetFlag("locked", true);
            Assert.Contains("ferry", s.MoveTo(over).Escalate ?? "");
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task The_clock_lights_every_place_and_a_road_keeps_its_length()
    {
        using var h = await StartAsync();
        var s = h.Session;
        Assert.Equal(Dm.Core.World.Daylight.TimeOfDay(s.State.WorldMinutes), s.State.Map.Ambience.TimeOfDay);
        string away = s.State.CurrentLocationId;
        s.State.Map.Exits.Single(e => e.Id == "exit_hamlet").TravelMinutes = 40;   // an earlier journey took this long
        Assert.True(s.UseExit("exit_hamlet").Ok);
        long there = s.State.WorldMinutes;
        Assert.Equal(CampaignFactory.StartWorldMinutes + 40, there);
        Assert.True(s.UseExit(s.State.Map.Exits.First(e => e.ToLocationId == away).Id).Ok);
        Assert.Equal(there + 40, s.State.WorldMinutes);
        var o = s.Wait(19 * 60 - (int)s.State.WorldMinutes);
        Assert.True(o.Ok, o.Error);
        Assert.Equal("dusk", s.View().Ambience.TimeOfDay);
        o = s.Wait(4 * 60);
        Assert.True(o.Ok, o.Error);
        Assert.Equal("night", s.View().Ambience.TimeOfDay);
        if (s.State.Map.Ambience.Outdoors) Assert.Equal("dark", s.State.Map.Ambience.BaseLight);
    }

    [Theory]
    [InlineData("dawn"), InlineData("day"), InlineData("dusk"), InlineData("night")]
    public void An_adventure_opens_at_the_hour_its_first_place_asks_for(string time) =>
        Assert.Equal(time, Dm.Core.World.Daylight.TimeOfDay(Dm.Core.World.Daylight.OpeningMinute(time)));

    [Fact]
    public async Task Travel_generates_each_map_once_and_keeps_it()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var exit = s.View().Exits.Single(e => e.Id == "exit_hamlet");
        var o = s.UseExit(exit.Id);
        Assert.True(o.Ok, o.Error);
        Assert.Equal("loc:hamlet", s.State.CurrentLocationId);
        Assert.Equal(2, s.State.Locations.Count);
        Assert.True(o.HasPendingBeats);
        Assert.Contains(o.Events, e => e.Type == SessionEvents.LocationEntered);
        Assert.Equal(2, s.State.Story.Scene.Number);
        Assert.Equal(CampaignFactory.StartWorldMinutes + GameSession.DefaultTravelMinutes, s.State.WorldMinutes);
        Assert.NotNull(s.LastAutoCheckpoint);
        // The party stands by the way back.
        var back = s.State.Map.Exits.First(e => e.ToLocationId == "loc:moorings");
        Assert.True(back.Cells.Min(c => c.DistanceTo(s.State.Leader.Pos)) <= 3);

        h.Model.Enqueue(Plan("Peat smoke hangs low over the hamlet and a dog barks twice at the stranger on the path."));
        var arrival = Result(await h.Beats());
        Assert.Equal("open_scene", arrival.Task);
        Assert.False(s.HasPendingBeats);
        Assert.Contains("just arrived", h.Model.Requests[^1].User);
        Assert.DoesNotContain("said as they set out", h.Model.Requests[^1].User);   // they left by a click, not with words

        string hamlet = Json.Serialize(s.State.Locations["loc:hamlet"]);
        string moorings = Json.Serialize(s.State.Locations["loc:moorings"]);
        using (var again = h.Reopen())
        {
            Assert.Equal(hamlet, Json.Serialize(again.State.Locations["loc:hamlet"]));
            Assert.Equal(s.State.Serialize(), again.State.Serialize());
        }
        // Going back does not regenerate anything.
        Assert.True(s.UseExit(back.Id).Ok);
        Assert.Equal("loc:moorings", s.State.CurrentLocationId);
        Assert.Equal(2, s.State.Locations.Count);
        // The generated map is the same one. Only the fog of war may have lifted further: coming back in by another
        // way shows cells the party had not seen, and nothing explored is ever forgotten.
        Assert.Equal(Generated(moorings), Generated(Json.Serialize(s.State.Locations["loc:moorings"])));
        Assert.Equal(Generated(hamlet), Generated(Json.Serialize(s.State.Locations["loc:hamlet"])));
        var before = Json.Deserialize<Dm.Core.World.LocationMap>(moorings).Explored;
        var after = s.State.Locations["loc:moorings"].Explored;
        Assert.Equal(before.Length, after.Length);
        for (int i = 0; i < before.Length; i++) Assert.True(!before[i] || after[i], $"cell {i} was explored and is no longer");
    }

    /// <summary>A serialised location without its fog-of-war bitmap.</summary>
    private static string Generated(string locationJson)
    {
        var node = JsonNode.Parse(locationJson)!.AsObject();
        Assert.True(node.Remove("explored"));
        return node.ToJsonString();
    }

    private static string AmbushPlan()
    {
        var plan = PlanObject("Something grey and fast comes out from under the sledge, teeth first.", "none");
        var effects = (JsonArray)plan["effects"]!;
        effects.Add(Effect("spawn_creature", ("new_id", "new:rat"), ("stat_block", "giant_rat"), ("where", "near:" + Hero), ("attitude", "hostile")));
        effects.Add(Effect("start_encounter", ("hostile_ids", Ids("new:rat")), ("tactics", "aggressive")));
        return plan.ToJsonString();
    }

    private static void FightToTheEnd(GameSession s)
    {
        for (int guard = 0; guard < 200 && s.Mode == GameMode.Combat; guard++)
        {
            string? actor = s.ActorToCommand();
            Assert.NotNull(actor);
            if (s.View().Combat!.Reaction is not null) { Assert.True(s.AnswerReaction(false).Ok); continue; }
            var attack = s.GetLegalActions(actor).FirstOrDefault(a => a.Type == CommandType.Attack && a.TargetIds.Count > 0);
            if (attack is not null)
            {
                var o = s.ExecuteCombat(attack.ToCommand(actor!, attack.TargetIds[0]));
                Assert.True(o.Ok, o.Error);
                if (s.Mode != GameMode.Combat) break;
                if (s.ActorToCommand() != actor) continue;
            }
            else
            {
                // Out of reach: close in on the enemy.
                var enemy = s.View().Creatures.FirstOrDefault(c => c.Attitude == "hostile" && c.HpBand != "dead");
                if (enemy is not null && s.View().Combat!.MovementLeftFt >= 5) s.MoveTo(enemy.Pos);
            }
            if (s.Mode == GameMode.Combat && s.ActorToCommand() == actor) Assert.True(s.EndTurn().Ok);
        }
    }

    [Fact]
    public async Task A_foe_that_is_sent_away_leaves_the_fight_and_the_last_one_ends_it()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(AmbushPlan());
        await h.Text("I crouch to look under the sledge.");
        Assert.Equal(GameMode.Combat, s.Mode);
        var rat = s.State.Creatures.Values.Single(c => c.TemplateId == "giant_rat");
        var fight = s.State.Encounter!;
        EffectOps.Apply(s, new[] { new DmEffect { Type = "move_creature", TargetIds = { rat.Id }, Where = "leave" } }, new(), Hero, "test");
        Assert.True(fight.Over);
        Assert.True(fight.Find(rat.Id)!.Fled);
        Assert.Equal("victory", fight.Outcome);
    }

    [Fact]
    public async Task Combat_starts_from_a_dm_effect_runs_on_rules_and_ends_with_xp_rest_save_and_fork()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(AmbushPlan());
        var start = Result(await h.Text("I crouch to look under the sledge."));
        Assert.True(start.Ok, start.Error + string.Join(" ", start.Rejections));
        Assert.Equal(GameMode.Combat, s.Mode);
        Assert.Contains(start.Events, e => e.Type == RuleEvents.CombatStarted);
        Assert.Contains(start.Narration, n => n == "Battle is joined.");
        var rat = s.State.Creatures.Values.Single(c => c.TemplateId == "giant_rat");
        Assert.NotNull(s.ActorToCommand());   // the AI has played until it is the player's turn
        var combat = s.View().Combat!;
        Assert.True(combat.PlayerToAct);
        Assert.Contains(combat.Order, e => e.CreatureId == rat.Id);

        // Free text on the player's turn becomes an improvised action with a cost.
        var stunt = PlanObject("You hook the brazier with your boot.", "check", actor: Hero);
        stunt["cost"] = "action"; stunt.Remove("under_way");   // the combat schema has no such field
        stunt["check"] = Check(Hero, "str", "athletics", 5, "low",
            Branch("Coals spill across the ice and the rat squeals.", Effect("damage", ("target_ids", Ids(rat.Id)), ("dice", "1d4"), ("damage_type", "fire"))),
            Branch("The brazier only rocks on its feet."));
        h.Model.Enqueue(stunt.ToJsonString());
        int ratHp = rat.Hp;
        var improvised = Result(await h.Text("I kick the brazier over onto the rat."));
        Assert.True(improvised.Ok, improvised.Error + string.Join(" ", improvised.Rejections));
        Assert.Equal("combat_turn", improvised.Task);
        Assert.Equal("success", improvised.Outcome);
        Assert.True(rat.Hp < ratHp || rat.Dead);
        Assert.Contains(improvised.Events, e => e.Type == RuleEvents.ImprovisedResolved);
        if (s.Mode == GameMode.Combat)
        {
            Assert.True(s.View().Combat!.ActionUsed);
            // The action is spent: a second improvised action is refused by validation, and with no repairs the turn fails safely.
            h.Options.MaxRepairs = 0;
            h.Model.Enqueue(stunt.ToJsonString());
            var again = Result(await h.Text("I kick it again."));
            Assert.False(again.Ok);
            Assert.Contains("ACTION_USED", again.Rejections);
            h.Options.MaxRepairs = 2;
            Assert.True(s.EndTurn().Ok);
        }
        FightToTheEnd(s);
        Assert.NotEqual(GameMode.Combat, s.Mode);
        Assert.Null(s.State.Encounter);
        Assert.True(rat.Dead);
        Assert.False(s.State.Player.Dead);
        Assert.True(s.State.Player.Xp > 0);
        Assert.Equal("dead", s.State.Story.Facts.LiveValue(rat.Id, Predicates.Status));
        Assert.Contains(s.State.PendingBeats, b => b.Kind == "combat_end");

        h.Model.Enqueue(Plan("The rat lies steaming on the ice. Along the barges, shutters ease open again."));
        var aftermath = Result(await h.Beats());
        Assert.True(aftermath.Ok);
        Assert.False(s.HasPendingBeats);
        // The passage after the fight has the last blows to tell: nobody else describes the one that ended it.
        Assert.Contains("The last blows, exactly as they fell", h.Model.Requests[^1].User);
        Assert.Contains($"{rat.Name} dies.", h.Model.Requests[^1].User);
        var graze = new[]
        {
            new Dm.Core.Common.GameEvent(RuleEvents.AttackRolled, "", Hero, rat.Id) { Seq = 1 }.With("success", false).With("label", "Greatsword"),
            new Dm.Core.Common.GameEvent(RuleEvents.MasteryApplied, "", Hero, rat.Id) { Seq = 2 }.With("mastery", "graze"),
            new Dm.Core.Common.GameEvent(RuleEvents.DamageApplied, "", Hero, rat.Id) { Seq = 3 }.With("amount", 3),
        };
        string told = Assert.Single(Dm.Core.Director.CombatNarrator.Lines(s, graze));
        Assert.Contains("grazes", told);
        Assert.Contains("(Greatsword): 3 damage", told);

        // Rest: an hour passes and the game is saved.
        long before = s.State.WorldMinutes;
        var rest = s.Rest(RestKind.Short);
        Assert.True(rest.Ok, rest.Error);
        Assert.Equal(before + 60, s.State.WorldMinutes);
        Assert.Contains(rest.Events, e => e.Type == RuleEvents.RestFinished);

        // Save and reload give the same state, byte for byte.
        using (var reloaded = h.Reopen())
            Assert.Equal(s.State.Serialize(), reloaded.State.Serialize());

        // A checkpoint, then more play, then a restore: the later future survives on its own branch.
        var cp = s.CreateCheckpoint("after the rat");
        string atCheckpoint = s.State.Serialize();
        var pos = s.State.Leader.Pos;
        h.Walk(3);
        string later = s.State.Serialize();
        string firstBranch = s.BranchId;
        Assert.True(s.RestoreCheckpoint(cp.CheckpointId).Ok);
        Assert.NotEqual(firstBranch, s.BranchId);
        Assert.Equal(pos, s.State.Leader.Pos);
        var (_, kept) = h.Store.Load(s.CampaignId, firstBranch);
        Assert.Equal(later, kept);
        Assert.NotEqual(atCheckpoint, later);
        // The fork plays on by itself.
        h.Walk(2);
        using var fork = h.Reopen();
        Assert.Equal(s.State.Leader.Pos, fork.State.Leader.Pos);
    }
}
