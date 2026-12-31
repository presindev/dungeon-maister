using Dm.Core.Campaign;
using Dm.Core.Director;
using Xunit;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

public class CombatOrderTests
{
    private const string Hero = "pc:mara_voss";
    private static readonly CombatOrder.Foe[] Foes = { new("npc:cutter", "the old cutter", 10), new("mon:rat", "Giant Rat", 5) };
    private static readonly CombatOrder.Arm[] Arms = { new("greatsword", "Greatsword", false, true), new("flail", "Flail", false, false), new("shortbow", "Shortbow", true, false) };
    private static CombatOrder? Read(string text) => CombatOrder.Read(text, Foes, Arms, new[] { "Gillilda Barrelward" });

    [Theory]
    [InlineData("I hit the old cutter again with my fist.", "npc:cutter", null, "damage")]
    [InlineData("I attack the rat!", "mon:rat", "greatsword", "damage")]
    [InlineData("I swing my flail at the old cutter's", null, null, null)]
    [InlineData("I swing my flail at the old cutter as hard as I can", "npc:cutter", "flail", "damage")]
    [InlineData("Ataco a la rat con la espada", "mon:rat", "greatsword", "damage")]
    [InlineData("Le doy un puñetazo en la cara", "mon:rat", null, "damage")]
    [InlineData("I shoot the cutter with my bow", "npc:cutter", "shortbow", "damage")]
    [InlineData("I shoot the cutter", "npc:cutter", "shortbow", "damage")]
    [InlineData("I shove the cutter to the ground", "npc:cutter", null, "shove_prone")]
    [InlineData("I grapple the rat", "mon:rat", null, "grapple")]
    [InlineData("I swing at whoever is closest", "mon:rat", "greatsword", "damage")]
    // More than a blow, or no blow at all: the DM's.
    [InlineData("I kick sand in the rat's eyes", null, null, null)]
    [InlineData("I kick over the brazier", null, null, null)]
    [InlineData("I kick it again.", null, null, null)]
    [InlineData("I hit the rope with my greatsword", null, null, null)]
    [InlineData("Can I hit the rat from here?", null, null, null)]
    [InlineData("I threaten to hit the cutter", null, null, null)]
    [InlineData("I hit Gillilda with my fist", null, null, null)]
    [InlineData("Enough! I yield.", null, null, null)]
    [InlineData("I shove the table over and swing at whoever is closest", null, null, null)]
    public void Plain_blows_are_read_and_the_rest_is_left_to_the_dm(string text, string? target, string? weapon, string? option)
    {
        var o = Read(text);
        if (option is null) { Assert.Null(o); return; }
        Assert.NotNull(o);
        Assert.Equal((target, weapon, option), (o.TargetId, o.WeaponId, o.Option));
    }

    [Fact]
    public void Her_is_whoever_was_last_spoken_of()
    {
        string? last = CombatOrder.LastNamed(new[] { "I end my turn.", "I punch the old cutter in the face." }, Foes);
        Assert.Equal("npc:cutter", last);
        Assert.Equal("npc:cutter", CombatOrder.Read("I punch her again.", Foes, Arms, Array.Empty<string>(), last)!.TargetId);
        Assert.Equal("mon:rat", CombatOrder.Read("I punch the nearest one again.", Foes, Arms, Array.Empty<string>(), last)!.TargetId);
        Assert.Equal("mon:rat", CombatOrder.Read("I attack the rat.", Foes, Arms, Array.Empty<string>(), last)!.TargetId);
    }

    [Fact]
    public void Every_kind_of_event_comes_once_before_any_comes_again()
    {
        foreach (string seed in new[] { "wow-001", "wow-002", "another" })
        {
            var eight = Enumerable.Range(0, 8).Select(i => TurnDirector.StirKind(seed, i)).ToList();
            Assert.Equal(8, eight.Distinct().Count());
            Assert.Equal(eight[0], TurnDirector.StirKind(seed, 8));
        }
        Assert.True(Enumerable.Range(0, 12).Select(i => TurnDirector.StirKind("seed" + i, 0)).Distinct().Count() > 2);
    }

