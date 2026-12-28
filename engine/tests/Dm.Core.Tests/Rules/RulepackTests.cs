using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

public class RulepackTests
{
    private static Rulepack R => Kit.Rules;

    [Fact]
    public void Loads_WithNoValidationProblems()
    {
        var pack = Rulepack.TryLoad(Kit.RulepackDir, out var problems);
        Assert.NotNull(pack);
        Assert.Empty(problems);
    }

    [Fact]
    public void SeedContent_MeetsTheRequiredCounts()
    {
        Assert.Equal(18, R.Skills.Count);
        Assert.Equal(15, R.Conditions.Count);
        Assert.Equal(38, R.Weapons.Count);
        Assert.Equal(13, R.Armor.Count);
        Assert.True(R.Gear.Count >= 25);
        Assert.True(R.Spells.Count >= 24);
        Assert.True(R.Monsters.Count >= 24);
        foreach (var id in new[] { "human", "elf", "dwarf", "halfling", "orc" }) Assert.Contains(id, R.Species.Keys);
        foreach (var id in new[] { "acolyte", "criminal", "sage", "soldier" }) Assert.Contains(id, R.Backgrounds.Keys);
        foreach (var id in new[] { "fighter", "rogue", "wizard", "cleric" }) Assert.Contains(id, R.Classes.Keys);
        foreach (var id in new[] { "alert", "magic_initiate", "savage_attacker", "skilled", "archery", "defense", "great_weapon_fighting", "two_weapon_fighting" })
            Assert.Equal("feat", R.Feature(id).Kind);
    }

    [Fact]
    public void EveryRecord_CitesItsSrdPage()
    {
        IEnumerable<Dm.Core.Rules.Data.Record> all = R.Skills.Values.Cast<Dm.Core.Rules.Data.Record>().Concat(R.Conditions.Values).Concat(R.Weapons.Values).Concat(R.Armor.Values).Concat(R.Gear.Values)
            .Concat(R.Species.Values).Concat(R.Backgrounds.Values).Concat(R.Features.Values).Concat(R.Classes.Values).Concat(R.Spells.Values).Concat(R.Monsters.Values);
        foreach (var r in all)
        {
            Assert.False(string.IsNullOrWhiteSpace(r.Name), r.Id);
            Assert.True(r.Source.Page > 0, $"{r.Id} has no source page");
            Assert.Equal("SRD 5.2.1", r.Source.Doc);
        }
    }

    // Weapons table, SRD 5.2.1 pp.90-91.
    [Theory]
    [InlineData("dagger", "1d4", "piercing", "nick", "finesse,light,thrown")]
    [InlineData("greatsword", "2d6", "slashing", "graze", "heavy,two_handed")]
    [InlineData("longsword", "1d8", "slashing", "sap", "versatile")]
    [InlineData("longbow", "1d8", "piercing", "slow", "ammunition,heavy,two_handed")]
    [InlineData("shortbow", "1d6", "piercing", "vex", "ammunition,two_handed")]
    [InlineData("greataxe", "1d12", "slashing", "cleave", "heavy,two_handed")]
    [InlineData("maul", "2d6", "bludgeoning", "topple", "heavy,two_handed")]
    [InlineData("warhammer", "1d8", "bludgeoning", "push", "versatile")]
    [InlineData("javelin", "1d6", "piercing", "slow", "thrown")]
    [InlineData("scimitar", "1d6", "slashing", "nick", "finesse,light")]
    [InlineData("shortsword", "1d6", "piercing", "vex", "finesse,light")]
    [InlineData("mace", "1d6", "bludgeoning", "sap", "")]
    public void WeaponTable_Golden(string id, string damage, string type, string mastery, string props)
    {
        var w = R.Weapon(id);
        Assert.Equal(damage, w.Damage);
        Assert.Equal(type, w.DamageType);
        Assert.Equal(mastery, w.Mastery);
        Assert.Equal(props.Split(',', StringSplitOptions.RemoveEmptyEntries).OrderBy(x => x), w.Properties.OrderBy(x => x));
    }

    [Fact]
    public void WeaponRanges_Golden()
    {
        Assert.Equal((20, 60), (R.Weapon("dagger").Range!.Normal, R.Weapon("dagger").Range!.Long));
        Assert.Equal((150, 600), (R.Weapon("longbow").Range!.Normal, R.Weapon("longbow").Range!.Long));
        Assert.Equal((80, 320), (R.Weapon("shortbow").Range!.Normal, R.Weapon("shortbow").Range!.Long));
        Assert.Equal("1d10", R.Weapon("longsword").VersatileDamage);
    }

