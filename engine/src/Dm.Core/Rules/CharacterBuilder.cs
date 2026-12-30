using Dm.Core.Rules.Data;

namespace Dm.Core.Rules;

/// <summary>
/// What the player (or the DM) chose for a new character. Only <see cref="Species"/> and <see cref="Class"/> are
/// required: everything else falls back to the class's recommended defaults ("a halfling rogue").
/// </summary>
public sealed class CharacterSpec
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Species { get; set; } = "human";
    public string? Lineage { get; set; }
    public Size? Size { get; set; }
    public string Class { get; set; } = "fighter";
    public string? Subclass { get; set; }
    public string? Background { get; set; }
    /// <summary>Base ability scores before the background increases. Null = the class's suggested Standard Array assignment.</summary>
    public AbilityScores? Abilities { get; set; }
    /// <summary>Skip validation that the base scores are the Standard Array or a legal 27-point buy (for rolled scores).</summary>
    public bool AllowAnyScores { get; set; }
    /// <summary>Background increases: +2/+1 or +1/+1/+1 among the background's three abilities. Null = automatic.</summary>
    public Dictionary<Ability, int>? BackgroundIncreases { get; set; }
    /// <summary>Class skill choices. Null = defaults.</summary>
    public List<string>? Skills { get; set; }
    public List<string>? Expertise { get; set; }
    public string? EquipmentPackage { get; set; }
    public string? BackgroundPackage { get; set; }
    public List<string>? Cantrips { get; set; }
    public List<string>? Spellbook { get; set; }
    public List<string>? PreparedSpells { get; set; }
    public List<string>? WeaponMasteries { get; set; }
    /// <summary>Choices keyed by feature id: "fighting_style": "archery", "divine_order": "thaumaturge", "versatile": "alert",
    /// "keen_senses": "insight", "skillful": "stealth", "skilled": "arcana,history,nature", "scholar": "arcana",
    /// "magic_initiate.cantrips": "light,guidance", "magic_initiate.spell": "healing_word".</summary>
    public Dictionary<string, string> FeatureChoices { get; set; } = new();
    /// <summary>Starting level 1–5; levels above 1 are gained with default choices.</summary>
    public int Level { get; set; } = 1;
    public CreatureKind Kind { get; set; } = CreatureKind.Pc;
    public bool PlayerControlled { get; set; }
}

/// <summary>Builds legal level-1 characters (SRD 5.2.1 pp.19–24) and advances them.</summary>
public static class CharacterBuilder
{
    /// <summary>The shortest path to a character: species + class, everything else by default.</summary>
    public static Creature Quick(Rulepack rules, string species, string @class, string id, string? name = null, int level = 1, bool playerControlled = false) =>
        Create(rules, new CharacterSpec { Id = id, Name = name ?? id, Species = species, Class = @class, Level = level, PlayerControlled = playerControlled });

    /// <summary>Builds the character or throws <see cref="ArgumentException"/> listing every problem.</summary>
    public static Creature Create(Rulepack rules, CharacterSpec spec)
    {
        var c = Build(rules, spec, out var problems);
        if (c is null) throw new ArgumentException("Illegal character: " + string.Join(" ", problems));
        return c;
    }

    private static readonly int[] PointCost = { 0, 1, 2, 3, 4, 5, 7, 9 };   // scores 8..15 (SRD 5.2.1 p.21)

