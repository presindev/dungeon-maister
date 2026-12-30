using static DmGame.Game.LocalRules;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Data;
using DmGame.UI;
using DmGame.UI.Models;

namespace DmGame.Game;

/// <summary>
/// Engine data → party view models (party bar, character sheet, inventory, level-up). Pure functions: numbers
/// come from <see cref="Stats"/>, <see cref="Progression"/> and the rulepack, text from the rulepack. Where the
/// engine has no source for a field it stays empty.
/// </summary>
public static partial class Adapters
{
    /// <summary>Portrait cache key of a creature (the creature id).</summary>
    public static string PortraitKey(string creatureId) => creatureId;

    // ── small helpers ──────────────────────────────────────────────────────────────────────────────────────

    static readonly Ability[] AbilityOrder = { Ability.Str, Ability.Dex, Ability.Con, Ability.Int, Ability.Wis, Ability.Cha };

    static string AbilityId(Ability a) => a.ToString().ToLowerInvariant();

    static string Title(string? id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        if (LocalRules.Word(id) is { } local) return char.ToUpperInvariant(local[0]) + local[1..];
        var words = id.Replace('_', ' ').Replace(':', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    }

    static string Cite(Record? r) => r is null || r.Source.Page <= 0 ? "" : $"{r.Source.Doc} p. {r.Source.Page}";

    static string RechargeWord(string? recharge) => recharge switch
    {
        "short_rest" => L("Short Rest", "Descanso corto"), "long_rest" => L("Long Rest", "Descanso largo"), null or "" => "", _ => Title(recharge),
    };

    static string ClassName(Rulepack rules, Creature c) =>
        c.ClassId is not null && rules.Classes.TryGetValue(c.ClassId, out var cls) ? cls.Name : Title(c.ClassId ?? c.TemplateId ?? c.CreatureType);

    static string? ConcentrationName(Rulepack rules, Creature c)
    {
        if (c.Concentration is not { } con || con.Key.Length == 0) return null;
        string key = con.Key.Contains(':') ? con.Key[(con.Key.LastIndexOf(':') + 1)..] : con.Key;
        if (rules.Spells.TryGetValue(con.Key, out var s) || rules.Spells.TryGetValue(key, out s)) return s.Name;
        return Title(key);
    }

    static string DurationOf(ActiveEffect? e)
    {
        if (e is null) return "";
        if (e.RoundsLeft is int r) return r == 1 ? "1 round" : $"{r} rounds";
        if (e.SaveEnds is not null) return L($"Save ends ({e.SaveAbility} DC {e.SaveDc})", $"Termina con una salvación ({Title(e.SaveAbility.ToString())} CD {e.SaveDc})");
        if (e.ConcentrationGroup is not null) return L("Concentration", "Concentración");
        return "";
    }

    static List<SheetConditionVm> ConditionVms(Rulepack rules, Creature c)
    {
        var list = new List<SheetConditionVm>();
        var seen = new HashSet<string>();
        foreach (var (def, effect) in Stats.Conditions(rules, c))
        {
            if (!seen.Add(def.Id)) continue;
            list.Add(new SheetConditionVm(def.Id, def.Name, def.Description, DurationOf(effect), Cite(def)));
        }
        // Lasting effects that are not conditions (Bless, Shield of Faith…).
        foreach (var e in c.Effects)
        {
            if (e.Condition is not null || e.Summon is not null || e.Label.Length == 0) continue;
            string id = e.Key.Length > 0 ? e.Key : e.Id;
            if (!seen.Add("fx:" + id)) continue;
            rules.Spells.TryGetValue(id, out var spell);
            list.Add(new SheetConditionVm(Icons.Has(id) ? id : "blessed", e.Label, spell?.Description ?? "", DurationOf(e), Cite(spell)));
        }
        return list;
    }

    static string FeatureIcon(FeatureDef f)
    {
        if (Icons.Has(f.Id)) return f.Id;
        return f.Kind == "feat" ? "star" : "feature";
    }

    /// <summary>Where a feature comes from: class, subclass, species, background, feat.</summary>
    static string FeatureSource(Rulepack rules, Creature c, FeatureDef f)
    {
        if (c.ClassId is not null && rules.Classes.TryGetValue(c.ClassId, out var cls))
        {
            foreach (var lvl in cls.Levels)
                if (lvl.Features.Contains(f.Id)) return $"{cls.Name} {lvl.Level}";
            foreach (var sub in cls.Subclasses)
                if (sub.Features.Values.Any(l => l.Contains(f.Id))) return sub.Name;
        }
        if (c.SpeciesId is not null && rules.Species.TryGetValue(c.SpeciesId, out var sp) && sp.Traits.Contains(f.Id)) return sp.Name;
        if (c.BackgroundId is not null && rules.Backgrounds.TryGetValue(c.BackgroundId, out var bg) && bg.Feat == f.Id) return bg.Name + " · Origin feat";
        // An option picked inside another feature (fighting style, divine order).
        foreach (var (owner, pick) in c.FeatureChoices)
            if (pick == f.Id && rules.Features.TryGetValue(owner, out var parent)) return parent.Name;
        return f.Kind == "feat" ? L("Feat", "Dote") : f.Kind switch { "species_trait" => L("Species Trait", "Rasgo de especie"), "class_feature" => L("Class Feature", "Rasgo de clase"), _ => Title(f.Kind) };
    }

    // ── Party bar ──────────────────────────────────────────────────────────────────────────────────────────

    public static PartyBarVm PartyBar(GamePacks packs, SceneView v, string selectedId, string? activeTurnId) =>
        new(v.Party.Select(m => PartyMember(packs, m, m.Sheet.Id == selectedId, m.Sheet.Id == activeTurnId)).ToList());

    public static PartyMemberVm PartyMember(GamePacks packs, PartyMemberView m, bool selected, bool activeTurn)
    {
        var rules = packs.Rules;
        var c = m.Sheet;
        var state = c.Dead ? MemberState.Dead : c.Hp > 0 ? MemberState.Ok : c.Stable ? MemberState.Stable : MemberState.Downed;
        string first = c.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? c.Name;
        return new PartyMemberVm(
            c.Id, first, PortraitKey(c.Id), $"{ClassName(rules, c)} {c.Level}".Trim(),
            Math.Max(0, c.Hp), c.MaxHp, c.TempHp,
            ConditionVms(rules, c), ConcentrationName(rules, c), c.HeroicInspiration, m.CanLevelUp,
            selected, activeTurn, state, c.DeathSaves.Successes, c.DeathSaves.Failures);
    }

    // ── Character sheet ────────────────────────────────────────────────────────────────────────────────────

    public static CharacterSheetVm Sheet(GamePacks packs, PartyMemberView m)
    {
        var rules = packs.Rules;
        var c = m.Sheet;
        rules.Classes.TryGetValue(c.ClassId ?? "", out var cls);
        rules.Species.TryGetValue(c.SpeciesId ?? "", out var species);
        rules.Backgrounds.TryGetValue(c.BackgroundId ?? "", out var background);
        var sub = cls?.Subclasses.Find(s => s.Id == c.SubclassId);

        var abilities = AbilityOrder.Select(a => new AbilityVm(AbilityId(a), c.Abilities.Get(a), c.Mod(a),
            c.SaveProficiencies.Contains(a), Stats.SaveBonus(rules, c, a).Total)).ToList();

        var skills = rules.Skills.Values.OrderBy(s => s.Name, StringComparer.Ordinal).Select(s => new SkillVm(
            s.Id, s.Name, AbilityId(s.Ability), Stats.CheckBonus(rules, c, s.Ability, s.Id).Total,
            c.Expertise.Contains(s.Id) ? 2 : c.SkillProficiencies.Contains(s.Id) ? 1 : 0)).ToList();

        var (ac, acParts) = Stats.ArmorClassDetail(rules, c);
        string acSource = string.Join(" · ", acParts.Select((p, i) => i == 0 ? $"{Title(p.Label)} {p.Value}" : $"{Title(p.Label)} {UiKit.Signed(p.Value)}"));

        int level = Math.Max(1, c.Level);
        c.Resources.TryGetValue("hit_dice", out var hitDice);

        return new CharacterSheetVm(
            c.Id, c.Name, PortraitKey(c.Id),
            species?.Name ?? Title(c.SpeciesId), cls?.Name ?? ClassName(rules, c), sub?.Name ?? "", c.Level, background?.Name ?? Title(c.BackgroundId),
            c.Xp, c.ClassId is null ? 0 : rules.XpForLevel(level), c.ClassId is null ? 0 : rules.XpForLevel(Math.Min(20, level + 1)),
            Math.Max(0, c.Hp), c.MaxHp, c.TempHp,
            ac, acSource, m.Speed, Stats.InitiativeBonus(rules, c), c.ProficiencyBonus, m.PassivePerception,
            "d" + c.HitDie, hitDice?.Current ?? 0, hitDice?.Max ?? 0,
            abilities, skills, AttackVms(rules, c), FeatureVms(rules, c, m.Powers), ResourceVms(rules, c), ConditionVms(rules, c),
            ProficiencyLines(rules, c, m, background),
            SpellcastingOf(rules, c, cls, m.Powers),
            c.HeroicInspiration, c.Exhaustion, ConcentrationName(rules, c), m.CanLevelUp);
    }

    static string RangeText(WeaponDef w)
    {
        string reach = w.Has("reach") ? L("10 ft", "10 pies") : L("5 ft", "5 pies");
        if (w.Range is null) return reach;
        string range = $"{w.Range.Normal}/{w.Range.Long}";
        return w.Ranged ? range + L(" ft", " pies") : $"{reach} · {range}";
    }

    static List<string> PropertyWords(WeaponDef w)
    {
        var list = new List<string>();
        foreach (var p in w.Properties)
            list.Add(p == "versatile" && w.VersatileDamage is not null ? $"{L("Versatile", "Versátil")} ({w.VersatileDamage})" : Title(p));
        return list;
    }

    static string MasteryText(Rulepack rules, string? mastery) =>
        mastery is not null && rules.Features.TryGetValue(mastery, out var f) ? f.Description
        : mastery is not null && rules.Features.TryGetValue("mastery_" + mastery, out f) ? f.Description : "";

    static List<AttackVm> AttackVms(Rulepack rules, Creature c)
    {
        var list = new List<AttackVm>();
        var ids = new List<string>();
        if (c.Form is not null) goto natural;   // a beast has teeth, not the bag it dropped its hands with
        if (c.Equipped.MainHand is { } mh) ids.Add(mh);
        if (c.Equipped.OffHand is { } oh && !ids.Contains(oh)) ids.Add(oh);
        foreach (var s in c.Inventory)
            if (rules.Weapons.ContainsKey(s.ItemId) && !ids.Contains(s.ItemId)) ids.Add(s.ItemId);
        foreach (var id in ids)
        {
            if (!rules.Weapons.TryGetValue(id, out var w)) continue;
            var ability = Attacks.WeaponAbility(c, w);
            int mod = c.Mod(ability);
            int toHit = mod + (Stats.TrainedWith(c, w) ? c.ProficiencyBonus : 0);
            bool equipped = c.Equipped.MainHand == id;
            string dice = !w.Ranged && w.VersatileDamage is not null && equipped && Attacks.CanTwoHand(c, w) ? w.VersatileDamage : w.Damage;
            if (MartialArts.IsMonkWeapon(w) && MartialArts.Active(rules, c) && DiceExpr.TryParse(dice, out var own) && MartialArts.Die(rules, c) is var fist && fist.Average > own.Average) dice = fist.ToString();
            string damage = DiceExpr.TryParse(dice, out var d) ? d.AddModifier(mod).ToString() : dice;
            bool mastery = Stats.HasMastery(c, w);
            list.Add(new AttackVm(id, w.Name, w.Ranged ? "ranged" : "weapon", toHit, damage, w.DamageType, RangeText(w), PropertyWords(w),
                mastery ? Title(w.Mastery) : "", mastery ? MasteryText(rules, w.Mastery) : "", "action", w.Description, Cite(w)));
        }
        natural:
        foreach (var a in c.Actions.Where(a => a.Kind == MonsterActionKind.Attack && a.Attack is not null))
        {
            var first = a.Damage.FirstOrDefault();
            list.Add(new AttackVm(a.Id, a.Name, "weapon", a.Attack!.Bonus ?? 0, first?.Dice ?? "", first?.Type ?? "",
                a.Attack.RangeFt > 0 ? $"{a.Attack.RangeFt} {L("ft", "pies")}" : $"{a.Attack.ReachFt} {L("ft", "pies")}", Array.Empty<string>(), RulesText: a.Description));
        }
        if (c.ClassId is not null && c.Form is null)
        {
            // Unarmed Strike, as Attacks.BuildProfile resolves it: Strength + proficiency to hit, 1 + Strength damage; a Monk's art does better.
            bool art = MartialArts.Active(rules, c);
            int str = c.Mod(art ? MartialArts.Best(c) : Ability.Str);
            list.Add(new AttackVm("unarmed", L("Unarmed Strike", "Ataque sin armas"), "unarmed", str + c.ProficiencyBonus, art ? MartialArts.Die(rules, c).AddModifier(str).ToString() : Math.Max(0, 1 + str).ToString(CultureInfo.InvariantCulture),
                "bludgeoning", "5 ft", Array.Empty<string>()));
        }
        return list;
    }

    static PowerVm PowerVmOf(PartyPower p) => new(p.Id, p.Name, p.Kind == "spell", p.Mode,
        p.Targets.Select(t => new PowerTargetVm(t.Id, t.Name, t.Problem ?? "")).ToList(), p.Problem ?? "", p.Ritual);

    static List<FeatureVm> FeatureVms(Rulepack rules, Creature c, List<PartyPower>? powers = null)
    {
        var list = new List<FeatureVm>();
        foreach (var fid in c.Features)
        {
            if (!rules.Features.TryGetValue(fid, out var f)) continue;
            string name = f.Name;
            if (c.FeatureChoices.TryGetValue(fid, out var pick) && f.Options.Contains(pick) && rules.Features.TryGetValue(pick, out var chosen))
                name = $"{f.Name}: {chosen.Name}";
            int max = 0, left = 0; string recharge = "";
            if (f.Resource is { } spec && c.Resources.TryGetValue(spec.Id, out var pool)) { max = pool.Max; left = pool.Current; recharge = RechargeWord(pool.Recharge); }
            list.Add(new FeatureVm(fid, name, FeatureSource(rules, c, f), f.Description, max, left, recharge, Cite(f), FeatureIcon(f),
                powers?.Where(p => p.Kind == "feature" && p.FeatureId == fid).Select(PowerVmOf).ToList()));
        }
        return list;
    }

    static List<ResourceVm> ResourceVms(Rulepack rules, Creature c)
    {
        var list = new List<ResourceVm>();
        foreach (var (id, pool) in c.Resources)
        {
            if (pool.Max <= 0 || id.StartsWith("spell_slot_", StringComparison.Ordinal)) continue;
            if (id == "hit_dice") continue;
            string name = Title(id), icon = "feature", text = "";
            var owner = rules.Features.Values.FirstOrDefault(f => f.Resource?.Id == id) ?? (rules.Features.TryGetValue(id, out var direct) ? direct : null);
            if (owner is not null) { name = owner.Name; icon = FeatureIcon(owner); text = owner.Description; }
            else if (id.StartsWith("lineage:", StringComparison.Ordinal) && rules.Spells.TryGetValue(id["lineage:".Length..], out var spell)) { name = spell.Name; icon = Icons.Has(spell.School) ? spell.School : "feature"; text = spell.Description; }
            list.Add(new ResourceVm(id, name, pool.Current, pool.Max, RechargeWord(pool.Recharge), icon, text));
        }
        if (c.Resources.TryGetValue("hit_dice", out var hd) && hd.Max > 0)
            list.Add(new ResourceVm("hit_dice", $"{L("Hit Dice", "Dados de golpe")} (d{c.HitDie})", hd.Current, hd.Max, RechargeWord(hd.Recharge), "d20", ""));
        return list;
    }

    static string ItemName(Rulepack rules, string id) => rules.Items.TryGetValue(id, out var i) ? i.Name : Title(id);

    static List<ProficiencyLineVm> ProficiencyLines(Rulepack rules, Creature c, PartyMemberView m, BackgroundDef? background)
    {
        var lines = new List<ProficiencyLineVm>();
        if (c.ArmorTraining.Count > 0) lines.Add(new(L("Armor", "Armaduras"), string.Join(", ", c.ArmorTraining.Select(Title))));
        if (c.WeaponTraining.Count > 0) lines.Add(new(L("Weapons", "Armas"), string.Join(", ", c.WeaponTraining.Select(w => rules.Weapons.TryGetValue(w, out var d) ? d.Name : Title(w)))));
        if (c.ToolProficiencies.Count > 0) lines.Add(new(L("Tools", "Herramientas"), string.Join(", ", c.ToolProficiencies.Select(t => ItemName(rules, t)))));
        if (c.Languages.Count > 0) lines.Add(new(L("Languages", "Idiomas"), string.Join(", ", c.Languages.Select(Title))));
        var senses = new List<string>();
        int dark = Stats.Darkvision(rules, c);
        if (dark > 0) senses.Add(L($"Darkvision {dark} ft", $"Visión en la oscuridad {dark} pies"));
        foreach (var (k, v) in c.Senses)
            if (k != "darkvision" && v > 0) senses.Add($"{Title(k)} {v} {L("ft", "pies")}");
        senses.Add($"{L("Passive Perception", "Percepción pasiva")} {m.PassivePerception}");
        lines.Add(new(L("Senses", "Sentidos"), string.Join(" · ", senses)));
        if (background is not null && background.Description.Length > 0) lines.Add(new(L("Background", "Trasfondo"), $"{background.Name}: {background.Description}"));
        return lines;
    }

    static string CastingTime(SpellDef s) => s.CastingTime switch
    {
        "action" => L("Action", "Acción"), "bonus" or "bonus_action" => L("Bonus", "Adicional"), "reaction" => L("Reaction", "Reacción"), _ => Title(s.CastingTime),
    };

    static string SpellRange(SpellDef s) => s.Touch ? L("Touch", "Toque") : s.RangeFt > 0 ? $"{s.RangeFt} {L("ft", "pies")}" : L("Self", "Lanzador");

    static string SpellDuration(SpellDef s)
    {
        var d = s.Duration;
        string unit = d.Unit.ToString();
        return unit switch
        {
            "Instant" => L("Instantaneous", "Instantáneo"),
            "Permanent" => L("Until dispelled", "Hasta que se disipe"),
            "Rounds" => d.Amount == 1 ? L("1 round", "1 asalto") : $"{d.Amount} {L("rounds", "asaltos")}",
            "Minutes" => d.Amount == 1 ? L("1 minute", "1 minuto") : $"{d.Amount} {L("minutes", "minutos")}",
            "Hours" => d.Amount == 1 ? L("1 hour", "1 hora") : $"{d.Amount} {L("hours", "horas")}",
            _ => d.ToString(),
        };
    }

    static SpellVm SpellVmOf(SpellDef s, bool always)
    {
        string text = s.Description;
        if (!string.IsNullOrEmpty(s.HigherLevels)) text += "\n\n[i]" + UiKit.Esc(s.HigherLevels) + "[/i]";
        return new SpellVm(s.Id, s.Name, s.Level, s.School.ToLowerInvariant(), CastingTime(s), SpellRange(s), s.Components.Replace(",", ", ").Replace("  ", " "),
            SpellDuration(s), text, Cite(s), s.Concentration, s.Ritual, always);
    }

    static SpellcastingVm? SpellcastingOf(Rulepack rules, Creature c, ClassDef? cls, List<PartyPower>? powers = null)
    {
        var ids = c.Cantrips.Concat(c.AlwaysPrepared).Concat(c.PreparedSpells).Distinct().ToList();
        if (ids.Count == 0 && c.SpellcastingAbility is null && cls?.Spellcasting is null) return null;
        var spells = ids.Where(rules.Spells.ContainsKey).Select(id => SpellVmOf(rules.Spells[id], c.AlwaysPrepared.Contains(id)) with { Power = powers?.Find(p => p.Kind == "spell" && p.Id == id) is { } power ? PowerVmOf(power) : null })
            .OrderBy(s => s.Level).ThenBy(s => s.Name, StringComparer.Ordinal).ToList();
        var slots = new List<SpellSlotsVm>();
        for (int lvl = 1; lvl <= 9; lvl++)
            if (c.Resources.TryGetValue(Creature.SlotKey(lvl), out var pool) && pool.Max > 0) slots.Add(new SpellSlotsVm(lvl, pool.Max, pool.Current));
        int preparedMax = 0;
        if (cls?.Spellcasting is { Prepared.Count: > 0 } sc) preparedMax = sc.Prepared[Math.Clamp(c.Level - 1, 0, sc.Prepared.Count - 1)];
        return new SpellcastingVm(AbilityId(Stats.SpellAbility(rules, c)), Stats.SpellSaveDc(rules, c), Stats.SpellAttackBonus(rules, c),
            c.PreparedSpells.Count, preparedMax, slots, spells);
    }

    // ── Inventory ──────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>UI slot id → engine slot for <c>GameSession.Equip</c>; null when the engine has no such slot. The UI
    /// off-hand slot also shows the shield: use <see cref="EngineSlotFor"/> when the item is known.</summary>
    public static string? EngineSlot(string uiSlot) => uiSlot switch
    {
        "main_hand" => "main_hand", "off_hand" => "off_hand", "shield" => "shield", "armor" => "armor", _ => null,
    };

    /// <summary>As <see cref="EngineSlot"/>, but a shield dropped on the off-hand slot goes to the engine's shield slot.</summary>
    public static string? EngineSlotFor(GamePacks packs, string uiSlot, string? itemId)
    {
        string? slot = EngineSlot(uiSlot);
        if (slot == "off_hand" && itemId is not null && IsShield(packs.Rules, itemId)) return "shield";
        return slot;
    }

    /// <summary>The engine slot an equipped item sits in right now (for unequip: <c>Equip(id, null, slot)</c>), or null.</summary>
    public static string? EquippedEngineSlot(PartyMemberView m, string itemId)
    {
        var e = m.Sheet.Equipped;
        return e.MainHand == itemId ? "main_hand" : e.Shield == itemId ? "shield" : e.OffHand == itemId ? "off_hand" : e.Armor == itemId ? "armor" : null;
    }

    static bool IsShield(Rulepack rules, string itemId) => rules.Armor.TryGetValue(itemId, out var a) && (a.Id == "shield" || a.Category == "shield");

    static string CoinText(double gp)
    {
        if (gp <= 0) return "";
        long cp = (long)Math.Round(gp * 100);
        return GameSession.FormatCoins(cp);
    }

    static ItemVm ItemVmOf(Rulepack rules, Creature c, ItemStack stack)
    {
        string id = stack.ItemId;
        if (!rules.Items.TryGetValue(id, out var def))
            return new ItemVm(id, Title(id), "gear", "", "common", stack.Qty, "", "", Array.Empty<string>(), 0, "");
        string category = "gear", typeLine = Title(def.ItemClass), rulesText = def.Description;
        var props = new List<string>();
        var fits = new List<string>();
        bool usable = false;
        switch (def)
        {
            case WeaponDef w:
                category = "weapon";
                typeLine = $"{Title(w.Category)} {(w.Ranged ? "ranged" : "melee")} weapon";
                props.Add($"{w.Damage} {Damage(w.DamageType)}");
                props.AddRange(PropertyWords(w));
                if (w.Range is not null) props.Add($"{L("Range", "Alcance")} {w.Range.Normal}/{w.Range.Long}");
                if (w.Mastery is not null) props.Add(L("Mastery: ", "Maestría: ") + Title(w.Mastery));
                fits.Add("main_hand");
                if (w.Has("light")) fits.Add("off_hand");
                break;
            case ArmorDef a:
                category = "armor";
                bool shield = IsShield(rules, id);
                typeLine = shield ? L("Shield", "Escudo") : L($"{Title(a.Category)} armor", "Armadura " + a.Category switch { "light" => "ligera", "medium" => "media", _ => "pesada" });
                if (shield) props.Add($"{L("AC", "CA")} {UiKit.Signed(a.AcBonus)}");
                else props.Add(a.DexCap is null ? L($"AC {a.BaseAc} + Dex", $"CA {a.BaseAc} + Des") : a.DexCap == 0 ? $"{L("AC", "CA")} {a.BaseAc}" : L($"AC {a.BaseAc} + Dex (max {a.DexCap})", $"CA {a.BaseAc} + Des (máx. {a.DexCap})"));
                if (a.StrengthRequired > 0) props.Add($"{L("Str", "Fue")} {a.StrengthRequired}");
                if (a.StealthDisadvantage) props.Add(L("Stealth Disadvantage", "Desventaja en Sigilo"));
                fits.Add(shield ? "off_hand" : "armor");
                break;
            case GearDef g:
                category = g.Kind switch { "potion" => "potion", "scroll" => "scroll", "treasure" or "gem" or "art" => "treasure", "ammunition" => "gear", _ => "gear" };
                typeLine = Title(g.Kind);
                usable = g.Use is not null;
                if (g.Light is { } l) props.Add($"{L("Light", "Luz")} {l.Bright}/{l.Dim} {L("ft", "pies")}");
                if (g.Kind == "ammunition") fits.Add("ammo");
                break;
        }
        var e = c.Equipped;
        string equipped = e.MainHand == id ? "main_hand" : e.OffHand == id || e.Shield == id ? "off_hand" : e.Armor == id ? "armor" : "";
        return new ItemVm(id, def.Name, category, Icons.Has(id) ? id : "", "common", stack.Qty, typeLine, rulesText, props,
            (float)def.Weight, CoinText(def.CostGp), Cite(def), equipped, fits, usable);
    }

    public static InventoryVm Inventory(GamePacks packs, PartyMemberView m)
    {
        var rules = packs.Rules;
        var c = m.Sheet;
        var items = c.Inventory.Where(s => s.Qty > 0).Select(s => ItemVmOf(rules, c, s)).ToList();
        foreach (var story in m.StoryItems)
            items.Add(new ItemVm(story.Id, story.Name, "quest_item", "", "quest", 1, L("Story item", "Objeto de la historia"), UiKit.Esc(story.OneLine), Array.Empty<string>(), 0, ""));
        var e = c.Equipped;
        var slots = InventoryPanel.SlotOrder.Select(slot => new EquipSlotVm(slot, slot switch
        {
            "main_hand" => e.MainHand, "off_hand" => e.Shield ?? e.OffHand, "armor" => e.Armor, _ => null,
        })).ToList();
        long cp = Math.Max(0, c.CoinsCp);
        var coins = new CoinsVm(0, (int)(cp / 100), 0, (int)(cp % 100 / 10), (int)(cp % 10));
        float weight = 0;
        foreach (var s in c.Inventory)
            if (rules.Items.TryGetValue(s.ItemId, out var def)) weight += (float)def.Weight * s.Qty;
        rules.Species.TryGetValue(c.SpeciesId ?? "", out var species);
        string ownerLine = string.Join(" ", new[] { species?.Name ?? Title(c.SpeciesId), ClassName(rules, c), c.ClassId is null ? "" : c.Level.ToString(CultureInfo.InvariantCulture) }.Where(x => x.Length > 0));
        // Carrying capacity: Strength × 15 lb (SRD 5.2.1 rules glossary); the engine does not enforce encumbrance.
        return new InventoryVm(c.Id, c.Name, PortraitKey(c.Id), ownerLine, items, slots, coins, weight, c.Abilities.Str * 15f, 0, 3, m.ArmorClass);
    }

    // ── Level up ───────────────────────────────────────────────────────────────────────────────────────────

    const string GSubclass = "subclass", GAsi = "asi", GFeat = "feat", GCantrips = "cantrips", GSpells = "spells", GSpellbook = "spellbook", GMastery = "mastery", GFeaturePrefix = "feature:";

    static int At(List<int> table, int level) => table.Count == 0 ? 0 : table[Math.Clamp(level - 1, 0, table.Count - 1)];

    static LevelUpOptionVm SpellOption(SpellDef s) => new(s.Id, s.Name,
        s.Level == 0 ? L($"{Title(s.School)} cantrip", $"Truco de {Damage(s.School)}") : L($"Level {s.Level} {s.School.ToLowerInvariant()}", $"{Title(s.School)} de nivel {s.Level}"), Icons.Has(s.School.ToLowerInvariant()) ? s.School.ToLowerInvariant() : "feature",
        s.Description, Cite(s));

    static LevelUpOptionVm FeatureOption(FeatureDef f, string subtitle = "") => new(f.Id, f.Name, subtitle, FeatureIcon(f), f.Description, Cite(f));

    static FeatureVm GainedFeature(FeatureDef f, string source) => new(f.Id, f.Name, source, f.Description, 0, 0, RechargeWord(f.Resource?.Recharge), Cite(f), FeatureIcon(f));

    public static LevelUpVm LevelUp(GamePacks packs, PartyMemberView m)
    {
        var rules = packs.Rules;
        var c = m.Sheet;
        int from = c.Level, to = c.Level + 1;
        var changes = new List<KeyValuePair<string, string>>();
        var gained = new List<FeatureVm>();
        var groups = new List<LevelUpGroupVm>();
        if (c.ClassId is null || !rules.Classes.TryGetValue(c.ClassId, out var cls))
            return new LevelUpVm(c.Id, c.Name, PortraitKey(c.Id), ClassName(rules, c), from, to, 0, "", c.MaxHp, changes, gained, groups);

        // Hit points: the engine's fixed value (ability increases chosen below may add to it retroactively).
        int con = c.Mod(Ability.Con);
        int more = Progression.FeatureHpAtNextLevel(rules, c), hp = Progression.FixedHpPerLevel(cls.HitDie, con) + more;
        string hpDetail = $"d{cls.HitDie} → {cls.HitDie / 2 + 1}, {UiKit.Signed(con)} {L("Constitution", "Constitución")}" + (more > 0 ? $", +{more} {L("features", "rasgos")}" : "");

        changes.Add(new(L("Hit Dice", "Dados de golpe"), $"{to}d{cls.HitDie}"));
        int pbNow = c.ProficiencyBonus, pbNext = rules.ProficiencyForLevel(to);
        if (pbNext != pbNow) changes.Add(new(L("Proficiency Bonus", "Bonificador por competencia"), UiKit.Signed(pbNext)));

        var newFeatureIds = cls.FeaturesAt(to).ToList();
        bool picksSubclass = to == cls.SubclassLevel && c.SubclassId is null && cls.Subclasses.Count > 0;
        var sub = cls.Subclasses.Find(s => s.Id == c.SubclassId);
        if (sub is not null && sub.Features.TryGetValue(to.ToString(CultureInfo.InvariantCulture), out var subFeatures))
            foreach (var fid in subFeatures)
                if (rules.Features.TryGetValue(fid, out var sf) && !c.Features.Contains(fid)) gained.Add(GainedFeature(sf, sub.Name));

        bool asi = false;
        foreach (var fid in newFeatureIds)
        {
            if (!rules.Features.TryGetValue(fid, out var f)) continue;
            if (fid == "ability_score_improvement") { asi = true; continue; }
            if (c.Features.Contains(fid)) continue;
            gained.Add(GainedFeature(f, $"{cls.Name} {to}"));
            if (f.Options.Count > 0)
            {
                var opts = f.Options.Where(o => rules.Features.TryGetValue(o, out var od) && !c.Features.Contains(o) && (od.Requires is null || c.Features.Contains(od.Requires))).Select(o => FeatureOption(rules.Features[o])).ToList();
                if (opts.Count > 0) groups.Add(new LevelUpGroupVm(GFeaturePrefix + fid, "feature", f.Name, f.Description, opts));
            }
            else if (f.Grants?.FeatChoice is { } cat)
            {
                var feats = rules.Features.Values.Where(x => x.Kind == "feat" && x.Category == cat && !c.Features.Contains(x.Id))
                    .OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => FeatureOption(x, Title(cat) + " feat")).ToList();
                if (feats.Count > 0) groups.Add(new LevelUpGroupVm(GFeaturePrefix + fid, "feat", f.Name, f.Description, feats));
            }
        }

        if (picksSubclass)
        {
            // What the path gives now: as cards when there is one path, inside the option when there are several.
            List<FeatureDef> Gives(SubclassDef s) => (s.Features.GetValueOrDefault(to.ToString(CultureInfo.InvariantCulture)) ?? new())
                .Where(rules.Features.ContainsKey).Select(id => rules.Features[id]).ToList();
            if (cls.Subclasses.Count == 1) gained.AddRange(Gives(cls.Subclasses[0]).Select(f => GainedFeature(f, cls.Subclasses[0].Name)));
            string Told(SubclassDef s) => cls.Subclasses.Count == 1 || Gives(s).Count == 0 ? s.Description : $"{s.Description} {string.Join(", ", Gives(s).Select(f => f.Name))}.";
            var opts = cls.Subclasses.Select(s => new LevelUpOptionVm(s.Id, s.Name, cls.Name + " subclass", "feature", Told(s), Cite(s))).ToList();
            groups.Insert(0, new LevelUpGroupVm(GSubclass, "subclass", cls.Name + " subclass", "", opts));
        }

        if (asi)
        {
            rules.Features.TryGetValue("ability_score_improvement", out var asiDef);
            var abilityOpts = AbilityOrder.Where(a => c.Abilities.Get(a) < 20).Select(a => new LevelUpOptionVm(
                AbilityId(a), a switch { Ability.Str => L("Strength", "Fuerza"), Ability.Dex => L("Dexterity", "Destreza"), Ability.Con => L("Constitution", "Constitución"), Ability.Int => L("Intelligence", "Inteligencia"), Ability.Wis => L("Wisdom", "Sabiduría"), _ => L("Charisma", "Carisma") },
                c.Abilities.Get(a).ToString(CultureInfo.InvariantCulture), AbilityId(a), "", Cite(asiDef))).ToList();
            var feats = rules.Features.Values.Where(x => x.Kind == "feat" && x.Category == "general" && x.Id != "ability_score_improvement" && !c.Features.Contains(x.Id))
                .OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => FeatureOption(x, L("General feat", "Dote general"))).ToList();
            groups.Add(new LevelUpGroupVm(GAsi, "asi", asiDef?.Name ?? "Ability Score Improvement", asiDef?.Description ?? "", abilityOpts, 2, feats.Count > 0 ? GFeat : "", true));
            if (feats.Count > 0) groups.Add(new LevelUpGroupVm(GFeat, "feat", L("Feat", "Dote"), "", feats, 1, GAsi));
        }

