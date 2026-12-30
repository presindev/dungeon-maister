using System.Text.Json;
using System.Text.RegularExpressions;
using Dm.Core.Common;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules.Data;

/// <summary>Thrown when a rulepack directory cannot be loaded or fails validation.</summary>
public sealed class RulepackException : Exception
{
    public IReadOnlyList<string> Problems { get; }
    public RulepackException(IReadOnlyList<string> problems)
        : base("Rulepack is invalid:\n - " + string.Join("\n - ", problems.Take(40)) + (problems.Count > 40 ? $"\n … and {problems.Count - 40} more" : ""))
    { Problems = problems; }
}

/// <summary>
/// The static rules data: an immutable-by-convention catalogue loaded from a directory of JSON files
/// (see rulepack/srd-5.2.1/README.md for the schema). Never mutated by play; campaign state lives on creatures.
/// </summary>
public sealed partial class Rulepack
{
    public string Id { get; set; } = "";
    public string Directory { get; set; } = "";
    public Dictionary<string, SkillDef> Skills { get; } = new();
    public Dictionary<string, ConditionDef> Conditions { get; } = new();
    public Dictionary<string, WeaponDef> Weapons { get; } = new();
    public Dictionary<string, ArmorDef> Armor { get; } = new();
    public Dictionary<string, GearDef> Gear { get; } = new();
    /// <summary>Weapons, armor and gear by id (ids are unique across the three).</summary>
    public Dictionary<string, ItemDef> Items { get; } = new();
    public Dictionary<string, SpeciesDef> Species { get; } = new();
    public Dictionary<string, BackgroundDef> Backgrounds { get; } = new();
    /// <summary>Class features, species traits, feats and monster traits by id.</summary>
    public Dictionary<string, FeatureDef> Features { get; } = new();
    public Dictionary<string, ClassDef> Classes { get; } = new();
    public Dictionary<string, SpellDef> Spells { get; } = new();
    public Dictionary<string, MonsterDef> Monsters { get; } = new();
    public RuleTables Tables { get; private set; } = new();

    public static readonly string[] MasteryProperties = { "cleave", "graze", "nick", "push", "sap", "slow", "topple", "vex" };
    public static readonly string[] WeaponProperties = { "ammunition", "finesse", "heavy", "light", "loading", "reach", "thrown", "two_handed", "versatile" };

    /// <summary>Loads and validates the rulepack in <paramref name="dir"/>; throws <see cref="RulepackException"/> listing every problem.</summary>
    public static Rulepack LoadFrom(string dir)
    {
        var pack = TryLoad(dir, out var problems);
        if (problems.Count > 0 || pack is null) throw new RulepackException(problems);
        return pack;
    }