    /// <summary>Builds the character, or returns null with the reasons it is not legal.</summary>
    public static Creature? Build(Rulepack rules, CharacterSpec spec, out List<string> problems)
    {
        problems = new List<string>();
        var p = problems;
        if (string.IsNullOrWhiteSpace(spec.Id)) p.Add("The character needs an id.");
        if (!rules.Species.TryGetValue(spec.Species, out var species)) p.Add($"Unknown species '{spec.Species}'.");
        if (!rules.Classes.TryGetValue(spec.Class, out var cls)) p.Add($"Unknown class '{spec.Class}'.");
        if (species is null || cls is null) return null;
        string bgId = spec.Background ?? cls.Defaults.Background;
        if (!rules.Backgrounds.TryGetValue(bgId, out var bg)) { p.Add($"Unknown background '{bgId}'."); return null; }
        if (spec.Level is < 1 or > 20) p.Add("Level must be between 1 and 20.");

        LineageDef? lineage = null;
        if (species.Lineages.Count > 0)
        {
            lineage = spec.Lineage is null ? species.Lineages[0] : species.Lineages.Find(l => l.Id == spec.Lineage);
            if (lineage is null) p.Add($"Unknown {species.Name} lineage '{spec.Lineage}'.");
        }
        else if (spec.Lineage is not null) p.Add($"{species.Name} has no lineages.");
        var size = spec.Size ?? species.Sizes[0];
        if (!species.Sizes.Contains(size)) p.Add($"A {species.Name} cannot be {size}.");

        // Ability scores: Standard Array or point buy (27 points, 8–15), then the background's +2/+1 or +1/+1/+1, maximum 20.
        var scores = (spec.Abilities ?? cls.Defaults.Abilities ?? new AbilityScores { Str = 15, Dex = 14, Con = 13, Int = 12, Wis = 10, Cha = 8 }).Clone();
        if (!spec.AllowAnyScores)
        {
            var vals = Enum.GetValues<Ability>().Select(scores.Get).ToList();
            bool array = vals.OrderByDescending(v => v).SequenceEqual(rules.Tables.StandardArray.OrderByDescending(v => v));
            bool buy = vals.All(v => v is >= 8 and <= 15) && vals.Sum(v => PointCost[v - 8]) <= 27;
            if (!array && !buy) p.Add("Ability scores must be the Standard Array (15, 14, 13, 12, 10, 8) or a 27-point buy (scores 8–15).");
        }
        var inc = spec.BackgroundIncreases ?? DefaultIncreases(scores, bg, cls);
        if (inc.Keys.Any(a => !bg.AbilityScores.Contains(a))) p.Add($"{bg.Name} can only raise {string.Join(", ", bg.AbilityScores)}.");
        var shape = inc.Values.Where(v => v != 0).OrderByDescending(v => v).ToList();
        if (!(shape.SequenceEqual(new[] { 2, 1 }) || shape.SequenceEqual(new[] { 1, 1, 1 }))) p.Add("Background increases must be +2/+1 or +1/+1/+1.");
        foreach (var (a, v) in inc) scores.Set(a, scores.Get(a) + v);
        if (Enum.GetValues<Ability>().Any(a => scores.Get(a) > 20)) p.Add("No ability score can exceed 20.");

        // Class skills.
        var classSkills = spec.Skills?.ToList();
        if (classSkills is not null)
        {
            if (classSkills.Count != cls.SkillChoices.Count || classSkills.Distinct().Count() != classSkills.Count) p.Add($"{cls.Name} chooses exactly {cls.SkillChoices.Count} different skills.");
            foreach (var s in classSkills)
            {
                if (!cls.SkillChoices.From.Contains(s)) p.Add($"{s} is not a {cls.Name} skill.");
                else if (bg.SkillProficiencies.Contains(s)) p.Add($"{s} is already granted by the {bg.Name} background; choose another skill.");
            }
        }
        var classPkg = cls.EquipmentPackages.Find(e => e.Id == (spec.EquipmentPackage ?? cls.Defaults.EquipmentPackage));
        if (classPkg is null && cls.EquipmentPackages.Count > 0) p.Add($"Unknown {cls.Name} equipment package '{spec.EquipmentPackage}'.");
        var bgPkg = bg.EquipmentPackages.Find(e => e.Id == (spec.BackgroundPackage ?? "a"));
        if (bgPkg is null && bg.EquipmentPackages.Count > 0) p.Add($"Unknown {bg.Name} equipment package '{spec.BackgroundPackage}'.");
        if (spec.Subclass is not null && cls.Subclasses.All(s => s.Id != spec.Subclass)) p.Add($"Unknown {cls.Name} subclass '{spec.Subclass}'.");
        if (p.Count > 0) return null;

        var c = new Creature
        {
            Id = spec.Id, Name = string.IsNullOrWhiteSpace(spec.Name) ? spec.Id : spec.Name, Kind = spec.Kind, PlayerControlled = spec.PlayerControlled,
            SpeciesId = species.Id, LineageId = lineage?.Id, ClassId = cls.Id, BackgroundId = bg.Id, Level = 1,
            Size = size, CreatureType = species.CreatureType, Abilities = scores, ProficiencyBonus = rules.ProficiencyForLevel(1),
            Speed = lineage?.Speed ?? species.Speed, HitDie = cls.HitDie, Attitude = Attitude.Friendly,
        };
        c.Languages.Add("common");
        c.SaveProficiencies.AddRange(cls.SaveProficiencies);
        c.WeaponTraining.AddRange(cls.WeaponTraining);
        c.ArmorTraining.AddRange(cls.ArmorTraining);
        c.ToolProficiencies.AddRange(cls.ToolProficiencies);
        if (bg.ToolProficiency is not null && !c.ToolProficiencies.Contains(bg.ToolProficiency)) c.ToolProficiencies.Add(bg.ToolProficiency);
        c.SkillProficiencies.AddRange(bg.SkillProficiencies);
        if (cls.Spellcasting is { } sc) c.SpellcastingAbility = sc.Ability;

        var choices = new Dictionary<string, string>(spec.FeatureChoices);
        foreach (var (k, v) in bg.FeatChoices) choices.TryAdd($"{bg.Feat}.{k}", v);
        var build = new Context(rules, c, cls, choices, p) { Spec = spec };

        // Class skills first (so that "any skill" grants do not collide with them), then traits, feat and class features.
        if (classSkills is null)
            classSkills = cls.Defaults.Skills.Concat(cls.SkillChoices.From).Where(s => !c.SkillProficiencies.Contains(s)).Distinct().Take(cls.SkillChoices.Count).ToList();
        c.SkillProficiencies.AddRange(classSkills);
        foreach (var t in species.Traits) build.Gain(t);
        foreach (var t in lineage?.Traits ?? new()) build.Gain(t);
        build.Gain(bg.Feat);
        foreach (var f in cls.FeaturesAt(1)) build.Gain(f);
        if (cls.SubclassLevel <= 1 && cls.Subclasses.Count > 0) c.SubclassId = spec.Subclass ?? cls.Subclasses[0].Id;
        if (lineage is not null)
            foreach (var cantrip in lineage.Cantrips) if (!c.Cantrips.Contains(cantrip)) c.Cantrips.Add(cantrip);
        build.ApplyLineageSpells();
        build.UpdateSpellcasting();
        build.UpdateWeaponMasteries(spec.WeaponMasteries);
        build.RefreshResources();
        if (p.Count > 0) return null;

        // Hit points at level 1: the Hit Die maximum + Constitution modifier (SRD 5.2.1 p.23).
        c.MaxHp = Math.Max(1, cls.HitDie + c.Mod(Ability.Con)) + Stats.FeatureHpBonus(rules, c);
        c.Hp = c.MaxHp;

        // Equipment.
        double gp = 0;
        foreach (var pkg in new[] { classPkg, bgPkg })
        {
            if (pkg is null) continue;
            foreach (var it in pkg.Items) c.AddItem(it.Item, it.Qty);
            gp += pkg.Gp;
        }
        c.CoinsCp = (long)Math.Round(gp * 100);
        Equipment.AutoEquip(rules, c);

        for (int lvl = 2; lvl <= spec.Level; lvl++)
        {
            c.Xp = rules.XpForLevel(lvl);
            var lp = Progression.LevelUp(rules, c, new LevelUpChoices { Subclass = spec.Subclass, FeatureChoices = choices });
            if (lp.Count > 0) { p.AddRange(lp); return null; }
        }
        c.Hp = c.MaxHp;
        return c;
    }