    private static readonly CombatOrder.Spell[] Spells =
    {
        new("fire_bolt", new[] { "Fire Bolt", "Descarga de fuego" }, "foe"), new("magic_missile", new[] { "Magic Missile", "Proyectil mágico" }, "foe", 3, true),
        new("cure_wounds", new[] { "Cure Wounds", "Curar heridas" }, "friend"), new("bless", new[] { "Bless", "Bendición" }, "friend", 3),
        new("burning_hands", new[] { "Burning Hands", "Manos ardientes" }, "area"), new("sleep", new[] { "Sleep", "Dormir" }, "area"), new("light", new[] { "Light", "Luz" }, "point"),
    };
    private static readonly CombatOrder.Friend[] Friends = { new("pc:me", "Bram Oster", true), new("npc:ilse", "Ilse Varga") };
    private static readonly CombatOrder.Potion[] Potions = { new("potion_of_healing", new[] { "Potion of Healing", "Poción de curación" }) };
    private static CombatOrder? Other(string text) => CombatOrder.ReadOther(text, Foes, Friends, Spells, Potions, new[] { "Gillilda Barrelward" });

    [Theory]
    [InlineData("I cast fire bolt at the rat.", "fire_bolt", "mon:rat")]
    [InlineData("Lanzo descarga de fuego contra la rata", null, null)]
    [InlineData("I cast magic missile at the old cutter", "magic_missile", "npc:cutter,npc:cutter,npc:cutter")]
    [InlineData("I cast cure wounds on Ilse", "cure_wounds", "npc:ilse")]
    [InlineData("I cast cure wounds on myself", "cure_wounds", "pc:me")]
    [InlineData("I cast cure wounds", null, null)]
    [InlineData("I cast cure wounds on the rat", null, null)]
    [InlineData("Bless all of us", null, null)]
    [InlineData("I cast burning hands on the rat", "burning_hands", "mon:rat")]
    [InlineData("I hit the rat with my light hammer", null, null)]
    [InlineData("I cast fire bolt at Gillilda", null, null)]
    [InlineData("I cast fire bolt at the rope above the rat", null, null)]
    [InlineData("Should I cast fire bolt at the rat?", null, null)]
    public void Plain_spells_are_read_and_the_rest_left_alone(string text, string? spell, string? targets)
    {
        var o = Other(text);
        Assert.Equal(spell, o?.SpellId);
        if (targets is not null) Assert.Equal(targets, string.Join(',', o!.TargetIds));
    }

    [Fact]
    public void Slots_potions_and_steps_are_read_too()
    {
        Assert.Equal(2, Other("I cast magic missile at level 2 at the rat")!.Slot);
        Assert.Equal(2, Other("I cast magic missile at the rat with a 2nd-level slot")!.Slot);
        Assert.Equal("potion_of_healing", Other("I drink my healing potion")!.ItemId);
        Assert.Equal("potion_of_healing", Other("Bebo una poción de curación")!.ItemId);
        Assert.Equal("mon:rat", Other("I move up to the rat")!.TargetId);
        Assert.Null(Other("I walk to the door"));
        Assert.Equal("dash", Other("I dash")!.Kind);
        Assert.Equal("disengage", Other("I disengage.")!.Kind);
    }

    [Theory]
    [InlineData("wizard", "I cast magic missile at the rat")]
    [InlineData("wizard", "I cast fire bolt at the rat")]
    [InlineData("cleric", "I cast cure wounds on myself")]
    [InlineData("cleric", "I cast sacred flame at the rat")]
    public async Task Typed_spells_are_cast_by_the_rules(string cls, string words)
    {
        using var h = await StartAsync(cls);
        var s = h.Session;
        var plan = PlanObject("Something grey comes out from under the sledge, teeth first.", "none");
        var effects = (System.Text.Json.Nodes.JsonArray)plan["effects"]!;
        effects.Add(Effect("spawn_creature", ("new_id", "new:rat"), ("stat_block", "giant_rat"), ("where", "near:" + Hero), ("attitude", "hostile")));
        effects.Add(Effect("start_encounter", ("hostile_ids", Ids("new:rat")), ("tactics", "aggressive")));
        h.Model.Enqueue(plan.ToJsonString());
        await h.Text("I look under the sledge.");
        for (int i = 0; i < 5 && s.View().Combat?.Reaction is not null; i++) s.AnswerReaction(false);
        Assert.Equal(GameMode.Combat, s.Mode);
        if (cls == "cleric") s.State.Creatures[Hero].Hp = 1;
        int asked = h.Model.Requests.Count;
        var r = Result(await h.Text(words));
        Assert.Equal("order", r.Path);
        Assert.True(r.Events.Any(e => e.Type == "spell.cast"), string.Join(" | ", r.Narration) + " :: " + string.Join(",", r.Events.Select(e => e.Type)));
        Assert.DoesNotContain(h.Model.Requests.Skip(asked), q => q.User.Contains("combat_turn"));
    }

