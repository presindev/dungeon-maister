using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Llm;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>The split turn: lean talk, lead-in, ruling with one binding consequence per outcome, telling after the roll.</summary>
public class LeanFlowTests
{
    private static Task<Harness> StartLeanAsync(bool parallel = false, bool pregenerate = true) => StartAsync(configure: h =>
    {
        h.Options.LeanTalk = true; h.Options.LazyOutcomes = true; h.Options.ParallelLeadIn = parallel; h.Options.PregenerateOutcomes = pregenerate;
    });

    private static string Lean(string route, string narration, params (string Speaker, string Text)[] speech) => new JsonObject
    {
        ["route"] = route, ["narration"] = narration, ["loose_end"] = "",
        ["speech"] = new JsonArray(speech.Select(l => (JsonNode)new JsonObject { ["speaker_id"] = l.Speaker, ["text"] = l.Text }).ToArray()),
    }.ToJsonString();

    private static JsonObject LazyBranch(string consequence, params JsonObject[] effects) => new()
    {
        ["consequence"] = consequence, ["effects"] = new JsonArray(effects.Select(e => (JsonNode)e).ToArray()),
    };

    private static string LazyCheck(string actor, int dc, string risk, string narration = "")
    {
        var plan = PlanObject(narration, "check", actor: actor);
        plan.Remove("cited_ids");
        plan["check"] = Check(actor, "str", "athletics", dc, risk,
            LazyBranch("The sledge grinds a hand's breadth across the ice and stays where the protagonist left it."),
            LazyBranch("The protagonist's boots skid and they go down hard on the ice beside the sledge.",
                Effect("damage", ("target_ids", Ids(actor)), ("dice", "1d4"), ("damage_type", "bludgeoning"))));
        return plan.ToJsonString();
    }

    private static string Outcome(string narration) => new JsonObject { ["narration"] = narration, ["speech"] = new JsonArray() }.ToJsonString();