        if (cls.Spellcasting is { } sc)
        {
            var slotsNow = sc.Slots.Count == 0 ? new List<int>() : sc.Slots[Math.Clamp(from - 1, 0, sc.Slots.Count - 1)];
            var slotsNext = sc.Slots.Count == 0 ? new List<int>() : sc.Slots[Math.Clamp(to - 1, 0, sc.Slots.Count - 1)];
            int maxSpellLevel = slotsNext.Count;
            for (int i = 0; i < slotsNext.Count; i++)
            {
                int before = i < slotsNow.Count ? slotsNow[i] : 0;
                if (slotsNext[i] != before) changes.Add(new(L($"Level {i + 1} spell slots", $"Espacios de nivel {i + 1}"), slotsNext[i].ToString(CultureInfo.InvariantCulture)));
            }
            bool OnList(SpellDef s, int min, int max) => s.Classes.Contains(cls.Id) && s.Level >= min && s.Level <= max;

            int newCantrips = At(sc.CantripsKnown, to) - At(sc.CantripsKnown, from);
            if (newCantrips > 0)
            {
                changes.Add(new(L("Cantrips known", "Trucos conocidos"), At(sc.CantripsKnown, to).ToString(CultureInfo.InvariantCulture)));
                var opts = rules.Spells.Values.Where(s => OnList(s, 0, 0) && !c.Cantrips.Contains(s.Id)).OrderBy(s => s.Name, StringComparer.Ordinal).Select(SpellOption).ToList();
                if (opts.Count > 0) groups.Add(new LevelUpGroupVm(GCantrips, "cantrips", L("New cantrip", "Truco nuevo"), "", opts, Math.Min(newCantrips, opts.Count)));
            }
            var bookAfter = new HashSet<string>(c.Spellbook);
            if (sc.Spellbook)
            {
                int target = sc.SpellbookStart + sc.SpellbookPerLevel * (to - 1);
                int add = Math.Max(0, target - c.Spellbook.Count);
                var opts = rules.Spells.Values.Where(s => OnList(s, 1, maxSpellLevel) && !c.Spellbook.Contains(s.Id))
                    .OrderByDescending(s => s.Level).ThenBy(s => s.Name, StringComparer.Ordinal).Select(SpellOption).ToList();
                if (add > 0 && opts.Count > 0) groups.Add(new LevelUpGroupVm(GSpellbook, "spells", L("Spellbook", "Libro de conjuros"), "", opts, Math.Min(add, opts.Count)));
            }
            int newPrepared = At(sc.Prepared, to) - c.PreparedSpells.Count(s => !c.AlwaysPrepared.Contains(s));
            if (At(sc.Prepared, to) != At(sc.Prepared, from)) changes.Add(new(L("Prepared spells", "Conjuros preparados"), At(sc.Prepared, to).ToString(CultureInfo.InvariantCulture)));
            // A wizard prepares from the spellbook, which the picks above change: let the engine fill those by default.
            if (newPrepared > 0 && !sc.Spellbook)
            {
                // Spells the path itself gives at this level are not worth a pick.
                var path = sub ?? (picksSubclass && cls.Subclasses.Count == 1 ? cls.Subclasses[0] : null);
                var free = path?.AlwaysPrepared.GetValueOrDefault(to.ToString(CultureInfo.InvariantCulture)) ?? new();
                var opts = rules.Spells.Values.Where(s => OnList(s, 1, maxSpellLevel) && !c.PreparedSpells.Contains(s.Id) && !c.AlwaysPrepared.Contains(s.Id) && !free.Contains(s.Id))
                    .OrderByDescending(s => s.Level).ThenBy(s => s.Name, StringComparer.Ordinal).Select(SpellOption).ToList();
                if (opts.Count > 0) groups.Add(new LevelUpGroupVm(GSpells, "spells", L("Prepared spells", "Conjuros preparados"), "", opts, Math.Min(newPrepared, opts.Count)));
            }
        }