    /// <summary>Loads the rulepack and returns it together with the validation problems (empty = valid).</summary>
    public static Rulepack? TryLoad(string dir, out List<string> problems)
    {
        problems = new List<string>();
        if (!System.IO.Directory.Exists(dir))
        {
            problems.Add($"Rulepack directory '{dir}' does not exist.");
            return null;
        }
        var pack = new Rulepack { Directory = dir, Id = Path.GetFileName(dir.TrimEnd('/', '\\')) };
        pack.LoadKind(dir, "skills", pack.Skills, problems);
        pack.LoadKind(dir, "conditions", pack.Conditions, problems);
        pack.LoadKind(dir, "weapons", pack.Weapons, problems);
        pack.LoadKind(dir, "armor", pack.Armor, problems);
        pack.LoadKind(dir, "gear", pack.Gear, problems);
        pack.LoadKind(dir, "species", pack.Species, problems);
        pack.LoadKind(dir, "backgrounds", pack.Backgrounds, problems);
        pack.LoadKind(dir, "features", pack.Features, problems);
        pack.LoadKind(dir, "feats", pack.Features, problems, f => { if (f.Kind == "class_feature") f.Kind = "feat"; });
        pack.LoadKind(dir, "classes", pack.Classes, problems);
        pack.LoadKind(dir, "spells", pack.Spells, problems);
        pack.LoadKind(dir, "monsters", pack.Monsters, problems);

        string tables = Path.Combine(dir, "tables.json");
        if (File.Exists(tables))
        {
            try { pack.Tables = Json.Deserialize<RuleTables>(File.ReadAllText(tables)); }
            catch (JsonException e) { problems.Add($"tables.json: {e.Message}"); }
        }
        else problems.Add("tables.json is missing.");

        foreach (var (id, w) in pack.Weapons) pack.AddItem(id, w, problems);
        foreach (var (id, a) in pack.Armor) pack.AddItem(id, a, problems);
        foreach (var (id, g) in pack.Gear) pack.AddItem(id, g, problems);

        // Monster traits are inline feature definitions; register them so creatures can reference them by id.
        foreach (var m in pack.Monsters.Values)
            foreach (var t in m.Traits)
            {
                t.Kind = "monster_trait";
                if (t.Source.Page == 0) t.Source = m.Source;
                if (string.IsNullOrEmpty(t.Id)) { problems.Add($"monsters/{m.Id}: a trait has no id."); continue; }
                pack.Features.TryAdd(t.Id, t);
            }

        pack.LoadPatches(dir, problems);
        pack.Validate(problems);
        return pack;
    }

    /// <summary>Errata applied on top of the pinned SRD text (rules_patches.json).</summary>
    public RulesPatchFile Patches { get; private set; } = new();

    /// <summary>True when the named erratum is listed as applied.</summary>
    public bool HasPatch(string id) => Patches.Patches.Any(p => p.Id == id && p.Status == "applied");