    [Fact]
    public async Task A_typed_blast_that_would_catch_a_bystander_is_not_cast()
    {
        using var h = await StartAsync("wizard");
        var s = h.Session;
        var me = s.State.Creatures[Hero];
        if (!me.PreparedSpells.Contains("burning_hands")) me.PreparedSpells.Add("burning_hands");
        var plan = PlanObject("Something grey comes out from under the sledge, and a carter stumbles after it.", "none");
        var effects = (System.Text.Json.Nodes.JsonArray)plan["effects"]!;
        effects.Add(Effect("spawn_creature", ("new_id", "new:rat"), ("stat_block", "giant_rat"), ("where", "near:" + Hero), ("attitude", "hostile")));
        effects.Add(Effect("spawn_creature", ("new_id", "new:carter"), ("stat_block", "commoner"), ("where", "near:" + Hero), ("attitude", "indifferent")));
        effects.Add(Effect("start_encounter", ("hostile_ids", Ids("new:rat")), ("tactics", "aggressive")));
        h.Model.Enqueue(plan.ToJsonString());
        await h.Text("I look under the sledge.");
        for (int i = 0; i < 5 && s.View().Combat?.Reaction is not null; i++) s.AnswerReaction(false);
        Assert.Equal(GameMode.Combat, s.Mode);
        var rat = s.State.Creatures.Values.First(c => c.Attitude == Dm.Core.Rules.Attitude.Hostile);
        var carter = s.State.Creatures.Values.First(c => c.Id.StartsWith("npc:commoner", StringComparison.Ordinal));
        carter.Pos = rat.Pos;   // in the very middle of it
        int slots = me.SlotsLeft(1);
        var r = Result(await h.Text("I cast burning hands on the rat"));
        Assert.Equal("order", r.Path);
        Assert.Contains(carter.Name, string.Join(' ', r.Narration));
        Assert.Equal(slots, me.SlotsLeft(1));
        Assert.DoesNotContain(r.Events, e => e.Type == "spell.cast");
    }

    [Fact]
    public void Nameless_people_are_not_called_after_the_rule_book()
    {
        var used = new HashSet<string>();
        for (int i = 0; i < 14; i++)
        {
            string n = Dm.Core.Campaign.PlainNames.For("bandit", "Bandit", "en", "seed", "npc:bandit_" + i, used.Contains);
            Assert.True(used.Add(n));
            Assert.StartsWith("the ", n);
        }
        Assert.Equal(Dm.Core.Campaign.PlainNames.For("tough", "Tough", "en", "s", "npc:1", _ => false), Dm.Core.Campaign.PlainNames.For("tough", "Tough", "en", "s", "npc:1", _ => false));
        Assert.StartsWith("el matón ", Dm.Core.Campaign.PlainNames.For("tough", "Matón", "es", "s", "npc:1", _ => false));
        // Two bandits side by side: the one that is named is the one that is hit.
        var foes = new CombatOrder.Foe[] { new("b1", "the hoarse bandit", 5), new("b2", "the jumpy bandit", 10) };
        Assert.Equal("b2", CombatOrder.Read("I attack the jumpy bandit", foes, Arms, Array.Empty<string>())!.TargetId);
    }

    [Fact]
    public void Turns_can_be_ended_in_words_and_mercy_is_heard()
    {
        Assert.Equal("end", Read("I end my turn.")!.Kind);
        Assert.Equal("end", Read("Termino mi turno")!.Kind);
        Assert.Equal("dodge", Read("I dodge")!.Kind);
        Assert.True(Read("I hit the rat with the flat of my blade")!.KnockOut);
        Assert.False(Read("I hit the rat")!.KnockOut);
        Assert.True(Read("I punch the old cutter")!.KnockOut);
        Assert.False(Read("I punch the old cutter to death")!.KnockOut);
    }

