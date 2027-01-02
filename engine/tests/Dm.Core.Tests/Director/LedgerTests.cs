using Dm.Core.Llm;
using System.Text.Json.Nodes;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>What the record says is put before the DM where the telling tends to lose it.</summary>
public class LedgerTests
{
    private const string Hero = "pc:mara_voss";

    [Fact]
    public async Task A_wound_is_remembered_until_somebody_mentions_it()
    {
        using var h = await StartAsync();
        var hurt = PlanObject("The whip catches you across the arm.", "auto_success", actor: Hero);
        ((JsonArray)hurt["effects"]!).Add(Effect("damage", ("target_ids", Ids(Hero)), ("source_id", "npc:drover"), ("dice", "1d4"), ("damage_type", "slashing")));
        h.Model.Enqueue(hurt.ToJsonString());
        Assert.True(Result(await h.Text("I reach for the reins.")).Ok);
        h.Model.Enqueue(PlanObject("The rope creaks.", "none").ToJsonString());
        await h.Text("I look at the rope.");
        string prompt = h.Session.PreviewPrompt("I look at the sledge.");
        Assert.Contains("is hurt and not healed: slashing harm from Dradra Gorruld", prompt);
        Assert.Contains("Nobody has mentioned it since", prompt);
        h.Model.Enqueue(PlanObject("Your arm throbs as you bend over the sledge.", "none").ToJsonString());
        await h.Text("I look at the sledge.");
        prompt = h.Session.PreviewPrompt("I look at the sky.");
        Assert.Contains("is hurt and not healed", prompt);
        Assert.DoesNotContain("Nobody has mentioned it since", prompt);
        Assert.Contains("leave it out of the narration now", prompt);
        Assert.Contains("drew blood and is still within reach, with no fight running", prompt);
        h.Session.State.Player.Hp = h.Session.State.Player.MaxHp;
        Assert.DoesNotContain("is hurt and not healed", h.Session.PreviewPrompt("I look at the sky."));
    }

