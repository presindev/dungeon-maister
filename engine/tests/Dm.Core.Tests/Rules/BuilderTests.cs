using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

public class BuilderTests
{
    private static Rulepack R => Kit.Rules;

    [Fact]
    public void Quick_HalflingRogue_IsALegalLevelOneCharacter()
    {
        var c = CharacterBuilder.Quick(R, "halfling", "rogue", "pip", "Pip");
        Assert.Equal(("halfling", "rogue", "criminal", 1), (c.SpeciesId, c.ClassId, c.BackgroundId, c.Level));
        Assert.Equal(Size.Small, c.Size);
        Assert.Equal(30, Stats.Speed(R, c));
        // Standard array 15 in Dex, Criminal +2 Dex +1 Con (defaults): Dex 17, Con 14 → HP 8 + 2.
        Assert.Equal(17, c.Abilities.Dex);
        Assert.Equal(8 + c.Mod(Ability.Con), c.MaxHp);
        Assert.Equal(c.MaxHp, c.Hp);
        Assert.Equal(11 + c.Mod(Ability.Dex), Stats.ArmorClass(R, c));   // Leather Armor
        Assert.Equal(6, c.SkillProficiencies.Count);                     // 2 background + 4 class
        Assert.Equal(new[] { "sleight_of_hand", "stealth" }, c.Expertise.OrderBy(x => x));
        Assert.Contains("thieves_tools", c.ToolProficiencies);
        Assert.Equal(2, c.WeaponMasteries.Count);
        foreach (var f in new[] { "sneak_attack", "expertise", "weapon_mastery", "thieves_cant", "luck", "brave", "alert" }) Assert.Contains(f, c.Features);
        Assert.Equal("leather_armor", c.Equipped.Armor);
        Assert.NotNull(c.Equipped.MainHand);
        Assert.Equal((8 + 16) * 100, c.CoinsCp);
        Assert.Equal(1, c.ResourceLeft("hit_dice"));
    }

    [Fact]
    public void Fighter_LevelOne_Golden()
    {
        var c = Kit.Pc("fighter");
        // Str 15+2, Dex 13+1 (Soldier), Con 14: HP 10 + 2 = 12; Chain Mail 16 + Defense 1 = AC 17.
        Assert.Equal(17, c.Abilities.Str);
        Assert.Equal(12, c.MaxHp);
        Assert.Equal(17, Stats.ArmorClass(R, c));
        Assert.Equal(2, c.ResourceLeft("second_wind"));
        Assert.Equal(3, c.WeaponMasteries.Count);
        Assert.Contains("defense", c.Features);
        Assert.Contains("savage_attacker", c.Features);
        Assert.Equal("greatsword", c.Equipped.MainHand);
        Assert.Equal(new[] { Ability.Str, Ability.Con }, c.SaveProficiencies);
        Assert.Equal(2 + 2 + 1 + 3, c.SkillProficiencies.Count);   // background 2, class 2, Skillful 1, Skilled 3
    }

    [Fact]
    public void Cleric_LevelOne_Golden()
    {
        var c = Kit.Pc("cleric", "dwarf");
        Assert.Equal(2, c.SlotsLeft(1));
        Assert.Equal(4, c.PreparedSpells.Count);
        Assert.Equal(3 + 2, c.Cantrips.Count);                 // 3 class + 2 Magic Initiate (Acolyte)
        Assert.Equal(c.Cantrips.Count, c.Cantrips.Distinct().Count());
        Assert.Contains("heavy", c.ArmorTraining);             // Divine Order: Protector (default)
        Assert.Equal(13 + Math.Min(2, c.Mod(Ability.Dex)) + 2, Stats.ArmorClass(R, c));   // Chain Shirt + Shield
        Assert.Equal(8 + c.Mod(Ability.Con) + 1, c.MaxHp);     // Dwarven Toughness +1
        Assert.Equal(120, Stats.Darkvision(R, c));
        Assert.True(Stats.IsResistant(R, c, "poison"));
        Assert.Equal(8 + 2 + c.Mod(Ability.Wis), Stats.SpellSaveDc(R, c));
        Assert.Equal(1, c.ResourceLeft("magic_initiate"));
        Assert.Single(c.FreeSpells);
    }

    [Fact]
    public void Wizard_LevelOne_Golden()
    {
        var c = Kit.Pc("wizard", "elf");
        Assert.Equal(6, c.Spellbook.Count);
        Assert.Equal(4, c.PreparedSpells.Count);
        Assert.All(c.PreparedSpells, s => Assert.Contains(s, c.Spellbook));
        Assert.Equal(2, c.SlotsLeft(1));
        Assert.Equal(6 + c.Mod(Ability.Con), c.MaxHp);
        Assert.Equal(35, Stats.Speed(R, c));                    // Wood Elf is the default lineage
        Assert.Equal(60, Stats.Darkvision(R, c));
        Assert.Null(c.Equipped.Armor);
        Assert.Equal(10 + c.Mod(Ability.Dex), Stats.ArmorClass(R, c));
        Assert.Contains("arcane_recovery", c.Features);
        Assert.Contains("trance", c.Features);
    }

