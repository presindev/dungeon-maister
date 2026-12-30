using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Rules;
using Xunit;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>Spells and class features between fights: from the sheet, and through the DM.</summary>
public class MagicOutsideCombatTests
{
    private const string Hero = "pc:mara_voss";

    private static async Task<(Harness H, Creature C)> Start(string cls)
    {
        var h = await StartAsync(cls);
        return (h, h.Session.State.Creatures[Hero]);
    }

    [Fact]
    public async Task A_cleric_heals_between_fights_and_pays_the_slot()
    {
        var (h, c) = await Start("cleric");
        using var _ = h;
        Assert.Equal($"{c.Name} is not hurt.", h.Session.CastSpell(Hero, "cure_wounds", new[] { Hero }).Error);
        int slots = c.SlotsLeft(1);
        c.Hp = 1;
        var o = h.Session.CastSpell(Hero, "cure_wounds", new[] { Hero });
        Assert.True(o.Ok, o.Error);
        Assert.True(c.Hp > 1);
        Assert.Equal(slots - 1, c.SlotsLeft(1));
        Assert.Contains(o.Events, e => e.Type == RuleEvents.SpellCast);
        using var again = h.Reopen();
        Assert.Equal(slots - 1, again.State.Creatures[Hero].SlotsLeft(1));
    }

    [Fact]
    public async Task A_spell_that_is_a_matter_for_the_story_goes_to_the_DM_and_costs_nothing_yet()
    {
        var (h, c) = await Start("wizard");
        using var _ = h;
        c.PreparedSpells.Add("detect_magic");
        int slots = c.SlotsLeft(1);
        var o = h.Session.CastSpell(Hero, "detect_magic", ritual: true);
        Assert.True(o.Ok, o.Error);
        Assert.Equal("I cast Detect Magic as a ritual.", o.Escalate);
        Assert.Equal(slots, c.SlotsLeft(1));
    }

    [Fact]
    public async Task Without_slots_the_sheet_says_so()
    {
        var (h, c) = await Start("cleric");
        using var _ = h;
        c.Hp = 1;
        c.Resources[Creature.SlotKey(1)].Current = 0;
        Assert.False(h.Session.CastSpell(Hero, "cure_wounds", new[] { Hero }).Ok);
        Assert.NotNull(h.Session.PowersOf(Hero).Single(p => p.Id == "cure_wounds").Problem);
        Assert.Equal(1, c.Hp);
    }

    [Fact]
    public async Task Features_work_outside_combat()
    {
        var (h, c) = await Start("fighter");
        using var _ = h;
        Assert.False(h.Session.UseFeature(Hero, "second_wind").Ok);
        c.Hp = 1;
        int uses = c.ResourceLeft("second_wind");
        Assert.True(h.Session.UseFeature(Hero, "second_wind").Ok);
        Assert.True(c.Hp > 1);
        Assert.Equal(uses - 1, c.ResourceLeft("second_wind"));
        Assert.False(h.Session.UseFeature(Hero, "action_surge").Ok);
    }

    [Fact]
    public async Task A_paladin_lays_on_hands_between_fights()
    {
        var (h, c) = await Start("paladin");
        using var _ = h;
        c.Hp = c.MaxHp - 3;
        Assert.True(h.Session.UseFeature(Hero, "lay_on_hands", Hero).Ok);
        Assert.Equal(c.MaxHp, c.Hp);
        Assert.Equal(2, c.ResourceLeft("lay_on_hands"));
    }

    [Fact]
    public async Task A_spell_promised_only_if_needed_is_left_to_the_DM()
    {
        var (h, c) = await Start("cleric");
        using var _ = h;
        c.PreparedSpells.Add("cure_wounds");
        int slots = c.SlotsLeft(1);
        h.Model.Enqueue(PlanObject("The palms are red, the skin is whole.", "auto_success", "attempt", Hero).ToJsonString());
        Assert.True(Result(await h.Text("I look at the hands. If the rope tore them, I cast Cure Wounds.")).Ok);
        Assert.DoesNotContain(h.Model.Requests, r => r.User.Contains("SPELL_NOT_CAST"));
        Assert.Equal(slots, c.SlotsLeft(1));
    }