    private void LoadPatches(string dir, List<string> problems)
    {
        string file = Path.Combine(dir, "rules_patches.json");
        if (!File.Exists(file)) return;
        try { Patches = Json.Deserialize<RulesPatchFile>(File.ReadAllText(file)); }
        catch (JsonException e) { problems.Add($"rules_patches.json: {e.Message}"); return; }
        foreach (var p in Patches.Patches)
        {
            if (string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Summary)) { problems.Add("rules_patches.json: every patch needs an id and a summary."); continue; }
            if (p.AppliesTo != "data" || p.Status != "applied" || p.Set is null) continue;
            // Data patches: "spells/<id>" with a set of top-level string fields. Only the fields below are patchable.
            var parts = p.Target.Split('/');
            if (parts.Length != 2 || parts[0] != "spells") { problems.Add($"rules_patches.json/{p.Id}: unsupported data target '{p.Target}'."); continue; }
            if (!Spells.TryGetValue(parts[1], out var spell)) continue;   // the record is not in this pack (yet)
            foreach (var (field, value) in p.Set)
            {
                if (field == "school") spell.School = value;
                else problems.Add($"rules_patches.json/{p.Id}: field '{field}' cannot be patched.");
            }
        }
    }

    private void AddItem(string id, ItemDef item, List<string> problems)
    {
        if (!Items.TryAdd(id, item)) problems.Add($"Item id '{id}' is defined more than once across weapons/armor/gear.");
    }

    private void LoadKind<T>(string dir, string kind, Dictionary<string, T> into, List<string> problems, Action<T>? fix = null) where T : Record
    {
        var files = new List<string>();
        string single = Path.Combine(dir, kind + ".json");
        if (File.Exists(single)) files.Add(single);
        string sub = Path.Combine(dir, kind);
        if (System.IO.Directory.Exists(sub))
            files.AddRange(System.IO.Directory.GetFiles(sub, "*.json").OrderBy(f => f, StringComparer.Ordinal));
        foreach (var file in files)
        {
            string label = Path.GetRelativePath(dir, file);
            List<T>? records;
            try { records = JsonSerializer.Deserialize<List<T>>(File.ReadAllText(file), Json.Options); }
            catch (JsonException e) { problems.Add($"{label}: {e.Message}"); continue; }
            foreach (var r in records ?? new List<T>())
            {
                if (string.IsNullOrWhiteSpace(r.Id)) { problems.Add($"{label}: a record has no id (name '{r.Name}')."); continue; }
                fix?.Invoke(r);
                if (!into.TryAdd(r.Id, r)) problems.Add($"{label}: duplicate id '{r.Id}'.");
            }
        }
    }

    // ---------- lookups ----------

    private static T Need<T>(Dictionary<string, T> d, string id, string what) =>
        d.TryGetValue(id, out var v) ? v : throw new KeyNotFoundException($"Unknown {what} id '{id}'.");

    public SkillDef Skill(string id) => Need(Skills, id, "skill");
    public ConditionDef Condition(string id) => Need(Conditions, id, "condition");
    public WeaponDef Weapon(string id) => Need(Weapons, id, "weapon");
    public ItemDef Item(string id) => Need(Items, id, "item");
    public SpeciesDef SpeciesOf(string id) => Need(Species, id, "species");
    public BackgroundDef Background(string id) => Need(Backgrounds, id, "background");
    public FeatureDef Feature(string id) => Need(Features, id, "feature");
    public ClassDef Class(string id) => Need(Classes, id, "class");
    public SpellDef Spell(string id) => Need(Spells, id, "spell");
    public MonsterDef Monster(string id) => Need(Monsters, id, "monster");

    public int ProficiencyForLevel(int level) =>
        Tables.ProficiencyByLevel.Count == 0 ? 2 + (Math.Max(1, level) - 1) / 4
        : Tables.ProficiencyByLevel[Math.Clamp(level - 1, 0, Tables.ProficiencyByLevel.Count - 1)];

    /// <summary>The level a character with this much XP has earned (SRD 5.2.1 p.23, Character Advancement).</summary>
    public int LevelForXp(int xp)
    {
        int level = 1;
        for (int i = 0; i < Tables.XpThresholds.Count; i++)
            if (xp >= Tables.XpThresholds[i]) level = i + 1;
        return level;
    }

    public int XpForLevel(int level) =>
        Tables.XpThresholds.Count == 0 ? 0 : Tables.XpThresholds[Math.Clamp(level - 1, 0, Tables.XpThresholds.Count - 1)];

    public int XpForCr(string cr) => Tables.CrXp.TryGetValue(cr, out var xp) ? xp : 0;

    // ---------- validation ----------

    private static readonly Regex IdPattern = new("^[a-z0-9]+(_[a-z0-9]+)*$", RegexOptions.Compiled);

    private void Validate(List<string> p)
    {
        void CheckRecord(string kind, Record r)
        {
            if (!IdPattern.IsMatch(r.Id)) p.Add($"{kind}/{r.Id}: id must be snake_case.");
            if (string.IsNullOrWhiteSpace(r.Name)) p.Add($"{kind}/{r.Id}: name is missing.");
            if (r.Source.Page <= 0) p.Add($"{kind}/{r.Id}: source.page is missing.");
        }
        void Ref<T>(Dictionary<string, T> d, string? id, string what, string where)
        {
            if (!string.IsNullOrEmpty(id) && !d.ContainsKey(id)) p.Add($"{where}: unknown {what} '{id}'.");
        }
        void Dice(string? dice, string where)
        {
            if (dice is not null && !DiceExpr.TryParse(dice, out _)) p.Add($"{where}: invalid dice '{dice}'.");
        }
        void DamageType(string? type, string where)
        {
            if (string.IsNullOrEmpty(type) || type == "all" || Tables.DamageTypes.Count == 0) return;
            if (!Tables.DamageTypes.Contains(type)) p.Add($"{where}: unknown damage type '{type}'.");
        }
        void Mods(IEnumerable<Modifier>? mods, string where)
        {
            foreach (var m in mods ?? Enumerable.Empty<Modifier>())
            {
                Dice(m.Dice, where);
                if (m.Stat is ModStat.Resistance or ModStat.Immunity or ModStat.Vulnerability)
                {
                    if (string.IsNullOrEmpty(m.DamageType)) p.Add($"{where}: {m.Stat} modifier needs damage_type.");
                    DamageType(m.DamageType, where);
                }
                if (m.Condition is not null) Ref(Conditions, m.Condition, "condition", where);
                foreach (var s in m.Skills ?? new()) if (s != "$skill") Ref(Skills, s, "skill", where);
            }
        }
        void Effects(IEnumerable<Effect>? effects, string where)
        {
            foreach (var e in effects ?? Enumerable.Empty<Effect>())
            {
                foreach (var problem in EffectExecutor.ValidateShape(e)) p.Add($"{where}: {problem}");
                Dice(e.Dice, where);
                Dice(e.Scaling?.DicePerSlotLevel, where);
                if (e.Type == EffectType.Damage) DamageType(e.DamageType, where);
                if (e.Condition is not null) Ref(Conditions, e.Condition, "condition", where);
                Mods(e.Modifiers, where);
                Effects(e.OnHit, where);
                Effects(e.OnFail, where);
                if (e.SaveEnds?.Escalate is { } esc) Effects(new[] { esc }, where);
                if (e.Summon?.Attack is { } sa) Effects(new[] { sa }, where);
            }
        }
        void Feature(FeatureDef f, string where)
        {
            Mods(f.Modifiers, where);
            if (f.Grants is { } g)
            {
                foreach (var s in g.Skills) Ref(Skills, s, "skill", where);
                foreach (var s in g.SkillChoice?.From ?? new()) Ref(Skills, s, "skill", where);
                foreach (var s in g.Cantrips) Ref(Spells, s, "spell", where);
                foreach (var s in g.Spells.Concat(g.FreeSpells.Keys)) Ref(Spells, s, "spell", where);
            }
            foreach (var o in f.Options) Ref(Features, o, "feature", where);
            foreach (var a in f.Actions) Effects(a.Effects, $"{where}/{a.Id}");
        }
        void Packages(IEnumerable<EquipmentPackage> packages, string where)
        {
            foreach (var pk in packages)
                foreach (var i in pk.Items) Ref(Items, i.Item, "item", $"{where}/package {pk.Id}");
        }

        foreach (var s in Skills.Values) CheckRecord("skills", s);
        foreach (var c in Conditions.Values)
        {
            CheckRecord("conditions", c);
            foreach (var i in c.Rules.Implies) Ref(Conditions, i, "condition", $"conditions/{c.Id}");
        }
        foreach (var w in Weapons.Values)
        {
            string where = $"weapons/{w.Id}";
            CheckRecord("weapons", w);
            Dice(w.Damage, where);
            Dice(w.VersatileDamage, where);
            DamageType(w.DamageType, where);
            foreach (var prop in w.Properties)
                if (!WeaponProperties.Contains(prop)) p.Add($"{where}: unknown property '{prop}'.");
            if (w.Mastery is not null && !MasteryProperties.Contains(w.Mastery)) p.Add($"{where}: unknown mastery '{w.Mastery}'.");
            if (w.Category is not ("simple" or "martial")) p.Add($"{where}: category must be simple or martial.");
            if ((w.Ranged || w.Has("thrown")) && w.Range is null) p.Add($"{where}: ranged/thrown weapon needs a range.");
            if (w.Has("versatile") && w.VersatileDamage is null) p.Add($"{where}: versatile weapon needs versatile_damage.");
            Ref(Items, w.Ammunition, "item", where);
        }
        foreach (var a in Armor.Values)
        {
            CheckRecord("armor", a);
            if (a.Category is not ("light" or "medium" or "heavy" or "shield")) p.Add($"armor/{a.Id}: unknown category '{a.Category}'.");
        }
        foreach (var g in Gear.Values)
        {
            CheckRecord("gear", g);
            Effects(g.Use?.Effects, $"gear/{g.Id}");
            foreach (var c in g.Contents) Ref(Items, c.Item, "item", $"gear/{g.Id}");
        }
        foreach (var f in Features.Values)
        {
            CheckRecord("features", f);
            Feature(f, $"features/{f.Id}");
        }
        foreach (var s in Species.Values)
        {
            CheckRecord("species", s);
            foreach (var t in s.Traits) Ref(Features, t, "feature", $"species/{s.Id}");
            foreach (var l in s.Lineages)
            {
                Mods(l.Modifiers, $"species/{s.Id}/{l.Id}");
                foreach (var t in l.Traits) Ref(Features, t, "feature", $"species/{s.Id}/{l.Id}");
                foreach (var c in l.Cantrips) Ref(Spells, c, "spell", $"species/{s.Id}/{l.Id}");
                foreach (var sp in l.SpellsByLevel.Values) Ref(Spells, sp, "spell", $"species/{s.Id}/{l.Id}");
            }
        }
        foreach (var b in Backgrounds.Values)
        {
            string where = $"backgrounds/{b.Id}";
            CheckRecord("backgrounds", b);
            Ref(Features, b.Feat, "feat", where);
            if (b.AbilityScores.Distinct().Count() != 3) p.Add($"{where}: needs exactly three distinct ability_scores.");
            foreach (var s in b.SkillProficiencies) Ref(Skills, s, "skill", where);
            Ref(Items, b.ToolProficiency, "item", where);
            Packages(b.EquipmentPackages, where);
        }
        foreach (var c in Classes.Values)
        {
            string where = $"classes/{c.Id}";
            CheckRecord("classes", c);
            foreach (var s in c.SkillChoices.From) Ref(Skills, s, "skill", where);
            foreach (var t in c.ToolProficiencies) Ref(Items, t, "item", where);
            Packages(c.EquipmentPackages, where);
            foreach (var l in c.Levels)
                foreach (var f in l.Features) Ref(Features, f, "feature", $"{where}/level {l.Level}");
            foreach (var sc in c.Subclasses)
            {
                CheckRecord($"{where}/subclasses", sc);
                foreach (var (lvl, fs) in sc.Features)
                    foreach (var f in fs) Ref(Features, f, "feature", $"{where}/{sc.Id}/level {lvl}");
                foreach (var (lvl, ss) in sc.AlwaysPrepared)
                    foreach (var s in ss) Ref(Spells, s, "spell", $"{where}/{sc.Id}/level {lvl}");
            }
            var d = c.Defaults;
            Ref(Backgrounds, d.Background, "background", $"{where}/defaults");
            foreach (var s in d.Skills.Concat(d.Expertise)) Ref(Skills, s, "skill", $"{where}/defaults");
            foreach (var s in d.Cantrips.Concat(d.Spellbook).Concat(d.PreparedSpells).Concat(d.SpellPriority)) Ref(Spells, s, "spell", $"{where}/defaults");
            foreach (var s in d.WeaponMasteries) Ref(Weapons, s, "weapon", $"{where}/defaults");
            foreach (var (k, v) in d.FeatureChoices) { Ref(Features, k, "feature", $"{where}/defaults"); Ref(Features, v, "feature", $"{where}/defaults"); }
            if (c.EquipmentPackages.Count > 0 && c.EquipmentPackages.All(e => e.Id != d.EquipmentPackage))
                p.Add($"{where}/defaults: unknown equipment package '{d.EquipmentPackage}'.");
            if (c.Spellcasting is { } sp)
            {
                if (sp.Slots.Count == 0 || sp.Prepared.Count == 0) p.Add($"{where}: spellcasting needs slots and prepared tables.");
            }
        }
        foreach (var s in Spells.Values)
        {
            string where = $"spells/{s.Id}";
            CheckRecord("spells", s);
            if (s.Level is < 0 or > 9) p.Add($"{where}: level out of range.");
            foreach (var c in s.Classes) if (Classes.Count > 0 && !Classes.ContainsKey(c) && !KnownOtherClasses.Contains(c)) p.Add($"{where}: unknown class '{c}'.");
            if (s.Targeting.Kind is not ("self" or "creature" or "area" or "point" or "none")) p.Add($"{where}: unknown targeting kind '{s.Targeting.Kind}'.");
            if (s.Targeting.Kind == "area" && s.Targeting.Area is null) p.Add($"{where}: area targeting needs an area.");
            if (s.CastingTime == "reaction" && s.ReactionTrigger is null) p.Add($"{where}: reaction spell needs reaction_trigger.");
            Effects(s.Effects, where);
        }
        foreach (var m in Monsters.Values)
        {
            string where = $"monsters/{m.Id}";
            CheckRecord("monsters", m);
            Dice(m.HpDice, where);
            foreach (var s in m.Skills.Keys) Ref(Skills, s, "skill", where);
            foreach (var s in m.Saves.Keys) if (!Enum.TryParse<Ability>(s, true, out _)) p.Add($"{where}: unknown save ability '{s}'.");
            foreach (var t in m.Resistances.Concat(m.Immunities).Concat(m.Vulnerabilities)) DamageType(t, where);
            foreach (var c in m.ConditionImmunities) Ref(Conditions, c, "condition", where);
            foreach (var g in m.Gear) Ref(Items, g, "item", where);
            if (Tables.CrXp.Count > 0 && !Tables.CrXp.ContainsKey(m.Cr)) p.Add($"{where}: unknown CR '{m.Cr}'.");
            foreach (var t in m.Traits) Feature(t, $"{where}/trait {t.Id}");
            var all = m.Actions.Concat(m.BonusActions).Concat(m.Reactions).ToList();
            foreach (var a in all)
            {
                string aw = $"{where}/{a.Id}";
                if (string.IsNullOrEmpty(a.Id)) p.Add($"{where}: an action has no id.");
                if (a.Kind == MonsterActionKind.Attack && (a.Attack is null || a.Attack.Bonus is null)) p.Add($"{aw}: attack action needs attack.bonus.");
                if (a.Kind == MonsterActionKind.Attack && a.Attack is { Kind: AttackKind.RangedWeapon or AttackKind.RangedSpell, RangeFt: <= 0 }) p.Add($"{aw}: ranged attack needs attack.range_ft.");
                foreach (var d in a.Damage) { Dice(d.Dice, aw); DamageType(d.Type, aw); }
                if (a.BonusDamageIfAdvantage is { } bd) { Dice(bd.Dice, aw); DamageType(bd.Type, aw); }
                Effects(a.OnHit, aw);
                Effects(a.Effects, aw);
                foreach (var step in a.Sequence)
                    foreach (var sid in step.Or.Prepend(step.Action))
                        if (m.Actions.All(x => x.Id != sid)) p.Add($"{aw}: multiattack refers to unknown action '{sid}'.");
                if (a.Kind == MonsterActionKind.Multiattack && a.Sequence.Count == 0) p.Add($"{aw}: multiattack needs a sequence.");
                if (a.Kind == MonsterActionKind.Spell) Ref(Spells, a.Spell, "spell", aw);
                foreach (var o in a.Options)
                    if (o is not ("dash" or "disengage" or "hide" or "dodge")) p.Add($"{aw}: unknown option '{o}'.");
            }
            if (m.Spellcasting is { } sc)
                foreach (var s in sc.AtWill.Concat(sc.PerDay.Keys)) Ref(Spells, s, "spell", $"{where}/spellcasting");
        }
        if (Tables.XpThresholds.Count < 20) p.Add("tables.json: xp_thresholds needs 20 entries.");
        if (Tables.ProficiencyByLevel.Count < 20) p.Add("tables.json: proficiency_by_level needs 20 entries.");
    }

    /// <summary>SRD classes that may appear in spell class lists without being present in this (partial) pack.</summary>
    private static readonly HashSet<string> KnownOtherClasses = new()
    { "barbarian", "bard", "cleric", "druid", "fighter", "monk", "paladin", "ranger", "rogue", "sorcerer", "warlock", "wizard" };
}