    [Theory]
    [InlineData("high_elf", 30, 60)]
    [InlineData("drow", 30, 120)]
    [InlineData("wood_elf", 35, 60)]
    public void ElfLineages(string lineage, int speed, int darkvision)
    {
        var c = Kit.Pc("fighter", "elf", 1, null, s => s.Lineage = lineage);
        Assert.Equal(speed, Stats.Speed(R, c));
        Assert.Equal(darkvision, Stats.Darkvision(R, c));
        if (lineage == "high_elf") Assert.Contains("prestidigitation", c.Cantrips);
    }

    [Fact]
    public void HighElf_GainsLineageSpells_AtLevelsThreeAndFive()
    {
        var c = Kit.Pc("fighter", "elf", 5, null, s => s.Lineage = "high_elf");
        Assert.Contains("detect_magic", c.AlwaysPrepared);
        Assert.Contains("misty_step", c.AlwaysPrepared);
        Assert.Equal(1, c.ResourceLeft("lineage:misty_step"));
    }

    [Fact]
    public void Orc_HasAdrenalineRushAndRelentlessEndurance()
    {
        var c = Kit.Pc("fighter", "orc");
        Assert.Equal(2, c.ResourceLeft("adrenaline_rush"));     // Proficiency Bonus uses
        Assert.Equal(1, c.ResourceLeft("relentless_endurance"));
        Assert.Equal(120, Stats.Darkvision(R, c));
    }

    [Fact]
    public void ExplicitChoices_AreHonoured()
    {
        var c = Kit.Pc("fighter", "human", 1, "f", s =>
        {
            s.Background = "criminal";
            s.Abilities = new AbilityScores { Str = 8, Dex = 15, Con = 14, Int = 10, Wis = 13, Cha = 12 };
            s.BackgroundIncreases = new() { [Ability.Dex] = 1, [Ability.Con] = 1, [Ability.Int] = 1 };
            s.Skills = new() { "acrobatics", "perception" };
            s.EquipmentPackage = "b";
            s.WeaponMasteries = new() { "longbow", "shortsword", "scimitar" };
            s.FeatureChoices["fighting_style"] = "archery";
            s.FeatureChoices["versatile"] = "alert";
            s.FeatureChoices["skillful"] = "insight";
        });
        Assert.Equal((16, 15, 11), (c.Abilities.Dex, c.Abilities.Con, c.Abilities.Int));
        Assert.Contains("archery", c.Features);
        Assert.DoesNotContain("defense", c.Features);
        Assert.Contains("insight", c.SkillProficiencies);
        Assert.Contains("acrobatics", c.SkillProficiencies);
        Assert.Equal(new[] { "longbow", "shortsword", "scimitar" }, c.WeaponMasteries);
        Assert.Equal("studded_leather_armor", c.Equipped.Armor);
        Assert.Equal(12 + 3, Stats.ArmorClass(R, c));
        Assert.Equal(20, c.ItemCount("arrow"));
    }

    [Fact]
    public void PointBuy_IsAccepted_AndOverspendingIsNot()
    {
        var ok = new CharacterSpec { Id = "a", Species = "human", Class = "rogue", Abilities = new AbilityScores { Str = 8, Dex = 15, Con = 15, Int = 8, Wis = 15, Cha = 8 } };
        Assert.NotNull(CharacterBuilder.Build(R, ok, out var p1));
        Assert.Empty(p1);
        var bad = new CharacterSpec { Id = "b", Species = "human", Class = "rogue", Abilities = new AbilityScores { Str = 15, Dex = 15, Con = 15, Int = 15, Wis = 8, Cha = 8 } };
        Assert.Null(CharacterBuilder.Build(R, bad, out var p2));
        Assert.Contains(p2, x => x.Contains("Standard Array"));
    }

    [Theory]
    [InlineData("species")]
    [InlineData("class")]
    [InlineData("background")]
    [InlineData("skill")]
    [InlineData("increase")]
    [InlineData("lineage")]
    [InlineData("mastery")]
    [InlineData("subclass")]
    public void IllegalBuilds_AreRejectedWithReasons(string what)
    {
        var s = new CharacterSpec { Id = "x", Species = "human", Class = "fighter" };
        switch (what)
        {
            case "species": s.Species = "dragon"; break;
            case "class": s.Class = "artificer"; break;
            case "background": s.Background = "pirate"; break;
            case "skill": s.Skills = new() { "arcana", "stealth" }; break;
            case "increase": s.BackgroundIncreases = new() { [Ability.Str] = 2, [Ability.Cha] = 1 }; break;
            case "lineage": s.Lineage = "drow"; break;
            case "mastery": s.WeaponMasteries = new() { "club", "club", "greatsword" }; break;
            case "subclass": s.Subclass = "battle_master"; break;
        }
        Assert.Null(CharacterBuilder.Build(R, s, out var problems));
        Assert.NotEmpty(problems);
        Assert.Throws<ArgumentException>(() => CharacterBuilder.Create(R, s));
    }