    [Fact]
    public async Task The_stakes_are_shown_as_a_draft_before_the_plan_is_validated_and_rolled()
    {
        using var h = await StartLeanAsync();
        h.Model.Enqueue(Lean("ruling", "The runner is frozen to the ice."));
        h.Model.Enqueue(LazyCheck("pc:mara_voss", 10, "low"));
        h.Model.Enqueue(Outcome("It moves a hand's breadth."));
        var updates = await h.Text("I heave at the sledge.");
        int draft = updates.FindIndex(u => u.Kind == TurnUpdateKind.StakesDraft);
        int rolling = updates.FindIndex(u => u.Kind == TurnUpdateKind.CheckRolling);
        Assert.True(draft >= 0 && rolling > draft, "a stakes draft precedes the roll");
        Assert.Equal(updates[rolling].Check!.Stakes, updates[draft].Text);
        Assert.Equal(updates[rolling].Check!.Label, updates[draft].Check!.Label);
        var result = Result(updates);
        Assert.True(result.StakesShownMs >= 0 && result.StakesShownMs <= result.RollAtMs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task After_a_lead_in_the_next_attempt_is_told_in_one_voice(bool parallel)
    {
        using var h = await StartLeanAsync(parallel);
        h.Options.SpeculativeRuling = false;
        h.Session.State.Story.Drama.LeadInLast = true;
        string words = "The sledge gives a hand's breadth under you and grinds over the ice.";
        // The keyword router knows this for an attempt when calls run side by side; otherwise the lean call is asked first.
        if (!parallel) h.Model.Enqueue(Lean("ruling", "A lantern burns on its post, a few paces off."));
        var plan = PlanObject(words, "auto_success", actor: "pc:mara_voss");
        plan.Remove("cited_ids");
        h.Model.Enqueue(plan.ToJsonString());
        var updates = await h.Text(parallel ? "I climb onto the sledge." : "I heave at the sledge.");
        var result = Result(updates);
        Assert.True(result.Ok, result.Error + string.Join(" ", result.Rejections) + " path " + result.Path);
        Assert.Contains(words, string.Join(' ', result.Narration));
        Assert.DoesNotContain(updates, u => u.Text?.Contains("lantern burns") == true);
        Assert.False(h.Session.State.Story.Drama.LeadInLast);
        Assert.DoesNotContain(h.Model.Requests, q => q.User.Contains("Another narrator is, at this moment"));
    }

    [Fact]
    public async Task When_the_ruling_stays_silent_the_opening_line_steps_in()
    {
        using var h = await StartLeanAsync(parallel: true);
        h.Options.SpeculativeRuling = false;
        h.Options.SilenceMs = 0;
        h.Model.DelayFor = q => q.Role == "dm_turn" ? TimeSpan.FromMilliseconds(400) : TimeSpan.Zero;
        h.Session.State.Story.Drama.LeadInLast = true;
        h.Model.Enqueue(Lean("ruling", "The runner is frozen to the ice."));
        var plan = PlanObject("The sledge gives a hand's breadth and grinds over the stones.", "auto_success", actor: "pc:mara_voss");
        plan.Remove("cited_ids");
        h.Model.Enqueue(plan.ToJsonString());
        var updates = await h.Text("I heave at the sledge.");
        var result = Result(updates);
        Assert.True(result.Ok, result.Error);
        Assert.Equal("talk>ruling+leadin", result.Path);
        int lead = updates.FindIndex(u => u.Text?.Contains("frozen to the ice") == true), rest = updates.FindIndex(u => u.Text?.Contains("grinds over") == true);
        Assert.True(lead >= 0 && rest > lead);
        Assert.True(h.Session.State.Story.Drama.LeadInLast);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_secret_the_ruling_brings_out_may_be_told_and_any_other_may_not(bool ruled)
    {
        using var h = await StartLeanAsync(pregenerate: false);
        var secret = h.Session.State.Story.Trackers.Secrets.First(s => !s.Revealed);
        string confession = "It comes out all at once. " + secret.Text;
        var plan = JsonNode.Parse(LazyCheck("pc:mara_voss", 5, "low"))!;
        (plan["check"]!["ability"], plan["check"]!["skill"]) = ("cha", "persuasion");   // pressed out of somebody: strength alone wins no confession
        foreach (string branch in new[] { "on_success", "on_failure" })
        {
            var b = plan["check"]![branch]!;
            b["effects"] = new JsonArray();
            if (!ruled || branch == "on_failure") continue;   // the roll below succeeds; a miss may not tell it as well
            b["consequence"] = secret.Text;
            b["proposals"] = new JsonArray(new JsonObject { ["kind"] = "reveal_secret", ["secret_id"] = secret.Id, ["quote"] = secret.Text });
        }
        h.Model.Enqueue(Lean("ruling", "The runner is frozen to the ice."));
        h.Model.Enqueue(plan.ToJsonString());
        h.Model.Enqueue(Outcome(confession));
        var result = Result(await h.Text("I press them until somebody talks."));
        Assert.True(result.Ok, result.Error);
        Assert.Equal(!ruled, result.Rejections.Contains("OUTCOME_SECRET_LEAK"));
        Assert.Equal(ruled, string.Join(" ", result.Narration).Contains("It comes out all at once."));
        Assert.Equal(ruled, h.Session.State.Story.Trackers.Secrets.First(s => s.Id == secret.Id).Revealed);
    }

    [Fact]
    public async Task Plain_talk_is_answered_by_the_lean_call_alone()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        int before = h.Model.Requests.Count;
        h.Model.Enqueue(Lean("talk", "The lamps hiss in the rain and the gangway creaks under nobody."));
        var updates = await h.Text("What can I hear from here?");
        var r = Result(updates);
        Assert.True(r.Ok, r.Error + " " + string.Join(",", r.Rejections));
        Assert.Equal("talk", r.Path);
        Assert.Equal("none", r.Resolution);
        Assert.Null(r.Roll);
        Assert.Equal(before + 1, h.Model.Requests.Count);
        Assert.Equal("dm_lean", h.Model.Requests[^1].Role);
        // The lean call gets the lean charter: no ruling procedure, no effect vocabulary, no policy pack.
        string system = h.Model.Requests[^1].ComposeSystem();
        Assert.DoesNotContain("## Deciding the outcome", system);
        Assert.DoesNotContain("# Engine vocabulary", system);
        Assert.Contains("## What characters know", system);
        Assert.Contains(updates, u => u.Kind == TurnUpdateKind.NarrationDelta);
        Assert.Contains("lamps hiss", string.Join(" ", r.Narration));
        Assert.Contains(s.State.Journal, j => j.Text.Contains("lamps hiss"));
        Assert.Empty(s.State.Rulings);
    }

    [Fact]
    public async Task A_ruling_gets_its_lead_in_first_then_fixed_consequences_then_the_telling_after_the_roll()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        string pc = s.State.PlayerId;
        int before = h.Model.Requests.Count;
        h.Model.Enqueue(Lean("ruling", "You set your shoulder against the frozen runner of the sledge."));
        h.Model.Enqueue(LazyCheck(pc, 30, "low"));
        h.Model.Enqueue(Outcome("Your boots go out from under you and the ice comes up to meet your hip."));
        var updates = await h.Text("I heave at the sledge.");
        var r = Result(updates);
        Assert.True(r.Ok, r.Error + " " + string.Join(",", r.Rejections));
        Assert.Equal("leadin+ruling", r.Path);
        Assert.Equal("failure", r.Outcome);
        Assert.Equal(new[] { "dm_lean", "dm_turn", "dm_outcome" }, h.Model.Requests.Skip(before).Select(q => q.Role).ToArray());
        // The lead-in is final before the ruling arrives, and the ruling is told that it stands.
        int leadAt = updates.FindIndex(u => u.Kind == TurnUpdateKind.Narration && u.Text!.Contains("frozen runner"));
        int rollAt = updates.FindIndex(u => u.Kind == TurnUpdateKind.RollResult);
        int tellAt = updates.FindIndex(u => u.Kind == TurnUpdateKind.Narration && u.Text!.Contains("boots go out"));
        Assert.True(leadAt >= 0 && leadAt < rollAt && rollAt < tellAt);
        Assert.Contains("frozen runner", h.Model.Requests[before + 1].User);
        // The ruling schema carries consequences, not narration, in its branches.
        Assert.Contains("\"consequence\"", h.Model.Requests[before + 1].JsonSchema!);
        // The outcome writer is told only what was fixed before the roll, and which way the dice went.
        string outcomePrompt = h.Model.Requests[before + 2].User;
        Assert.Contains("boots skid", outcomePrompt);
        Assert.Contains("the roll failed", outcomePrompt);
        Assert.DoesNotContain("grinds a hand's breadth", outcomePrompt);
        // The effect fixed before the roll was applied; the words came afterwards.
        Assert.True(s.State.Player.Hp < s.State.Player.MaxHp);
        Assert.Contains(s.State.Journal, j => j.Text.Contains("boots go out"));
        Assert.Contains(s.State.Journal, j => j.Text.Contains("frozen runner"));
        Assert.True(r.RollAtMs >= 0);
        Assert.Equal(3, r.Stages.Count);
    }

    [Fact]
    public async Task A_telling_that_breaks_the_rules_is_replaced_by_the_consequence_fixed_before_the_roll()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        string pc = s.State.PlayerId;
        h.Model.Enqueue(Lean("ruling", "You set your shoulder against the frozen runner of the sledge."));
        h.Model.Enqueue(LazyCheck(pc, 30, "low"));
        h.Model.Enqueue(Outcome("You roll a 3 and take 4 points of damage as the ice wins."));
        var r = Result(await h.Text("I heave at the sledge."));
        Assert.True(r.Ok, r.Error + " " + string.Join(",", r.Rejections));
        Assert.Equal("failure", r.Outcome);
        Assert.Contains(r.Rejections, c => c.StartsWith("OUTCOME_"));
        Assert.Contains("boots skid", string.Join(" ", r.Narration));
        Assert.DoesNotContain("roll a 3", string.Join(" ", r.Narration));
        Assert.True(s.State.Player.Hp < s.State.Player.MaxHp);
    }