    [Fact]
    public async Task Typed_magic_reaches_the_engine_through_the_DM()
    {
        var (h, c) = await Start("wizard");
        using var _ = h;
        c.PreparedSpells.Add("detect_magic");
        int slots = c.SlotsLeft(1);
        long before = h.Session.State.WorldMinutes;
        // First answer tells the spell without casting it: sent back.
        h.Model.Enqueue(PlanObject("Threads of pale light gather over the gangway and fade.", "auto_success", "attempt", Hero).ToJsonString());
        var plan = PlanObject("Threads of pale light gather over the gangway and fade.", "auto_success", "attempt", Hero);
        plan["effects"] = new JsonArray(Effect("cast_spell", ("spell_id", "detect_magic"), ("ritual", true)));
        h.Model.Enqueue(plan.ToJsonString());
        var updates = await h.Text("I cast Detect Magic as a ritual and look around the moorings.");
        Assert.True(Result(updates).Ok);
        Assert.Contains(h.Model.Requests, r => r.User.Contains("can cast Detect Magic [detect_magic] now"));
        Assert.Contains(h.Model.Requests, r => r.User.Contains("SPELL_NOT_CAST"));
        Assert.Equal(slots, c.SlotsLeft(1));
        Assert.True(h.Session.State.WorldMinutes >= before + 10);
        Assert.Equal("detect_magic", c.Concentration?.Key);
        Assert.Contains(c.Effects, e => e.Key == "detect_magic" && e.RoundsLeft == 100);
        Assert.True(h.Session.Wait(20).Ok);
        Assert.DoesNotContain(c.Effects, e => e.Key == "detect_magic");
        Assert.Null(c.Concentration);
    }

    [Fact]
    public async Task What_a_turn_leaves_behind_outlives_the_time_the_turn_took()
    {
        var (h, c) = await Start("wizard");
        using var _ = h;
        c.PreparedSpells.Add("detect_magic");
        long before = h.Session.State.WorldMinutes;
        var plan = PlanObject("Ten quiet minutes, and the gangway begins to glimmer.", "auto_success", "attempt", Hero);
        plan["effects"] = new JsonArray(Effect("cast_spell", ("spell_id", "detect_magic"), ("ritual", true)), Effect("condition", ("target_ids", new JsonArray(Hero)), ("condition", "restrained"), ("duration_rounds", 10)));
        plan["time_minutes"] = 10;   // the ritual's own ten minutes, not ten more
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Result(await h.Text("I cast Detect Magic as a ritual with one foot in the mooring rope.")).Ok);
        Assert.Equal(before + 10, h.Session.State.WorldMinutes);
        Assert.Contains(c.Effects, e => e.Key == "detect_magic");

