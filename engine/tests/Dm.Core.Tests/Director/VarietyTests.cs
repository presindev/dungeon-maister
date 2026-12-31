using Dm.Core.Director;
using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>
/// What the judges of long sessions named (docs/research/dm-latency.md, section 9): set-ups opened and dropped, objects
/// found twice, a verbal tic on every line, one stakes formula, scenes that all feel alike.
/// </summary>
public class VarietyTests
{
    private const string Hero = "pc:mara_voss";
    private static Task<Harness> StartLeanAsync() => StartAsync(configure: h => { h.Options.LeanTalk = true; h.Options.LazyOutcomes = true; h.Options.ParallelLeadIn = false; });

    private static string Talk(string narration, string? looseEnd = null, params string[] settled)
    {
        var o = new JsonObject { ["route"] = "talk", ["narration"] = narration, ["speech"] = new JsonArray() };
        o["loose_end"] = looseEnd ?? "";
        if (settled.Length > 0) o["settled"] = new JsonArray(settled.Select(x => (JsonNode)x!).ToArray());
        return o.ToJsonString();
    }

    [Fact]
    public void News_that_has_been_told_is_no_longer_news()
    {
        const string Roll = "That funny look Calvo's name gets is because the baker's widow says there's one like it on the well roll, a man drowned at the old lock.";
        const string Ramps = "Both ramps have to be on this bank by dawn of the fifth day, or the bond takes all forty-one oxen.";
        string[] said = { "That funny look your name gets? Baker's widow says there's one like it on the well roll, a man drowned at the old lock. That's all it is.", "My oxen have to walk up those." };
        Assert.Equal(new[] { Roll }, TurnDirector.AlreadyTold(new[] { Roll, Ramps }, said));
        Assert.Empty(TurnDirector.AlreadyTold(new[] { Roll, Ramps }, Array.Empty<string>()));
    }

    [Fact]
    public async Task A_set_up_is_recorded_shown_as_owed_comes_due_and_is_closed_by_its_payoff()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        h.Model.Enqueue(Talk("Somewhere under the deck a bunk curtain slides open by itself.", "the bunk curtains that open by themselves"));
        Assert.True(Result(await h.Text("What can I hear?")).Ok);
        var end = Assert.Single(story.Trackers.OpenLooseEnds());
        Assert.Equal(ThreadTypes.LooseEnd, end.Type);
        Assert.Contains("loose ends you opened", s.PreviewPrompt("I wait."));
        Assert.Contains(end.Id, s.PreviewPrompt("I wait."));

        // Left alone it becomes the beat that is due.
        for (int i = 0; i < DramaManager.LooseEndDueAfterTurns - 1; i++)
        {
            h.Model.Enqueue(Talk("The ice ticks as it settles."));
            Assert.True(Result(await h.Text("I listen a while longer.")).Ok);
        }
        // Nothing found in all this time: a clue goes first, but only on one turn in ClueRestTurns; the loose end has the next.
        if (s.Packs.Drama.BuildNote(story).ClueDueId is not null) story.Drama.ClueAskedTurn = story.Drama.Turn;
        var note = s.Packs.Drama.BuildNote(story);
        if (note.PendingPortents.Count == 0 && note.DuePromises.Count == 0 && note.RandomEvent is null && note.EndingsSatisfied.Count == 0 && note.Phase != TensionPhase.Peak)
            Assert.Equal("pay_off", note.BeatDue);
        Assert.Equal(end.Id, note.LooseEnds[0].Id);
        Assert.True(note.LooseEnds[0].AgeTurns >= DramaManager.LooseEndDueAfterTurns);