    private static Dictionary<Ability, int> DefaultIncreases(AbilityScores scores, BackgroundDef bg, ClassDef cls)
    {
        // +2 to the background ability the class values most (primary abilities first, then Constitution, then the highest score), +1 to the next.
        var order = bg.AbilityScores
            .OrderByDescending(a => cls.PrimaryAbilities.Contains(a) ? 2 : a == Ability.Con ? 1 : 0)
            .ThenByDescending(scores.Get).ThenBy(a => (int)a).ToList();
        var inc = new Dictionary<Ability, int>();
        if (order.Count >= 2) { inc[order[0]] = 2; inc[order[1]] = 1; }
        return inc;
    }

    /// <summary>Shared feature-granting logic for creation and level-up.</summary>
    internal sealed class Context
    {
        private readonly Rulepack _rules;
        private readonly Creature _c;
        private readonly ClassDef _cls;
        private readonly Dictionary<string, string> _choices;
        private readonly List<string> _problems;
        public CharacterSpec? Spec { get; init; }
        public LevelUpChoices? LevelUp { get; init; }

        public Context(Rulepack rules, Creature c, ClassDef cls, Dictionary<string, string> choices, List<string> problems)
        {
            _rules = rules; _c = c; _cls = cls; _choices = choices; _problems = problems;
        }

        private string? Choice(string key) =>
            _choices.TryGetValue(key, out var v) ? v : _cls.Defaults.FeatureChoices.TryGetValue(key, out var d) ? d : null;

        private void Record(string key, string value) => _c.FeatureChoices[key] = value;

