using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Ai;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Tests.Rules;

/// <summary>The Druid, levels 1–5, Wild Shape and the Circle of the Land (SRD 5.2.1 pp.41–46).</summary>
public class DruidTests
{
    private static Creature Druid(int level) => Kit.Pc("druid", "human", level, "d").At(5, 5);

    private static Creature Foe(string id = "f", int x = 6, int hp = 300, int ac = 1)
    {
        var f = Kit.Mon("ogre", id).At(x, 5);
        f.MaxHp = f.Hp = hp; f.FixedAc = ac;
        return f;
    }

    private static CombatCommand Use(string action, string? target = null, string feature = "wild_shape") =>
        new() { Type = CommandType.UseFeature, ActorId = "d", FeatureId = feature, ActionId = action, TargetId = target };

    [Fact]
    public void ADruid_IsBuilt_WithItsLandAndItsShapes()
    {
        var one = Druid(1);
        Assert.Contains("speak_with_animals", one.AlwaysPrepared);
        Assert.Equal(5, one.Cantrips.Count);   // two, the Magician's and the Sage's two
        Assert.Equal(4, one.PreparedSpells.Count);
        var five = Druid(5);
        Assert.Equal(2, five.ResourceLeft("wild_shape"));
        Assert.Contains("land_temperate", five.Features);
        Assert.Contains("land_temperate_5", five.Features);
        foreach (var s in new[] { "misty_step", "sleep", "lightning_bolt" }) Assert.Contains(s, five.AlwaysPrepared);
        Assert.Contains("shocking_grasp", five.Cantrips);
        Assert.Equal(9, five.PreparedSpells.Count);
        Assert.Equal(7, five.Cantrips.Count);  // three, the Magician's, the Sage's two and the land's
    }

