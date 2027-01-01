using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Xunit;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>What the Director refuses, how it asks for a repair, and what happens when the model never gets it right.</summary>
public class ValidationTests
{
    private const string Hero = "pc:mara_voss";

    private static string OffLadder()
    {
        var plan = PlanObject("You lean on the frozen rope.", "check", actor: Hero);
        plan["check"] = Check(Hero, "str", "athletics", 13, "low", Branch("It gives."), Branch("It holds."));
        return plan.ToJsonString();
    }

    [Fact]
    public async Task An_invalid_plan_is_repaired_with_precise_instructions()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Model.Enqueue(OffLadder());
        var fixedPlan = PlanObject("You lean on the frozen rope.", "check", actor: Hero);
        fixedPlan["check"] = Check(Hero, "str", "athletics", 15, "low", Branch("It gives."), Branch("It holds."));
        h.Model.Enqueue(fixedPlan.ToJsonString());
        var updates = await h.Text("I haul on the rope.");
        var r = Result(updates);
        Assert.True(r.Ok, r.Error);
        Assert.Equal(1, r.Repairs);
        Assert.Contains("DC_OFF_LADDER", r.Rejections);
        Assert.Equal(3, h.Model.Requests.Count);
        string repair = h.Model.Requests[2].User;
        Assert.Contains("DC_OFF_LADDER", repair);
        Assert.Contains("13", repair);
        // The rejected attempt applied nothing and exactly one ruling was recorded.
        Assert.Single(s.State.Rulings);
        Assert.Equal(15, s.State.Rulings[0].Dc);
        var log = s.LastTurnLog()!;
        Assert.Contains("DC_OFF_LADDER", log.ValidationJson);
    }

    [Fact]
    public async Task When_repairs_run_out_the_turn_fails_safely_and_keeps_the_draft()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string before = s.State.Serialize();
        h.Model.Enqueue(OffLadder());
        h.Model.Enqueue("this is not json at all");
        h.Model.Enqueue(OffLadder());
        var updates = await h.Text("I haul on the rope.");
        var r = Result(updates);
        Assert.Equal(TurnUpdateKind.Failed, updates[^1].Kind);
        Assert.False(r.Ok);
        Assert.True(r.KeepDraft);
        Assert.Equal(2, r.Repairs);
        Assert.Contains("DC_OFF_LADDER", r.Rejections);
        Assert.Equal(4, h.Model.Requests.Count);
        Assert.Equal(before, s.State.Serialize());
        Assert.Contains(updates, u => u.Kind == TurnUpdateKind.NarrationReset);
        // The session is usable again straight away.
        h.Model.Enqueue(Plan("The rope creaks in the cold."));
        Assert.True(Result(await h.Text("I look at the rope.")).Ok);
    }

    [Fact]
    public async Task A_model_outage_fails_the_turn_without_changing_anything()
    {
        using var h = await StartAsync();
        string before = h.Session.State.Serialize();
        h.Model.EnqueueFailure(Dm.Core.Llm.ModelErrorKind.NotInstalled, "no model here");
        h.Options.MaxRepairs = 0;
        var r = Result(await h.Text("I haul on the rope."));
        Assert.False(r.Ok);
        Assert.True(r.KeepDraft);
        Assert.Contains("MODEL_UNAVAILABLE", r.Rejections);
        Assert.Equal(before, h.Session.State.Serialize());
    }

    [Fact]
    public async Task The_same_request_id_is_answered_once()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var plan = PlanObject("You pay the toll.", "auto_success", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("transfer_coins", ("coins_cp", 10), ("from_id", Hero), ("to_id", "npc:barge_mother")));
        h.Model.Enqueue(plan.ToJsonString());
        long coins = s.State.Player.CoinsCp;
        var first = Result(await h.Text("I pay the toll.", requestId: "req-7"));
        Assert.True(first.Ok, first.Error + string.Join(" ", first.Rejections));
        long rev = s.Revision;
        int calls = h.Model.Requests.Count;
        var second = Result(await h.Text("I pay the toll.", requestId: "req-7"));
        Assert.True(second.Ok);
        Assert.Equal(first.Narration, second.Narration);
        Assert.Equal(rev, s.Revision);
        Assert.Equal(calls, h.Model.Requests.Count);
        Assert.Equal(coins - 10, s.State.Player.CoinsCp);
        // Also after a restart.
        using var again = h.Reopen();
        var list = new List<TurnUpdate>();
        await foreach (var u in again.SubmitTextAsync("I pay the toll.", null, default, "req-7")) list.Add(u);
        Assert.Equal(first.Narration, Result(list).Narration);
        Assert.Equal(calls, h.Model.Requests.Count);
        Assert.Equal(coins - 10, again.State.Player.CoinsCp);
    }

    public static IEnumerable<object[]> BadEffects() => new[]
    {
        new object[] { "ITEM_NOT_HELD", Effect("give_item", ("item_id", "item:head_book"), ("from_id", Hero), ("to_id", "npc:drover")) },
        new object[] { "COINS_NOT_HELD", Effect("transfer_coins", ("coins_cp", 999999), ("from_id", Hero), ("to_id", "npc:drover")) },
        new object[] { "CREATURE_ABSENT", Effect("damage", ("target_ids", Ids("npc:warden")), ("dice", "1d4"), ("damage_type", "fire")) },
        new object[] { "CREATURE_UNKNOWN", Effect("damage", ("target_ids", Ids("npc:nobody")), ("dice", "1d4"), ("damage_type", "fire")) },
        new object[] { "EFFECT_OUT_OF_BOUNDS", Effect("damage", ("target_ids", Ids(Hero)), ("dice", "12d10"), ("damage_type", "fire")) },
        new object[] { "DAMAGE_TYPE_UNKNOWN", Effect("damage", ("target_ids", Ids(Hero)), ("dice", "1d4"), ("damage_type", "sarcasm")) },
        new object[] { "STAT_BLOCK_UNKNOWN", Effect("spawn_creature", ("new_id", "new:x"), ("stat_block", "tarrasque"), ("where", "near:" + Hero)) },
        new object[] { "CONDITION_UNKNOWN", Effect("apply_condition", ("target_ids", Ids(Hero)), ("condition", "embarrassed")) },
        new object[] { "EFFECT_TYPE_UNKNOWN", Effect("rewrite_history") },
        new object[] { "EXIT_UNKNOWN", Effect("unlock_exit", ("exit_id", "exit_to_the_moon")) },
        new object[] { "ENDING_UNKNOWN", Effect("end_adventure", ("ending_id", "end:everyone_claps")) },
    };

    [Theory]
    [MemberData(nameof(BadEffects))]
    public async Task Invalid_effects_are_rejected_before_anything_is_applied(string code, JsonObject effect)
    {
        using var h = await StartAsync();
        h.Options.MaxRepairs = 0;
        string before = h.Session.State.Serialize();
        var plan = PlanObject("Something improbable happens.", "auto_success", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(effect.DeepClone());
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I do the improbable thing."));
        Assert.False(r.Ok);
        // Closed vocabularies are also in the JSON schema, so some of these are caught one layer earlier.
        Assert.True(r.Rejections.Contains(code) || r.Rejections.Contains("SCHEMA"), string.Join(",", r.Rejections));
        Assert.Equal(before, h.Session.State.Serialize());
    }

    [Fact]
    public async Task An_effect_hidden_in_a_check_branch_is_validated_too()
    {
        using var h = await StartAsync();
        h.Options.MaxRepairs = 0;
        var plan = PlanObject("You reach for the book.", "check", actor: Hero);
        plan["check"] = Check(Hero, "dex", "sleight_of_hand", 15, "low", Branch("You have it.", Effect("give_item", ("item_id", "item:well_roll"), ("from_id", "npc:census_taker"), ("to_id", Hero))), Branch("He turns."));
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I lift the book."));
        Assert.False(r.Ok);
        Assert.Contains("ITEM_NOT_HELD", r.Rejections);
    }

    [Fact]
    public async Task Someone_coming_up_to_answer_a_question_is_not_the_player_acting()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Options.MaxRepairs = 0;
        // The captain walks up in the same plan, and what she carries on her (a clue) is here with her.
        var plan = PlanObject("Krorgada Stokkun comes up the towpath, and the little finger of her cut-down glove is crooked.", "none", actKind: "ask_npc", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("move_creature", ("target_ids", Ids("npc:captain")), ("where", "near:" + Hero)));
        ((JsonArray)plan["proposals"]!).Add(new JsonObject { ["kind"] = "plant_clue", ["clue_id"] = "clue:same_hand", ["quote"] = "the little finger of her cut-down glove is crooked" });
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("Captain, is that you?"));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains("clue:same_hand", s.State.Story.CluesUsed);

        // Asking is still not taking.
        var taken = PlanObject("The coins are in your palm.", "none", actKind: "ask_npc", actor: Hero);
        ((JsonArray)taken["effects"]!).Add(Effect("transfer_coins", ("from_id", "npc:captain"), ("to_id", Hero), ("coins_cp", 100)));
        h.Model.Enqueue(taken.ToJsonString());
        Assert.Contains("QUESTION_ACTED", Result(await h.Text("Will you pay me?")).Rejections);
    }

    [Theory]
    [InlineData("Whether Dradra Gorruld laughs or not, the ice stays where it is.")]
    [InlineData("A woman shoves a plate at you. Dumpling, she calls you, and Dumpling it will be.")]
    public async Task Ordinary_words_with_a_capital_are_not_invented_names(string narration)
    {
        using var h = await StartAsync();
        h.Options.MaxRepairs = 0;
        h.Model.Enqueue(Plan(narration));
        var r = Result(await h.Text("I look about."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
    }

    [Fact]
    public async Task A_question_is_not_an_action_and_an_offer_is_not_a_transfer()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Options.MaxRepairs = 0;
        long coins = s.State.Player.CoinsCp;

        var asked = PlanObject("You could try; the ice looks thin there.", "check", actKind: "ask_dm", actor: Hero);
        asked["check"] = Check(Hero, "dex", "acrobatics", 15, "low", Branch("You cross."), Branch("You fall.", Effect("damage", ("target_ids", Ids(Hero)), ("dice", "1d6"), ("damage_type", "cold"))));
        h.Model.Enqueue(asked.ToJsonString());
        var q = Result(await h.Text("Could I cross the ice here?"));
        Assert.False(q.Ok);
        Assert.Contains("QUESTION_ACTED", q.Rejections);
        Assert.Equal(s.State.Player.MaxHp, s.State.Player.Hp);

        var offer = PlanObject("She takes your silver before you have finished the sentence.", "auto_success", actKind: "offer", actor: Hero);
        ((JsonArray)offer["effects"]!).Add(Effect("transfer_coins", ("coins_cp", 50), ("from_id", Hero), ("to_id", "npc:barge_mother")));
        h.Model.Enqueue(offer.ToJsonString());
        var o = Result(await h.Text("I'd give you five silver if you told me about the barge."));
        Assert.False(o.Ok);
        Assert.Contains("OFFER_NOT_TRANSFER", o.Rejections);
        Assert.Equal(coins, s.State.Player.CoinsCp);
    }

    [Fact]
    public async Task The_dm_may_not_invent_numbers_or_end_on_boilerplate_or_play_the_protagonist()
    {
        using var h = await StartAsync();
        h.Options.MaxRepairs = 0;
        h.Model.Enqueue(Plan("You rolled a 17 against DC 15, so the rope gives."));
        Assert.Contains("NUMBER_INVENTED", Result(await h.Text("I haul on the rope.")).Rejections);
        h.Model.Enqueue(Plan("The rope creaks in the cold. What do you do?"));
        Assert.Contains("BOILERPLATE", Result(await h.Text("I look at the rope.")).Rejections);
        var plan = PlanObject("The rope creaks.", "none");
        ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = Hero, ["text"] = "I confess everything." });
        h.Model.Enqueue(plan.ToJsonString());
        Assert.Contains("AGENCY", Result(await h.Text("I look at the rope.")).Rejections);
    }

    [Fact]
    public async Task Attacking_someone_who_is_not_hostile_needs_the_player_to_confirm()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string Attack()
        {
            var plan = PlanObject("Your blade comes round at the drover.", "auto_success", actor: Hero);
            ((JsonArray)plan["effects"]!).Add(Effect("start_encounter", ("hostile_ids", Ids("npc:drover"))));
            return plan.ToJsonString();
        }
        var ask = PlanObject("Your hand closes on the hilt. Dradra Gorruld is still smiling at you.", "ask_player", actor: Hero);
        ask["question"] = "She trusts you, and the whole caravan will turn on you for this. Do you really strike her?";
        h.Model.Enqueue(Attack());
        h.Model.Enqueue(ask.ToJsonString());
        var first = Result(await h.Text("I swing my sword at the drover."));
        Assert.True(first.Ok, first.Error);
        Assert.Contains("ATTACK_UNCONFIRMED", first.Rejections);
        Assert.NotNull(first.Question);
        Assert.Equal(GameMode.Conversation, s.Mode);
        Assert.Null(s.State.Encounter);
        // Confirmed: now the fight starts.
        h.Model.Enqueue(Attack());
        var second = Result(await h.Text("Yes. I strike."));
        Assert.True(second.Ok, second.Error + string.Join(" ", second.Rejections));
        Assert.Empty(second.Rejections);
        Assert.Equal(GameMode.Combat, s.Mode);
    }

    [Fact]
    public async Task An_attack_confirmed_in_the_same_breath_is_not_questioned()
    {
        using var h = await StartAsync();
        var plan = PlanObject("Your blade comes round at the drover.", "auto_success", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("start_encounter", ("hostile_ids", Ids("npc:drover"))));
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I attack the drover. I know there is no going back and I go through with it."));
        Assert.Empty(r.Rejections);
        Assert.Equal(GameMode.Combat, h.Session.Mode);
    }

    [Theory]
    [InlineData("I attack the guard.", true, false)]
    [InlineData("Atechax and I draw our weapons; we rush them both.", true, false)]
    [InlineData("I strike him down. I know what this means.", true, true)]
    [InlineData("Ataco al guardia. No hay vuelta atrás.", true, true)]
    [InlineData("Would they fight back if I attack the guard?", false, false)]
    [InlineData("I strike a bargain if they lower the price.", false, false)]
    [InlineData("I don't go through with it.", false, false)]
    [InlineData("I ask about the bridge.", false, false)]
    [InlineData("Enough words. I draw my blade and strike Jossard Pennyby across the chest.", true, false)]
    [InlineData("I kick the barrels over and attack whatever is hiding there!", true, false)]
    [InlineData("I raise my shield, then charge the gate guard.", true, false)]
    [InlineData("I take the bread and ask who would strike an old man.", false, false)]
    [InlineData("I step back and tell them to attack me.", false, false)]
    [InlineData("The whistle goes in the fog with you. I'm lunging at that cord hand now, scimitar low, and cutting the net off the boy.", true, false)]
    [InlineData("I lunge at Dunem.", true, false)]
    [InlineData("I am swinging my sword at his knees.", true, false)]
    [InlineData("I'm shooting the wolf.", true, false)]
    [InlineData("I'm cutting that net loose and taking the cord off your fist.", false, false)]
    [InlineData("I'm rushing back to the kiln.", false, false)]
    [InlineData("I rush to the door and ask Dunem for the key.", false, false)]
    [InlineData("I charge up the stairs.", false, false)]
    [InlineData("I slash the net off the boy.", false, false)]
    [InlineData("I strike a bargain with the drover.", false, false)]
    public void What_the_words_say_about_an_attack(string text, bool declared, bool confirmed)
    {
        Assert.Equal(declared, Dm.Core.Director.AttackIntent.Declared(text));
        Assert.Equal(confirmed, Dm.Core.Director.AttackIntent.Confirmed(text));
    }

    [Fact]
    public async Task A_blow_at_somebody_who_already_drew_blood_is_a_fight_without_asking_and_never_a_check()
    {
        using var h = await StartAsync();
        var hurt = PlanObject("The drover's whip catches you across the arm.", "auto_success", actor: Hero);
        ((JsonArray)hurt["effects"]!).Add(Effect("damage", ("target_ids", Ids(Hero)), ("source_id", "npc:drover"), ("dice", "1d4"), ("damage_type", "slashing")));
        h.Model.Enqueue(hurt.ToJsonString());
        var first = Result(await h.Text("I reach for the reins."));
        Assert.True(first.Ok, first.Error + string.Join(" ", first.Rejections));
        Assert.Contains("npc:drover", h.Session.State.Story.DrewBlood);
        Assert.NotEqual(Dm.Core.Rules.Attitude.Hostile, h.Session.State.Creatures["npc:drover"].Attitude);

        var feat = PlanObject("You snatch the whip away.", "auto_success", actor: Hero);
        ((JsonArray)feat["interpretation"]!["acts"]!)[0]!["target_ids"] = Ids("npc:drover");
        h.Model.Enqueue(feat.ToJsonString());
        var fight = PlanObject("You drive in under the whip.", "auto_success", actor: Hero);
        ((JsonArray)fight["effects"]!).Add(Effect("start_encounter", ("hostile_ids", Ids("npc:drover"))));
        h.Model.Enqueue(fight.ToJsonString());
        var second = Result(await h.Text("I'm lunging at the drover's whip hand, blade low."));
        Assert.True(second.Ok, second.Error + string.Join(" ", second.Rejections));
        Assert.Contains("BLOW_AS_CHECK", second.Rejections);
        Assert.DoesNotContain("ATTACK_UNCONFIRMED", second.Rejections);
        Assert.Equal(GameMode.Combat, h.Session.Mode);
    }

    [Fact]
    public async Task A_capitalised_ordinary_word_is_not_an_invented_name()
    {
        using var h = await StartAsync();
        var plan = PlanObject("The rope creaks.", "none");
        ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = "npc:drover", ["text"] = "You want to talk about debts? Debts! Miss, the rope is the least of it." });
        ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = "npc:census_taker", ["text"] = "Entry, day one. Correction: God help us, that is Dancing." });
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I ask the drover about the rope and her debts, miss or no miss."));
        Assert.True(r.Ok, string.Join(" ", r.Rejections));
        Assert.Empty(r.Rejections);
        // A made-up name in the middle of a sentence is still refused.
        h.Options.MaxRepairs = 0;
        var named = PlanObject("The rope creaks.", "none");
        ((JsonArray)named["speech"]!).Add(new JsonObject { ["speaker_id"] = "npc:drover", ["text"] = "That rope held my Buttercup through three winters." });
        h.Model.Enqueue(named.ToJsonString());
        Assert.Contains("NAME_UNKNOWN", Result(await h.Text("I ask about the rope.")).Rejections);
    }

    [Fact]
    public async Task Somebody_who_appears_in_an_answer_may_speak_in_it()
    {
        using var h = await StartAsync();
        var plan = PlanObject("A dog noses out from under the sledge and looks up at you.", "auto_success", "attempt", Hero);
        plan["effects"] = new JsonArray(Effect("spawn_creature", ("new_id", "new:dog"), ("stat_block", "commoner"), ("where", "near:" + Hero), ("attitude", "indifferent"), ("name", "the sledge dog")));
        ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = "new:dog", ["text"] = "Stones went by. On a squeaky thing." });
        h.Model.Enqueue(plan.ToJsonString());
        var updates = await h.Text("I kneel by the sledge and ask the dog what it saw.");
        Assert.True(Result(updates).Ok, string.Join(" ", Result(updates).Rejections));
        Assert.Empty(Result(updates).Rejections);
        Assert.Contains(updates, u => u.Kind == TurnUpdateKind.Speech && (u.Text ?? "").Contains("squeaky"));
        Assert.DoesNotContain(updates, u => (u.SpeakerId ?? "").StartsWith("new:"));
    }

    [Fact]
    public async Task A_tired_phrase_alone_is_not_worth_a_repair()
    {
        using var h = await StartAsync();
        h.Model.Enqueue(PlanObject("The air is thick with tar smoke. The rope creaks.", "none").ToJsonString());
        var r = Result(await h.Text("I look at the rope."));
        Assert.True(r.Ok, string.Join(" ", r.Rejections));
        Assert.Empty(r.Rejections);
        // Sent back for something else, the answer hears about the phrase too.
        h.Options.MaxRepairs = 0;
        h.Model.Enqueue(PlanObject("The air is thick with tar smoke. Behind the rope stands Zorvath, waiting.", "none").ToJsonString());
        var bad = Result(await h.Text("I look behind the rope.")).Rejections;
        Assert.Contains("NAME_UNKNOWN", bad);
        Assert.Contains("BANNED_TOKEN", bad);
    }

    [Fact]
    public async Task What_the_party_cannot_see_never_leaves_the_session()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var view = s.View();
        // A hostile creature somewhere the party has no line of sight to.
        var map = s.State.Map;
        GridPos? hiddenCell = null;
        for (int y = 0; y < map.Height && hiddenCell is null; y++)
            for (int x = 0; x < map.Width; x++)
                if (map.IsWalkable(new GridPos(x, y)) && !view.Visible[y * map.Width + x] && !view.Explored[y * map.Width + x]) { hiddenCell = new GridPos(x, y); break; }
        Assert.NotNull(hiddenCell);
        var wolf = h.Packs.Rules.SpawnMonster("wolf", "npc:lurker", "Greyjaw the Unseen");
        wolf.LocationId = s.State.CurrentLocationId;
        wolf.Pos = hiddenCell!.Value;
        wolf.Attitude = Dm.Core.Rules.Attitude.Hostile;
        s.State.Creatures[wolf.Id] = wolf;
        // A hidden way out and a trapped object nobody has found.
        var exit = map.Exits.First(e => e.Id != "exit_hamlet");
        exit.Hidden = true;
        var prop = map.Objects.First(o => view.Objects.Any(v => v.Id == o.Id));
        prop.SetFlag("hidden", true);
        Assert.True(s.Save().Ok);

        view = s.View();
        string json = Json.Serialize(view);
        Assert.DoesNotContain("Greyjaw", json);
        Assert.DoesNotContain("npc:lurker", json);
        Assert.DoesNotContain(view.Objects, o => o.Id == prop.Id);
        Assert.DoesNotContain(view.Exits, e => e.Id == exit.Id);
        // Secrets and DM-only cards are never part of the view.
        foreach (var secret in s.State.Story.Bible.Secrets) Assert.DoesNotContain(secret.Text, json);
        Assert.DoesNotContain("sec:", json);
        // Unexplored tiles are blank: the view cannot be used to read the map ahead.
        for (int i = 0; i < view.Explored.Length; i++)
            if (!view.Explored[i]) Assert.Equal(default, view.Tiles[i].Kind);
        // Other creatures are shown without exact hit points or inventory.
        Assert.DoesNotContain("\"hp\":", Json.Serialize(view.Creatures));
        Assert.DoesNotContain("inventory", Json.Serialize(view.Creatures));

        // The DM model does not get the unseen creature's position as something to narrate, and a plan that
        // targets or voices it is refused.
        h.Options.MaxRepairs = 0;
        var plan = PlanObject("A grey shape lunges.", "auto_success", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("damage", ("target_ids", Ids("npc:lurker")), ("dice", "1d4"), ("damage_type", "fire")));
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I throw a torch at whatever is out there."));
        Assert.False(r.Ok);
        Assert.Contains("CREATURE_NOT_VISIBLE", r.Rejections);
        Assert.DoesNotContain("Greyjaw", Json.Serialize(r));
        string prompt = h.Model.Requests[^1].User;
        int at = prompt.IndexOf("Greyjaw", StringComparison.Ordinal);
        if (at >= 0) Assert.Contains("NOT SEEN", prompt.Substring(at, Math.Min(400, prompt.Length - at)));
    }

    [Fact]
    public async Task Events_returned_to_the_client_are_public_only()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var o = h.Walk(3);
        Assert.All(o.Events, e => Assert.True(e.Public));
        h.Model.Enqueue(Plan("Frost creaks in the rigging."));
        var r = Result(await h.Text("I listen."));
        Assert.All(r.Events, e => Assert.True(e.Public));
    }

    [Theory]
    [InlineData("Will you pay me?", false)]
    [InlineData("Drorda. Where did you get yours?", false)]
    [InlineData("Your palms are red with rust. Mine are too, but I got mine from the chain. Where did you get yours?", true)]
    [InlineData("Todos aquí saben que estabas en el puente. ¿Quién quitó los pasadores?", true)]
    [InlineData("I walk away without another word.", false)]
    public void A_question_with_an_argument_behind_it_presses(string words, bool presses) => Assert.Equal(presses, Dm.Core.Director.PlanValidator.Presses(words));
}