    // Fixed hit points per level (SRD 5.2.1 p.23): d10 → 6, d8 → 5, d6 → 4, plus Constitution modifier.
    [Theory]
    [InlineData("fighter", 10, 6)]
    [InlineData("rogue", 8, 5)]
    [InlineData("cleric", 8, 5)]
    [InlineData("wizard", 6, 4)]
    public void LevelFive_HitPointsUseTheFixedValue(string cls, int die, int perLevel)
    {
        var c = Kit.Pc(cls, "human", 5);
        int con = c.Mod(Ability.Con);
        Assert.Equal(die + con + 4 * (perLevel + con), c.MaxHp);
        Assert.Equal(3, c.ProficiencyBonus);
        Assert.Equal(5, c.Resources["hit_dice"].Max);
        Assert.Equal(6500, c.Xp);
        Assert.Equal(perLevel, Progression.FixedHpPerLevel(die, 0));
    }

    [Fact]
    public void Fighter_LevelFive_Features()
    {
        var c = Kit.Pc("fighter", "human", 5);
        Assert.Equal("champion", c.SubclassId);
        foreach (var f in new[] { "action_surge", "tactical_mind", "improved_critical", "remarkable_athlete", "extra_attack", "tactical_shift" }) Assert.Contains(f, c.Features);
        Assert.Equal(2, Stats.AttacksPerAction(R, c));
        Assert.Equal(3, c.Resources["second_wind"].Max);
        Assert.Equal(1, c.Resources["action_surge"].Max);
        Assert.Equal(4, c.WeaponMasteries.Count);
        Assert.Equal(19, c.Abilities.Str);    // 17 + 2 from the level 4 Ability Score Improvement
        Assert.Equal(19, Stats.CritRange(R, c, new RollInfo { Weapon = true, Melee = true }));
    }

    [Fact]
    public void Rogue_LevelFive_Features()
    {
        var c = Kit.Pc("rogue", "halfling", 5);
        Assert.Equal("thief", c.SubclassId);
        foreach (var f in new[] { "cunning_action", "steady_aim", "fast_hands", "second_story_work", "cunning_strike", "uncanny_dodge" }) Assert.Contains(f, c.Features);
        Assert.Equal(3, R.Feature("sneak_attack").ScaleAt("dice", c.Level));
        Assert.Equal(new[] { "dash", "disengage", "hide" }, Stats.BonusActionOptions(R, c));
        Assert.Equal(19, c.Abilities.Dex);
    }

    [Fact]
    public void Cleric_LevelFive_SlotsSpellsAndDomain()
    {
        var c = Kit.Pc("cleric", "human", 5);
        Assert.Equal("life", c.SubclassId);
        Assert.Equal((4, 3, 2), (c.SlotsLeft(1), c.SlotsLeft(2), c.SlotsLeft(3)));
        // The seed list holds 7 non-domain Cleric spells of levels 1-3 (one of them taken by Magic Initiate), fewer than the 9 a level 5 Cleric may prepare (see README, Deviations).
        Assert.InRange(c.PreparedSpells.Count, 6, 9);
        foreach (var s in new[] { "aid", "bless", "cure_wounds", "lesser_restoration", "mass_healing_word", "revivify" }) Assert.Contains(s, c.AlwaysPrepared);
        Assert.Empty(c.PreparedSpells.Intersect(c.AlwaysPrepared));
        Assert.Equal(2, c.Resources["channel_divinity"].Max);
        Assert.Equal(4 + 2, c.Cantrips.Count);
        foreach (var f in new[] { "channel_divinity", "disciple_of_life", "preserve_life", "sear_undead" }) Assert.Contains(f, c.Features);
    }

    [Fact]
    public void Wizard_LevelFive_SpellbookAndEvoker()
    {
        var c = Kit.Pc("wizard", "human", 5);
        Assert.Equal("evoker", c.SubclassId);
        Assert.Equal(6 + 2 * 4, c.Spellbook.Count);
        Assert.Equal(9, c.PreparedSpells.Count);
        Assert.Contains("fireball", c.PreparedSpells);
        Assert.Equal((4, 3, 2), (c.SlotsLeft(1), c.SlotsLeft(2), c.SlotsLeft(3)));
        Assert.Contains("potent_cantrip", c.Features);
        Assert.Contains("scholar", c.Features);
        Assert.Contains(c.Expertise, e => new[] { "arcana", "history", "investigation", "medicine", "nature", "religion" }.Contains(e));
    }

