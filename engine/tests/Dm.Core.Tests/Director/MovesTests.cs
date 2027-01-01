using Dm.Core.Common;
using Dm.Core.Director;
using Dm.Core.Llm;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Oracle;
using Dm.Core.Tests.Story.Oracle;
using Xunit;

namespace Dm.Core.Tests.Director;

public class MovesTests
{
    [Fact]
    public void No_kind_of_game_comes_back_within_six_adventures_and_every_kind_comes_up()
    {
        var tables = OracleTablesTests.Shared.Value;
        var history = new OracleHistory();
        var seen = new List<string>();
        for (int i = 0; i < 120; i++)
        {
            var hand = tables.Draw(Rng.FromSeed("f" + i, RngStreams.Oracle), history);
            hand.Form = tables.DrawForm(Rng.FromSeed("f" + i + ":form", RngStreams.Oracle), history);
            Assert.DoesNotContain(hand.Form.Id, seen.TakeLast(6));
            Assert.Contains("form", hand.Elements().Select(e => e.Key));
            seen.Add(hand.Form.Id);
            history.Record(hand);
        }
        Assert.Equal(tables.Forms.Count, seen.Distinct().Count());
        Assert.DoesNotContain("(18", string.Join(" ", tables.Forms.Select(f => f.Needs + f.Play + f.Text)));   // no source reaches a prompt
    }

    [Fact]
    public async Task Trouble_that_never_ends_holds_a_move_up_for_three_turns_and_no_longer()
    {
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        story.Bible.Form = new AdventureForm { Id = "siege", Name = "Siege", Text = "hold a place", Needs = "a wall", Play = "count the hours" };
        story.Bible.Moves = new() { new() { Kind = "attack", Happens = "The gate is rammed.", Opens = "The yard is lost.", LeadsTo = story.Bible.Locations[0].Id, StatBlocks = { "wolf" } } };
        var asked = new List<string>();
        h.Model.Handler = r =>
        {
            if (r.User.Contains("The adventure turns now")) lock (asked) asked.Add(r.User);
            return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        };
        for (int i = 0; i < TurnDirector.FirstMoveTurn + TurnDirector.MoveWaits + 4; i++)
        {
            int turn = story.Drama.Turn;
            story.Drama.UnderWay[h.Session.State.CurrentLocationId] = new() { Text = "The hearths are being smothered.", Turn = turn, MovedTurn = turn, WorldMinutes = h.Session.State.WorldMinutes };
            await h.Text("I look at the rain.");
            await h.Beats();
            if (story.Drama.Turn < TurnDirector.FirstMoveTurn + TurnDirector.MoveWaits) Assert.Empty(asked);
        }
        string move = Assert.Single(asked);
        Assert.Contains("The hearths are being smothered.", move);
        Assert.Contains("Do NOT start the fight in this answer", move);
    }