        int masteryNow = At(cls.WeaponMasteryCount, from), masteryNext = At(cls.WeaponMasteryCount, to);
        if (masteryNext > masteryNow && (c.HasFeature("weapon_mastery") || newFeatureIds.Contains("weapon_mastery")))
        {
            changes.Add(new(L("Weapon masteries", "Maestrías con armas"), masteryNext.ToString(CultureInfo.InvariantCulture)));
            var opts = rules.Weapons.Values.Where(w => w.Mastery is not null && Stats.TrainedWith(c, w) && !c.WeaponMasteries.Contains(w.Id))
                .OrderBy(w => w.Name, StringComparer.Ordinal)
                .Select(w => new LevelUpOptionVm(w.Id, w.Name, Title(w.Mastery), "weapon", MasteryText(rules, w.Mastery), Cite(w))).ToList();
            if (opts.Count > 0) groups.Add(new LevelUpGroupVm(GMastery, "mastery", L("Weapon Mastery", "Maestría con armas"), "", opts, Math.Min(masteryNext - masteryNow, opts.Count)));
        }

        // Resource pools whose maximum grows with level.
        foreach (var fid in c.Features.Concat(newFeatureIds).Distinct())
            if (rules.Features.TryGetValue(fid, out var rf) && rf.Resource is { MaxByLevel.Count: > 0 } rs)
            {
                int a = At(rs.MaxByLevel, from), b = At(rs.MaxByLevel, to);
                if (b != a || !c.Features.Contains(fid)) changes.Add(new(rf.Name, b == 1 ? L("1 use", "1 uso") : L($"{b} uses", $"{b} usos")));
            }