        plan = PlanObject("The rope draws tight.", "auto_success", "attempt", Hero);
        plan["effects"] = new JsonArray(Effect("condition", ("target_ids", new JsonArray(Hero)), ("condition", "restrained"), ("duration_rounds", 10)));
        plan["time_minutes"] = 5;
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Result(await h.Text("I pull at the rope for a while.")).Ok);
        Assert.Contains(c.Effects, e => e.Condition == "restrained");
    }

    [Fact]
    public async Task The_prompt_says_when_nobody_can_cast_the_spell()
    {
        var (h, _) = await Start("fighter");
        using var __ = h;
        h.Model.Enqueue(PlanObject("The words are only words. The rain goes on.", "impossible", "attempt", Hero).ToJsonString());
        Assert.True(Result(await h.Text("I cast Fireball at the ledger.")).Ok);
        Assert.Contains(h.Model.Requests, r => r.User.Contains("nobody in the party can cast Fireball"));
    }

    [Fact]
    public async Task A_harmful_spell_on_a_person_is_a_fight_not_an_effect()
    {
        var (h, c) = await Start("wizard");
        using var _ = h;
        string npc = h.Session.State.Story.Bible.Opening.PresentNpcIds[0];
        var scope = new Dm.Core.Director.EffectScope { ActorId = Hero };
        var bolt = new Dm.Core.Director.DmEffect { Type = "cast_spell", SpellId = "fire_bolt", TargetIds = { npc } };
        c.Cantrips.Add("fire_bolt");
        Assert.Contains(Dm.Core.Director.EffectOps.Validate(h.Session, new[] { bolt }, scope), p => p.Contains("SPELL_ON_SOMEONE"));
        bolt.TargetIds.Clear();
        Assert.Empty(Dm.Core.Director.EffectOps.Validate(h.Session, new[] { bolt }, scope));
        var ghost = new Dm.Core.Director.DmEffect { Type = "cast_spell", SpellId = "cure_wounds", TargetIds = { npc } };
        Assert.Contains(Dm.Core.Director.EffectOps.Validate(h.Session, new[] { ghost }, scope), p => p.Contains("SPELL_ILLEGAL"));
    }

    [Fact]
    public async Task A_healer_can_treat_a_willing_stranger()
    {
        var (h, c) = await Start("cleric");
        using var _ = h;
        string npc = h.Session.State.Story.Bible.Opening.PresentNpcIds[0];
        var hurt = h.Session.State.Creatures[npc];
        hurt.Hp = 1;
        var plan = PlanObject("The colour comes back into the ledger-keeper's face.", "auto_success", "attempt", Hero);
        plan["effects"] = new JsonArray(Effect("cast_spell", ("spell_id", "cure_wounds"), ("target_ids", Ids(npc))));
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Result(await h.Text("I cast Cure Wounds on her.")).Ok);
        Assert.True(hurt.Hp > 1);
    }

    [Theory]
    [InlineData("I light the lantern and sleep by the door", 0)]
    [InlineData("I cast light on my staff", 1)]
    [InlineData("I cast Mass Healing Word", 1)]
    [InlineData("could healing word wake her?", 1)]
    public async Task Only_real_mentions_of_a_spell_count(string text, int expected)
    {
        var (h, _) = await Start("cleric");
        using var __ = h;
        Assert.Equal(expected, h.Session.PowerNotesFor(text).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public async Task A_lone_bard_inspires_a_friend_in_the_scene_through_the_DM()
    {
        var (h, c) = await Start("bard");
        using var _ = h;
        Assert.DoesNotContain(h.Session.PowersOf(Hero), p => p.Id == "bardic_inspiration");   // nobody in the party to offer on the sheet
        var npc = h.Session.State.Creatures.Values.First(x => x.Id.StartsWith("npc:") && !x.Dead && x.LocationId == c.LocationId);
        int uses = c.ResourceLeft("bardic_inspiration");
        var plan = PlanObject("The tune puts iron in their back.", "auto_success", "attempt", Hero);
        plan["effects"] = new JsonArray(Effect("use_feature", ("feature_id", "bardic_inspiration"), ("target_ids", new JsonArray(npc.Id))));
        h.Model.Enqueue(plan.ToJsonString());
        Assert.True(Result(await h.Text("I play them something brave: Bardic Inspiration.")).Ok);
        Assert.NotNull(Inspiration.Held(h.Session.State.Creatures[npc.Id]));
        Assert.Equal(uses - 1, h.Session.State.Creatures[Hero].ResourceLeft("bardic_inspiration"));
    }

    [Fact]
    public async Task Somebody_brought_in_wounded_can_really_be_healed()
    {
        var (h, _) = await Start("cleric");
        using var __ = h;
        var plan = PlanObject("A drover is carried in, grey with lost blood.", "auto_success", "attempt", Hero);
        plan["effects"] = new JsonArray(Effect("spawn_creature", ("new_id", "new:hurt_drover"), ("stat_block", "commoner"), ("role", "drover"), ("state", "badly_hurt")));
        h.Model.Enqueue(plan.ToJsonString());
        var before = h.Session.State.Creatures.Keys.ToHashSet();
        Assert.True(Result(await h.Text("I look who is at the door.")).Ok);
        var hurt = h.Session.State.Creatures.Values.Single(x => !before.Contains(x.Id));
        Assert.Equal(1, hurt.Hp);
        Assert.True(hurt.MaxHp > 1);
        var heal = PlanObject("The bleeding stops.", "auto_success", "attempt", Hero);
        heal["effects"] = new JsonArray(Effect("cast_spell", ("spell_id", "cure_wounds"), ("target_ids", Ids(hurt.Id))));
        h.Model.Enqueue(heal.ToJsonString());
        Assert.True(Result(await h.Text("I cast Cure Wounds on the drover.")).Ok);
        Assert.Equal(hurt.MaxHp, hurt.Hp);
    }
}