    [Fact]
    public async Task A_heist_is_left_its_scouting_before_the_first_move_and_stays_a_heist()
    {
        int first = OracleTablesTests.Shared.Value.Forms.Single(f => f.Id == "heist").FirstMove;
        Assert.True(first > TurnDirector.FirstMoveTurn);
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        story.Bible.Form = new AdventureForm { Id = "heist", Name = "Heist", Text = "get something out unseen", Needs = "a guard", Play = "scout", FirstMove = first };
        story.Bible.Moves = new() { new() { Kind = "attack", Happens = "The gate is rammed.", Opens = "The yard is lost.", LeadsTo = story.Bible.Locations[0].Id } };
        var asked = new List<(int Turn, string Text)>();
        h.Model.Handler = r =>
        {
            if (r.User.Contains("The adventure turns now")) lock (asked) asked.Add((story.Drama.Turn, r.User));
            return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        };
        for (int i = 0; i < first + 4; i++) { await h.Text("I look at the rain."); await h.Beats(); }
        var move = Assert.Single(asked);
        Assert.True(move.Turn >= first);
        Assert.Contains("The game stays what it is (Heist: get something out unseen)", move.Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_move_keeps_to_its_place_and_to_the_truths_it_touches(bool elsewhere)
    {
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        string here = h.Session.State.CurrentLocationId, other = story.Bible.Locations.First(l => l.Id != here).Id;
        story.Bible.Form = new AdventureForm { Id = "siege", Name = "Siege", Text = "hold a place", Needs = "a wall", Play = "count the hours" };
        story.Bible.Truths.Add(new() { Id = "tru:flag", Text = "While the yellow flag flies nobody lands at the pier." });
        story.Bible.Truths.Add(new() { Id = "tru:bees", Text = "Bees sleep in winter." });
        var late = story.Bible.Npcs.First(n => !h.Session.State.Creatures.TryGetValue(n.Id, out var c) || c.LocationId != here);
        late.Status = "dead";
        if (h.Session.State.Creatures.TryGetValue(late.Id, out var body)) body.LocationId = "";
        story.Bible.Moves = new() { new() { Kind = "attack", Happens = $"Guards land at the pier under the yellow flag and find {late.Name} sitting there.", Opens = "The stair is lost.", LeadsTo = other, At = elsewhere ? other : here } };
        string asked = "";
        h.Model.Handler = r =>
        {
            if (r.User.Contains("The adventure turns now")) asked = r.User;
            return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        };
        for (int i = 0; i < TurnDirector.FirstMoveTurn + 4; i++) { await h.Text("I look at the rain."); await h.Beats(); }
        string order = asked[asked.IndexOf("The adventure turns now", StringComparison.Ordinal)..];
        Assert.Contains("«While the yellow flag flies nobody lands at the pier.»", order);
        Assert.DoesNotContain("Bees sleep", order);
        Assert.Contains($"{late.Name} is dead and has been all along", order);
        Assert.Equal(elsewhere, order.Contains("and the party is elsewhere"));
    }

    [Fact]
    public async Task A_story_item_is_told_apart_from_a_thing_of_the_map_with_the_same_noun()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        string prompt = "";
        h.Model.Handler = r => { prompt += r.User; return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() }; };
        await h.Text("I look around.");
        var seen = System.Text.RegularExpressions.Regex.Match(prompt, @"Object ids in view: (\w+) = ([^;(\n]+)");
        Assert.True(seen.Success);
        Assert.DoesNotContain("Two different things", prompt);
        var item = story.Register.OfKind(Dm.Core.Story.Memory.EntityKinds.Item).First();
        item.Name = "the stolen " + seen.Groups[2].Value.Trim().Split(' ')[^1];
        Dm.Core.Story.Memory.CanonWriter.SetState(story, item.Id, Dm.Core.Story.Memory.Predicates.HeldBy, s.State.PlayerId, null, "ev:000001");
        prompt = "";
        await h.Text("I look around again.");
        Assert.Contains($"{item.Name} [{item.Id}] exists once", prompt);
    }

    [Fact]
    public async Task A_stranger_is_called_by_what_is_seen_until_the_name_is_said_in_front_of_them()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        string here = s.State.CurrentLocationId;
        var who = s.State.Creatures.Values.First(c => c.LocationId == here && !c.Dead && c.Id.StartsWith("npc:") && !s.State.PartyIds.Contains(c.Id) && story.Register.Contains(c.Id));
        string real = story.Register.NameOf(who.Id);
        story.Unnamed[who.Id] = who.Name = "the man in the ribbon cloak";
        string prompt = "", told = "Rain falls.";
        h.Model.Handler = r => { prompt += r.User; return new ModelResponse { Text = Harness.Plan(told), Usage = new ModelUsage() }; };
        await h.Text("I look at the rain.");
        Assert.Contains("sees \"the man in the ribbon cloak\"", prompt);          // the DM knows both
        Assert.Contains(s.View().Creatures, c => c.Name == "the man in the ribbon cloak");
        Assert.DoesNotContain(s.View().Creatures, c => c.Name == real);

        // Talked of while elsewhere, he is still nobody the player has met.
        who.LocationId = story.Bible.Locations.First(l => l.Id != here).Id;
        told = $"They speak of {real}, lost nine winters ago.";
        await h.Text("I ask about the old days.");
        Assert.Contains(who.Id, story.Unnamed.Keys);

