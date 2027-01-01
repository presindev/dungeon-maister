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
        void Won(int id) => s.State.Rulings.Add(new Dm.Core.Campaign.RulingRecord { Id = id, Resolution = "check", Outcome = "success", Consequence = "One knot is looser.", SceneId = s.State.Story.Scene.SceneId, WorldMinutes = s.State.WorldMinutes });
        Won(901);
        Assert.DoesNotContain("it has held long enough", s.PreviewPrompt("I work at the knots."));
        Won(902);
        Assert.Contains("The last 2 rolls here were all won", s.PreviewPrompt("I work at the knots."));
    }
}