    [Fact]
    public void TheWolf_HasTheWolfsBody_AndTheDruidsMind_AndGivesItAllBack()
    {
        var d = Druid(3);
        int hp = d.Hp;
        var ctx = Kit.Ctx(3, d, Foe());
        Kit.Fight(ctx, "d", "f");
        string before = Json.Serialize(d);
        Kit.Do(ctx, Use("shape_wolf"));
        Assert.Equal("wolf", d.Form!.TemplateId);
        Assert.Equal((14, 15, 12), (d.Abilities.Str, d.Abilities.Dex, d.Abilities.Con));
        Assert.Equal(12, Stats.ArmorClass(Kit.Rules, d));
        Assert.Equal(40, Stats.Speed(Kit.Rules, d));
        Assert.Equal((hp, 3), (d.Hp, d.TempHp));
        Assert.True(d.HasFeature("pack_tactics"));
        Assert.True(d.Mod(Ability.Wis) >= 2);
        var legal = CombatEngine.GetLegalActions(ctx, "d");
        Assert.Contains(legal, a => a.ActionId == "bite");
        Assert.DoesNotContain(legal, a => a.WeaponId is not null || a.Type is CommandType.Magic or CommandType.Utilize);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "d", TargetId = "f", ActionId = "bite" });
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "d", TargetId = "f", WeaponId = "quarterstaff" }).Ok);
        WildShape.Leave(ctx, d, "own_will");
        d.TempHp = 0; d.Resources["wild_shape"].Current++; d.NextEffectSeq = 0;
        Assert.Equal(before, Json.Serialize(d));
    }

    [Fact]
    public void Concentration_Survives_TheChange_ButNoNewSpellCanBeCast()
    {
        var d = Druid(3);
        var ctx = Kit.Ctx(4, d, Foe(x: 8));
        Kit.Fight(ctx, "d", "f");
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Magic, ActorId = "d", SpellId = "faerie_fire", Point = new GridPos(8, 5) });
        Kit.Do(ctx, Use("shape_boar"));
        Assert.Equal("faerie_fire", d.Concentration?.Key);
        Assert.False(Spellcasting.CanCastNow(ctx, d, "produce_flame", out var why));
        Assert.Contains("boar", why);
    }

    [Theory]
    [InlineData("shape_black_bear", 3, false)]
    [InlineData("shape_black_bear", 4, true)]
    [InlineData("shape_wolf", 1, false)]
    [InlineData("shape_rat", 2, true)]
    public void Shapes_Come_WithTheLevel(string shape, int level, bool can)
    {
        var d = Druid(level);
        var ctx = Kit.Ctx(3, d, Foe());
        Kit.Fight(ctx, "d", "f");
        Assert.Equal(can, CombatEngine.Execute(ctx, Use(shape)).Ok);
    }

    [Fact]
    public void FallingDown_Dying_AndTime_EndTheShape()
    {
        var d = Druid(2);
        var ctx = Kit.Ctx(3, d, Foe());
        WildShape.Take(ctx, d, "wolf");
        Health.ApplyDamage(ctx, d, new[] { new DamagePacket(d.Hp + d.TempHp, "slashing") }, new DamageOptions());
        Assert.Null(d.Form);
        Assert.NotNull(d.Equipped.Armor);
        var other = Druid(2);
        ctx = Kit.Ctx(3, other);
        WildShape.Take(ctx, other, "rat");
        Lifecycle.AdvanceTime(ctx, 59);
        Assert.NotNull(other.Form);
        Lifecycle.AdvanceTime(ctx, 2);
        Assert.Null(other.Form);
        WildShape.Take(ctx, other, "boar");
        Health.Kill(ctx, other, "damage", null);
        Assert.Null(other.Form);
        Assert.Empty(other.Actions);
    }

    [Fact]
    public void TheBear_StrikesTwice()
    {
        var d = Druid(4);
        var ctx = Kit.Ctx(3, d, Foe());
        Kit.Fight(ctx, "d", "f");
        Kit.Do(ctx, Use("shape_black_bear"));
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "d", ActionId = "multiattack" });
        for (int i = 0; i < 2; i++) Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "d", TargetId = "f", ActionId = "rend" });
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "d", TargetId = "f", ActionId = "rend" }).Ok);
    }

    [Fact]
    public void Saves_KeepTheShape()
    {
        var d = Druid(3);
        WildShape.Take(Kit.Ctx(3, d), d, "wolf");
        var back = Json.Deserialize<Creature>(Json.Serialize(d))!;
        Assert.Equal("wolf", back.Form!.TemplateId);
        WildShape.GiveBack(back);
        Assert.Equal(8, back.Abilities.Str);
        Assert.Equal("quarterstaff", back.Equipped.MainHand);
    }

    [Fact]
    public void Resurgence_TurnsSlotsIntoShapes_AndOneShapeIntoASlot()
    {
        var d = Druid(5);
        var ctx = Kit.Ctx(3, d, Foe());
        Kit.Fight(ctx, "d", "f");
        Assert.False(CombatEngine.Execute(ctx, Use("slot_to_shape", feature: "wild_resurgence")).Ok);   // shapes left
        d.Resources["spell_slot_1"].Current = 0;
        Kit.Do(ctx, Use("shape_to_slot", feature: "wild_resurgence"));
        Assert.Equal((1, 1), (d.SlotsLeft(1), d.ResourceLeft("wild_shape")));
        d.Resources["wild_shape"].Current = 0;
        Kit.Do(ctx, Use("slot_to_shape", feature: "wild_resurgence"));
        Assert.Equal((0, 1), (d.SlotsLeft(1), d.ResourceLeft("wild_shape")));
        Assert.False(CombatEngine.Execute(ctx, Use("shape_to_slot", feature: "wild_resurgence")).Ok);   // once per Long Rest
    }

    [Fact]
    public void LandsAid_DrainsFoes_AndHealsAFriend()
    {
        var d = Druid(3); d.Hp = 1;
        var f = Foe(); var g = Foe("g", 7);
        var ctx = Kit.Ctx(3, d, f, g);
        Kit.Fight(ctx, "d", "f", "g");
        Kit.Do(ctx, Use("lands_aid", "f", "lands_aid"));
        Assert.True(f.Hp < 300 && g.Hp < 300 && d.Hp > 1);
        Assert.Equal(1, d.ResourceLeft("wild_shape"));
    }

    [Fact]
    public void Shillelagh_StrikesWithWisdom()
    {
        var d = Druid(1);
        var ctx = Kit.Ctx(3, d, Foe());
        Kit.Fight(ctx, "d", "f");
        Kit.Do(ctx, CombatCommand.Cast("d", "shillelagh"));
        var staff = Kit.Rules.Weapon("quarterstaff");
        Assert.Equal(Ability.Wis, Attacks.WeaponAbility(d, staff));
        Assert.Equal(Ability.Str, Attacks.WeaponAbility(d, Kit.Rules.Weapon("mace")));
    }

    [Fact]
    public void Barkskin_IsAFloor_NotABonus()
    {
        var d = Druid(3);
        var ctx = Kit.Ctx(3, d);
        d.PreparedSpells.Add("barkskin");
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = "d", SpellId = "barkskin", TargetIds = { "d" } }));
        Assert.Equal(17, Stats.ArmorClass(Kit.Rules, d));
        d.FixedAc = 19;
        Assert.Equal(19, Stats.ArmorClass(Kit.Rules, d));
    }

    [Fact]
    public void Goodberries_Heal_AndWither()
    {
        var d = Druid(1);
        var ctx = Kit.Ctx(3, d);
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = "d", SpellId = "goodberry" }));
        Assert.Equal(10, d.ItemCount("goodberry"));
        d.Hp = 3;
        CombatEngine.UseItem(ctx, d, Kit.Rules.Gear["goodberry"], d);
        Assert.Equal((4, 9), (d.Hp, d.ItemCount("goodberry")));
        Lifecycle.AdvanceTime(ctx, 24 * 60 + 1);
        Assert.Equal(0, d.ItemCount("goodberry"));
    }

    [Fact]
    public void IceKnife_BurstsHitOrMiss()
    {
        // the druid stands beside the target, and pays for it
        var d = Druid(1); d.PreparedSpells.Add("ice_knife");
        var f = Foe(ac: 60); var g = Foe("g", 7); var far = Foe("h", 12);
        var ctx = Kit.Ctx(5, d, f, g, far);
        Kit.Fight(ctx, "d", "f", "g", "h");
        var r = Kit.Do(ctx, CombatCommand.Cast("d", "ice_knife", new[] { "f" }));
        Assert.Equal(new[] { "d", "f", "g" }, r.Events.Of(RuleEvents.SaveRolled).Select(e => e.ActorId ?? e.TargetId).OrderBy(x => x));
        Assert.Equal(300, far.Hp);
    }

    [Fact]
    public void CallLightning_ComesDown_EveryTurn_OnAllWhoStandThere()
    {
        var d = Druid(5); d.PreparedSpells.Add("call_lightning");
        var f = Foe(x: 12); var g = Foe("g", 13);
        var ctx = Kit.Ctx(5, d, f, g);
        Kit.Fight(ctx, "d", "f", "g");
        Kit.Do(ctx, CombatCommand.Cast("d", "call_lightning", null, new GridPos(12, 5)));
        Assert.True(f.Hp < 300 && g.Hp < 300);
        Kit.Do(ctx, CombatCommand.Simple(CommandType.EndTurn, "d"));
        Kit.Do(ctx, CombatCommand.Simple(CommandType.EndTurn, "f"));
        Kit.Do(ctx, CombatCommand.Simple(CommandType.EndTurn, "g"));
        int before = g.Hp;
        Kit.Do(ctx, new CombatCommand { Type = CommandType.SummonAttack, ActorId = "d", TargetId = "g", ActionId = "call_lightning" });
        Assert.True(g.Hp < before);
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.SummonAttack, ActorId = "d", TargetId = "g", ActionId = "call_lightning" }).Ok);
    }

    [Fact]
    public void ASpentDruid_FightsAsABeast_AndADruidPlaysAWholeFight()
    {
        var d = Druid(4);
        foreach (var k in new[] { 1, 2 }) d.Resources[Creature.SlotKey(k)].Current = 0;
        var ctx = Kit.Ctx(6, d, Foe(x: 9, hp: 40, ac: 11));
        Kit.Fight(ctx, "d", "f");
        var cmd = TacticalAi.Decide(ctx, "d");
        Assert.Equal("shape_black_bear", cmd.ActionId);
        for (int i = 0; i < 400 && ctx.Encounter is { Over: false }; i++)
            Assert.True(CombatEngine.Execute(ctx, TacticalAi.Decide(ctx, ctx.Encounter!.ActiveId)).Ok);
        Assert.True(ctx.Encounter!.Over);
    }

    [Theory]
    [InlineData("I turn into a wolf and run after him", "shape_wolf")]
    [InlineData("Me convierto en araña y trepo", "shape_giant_wolf_spider")]
    [InlineData("I look at the wolf", null)]
    [InlineData("I take the form of a rat", "shape_rat")]
    public void Words_NameTheShape(string text, string? shape) => Assert.Equal(shape, WildShape.Named(text, Druid(2)));
}