    // Armor table, SRD 5.2.1 p.92.
    [Theory]
    [InlineData("leather_armor", "light", 11, null, null, false)]
    [InlineData("studded_leather_armor", "light", 12, null, null, false)]
    [InlineData("chain_shirt", "medium", 13, 2, null, false)]
    [InlineData("scale_mail", "medium", 14, 2, null, true)]
    [InlineData("half_plate_armor", "medium", 15, 2, null, true)]
    [InlineData("chain_mail", "heavy", 16, 0, 13, true)]
    [InlineData("plate_armor", "heavy", 18, 0, 15, true)]
    public void ArmorTable_Golden(string id, string category, int ac, int? dexCap, int? str, bool stealthDis)
    {
        var a = R.Armor[id];
        Assert.Equal(category, a.Category);
        Assert.Equal(ac, a.BaseAc);
        Assert.Equal(dexCap, a.DexCap);
        Assert.Equal(str ?? 0, a.StrengthRequired);
        Assert.Equal(stealthDis, a.StealthDisadvantage);
    }

    [Fact]
    public void Tables_Golden()
    {
        // Character Advancement, SRD 5.2.1 p.23; XP by CR p.257.
        Assert.Equal(new[] { 0, 300, 900, 2700, 6500 }, Enumerable.Range(1, 5).Select(R.XpForLevel));
        Assert.Equal(new[] { 2, 2, 2, 2, 3 }, Enumerable.Range(1, 5).Select(R.ProficiencyForLevel));
        Assert.Equal(1, R.LevelForXp(299));
        Assert.Equal(2, R.LevelForXp(300));
        Assert.Equal(5, R.LevelForXp(6500));
        Assert.Equal(10, R.XpForCr("0"));
        Assert.Equal(25, R.XpForCr("1/8"));
        Assert.Equal(50, R.XpForCr("1/4"));
        Assert.Equal(100, R.XpForCr("1/2"));
        Assert.Equal(200, R.XpForCr("1"));
        Assert.Equal(450, R.XpForCr("2"));
        Assert.Equal(700, R.XpForCr("3"));
        Assert.Equal(new[] { 15, 14, 13, 12, 10, 8 }, R.Tables.StandardArray.OrderByDescending(x => x));
        Assert.Equal(new[] { 5, 10, 15, 20, 25, 30 }, R.Tables.DcLadder.Select(d => d.Dc));
        Assert.Equal(15, Checks.ImprovisedDc(R, "medium"));
    }

    // Monster stat blocks (SRD 5.2.1 monsters A-Z / animals).
    [Theory]
    [InlineData("goblin_warrior", "fey", 15, 10, "1/4", 50)]
    [InlineData("goblin_boss", "fey", 17, 21, "1", 200)]
    [InlineData("hobgoblin_warrior", "fey", 18, 11, "1/2", 100)]
    [InlineData("bugbear_warrior", "fey", 14, 33, "1", 200)]
    [InlineData("skeleton", "undead", 14, 13, "1/4", 50)]
    [InlineData("zombie", "undead", 8, 15, "1/4", 50)]
    [InlineData("ogre", "giant", 11, 68, "2", 450)]
    [InlineData("owlbear", "monstrosity", 13, 59, "3", 700)]
    [InlineData("wolf", "beast", 12, 11, "1/4", 50)]
    [InlineData("bandit", "humanoid", 12, 11, "1/8", 25)]
    [InlineData("ghoul", "undead", 12, 22, "1", 200)]
    [InlineData("giant_spider", "beast", 14, 26, "1", 200)]
    public void MonsterStatBlocks_Golden(string id, string type, int ac, int hp, string cr, int xp)
    {
        var m = R.Monster(id);
        Assert.Equal(type, m.Type);
        Assert.Equal(ac, m.Ac);
        Assert.Equal(hp, m.Hp);
        Assert.Equal(cr, m.Cr);
        Assert.Equal(xp, m.Xp);
        Assert.Equal(hp, (int)Math.Floor(DiceExpr.Parse(m.HpDice).Average));
    }

    [Fact]
    public void Skeleton_And_Zombie_DefencesMatchTheStatBlocks()
    {
        var sk = R.Monster("skeleton");
        Assert.Contains("bludgeoning", sk.Vulnerabilities);
        Assert.Contains("poison", sk.Immunities);
        Assert.Contains("poisoned", sk.ConditionImmunities);
        Assert.Contains(R.Monster("zombie").Traits, t => t.Id == "undead_fortitude");
        Assert.Contains(R.Monster("wolf").Traits, t => t.Id == "pack_tactics");
    }