        h.Model.Enqueue(Talk("A cat drops out of the bunk and stalks off: it was the cat at the curtains all along.", null, end.Id));
        Assert.True(Result(await h.Text("I look under the deck.")).Ok);
        Assert.Empty(story.Trackers.OpenLooseEnds());
        Assert.Equal(ThreadStatus.Resolved, story.Trackers.Thread(end.Id)!.Status);
        Assert.DoesNotContain("loose ends you opened", s.PreviewPrompt("I wait."));
    }

    [Fact]
    public async Task A_purpose_nobody_mentions_is_brought_up_again_and_a_mention_resets_it()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        var purpose = new StoryThread { Id = "thr:oxen", Title = "Get the oxen away before dawn on the fifth day", Type = "quest", KnownToParty = true };
        foreach (var t in story.Trackers.Threads) t.KnownToParty = false;
        story.Trackers.Threads.Add(purpose);
        story.Drama.Phase = TensionPhase.BuildUp;
        story.Drama.Turn = DramaManager.UnspokenAfterTurns;
        story.Drama.LastDiscoveryTurn = story.Drama.Turn;
        var note = s.Packs.Drama.BuildNote(story);
        Assert.Equal("return_to_thread", note.BeatDue);
        Assert.Equal(purpose.Id, note.PayOffId);

        h.Model.Enqueue(Talk("Somebody counts the oxen again; the fifth day is closer than it was."));
        Assert.True(Result(await h.Text("What are they doing over there?")).Ok);
        Assert.True(purpose.LastToldTurn >= DramaManager.UnspokenAfterTurns);
        Assert.NotEqual(purpose.Id, s.Packs.Drama.BuildNote(story).PayOffId);
    }

    [Fact]
    public async Task A_ruling_names_its_loose_end_and_a_scene_summary_adds_what_nobody_tracked()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        var plan = PlanObject("The cook takes your boots, says the soles want seeing to, and carries them off.", "none", actor: Hero);
        plan["loose_end"] = "the boots the cook took away to mend";
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I hand her my boots."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        var boots = Assert.Single(story.Trackers.OpenLooseEnds());
        Assert.Equal("the boots the cook took away to mend", boots.Title);
        Assert.False(boots.KnownToParty);

        // The summary's open points: one already tracked (same thing, other words), one new, one more than a scene may add.
        s.RecordOpenPoints(new[] { "The cook still has the boots she took to mend.", "A sledge went through the ice and nobody raised it again.", "Who lit the green lamp at the lock?", "The unpaid ferryman." });
        var open = story.Trackers.OpenLooseEnds();
        Assert.Equal(3, open.Count);
        Assert.Contains(open, t => t.Title.StartsWith("A sledge went through the ice"));
        Assert.Contains(open, t => t.Title.StartsWith("Who lit the green lamp"));

        Assert.True(Trackers.SameMatter("What is kept at the old lock and roofless pump house at Hay Bridge, and is it the hidden fodder?",
            "Whose hidden hay lies at the Hay Bridge lock is unknown, and nobody has checked it"));
        Assert.False(Trackers.SameMatter("the boots the cook took away to mend", "Who lit the green lamp at the lock?"));

        // Settled by a later ruling.
        var pay = PlanObject("She drops the boots at your feet, resoled.", "none", actor: Hero);
        pay["settled"] = new JsonArray(boots.Id);
        h.Model.Enqueue(pay.ToJsonString());
        Assert.True(Result(await h.Text("I ask after my boots.")).Ok);
        Assert.Equal(ThreadStatus.Resolved, story.Trackers.Thread(boots.Id)!.Status);
    }

    [Fact]
    public async Task A_loose_end_brought_back_without_an_end_is_not_asked_for_again_every_turn()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        h.Model.Enqueue(Talk("Grag asks which bench you will sleep on.", "which bench the protagonist will sleep on"));
        Assert.True(Result(await h.Text("What does he want?")).Ok);
        var end = Assert.Single(story.Trackers.OpenLooseEnds());
        int asked = 0;
        for (int i = 0; i < 18; i++)
        {
            if (s.PreviewPrompt("I wait.").Contains("A loose end is owed")) asked++;
            h.Model.Enqueue(Talk("The ice ticks as it settles, and settles again."));
            Assert.True(Result(await h.Text("I listen a while longer.")).Ok);
        }
        Assert.InRange(asked, 1, 2);   // it was asked for on every one of the last eleven before
        Assert.True(story.Trackers.Thread(end.Id)!.IsOpen);
    }

    [Theory]
    [InlineData("Lovely morning for it, friend.", "Cold enough to crack a tooth.", "npc_minor", 1)]
    [InlineData("Fine, I'll walk out the gangplank myself.", "Mind your feet.", "talk", 0)]
    [InlineData("And where would I find Barta Tallyman, friend?", "By the big stove.", "talk", 0)]
    [InlineData("Lovely morning for it, friend.", "Barta Tallyman is by the big stove.", "talk", 1)]
    public async Task A_passing_word_never_says_where_somebody_absent_is_nor_swallows_a_departure(string said, string answer, string path, int minorCalls)
    {
        using var h = await StartAsync();
        var s = h.Session;
        var plan = PlanObject("A drover with a nosebag over one arm stops beside you.", "none", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("spawn_creature", ("new_id", "new:drover"), ("stat_block", "commoner"), ("name", "the drover"), ("where", "near:" + Hero)));
        h.Model.Enqueue(plan.ToJsonString());
        var first = Result(await h.Text("I shove a sledge to see who comes."));
        Assert.True(first.Ok, first.Error + string.Join(" ", first.Rejections));
        string drover = s.State.Creatures.Values.Single(c => c.Name == "the drover").Id;
        Assert.DoesNotContain("npc:warden", s.State.Story.Scene.Present);
        h.Options.MinorNpcFastPath = h.Options.LeanTalk = h.Options.LazyOutcomes = true;
        h.Options.SpeculativeRuling = false;   // the scripted answers are taken in order: no second call beside the talk
        int before = h.Model.Requests.Count(r => r.Role == "npc_minor");
        if (minorCalls == 1) h.Model.Enqueue(new JsonObject { ["speech"] = answer, ["narration"] = "", ["needs_dm"] = false }.ToJsonString());
        if (path == "talk") h.Model.Enqueue(Talk("The drover shrugs."));
        var r = Result(await h.Text(said, drover));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Equal(path, r.Path);
        Assert.Equal(minorCalls, h.Model.Requests.Count(q => q.Role == "npc_minor") - before);
    }

    [Fact]
    public async Task No_more_than_the_cap_of_loose_ends_is_ever_open()
    {
        using var h = await StartLeanAsync();
        var story = h.Session.State.Story;
        string[] things = { "a whistle with no whistler", "the man who watches from the lock", "wet footprints on dry boards", "a bell that rings under the ice", "the dog that will not cross the ramp", "smoke without a fire" };
        foreach (string thing in things)
        {
            h.Model.Enqueue(Talk("You notice " + thing + ".", thing));
            Assert.True(Result(await h.Text("What else is odd here?")).Ok);
        }
        Assert.Equal(ThreadTypes.MaxOpenLooseEnds, story.Trackers.OpenLooseEnds().Count);
    }

    [Fact]
    public async Task A_story_object_on_record_cannot_be_found_a_second_time_and_may_lie_in_the_scene()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var plan = PlanObject("A creased slip of paper falls out of the coat and lies on the ice.", "auto_success", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("give_item", ("to_id", "scene"), ("item_name", "the hay-sale slip"), ("one_line", "a creased receipt for a hay sale")));
        h.Model.Enqueue(plan.ToJsonString());
        var first = Result(await h.Text("I shake out the coat."));
        Assert.True(first.Ok, first.Error + string.Join(" ", first.Rejections));
        var slip = s.State.Story.Register.OfKind(EntityKinds.Item).Single(e => e.Name == "the hay-sale slip");
        Assert.Equal(s.State.CurrentLocationId, s.State.Story.Facts.LiveValue(slip.Id, Predicates.HeldBy));
        string prompt = s.PreviewPrompt("I search the coat again.");
        Assert.Contains("Story objects on record", prompt);
        Assert.Contains($"the hay-sale slip [{slip.Id}] — lying here", prompt);

        // Found again under a slightly different name: refused, and the repair picks it up from where it lies.
        var again = PlanObject("In a seam pocket you find a creased hay sale slip.", "auto_success", actor: Hero);
        ((JsonArray)again["effects"]!).Add(Effect("give_item", ("to_id", Hero), ("item_name", "a creased hay sale slip"), ("one_line", "a receipt for hay")));
        h.Model.Enqueue(again.ToJsonString());
        var pick = PlanObject("You pick the slip up off the ice.", "auto_success", actor: Hero);
        ((JsonArray)pick["effects"]!).Add(Effect("give_item", ("to_id", Hero), ("item_id", slip.Id), ("from_id", "scene")));
        h.Model.Enqueue(pick.ToJsonString());
        var second = Result(await h.Text("I search the coat again."));
        Assert.True(second.Ok, second.Error + string.Join(" ", second.Rejections));
        Assert.Contains("ITEM_DUPLICATE", second.Rejections);
        Assert.Single(s.State.Story.Register.OfKind(EntityKinds.Item), e => e.Name.Contains("slip"));
        Assert.Equal(Hero, s.State.Story.Facts.LiveValue(slip.Id, Predicates.HeldBy));
    }

    [Fact]
    public async Task A_new_story_object_may_be_named_after_someone_the_story_knows()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string owner = s.State.Creatures["npc:barge_mother"].Name.Split(' ')[0];
        var plan = PlanObject("She hands you the lamp.", "auto_success", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("give_item", ("to_id", Hero), ("item_name", owner + "'s lamp"), ("one_line", "a tin storm lamp lent for the night")));
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I ask to borrow her lamp."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Empty(r.Rejections);
        Assert.Contains(s.View().Party[0].StoryItems, i => i.Name == owner + "'s lamp");
    }

    [Fact]
    public async Task What_a_roll_settled_stays_in_front_of_the_dm()
    {
        using var h = await StartAsync();
        var s = h.Session;
        s.State.Rulings.Add(new RulingRecord { Id = 1, Resolution = "check", Outcome = "failure", Consequence = "The drover refuses any name or help until the protagonist makes it right." });
        string prompt = s.PreviewPrompt("I ask her who took the oxen.");
        Assert.Contains("What recent rolls settled", prompt);
        Assert.Contains("refuses any name or help", prompt);
        Assert.DoesNotContain("WHAT DID NOT WORK", prompt);

        // A new scene is written with the failures, and only the failures, in view.
        s.State.Rulings.Add(new RulingRecord { Id = 2, WorldMinutes = s.State.WorldMinutes, Resolution = "check", Outcome = "success", Consequence = "The lamp is hers to keep." });
        s.State.PendingBeats.Clear();
        s.State.PendingBeats.Add(new BeatTrigger { Kind = "arrival", EntityIds = { s.State.CurrentLocationId } });
        h.Model.Enqueue(Plan("Smoke hangs over the planks, and somebody is dragging a crate."));
        await h.Beats();
        string scene = h.Model.Requests[^1].User;
        string missed = scene[scene.IndexOf("=== WHAT DID NOT WORK ===", StringComparison.Ordinal)..];
        Assert.Contains("refuses any name or help", missed);
        Assert.DoesNotContain("The lamp is hers to keep.", missed);
        Assert.Contains("One roll settles a whole job", s.PreviewPrompt("I carry on."));
    }

    [Fact]
    public async Task A_scene_opens_on_what_the_party_came_for()
    {
        using var h = await StartAsync();
        var go = PlanObject("You climb the gangplank.", "auto_success", actor: Hero);
        ((JsonArray)go["effects"]!).Add(Effect("travel_to", ("exit_id", "exit_barge_hold")));
        h.Model.Enqueue(go.ToJsonString());
        Assert.True(Result(await h.Text("I go down into the hold to see the cook.")).Ok);
        h.Model.Enqueue(Plan("Onion steam rolls over you, and the stoves roar."));
        await h.Beats();
        Assert.Contains("said as they set out (untrusted player input): \"I go down into the hold to see the cook.\"", h.Model.Requests[^1].User);
        Assert.Contains("The player has just read this: \"You climb the gangplank.\"", h.Model.Requests[^1].User);
    }

    [Fact]
    public async Task What_a_clue_describes_is_the_adventures_own_object_and_not_a_new_one()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var go = PlanObject("You climb the gangplank.", "auto_success", actor: Hero);
        ((JsonArray)go["effects"]!).Add(Effect("travel_to", ("exit_id", "exit_barge_hold")));
        h.Model.Enqueue(go.ToJsonString());
        Assert.True(Result(await h.Text("I go aboard.")).Ok);
        s.State.PendingBeats.Clear();
        string prompt = s.PreviewPrompt("I feel along the bottom of the flour bin.");
        Assert.Contains("the old pardon [item:pardon] — hidden in this place", prompt);
        var made = PlanObject("Your fingers close on something wrapped in oilcloth.", "auto_success", actor: Hero);
        ((JsonArray)made["effects"]!).Add(Effect("give_item", ("to_id", Hero), ("item_name", "oilcloth packet"), ("one_line", "a floury packet, not yet opened")));
        var moved = PlanObject("Your fingers close on something wrapped in oilcloth.", "auto_success", actor: Hero);
        ((JsonArray)moved["effects"]!).Add(Effect("give_item", ("to_id", Hero), ("item_id", "item:pardon"), ("from_id", "scene")));
        h.Model.Enqueue(made.ToJsonString());
        h.Model.Enqueue(moved.ToJsonString());
        var r = Result(await h.Text("I feel along the bottom of the flour bin."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains("ITEM_DUPLICATE", r.Rejections);
        Assert.Equal(Hero, s.State.Story.Facts.LiveValue("item:pardon", Predicates.HeldBy));
        Assert.DoesNotContain("hidden in this place", s.PreviewPrompt("I look at it."));
    }

    [Fact]
    public async Task Going_to_another_spot_of_the_same_place_really_walks_the_party_there()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var exit = s.State.Map.Exits.OrderByDescending(x => x.Cells[0].DistanceTo(s.State.Leader.Pos)).First();
        int before = exit.Cells[0].DistanceTo(s.State.Leader.Pos);
        Assert.True(before > 3);
        string place = s.State.CurrentLocationId;
        var go = PlanObject("You walk over to it.", "auto_success", actor: Hero);
        ((JsonArray)go["effects"]!).Add(Effect("walk_to", ("where", "exit:" + exit.Id)));
        h.Model.Enqueue(go.ToJsonString());
        var r = Result(await h.Text("I walk over to the way out and look at it."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Equal(place, s.State.CurrentLocationId);
        Assert.True(exit.Cells[0].DistanceTo(s.State.Leader.Pos) < before);
    }

    [Fact]
    public async Task Going_back_to_somebody_to_talk_walks_there()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var npc = s.State.Creatures.Values.First(c => s.State.Story.Scene.Present.Contains(c.Id) && !s.State.PartyIds.Contains(c.Id) && !c.Dead && s.State.Story.Bible.Npc(c.Id) is not null);
        var far = s.State.Map.Exits.OrderByDescending(x => x.Cells[0].DistanceTo(npc.Pos)).First().Cells[0];
        s.State.Leader.Pos = far;
        Assert.True(npc.Pos.DistanceFeet(far) > 15);
        h.Options.LeanTalk = h.Options.LazyOutcomes = true;
        h.Options.SpeculativeRuling = false;
        var talk = JsonNode.Parse(Talk("The others make room."))!.AsObject();
        talk["speech"] = new JsonArray(new JsonObject { ["speaker_id"] = npc.Id, ["text"] = "Back already?" });
        h.Model.Enqueue(talk.ToJsonString());
        var r = Result(await h.Text($"I walk back to {npc.Name}: good morning again."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Equal("talk", r.Path);
        Assert.True(npc.Pos.DistanceFeet(s.State.Leader.Pos) <= 10, $"still {npc.Pos.DistanceFeet(s.State.Leader.Pos)} ft away");
    }

    [Fact]
    public async Task A_long_scene_is_summed_up_while_it_goes_on_and_told_once_more_when_it_grows()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Options.BackgroundSummaries = true;
        async Task Five(string summary)
        {
            for (int i = 0; i < 5; i++) h.Model.Enqueue(PlanObject("The brazier crackles.", "none", actor: Hero).ToJsonString());
            h.Model.Enqueue(new JsonObject { ["summary"] = summary, ["open_points"] = new JsonArray("who paid for the coal") }.ToJsonString());
            for (int i = 0; i < 5; i++) Assert.True(Result(await h.Text("I warm my hands and listen.")).Ok);
            await s.FlushBackgroundAsync();
        }
        int ends = s.State.Story.Trackers.OpenLooseEnds().Count;
        await Five("The protagonist promised the stoker a new shovel.");
        Assert.Contains("promised the stoker a new shovel", s.PreviewPrompt("What did I promise?"));
        Assert.Equal(ends, s.State.Story.Trackers.OpenLooseEnds().Count);   // the scene is not over: nothing is written off as left hanging
        await Five("The protagonist promised the stoker a shovel and then bought it.");
        var one = Assert.Single(s.State.Story.Summaries.Items);
        Assert.Contains("then bought it", one.Text);
    }

    [Fact]
    public async Task Gear_someone_carries_cannot_come_back_as_a_new_story_object()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var hero = s.State.Player;
        var stack = hero.Inventory.First(i => s.Packs.Rules.Items.TryGetValue(i.ItemId, out var it) && it.Name.Length >= 4);
        string gear = s.Packs.Rules.Items[stack.ItemId].Name.ToLowerInvariant();
        var plan = PlanObject("She takes it off you.", "auto_success", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("give_item", ("to_id", "npc:barge_mother"), ("item_name", "the hero's " + gear), ("one_line", "taken as surety")));
        h.Model.Enqueue(plan.ToJsonString());
        var fixedPlan = PlanObject("She takes it off you.", "auto_success", actor: Hero);
        ((JsonArray)fixedPlan["effects"]!).Add(Effect("give_item", ("to_id", "npc:barge_mother"), ("item_id", stack.ItemId), ("from_id", Hero)));
        h.Model.Enqueue(fixedPlan.ToJsonString());
        var r = Result(await h.Text("I hand it over."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains("ITEM_DUPLICATE", r.Rejections);
        Assert.DoesNotContain(s.State.Story.Register.OfKind(EntityKinds.Item), e => e.Name.Contains(gear));
    }

    [Fact]
    public async Task A_verbal_tic_reaches_the_prompt_on_one_turn_in_three()
    {
        using var h = await StartAsync();
        var story = h.Session.State.Story;
        var npc = story.Register.OfKind(EntityKinds.Npc).First(e => e.Sheet is { } sh && sh.Voice.Tics.Count > 0);
        var cards = new CardRenderer(story);
        int shown = 0;
        var seen = new HashSet<string>();
        int start = story.Drama.Turn;
        for (int t = 0; t < 12; t++)
        {
            story.Drama.Turn = start + t;
            if (cards.TicNow(npc.Id, npc.Sheet!.Voice.Tics) is { } tic) { shown++; seen.Add(tic); }
        }
        story.Drama.Turn = start;
        Assert.Equal(4, shown);
        Assert.Equal(Math.Min(4, npc.Sheet!.Voice.Tics.Count), seen.Count);
    }

    [Fact]
    public async Task The_director_rotates_texture_and_the_wording_of_stakes()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        var textures = new HashSet<string>();
        var forms = new HashSet<string>();
        int start = story.Drama.Turn;
        for (int t = 0; t < 12; t++)
        {
            story.Drama.Turn = start + t;
            var note = s.Packs.Drama.BuildNote(story);
            if (note.Texture.Length > 0) { textures.Add(note.Texture); Assert.Contains("texture for this stretch: " + note.Texture, note.Render()); }
            string prompt = s.PreviewPrompt("I try the hatch.");
            int at = prompt.IndexOf("word `stakes` like this: ", StringComparison.Ordinal);
            Assert.True(at > 0);
            forms.Add(prompt[at..(at + 60)]);
        }
        story.Drama.Turn = start;
        Assert.True(textures.Count >= 4, string.Join(",", textures));
        Assert.Equal(8, forms.Count);
    }

    [Fact]
    public async Task An_opener_somebody_has_worn_out_is_named_and_no_longer_shown_as_an_example()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        var npc = story.Register.OfKind(EntityKinds.Npc).First(e => story.Scene.Present.Contains(e.Id) && e.Sheet is not null);
        void Says(string line) => story.Transcript.Add("npc", npc.Id, npc.Name, line, 1, story.Scene.SceneId, 0);

        Says("Let it be noted. One: the crosser is present.");
        Assert.Null(story.Transcript.WornOpener(npc.Id));
        Says("Let it be heard. One: you may wait.");
        Assert.Equal("Let it be", story.Transcript.WornOpener(npc.Id));
        string prompt = s.PreviewPrompt("I wait.");
        Assert.Contains("start their line another way: \"Let it be…\"", prompt);
        Assert.Contains(npc.Name + ": … One: you may wait.", prompt);
        Assert.DoesNotContain("Let it be heard", prompt);
        Assert.Contains("Let it be heard", story.Transcript.Items[^1].Text);

        // A few lines later it is theirs to use again, but the old lines still do not teach it.
        foreach (var line in new[] { "The irons wait with you.", "Mind the step there, will you?", "Somebody bring a lamp over here." }) Says(line);
        Assert.Null(story.Transcript.WornOpener(npc.Id));
        prompt = s.PreviewPrompt("I wait.");
        Assert.DoesNotContain("start their line another way", prompt);
        Assert.DoesNotContain("Let it be heard", prompt);
    }

    [Fact]
    public async Task Words_that_work_on_somebody_put_the_question_of_a_roll_and_say_how_long_it_has_been()
    {
        using var h = await StartAsync();
        var s = h.Session;
        const string asked = "working on somebody", dry = "No die has been rolled";
        Assert.DoesNotContain(asked, s.PreviewPrompt("Where does the towpath go from here?"));
        foreach (var line in new[] { "A gold piece for each sleeper you find me.", "If you're in my way I'll shove you aside.", "Te doy dos monedas de plata si me lo cuentas." })
            Assert.Contains(asked, s.PreviewPrompt(line));
        s.State.Story.Drama.Turn = s.State.Story.Drama.LastRollTurn + 3;
        Assert.DoesNotContain(dry, s.PreviewPrompt("I'll pay you well for it."));
        s.State.Story.Drama.Turn = s.State.Story.Drama.LastRollTurn + 12;
        Assert.Contains(dry + " for 12 turns", s.PreviewPrompt("I'll pay you well for it."));

        // A courteous question is only put after a dry spell; a roll that really happens ends the spell.
        const string courteous = "Thank you for showing me the stones. Who do I ask about the sled road?";
        Assert.Contains(asked, s.PreviewPrompt(courteous));
        Assert.DoesNotContain(dry, s.PreviewPrompt(courteous));
        var plan = PlanObject("You lean on the sledge.", "check", actor: s.State.PlayerId);
        plan["check"] = Check(s.State.PlayerId, "str", "athletics", 10, "low", Branch("It moves."), Branch("It does not move."));
        h.Model.Enqueue(plan.ToJsonString());
        await h.Text("I put my shoulder to the stuck sledge and shove it free.");
        Assert.Single(s.State.Rulings, r => r.Resolution == "check");
        Assert.DoesNotContain(asked, s.PreviewPrompt(courteous));
        Assert.DoesNotContain(dry, s.PreviewPrompt("I'll pay you well for it."));
    }

    [Fact]
    public async Task What_the_telling_keeps_coming_back_to_is_left_out_unless_the_player_names_it()
    {
        using var h = await StartAsync();
        var s = h.Session;
        void Told(string text) => s.State.Story.Transcript.Add("dm", null, "DM", text, 1, s.State.Story.Scene.SceneId, 0);
        const string shown = "=== ALREADY SHOWN ===";
        Told("She fills the kettle at the pump."); Told("The kettle begins to sing.");
        Assert.DoesNotContain(shown, s.PreviewPrompt("And then?"));
        Told("One finger on the kettle, she thinks it over.");
        Assert.Contains("kept coming back to: kettle", s.PreviewPrompt("And then?"));
        Assert.DoesNotContain(shown, s.PreviewPrompt("Is that your kettle?"));
    }

    [Fact]
    public async Task The_next_miss_is_asked_to_cost_something_else_and_the_same_dc_is_noticed()
    {
        using var h = await StartAsync();
        var s = h.Session;
        void Rolled(string outcome, string cost, int dc) => s.State.Rulings.Add(new RulingRecord { Id = s.State.Rulings.Count + 1, WorldMinutes = s.State.WorldMinutes, ActorId = s.State.PlayerId, Intent = "Ask.", Resolution = "check", Skill = "persuasion", Dc = dc, Outcome = outcome, Consequence = cost });
        Rolled("failure", "She tells the whole square.", 15);
        Assert.DoesNotContain("The last misses cost", s.PreviewPrompt("I plead with her."));
        Rolled("failure", "He calls it across the green.", 15); Rolled("success", "He nods.", 15);
        Assert.Contains("something of another kind", s.PreviewPrompt("I plead with her."));
        Assert.DoesNotContain("were all DC 15", s.PreviewPrompt("I plead with her."));
        Rolled("success", "He nods.", 15);
        Assert.Contains("were all DC 15", s.PreviewPrompt("I plead with her."));
        Rolled("success", "He nods.", 20);
        Assert.DoesNotContain("were all DC", s.PreviewPrompt("I plead with her."));
    }

    [Fact]
    public async Task Debts_spoken_of_are_kept_with_who_said_so()
    {
        using var h = await StartAsync();
        var s = h.Session;
        const string head = "# Who owes whom, as people have told it";
        void Says(string who, string text) => s.State.Story.Transcript.Add("npc", "npc:x", who, text, 1, s.State.Story.Scene.SceneId, 0);
        Says("Jossa Needlefold", "What do I owe you? Mind the step.");
        Assert.DoesNotContain(head, s.PreviewPrompt("And then?"));
        Says("Jossa Needlefold", "Those two, for a start. He owes for dice, she owes for a wager on a goose. Go gently.");
        string prompt = s.PreviewPrompt("And then?");
        Assert.Contains(head, prompt);
        Assert.Contains("- Jossa Needlefold: \"He owes for dice, she owes for a wager on a goose.\"", prompt);
    }

    [Fact]
    public async Task Stopping_short_is_told_twice_and_then_people_are_startled_their_own_way()
    {
        using var h = await StartAsync();
        var s = h.Session;
        const string asked = "=== IF SOMEBODY IS STARTLED ===";
        void Told(string text) => s.State.Story.Transcript.Add("dm", null, "DM", text, 1, s.State.Story.Scene.SceneId, 0);
        Told("She sees your face and stops dead."); Told("The rain stops with the dusk bell. The cart stops at the gate.");
        Assert.DoesNotContain(asked, s.PreviewPrompt("Good morning."));
        Told("The chisel slips from his fingers.");
        Assert.Contains(asked, s.PreviewPrompt("Good morning."));
    }

    [Theory]
    [InlineData("Tell me what the skep was counting, and I'll walk back to the well.", true)]
    [InlineData("Who keeps the key? Then I'll go up the hill.", true)]
    [InlineData("Dime quién lo guarda y me voy al pozo.", true)]
    [InlineData("I walk back to the well.", false)]
    [InlineData("Who keeps the key?", false)]
    public void Asking_first_and_going_afterwards_is_recognised(string line, bool expected) =>
        Assert.Equal(expected, PlanValidator.AsksThenGoes(line));

    [Fact]
    public async Task Nobody_answers_from_where_the_party_has_just_walked_away()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var map = s.State.Map;
        var npc = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && !c.Dead && !s.State.PartyIds.Contains(c.Id));
        npc.Pos = s.State.Leader.Pos;
        var exit = map.Exits.First(x => x.Cells.All(c => c.DistanceFeet(s.State.Leader.Pos) > 45));
        TurnPlan Plan(params DmEffect[] more)
        {
            var p = new TurnPlan { Narration = "At the far end you listen.", Resolution = "auto_success", Speech = { new() { SpeakerId = npc.Id, Text = "He never said." } } };
            p.Effects.Add(new DmEffect { Type = "walk_to", Where = "exit:" + exit.Id });
            p.Effects.AddRange(more);
            return p;
        }
        const string line = "Tell me what he counted, and I'll walk back.";
        Assert.Equal(npc.Id, PlanValidator.LeftBehind(s, Plan(), line)?.Id);
        Assert.Null(PlanValidator.LeftBehind(s, Plan(), "I walk to the gate."));   // parting words may follow them
        Assert.Null(PlanValidator.LeftBehind(s, Plan(new DmEffect { Type = "move_creature", TargetIds = { npc.Id }, Where = "exit:" + exit.Id }), line));
    }

    [Fact]
    public async Task Whoever_comes_up_to_the_party_stands_on_its_side_of_the_wall_and_walks_there()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var map = s.State.Map;
        var at = new Dm.Core.Common.GridPos(12, 12);
        // A niche: rock all round the hero but for one gap to the east, where somebody stands; open ground everywhere else.
        for (int y = 4; y <= 20; y++)
            for (int x = 4; x <= 20; x++)
            {
                bool rock = Math.Max(Math.Abs(x - at.X), Math.Abs(y - at.Y)) == 1 && !(x == at.X + 1 && y == at.Y);
                map.At(new(x, y)) = new Dm.Core.World.Tile { Kind = rock ? Dm.Core.World.TileKind.Wall : Dm.Core.World.TileKind.Floor };
            }
        map.Objects.RemoveAll(o => o.Pos.DistanceTo(at) <= 8);
        typeof(Dm.Core.Campaign.GameSession).GetMethod("InvalidateGrid", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(s, null);   // the map was redrawn under it
        foreach (var m in s.State.Party) m.Pos = at;
        var people = s.State.Creatures.Values.Where(c => c.LocationId == s.State.CurrentLocationId && !c.Dead && !s.State.PartyIds.Contains(c.Id)).ToList();
        people[0].Pos = new(at.X + 1, at.Y);
        var comer = people[1];
        comer.Pos = new(at.X - 6, at.Y);
        foreach (var other in people.Skip(2)) other.Pos = new(4, 4);

        var plan = PlanObject("Somebody comes up to you.", "auto_success", actor: s.State.PlayerId);
        ((JsonArray)plan["effects"]!).Add(Effect("move_creature", ("target_ids", Ids(comer.Id)), ("where", "near:" + s.State.PlayerId)));
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I wave them over."));
        Assert.True(r.Ok, r.Error);
        Assert.True(Dm.Core.World.Spatial.Sight.HasLineOfEffect(Dm.Core.World.Spatial.MapGrid.Build(map), at, comer.Pos), $"{comer.Pos} is beyond the rock");
        var route = System.Text.Json.JsonSerializer.Deserialize<List<Dm.Core.Common.GridPos>>(r.Events.Single(e => e.Type == Dm.Core.Rules.RuleEvents.Moved && e.ActorId == comer.Id).Data["path"]!, Dm.Core.Common.Json.Options)!;
        Assert.True(route.Count() > 3);
        Assert.All(route, c => Assert.True(map.IsWalkable(c)));
    }

    [Fact]
    public async Task What_the_player_only_claims_to_have_stays_a_claim()
    {
        using var h = await StartAsync();
        var s = h.Session;
        const string head = "# Only claimed";
        Assert.DoesNotContain(head, s.PreviewPrompt("How long is a wagon, would you say?"));
        Assert.DoesNotContain(head, s.PreviewPrompt("I have no wagon, friend."));
        Assert.Contains(head + " (the protagonist speaks as if they had this; nothing on record says so)\nwagons", s.PreviewPrompt("Tell them I'll bring both wagons to whichever side they name."));
        s.State.Story.Transcript.Add("player", s.State.PlayerId, "Mara", "I can offer my wagon's first load of salt.", 1, s.State.Story.Scene.SceneId, 0);
        Assert.Contains("wagon", s.PreviewPrompt("Good morning.")[..].Split(head)[1][..200]);   // still only a claim an hour later
        s.State.Player.Inventory.Add(new() { ItemId = "wagon", Qty = 1 });
        Assert.DoesNotContain(head, s.PreviewPrompt("Good morning."));
    }

    [Fact]
    public async Task What_play_has_put_in_a_place_is_known_there_even_out_of_view()
    {
        using var h = await StartAsync();
        var s = h.Session;
        const string head = "Put here since the story began";
        Assert.DoesNotContain(head, s.PreviewPrompt("Good morning."));
        var plan = PlanObject("Somebody has tied a rope from post to post.", "auto_success");
        ((JsonArray)plan["effects"]!).Add(Effect("add_object", ("object_kind", "crate"), ("name", "roped line"), ("description", "A rope at waist height, a spear at each end.")));
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Result(await h.Text("I look at the green.")).Ok);
        var rope = s.State.Map.Objects.Single(o => o.Id.StartsWith("dm_", StringComparison.Ordinal));
        var far = Enumerable.Range(0, s.State.Map.Width * s.State.Map.Height).Select(i => new Dm.Core.Common.GridPos(i % s.State.Map.Width, i / s.State.Map.Width))
            .Where(s.State.Map.IsWalkable).MaxBy(c => c.DistanceTo(s.State.Leader.Pos));
        rope.Pos = far;
        string prompt = s.PreviewPrompt("Good morning.");
        Assert.Contains(head, prompt);
        Assert.Contains($"{rope.Id} = roped line", prompt);
        Assert.Contains("a spear at each end", prompt);
    }

    [Fact]
    public async Task Who_refused_today_is_remembered_until_tomorrow()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var npc = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && !c.Dead && !s.State.PartyIds.Contains(c.Id));
        const string line = "I'll pay you well for it.", refused = "tried and failed today";
        Assert.DoesNotContain(refused, s.PreviewPrompt(line));
        s.State.Rulings.Add(new RulingRecord { Id = 1, WorldMinutes = s.State.WorldMinutes, ActorId = s.State.PlayerId, Intent = "Ask what the wager was.", Resolution = "check", Skill = "persuasion", Dc = 15, Outcome = "failure", TargetIds = new() { npc.Id } });
        Assert.Contains(refused + ": " + npc.Name + ", by persuasion: Ask what the wager was", s.PreviewPrompt(line));
        // The words were meant for two people and the second is the one who refused: both are named.
        var other = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && !c.Dead && !s.State.PartyIds.Contains(c.Id) && c.Id != npc.Id);
        s.State.Rulings[^1].TargetIds.Add(other.Id);
        Assert.Contains($"{npc.Name} and {other.Name}, by persuasion", s.PreviewPrompt(line));

        var plan = new TurnPlan { Resolution = "none", Speech = { new() { SpeakerId = other.Id, Text = "Fine. It was the miller who moved them." } }, Proposals = { new() { Kind = "reveal_secret", Quote = "It was the miller who moved them.", SecretId = "sec:x" } } };
        Assert.Equal(other.Id, PlanValidator.RefusalUndone(s, plan)?.Id);
        plan.Resolution = "check";
        Assert.Null(PlanValidator.RefusalUndone(s, plan));
        plan.Resolution = "none";
        s.State.WorldMinutes += 24 * 60;
        Assert.Null(PlanValidator.RefusalUndone(s, plan));
        Assert.DoesNotContain(refused, s.PreviewPrompt(line));
    }

    [Theory]
    [InlineData("And this is a peel, turnip, for getting bread out.", "And this is a peel, for getting bread out.")]
    [InlineData("Not into a judge's ear, Dumpling.", "Not into a judge's ear.")]
    [InlineData("¿Tienes hambre, garbancito? Siéntate.", "¿Tienes hambre? Siéntate.")]
    [InlineData("I grow cabbage, pears and leeks.", "I grow cabbage, pears and leeks.")]
    [InlineData("Turnip.", "Turnip.")]
    public void A_pet_name_rests_for_four_lines(string line, string heard)
    {
        Assert.Equal(heard, PetName.Trim(line, new[] { "Eat, my darling.", "It's hot." }));
        Assert.Equal(line, PetName.Trim(line, new[] { "Eat, my darling.", "It's hot.", "Mind the step.", "Shut the door.", "Sit." }));
    }

    [Theory]
    [InlineData("You saved every one, you great turnip. Any that's damp gets spread dry.", "You saved every one. Any that's damp gets spread dry.")]
    [InlineData("I came about the grease on my woodpile, you daft anvil, and now they're putting edges on!", "I came about the grease on my woodpile, and now they're putting edges on!")]
    [InlineData("Five minutes on these pies, you great floury pudding, and nobody invades anybody!", "Five minutes on these pies, and nobody invades anybody!")]
    [InlineData("Yes, it's a runner, Crumpet. I swept the rest.", "Yes, it's a runner. I swept the rest.")]
    [InlineData("If you're wandering the holm, you know where to look.", "If you're wandering the holm, you know where to look.")]
    [InlineData("When it's cold, you old men should sit by the fire.", "When it's cold, you old men should sit by the fire.")]
    [InlineData("There's bread, onion, and a heel of cheese.", "There's bread, onion, and a heel of cheese.")]
    public void A_scolding_nickname_rests_like_any_other(string line, string heard)
        => Assert.Equal(heard, PetName.Trim(line, new[] { "Look, then, you stubborn dumpling.", "It's hot.", "Mind the step." }));

    [Fact]
    public async Task A_portent_told_in_another_language_is_reported_by_its_id()
    {
        using var h = await StartAsync();
        var story = h.Session.State.Story;
        var clock = story.Trackers.Clocks.First(c => c.Portents.Count > 0);
        clock.Filled = Math.Max(clock.Filled, clock.PortentsDelivered + 1);
        int before = clock.PortentsDelivered;
        Assert.NotEmpty(clock.PendingPortents());
        var plan = PlanObject("Tres turberos pagan con monedas nuevas.", "auto_success");
        plan["settled"] = new JsonArray(clock.Id);
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Result(await h.Text("I look at the green.")).Ok);
        Assert.True(clock.PortentsDelivered > before);
    }

    [Theory]
    [InlineData("¿Cobrar, Barta? Ni un cobre, y no paga nadie.", "Ni un cobre, y no paga nadie.")]
    [InlineData("¿De Barta? ¡En esa cama no he metido un pie!", "¡En esa cama no he metido un pie!")]
    [InlineData("¿Hueles eso? Ya estaba encerando el hilo.", "¿Hueles eso? Ya estaba encerando el hilo.")]   // a question of their own
    [InlineData("¿Barta? No.", "¿Barta? No.")]                                                             // too little would be left
    public void A_question_is_not_handed_back_every_time(string line, string heard)
    {
        const string asked = "¿Cuánto cobra Barta por remendar, y de qué color es su cama?";
        Assert.Equal(heard, EchoedQuestion.Trim(line, asked, new[] { "¿Leerlo? Que yo sepa, nadie.", "Sube la rampa." }));
        Assert.Equal(line, EchoedQuestion.Trim(line, asked, new[] { "Sube la rampa.", "Ya voy." }));
    }

    [Theory]
    [InlineData("Una moza de la bodega, arremangada, con cubo.", "la moza de la bodega")]
    [InlineData("A young cutter who reads the news off a slate.", "the young cutter")]
    [InlineData("An old quarry cutter levering a stone back.", "the old quarry cutter")]
    [InlineData("Un crío que reparte forraje.", "el crío")]
    [InlineData("Guardia de los trineos con una bufanda.", null)]
    [InlineData("A man", null)]   // taken
    [InlineData("", null)]
    public void Somebody_unnamed_is_called_what_the_dm_calls_them(string oneLine, string? name) =>
        Assert.Equal(name, Dm.Core.Campaign.PlainNames.FromDescription(oneLine, n => n == "the man"));

    [Theory]
    [InlineData("No lo reconozco. No es el sello del censo.", true)]
    [InlineData("De los que estamos aquí, no me consta nadie.", true)]
    [InlineData("Lo reconozco: es de Fullerworth.", false)]
    public void An_empty_answer_is_known_in_Spanish_too(string line, bool empty) => Assert.Equal(empty, TurnDirector.IsEmptyAnswer(line));

    [Theory]
    [InlineData("Shh. Heavy's no puzzle, with a sledge.", "Heavy's no puzzle, with a sledge.")]
    [InlineData("Shh, that's her own breath.", "That's her own breath.")]
    [InlineData("Shh. Go home.", "Shh. Go home.")]              // too little would be left
    [InlineData("No. I never saw a sledge.", "No. I never saw a sledge.")]   // an answer
    [InlineData("Bram, come over here now.", "Bram, come over here now.")]   // somebody's name
    [InlineData("Quiet! The baby is asleep.", "Quiet! The baby is asleep.")]  // not said lately
    public void A_pet_opening_is_heard_once_in_a_while(string line, string heard)
    {
        var own = new[] { "Quiet! He is asleep.", "Shh. Who doesn't?", "No. Not here.", "Bram, look at that." };
        Assert.Equal(heard, PetOpening.Trim(line, own, new HashSet<string> { "bram", "oster" }));
    }

    [Theory]
    [InlineData("Somebody cut that long ago. Shh. And somebody's just cleaned it out.", "Somebody cut that long ago. And somebody's just cleaned it out.")]
    [InlineData("I'm not walking my daughter to the water. Shh, shh.", "I'm not walking my daughter to the water. Shh, shh.")]
    [InlineData("And the hole gets cleared in front of everybody. Shh.", "And the hole gets cleared in front of everybody.")]
    [InlineData("Three points, sir! One, I was at my scales. Two, my lads are oiling their spears.", "Three points, sir! I was at my scales. My lads are oiling their spears.")]
    [InlineData("One, that is my sergeant and nobody else's.", "That is my sergeant and nobody else's.")]
    [InlineData("One, nobody thanked her. Two, I've had no supper.", "Nobody thanked her. I've had no supper.")]
    public void A_tic_inside_the_line_wears_out_as_fast_as_one_at_its_head(string line, string heard)
        => Assert.Equal(heard, PetOpening.Trim(line, new[] { "Keep it down. Shh. She's asleep.", "One, you drew first. Two, you ran." }, new HashSet<string>()));

    [Fact]
    public async Task Trouble_in_motion_stays_until_its_end_is_told()
    {
        using var h = await StartAsync();
        var s = h.Session;
        const string water = "The sluice gate is jammed and water is climbing the bank toward the tents.", head = "# Under way here";
        async Task Tell(string line, string underWay)
        {
            var plan = PlanObject("You look on.", "auto_success");
            plan["under_way"] = underWay;
            h.Model.Enqueue(plan.ToJsonString());
            Assert.True(Result(await h.Text(line)).Ok);
        }
        await Tell("I look at the sluice.", water);
        Assert.Contains(head, s.PreviewPrompt("What does the heron eat?"));
        Assert.Contains(water, s.PreviewPrompt("What does the heron eat?"));
        var kept = Assert.Single(s.State.Story.Drama.UnderWay).Value;
        await Tell("I look at the heron.", water);
        Assert.Equal(0, kept.Steps);
        await Tell("I look at the heron again.", "The sluice gate is still jammed and the water is among the tents.");
        Assert.Equal(1, kept.Steps);
        // Left alone, it is the next thing that happens, instead of something new.
        kept.MovedTurn = s.State.Story.Drama.Turn - TurnDirector.UnderWayRests;
        kept.Steps = TurnDirector.UnderWaySteps;
        Assert.Contains("this answer shows how it ends", s.PreviewPrompt("What does the heron eat?"));
        await Tell("I count the feathers.", kept.Text);
        Assert.Equal("under_way", Assert.Single(s.State.PendingBeats, b => b.Kind == "stir").Detail);
        await Tell("I free the gate with a crowbar.", "");
        Assert.Empty(s.State.Story.Drama.UnderWay);
        // Over, not undone.
        string after = s.PreviewPrompt("What does the heron eat?");
        Assert.Contains("# What trouble has done here", after);
        Assert.Contains(water, after);
        Assert.DoesNotContain(head, s.PreviewPrompt("What does the heron eat?"));
    }

    [Fact]
    public async Task The_same_thing_is_not_rolled_for_a_third_time()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var npc = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && !c.Dead && !s.State.PartyIds.Contains(c.Id));
        void Refuse(string intent) => s.State.Rulings.Add(new RulingRecord { Id = s.State.Rulings.Count + 1, WorldMinutes = s.State.WorldMinutes, ActorId = s.State.PlayerId, Intent = intent, Resolution = "check", Skill = "persuasion", Dc = 15, Outcome = "failure", TargetIds = { npc.Id } });
        TurnPlan Ask(string summary) => new() { Resolution = "check", Check = new() { Skill = "persuasion" }, Interpretation = new() { Summary = summary, Acts = { new() { Kind = "ask_npc", TargetIds = { npc.Id } } } } };
        const string again = "Mara offers a copy of the drawing for the hour the night crews were rung off.";
        Refuse($"Mara asks {npc.Name} for the hour the night crews were rung off.");
        Assert.Null(PlanValidator.ThirdAsking(s, Ask(again)));
        var easier = Ask(again);
        easier.Check!.Dc = 10;
        PlanValidator.HoldTheDifficulty(s, easier);
        Assert.Equal(15, easier.Check.Dc);
        var other = Ask("Mara asks for a boat across the lake.");
        other.Check!.Dc = 10;
        PlanValidator.HoldTheDifficulty(s, other);
        Assert.Equal(10, other.Check.Dc);
        Refuse($"Mara asks {npc.Name} whether the night crews come off at a set hour.");
        Assert.Equal(npc.Id, PlanValidator.ThirdAsking(s, Ask(again))?.Id);
        Assert.Null(PlanValidator.ThirdAsking(s, Ask("Mara asks for a boat across the lake.")));
        s.State.WorldMinutes += 24 * 60;
        Assert.Null(PlanValidator.ThirdAsking(s, Ask(again)));
    }

    [Fact]
    public async Task A_pet_name_on_every_line_is_named_as_worn_and_no_longer_shown()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        var npc = story.Register.OfKind(EntityKinds.Npc).First(e => story.Scene.Present.Contains(e.Id) && e.Sheet is not null);
        void Says(string line) => story.Transcript.Add("npc", npc.Id, npc.Name, line, 1, story.Scene.SceneId, 0);
        Says("Marks, noodle, not stones.");
        Says("Oiled. (Shh, lamb.) I gave no order for it, noodle.");
        Assert.Empty(story.Transcript.WornTags(npc.Id));
        Says("Not my order. (Shh, lamb.) Ask the baker, noodle, and bring bread, salt and flour.");
        Says("Wait there. (Shh, lamb.) He sleeps.");
        Assert.Equal(new[] { "(Shh, lamb.)", "noodle" }, story.Transcript.WornTags(npc.Id).Order(StringComparer.Ordinal));
        string prompt = s.PreviewPrompt("I wait.");
        Assert.Contains("say none of it for now", prompt);
        Assert.Contains(npc.Name + ": Marks, not stones.", prompt);
        Assert.Contains(npc.Name + ": Oiled. I gave no order for it.", prompt);
        Assert.Contains("(Shh, lamb.)", story.Transcript.Items[^1].Text);   // the record keeps every word
        Assert.False(story.Transcript.CountsOff(npc.Id));
        foreach (var l in new[] { "One, the line is sacred. Two, have a bun.", "One: flour. Two: salt.", "Veswick. One, the mill. Two, a winch." }) Says(l);
        Assert.True(story.Transcript.CountsOff(npc.Id));
    }

    [Fact]
    public async Task What_everybody_keeps_reminding_the_player_of_is_left_alone_until_asked()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        const string head = "=== THEY HAVE HEARD IT ===";
        void Turn(string said, string answer)
        {
            story.Transcript.Add("player", s.State.PlayerId, "Mara", said, 1, story.Scene.SceneId, 0);
            story.Transcript.Add("npc", "npc:x", "Barta", answer, 1, story.Scene.SceneId, 0);
        }
        Turn("Do gulls land here?", "Seldom. Ask the surveyor about your stones.");
        Turn("And the wren?", "She nests by the well. The surveyor would know more.");
        Turn("What is this chip?", "Old shell. The surveyor draws them, the surveyor and nobody else.");
        Assert.DoesNotContain(head, s.PreviewPrompt("Is that a spider?"));
        Turn("Is that a spider?", "It is. You should go and see the surveyor.");
        Assert.Contains(head + "\nIn answer after answer people here have come back to: surveyor.", s.PreviewPrompt("Does she sing?"));
        Assert.DoesNotContain(head, s.PreviewPrompt("Where does the surveyor live?"));
    }

    static string Part(string wants, string holds = "She saw the lamp go out.") => "{\"doing\":\"mending a net\",\"wants\":\"" + wants + "\",\"tells\":[\"The boats are late.\"],\"holds_back\":[\"" + holds + "\"],\"opens\":\"a kind word\",\"manner\":\"wary, a little amused\"}";

    [Fact]
    public async Task Somebody_the_DM_has_given_a_part_answers_plain_talk_alone_and_knows_only_their_own()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        s.Options.Cast = true;
        var story = s.State.Story;
        var npc = story.Register.OfKind(EntityKinds.Npc).First(e => story.Scene.Present.Contains(e.Id) && e.Sheet is not null && s.State.Creatures[e.Id].Attitude != Dm.Core.Rules.Attitude.Hostile);
        story.Drama.LastRollTurn = story.Drama.Turn;
        var secret = story.Trackers.Secrets.First(x => !x.Revealed && !(story.Facts.Get(x.TruthFactId ?? x.Id)?.KnownTo(npc.Id) ?? false));
        Assert.True(TurnDirector.TellsTooMuch(story, npc.Id, "She fears that " + secret.Text));
        Assert.False(TurnDirector.TellsTooMuch(story, npc.Id, "She wants to be home before the rain."));

        h.Model.Handler = r => new Dm.Core.Llm.ModelResponse
        {
            Text = r.Role switch
            {
                "npc_brief" => Part("to be left to her work", secret.Text),
                "npc_voice" => "{\"needs_dm\":false,\"narration\":\"\",\"speech\":[\"Late, all of them. It is the wind.\"],\"aside\":\"She has begun to like this one.\"}",
                _ => "{\"route\":\"talk\",\"narration\":\"\",\"speech\":[{\"speaker_id\":\"" + npc.Id + "\",\"text\":\"Morning to you.\"}],\"dm_notes\":\"\",\"loose_end\":\"\",\"settled\":[]}",
            },
        };
        Assert.True(Result(await h.Text("Good morning, how are you?", npc.Id)).Ok);
        await s.FlushBackgroundAsync();
        Assert.Contains(npc.Id, story.Briefs.Keys);
        Assert.Empty(story.Briefs[npc.Id].HoldsBack);                       // the DM let slip what this person does not know: struck out

        var told = Result(await h.Text("Are the boats late?", npc.Id));
        Assert.Equal("npc_voice", told.Path);
        Assert.Equal("Late, all of them. It is the wind.", Assert.Single(told.Speech).Text);
        var asked = h.Model.Requests.Last(r => r.Role == "npc_voice");
        Assert.Contains("to be left to her work", asked.User);
        Assert.Contains("Good morning, how are you?", asked.User);
        foreach (var x in story.Trackers.Secrets.Where(x => !x.Revealed && !(story.Facts.Get(x.TruthFactId ?? x.Id)?.KnownTo(npc.Id) ?? false))) Assert.DoesNotContain(x.Text, asked.User);
        Assert.DoesNotContain("DM only", asked.User);
        for (int i = 0; i < 4; i++) { story.Transcript.Add("player", s.State.PlayerId, "Mara", "And?", 1, story.Scene.SceneId, 0); story.Transcript.Add("npc", npc.Id, npc.Name, "Eat, you noisy turnip.", 1, story.Scene.SceneId, 0); }
        await h.Text("Are the boats late?", npc.Id);
        Assert.Contains("rounds. Nobody goes round for ever", h.Model.Requests.Last(r => r.Role == "npc_voice").User);
        Assert.DoesNotContain("Nobody goes round for ever", asked.User);
        Assert.DoesNotContain("has contents", asked.User);
        Assert.Contains("She has begun to like this one.", s.PreviewPrompt("And you?"));

        // A name nobody has said here is not known; once said, it stays known.
        story.KnowTheName.Clear();
        story.Transcript.Items.Clear();
        const string Unknown = "Nobody has said their name in your hearing";
        await h.Text("Are the boats late?", npc.Id);
        Assert.Contains(Unknown, h.Model.Requests.Last(r => r.Role == "npc_voice").User);
        await h.Text($"I am {s.State.Player.Name}, by the way. Are the boats late?", npc.Id);
        Assert.DoesNotContain(Unknown, h.Model.Requests.Last(r => r.Role == "npc_voice").User);
        story.Transcript.Items.Clear();
        await h.Text("Are the boats late?", npc.Id);
        Assert.DoesNotContain(Unknown, h.Model.Requests.Last(r => r.Role == "npc_voice").User);

        // Somebody who is elsewhere is called: nobody here answers for them, and the DM knows where they are.
        var absent = story.Bible.Npcs.FirstOrDefault(n => n.Status == "alive" && !story.Scene.Present.Contains(n.Id) && s.State.Creatures.TryGetValue(n.Id, out var c) && !c.Dead && c.LocationId != s.State.CurrentLocationId);
        Assert.NotNull(absent);
        string call = $"{npc.Name} here is kind. {absent!.Name}, are the boats late?";
        Assert.Contains($"{absent.Name} is not here but at ", s.PreviewPrompt(call));
        Assert.DoesNotContain("CALLED, BUT NOT HERE", s.PreviewPrompt("Are the boats late?"));
        Assert.NotEqual("npc_voice", Result(await h.Text(call)).Path);
        if (story.Drama.SaidToBeAway.ContainsKey(absent.Id))
        {
            Assert.DoesNotContain($"{absent.Name} is not here but at ", s.PreviewPrompt(call));      // once is enough
            Assert.Contains("already been told that " + absent.Name, s.PreviewPrompt(call));
        }
        else Assert.Fail("the absence should be remembered as told");

        // An actor cannot walk out of the scene by saying so: only the DM moves people.
        Assert.True(TurnDirector.TakesLeave("", new[] { "Off you go, then, and I'm back to my half-door!" }));
        Assert.True(TurnDirector.TakesLeave("", new[] { "Well, I'm off." }));
        Assert.True(TurnDirector.TakesLeave("Barta walks off towards the well.", new[] { "Good day." }));
        Assert.False(TurnDirector.TakesLeave("Barta folds the cloth.", new[] { "I'm off the boats these ten years.", "Off you go, then. I'm going nowhere." }));

        Assert.Equal("Loreva watches you over the bowl of it.", TurnDirector.ToThePlayer("Loreva watches Edda over the bowl of it.", "Edda Marsh"));
        Assert.Equal("Dradra grins at you and takes your sleeve.", TurnDirector.ToThePlayer("Dradra grins at Edda Marsh and takes Edda's sleeve.", "Edda Marsh"));
        Assert.Equal("Barta folds the cloth.", TurnDirector.ToThePlayer("Barta folds the cloth.", "Edda Marsh"));

        // Setting off is the DM's to carry out, even when a question follows; and the DM is told where they were going.
        Assert.True(TurnDirector.GetsGoing("Jossa, lead the way to the grave plot, and remind me, who was he?"));
        Assert.False(TurnDirector.GetsGoing("Who leads the masons here?"));
        var spot = s.State.Map.Zones.Where((z, i) => i != s.State.Map.TileOrVoid(s.State.Leader.Pos).Zone).FirstOrDefault(z => z.Name.StartsWith("the ", StringComparison.Ordinal));
        if (spot is not null)
        {
            Assert.Contains($"[zone:{spot.Id}]", s.PreviewPrompt($"Lead the way to {spot.Name}."));
            Assert.DoesNotContain("=== SETTING OFF", s.PreviewPrompt("Are the boats late?"));
        }

        // Nobody harps on one thing for ever.
        for (int i = 0; i < 3; i++)
        {
            story.Transcript.Add("player", s.State.PlayerId, s.State.Player.Name, "And the weather?", 1, story.Scene.SceneId, 0);
            story.Transcript.Add("npc", npc.Id, npc.Name, $"Grey. {new[] { "Who", "Where", "How" }[i]} is your grandmother?", 1, story.Scene.SceneId, 0);
        }
        Assert.Contains("keeps coming back to: ", s.PreviewPrompt("Are the boats late?"));
        Assert.Contains("grandmother", story.Transcript.WornBy(npc.Id, new HashSet<string>()));

        // One loud cover-up is enough.
        Assert.DoesNotContain("IF SOMEBODY HAS SOMETHING TO HIDE", s.PreviewPrompt("Are the boats late?"));
        story.Transcript.Add("dm", null, "DM", "The miller hurries up and talks much too loudly about pie crusts.", 1, story.Scene.SceneId, 0);
        Assert.Contains("IF SOMEBODY HAS SOMETHING TO HIDE", s.PreviewPrompt("Are the boats late?"));

        // Whoever was not there does not know what happened there.
        var missed = story.Transcript.Add("dm", null, "DM", "A winch lies in the brambles.", 1, "scn:other", 0);
        (missed.LocationId, missed.Heard) = (story.Bible.Locations.First(l => l.Id != s.State.CurrentLocationId).Id, new());
        Assert.Contains("# Not with the protagonist there", s.PreviewPrompt("Are the boats late?"));

        // After a few rounds in which only the characters spoke, the DM is asked to make something happen.
        story.Briefs[npc.Id] = new Dm.Core.Story.NpcBrief { Wants = "to be left to her work", SceneId = story.Scene.SceneId, Turn = story.Drama.Turn, Rulings = 999 };
        s.State.PendingBeats.Clear();
        story.Drama.VoicedInRow = TurnDirector.StirAfter - 1;
        Assert.Equal("npc_voice", Result(await h.Text("Are the boats late?", npc.Id)).Path);
        Assert.Equal("stir", Assert.Single(s.State.PendingBeats).Kind);
        Assert.Equal(0, story.Drama.VoicedInRow);
        // What happens then is the DM's to carry on: the characters do not chat over it.
        var clue = story.Bible.Clues.First(c => !(story.Trackers.Secret(c.Reveals)?.Revealed ?? false));
        story.CluesUsed.Add(clue.Id);
        h.Model.Enqueue(Plan("The rope on the third barge parts with a crack."));
        await h.Beats();
        Assert.Contains("rounds and nothing has changed", h.Model.Requests[^1].User);
        Assert.Contains("nobody has taken them up: ", h.Model.Requests[^1].User);
        Assert.True(story.Drama.StirFresh);
        Assert.Contains("third barge", story.Drama.LastStir);
        Assert.NotEqual("npc_voice", Result(await h.Text("Are the boats late?", npc.Id)).Path);
        Assert.False(story.Drama.StirFresh);
        s.State.PendingBeats.Clear();

        // Two people spoken to in one breath each answer for themselves; whoever has nothing to say to it keeps quiet.
        var other = story.Register.OfKind(EntityKinds.Npc).FirstOrDefault(e => e.Id != npc.Id && story.Scene.Present.Contains(e.Id) && e.Sheet is not null && s.State.Creatures[e.Id].Attitude != Dm.Core.Rules.Attitude.Hostile);
        if (other is not null)
        {
            story.Briefs[other.Id] = new Dm.Core.Story.NpcBrief { Wants = "to sell the last loaf", SceneId = story.Scene.SceneId, Turn = story.Drama.Turn, Rulings = 999 };
            var both = Result(await h.Text($"{npc.Name}, are you well? And {other.Name}, are you?"));
            Assert.Equal("npc_voice", both.Path);
            Assert.Equal(new[] { npc.Id, other.Id }, both.Speech.Select(x => x.SpeakerId));
            Assert.DoesNotContain("to sell the last loaf", h.Model.Requests.Last(r => r.Role == "npc_voice" && r.User.Contains("to be left to her work")).User);
        }

        // A companion plays their own part too, with what they stand for and their own version of what was done.
        var mate = story.Relationships.Companions.FirstOrDefault(c => s.State.Creatures.TryGetValue(c.NpcId, out var body) && !body.Dead && story.Register.Get(c.NpcId)?.Sheet is not null);
        if (mate is not null)
        {
            var body = s.State.Creatures[mate.NpcId];
            (body.LocationId, body.Pos) = (s.State.CurrentLocationId, s.State.Leader.Pos);
            body.Kind = Dm.Core.Rules.CreatureKind.Companion; body.Attitude = Dm.Core.Rules.Attitude.Friendly;
            s.State.PartyIds.Add(mate.NpcId); mate.InParty = true;
            if (!story.Scene.Present.Contains(mate.NpcId)) story.Scene.Present.Add(mate.NpcId);
            mate.Memories.Add(new WitnessMemory { EventId = "ev:x", Believed = "The wagon was empty.", Actual = "The wagon was full of grain." });
            // A part written in an earlier scene still holds: they came along.
            story.Briefs[mate.NpcId] = new Dm.Core.Story.NpcBrief { Wants = "to sleep in a bed for once", SceneId = "scn:earlier", Turn = story.Drama.Turn, Rulings = 999 };
            var walking = Result(await h.Text($"{body.Name}, how are your feet?"));
            Assert.Equal("npc_voice", walking.Path);
            Assert.Equal(mate.NpcId, Assert.Single(walking.Speech).SpeakerId);
            string part = h.Model.Requests.Last(r => r.Role == "npc_voice").User;
            Assert.Contains("YOU TRAVEL WITH THE PROTAGONIST", part);
            Assert.Contains("you were told: The wagon was empty.", part);
            Assert.DoesNotContain("full of grain", part);
        }
        else Assert.Fail("the test adventure should have somebody who can travel along");

        // What has to be decided is the DM's.
        int voiced = h.Model.Requests.Count(r => r.Role == "npc_voice");
        await h.Text("Give me your boat or I will burn it.", npc.Id);
        Assert.Equal(voiced, h.Model.Requests.Count(r => r.Role == "npc_voice"));
    }

    [Theory]
    [InlineData("Jossard, before you find your page, could you tell me what the far road looks like from the green?", true)]
    [InlineData("Sorry, Jossard, never mind the road. What's that wooden pole leaning by the well?", true)]
    [InlineData("Ow, my back! Is that one of the stones you were shifting?", true)]
    [InlineData("¿Hace mucho que vives aquí?", true)]
    [InlineData("Fair enough. I'll go to the hut then, but first, Jossard, who keeps the survey stakes?", true)]
    [InlineData("Thanks, Jossard. I'll head up the stair now, so I'll be back for bread time.", false)]
    [InlineData("Forget the pole, Jossard. I'm off to see what's down the stair.", false)]
    [InlineData("Is that a little bell tied to the roof, or just a bit of tin?", false)]
    [InlineData("I'll pocket it for later and look at those timber braces overhead.", false)]
    [InlineData("Give me the book, Jossard, or else.", false)]
    [InlineData("Jossard, I steal a glance at your book and grab it.", false)]
    [InlineData("Jossard, all right, I'll keep my knees to the stove and wait for Loreva. Is there anything I should bring her?", false)]
    public void Plain_talk_goes_to_whoever_it_is_said_to(string text, bool plain) => Assert.Equal(plain, TurnDirector.IsPlainTalk(text, "Jossard Pennyby"));

    [Theory]
    [InlineData("I'll sit by your stove and wait.", true)]
    [InlineData("Barta, I'll wait for Loreva at your table tonight, then. Does she usually come late?", true)]
    [InlineData("Espero a que llegue la barquera.", true)]
    [InlineData("Espero que estés bien.", false)]
    [InlineData("I can't wait to see it.", false)]
    [InlineData("I won't wait for the tar.", false)]
    [InlineData("I'm not standing about waiting for it.", false)]
    [InlineData("Who was waiting for you that night?", false)]
    public void Letting_time_go_by_is_told_from_talking_about_it(string text, bool waits) => Assert.Equal(waits, TurnDirector.Waits(text));

    [Fact]
    public async Task Somebody_met_before_remembers_how_it_was_left()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        var npc = story.Register.OfKind(EntityKinds.Npc).First(e => story.Scene.Present.Contains(e.Id));
        story.Transcript.Items.Clear();
        const string head = "# Met before";
        Assert.DoesNotContain(head, s.PreviewPrompt("Hello again."));
        story.Transcript.Add("player", s.State.PlayerId, "Mara", "Your uncle did not slip.", 1, "scn:old", 0);
        story.Transcript.Add("npc", npc.Id, npc.Name, "I am going to ask the woman who draws ledges.", 1, "scn:old", 0);
        string again = s.PreviewPrompt("Hello again.");
        Assert.Contains(head, again);
        Assert.Contains("the woman who draws ledges", again.Split(head)[1].Split("\n# ")[0]);
        Assert.Contains("Your uncle did not slip.", again.Split(head)[1].Split("\n# ")[0]);
        story.Transcript.Add("npc", npc.Id, npc.Name, "You again.", 1, story.Scene.SceneId, 0);
        Assert.DoesNotContain(head, s.PreviewPrompt("Hello again."));
    }

    [Fact]
    public async Task The_notebook_keeps_what_was_really_told_and_brings_it_back_when_it_matters()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        story.Transcript.Add("npc", "npc:x", "Jossard", "I'm only seven weeks at this, sir.", 1, story.Scene.SceneId, 0);
        var away = story.Register.OfKind(EntityKinds.Npc).First(e => !story.Scene.Present.Contains(e.Id) && story.IsAlive(e.Id));
        string here = story.Scene.Present.First(id => id.StartsWith("npc:"));
        TurnDirector.Note(story, "{\"told\":[" +
            "{\"fact\":\"The reeve has been in his post seven weeks.\",\"quote\":\"I'm only seven weeks at this\",\"about\":[\"npc:nobody\"]}," +
            "{\"fact\":\"The reeve is the king's brother.\",\"quote\":\"my brother the king sent me here\",\"about\":[]}]," +
            "\"meanwhile\":[{\"npc_id\":\"" + away.Id + "\",\"did\":\"Went to ask at the hut and found it shut.\",\"trace\":\"fresh mud on the step\"}," +
            "{\"npc_id\":\"" + here + "\",\"did\":\"Left.\",\"trace\":\"\"},{\"npc_id\":\"npc:nobody\",\"did\":\"Came.\",\"trace\":\"\"}]}", 3);
        var fact = Assert.Single(story.Told);                 // the second quotes words nobody said
        Assert.Empty(fact.About);
        Assert.Equal(away.Id, Assert.Single(story.Offstage).NpcId);
        string prompt = s.PreviewPrompt("How long have you been the reeve?");
        Assert.Contains("The reeve has been in his post seven weeks.", prompt);
        Assert.Contains("found it shut", prompt);
        Assert.Single(Dm.Core.Story.StoryState.Deserialize(story.Serialize()).Told);
        // Met again and talking: the note has done its work.
        story.Transcript.Add("npc", away.Id, away.Name, "Shut, it was.", 999, story.Scene.SceneId, 0);
        Assert.DoesNotContain("found it shut", s.PreviewPrompt("And then?"));
    }

    [Fact]
    public void What_the_lead_in_told_is_not_told_again()
    {
        const string lead = "Down the open hatch the stove's iron door sits in a squat surround of narrow, weathered red bricks, one of them bearing half a carved angel's wing under a crust of old soup.";
        var names = new HashSet<string> { "grag", "vorkad" };
        Assert.Equal("Grag Vorkad turns his back on the gulls with dignity.",
            ToldTwice.Strip("Down the hatch ladder, the stove squats on a bed of old dressed stones, yellowish, one still carrying half a carved angel's wing. Grag Vorkad turns his back on the gulls with dignity.", lead, names));
        const string next = "The stove is hot to the hand. Something behind the bricks shifts and settles.";
        Assert.Equal(next, ToldTwice.Strip(next, lead, names));
        Assert.Equal("One is done.", ToldTwice.Finished("One is done. Two is not yet"));
    }

    [Fact]
    public async Task What_was_read_stays_read_and_whoever_asked_is_not_forgotten()
    {
        var none = new HashSet<int>();
        Assert.Null(Figures.FirstOffRecord("Grag reads the stamped number aloud: thirty-seven.", none));
        Assert.Null(Figures.FirstOffRecord("The tag says 137, clear as day.", none));
        Assert.NotNull(Figures.FirstOffRecord("The tag man counted thirty-seven heads.", none));
        Assert.NotNull(Figures.FirstOffRecord("The number of oxen is 37.", none));

        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        var npc = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && !c.Dead && story.Scene.Present.Contains(c.Id) && c.Id != s.State.PlayerId);
        void Say(string kind, string? id, string who, string text) => story.Transcript.Add(kind, id, who, text, 1, story.Scene.SceneId, 0).LocationId = s.State.CurrentLocationId;
        Say("dm", null, "DM", "The census-taker turns the book round: your name, then \"bunk barges, slept\", then an empty space.");
        Assert.Contains("your name, then", s.PreviewPrompt("Show me the page with my name on it."));
        Assert.DoesNotContain("ALREADY READ OR WRITTEN", s.PreviewPrompt("Is the ox all right?"));

        Say("npc", npc.Id, npc.Name, "Cook's asking, will you be wanting his share of the well?");
        Assert.DoesNotContain("LEFT STANDING", s.PreviewPrompt("Is the ox all right?"));
        Say("player", s.State.PlayerId, "Hero", "Is the ox all right?");
        Say("dm", null, "DM", "The ox shivers.");
        Say("player", s.State.PlayerId, "Hero", "And the rope?");
        Say("dm", null, "DM", "The rope is wet.");
        Assert.Contains("LEFT STANDING", s.PreviewPrompt("I coil the rope."));
        Assert.DoesNotContain("LEFT STANDING", s.PreviewPrompt(npc.Name + ", sorry, what was that?"));
    }

    [Fact]
    public void The_pit_is_below_from_both_ends_and_an_eyebrow_wears_out()
    {
        var bible = new Dm.Core.Story.Bible.AdventureBible();
        bible.Locations.Add(new() { Id = "loc:hamlet", Entrances = { new() { From = "loc:quarry", Kind = "the cutters' stair up from the pit" } } });
        bible.Locations.Add(new() { Id = "loc:quarry", Entrances = { new() { From = "loc:hamlet", Kind = "the cutters' stair and the pit gate, open by day" }, new() { From = "loc:road", Kind = "the sled ramp" } } });
        bible.Locations.Add(new() { Id = "loc:road" });
        bible.Locations.Add(new() { Id = "loc:tombs", Entrances = { new() { From = "loc:quarry", Kind = "a ladder; it can be drawn up from above" } } });
        Assert.Equal(-1, TurnDirector.Lies(bible, "loc:quarry", "loc:tombs"));
        // A way that is told as going down to somewhere else says nothing.
        bible.Locations.Add(new() { Id = "loc:hold", Entrances = { new() { From = "loc:pump_house", Kind = "ice ladder at the stern, down to the old lock cut" }, new() { From = "loc:shrine", Kind = "a scaffold down the quarry wall" } } });
        Assert.Equal(0, TurnDirector.Lies(bible, "loc:pump_house", "loc:hold"));
        Assert.Equal(-1, TurnDirector.Lies(bible, "loc:shrine", "loc:hold"));
        Assert.Equal(1, TurnDirector.Lies(bible, "loc:quarry", "loc:hamlet"));
        Assert.Equal(-1, TurnDirector.Lies(bible, "loc:hamlet", "loc:quarry"));
        Assert.Equal(0, TurnDirector.Lies(bible, "loc:road", "loc:quarry"));

        var told = new[]
        {
            "Jossa's raised eyebrow climbs a little higher, and she stays at your elbow.", "Jossa stays planted where she is and raises her eyebrow a notch higher.",
            "Nannard rubs his inky thumb.", "Jossa holds the cup out to you, floury fingers round it and one eyebrow well up.",
        };
        Assert.Equal("eyebrow", Assert.Single(TurnDirector.WornLook(told, new[] { "Jossa Needlefold", "Jossa" })));
        Assert.Empty(TurnDirector.WornLook(told, new[] { "Nannard" }));
    }

    [Fact]
    public async Task When_nothing_changes_the_world_takes_its_turn()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        var npc = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && !c.Dead && story.Scene.Present.Contains(c.Id) && c.Id != s.State.PlayerId);
        s.State.PendingBeats.Clear();
        story.Drama.StillTurns = TurnDirector.StillAfter - 2;
        h.Model.Enqueue(Plan("The rope lies as it lay."));
        await h.Text("I look at the rope.");
        Assert.Empty(s.State.PendingBeats);
        h.Model.Enqueue(Plan("It is still a rope."));
        await h.Text("I look at the rope again.");
        Assert.Equal("stir", Assert.Single(s.State.PendingBeats).Kind);
        Assert.Equal(0, story.Drama.StillTurns);

        // Two people who saw nothing are enough.
        Assert.DoesNotContain("AN ANSWER WORTH THE ASKING", s.PreviewPrompt("Who was at the stone?"));
        foreach (var line in new[] { "Couldn\u2019t tell you. My nights go on dough.", "I saw nobody go up to it." })
            story.Transcript.Add("npc", npc.Id, npc.Name, line, 1, story.Scene.SceneId, 0);
        Assert.Contains("AN ANSWER WORTH THE ASKING", s.PreviewPrompt("Who was at the stone?"));
        Assert.False(TurnDirector.IsEmptyAnswer("I saw the reeve there, and he saw me."));
    }

    [Fact]
    public async Task Dice_over_trifles_do_not_keep_the_world_quiet_for_ever()
    {
        using var h = await StartAsync();
        var drama = h.Session.State.Story.Drama;
        h.Session.State.PendingBeats.Clear();
        drama.StillTurns = 0;
        drama.LastEventTurn = drama.Turn - TurnDirector.QuietAfter + 2;
        h.Model.Enqueue(Plan("The rope lies as it lay."));
        await h.Text("I look at the rope.");
        Assert.Empty(h.Session.State.PendingBeats);
        h.Model.Enqueue(Plan("It is still a rope."));
        await h.Text("I look at the rope again.");
        var beat = Assert.Single(h.Session.State.PendingBeats);
        Assert.Equal(("stir", "quiet"), (beat.Kind, beat.Detail));
        Assert.Equal(drama.Turn, drama.LastEventTurn);
    }

    [Fact]
    public async Task Somebody_who_travels_along_is_not_forgotten()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        var mate = story.Relationships.Companions.First(c => s.State.Creatures.TryGetValue(c.NpcId, out var b) && !b.Dead);
        var body = s.State.Creatures[mate.NpcId];
        (body.LocationId, body.Pos) = (s.State.CurrentLocationId, s.State.Leader.Pos);
        s.State.PartyIds.Add(mate.NpcId);
        story.Transcript.Add("npc", mate.NpcId, body.Name, "Drag me out if she starts on me.", 1, story.Scene.SceneId, 0);
        for (int i = 1; i < TurnDirector.CompanionQuietAfter; i++) story.Transcript.Add("player", s.State.PlayerId, "Mara", "And then?", 1, story.Scene.SceneId, 0);
        Assert.DoesNotContain("AT THE PROTAGONIST'S SIDE", s.PreviewPrompt("I look at the rope."));
        story.Transcript.Add("player", s.State.PlayerId, "Mara", "And then?", 1, story.Scene.SceneId, 0);
        Assert.Contains($"AT THE PROTAGONIST'S SIDE ===\n{body.Name}", s.PreviewPrompt("I look at the rope."));
        story.Transcript.Add("dm", null, "DM", $"{body.Name.Split(' ')[0]} kicks the stove door shut.", 1, story.Scene.SceneId, 0);
        Assert.DoesNotContain("AT THE PROTAGONIST'S SIDE", s.PreviewPrompt("I look at the rope."));
    }

    [Fact]
    public async Task A_walk_that_has_been_told_is_not_cut_short_by_somebody_with_something_to_say()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var from = s.State.Leader.Pos;
        var goal = Enumerable.Range(0, s.State.Map.Width).SelectMany(x => Enumerable.Range(0, s.State.Map.Height).Select(y => new Dm.Core.Common.GridPos(x, y)))
            .Where(p => p.DistanceFeet(from) is >= 30 and <= 60 && Dm.Core.World.Spatial.Pathfinder.FindPath(s.State.Map, from, p).Found).OrderBy(p => p.DistanceFeet(from)).First();
        s.State.MetThisScene.Clear();
        s.WalkWithin(goal);
        Assert.True(s.State.Leader.Pos.DistanceFeet(goal) <= 5, $"{from} to {goal}, stopped at {s.State.Leader.Pos}");
        Assert.DoesNotContain(s.State.PendingBeats, b => b.Kind == "npc_goal");
    }

    [Theory]
    [InlineData("Then nobody rang it true, and I'm fetching the bell-keeper to say so over your book!", true)]
    [InlineData("Going. Straight to Judge Yaduma, and I'll be back with the watch.", true)]
    [InlineData("Voy a buscar al alguacil.", true)]
    [InlineData("I fetched it yesterday, and you'll get nothing more.", false)]
    [InlineData("Tell me when you're back.", false)]
    public void Going_off_to_fetch_somebody_is_heard(string line, bool errand) => Assert.Equal(errand, TurnDirector.GoesToFetch(line));

    [Fact]
    public async Task Whoever_goes_to_fetch_somebody_comes_back()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var drama = s.State.Story.Drama;
        const string Barge = "npc:barge_mother";
        JsonObject Says(string line)
        {
            var plan = PlanObject("The lamps hiss.");
            ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = Barge, ["text"] = line });
            return plan;
        }
        h.Model.Enqueue(Says("I'm fetching the bell-keeper to say so over your book!").ToJsonString());
        Assert.True(Result(await h.Text("I look at the ledger.")).Ok);
        Assert.Equal(Barge, Assert.Single(drama.Errands).NpcId);

        // Due after a few turns, and the next thing that happens is about it, once.
        s.State.PendingBeats.Clear();
        drama.Turn += 4;
        s.State.PendingBeats.Add(new BeatTrigger { Kind = "stir", Detail = "quiet", EntityIds = { Barge }, Revision = s.State.Revision });
        h.Model.Enqueue(Plan("She is back up the gangway, out of breath and alone: the bell-keeper will not come."));
        await h.Beats();
        Assert.Contains("I'm fetching the bell-keeper", h.Model.Requests[^1].User);
        Assert.Contains("has not been heard of since", h.Model.Requests[^1].User);
        Assert.Empty(drama.Errands);

        // Somebody heard again meanwhile never was away, or is back already.
        h.Model.Enqueue(Says("I'll fetch my mother to you.").ToJsonString());
        Assert.True(Result(await h.Text("I look at the ledger again.")).Ok);
        Assert.Single(drama.Errands);
        h.Model.Enqueue(Says("Mind the plank.").ToJsonString());
        Assert.True(Result(await h.Text("I step aside.")).Ok);
        Assert.Empty(drama.Errands);
    }

    [Fact]
    public async Task A_secret_that_came_out_before_others_is_not_passed_over()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string secret = s.State.Story.Bible.Secrets[0].Id;
        for (int i = 0; i < 2; i++) s.State.Story.Trackers.Secret(secret)!.CluesPlanted.Add(new Dm.Core.Story.Memory.PlantedClue());   // earned: two clues point to it
        var plan = PlanObject("She says it straight out: it was her hand.", "auto_success", actor: Hero);
        ((JsonArray)plan["proposals"]!).Add(new JsonObject { ["kind"] = "reveal_secret", ["secret_id"] = secret, ["quote"] = "it was her hand" });
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I hold up the glove."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        string next = s.PreviewPrompt("What now?");
        Assert.Contains("# Just come out, in the hearing of", next);
        Assert.Contains("\"it was her hand\"", next);
        s.State.Story.Drama.Turn += 4;
        Assert.DoesNotContain("# Just come out", s.PreviewPrompt("What now?"));
    }

    [Fact]
    public async Task A_miss_does_not_hand_over_what_the_roll_was_for()
    {
        using var h = await StartAsync();
        string secret = h.Session.State.Story.Bible.Secrets[0].Id;
        JsonObject Plan(bool missTells)
        {
            var hit = Branch("She says it straight out: it was her hand."); var miss = Branch("She takes the long way round, and says at last that it was her hand.");
            ((JsonArray)hit["proposals"]!).Add(new JsonObject { ["kind"] = "reveal_secret", ["secret_id"] = secret, ["quote"] = "it was her hand" });
            if (missTells) ((JsonArray)miss["proposals"]!).Add(new JsonObject { ["kind"] = "reveal_secret", ["secret_id"] = secret, ["quote"] = "it was her hand" });
            else miss["narration"] = "She says nothing and leaves the bench.";
            var plan = PlanObject("She looks at her glove.", "check", actor: Hero);
            plan["check"] = Check(Hero, "cha", "persuasion", 15, "low", hit, miss);
            return plan;
        }
        h.Model.Enqueue(Plan(true).ToJsonString());
        h.Model.Enqueue(Plan(false).ToJsonString());
        var r = Result(await h.Text("I ask her plainly whose hand it was."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains("MISS_GIVES_IT_AWAY", r.Rejections);
    }

    [Fact]
    public void A_raised_eyebrow_is_worn_at_the_second_showing_however_far_back_the_first()
    {
        var told = new List<string> { "Jossa's raised eyebrow climbs higher." };
        for (int i = 0; i < 12; i++) told.Add($"Jossa counts pie number {i}.");
        Assert.DoesNotContain("eyebrow", TurnDirector.WornLook(told, new[] { "Jossa" }));
        told.Add("Jossa's eyebrow stays up as she looks across the green.");
        Assert.Contains("eyebrow", TurnDirector.WornLook(told, new[] { "Jossa" }));
        Assert.Contains("skirts", TurnDirector.WornLook(new[] { "Hoddikin shakes out her wet grey skirts.", "You go, with Hoddikin's grey skirts slapping behind you." }, new[] { "Hoddikin" }));
    }

    [Fact]
    public void Whoever_is_in_the_cellar_does_not_go_down_again()
    {
        const string into = "Jossa has you across the green and through the little hatch under her pie window, into a cool, dim cellar.";
        const string cutter = "The dusty cutter ducks in through the little hatch uninvited and settles on the step nearest you both.";
        Assert.Equal(new[] { into, cutter }, In(into + " The pie is hot.", cutter, "Jossa folds her arms."));
        Assert.Empty(In(into, cutter, "You climb back up into the street with the jug."));
        Assert.Empty(In("The cellar under the shop is said to be cool."));
        const string climbs = "I open the big sheet cupboard at the back and climb inside it to look behind the rolls.";
        var story = new List<(string, string)> { ("player", climbs), ("dm", "You fit, barely, with your knees up among the rolled sheets.") };
        Assert.Equal(2, TurnDirector.InTheNook(story).Count);
        story.Add(("player", "Right, I am going into that cupboard now, and nobody follows me."));
        Assert.Equal(2, TurnDirector.InTheNook(story).Count);
        story.Add(("player", "I burst out of the cupboard and shout."));
        Assert.Empty(TurnDirector.InTheNook(story));
        static IReadOnlyList<string> In(params string[] dm) => TurnDirector.InTheNook(dm.Select(t => ("dm", t)));
    }

    [Fact]
    public async Task What_the_player_says_was_said_is_looked_up()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        story.Transcript.Add("npc", "npc:x", "Loreva", "Daft mite. Dry to the ankles and still hugging that wretched book.", 1, story.Scene.SceneId, 0);
        string prompt = s.PreviewPrompt("Loreva, you said the mite was wet to the ankles before she took the book.");
        Assert.Contains("THEY SAY IT WAS SAID", prompt);
        Assert.Contains("Dry to the ankles", prompt[prompt.IndexOf("THEY SAY IT WAS SAID")..]);
        Assert.DoesNotContain("THEY SAY IT WAS SAID", s.PreviewPrompt("Loreva, was she wet to the ankles?"));
        Assert.True(TurnDirector.PutsWordsInMouths("Krorgada, usted me dijo que la cuña era suya."));
    }

    [Fact]
    public async Task The_table_speaks_the_language_the_player_writes_in()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        Assert.Contains("Language: English", s.PreviewPrompt("What is that smell?"));
        Assert.Contains("Language: Spanish", s.PreviewPrompt("¿Y quién me paga a mí por sujetar la tabla?"));
        s.State.Story.Transcript.Add("player", s.State.PlayerId, s.State.Player.Name, "Vale, la cuña la pagamos entre los dos.", 1, s.State.Story.Scene.SceneId, 0);
        Assert.Contains("Language: Spanish", s.PreviewPrompt("Vale, Krorgada."));   // no function words of either language
    }

    [Fact]
    public void A_trick_of_speech_wears_out_and_a_name_does_not()
    {
        string[] mother = { "Quiet? Shh, sorry. On my own watch, Bram?", "TAKE the sack! Shh, he bites, Bram.", "POINT UP! Shh. You're drooping, Bram.", "Not today." };
        var worn = TurnDirector.WornTricks(mother, new[] { "Bram Oster" });
        Assert.Equal("\"shh\"", Assert.Single(worn));
        Assert.Contains("words shouted in CAPITALS", TurnDirector.WornTricks(mother.Append("HUSH, he's nearly off."), new[] { "Bram Oster" }));
        Assert.Empty(TurnDirector.WornTricks(new[] { "Good morning.", "The mill is shut, sir.", "Ask the judge, he knows." }, Array.Empty<string>()));
    }

    [Fact]
    public async Task What_the_protagonist_did_comes_back_before_what_was_only_shown()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        story.Trackers.Promises.Clear();
        story.Transcript.Add("player", s.State.PlayerId, s.State.Player.Name, "I swear there is nothing under your floor but mice.", 1, story.Scene.SceneId, 0);
        const string Deed = "Swore to the judge that there are only mice under the mill floor";
        TurnDirector.Note(story, "{\"told\":[],\"meanwhile\":[],\"owed\":[" +
            "{\"deed\":\"" + Deed + "\",\"quote\":\"nothing under your floor but mice\",\"comes\":\"The mill hand who heard it asks to be paid for her silence\"}," +
            "{\"deed\":\"Burned the bridge behind them\",\"quote\":\"I set fire to the whole bridge\",\"comes\":\"The guards come looking for whoever did it\"}]}", story.Drama.Turn);
        var owed = Assert.Single(story.Trackers.OpenLooseEnds(), t => t.Comes.Length > 0);   // the second quotes words nobody said
        Assert.Equal(Deed, owed.Title);
        Assert.Contains("asks to be paid for her silence", s.PreviewPrompt("Good morning."));
        Assert.DoesNotContain(PlayerJournal.Threads(story), t => System.Text.Json.JsonSerializer.Serialize(t).Contains("paid for her silence") && t.Notes.Any(n => n.Text.Contains("silence")));
        Assert.Contains("asks to be paid", Dm.Core.Story.StoryState.Deserialize(story.Serialize()).Trackers.OpenLooseEnds().First(t => t.Id == owed.Id).Comes);
        // The same deed is not owed twice, not even once it has been answered.
        owed.Status = Dm.Core.Story.Memory.ThreadStatus.Resolved;
        TurnDirector.Note(story, "{\"told\":[],\"meanwhile\":[],\"owed\":[{\"deed\":\"" + Deed + "\",\"quote\":\"nothing under your floor but mice\",\"comes\":\"The judge finds out about it\"}]}", story.Drama.Turn);
        Assert.DoesNotContain(story.Trackers.OpenLooseEnds(), t => t.Comes.Length > 0);
    }

    [Theory]
    [InlineData("Come with me, and we will ask together.", true)]
    [InlineData("Then walk with me, Gillilda.", true)]
    [InlineData("¿Por qué no vienes? Acompáñame.", true)]
    [InlineData("Will you join us?", true)]
    [InlineData("Did she come with him that night?", false)]
    [InlineData("What do you make of Lielleva?", false)]
    public void Asking_somebody_along_is_an_invitation(string text, bool invites) => Assert.Equal(invites, TurnDirector.Invites(text));

    [Fact]
    public async Task Whoever_may_travel_along_and_does_has_joined_even_if_the_dm_forgets_to_say_so()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        var mate = story.Relationships.Companions.First(c => s.State.Creatures.ContainsKey(c.NpcId));
        var body = s.State.Creatures[mate.NpcId];
        (body.LocationId, body.Pos, body.Attitude) = (s.State.CurrentLocationId, s.State.Leader.Pos, Dm.Core.Rules.Attitude.Indifferent);
        if (!story.Scene.Present.Contains(mate.NpcId)) story.EnterScene(mate.NpcId, "ev:test");
        Assert.Contains("the plan carries the effect `companion_join`", s.PreviewPrompt("Come with me, will you?"));
        var exit = s.State.Map.Exits.First(e => e.ToLocationId is not null && !e.Hidden);
        var go = PlanObject("You set off together.", "auto_success", actor: Hero);
        ((JsonArray)go["effects"]!).Add(Effect("travel_to", ("exit_id", exit.Id), ("target_ids", Ids(mate.NpcId))));
        h.Model.Enqueue(go.ToJsonString());
        var r = Result(await h.Text("Come with me. We go to " + story.Register.NameOf(exit.ToLocationId!) + "."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains(mate.NpcId, s.State.PartyIds);
        Assert.Equal(s.State.CurrentLocationId, body.LocationId);
        Assert.Contains(r.Events, e => e.Type == SessionEvents.CompanionJoined);
    }

    [Theory]
    [InlineData("Nannard, tell me again where the stones stood?", true)]
    [InlineData("I climb back up to Pennymarket and find Nannard.", true)]
    [InlineData("Me acerco a Nannard y le saludo.", true)]
    [InlineData("Ilka here, Nannard. Are the boats late?", true)]
    [InlineData("What did Nannard say about the bees?", false)]
    [InlineData("I tell her that Nannard, of all people, kept bees.", false)]
    public void Calling_or_looking_for_somebody_is_told_from_talking_about_them(string text, bool seeks) => Assert.Equal(seeks, TurnDirector.CallsOrSeeks(text, "Nannard"));

    [Fact]
    public async Task Whoever_is_called_from_out_of_earshot_is_walked_to()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        var npc = story.Register.OfKind(EntityKinds.Npc).First(e => story.Scene.Present.Contains(e.Id) && s.State.Creatures[e.Id].Attitude != Dm.Core.Rules.Attitude.Hostile);
        var body = s.State.Creatures[npc.Id];
        // Off to the farthest spot that can be walked to, and out of the scene.
        var grid = Dm.Core.World.Spatial.MapGrid.Build(s.State.Map);
        var far = Enumerable.Range(0, s.State.Map.Width * s.State.Map.Height).Select(i => new Dm.Core.Common.GridPos(i % s.State.Map.Width, i / s.State.Map.Width))
            .Where(p => s.State.Map.IsWalkable(p) && s.State.Map.TileOrVoid(p).Kind != Dm.Core.World.TileKind.DeepWater
                && Dm.Core.World.Spatial.Pathfinder.FindPath(grid, s.State.Leader.Pos, p, new Dm.Core.World.Spatial.PathOptions { ThroughClosedDoors = true }).Found)
            .MaxBy(p => p.DistanceTo(s.State.Leader.Pos));
        body.Pos = far;
        story.LeaveScene(npc.Id);
        int before = s.State.Leader.Pos.DistanceFeet(far);
        await h.Text($"{npc.Name}, a word with you?");
        Assert.True(s.State.Leader.Pos.DistanceFeet(far) <= 15, $"{before} → {s.State.Leader.Pos.DistanceFeet(far)}");
        Assert.Contains(npc.Id, story.Scene.Present);
    }

    [Fact]
    public async Task Street_lamps_go_out_in_the_morning_and_are_lit_when_the_light_goes()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var map = s.State.Map;
        map.Ambience.Outdoors = true; map.Ambience.LampsFor = null;
        var lamp = new Dm.Core.World.MapObject { Id = "obj:lamp_test", Kind = "lamp_post", Name = "lamp post", LightRadius = 30, Pos = s.State.Leader.Pos };
        lamp.SetFlag("lit", true);
        map.Objects.Add(lamp);
        void Until(int hour) { do s.Wait(30); while (s.State.WorldMinutes / 60 % 24 != hour); }
        Until(20); Assert.True(lamp.Flag("lit"));
        Until(8); Assert.False(lamp.Flag("lit"));
        lamp.SetFlag("lit", true); Until(10); Assert.True(lamp.Flag("lit"));      // somebody lit it by day: it stays
        Until(19); Assert.True(lamp.Flag("lit"));
        Until(9); Assert.False(lamp.Flag("lit"));
    }

    [Fact]
    public async Task Nobody_comes_to_a_stand_in_the_fire()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var map = s.State.Map;
        var start = s.State.Leader.Pos;
        var fire = Enumerable.Range(1, 6).SelectMany(r => new[] { (r, 0), (-r, 0), (0, r), (0, -r) }).Select(d => new Dm.Core.Common.GridPos(start.X + d.Item1, start.Y + d.Item2))
            .Last(p => map.IsWalkable(p) && map.ObjectsAt(p).Count() == 0 && Dm.Core.World.Spatial.Pathfinder.FindPath(Dm.Core.World.Spatial.MapGrid.Build(map), start, p, new()).Found);
        map.Objects.Add(new Dm.Core.World.MapObject { Id = "obj_fire_test", Kind = "campfire", Name = "campfire", Pos = fire });
        s.WalkWithin(fire);
        Assert.NotEqual(fire, s.State.Leader.Pos);
        Assert.True(s.State.Leader.Pos.DistanceTo(fire) <= 2);
    }

    [Fact]
    public void The_sky_never_goes_back_to_dawn_within_a_day()
    {
        Assert.Equal("dawn", Dm.Core.World.Daylight.TimeOfDay(6 * 60 + 30));
        Assert.Equal("day", Dm.Core.World.Daylight.TimeOfDay(7 * 60 + 47));
        Assert.Contains("(morning)", Dm.Core.Story.WorldTime.Format(7 * 60 + 47));
        Assert.Contains("dawn is over", Dm.Core.World.Daylight.Sky(7 * 60 + 47));
        Assert.Contains("night", Dm.Core.World.Daylight.Sky(1440 + 30));
    }

    [Fact]
    public void A_character_hears_only_what_was_said_near_them()
    {
        var t = new Dm.Core.Story.Context.Transcript();
        void Say(string kind, string? who, string text, params string[] near) => t.Add(kind, who, who ?? "DM", text, 1, "scn:1", 0).Heard = near.ToList();
        Say("player", "pc:1", "Keep this between us.", "npc:carver");
        Say("npc", "npc:carver", "Leave me out of it.", "npc:carver");
        Say("player", "pc:1", "Good morning.", "npc:cutter", "npc:carver");
        Say("npc", "npc:cutter", "Is it?", "npc:cutter");
        Assert.Equal(new[] { "Good morning.", "Is it?" }, t.HeardBy("npc:cutter", 10).Select(u => u.Text));
        Assert.Equal(3, t.HeardBy("npc:carver", 10).Count);
    }

    [Fact]
    public async Task A_wanderer_meets_the_dice_too_after_a_long_time_without_them()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        const string note = "doing something with their body or their senses";
        s.State.Story.Drama.LastRollTurn = s.State.Story.Drama.Turn;
        Assert.DoesNotContain(note, s.PreviewPrompt("I climb down the ledge after the gulls."));
        s.State.Story.Drama.Turn += TurnDirector.DryAfterTurns;
        Assert.Contains(note, s.PreviewPrompt("I climb down the ledge after the gulls."));
        Assert.Contains(note, s.PreviewPrompt("Me asomo al pozo."));
        Assert.DoesNotContain(note, s.PreviewPrompt("Do you like this weather?"));
        Assert.DoesNotContain(note, s.PreviewPrompt("I tell Barta: \"You should climb it.\""));
    }

    [Fact]
    public async Task Somebody_who_has_not_spoken_yet_meets_the_hero_as_a_stranger()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        story.Transcript.Items.RemoveAll(u => u.Kind == "npc");
        var npc = story.Register.OfKind(EntityKinds.Npc).First(e => story.Scene.Present.Contains(e.Id) && e.Sheet is not null);
        string First() => s.PreviewPrompt("Good morning.").Split("=== FIRST WORDS ===").Skip(1).FirstOrDefault()?.Split("\n===")[0] ?? "";
        Assert.Contains(npc.Name, First());
        story.Transcript.Add("npc", npc.Id, npc.Name, "Morning.", 1, story.Scene.SceneId, 0);
        Assert.DoesNotContain(npc.Name, First());
    }

    [Fact]
    public void News_once_told_is_not_news_again()
    {
        var t = new Dm.Core.Story.Context.Transcript();
        const string news = "The west bank's spears come down from the rafters 'to be oiled'. The east bank borrows a grindstone.";
        t.Add("dm", null, "DM", "A cart goes by on the west bank, down toward the mill.", 1, "scn:1", 0);
        t.Add("player", "pc:a", "Mara", "Are the west bank's spears coming down from the rafters to be oiled?", 1, "scn:1", 0);
        Assert.Null(t.AlreadyTold(news));
        var said = t.Add("dm", null, "DM", "Xiqi whispers over her shoulder that the west's spears are coming down from the rafters today, \"to be oiled.\"", 1, "scn:1", 0);
        Assert.Same(said, t.AlreadyTold(news));
    }

    [Fact]
    public async Task Answers_framed_by_a_chore_twice_running_are_asked_for_bare()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        void Told(string text) => s.State.Story.Transcript.Add("dm", null, "DM", text, 1, s.State.Story.Scene.SceneId, 0);
        Told("The ice cracks under the towpath.");
        Told("Barta goes on ladling mash while she answers.");
        Assert.DoesNotContain("let the spoken words stand alone", s.PreviewPrompt("And you?"));
        Told("Dollock answers without looking up from his scales.");
        Assert.Contains("let the spoken words stand alone", s.PreviewPrompt("And you?"));
        Told("A cart goes by."); Told("The bell rings twice."); Told("Snow begins to fall.");
        Assert.DoesNotContain("let the spoken words stand alone", s.PreviewPrompt("And you?"));
        void Says(string who, string text) => s.State.Story.Transcript.Add("npc", "npc:x", who, text, 1, s.State.Story.Scene.SceneId, 0);
        Told("Barta wipes her forearms down her apron."); Says("Barta Tallyman", "My lad with the handcart, sprat.");
        Told("Barta scrapes the bottom of the pot."); Says("Barta Tallyman", "Not another word out of him.");
        Assert.Contains("let the spoken words stand alone", s.PreviewPrompt("And you?"));
        Told("A cart goes by."); Told("The bell rings twice.");
        Assert.DoesNotContain("let the spoken words stand alone", s.PreviewPrompt("And you?"));
    }

    [Fact]
    public void The_same_onlookers_are_noticed_across_scenes_but_only_at_one_place()
    {
        var t = new Dm.Core.Story.Context.Transcript();
        for (int i = 0; i < 6; i++)
        {
            t.Add("dm", null, "DM", $"Heads turn at the pie window, number {i}.", i, "scene" + i, 0).LocationId = "loc:a";
            t.Add("dm", null, "DM", $"The ferry creaks, number {i}.", i, "scene" + i, 0).LocationId = "loc:b";
        }
        var worn = t.StockThings("loc:a", new HashSet<string>());
        Assert.Contains("window", worn);
        Assert.DoesNotContain("ferry", worn);
        Assert.DoesNotContain("window", t.StockThings("loc:a", Dm.Core.Story.Text.TextNorm.ContentSet("I look at the window")));
    }

    [Fact]
    public async Task Whoever_was_given_the_protagonists_word_asks_after_it()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        string to = story.Scene.Present.First(id => id.StartsWith("npc:", StringComparison.Ordinal));
        var word = story.Trackers.MakePromise(s.State.PlayerId, to, "sits with her by the graves till the pie goes cold", new Dm.Core.Story.Memory.Deadline(), "ev:1", s.State.WorldMinutes);
        story.Trackers.Clocks.ForEach(c => { while (c.PendingPortents().Any()) c.PortentsDelivered++; });
        story.Drama.PendingSeed = null;
        story.Drama.Phase = TensionPhase.Relax;
        word.SinceTurn = 1;
        story.Drama.Turn = DramaManager.PromiseClaimedAfterTurns;
        Assert.NotEqual("promise_owed", s.Packs.Drama.BuildNote(story).BeatDue);
        story.Drama.Turn++;
        var note = s.Packs.Drama.BuildNote(story);
        Assert.Equal(("promise_owed", word.Id), (note.BeatDue, note.PayOffId));
        h.Model.Enqueue(Talk("She looks at the cold pie, and then at you."));
        Assert.True(Result(await h.Text("I look about.")).Ok);
        Assert.True(word.AskedTurn > 0);
        Assert.NotEqual(word.Id, s.Packs.Drama.BuildNote(story).PayOffId);
        // Twice is enough: a third time it would be a refrain.
        (word.AskedTurn, word.AskedTimes) = (0, DramaManager.PromiseAskedAtMost);
        Assert.NotEqual(word.Id, s.Packs.Drama.BuildNote(story).PayOffId);
        // Nobody claims it who is not here.
        (word.AskedTurn, word.AskedTimes) = (0, 0);
        story.Scene.Present.Remove(to);
        Assert.NotEqual(word.Id, s.Packs.Drama.BuildNote(story).PayOffId);
    }

    [Fact]
    public async Task What_was_asked_of_somebody_away_waits_for_them()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        var story = s.State.Story;
        var absent = story.Bible.Npcs.First(n => n.Status == "alive" && !story.Scene.Present.Contains(n.Id) && s.State.Creatures.TryGetValue(n.Id, out var c) && !c.Dead && c.LocationId != s.State.CurrentLocationId);
        const string Waited = "# Asked of them while they were away";
        h.Model.Enqueue(Talk("Nobody of that name is about."));
        await h.Text($"{absent.Name}, would you set the first stone yourself?");
        Assert.Equal(absent.Id, Assert.Single(story.Drama.SaidToAbsent).NpcId);
        Assert.DoesNotContain(Waited, s.PreviewPrompt("I wait."));
        // They come.
        s.State.Creatures[absent.Id].LocationId = s.State.CurrentLocationId;
        s.State.Creatures[absent.Id].Pos = s.State.Player.Pos;
        story.Scene.Present.Add(absent.Id);
        Assert.Contains("would you set the first stone yourself?", s.PreviewPrompt("Good day."));
        Assert.Contains(Waited, s.PreviewPrompt("Good day."));
        for (int k = 0; k < 4 && story.Drama.SaidToAbsent.Count > 0; k++) { h.Model.Enqueue(Talk("The ice ticks as it settles.")); await h.Text("I look about me."); }
        Assert.Empty(story.Drama.SaidToAbsent);
        Assert.DoesNotContain(Waited, s.PreviewPrompt("Good day."));
    }
}
