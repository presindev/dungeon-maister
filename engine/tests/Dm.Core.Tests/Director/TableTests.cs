using Dm.Core.Director;
using Dm.Core.Llm;

namespace Dm.Core.Tests.Director;

/// <summary>The DM's kept conversation: what is sent on, what is never remembered, what a save brings back.</summary>
public class TableTests
{
    private const string First = "# Task: talk\ndo this\n\n# Who is here\n- Ana\n\n# Under way\nfire\n\n# RECENT EXCHANGES (verbatim)\n[utt:00001] Ana: hello\n\n=== PLAYER INPUT ===\nhi\n";

    [Fact]
    public void Only_what_changed_is_sent_on()
    {
        var (whole, after) = TurnDirector.Since(new TableMemory(), First);
        Assert.Contains("- Ana", whole);
        Assert.Contains("[utt:00001]", whole);
        after.SessionId = "s1";
        var (more, _) = TurnDirector.Since(after, "# Task: talk\ndo this\n\n# Who is here\n- Ana\n\n# RECENT EXCHANGES (verbatim)\n[utt:00001] Ana: hello\n[utt:00002] Mara: hi\n\n=== PLAYER INPUT ===\nhi\n");
        Assert.DoesNotContain("do this", more);
        Assert.DoesNotContain("- Ana", more);
        Assert.DoesNotContain("[utt:00001]", more);
        Assert.Contains("[utt:00002] Mara: hi", more);
        Assert.Contains("=== PLAYER INPUT ===\nhi", more);            // the same words again are still this turn's words
        Assert.Contains("No longer in force: Under way", more);
    }

    private static (Func<ModelRequest, ModelResponse> Answer, List<ModelRequest> Seen) Seats(params string[] plans)
    {
        var seen = new List<ModelRequest>();
        int n = 0;
        return (r => { seen.Add(r); int i = n++; return new ModelResponse { Text = plans[Math.Min(i, plans.Length - 1)], SessionId = "s" + (i + 1), Usage = new ModelUsage { InputTokens = 1000 } }; }, seen);
    }

    [Fact]
    public async Task Each_turn_forks_from_the_last_accepted_answer_and_a_rejected_one_is_forgotten()
    {
        using var h = await Harness.StartAsync(configure: x => x.Options.Table = true);
        var bad = Harness.Plan("Lord Vantrissimo Quell of Harrowgast nods to you.");
        var (answer, seen) = Seats(Harness.Plan("The rain goes on."), bad, Harness.Plan("The lamps hiss."), Harness.Plan("Nothing stirs."));
        h.Model.Handler = answer;
        await h.Text("I look at the rain.");
        await h.Text("I look at the lamps.");
        await h.Text("I wait.");
        Assert.Null(seen[0].Seat!.ResumeId);
        Assert.Equal("s1", seen[1].Seat!.ResumeId);
        Assert.Equal("s1", seen[2].Seat!.ResumeId);                   // the repair starts from the same place
        Assert.Contains("rejected by the game engine", seen[2].Seat!.User);
        Assert.Equal("s3", seen[3].Seat!.ResumeId);                   // and the rejected answer (s2) is in nobody's past
        Assert.Contains("The lamps hiss.", seen[3].Seat!.User);       // what was told comes back as it was told
        Assert.True(seen[3].Seat!.User.Length < seen[3].Seat!.FreshUser.Length / 2);
        Assert.Equal("s4", h.Reopen().State.Table.SessionId);         // saved with the game
    }

    [Fact]
    public async Task The_opening_is_part_of_the_conversation()
    {
        var (answer, seen) = Seats(Harness.Plan(Harness.OpeningNarration), Harness.Plan("The rain goes on."));
        using var h = await Harness.StartAsync(configure: x => { x.Options.Table = true; x.Model.Handler = answer; }, narrateOpening: false);
        await h.Beats();
        await h.Text("I look at the rain.");
        Assert.Equal("s1", seen[1].Seat!.ResumeId);
    }