    [Fact]
    public async Task When_the_outcome_writer_is_away_the_consequence_is_told_and_the_roll_stands()
    {
        using var h = await StartLeanAsync();
        string pc = h.Session.State.PlayerId;
        h.Model.Enqueue(Lean("ruling", "You set your shoulder against the frozen runner of the sledge."));
        h.Model.Enqueue(LazyCheck(pc, 30, "low"));
        h.Model.EnqueueFailure(ModelErrorKind.Unavailable);
        var r = Result(await h.Text("I heave at the sledge."));
        Assert.True(r.Ok, r.Error + " " + string.Join(",", r.Rejections));
        Assert.Equal("failure", r.Outcome);
        Assert.Contains("boots skid", string.Join(" ", r.Narration));
        Assert.Single(h.Session.State.Rulings);
    }

    [Fact]
    public async Task High_stakes_write_every_telling_while_the_player_decides_and_the_go_ahead_needs_no_call()
    {
        using var h = await StartLeanAsync();
        var s = h.Session;
        string pc = s.State.PlayerId;
        h.Model.Enqueue(Lean("ruling", "You set your shoulder against the frozen runner of the sledge."));
        h.Model.Enqueue(LazyCheck(pc, 30, "high"));
        h.Model.Enqueue(new JsonObject
        {
            ["on_success"] = new JsonObject { ["narration"] = "The sledge shifts with a groan.", ["speech"] = new JsonArray() },
            ["on_failure"] = new JsonObject { ["narration"] = "The ice takes your feet and you sit down very suddenly.", ["speech"] = new JsonArray() },
        }.ToJsonString());
        var first = Result(await h.Text("I heave at the sledge."));
        Assert.True(first.AwaitingStakes, first.Error + " " + string.Join(",", first.Rejections));
        Assert.Null(first.Roll);
        Assert.Equal(s.State.Player.MaxHp, s.State.Player.Hp);
        // Neither telling nor consequence leaves the session while the stakes wait.
        Assert.DoesNotContain("sit down very suddenly", Dm.Core.Common.Json.Serialize(s.View()));
        Assert.DoesNotContain("boots skid", Dm.Core.Common.Json.Serialize(first));

        var go = Result(await h.Stakes(true));
        int calls = h.Model.Requests.Count;
        Assert.Equal("failure", go.Outcome);
        Assert.Contains("sit down very suddenly", string.Join(" ", go.Narration));
        Assert.Equal("dm_outcome", h.Model.Requests[^1].Role);
        Assert.Contains("have not been rolled yet", h.Model.Requests[^1].User);
        Assert.Equal(calls, h.Model.Requests.Count);
        Assert.True(s.State.Player.Hp < s.State.Player.MaxHp);
    }