    [Fact]
    public void LevelUp_OneStepAtATime_WithChoices()
    {
        var c = Kit.Pc("fighter");
        Assert.False(Progression.CanLevelUp(R, c));
        c.Xp = 2700;
        Assert.True(Progression.CanLevelUp(R, c));
        Assert.Empty(Progression.LevelUp(R, c));
        Assert.Empty(Progression.LevelUp(R, c, new LevelUpChoices { Subclass = "champion" }));
        int str = c.Abilities.Str, dex = c.Abilities.Dex, hp = c.MaxHp;
        Assert.Empty(Progression.LevelUp(R, c, new LevelUpChoices { Asi = new() { Ability.Str, Ability.Dex } }));
        Assert.Equal((str + 1, dex + 1), (c.Abilities.Str, c.Abilities.Dex));
        Assert.Equal(4, c.Level);
        Assert.Equal(hp + 6 + c.Mod(Ability.Con), c.MaxHp);
        Assert.False(Progression.CanLevelUp(R, c));
    }

    [Theory]
    [InlineData("sorcerer")] [InlineData("fighter")]
    public void The_hit_points_promised_before_a_level_are_the_ones_it_gives(string cls)
    {
        var c = Kit.Pc(cls);
        foreach (int level in new[] { 2, 3 })
        {
            int promised = Progression.FixedHpPerLevel(R.Classes[cls].HitDie, c.Mod(Ability.Con)) + Progression.FeatureHpAtNextLevel(R, c), before = c.MaxHp;
            Assert.Equal(level - 1, c.Level);
            Assert.Empty(Progression.LevelUp(R, c));
            Assert.Equal(before + promised, c.MaxHp);
        }
    }

    [Fact]
    public void LevelUp_ConstitutionIncrease_IsRetroactive()
    {
        var c = Kit.Pc("fighter", "human", 3);
        Assert.Equal(14, c.Abilities.Con);
        int before = c.MaxHp;
        Assert.Empty(Progression.LevelUp(R, c, new LevelUpChoices { Asi = new() { Ability.Con } }));
        // Con 14 → 16: +1 per previous level (3) on top of the new level's 6 + 3.
        Assert.Equal(before + 3 + 6 + 3, c.MaxHp);
    }

    [Fact]
    public void LevelUp_FeatInsteadOfAsi_AndIllegalChoices()
    {
        var c = Kit.Pc("rogue", "human", 3);
        var bad = Progression.LevelUp(R, c, new LevelUpChoices { Asi = new() { Ability.Dex, Ability.Dex } });
        Assert.NotEmpty(bad);
        Assert.Equal(3, c.Level);
        Assert.NotEmpty(Progression.LevelUp(R, c, new LevelUpChoices { Feat = "no_such_feat" }));
        int dex = c.Abilities.Dex;
        Assert.Empty(Progression.LevelUp(R, c, new LevelUpChoices { Feat = "savage_attacker" }));
        Assert.Contains("savage_attacker", c.Features);
        Assert.Equal(dex, c.Abilities.Dex);
    }

    [Fact]
    public void Creature_RoundTripsThroughJson()
    {
        foreach (var c in new[] { Kit.Pc("cleric", "dwarf", 5), Kit.Pc("wizard", "elf", 3), Kit.Mon("cultist_fanatic"), Kit.Mon("giant_spider") })
        {
            string json = Json.Serialize(c);
            var back = Json.Deserialize<Creature>(json);
            Assert.Equal(json, Json.Serialize(back));
            Assert.Equal(Stats.ArmorClass(R, c), Stats.ArmorClass(R, back));
        }
    }

    [Fact]
    public void Builder_IsDeterministic()
    {
        Assert.Equal(Json.Serialize(Kit.Pc("wizard", "elf", 5)), Json.Serialize(Kit.Pc("wizard", "elf", 5)));
    }

    [Fact]
    public void MagicInitiate_ExplicitChoices()
    {
        var c = Kit.Pc("fighter", "human", 1, null, s =>
        {
            s.Background = "acolyte";
            s.FeatureChoices["magic_initiate.cantrips"] = "light,sacred_flame";
            s.FeatureChoices["magic_initiate.spell"] = "bless";
        });
        Assert.Equal(new[] { "light", "sacred_flame" }, c.Cantrips);
        Assert.Contains("bless", c.AlwaysPrepared);
        Assert.Equal("magic_initiate", c.FreeSpells["bless"]);
        Assert.Equal(Ability.Wis, c.SpellcastingAbility);
    }
}