    [Fact]
    public async Task A_long_conversation_is_closed_with_a_handoff_and_the_next_begins_from_it()
    {
        using var h = await Harness.StartAsync(configure: x => x.Options.Table = true);
        var seen = new List<ModelRequest>();
        h.Options.CloseAfter = 0;
        h.Model.Handler = r =>
        {
            seen.Add(r);
            string text = r.Role == "dm_closing"
                ? """{"standing":"The party stands in the rain.","things":["the ledger: under her arm"],"people":[{"npc_id":"npc:nobody_at_all","now":"x"}],"hanging":[],"used":["hissing lamps"],"next":"the ferry"}"""
                : Harness.Plan("The rain goes on.");
            return new ModelResponse { Text = text, SessionId = "s" + seen.Count, Usage = new ModelUsage { InputTokens = 1000 } };
        };
        await h.Text("I look at the rain.");
        await Task.Delay(200);
        h.Session.DrainBackground();
        Assert.Null(h.Session.State.Table.SessionId);
        Assert.DoesNotContain("npc:nobody_at_all", h.Session.State.Table.Handoff);
        await h.Text("I wait.");
        var next = seen.Last(r => r.Role != "dm_closing");
        Assert.Null(next.Seat!.ResumeId);
        Assert.Contains("the ledger: under her arm", next.Seat!.User);
        Assert.Contains("# CAMPAIGN BRIEF", next.Seat!.User);
    }