    [Fact]
    public async Task Typed_blows_are_struck_by_the_rules_without_asking_the_model()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var plan = PlanObject("Something grey comes out from under the sledge, teeth first.", "none");
        var effects = (System.Text.Json.Nodes.JsonArray)plan["effects"]!;
        effects.Add(Effect("spawn_creature", ("new_id", "new:rat"), ("stat_block", "giant_rat"), ("where", "near:" + Hero), ("attitude", "hostile")));
        effects.Add(Effect("start_encounter", ("hostile_ids", Ids("new:rat")), ("tactics", "aggressive")));
        h.Model.Enqueue(plan.ToJsonString());
        await h.Text("I look under the sledge.");
        Assert.Equal(GameMode.Combat, s.Mode);
        int asked = h.Model.Requests.Count, rolls = 0;
        for (int i = 0; i < 60 && s.Mode == GameMode.Combat; i++)
        {
            if (s.View().Combat!.Reaction is not null) { s.AnswerReaction(false); continue; }
            var r = Result(await h.Text(i % 2 == 0 ? "I attack the rat" : "I end my turn"));
            Assert.Equal("order", r.Path);
            rolls += r.Events.Count(e => e.Type == "attack.rolled");
        }
        Assert.NotEqual(GameMode.Combat, s.Mode);
        Assert.True(rolls > 0);
        Assert.DoesNotContain(h.Model.Requests.Skip(asked), q => q.User.Contains("combat_turn"));
    }

    private static readonly CombatOrder.Arm[] Armed = { new("greataxe", "Greataxe", false, true), new("dagger", "Dagger", false, false) };

    [Theory]
    [InlineData("Fine, cutter, you asked for it. I strike, knife first, and I'm not stopping for your tears.", null, "npc:cutter", "dagger")]
    [InlineData("Yes, I really mean it.", "I draw my knife and I stab the old cutter.", "npc:cutter", "dagger")]
    [InlineData("I strike the rat down where it stands.", null, "mon:rat", "greataxe")]
    [InlineData("I punch the cutter in the mouth, whatever it costs.", null, "npc:cutter", null)]
    [InlineData("I attack the cutter with my bare hands.", null, "npc:cutter", null)]
    [InlineData("I kick the barrels over and attack whatever is hiding there!", null, "mon:rat", "greataxe")]
    public void The_blow_that_began_the_fight_keeps_its_target_and_its_weapon(string said, string? before, string target, string? weapon)
    {
        var o = CombatOrder.Declared(new[] { said, before }, Foes, Armed);
        Assert.Equal((target, weapon), (o!.TargetId, o.WeaponId));
    }

    [Fact]
    public void No_blow_was_declared() => Assert.Null(CombatOrder.Declared(new[] { "Yes, I go through with it.", "I tip the lamp into the hay." }, Foes, Armed));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_confirmed_blow_is_struck_as_the_fight_begins_when_nobody_is_quicker(bool quick)
    {
        using var h = await StartAsync();
        var s = h.Session;
        var foe = s.State.Creatures.Values.First(c => !c.Dead && c.LocationId == s.State.CurrentLocationId && s.State.Party.All(p => p.Id != c.Id));
        s.State.Player.Abilities.Dex = quick ? 30 : 1;
        foe.Abilities.Dex = quick ? 1 : 30;
        s.State.Player.Hp = s.State.Player.MaxHp = 200;
        foe.Hp = foe.MaxHp = 200;
        var plan = PlanObject("You step in with the blade up.", "none");
        ((System.Text.Json.Nodes.JsonArray)plan["effects"]!).Add(Effect("start_encounter", ("hostile_ids", Ids(foe.Id)), ("tactics", "defensive")));
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text($"I strike {foe.Name} with my greatsword. There is no going back and I know what it means."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Equal(GameMode.Combat, s.Mode);
        Assert.Equal(quick, r.Events.Any(e => e.Type == "attack.rolled" && e.ActorId == Hero));
        Assert.Equal(quick, s.View().Combat!.ActionUsed);
    }
}