        public void Gain(string featureId)
        {
            if (!_rules.Features.TryGetValue(featureId, out var f)) { _problems.Add($"Unknown feature '{featureId}'."); return; }
            if (featureId == "ability_score_improvement") { AbilityScoreImprovement(); return; }
            if (_c.Features.Contains(featureId)) return;
            _c.Features.Add(featureId);

            if (f.Options.Count > 0)
            {
                bool Open(string id) => !_c.Features.Contains(id) && (!_rules.Features.TryGetValue(id, out var o) || o.Requires is null || _c.Features.Contains(o.Requires));
                string? wanted = Choice(featureId);
                // Something already known, or out of reach, gives way to the first option that is open.
                if (wanted is null || f.Options.Contains(wanted) && !Open(wanted)) wanted = f.Options.Find(Open) ?? f.Options[0];
                string pick = wanted;
                if (!f.Options.Contains(pick)) _problems.Add($"'{pick}' is not an option of {f.Name}.");
                else { Record(featureId, pick); Gain(pick); }
            }
            if (f.Grants is { } g)
            {
                foreach (var s in g.Skills) AddOnce(_c.SkillProficiencies, s);
                foreach (var t in g.Tools) AddOnce(_c.ToolProficiencies, t);
                foreach (var s in g.Saves) if (!_c.SaveProficiencies.Contains(s)) _c.SaveProficiencies.Add(s);
                foreach (var w in g.WeaponTraining) AddOnce(_c.WeaponTraining, w);
                foreach (var a in g.ArmorTraining) AddOnce(_c.ArmorTraining, a);
                foreach (var s in g.Cantrips) AddOnce(_c.Cantrips, s);
                foreach (var s in g.Spells) AddOnce(_c.AlwaysPrepared, s);
                foreach (var (s, pool) in g.FreeSpells) { AddOnce(_c.AlwaysPrepared, s); _c.FreeSpells[s] = pool; }
                foreach (var l in g.Languages) AddOnce(_c.Languages, l);
                if (g.SkillChoice is { } sc) ChooseSkills(f, sc);
                if (g.ExpertiseCount > 0) ChooseExpertise(f, g.ExpertiseCount, null);
                if (g.FeatChoice is { } cat)
                {
                    var feats = _rules.Features.Values.Where(x => x.Kind == "feat" && x.Category == cat).OrderBy(x => x.Id, StringComparer.Ordinal).ToList();
                    string? pick = Choice(featureId) ?? (cat == "origin" ? "skilled" : null);
                    var feat = feats.Find(x => x.Id == pick) ?? (pick is null ? feats.FirstOrDefault(x => !_c.Features.Contains(x.Id)) : null);
                    if (feat is null) _problems.Add($"'{pick}' is not a {cat} feat.");
                    else { Record(featureId, feat.Id); Gain(feat.Id); }
                }
            }
            switch (featureId)
            {
                case "magic_initiate": MagicInitiate(); break;
                case "pact_of_the_blade":
                    if (_c.ItemCount("longsword") == 0) _c.Inventory.Add(new ItemStack { ItemId = "longsword", Qty = 1 });
                    break;
                case "scholar": ChooseExpertise(f, 1, new[] { "arcana", "history", "investigation", "medicine", "nature", "religion" }); break;
                case "thaumaturge" or "magician": ExtraCantrip(); break;
            }
        }

        private static void AddOnce(List<string> list, string v) { if (!list.Contains(v)) list.Add(v); }