        return new LevelUpVm(c.Id, c.Name, PortraitKey(c.Id), cls.Name, from, to, hp, hpDetail, c.MaxHp + hp, changes, gained, groups);
    }

    /// <summary>The player's picks as engine choices; null when nothing was picked (the engine then applies the class defaults).</summary>
    public static LevelUpChoices? ToChoices(GamePacks packs, PartyMemberView m, LevelUpChoiceVm picks)
    {
        var rules = packs.Rules;
        var c = m.Sheet;
        var choices = new LevelUpChoices();
        bool any = false;
        foreach (var (group, ids) in picks.Picks)
        {
            if (ids is null || ids.Count == 0) continue;
            switch (group)
            {
                case GSubclass: choices.Subclass = ids[0]; any = true; break;
                case GAsi:
                {
                    var abilities = new List<Ability>();
                    foreach (var id in ids)
                        if (Enum.TryParse<Ability>(id, true, out var a) && !abilities.Contains(a)) abilities.Add(a);
                    // Two points on one ability = one entry (+2); one point each on two = two entries (+1 each).
                    if (abilities.Count is 1 or 2) { choices.Asi = abilities; any = true; }
                    break;
                }
                case GFeat: choices.Feat = ids[0]; any = true; break;
                case GCantrips: choices.NewCantrips = ids.ToList(); any = true; break;
                case GSpells: choices.NewPreparedSpells = ids.ToList(); any = true; break;
                case GSpellbook: choices.NewSpellbookSpells = ids.ToList(); any = true; break;
                case GMastery:
                    // The engine replaces the whole list when one is given: keep what is already mastered.
                    choices.WeaponMasteries = c.WeaponMasteries.Concat(ids).Distinct().ToList(); any = true; break;
                default:
                    if (group.StartsWith(GFeaturePrefix, StringComparison.Ordinal))
                    {
                        string fid = group[GFeaturePrefix.Length..];
                        if (rules.Features.ContainsKey(fid)) { choices.FeatureChoices[fid] = string.Join(",", ids); any = true; }
                    }
                    break;
            }
        }
        if (choices.Feat is not null) choices.Asi = null; // a feat replaces the Ability Score Improvement
        return any ? choices : null;
    }
}