    [Fact]
    public async Task A_talk_answer_that_fails_validation_goes_to_the_ruling_call_instead()
    {
        using var h = await StartLeanAsync();
        int before = h.Model.Requests.Count;
        h.Model.Enqueue(Lean("talk", "You roll a 17 and hear everything."));
        var plain = PlanObject("Rain, lamp-hiss, and the slow knock of a hull against the piles.");
        plain.Remove("cited_ids");
        h.Model.Enqueue(plain.ToJsonString());
        var updates = await h.Text("What can I hear from here?");
        var r = Result(updates);
        Assert.True(r.Ok, r.Error + " " + string.Join(",", r.Rejections));
        Assert.Equal("leadin+ruling", r.Path);
        Assert.Contains(updates, u => u.Kind == TurnUpdateKind.NarrationReset);
        Assert.DoesNotContain("roll a 17", string.Join(" ", r.Narration));
        Assert.Contains("slow knock", string.Join(" ", r.Narration));
        Assert.Equal(0, r.Repairs);
        Assert.Equal(before + 2, h.Model.Requests.Count);
    }

    [Fact]
    public async Task The_lean_calls_own_route_starts_the_ruling_before_the_lead_in_is_finished()
    {
        using var h = await StartLeanAsync(parallel: true);
        var s = h.Session;
        string pc = s.State.PlayerId;
        h.Model.Handler = q => new ModelResponse
        {
            Text = q.Role switch
            {
                "dm_lean" => Lean("ruling", "The ledger lies shut on the bollard, a thumb's width of frost along its spine."),
                "dm_outcome" => Outcome("The page comes away clean."),
                _ => LazyCheck(pc, 5, "low"),
            },
        };
        // Nothing here that the keyword router knows: only the lean call can tell it is an attempt.
        Assert.False(Dm.Core.Director.TurnDirector.LooksLikeAttempt("I ease one page out of the ledger while he is busy."));
        var updates = await h.Text("I ease one page out of the ledger while he is busy.");
        var r = Result(updates);
        Assert.True(r.Ok, r.Error + " " + string.Join(",", r.Rejections));
        Assert.Equal("leadin>ruling", r.Path);
        Assert.Equal("success", r.Outcome);
        // The ruling was asked for while the lead-in was still being written by the lean call.
        Assert.Contains(h.Model.Requests, q => q.Role == "dm_turn" && q.User.Contains("Another narrator is, at this moment", StringComparison.Ordinal));
        int leadAt = updates.FindIndex(u => u.Kind == TurnUpdateKind.Narration && u.Text!.Contains("ledger lies shut"));
        int rollAt = updates.FindIndex(u => u.Kind == TurnUpdateKind.RollResult);
        Assert.True(leadAt >= 0 && rollAt > leadAt, "the lead-in is shown before the dice");
    }