        private IEnumerable<string> SplitChoice(string key) =>
            (Choice(key) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        private void ChooseSkills(FeatureDef f, SkillChoice sc)
        {
            var pool = sc.From.Count > 0 ? sc.From : _rules.Skills.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            var picked = new List<string>();
            foreach (var s in SplitChoice(f.Id))
            {
                if (_rules.Items.ContainsKey(s) && sc.From.Count == 0 && f.Id == "skilled") { AddOnce(_c.ToolProficiencies, s); picked.Add(s); continue; }
                if (!pool.Contains(s)) { _problems.Add($"{s} cannot be chosen for {f.Name}."); continue; }
                if (_c.SkillProficiencies.Contains(s)) { _problems.Add($"{_c.Name} is already proficient in {s}; choose another skill for {f.Name}."); continue; }
                _c.SkillProficiencies.Add(s); picked.Add(s);
            }
            if (picked.Count > sc.Count) _problems.Add($"{f.Name} grants only {sc.Count} choice(s).");
            // Fill what was left open: class default skills first (they are the class's priorities), then anything in the pool.
            var auto = _cls.Defaults.Skills.Concat(new[] { "perception", "stealth", "athletics", "insight" }).Concat(pool);
            foreach (var s in auto)
            {
                if (picked.Count >= sc.Count) break;
                if (!pool.Contains(s) || _c.SkillProficiencies.Contains(s)) continue;
                _c.SkillProficiencies.Add(s); picked.Add(s);
            }
            Record(f.Id, string.Join(",", picked));
        }

        private void ChooseExpertise(FeatureDef f, int count, string[]? among)
        {
            var wanted = (f.Id == "expertise" ? Spec?.Expertise : null) ?? SplitChoice(f.Id).ToList();
            var picked = new List<string>();
            foreach (var s in wanted)
            {
                if (!_c.SkillProficiencies.Contains(s)) { _problems.Add($"Expertise requires proficiency in {s}."); continue; }
                if (among is not null && !among.Contains(s)) { _problems.Add($"{s} cannot be chosen for {f.Name}."); continue; }
                if (_c.Expertise.Contains(s)) { _problems.Add($"{_c.Name} already has Expertise in {s}."); continue; }
                _c.Expertise.Add(s); picked.Add(s);
            }
            if (picked.Count > count) _problems.Add($"{f.Name} grants Expertise in only {count} skill(s).");
            foreach (var s in _cls.Defaults.Expertise.Concat(among ?? Array.Empty<string>()).Concat(_c.SkillProficiencies.ToList()))
            {
                if (picked.Count >= count) break;
                if (!_c.SkillProficiencies.Contains(s) || _c.Expertise.Contains(s)) continue;
                if (among is not null && !among.Contains(s)) continue;
                _c.Expertise.Add(s); picked.Add(s);
            }
            Record(f.Id, string.Join(",", picked));
        }

        private static readonly Dictionary<string, (Ability Ability, string[] Cantrips, string[] Spells)> InitiateDefaults = new()
        {
            ["cleric"] = (Ability.Wis, new[] { "guidance", "sacred_flame", "light", "thaumaturgy" }, new[] { "healing_word", "bless", "cure_wounds" }),
            ["wizard"] = (Ability.Int, new[] { "fire_bolt", "light", "mage_hand", "ray_of_frost", "prestidigitation" }, new[] { "shield", "mage_armor", "magic_missile", "sleep" }),
            ["druid"] = (Ability.Wis, new[] { "guidance", "poison_spray" }, new[] { "healing_word", "cure_wounds", "faerie_fire" }),
        };

        /// <summary>Magic Initiate (SRD 5.2.1 p.87): two cantrips and one level 1 spell from a class list; the spell is always prepared with one free casting per Long Rest.</summary>
        private void MagicInitiate()
        {
            string list = Choice("magic_initiate.spell_list") ?? "wizard";
            if (!InitiateDefaults.TryGetValue(list, out var d)) { _problems.Add($"Magic Initiate list must be cleric, druid or wizard, not '{list}'."); return; }
            Record("magic_initiate.spell_list", list);
            // A class's own cantrip picks take precedence so the feat never duplicates them.
            var reserved = new HashSet<string>(Spec?.Cantrips ?? _cls.Defaults.Cantrips.Take(_cls.Spellcasting?.CantripsKnown.FirstOrDefault() ?? 0).ToList());
            var cantrips = SplitChoice("magic_initiate.cantrips").ToList();
            foreach (var s in cantrips)
                if (!_rules.Spells.TryGetValue(s, out var sp) || sp.Level != 0 || !sp.Classes.Contains(list)) _problems.Add($"{s} is not a {list} cantrip.");
            foreach (var s in d.Cantrips.Concat(_rules.Spells.Values.Where(x => x.Level == 0 && x.Classes.Contains(list)).Select(x => x.Id).OrderBy(x => x, StringComparer.Ordinal)))
            {
                if (cantrips.Count >= 2) break;
                if (!cantrips.Contains(s) && !reserved.Contains(s) && !_c.Cantrips.Contains(s) && _rules.Spells.ContainsKey(s)) cantrips.Add(s);
            }
            if (cantrips.Count > 2) _problems.Add("Magic Initiate grants two cantrips.");
            foreach (var s in cantrips) AddOnce(_c.Cantrips, s);
            string? spell = Choice("magic_initiate.spell");
            if (spell is not null && (!_rules.Spells.TryGetValue(spell, out var sdef) || sdef.Level != 1 || !sdef.Classes.Contains(list))) { _problems.Add($"{spell} is not a level 1 {list} spell."); spell = null; }
            var reservedSpells = new HashSet<string>(Spec?.PreparedSpells ?? _cls.Defaults.PreparedSpells);
            spell ??= d.Spells.FirstOrDefault(s => _rules.Spells.ContainsKey(s) && !reservedSpells.Contains(s)) ?? d.Spells.FirstOrDefault(s => _rules.Spells.ContainsKey(s));
            if (spell is not null)
            {
                AddOnce(_c.AlwaysPrepared, spell);
                _c.FreeSpells[spell] = "magic_initiate";
                Record("magic_initiate.spell", spell);
            }
            Record("magic_initiate.cantrips", string.Join(",", cantrips));
            // Simplification: the feat's spells use the character's class spellcasting ability when it has one (see README, Deviations).
            _c.SpellcastingAbility ??= d.Ability;
        }

        private void ExtraCantrip()
        {
            string? pick = Choice("thaumaturge.cantrip");
            pick ??= _rules.Spells.Values.Where(s => s.Level == 0 && s.Classes.Contains(_cls.Id)).Select(s => s.Id)
                .OrderBy(s => s, StringComparer.Ordinal).FirstOrDefault(s => !_c.Cantrips.Contains(s) && !_cls.Defaults.Cantrips.Take(3).Contains(s));
            if (pick is null) return;
            if (!_rules.Spells.TryGetValue(pick, out var sp) || sp.Level != 0) { _problems.Add($"{pick} is not a cantrip."); return; }
            AddOnce(_c.Cantrips, pick);
            Record("thaumaturge.cantrip", pick);
        }

        private void AbilityScoreImprovement()
        {
            if (LevelUp?.Feat is { } feat) { Gain(feat); return; }
            var asi = LevelUp?.Asi ?? new List<Ability>();
            if (asi.Count == 0)
            {
                // Default: +2 to the class's first choice unless that would pass 20; then split +1/+1.
                var order = _cls.Defaults.AsiOrder.Concat(_cls.PrimaryAbilities).Concat(new[] { Ability.Con, Ability.Dex, Ability.Wis }).Distinct().ToList();
                var first = order.FirstOrDefault(a => _c.Abilities.Get(a) <= 18, order.First(a => _c.Abilities.Get(a) < 20));
                if (_c.Abilities.Get(first) <= 18) asi.Add(first);
                else { asi.Add(first); asi.Add(order.First(a => a != first && _c.Abilities.Get(a) < 20)); }
            }
            int each = asi.Count == 1 ? 2 : 1;
            foreach (var a in asi)
            {
                if (_c.Abilities.Get(a) + each > 20) { _problems.Add($"{a} cannot be raised above 20."); continue; }
                _c.Abilities.Set(a, _c.Abilities.Get(a) + each);
            }
        }

        /// <summary>Lineage spells gained at character levels 3 and 5: always prepared, one free casting per Long Rest.</summary>
        public void ApplyLineageSpells()
        {
            if (_c.SpeciesId is null || _c.LineageId is null || !_rules.Species.TryGetValue(_c.SpeciesId, out var sp)) return;
            var lin = sp.Lineages.Find(l => l.Id == _c.LineageId);
            if (lin is null) return;
            foreach (var (lvl, spell) in lin.SpellsByLevel)
            {
                if (!int.TryParse(lvl, out int at) || _c.Level < at || _c.AlwaysPrepared.Contains(spell)) continue;
                _c.AlwaysPrepared.Add(spell);
                string pool = "lineage:" + spell;
                _c.FreeSpells[spell] = pool;
                _c.Resources[pool] = new ResourcePool { Current = 1, Max = 1, Recharge = "long_rest" };
                _c.SpellcastingAbility ??= new[] { Ability.Cha, Ability.Wis, Ability.Int }.MaxBy(a => _c.Mod(a));
            }
        }

        private static int At(List<int> table, int level) => table.Count == 0 ? 0 : table[Math.Clamp(level - 1, 0, table.Count - 1)];

        /// <summary>Brings cantrips, spellbook, prepared spells and spell slots up to the current level's numbers.</summary>
        public void UpdateSpellcasting()
        {
            if (_cls.Spellcasting is not { } sc) return;
            int level = _c.Level;
            var d = _cls.Defaults;
            bool creating = Spec is not null && level == 1;
            var slots = sc.Slots[Math.Clamp(level - 1, 0, sc.Slots.Count - 1)];
            int maxSpellLevel = slots.Count;
            bool OnList(string id, int minLevel, int maxLevel) =>
                _rules.Spells.TryGetValue(id, out var s) && s.Classes.Contains(_cls.Id) && s.Level >= minLevel && s.Level <= maxLevel;

            // Cantrips (those from feats and lineages do not count against the class number).
            int extra = _c.Cantrips.Count(s => !OnList(s, 0, 0)) + CantripsFromOtherSources();
            var explicitCantrips = creating ? Spec!.Cantrips : LevelUp?.NewCantrips;
            int classKnown() => _c.Cantrips.Count - CountNonClassCantrips();
            int want = At(sc.CantripsKnown, level);
            if (explicitCantrips is not null)
                foreach (var s in explicitCantrips)
                {
                    if (!OnList(s, 0, 0)) _problems.Add($"{s} is not a {_cls.Name} cantrip.");
                    else if (_c.Cantrips.Contains(s)) _problems.Add($"{_c.Name} already knows {s}.");
                    else if (classKnown() >= want) _problems.Add($"{_cls.Name} level {level} knows only {want} cantrips.");
                    else { _c.Cantrips.Add(s); _classCantrips.Add(s); }
                }
            foreach (var s in d.Cantrips.Concat(_rules.Spells.Values.Where(x => OnList(x.Id, 0, 0)).Select(x => x.Id).OrderBy(x => x, StringComparer.Ordinal)))
            {
                if (classKnown() >= want) break;
                if (_c.Cantrips.Contains(s) || !OnList(s, 0, 0)) continue;
                _c.Cantrips.Add(s); _classCantrips.Add(s);
            }

            // Spellbook (Wizard): 6 spells at level 1, +2 per level, of levels the wizard has slots for.
            if (sc.Spellbook)
            {
                int target = sc.SpellbookStart + sc.SpellbookPerLevel * (level - 1);
                var explicitBook = creating ? Spec!.Spellbook : LevelUp?.NewSpellbookSpells;
                if (explicitBook is not null)
                    foreach (var s in explicitBook)
                    {
                        if (!OnList(s, 1, maxSpellLevel)) _problems.Add($"{s} cannot be added to the spellbook at level {level}.");
                        else if (_c.Spellbook.Contains(s)) _problems.Add($"{s} is already in the spellbook.");
                        else if (_c.Spellbook.Count >= target) _problems.Add($"The spellbook holds only {target} spells at level {level}.");
                        else _c.Spellbook.Add(s);
                    }
                foreach (var s in d.Spellbook.Concat(d.PreparedSpells).Concat(d.SpellPriority).Concat(_rules.Spells.Values.OrderBy(x => x.Level).ThenBy(x => x.Id, StringComparer.Ordinal).Select(x => x.Id)))
                {
                    if (_c.Spellbook.Count >= target) break;
                    if (!_c.Spellbook.Contains(s) && OnList(s, 1, maxSpellLevel)) _c.Spellbook.Add(s);
                }
            }

            // Prepared spells.
            bool Preparable(string s) => OnList(s, 1, maxSpellLevel) && (!sc.Spellbook || _c.Spellbook.Contains(s));
            int prepared = At(sc.Prepared, level);
            var explicitPrepared = creating ? Spec!.PreparedSpells : LevelUp?.NewPreparedSpells;
            if (explicitPrepared is not null)
                foreach (var s in explicitPrepared)
                {
                    if (!Preparable(s)) _problems.Add($"{_c.Name} cannot prepare {s}.");
                    else if (_c.PreparedSpells.Contains(s)) _problems.Add($"{s} is already prepared.");
                    else if (_c.PreparedSpells.Count >= prepared) _problems.Add($"{_cls.Name} level {level} prepares only {prepared} spells.");
                    else _c.PreparedSpells.Add(s);
                }
            // Always-prepared spells are free: drop them from the counted list and refill.
            _c.PreparedSpells.RemoveAll(s => _c.AlwaysPrepared.Contains(s));
            var pool = d.PreparedSpells.Concat(d.SpellPriority.OrderByDescending(s => _rules.Spells.TryGetValue(s, out var x) && x.Level == maxSpellLevel ? 1 : 0))
                .Concat(sc.Spellbook ? _c.Spellbook : _rules.Spells.Values.OrderBy(x => x.Level).ThenBy(x => x.Id, StringComparer.Ordinal).Select(x => x.Id));
            foreach (var s in pool.ToList())
            {
                if (_c.PreparedSpells.Count >= prepared) break;
                if (_c.PreparedSpells.Contains(s) || _c.AlwaysPrepared.Contains(s) || !Preparable(s)) continue;
                _c.PreparedSpells.Add(s);
            }

            // Slots: raise maximums and grant the new slots.
            for (int i = 0; i < slots.Count; i++)
            {
                string key = Creature.SlotKey(i + 1);
                if (!_c.Resources.TryGetValue(key, out var r)) _c.Resources[key] = new ResourcePool { Current = slots[i], Max = slots[i], Recharge = sc.Pact ? "short_rest" : "long_rest" };
                else { r.Current = Math.Min(slots[i], r.Current + Math.Max(0, slots[i] - r.Max)); r.Max = slots[i]; }
            }
            _ = extra;
        }

        private readonly List<string> _classCantrips = new();
        private int CantripsFromOtherSources() => 0;

        /// <summary>Cantrips that do not count against the class's number: feat, lineage and Thaumaturge picks.</summary>
        private int CountNonClassCantrips()
        {
            var free = new HashSet<string>();
            foreach (var s in (_c.FeatureChoices.GetValueOrDefault("magic_initiate.cantrips") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)) free.Add(s);
            if (_c.FeatureChoices.TryGetValue("thaumaturge.cantrip", out var t)) free.Add(t);
            foreach (var id in _c.Features)
                if ((id == "pact_of_the_tome" || id.StartsWith("land_", StringComparison.Ordinal) && _rules.Features.ContainsKey(id) || _rules.Features.TryGetValue(id, out var trait) && trait.Kind == "species_trait") && _rules.Features[id].Grants is { } g) free.UnionWith(g.Cantrips);
            if (_c.SpeciesId is not null && _c.LineageId is not null && _rules.Species.TryGetValue(_c.SpeciesId, out var sp))
                foreach (var s in sp.Lineages.Find(l => l.Id == _c.LineageId)?.Cantrips ?? new()) free.Add(s);
            return _c.Cantrips.Count(free.Contains);
        }

        public void UpdateWeaponMasteries(List<string>? chosen)
        {
            int count = At(_cls.WeaponMasteryCount, _c.Level);
            if (count == 0 || !_c.HasFeature("weapon_mastery")) return;
            if (chosen is not null)
            {
                _c.WeaponMasteries.Clear();
                foreach (var w in chosen)
                {
                    if (!_rules.Weapons.TryGetValue(w, out var def) || def.Mastery is null) _problems.Add($"'{w}' is not a weapon with a mastery property.");
                    else if (!Stats.TrainedWith(_c, def)) _problems.Add($"{_c.Name} is not trained with the {def.Name}.");
                    else if (_c.WeaponMasteries.Contains(w)) _problems.Add($"{def.Name} mastery chosen twice.");
                    else _c.WeaponMasteries.Add(w);
                }
                if (_c.WeaponMasteries.Count > count) _problems.Add($"{_cls.Name} level {_c.Level} can master only {count} kinds of weapons.");
            }
            foreach (var w in _cls.Defaults.WeaponMasteries.Concat(_c.Inventory.Select(i => i.ItemId)).ToList())
            {
                if (_c.WeaponMasteries.Count >= count) break;
                if (_c.WeaponMasteries.Contains(w) || !_rules.Weapons.TryGetValue(w, out var def) || def.Mastery is null || !Stats.TrainedWith(_c, def)) continue;
                _c.WeaponMasteries.Add(w);
            }
        }

        /// <summary>Creates or resizes the resource pools of every feature for the current level, and the Hit Dice pool.</summary>
        public void RefreshResources()
        {
            foreach (var fid in _c.Features)
            {
                if (!_rules.Features.TryGetValue(fid, out var f) || f.Resource is not { } spec) continue;
                int max = spec.MaxFrom is { } from ? Math.Max(1, Stats.Named(_c, from))
                    : spec.MaxByLevel.Count == 0 ? 1 : spec.MaxByLevel[Math.Clamp(_c.Level - 1, 0, spec.MaxByLevel.Count - 1)];
                if (!_c.Resources.TryGetValue(spec.Id, out var pool))
                    _c.Resources[spec.Id] = new ResourcePool { Current = max, Max = max, Recharge = spec.Recharge, ShortRestRegain = spec.ShortRestRegain };
                else { pool.Current += Math.Max(0, max - pool.Max); pool.Max = max; }
            }
            // Font of Inspiration (Bard 5): the dice come back on a Short Rest too.
            if (_c.HasFeature("font_of_inspiration") && _c.Resources.TryGetValue(Inspiration.Key, out var dice)) dice.Recharge = "short_rest";
            if (!_c.Resources.TryGetValue("hit_dice", out var hd))
                _c.Resources["hit_dice"] = new ResourcePool { Current = _c.Level, Max = _c.Level, Recharge = "long_rest" };
            else { hd.Current += Math.Max(0, _c.Level - hd.Max); hd.Max = _c.Level; }
        }
    }
}

/// <summary>Equipment helpers outside combat.</summary>
public static class Equipment
{
    /// <summary>Puts on the best armor the creature is trained with, a shield if it helps, and its best weapons.</summary>
    public static void AutoEquip(Rulepack rules, Creature c)
    {
        ArmorDef? best = null;
        int bestAc = 10 + c.Mod(Ability.Dex);
        foreach (var st in c.Inventory)
        {
            if (!rules.Armor.TryGetValue(st.ItemId, out var a) || a.Category == "shield" || !c.ArmorTraining.Contains(a.Category)) continue;
            if (a.StrengthRequired is int need && c.Abilities.Str < need) continue;
            int ac = a.BaseAc + Math.Min(c.Mod(Ability.Dex), a.DexCap ?? 99);
            if (ac > bestAc) { best = a; bestAc = ac; }
        }
        c.Equipped.Armor = best?.Id;

        var weapons = c.Inventory.Select(s => rules.Weapons.GetValueOrDefault(s.ItemId)).Where(w => w is not null && Stats.TrainedWith(c, w)).Cast<WeaponDef>().ToList();
        double Score(WeaponDef w)
        {
            var dice = Dm.Core.Common.DiceExpr.TryParse(w.Damage, out var d) ? d.Average : 1;
            int mod = w.Ranged ? c.Mod(Ability.Dex) : w.Has("finesse") ? Math.Max(c.Mod(Ability.Str), c.Mod(Ability.Dex)) : c.Mod(Ability.Str);
            return dice + mod;
        }
        var melee = weapons.Where(w => !w.Ranged).OrderByDescending(Score).ThenBy(w => w.Id, StringComparer.Ordinal).ToList();
        var ranged = weapons.Where(w => w.Ranged && (w.Ammunition is null || c.ItemCount(w.Ammunition) > 0)).OrderByDescending(Score).ThenBy(w => w.Id, StringComparer.Ordinal).ToList();
        bool hasShield = c.ArmorTraining.Contains("shield") && c.Inventory.Any(s => rules.Armor.TryGetValue(s.ItemId, out var a) && a.Category == "shield");
        var main = melee.FirstOrDefault();
        // A character clearly better at range (no melee weapon, or Dexterity-based with a bow and nothing finesse) leads with the ranged weapon.
        if (main is null || (ranged.Count > 0 && Score(ranged[0]) > Score(main) + 1.5)) main = ranged.FirstOrDefault() ?? main;
        if (hasShield && main is not null && main.Has("two_handed"))
            main = melee.FirstOrDefault(w => !w.Has("two_handed")) ?? main;
        c.Equipped.MainHand = main?.Id;
        c.Equipped.Shield = hasShield && main is not null && !main.Has("two_handed")
            ? c.Inventory.Select(s => s.ItemId).First(id => rules.Armor.TryGetValue(id, out var a) && a.Category == "shield") : null;
        c.Equipped.OffHand = null;
        if (c.Equipped.Shield is null && main is not null && main.Has("light") && !main.Ranged)
        {
            // Two Light weapons: the second goes in the off hand (needs a second copy if it is the same kind).
            var off = melee.FirstOrDefault(w => w.Has("light") && (w.Id != main.Id || c.ItemCount(w.Id) >= 2));
            c.Equipped.OffHand = off?.Id;
        }
    }
}