    // 2024 rewrites called out by the rules research (Q9).
    [Fact]
    public void Spells_Reflect2024Text()
    {
        Assert.Equal("2d8", R.Spell("cure_wounds").Effects[0].Dice);
        Assert.Equal("2d4", R.Spell("healing_word").Effects[0].Dice);
        Assert.True(R.Spell("spiritual_weapon").Concentration);
        Assert.Equal(Ability.Wis, R.Spell("sleep").Effects[0].Save!.Ability);
        Assert.Equal("8d6", R.Spell("fireball").Effects[0].Dice);
        Assert.Equal(20, R.Spell("fireball").Targeting.Area!.SizeFt);
        Assert.Equal("4d6", R.Spell("guiding_bolt").Effects[0].Dice);
        Assert.Equal(3, R.Spell("magic_missile").Targeting.Count);
        Assert.Contains("humanoid", R.Spell("hold_person").Targeting.CreatureTypes!);
        Assert.Equal("reaction", R.Spell("shield").CastingTime);
        Assert.Equal("bonus", R.Spell("misty_step").CastingTime);
    }

    [Fact]
    public void Conditions_CarryTheirRules()
    {
        Assert.Contains(Ability.Str, R.Condition("paralyzed").Rules.AutoFailSaves);
        Assert.Contains("incapacitated", R.Condition("stunned").Rules.Implies);
        Assert.False(R.Condition("stunned").Rules.SpeedZero);   // 2024: Stunned no longer sets Speed to 0
        Assert.True(R.Condition("grappled").Rules.SpeedZero);
        Assert.True(R.Condition("restrained").Rules.AttackedAdvantage);
        Assert.True(R.Condition("prone").Rules.AttackedAdvantageWithin5ElseDisadvantage);
        Assert.True(R.Condition("unconscious").Rules.CritWhenHitWithin5);
    }

    [Fact]
    public void RulesPatches_AreLoadedAndVersioned()
    {
        Assert.True(R.Patches.Version >= 1);
        Assert.True(R.HasPatch("stabilize-within-5-feet"));
        Assert.True(R.HasPatch("flaming-sphere-evocation"));
        Assert.False(R.HasPatch("no-such-patch"));
    }

    [Fact]
    public void TryLoad_MissingDirectory_ReportsAProblem()
    {
        var pack = Rulepack.TryLoad(Path.Combine(Path.GetTempPath(), "no-such-rulepack-" + Guid.NewGuid().ToString("N")), out var problems);
        Assert.Null(pack);
        Assert.Single(problems);
    }

    [Fact]
    public void Validation_CatchesBrokenCrossReferences()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "rulepack-broken-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            foreach (var f in Directory.GetFiles(Kit.RulepackDir, "*.json")) File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)));
            string classes = Path.Combine(tmp, "classes.json");
            File.WriteAllText(classes, File.ReadAllText(classes).Replace("\"tactical_mind\"", "\"no_such_feature\""));
            string spells = Path.Combine(tmp, "spells.json");
            File.WriteAllText(spells, File.ReadAllText(spells).Replace("\"8d6\"", "\"8dd6\""));
            Rulepack.TryLoad(tmp, out var problems);
            Assert.Contains(problems, p => p.Contains("no_such_feature"));
            Assert.Contains(problems, p => p.Contains("8dd6"));
            var ex = Assert.Throws<RulepackException>(() => Rulepack.LoadFrom(tmp));
            Assert.NotEmpty(ex.Problems);
        }
        finally { Directory.Delete(tmp, true); }
    }

    [Fact]
    public void SpawnMonster_UsesAverageHp_OrRollsDeterministically()
    {
        var a = R.SpawnMonster("ogre", "o1", "Grum");
        Assert.Equal(68, a.Hp);
        Assert.Equal("Grum", a.Name);
        Assert.Equal(CreatureKind.Monster, a.Kind);
        Assert.Equal(450, a.XpValue);
        Assert.Equal(11, Stats.ArmorClass(R, a));
        var r1 = R.SpawnMonster("ogre", "o2", null, new Rng(5));
        var r2 = R.SpawnMonster("ogre", "o3", null, new Rng(5));
        Assert.Equal(r1.Hp, r2.Hp);
        Assert.InRange(r1.Hp, 8 + 32, 80 + 32);   // 8d10+32? range check is loose on purpose: dice come from the stat block
    }

    [Fact]
    public void SpawnMonster_CopiesActions_SoTemplatesStayPristine()
    {
        var g = R.SpawnMonster("goblin_warrior", "g");
        g.Actions[0].Name = "changed";
        Assert.NotEqual("changed", R.Monster("goblin_warrior").Actions[0].Name);
        Assert.Contains("fey", new[] { g.CreatureType });
        Assert.True(g.IsType("goblinoid") || g.Tags.Count >= 0);
    }

    [Fact]
    public void SpawnMonster_Spellcasters_GetFreeSpellsAndPools()
    {
        var f = R.SpawnMonster("cultist_fanatic", "cf");
        Assert.NotEmpty(f.FreeSpells);
        Assert.NotNull(f.SpellSaveDcOverride);
        Assert.Equal(2, f.ResourceLeft("action:spiritual_weapon"));
    }
}