    [Fact]
    public async Task A_ruling_started_on_a_guess_is_dropped_when_the_answer_is_talk()
    {
        using var h = await StartLeanAsync(parallel: true);
        var s = h.Session;
        string pc = s.State.PlayerId;
        h.Model.Delay = TimeSpan.FromMilliseconds(80);
        h.Model.Handler = q => new ModelResponse { Text = q.Role == "dm_lean" ? Lean("talk", "The lamps hiss.") : LazyCheck(pc, 5, "high") };
        int before = h.Model.Requests.Count;
        const string said = "Fine weather for oxen, that is all I am saying.";
        Assert.False(Dm.Core.Director.TurnDirector.LooksLikeAttempt(said));
        var updates = await h.Text(said);
        var r = Result(updates);
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Equal("talk", r.Path);
        Assert.Empty(r.Rejections);
        Assert.Contains(h.Model.Requests.Skip(before), q => q.Role == "dm_turn");
        Assert.DoesNotContain(updates, u => u.Kind is TurnUpdateKind.StakesDraft or TurnUpdateKind.StakesOffered);
        Assert.Null(s.State.Pending.Check);

        // Words that end on a question wait for the lean call.
        int asked = h.Model.Requests.Count;
        Assert.True(Result(await h.Text("Fine weather. What do you make of it, friend?")).Ok);
        Assert.Equal(asked + 1, h.Model.Requests.Count);
    }

    [Fact]
    public async Task An_obvious_attempt_runs_lead_in_and_ruling_side_by_side()
    {
        using var h = await StartLeanAsync(parallel: true);
        var s = h.Session;
        string pc = s.State.PlayerId;
        h.Model.Handler = q => new ModelResponse
        {
            Text = q.Role switch
            {
                "dm_lean" => new JsonObject { ["narration"] = "Your gloves find the iced rail of the gangway." }.ToJsonString(),
                "dm_outcome" => Outcome("You go over the rail in one clean heave."),
                _ => LazyCheck(pc, 5, "low"),
            },
        };
        var updates = await h.Text("I climb over the gangway rail.");
        var r = Result(updates);
        Assert.True(r.Ok, r.Error + " " + string.Join(",", r.Rejections));
        Assert.Equal("leadin|ruling", r.Path);
        Assert.Equal("success", r.Outcome);
        Assert.Contains("iced rail", r.Narration[0]);
        Assert.Contains("clean heave", string.Join(" ", r.Narration));
        // The ruling was not shown the lead-in (it was being written at the same moment) and was told so.
        var ruling = h.Model.Requests.Last(q => q.Role == "dm_turn");
        Assert.Contains("Another narrator", ruling.User);
        Assert.Contains(s.State.Journal, j => j.Text.Contains("iced rail"));
    }

    [Theory]
    [InlineData("I climb the wall.", true)]
    [InlineData("I grab him by the collar and haul him off the bench.", true)]
    [InlineData("Lo agarro del cuello y lo arrastro fuera.", true)]
    [InlineData("Good morning. Who pushed the price up?", false)]
    [InlineData("Could I climb that wall?", false)]
    [InlineData("What do I know about the count?", false)]
    [InlineData("Who is in charge here?", false)]
    [InlineData("I tell him a lie about the audit. \"Hand it over?\"", true)]
    [InlineData("I tell the census-taker, lying, that the river office has already counted this barge.", true)]
    [InlineData("I stare the loudest drover down and tell them to get off the ramp.", true)]
    [InlineData("I try to talk the barge mother into lending me her lamp.", true)]
    [InlineData("Intento convencer a la madre de la barcaza de que me preste su farol.", true)]
    [InlineData("Is the census-taker lying to me?", false)]
    [InlineData("Why did she jump when I came in?", false)]
    [InlineData("What would it take to convince her?", false)]
    public void The_keyword_router_only_calls_attempts_attempts(string text, bool attempt) =>
        Assert.Equal(attempt, Dm.Core.Director.TurnDirector.LooksLikeAttempt(text));
}