    [Fact]
    public async Task What_changed_hands_is_told_as_the_record_has_it()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string blade = s.State.Player.Inventory.First(i => s.Packs.Rules.Weapons.ContainsKey(i.ItemId)).ItemId;
        string name = s.Packs.Rules.Weapons[blade].Name;
        foreach (var (from, to) in new[] { (Hero, "npc:drover"), ("npc:drover", Hero) })
        {
            var give = PlanObject("The blade passes across.", "auto_success", actor: Hero);
            ((JsonArray)give["effects"]!).Add(Effect("give_item", ("item_id", blade), ("from_id", from), ("to_id", to), ("qty", 1)));
            h.Model.Enqueue(give.ToJsonString());
            var r = Result(await h.Text(from == Hero ? "I hand the drover my blade." : "I take my blade back."));
            Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        }
        string line = h.Session.PreviewPrompt("I look at the rope.").Split('\n').Single(l => l.Contains("this is where each thing IS"));
        Assert.Contains($"{name} → ", line);
        Assert.Contains("(has it now)", line);
        Assert.DoesNotContain("Dradra", line);
    }

    [Fact]
    public async Task Somebody_told_as_led_away_who_never_left_is_settled()
    {
        using var h = await StartAsync();
        h.Model.Enqueue(PlanObject("Two guards haul Dradra on toward the far fires, and she twists round to look at you.", "none").ToJsonString());
        await h.Text("I look at the rope.");
        Assert.DoesNotContain("TOLD AS BEING TAKEN AWAY", h.Session.PreviewPrompt("I look at the sledge."));
        for (int i = 0; i < 2; i++)
        {
            h.Model.Enqueue(PlanObject("The rope creaks.", "none").ToJsonString());
            await h.Text("I look at the rope.");
        }
        Assert.Contains("TOLD AS BEING TAKEN AWAY 2 turns ago", h.Session.PreviewPrompt("I look at the sledge."));
        for (int i = 0; i < 3; i++)
        {
            h.Model.Enqueue(PlanObject("The rope creaks.", "none").ToJsonString());
            await h.Text("I look at the rope.");
        }
        Assert.DoesNotContain("TOLD AS BEING TAKEN AWAY", h.Session.PreviewPrompt("I look at the sledge."));
    }

    [Fact]
    public async Task An_obstacle_that_has_taken_two_won_rolls_gives_way()
    {
        using var h = await StartAsync();
        var s = h.Session;
        void Won(int id) => s.State.Rulings.Add(new Dm.Core.Campaign.RulingRecord { Id = id, Resolution = "check", Outcome = "success", Consequence = "One knot is looser.", SceneId = s.State.Story.Scene.SceneId, Turn = s.State.Story.Drama.Turn });
        Won(901);
        Assert.DoesNotContain("it has held long enough", s.PreviewPrompt("I work at the knots."));
        Won(902);
        Assert.Contains("The last 2 rolls here were all won", s.PreviewPrompt("I work at the knots."));
        foreach (var r in s.State.Rulings) r.Outcome = "failure";
        Assert.Contains("The last 2 rolls here were all lost", s.PreviewPrompt("I work at the knots."));
    }

    [Fact]
    public async Task Somebody_taken_off_the_map_whom_the_telling_still_has_here_is_put_back()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string who = "npc:drover", first = s.State.Creatures[who].Name.Split(' ')[0];
        s.State.Creatures[who].LocationId = "";
        s.State.Story.Transcript.Add("npc", who, first, "Mind the rope.", 1, s.State.Story.Scene.SceneId, s.State.WorldMinutes);
        h.Model.Enqueue(PlanObject($"You haul {first} out of the water onto the dry steps, coughing and alive.", "none").ToJsonString());
        await h.Text("I pull.");
        Assert.Contains("On no map, though lately told of here", s.PreviewPrompt("I catch my breath."));
    }

    [Fact]
    public async Task Somebody_standing_by_is_not_forgotten()
    {
        using var h = await StartAsync();
        string first = h.Session.State.Creatures["npc:drover"].Name.Split(' ')[0];
        h.Model.Enqueue(PlanObject($"{first} looks at the sledge.", "none").ToJsonString());
        await h.Text("I look at the rope.");
        Assert.DoesNotContain("NOT TOLD OF FOR", h.Session.PreviewPrompt("I look at the sky."));
        for (int i = 0; i < 6; i++) h.Session.State.Story.Transcript.Add("player", Hero, "Mara", "I look at the sky.", 1, h.Session.State.Story.Scene.SceneId, h.Session.State.WorldMinutes);
        Assert.Contains("NOT TOLD OF FOR 6 TURNS", h.Session.PreviewPrompt("I look at the sky."));
    }

    [Fact]
    public async Task A_scene_that_has_run_long_is_brought_to_a_head()
    {
        using var h = await StartAsync();
        var scene = h.Session.State.Story.Scene;
        scene.Turn = 8;
        Assert.DoesNotContain("bring it to its head", h.Session.PreviewPrompt("I look at the sky."));
        scene.Turn = 14;
        Assert.Contains("This scene has run 14 turns in one place", h.Session.PreviewPrompt("I look at the sky."));
        scene.Turn = 17;
        Assert.DoesNotContain("bring it to its head", h.Session.PreviewPrompt("I look at the sky."));
        scene.Turn = 19;
        Assert.Contains("bring it to its head", h.Session.PreviewPrompt("I look at the sky."));
    }

    [Fact]
    public async Task A_friend_two_steps_off_and_out_of_sight_is_still_in_the_scene()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var map = s.State.Map;
        var hero = s.State.Player.Pos;
        int step = hero.X + 4 < map.Width ? 1 : -1;
        Dm.Core.Common.GridPos At(int dx) => new(hero.X + step * dx, hero.Y);
        var ground = map.At(hero);
        map.Objects.Clear();
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                var p = new Dm.Core.Common.GridPos(x, y);
                map.At(p) = ground;
                if (p != At(0) && p != At(2)) map.At(p).Kind = Dm.Core.World.TileKind.Wall;
            }
        foreach (var c in s.State.Creatures.Values.Where(c => c.Id != s.State.PlayerId && c.Id != "npc:drover")) c.LocationId = "";
        s.State.Creatures["npc:drover"].Pos = At(2);
        s.State.Story.Scene.Present.Remove("npc:drover");
        h.Model.Enqueue(PlanObject("Stone grates.", "none").ToJsonString());
        await h.Text("I listen.");
        Assert.DoesNotContain("NOT SEEN by the party", s.PreviewPrompt("I call out."));
        Assert.Contains("npc:drover", s.State.Story.Scene.Present);
        s.State.Creatures["npc:drover"].Attitude = Dm.Core.Rules.Attitude.Hostile;
        Assert.Contains("NOT SEEN by the party", s.PreviewPrompt("I call out."));
    }

    [Fact]
    public async Task How_the_dead_died_stays_as_the_dice_had_it()
    {
        using var h = await StartAsync();
        var kill = PlanObject("The blow lands.", "auto_success", actor: Hero);
        ((JsonArray)kill["effects"]!).Add(Effect("damage", ("target_ids", Ids("npc:drover")), ("source_id", Hero), ("dice", "1d4"), ("damage_type", "piercing")));
        h.Session.State.Creatures["npc:drover"].Hp = 1;
        h.Model.Enqueue(kill.ToJsonString());
        var r = Result(await h.Text("I strike."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.True(h.Session.State.Creatures["npc:drover"].Dead);
        Assert.Contains("killed by Mara Voss (piercing harm): the body shows that and no other cause", h.Session.PreviewPrompt("I look at the body."));
        Assert.Contains("A person lies killed by the protagonist's hand", h.Session.PreviewPrompt("I look at the body."));
    }

    [Fact]
    public async Task Somebody_who_was_there_at_the_start_is_brought_back_when_the_world_stirs()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        string here = s.State.CurrentLocationId;
        var first = story.Bible.Npcs.First(n => n.Id == "npc:drover");
        story.Bible.Opening.PresentNpcIds = new() { first.Id };
        string asked = "";
        h.Model.Handler = r =>
        {
            if (r.User.Contains("It comes from what is on record")) asked = r.User;
            return new ModelResponse { Text = Plan("Rain falls."), Usage = new ModelUsage() };
        };
        await h.Text($"{first.Name}, wait here.");
        s.State.Creatures[first.Id].LocationId = story.Bible.Locations.First(l => l.Id != here).Id;
        story.LeaveScene(first.Id);
        for (int i = 0; i < 40 && !asked.Contains("There when all this began"); i++) { await h.Text("I look at the rain."); await h.Beats(); }
        Assert.Contains($"There when all this began, and not seen or heard of since: {first.Name}", asked);
        Assert.Contains("What the protagonist set out to do has not come into the telling for", asked);
    }

    [Fact]
    public async Task What_somebody_heard_goes_into_their_file_and_the_DM_and_they_are_shown_it()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Options.CharacterFiles = true;
        string name = s.State.Story.Register.NameOf("npc:drover"), filed = "";
        h.Model.Handler = r =>
        {
            if (r.Role != "casefile") return new ModelResponse { Text = Plan("Rain falls."), Usage = new ModelUsage() };
            filed = r.User;
            return new ModelResponse { Text = new JsonObject { ["files"] = new JsonArray(
                new JsonObject { ["who"] = "npc:drover", ["learned"] = new JsonArray(new JsonObject { ["how"] = "was_promised", ["text"] = "Was promised ten gold at dusk by Mara Voss for the loan of the mule." }) },
                new JsonObject { ["who"] = "npc:nobody_here", ["learned"] = new JsonArray(new JsonObject { ["how"] = "heard", ["text"] = "Heard all of it from behind the hedge." }) }),
                ["established"] = new JsonArray(new JsonObject { ["about"] = "the mule", ["text"] = "Grey, lame in the near hind leg, tethered to the third post." }),
                ["announced"] = new JsonArray(new JsonObject { ["who"] = "the drover", ["what"] = "The mule is sold at the noon bell to whoever stands nearest.", ["when"] = "at the noon bell" }), ["came"] = new JsonArray() }.ToJsonString(), Usage = new ModelUsage() };
        };
        for (int i = 0; i < 5; i++) await h.Text($"{name}, ten gold at dusk for the loan of your mule, my word on it.");
        await s.FlushBackgroundAsync();
        Assert.Matches(@"\(heard by: [^)]*npc:drover", filed);
        var file = Assert.Single(s.State.Story.Files);
        Assert.Equal("npc:drover", file.Key);
        Assert.Equal("was_promised", Assert.Single(file.Value).How);
        Assert.True(s.State.Story.FiledUpTo > 0);
        string prompt = s.PreviewPrompt("I look at the mule.");
        Assert.Contains("# What the people here have learned so far", prompt);
        Assert.Contains("# As it was told", prompt);
        Assert.Matches(@"- the mule: Grey, lame in the near hind leg, tethered to the third post\. \(turn \d+\)", prompt);
        Assert.Single(s.State.Story.AsTold);
        Assert.Contains("# Announced and not yet come", prompt);
        Assert.Contains("- the drover: The mule is sold at the noon bell to whoever stands nearest. (at the noon bell; announced turn", prompt);
        Assert.Single(s.State.Story.Announced);
        Assert.Matches(@"- \(was promised, turn \d+\) Was promised ten gold at dusk by Mara Voss", prompt);
        // The same thing told again is not written twice.
        for (int i = 0; i < 5; i++) await h.Text("I wait with the mule.");
        await s.FlushBackgroundAsync();
        Assert.Single(s.State.Story.Files["npc:drover"]);
    }

    [Fact]
    public async Task The_DM_is_told_which_lines_somebody_here_was_not_near_enough_to_hear()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string name = s.State.Story.Register.NameOf("npc:drover");
        h.Model.Enqueue(Plan("Rain falls.")); h.Model.Enqueue(Plan("Rain falls."));
        await h.Text("I say good day to everybody.");
        await h.Text("I say it plainly: I am no drover and never was.");
        Assert.DoesNotContain("# Out of whose hearing", s.PreviewPrompt("I look around."));
        var low = s.State.Story.Transcript.Items.Last(u => u.Kind == "player");
        low.Heard = low.Heard!.Where(id => id != "npc:drover").ToList();
        Assert.Contains($"# Out of whose hearing", s.PreviewPrompt("I look around."));
        Assert.Contains($"- {name}: [{low.Id}]", s.PreviewPrompt("I look around."));
    }

    [Fact]
    public async Task A_secret_told_in_other_words_is_sent_back_by_the_second_reader()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Options.Keeper = true;
        var secret = s.State.Story.Trackers.Secrets.First(x => !x.Revealed);
        int asked = 0, answers = 0;
        h.Model.Handler = r =>
        {
            if (r.Role != "keeper") return new ModelResponse { Text = Plan(answers++ == 0 ? "A stranger says the quiet part aloud by the gate." : "Rain falls on the gate."), Usage = new ModelUsage() };
            asked++;
            Assert.Contains(secret.Id + ": " + secret.Text, r.User);
            JsonArray problems = r.User.Contains("quiet part aloud")
                ? new(new JsonObject { ["kind"] = "secret_told", ["speaker"] = "", ["secret"] = secret.Id, ["quote"] = "says the quiet part aloud", ["why"] = "It names the answer." },
                      new JsonObject { ["kind"] = "secret_told", ["speaker"] = "", ["secret"] = secret.Id, ["quote"] = "words that are nowhere in the answer", ["why"] = "Made up." })
                : new();
            return new ModelResponse { Text = new JsonObject { ["problems"] = problems, ["not_settled"] = new JsonArray(), ["unearned"] = new JsonArray(), ["said_before"] = new JsonArray() }.ToJsonString(), Usage = new ModelUsage() };
        };
        var r = Result(await h.Text("I look at the gate."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.True(asked == 2, $"asked {asked}: {string.Join(" ", r.Rejections)} / {string.Join(" | ", s.State.Story.Transcript.Items.TakeLast(2).Select(u => u.Text))}");
        Assert.Equal(new[] { "SECRET_LEAK" }, r.Rejections);
        Assert.DoesNotContain(s.State.Story.Transcript.Items, u => u.Text.Contains("quiet part"));
        Assert.Contains(s.State.Story.Transcript.Items, u => u.Text.Contains("Rain falls on the gate"));
    }

    [Fact]
    public async Task A_loose_end_the_DM_calls_settled_stays_open_when_the_second_reader_says_it_is_not()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Options.Keeper = true;
        var story = s.State.Story;
        var end = story.Trackers.OpenThread("Who cut the mule's tether in the night", Dm.Core.Story.Memory.ThreadTypes.LooseEnd, "ev:test", story.Scene.Number, s.State.WorldMinutes);
        string asked = "";
        h.Model.Handler = r =>
        {
            if (r.Role == "keeper") { asked = r.User; return new ModelResponse { Text = new JsonObject { ["problems"] = new JsonArray(), ["not_settled"] = new JsonArray(end.Id), ["unearned"] = new JsonArray(), ["said_before"] = new JsonArray() }.ToJsonString(), Usage = new ModelUsage() }; }
            var plan = PlanObject("The tether lies cut in the mud.");
            plan["settled"] = new JsonArray(end.Id);
            return new ModelResponse { Text = plan.ToJsonString(), Usage = new ModelUsage() };
        };
        var r = Result(await h.Text("I look at the tether."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains($"{end.Id}: Who cut the mule's tether in the night", asked);
        Assert.True(story.Trackers.Threads.First(t => t.Id == end.Id).IsOpen);
        Assert.Contains("NOT_SETTLED", r.Rejections);
    }

    [Fact]
    public async Task A_secret_handed_over_unasked_is_sent_back_by_the_second_reader()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Options.Keeper = true;
        string shown = s.PreviewPrompt("Good morning.");
        var secret = s.State.Story.Trackers.Secrets.First(x => !x.Revealed && shown.Contains(x.Id));
        s.State.Story.Bible.Clues.RemoveAll(c => c.Reveals == secret.Id);   // nothing written leads to it, so the fixed rule has no count to hold it to
        string asked = "";
        int answers = 0;
        h.Model.Handler = r =>
        {
            if (r.Role == "keeper")
            {
                bool first = asked.Length == 0;
                if (first) asked = r.User;
                return new ModelResponse { Text = new JsonObject { ["problems"] = new JsonArray(), ["not_settled"] = new JsonArray(), ["unearned"] = first ? new JsonArray(secret.Id) : new JsonArray(), ["said_before"] = new JsonArray() }.ToJsonString(), Usage = new ModelUsage() };
            }
            var plan = PlanObject(answers++ == 0 ? "It comes out all at once. " + secret.Text : "Rain falls on the gate.");
            if (answers == 1) plan["proposals"] = new JsonArray(new JsonObject { ["kind"] = "reveal_secret", ["secret_id"] = secret.Id, ["quote"] = secret.Text });
            return new ModelResponse { Text = plan.ToJsonString(), Usage = new ModelUsage() };
        };
        var r = Result(await h.Text("Good morning."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.True(asked.Contains("# Secrets this answer brings out on purpose, without a roll\n" + secret.Id), string.Join(" ", r.Rejections) + " imp " + secret.Importance);
        Assert.Contains("# Secrets this answer brings out on purpose, without a roll\n" + secret.Id, asked);
        Assert.Contains("# What the player just did or said\nGood morning.", asked);
        Assert.Contains("SECRET_UNEARNED", r.Rejections);
        Assert.False(s.State.Story.Trackers.Secret(secret.Id)!.Revealed);
    }

    [Fact]
    public async Task The_same_speech_made_again_is_sent_back_by_the_second_reader()
    {
        using var h = await StartAsync();
        var s = h.Session;
        h.Options.Keeper = true;
        int answers = 0;
        string asked = "";
        h.Model.Handler = r =>
        {
            if (r.Role == "keeper")
            {
                bool repeat = r.User.Contains("The answer to check") && r.User.Split("# The answer to check")[1].Contains("Ten gold for the mule");
                if (repeat) asked = r.User;
                return new ModelResponse { Text = new JsonObject { ["problems"] = new JsonArray(), ["not_settled"] = new JsonArray(), ["unearned"] = new JsonArray(),
                    ["said_before"] = repeat && r.User.Contains("# What these speakers have said before") ? new JsonArray(new JsonObject { ["speaker"] = "npc:drover", ["quote"] = "Ten gold for the mule, and not a copper less.", ["earlier"] = "Ten gold for the mule" }) : new JsonArray() }.ToJsonString(), Usage = new ModelUsage() };
            }
            var plan = PlanObject("The drover spits.");
            if (answers++ != 2) plan["speech"] = new JsonArray(new JsonObject { ["speaker_id"] = "npc:drover", ["text"] = answers == 1 ? "Ten gold for the mule, and not a copper less." : answers == 2 ? "Ten gold for the mule, and not a copper less." : "Nine, then, and you carry her feed." });
            return new ModelResponse { Text = plan.ToJsonString(), Usage = new ModelUsage() };
        };
        Assert.True(Result(await h.Text("What do you want for the mule?")).Ok);
        var r = Result(await h.Text("I look her over and wait."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains("# What these speakers have said before", asked);
        Assert.Contains("BEAT_REPEATED", r.Rejections);
        Assert.Single(s.State.Story.Transcript.Items, u => u.Text.Contains("Ten gold for the mule"));
    }

    [Fact]
    public async Task The_DM_writes_into_a_characters_file_itself()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var plan = PlanObject("The drover nods slowly.");
        plan["learned"] = new JsonArray(new JsonObject { ["who"] = "npc:drover", ["text"] = "Has decided to sell the mule to nobody but Mara Voss." },
            new JsonObject { ["who"] = "npc:nobody_here", ["text"] = "Knows all about the mule." });
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I tell the drover I will be back for the mule."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        var file = Assert.Single(s.State.Story.Files);
        Assert.Equal("npc:drover", file.Key);
        Assert.Equal("note", Assert.Single(file.Value).How);
        Assert.Contains("(note, turn", s.PreviewPrompt("I look at the mule."));
    }
}