    [Fact]
    public async Task The_DM_looks_things_up_and_only_the_notes_of_a_used_answer_are_kept()
    {
        using var h = await Harness.StartAsync(configure: x => { x.Options.Table = true; x.Options.TableTools = true; });
        using var http = new HttpClient();
        async Task<string> Use(string url, string tool, string arg, string value)
        {
            string body = System.Text.Json.JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments = new Dictionary<string, string> { [arg] = value } } });
            return await (await http.PostAsync(url, new StringContent(body))).Content.ReadAsStringAsync();
        }
        int n = 0;
        string found = "", unknown = "";
        h.Model.Handler = r =>
        {
            n++;
            string url = r.Seat!.ToolsUrl!;
            if (n == 1) Use(url, "write_note", "note", "A note of a refused answer.").Wait();
            if (n == 2)
            {
                found = Use(url, "search_story", "query", "ledger gangway").Result;
                unknown = Use(url, "look_up", "name", "zeppelin").Result;
                Use(url, "write_note", "note", "She counts lies as well as crates.").Wait();
            }
            return new ModelResponse { Text = n == 1 ? Harness.Plan("Lord Vantrissimo Quell of Harrowgast nods to you.") : Harness.Plan("The rain goes on."), SessionId = "s" + n, Usage = new ModelUsage { InputTokens = 1000 } };
        };
        await h.Text("I look at the rain.");
        Assert.Contains("woman with a ledger", found);
        Assert.Contains("Nothing on record is called", unknown);
        Assert.DoesNotContain("A note of a refused answer.", h.Session.State.Table.Notes);
        Assert.Contains("She counts lies as well as crates.", h.Session.State.Table.Notes);
        Assert.Contains("She counts lies", h.Model.Requests.Count > 0 ? string.Join(' ', h.Reopen().State.Table.Notes) : "");
    }

    [Fact]
    public void The_tool_server_speaks_the_protocol()
    {
        using var server = new ToolServer([new ToolSpec("look_up", "d", "name", "n")], (key, tool, arg) => $"{key}/{tool}/{arg}");
        Assert.Contains("\"tools\"", server.Reply("k", """{"jsonrpc":"2.0","id":0,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}"""));
        Assert.Null(server.Reply("k", """{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
        Assert.Contains("inputSchema", server.Reply("k", """{"jsonrpc":"2.0","id":1,"method":"tools/list"}"""));
        Assert.Contains("k/look_up/Ana", server.Reply("k", """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"look_up","arguments":{"name":"Ana"}}}"""));
        Assert.Contains("-32601", server.Reply("k", """{"jsonrpc":"2.0","id":3,"method":"resources/list"}"""));
        Assert.StartsWith("http://127.0.0.1:", server.Url("k"));
    }

    [Fact]
    public async Task Between_turns_the_DM_prepares_and_its_next_answer_sees_it_but_never_continues_from_it()
    {
        using var h = await Harness.StartAsync(configure: x => { x.Options.Table = true; x.Options.TableTools = true; });
        var seen = new List<ModelRequest>();
        h.Model.Handler = r =>
        {
            int n; lock (seen) { seen.Add(r); n = seen.Count; }
            string text = r.Role == "dm_prepare" ? """{"true_now":["The ledger is under her arm."],"bring_back":[],"worn_out":["hissing lamps"],"ready":["The ferry leaves early."],"guarded":[]}""" : Harness.Plan("The rain goes on.");
            return new ModelResponse { Text = text, SessionId = (r.Role == "dm_prepare" ? "p" : "s") + n, Usage = new ModelUsage { InputTokens = 1000 } };
        };
        await h.Text("I look at the rain.");
        await h.Session.ReadingPauseAsync(TimeSpan.FromSeconds(5));
        await h.Text("I wait.");
        var next = seen.Last(r => r.Role != "dm_prepare");
        Assert.Single(seen, r => r.Role == "dm_prepare");             // not again after every turn
        Assert.StartsWith("s", next.Seat!.ResumeId);
        Assert.Contains("The ferry leaves early.", next.Seat!.User);
        Assert.Contains("Worn out; do not show again", next.Seat!.User);
        Assert.DoesNotContain(h.Session.State.Journal, j => j.Text.Contains("ferry leaves early"));   // the player never sees it
    }

    [Fact]
    public async Task A_secret_is_not_given_for_the_asking_until_clues_point_to_it()
    {
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        var secret = story.Bible.Secrets.First(s => s.Importance >= 2 && story.Bible.Clues.Count(c => c.Reveals == s.Id) >= 2);
        var plan = new TurnPlan { Resolution = "none", Narration = "She tells you.", Proposals = { new() { Kind = Dm.Core.Story.Memory.ProposalKinds.RevealSecret, SecretId = secret.Id, Quote = "She tells you." } } };
        List<string> Codes() { var found = new PlanProblems(); PlanValidator.SecretProblems(h.Session, plan, found); return found.Codes.ToList(); }
        Assert.Contains("SECRET_UNEARNED", Codes());
        // Nor does shouldering somebody aside make them confess; pressing them may.
        string knower = story.Scene.Present.First(id => id.StartsWith("npc:"));
        story.Trackers.Secret(secret.Id)!.KnownBy.Add(knower);
        var shove = new TurnPlan { Resolution = "check", Check = new CheckPlan { Ability = "str", Skill = "athletics", OnSuccess = new() { Proposals = { plan.Proposals[0] } } } };
        List<string> Shoved() { var found = new PlanProblems(); PlanValidator.SecretProblems(h.Session, shove, found); return found.Codes.ToList(); }
        Assert.Contains("SECRET_UNEARNED", Shoved());
        (shove.Check!.Ability, shove.Check.Skill) = ("cha", "persuasion");
        Assert.DoesNotContain("SECRET_UNEARNED", Shoved());
        story.Trackers.Secret(secret.Id)!.CluesPlanted.AddRange(story.Bible.Clues.Where(c => c.Reveals == secret.Id).Take(2).Select(_ => new Dm.Core.Story.Memory.PlantedClue()));
        Assert.DoesNotContain("SECRET_UNEARNED", Codes());
    }

    [Fact]
    public void Only_old_files_of_the_tables_own_folder_are_swept()
    {
        string root = Directory.CreateTempSubdirectory("dm-sweep-").FullName, ours = Path.Combine(root, "x-dungeon-maister-table-cwd"), other = Path.Combine(root, "somebody-else");
        foreach (string dir in new[] { ours, other })
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "old.jsonl"), ""); File.SetLastWriteTimeUtc(Path.Combine(dir, "old.jsonl"), DateTime.UtcNow.AddDays(-9));
            File.WriteAllText(Path.Combine(dir, "new.jsonl"), "");
        }
        Assert.Equal(1, ClaudeCliModel.SweepConversations(ours, DateTime.UtcNow.AddDays(-3)));
        Assert.Equal(0, ClaudeCliModel.SweepConversations(other, DateTime.UtcNow.AddDays(-3)));
        Assert.True(File.Exists(Path.Combine(ours, "new.jsonl")) && File.Exists(Path.Combine(other, "old.jsonl")));
        Directory.Delete(root, true);
    }

    [Fact]
    public void Off_by_default_and_the_command_line_says_which_conversation()
    {
        var plain = new ModelRequest { User = "u" };
        Assert.Contains("--no-session-persistence", ClaudeCliModel.BuildArguments(plain, "sonnet", null, "f"));
        var seated = ClaudeCliModel.BuildArguments(plain with { JsonSchema = "{}", Seat = new TableSeat("abc", "s", "more", "all") }, "sonnet", null, "f");
        Assert.Equal(["--resume", "abc", "--fork-session"], seated.SkipWhile(a => a != "--resume").Take(3));
        Assert.DoesNotContain("--no-session-persistence", seated);
        Assert.DoesNotContain("--json-schema", seated);
    }
}