        who.LocationId = here;
        told = $"An old woman drops her basket and says the name: {real}.";
        await h.Text("I wait by the door.");
        Assert.Empty(story.Unnamed);
        Assert.Equal(real, who.Name);
    }

    [Fact]
    public async Task Whoever_is_bound_up_with_a_stranger_may_recognise_them_without_the_party_having_earned_it()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        string here = s.State.CurrentLocationId;
        var two = s.State.Creatures.Values.Where(c => c.LocationId == here && !c.Dead && c.Id.StartsWith("npc:") && !s.State.PartyIds.Contains(c.Id) && story.Bible.Npc(c.Id) is not null).Take(2).ToList();
        var secret = story.Bible.Secrets.First(x => story.Trackers.Secret(x.Id) is { Revealed: false });
        secret.PointsTo = new() { two[0].Id, two[1].Id };
        two[0].Pos = two[1].Pos = s.State.Player.Pos;
        story.Bible.Npc(two[1].Id)!.Knows.Remove(secret.Id);
        string prompt = "";
        h.Model.Handler = r => { prompt += r.User; return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() }; };
        await h.Text("I look at the rain.");
        Assert.DoesNotContain("recognition breaks out NOW", prompt);
        story.Unnamed[two[0].Id] = two[0].Name = "the man in the ribbon cloak";
        await h.Text("I look at the rain again.");
        Assert.Contains("recognition breaks out NOW", prompt);
        Assert.Contains($"reveal_secret for [{secret.Id}]", prompt);
        story.Bible.Npc(two[1].Id)!.Knows.Add(secret.Id);          // who knew all along is not struck by it
        prompt = "";
        await h.Text("I wait.");
        Assert.DoesNotContain("recognition breaks out NOW", prompt);
    }

    [Fact]
    public async Task The_weapon_the_story_names_is_the_one_in_the_hand()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        var hero = s.State.Player;                                   // a fighter, trained with all of them
        hero.Inventory.Add(new Dm.Core.Rules.ItemStack { ItemId = "chain_mail", Qty = 1 });
        hero.Equipped.Armor = "chain_mail";
        Dm.Core.Campaign.CampaignFactory.ArmAsDescribed(s.Packs.Rules, hero, "An old soldier.");
        Assert.Equal("chain_mail", hero.Equipped.Armor);
        Dm.Core.Campaign.CampaignFactory.ArmAsDescribed(s.Packs.Rules, hero, "Rope-scarred forearms, a cargo hook through her belt.");
        Assert.Equal("chain_shirt", hero.Equipped.Armor);
        Dm.Core.Campaign.CampaignFactory.ArmAsDescribed(s.Packs.Rules, hero, "Wiry, cropped hair; a boar spear with nine notches on the shaft.");
        Assert.Equal("spear", hero.Equipped.MainHand);
        Assert.Null(hero.Equipped.OffHand);
        Assert.True(hero.ItemCount("spear") > 0);
        Dm.Core.Campaign.CampaignFactory.ArmAsDescribed(s.Packs.Rules, hero, "Dispirited, in a grey coat.");
        Assert.Equal("spear", hero.Equipped.MainHand);
    }

    [Fact]
    public async Task A_move_the_model_cannot_tell_is_tried_twice_and_then_passed_over()
    {
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        story.Bible.Form = new AdventureForm { Id = "siege", Name = "Siege", Text = "hold a place", Needs = "a wall", Play = "count the hours" };
        story.Bible.Moves = new() { new() { Kind = "attack", Happens = "The gate is rammed.", Opens = "The yard is lost.", LeadsTo = story.Bible.Locations[0].Id } };
        h.Model.Handler = r => r.User.Contains("The adventure turns now")
            ? ModelResponse.Failure("scripted", "", ModelErrorKind.Unavailable, "no")
            : new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        var beats = new List<int>();
        for (int i = 0; i < 24; i++)
        {
            await h.Text("I look at the rain.");
            if (h.Session.State.PendingBeats.Any(b => b.Kind == "move")) beats.Add(i);
            await h.Beats();
        }
        Assert.Equal(2, beats.Count);
        Assert.Equal(1, story.Drama.MovesPlayed);
    }

    [Fact]
    public async Task Whoever_an_answer_brings_in_may_speak_carry_and_be_stood_next_to_at_once()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        string here = s.State.CurrentLocationId, there = s.State.Story.Bible.Locations.First(l => l.Id != here).Id;
        var runner = s.State.Creatures.Values.First(c => c.LocationId == here && !c.Dead && c.Id.StartsWith("npc:") && !s.State.PartyIds.Contains(c.Id) && s.State.Story.Register.Contains(c.Id));
        string item = s.State.Story.Register.OfKind(Dm.Core.Story.Memory.EntityKinds.Item).First().Id;
        runner.LocationId = there;
        s.State.Story.LeaveScene(runner.Id);
        Dm.Core.Story.Memory.CanonWriter.SetState(s.State.Story, runner.Id, Dm.Core.Story.Memory.Predicates.LocatedAt, there, null, "ev:000001");
        Dm.Core.Story.Memory.CanonWriter.SetState(s.State.Story, item, Dm.Core.Story.Memory.Predicates.HeldBy, there, null, "ev:000002");
        var plan = Harness.PlanObject("Somebody comes running with a bundle.", "none");
        var effects = (System.Text.Json.Nodes.JsonArray)plan["effects"]!;
        effects.Add(Harness.Effect("move_creature", ("target_ids", Harness.Ids(runner.Id)), ("where", "zone:" + s.State.Map.Zones[0].Id)));
        effects.Add(Harness.Effect("give_item", ("item_id", item), ("from_id", there), ("to_id", runner.Id)));
        effects.Add(Harness.Effect("spawn_creature", ("new_id", "new:chaser"), ("stat_block", "commoner"), ("name", "the chaser"), ("where", "near:" + runner.Id)));
        ((System.Text.Json.Nodes.JsonArray)plan["speech"]!).Add(new System.Text.Json.Nodes.JsonObject { ["speaker_id"] = runner.Id, ["text"] = "Help me!" });
        h.Model.Enqueue(plan.ToJsonString());
        var r = Harness.Result(await h.Text("I look at the rain."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Empty(r.Rejections);
        Assert.Contains(r.Speech, l => l.SpeakerId == runner.Id);
        Assert.Equal(here, runner.LocationId);
        Assert.Equal(runner.Id, s.State.Story.Facts.LiveValue(item, Dm.Core.Story.Memory.Predicates.HeldBy));
    }

    [Fact]
    public async Task A_move_may_show_the_secret_it_was_written_to_show()
    {
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        var secret = story.Trackers.Secrets.First(x => x.Importance >= 2 && story.Bible.Clues.Any(c => c.Reveals == x.Id));
        story.Bible.Form = new AdventureForm { Id = "siege", Name = "Siege", Text = "hold a place", Needs = "a wall", Play = "count the hours" };
        story.Bible.Moves = new() { new() { Kind = "reversal", Happens = secret.Text, Opens = "All is changed.", LeadsTo = story.Bible.Locations[0].Id } };
        int asked = 0;
        h.Model.Handler = r =>
        {
            if (!r.User.Contains("The adventure turns now")) return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
            asked++;
            Assert.Contains($"[{secret.Id}]; if it comes out whole", r.User);
            var plan = Harness.PlanObject(secret.Text, "none");
            ((System.Text.Json.Nodes.JsonArray)plan["proposals"]!).Add(new System.Text.Json.Nodes.JsonObject { ["kind"] = "reveal_secret", ["secret_id"] = secret.Id, ["quote"] = secret.Text });
            return new ModelResponse { Text = plan.ToJsonString(), Usage = new ModelUsage() };
        };
        for (int i = 0; i < TurnDirector.FirstMoveTurn + 3; i++) { await h.Text("I look at the rain."); await h.Beats(); }
        Assert.Equal(1, asked);
        Assert.True(secret.Revealed);
        Assert.Single(story.Drama.MovesTold);
    }

    [Fact]
    public async Task Alone_and_getting_nowhere_the_world_comes_to_the_protagonist()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        foreach (var c in s.State.Creatures.Values.Where(c => c.LocationId == s.State.CurrentLocationId && !s.State.PartyIds.Contains(c.Id)).ToList())
        {
            c.LocationId = "";
            s.State.Story.LeaveScene(c.Id);
        }
        var asked = new List<string>();
        h.Model.Handler = r =>
        {
            if (r.User.Contains("several attempts in a row have led nowhere")) lock (asked) asked.Add(r.User);
            return new ModelResponse { Text = Harness.Plan("Only snow."), Usage = new ModelUsage() };
        };
        s.State.PendingBeats.Clear();
        for (int i = 0; i < TurnDirector.AloneStillAfter; i++)
        {
            Assert.Empty(asked);
            await h.Text("I dig in the snow.");
            await h.Beats();
        }
        Assert.Single(asked);
    }

    [Fact]
    public async Task A_sign_already_shown_is_not_asked_for_again()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        var clock = s.State.Story.Trackers.Clocks.First(c => c.Portents.Count >= 2);
        var asked = new List<string>();
        h.Model.Handler = r =>
        {
            if (r.User.Contains("A portent is due")) lock (asked) asked.Add(r.User);
            return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        };
        foreach (var c in s.State.Story.Trackers.Clocks) c.PortentsDelivered = c.Filled;
        async Task Due()
        {
            s.State.PendingBeats.Clear();
            s.State.PendingBeats.Add(new() { Kind = Dm.Core.Story.Drama.InterruptTriggers.Portent, Revision = s.State.Revision });
            await h.Beats();
        }
        await Due();
        Assert.Empty(asked);
        clock.Filled = Math.Max(1, clock.Filled);
        clock.PortentsDelivered = clock.Filled - 1;
        string due = clock.Portents[clock.Filled - 1];
        await Due();
        Assert.Contains($"A portent is due: \"{due}\"", Assert.Single(asked));
    }

    [Fact]
    public async Task What_play_breaks_stays_broken_in_every_later_prompt_until_it_is_mended()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        string here = s.State.CurrentLocationId, there = s.State.Story.Bible.Locations.First(l => l.Id != here).Id;
        async Task Tell(string place, string thing, string now)
        {
            var plan = Harness.PlanObject("You look on.", "auto_success");
            plan["changed"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["place"] = place, ["thing"] = thing, ["now"] = now });
            h.Model.Enqueue(plan.ToJsonString());
            await h.Text("I look at the rain.");
        }
        await Tell(there, "the gate", "It lies flat in the lane, torn off its post.");
        await Tell("", "the bridge", "It is burnt through and cannot be crossed.");
        await Tell("loc:nowhere", "the moon", "It has fallen into the sea.");
        string prompt = s.PreviewPrompt("What does the heron eat?");
        Assert.Contains("# Changed in play", prompt);
        Assert.Contains("the gate: It lies flat in the lane", prompt);
        Assert.Contains("(here), the bridge: It is burnt through", prompt);
        Assert.DoesNotContain("It has fallen into the sea", prompt);
        await Tell(there, "gate", "It hangs again, on new timber.");
        prompt = s.PreviewPrompt("What does the heron eat?");
        Assert.Contains("It hangs again", prompt);
        Assert.DoesNotContain("It lies flat in the lane", prompt);
    }

    [Fact]
    public async Task The_world_makes_its_prepared_moves_in_order_and_leaves_time_between_them()
    {
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        string elsewhere = story.Bible.Locations.First(l => l.Id != h.Session.State.CurrentLocationId).Id;
        story.Bible.Form = new AdventureForm { Id = "siege", Name = "Siege", Text = "hold a place", Needs = "a wall", Play = "count the hours" };
        story.Bible.Moves = new()
        {
            new() { Kind = "attack", Happens = "The gate is rammed.", Opens = "The yard is lost.", LeadsTo = elsewhere },
            new() { Kind = "reversal", Happens = "The captain opens the gate.", Opens = "He can be stopped.", LeadsTo = elsewhere },
        };
        var asked = new List<string>();
        h.Model.Handler = r =>
        {
            if (r.User.Contains("The adventure turns now")) lock (asked) asked.Add(r.User);
            return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        };
        async Task Play(int turns) { for (int i = 0; i < turns; i++) { await h.Text("I look at the rain."); await h.Beats(); } }
        await Play(TurnDirector.FirstMoveTurn - 3);
        Assert.Empty(asked);
        await Play(6);
        Assert.Contains("The gate is rammed.", Assert.Single(asked));
        Assert.Equal(1, story.Drama.MovesPlayed);
        await Play(TurnDirector.MoveEvery + 4);
        Assert.Equal(2, asked.Count);
        Assert.Contains("The captain opens the gate.", asked[1]);
        Assert.Contains("# The great turns so far", asked[1]);
        await Play(TurnDirector.MoveEvery + 4);
        Assert.Equal(2, asked.Count);     // none left
    }
}
