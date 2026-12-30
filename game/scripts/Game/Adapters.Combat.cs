using static DmGame.Game.LocalRules;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;
using DmGame.UI;
using DmGame.UI.Models;

namespace DmGame.Game;

/// <summary>
/// Engine combat data → combat HUD view models. Pure functions: nothing here rolls, decides legality or derives a
/// rule; numbers come from engine functions, rules data or committed events. Non-party creatures are described only
/// by what <see cref="SceneView"/> exposes (band, conditions, attitude).
/// </summary>
public static partial class Adapters
{
    // ── small helpers ──────────────────────────────────────────────────────────────────────────────────────

    static string Sentence(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        var s = LocalRules.Word(id) ?? id.Replace('_', ' ');
        return char.ToUpperInvariant(s[0]) + s[1..];
    }

    static string CName(GameSession session, string? id) =>
        id is null ? "" : session.State.Creatures.TryGetValue(id, out var c) ? c.Name : Sentence(id.Contains(':') ? id[(id.IndexOf(':') + 1)..] : id);

    static string SideWord(string side) => side switch { "party" => "party", "enemies" or "hostile" => "hostile", _ => "neutral" };

    static string SideOfCreature(GameSession session, string? id)
    {
        if (id is null) return "neutral";
        var cb = session.State.Encounter?.Find(id);
        if (cb is not null) return SideWord(cb.Side);
        if (session.State.PartyIds.Contains(id)) return "party";
        return session.State.Creatures.TryGetValue(id, out var c) && c.Attitude == Attitude.Hostile ? "hostile" : "neutral";
    }

    static CombatConditionVm ConditionVm(Rulepack rules, string id, int rounds = 0) =>
        rules.Conditions.TryGetValue(id, out var def) ? new CombatConditionVm(id, def.Name, def.Description, rounds) : new CombatConditionVm(id, Sentence(id), "", rounds);

    static string ConditionName(Rulepack rules, string id) => rules.Conditions.TryGetValue(id, out var d) ? d.Name : Sentence(id);

    static int Int(JsonObject d, string key, int fallback = 0)
    {
        try { return d.TryGetPropertyValue(key, out var n) && n is JsonValue v ? (v.TryGetValue<int>(out int i) ? i : v.TryGetValue<double>(out double f) ? (int)f : fallback) : fallback; }
        catch { return fallback; }
    }

    static bool Flag(JsonObject d, string key)
    {
        try { return d.TryGetPropertyValue(key, out var n) && n is JsonValue v && v.TryGetValue<bool>(out bool b) && b; }
        catch { return false; }
    }

    static string Str(JsonObject d, string key, string fallback = "")
    {
        try { return d.TryGetPropertyValue(key, out var n) && n is JsonValue v && v.TryGetValue<string>(out string? s) && s is not null ? s : fallback; }
        catch { return fallback; }
    }

    static string Cite(SourceRef? s) => s is { Page: > 0 } ? $"{s.Doc} p. {s.Page}" : "";

    static string RangeText(int ft) => ft <= 0 ? "" : ft + L(" ft", " pies");

    static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));

    static string CostWord(string cost) => cost switch { "action" => L("Action", "Acción"), "bonus" => L("Bonus action", "Acción adicional"), "reaction" => L("Reaction", "Reacción"), "free" => L("Free", "Gratis"), "attack" => L("Attack", "Ataque"), _ => Sentence(cost) };

    // ── initiative ─────────────────────────────────────────────────────────────────────────────────────────

    public static InitiativeVm Initiative(GamePacks packs, SceneView v)
    {
        var list = new List<CombatantVm>();
        if (v.Combat is not { } cv) return new InitiativeVm(0, "", list);
        foreach (var e in cv.Order)
        {
            var member = v.Party.FirstOrDefault(p => p.Sheet.Id == e.CreatureId);
            if (member is not null)
            {
                var s = member.Sheet;
                var conds = member.Conditions.Select(id =>
                    ConditionVm(packs.Rules, id, s.Effects.FirstOrDefault(x => x.Condition == id)?.RoundsLeft ?? 0)).ToList();
                list.Add(new CombatantVm(e.CreatureId, e.Name, PortraitKey(e.CreatureId), SideWord(e.Side), e.Initiative,
                    s.Hp, s.MaxHp, s.TempHp, "", true, s.Dead, e.Surprised, s.Concentration is not null, s.PlayerControlled, conds));
                continue;
            }
            var c = v.Creatures.FirstOrDefault(x => x.Id == e.CreatureId);
            string band = c?.HpBand ?? "";
            bool dead = c?.HpBand == "dead" || (c is null && e.Out);
            if (band is "dead" or "down") band = "";
            var cc = (c?.Conditions ?? new List<string>()).Select(id => ConditionVm(packs.Rules, id)).ToList();
            list.Add(new CombatantVm(e.CreatureId, e.Name, PortraitKey(e.CreatureId), SideWord(e.Side), e.Initiative,
                HpBand: band, ShowExactHp: false, Dead: dead || (e.Out && c?.HpBand is "down"), Surprised: e.Surprised, Conditions: cc));
        }
        return new InitiativeVm(cv.Round, cv.ActiveId, list);
    }

    // ── action bar ─────────────────────────────────────────────────────────────────────────────────────────

    static bool IsSlot(LegalAction a) => a.Type is not (CommandType.Move or CommandType.EndTurn or CommandType.Reaction or CommandType.Improvised or CommandType.Equip);

    static bool NeedsCreatureTarget(LegalAction a) => !a.NeedsPoint && a.Area is null && a.Type switch
    {
        CommandType.Attack => a.ActionId is null || a.RangeFt > 0,   // Multiattack (no range) picks targets per step
        CommandType.Help or CommandType.Influence or CommandType.Stabilize or CommandType.SummonAttack => true,
        _ => false,
    };

    public static string ActionIcon(LegalAction a)
    {
        string Pick(params string[] ids) => ids.FirstOrDefault(i => !string.IsNullOrEmpty(i) && Icons.Has(i)) ?? "action";
        return a.Type switch
        {
            CommandType.Attack => a.Option switch
            {
                "grapple" => Pick("grapple", "unarmed", "attack"),
                "shove_push" or "shove_prone" => Pick("shove", "unarmed", "attack"),
                "damage" => Pick("unarmed", "attack"),
                _ => a.RangeFt > 10 ? Pick("ranged", "attack") : Pick("attack"),
            },
            CommandType.SummonAttack => Pick("force", "attack"),
            CommandType.Magic => Pick("spell"),
            CommandType.Dash => Pick("dash"),
            CommandType.Disengage => Pick("disengage"),
            CommandType.Dodge => Pick("dodge"),
            CommandType.Help => Pick("help"),
            CommandType.Hide => Pick("hide"),
            CommandType.Search => Pick("search"),
            CommandType.Study => Pick("study"),
            CommandType.Influence => Pick("influence", "talk"),
            CommandType.Ready => Pick("ready"),
            CommandType.Utilize => Pick("item", "use"),
            CommandType.UseFeature or CommandType.UseAction => Pick("feature"),
            CommandType.Escape => Pick("grappled", "grapple"),
            CommandType.Stabilize => Pick("heart", "healing"),
            CommandType.Flee => Pick("dash", "door"),
            CommandType.Surrender => Pick("hand"),
            CommandType.EndTurn => Pick("end_turn"),
            CommandType.Move => Pick("movement"),
            CommandType.Reaction => Pick("reaction"),
            _ => Pick("action"),
        };
    }

    /// <summary>What a spell does says more on a small button than its school: its damage, its healing, the state it leaves; then the school.</summary>
    static string SpellIcon(SpellDef sp)
    {
        if (Icons.Has(sp.Id)) return sp.Id;
        var all = sp.Effects.Concat(sp.Effects.Where(e => e.Summon?.Attack is not null).Select(e => e.Summon!.Attack!)).ToList();
        if (all.FirstOrDefault(e => e.Type == EffectType.Damage && e.DamageType is { } t && Icons.Has(t)) is { } hurt) return hurt.DamageType!;
        if (all.Any(e => e.Type is EffectType.Heal or EffectType.Revive or EffectType.RemoveCondition)) return "healing";
        if (all.FirstOrDefault(e => e.Type == EffectType.Condition && e.Condition is { } k && Icons.Has(k)) is { } state) return state.Condition!;
        return Icons.Has(sp.School) ? sp.School : "spell";
    }

    static string DurationText(SpellDef sp)
    {
        string unit = sp.Duration.Unit.ToString().ToLowerInvariant();
        if (unit == "instant") return "";
        if (Loc.Language == "es") unit = unit switch { "rounds" => sp.Duration.Amount == 1 ? "asalto" : "asaltos", "minutes" => sp.Duration.Amount == 1 ? "minuto" : "minutos", "hours" => sp.Duration.Amount == 1 ? "hora" : "horas", _ => unit };
        string t = sp.Duration.Amount == 1 ? $"1 {unit.TrimEnd('s')}" : $"{sp.Duration.Amount} {unit}";
        return sp.Concentration ? L("Concentration, ", "Concentración, ") + t : t;
    }

    static ActionSlotVm Slot(GameSession session, Creature? me, LegalAction a, int index, int hotkey, string selected)
    {
        var rules = LocalRules.Display(session.Packs).Rules;
        string id = "a" + index;
        string label = Sentence(LocalRules.Name(session.Packs, a.Label)), icon = ActionIcon(a), group = "common", subtitle = "", rulesText = "", preview = "", citation = "", tint = "";
        int usesLeft = -1, usesMax = -1, spellLevel = -1;
        bool conc = false, ritual = false;
        string range = RangeText(a.RangeFt);

        switch (a.Type)
        {
            case CommandType.Attack or CommandType.SummonAttack:
                group = "attack";
                if (a.WeaponId is not null && rules.Weapons.TryGetValue(a.WeaponId, out var w))
                {
                    label = w.Name;
                    bool thrown = !w.Ranged && w.Has("thrown");
                    if (w.Ranged) icon = Icons.Has("ranged") ? "ranged" : icon;
                    else if (Icons.Has(w.DamageType)) icon = w.DamageType;
                    string rangeText = w.Range is { } r && (w.Ranged || thrown) ? $"{r.Normal}/{r.Long} ft" : range;
                    subtitle = Join(w.Ranged ? L("Ranged weapon", "Arma a distancia") : thrown ? L("Melee or thrown weapon", "Cuerpo a cuerpo o arrojadiza") : L("Melee weapon", "Arma cuerpo a cuerpo"), CostWord(a.Cost), rangeText);
                    preview = $"[b]{w.Damage}[/b] {Damage(w.DamageType)}" + (w.VersatileDamage is not null ? $" ({w.VersatileDamage} {L("two-handed", "a dos manos")})" : "");
                    var props = w.Properties.Select(Title).ToList();
                    rulesText = string.Join(", ", props);
                    if (me is not null && Stats.HasMastery(me, w) && w.Mastery is not null) rulesText = Join(rulesText, L("Mastery: ", "Maestría: ") + Sentence(w.Mastery));
                    if (w.Ammunition is not null && me is not null) { usesLeft = me.ItemCount(w.Ammunition); }
                    citation = Cite(w.Source);
                    tint = w.DamageType;
                }
                else if (a.ActionId is not null && me?.Actions.Concat(me.BonusActions).FirstOrDefault(x => x.Id == a.ActionId) is { } ma)
                {
                    subtitle = Join(ma.Kind == MonsterActionKind.Multiattack ? L("Multiattack", "Ataque múltiple") : L("Attack", "Ataque"), CostWord(a.Cost), range);
                    if (ma.Attack?.Bonus is int b) preview = $"[b]{UiKit.Signed(b)}[/b] {L("to hit", "al ataque")}";
                    if (ma.Damage.Count > 0)
                    {
                        preview = Join(preview, string.Join(" + ", ma.Damage.Select(d => $"[b]{d.Dice}[/b] {Damage(d.Type)}")));
                        tint = ma.Damage[0].Type;
                    }
                    rulesText = ma.Description;
                }
                else if (a.Type == CommandType.SummonAttack)
                    subtitle = Join(L("Summon", "Invocación"), CostWord(a.Cost));
                else
                    subtitle = Join(L("Unarmed strike", "Ataque sin armas"), CostWord(a.Cost), range);
                break;

            case CommandType.Magic when a.SpellId is not null && rules.Spells.TryGetValue(a.SpellId, out var sp):
                group = "spell";
                label = sp.Name;
                icon = SpellIcon(sp);
                spellLevel = sp.Level; conc = sp.Concentration; ritual = sp.Ritual;
                subtitle = Join(sp.Level == 0 ? L($"{Sentence(sp.School)} cantrip", $"Truco de {Damage(sp.School)}") : L($"Level {sp.Level} {sp.School}", $"{Sentence(sp.School)} de nivel {sp.Level}"), CostWord(a.Cost),
                    sp.Touch ? L("Touch", "Toque") : sp.RangeFt > 0 ? sp.RangeFt + L(" ft", " pies") : L("Self", "Lanzador"), DurationText(sp));
                rulesText = sp.Description;
                if (me is not null)
                    preview = $"{L("Spell attack", "Ataque de conjuro")} [b]{UiKit.Signed(Stats.SpellAttackBonus(rules, me))}[/b]  ·  {L("Save", "Salvación")} [b]{L("DC", "CD")} {Stats.SpellSaveDc(rules, me)}[/b]";
                if (a.SlotLevels.Count > 0 && me is not null) { usesLeft = me.SlotsLeft(a.SlotLevels[0]); usesMax = me.Resources.TryGetValue(Creature.SlotKey(a.SlotLevels[0]), out var pool) ? pool.Max : -1; }
                citation = Cite(sp.Source);
                break;

            case CommandType.UseFeature when a.FeatureId is not null && rules.Features.TryGetValue(a.FeatureId, out var f):
            {
                group = "feature";
                var fa = f.Actions.FirstOrDefault(x => x.Id == a.ActionId);
                subtitle = Join(L("Feature", "Rasgo"), CostWord(a.Cost), range);
                rulesText = fa is { Description.Length: > 0 } ? fa.Description : f.Description;
                if (fa?.Resource is { } res && me is not null && me.Resources.TryGetValue(res, out var pool)) { usesLeft = pool.Current; usesMax = pool.Max; }
                icon = fa is not null && Icons.Has(fa.Id) ? fa.Id : Icons.Has(f.Id) ? f.Id : icon;
                if (fa?.Handler == "metamagic" && me is not null)
                {
                    if (me.Resources.TryGetValue(Metamagic.Points, out var points)) { usesLeft = points.Current; usesMax = points.Max; }
                    if (session.State.Encounter?.Turn.Metamagic == fa.Id) { label = "★ " + label; subtitle = L("Ready for your next spell", "Listo para tu próximo conjuro"); }
                }
                citation = Cite(f.Source);
                break;
            }

            case CommandType.UseAction:
            {
                group = "feature";
                var ma = me?.Actions.Concat(me.BonusActions).FirstOrDefault(x => x.Id == a.ActionId);
                subtitle = Join(L("Ability", "Capacidad"), CostWord(a.Cost), range);
                rulesText = ma?.Description ?? "";
                if (a.SpellId is not null && rules.Spells.TryGetValue(a.SpellId, out var sp2)) { icon = SpellIcon(sp2); if (rulesText.Length == 0) rulesText = sp2.Description; }
                break;
            }

            case CommandType.Utilize when a.ItemId is not null:
                group = "item";
                if (rules.Gear.TryGetValue(a.ItemId, out var g))
                {
                    label = g.Name;
                    icon = g.Kind == "potion" && Icons.Has("potion") ? "potion" : g.Kind == "scroll" && Icons.Has("scroll") ? "scroll" : icon;
                    subtitle = Join(Sentence(g.Kind), CostWord(a.Cost));
                    rulesText = g.Description;
                    citation = Cite(g.Source);
                }
                if (me is not null) { usesLeft = me.ItemCount(a.ItemId); usesMax = usesLeft; }
                break;

            default:
                subtitle = Join(CostWord(a.Cost), range);
                break;
        }

        bool enabled = true; string reason = "";
        if (NeedsCreatureTarget(a) && a.TargetIds.Count == 0)
        {
            enabled = false;
            reason = a.RangeFt > 0 ? L($"No valid target within {a.RangeFt} ft.", $"Ningún objetivo válido a {a.RangeFt} pies.") : L("No valid target.", "Ningún objetivo válido.");
        }
        return new ActionSlotVm(id, label, icon, group, a.Cost == "movement" ? "free" : a.Cost, enabled, reason, hotkey, usesLeft, usesMax,
            subtitle, rulesText, preview, citation, spellLevel, conc, ritual, tint, a.TargetIds.Count);
    }

    public static ActionBarVm ActionBar(GameSession session, SceneView v, IReadOnlyList<LegalAction> legal, string selectedSlotId, bool waitingForDm)
    {
        var rules = LocalRules.Display(session.Packs).Rules;
        var cv = v.Combat;
        string actorId = cv?.ActiveId ?? "";
        string actorName = cv?.Order.FirstOrDefault(o => o.CreatureId == actorId)?.Name ?? CName(session, actorId);
        var member = v.Party.FirstOrDefault(p => p.Sheet.Id == actorId);
        var me = member?.Sheet;
        var enc = session.State.Encounter;

        bool playerTurn = cv is { PlayerToAct: true } && me is { PlayerControlled: true } && cv.Reaction is null;
        var mode = waitingForDm ? ActionBarMode.WaitingForDm : playerTurn ? ActionBarMode.PlayerTurn : ActionBarMode.OtherTurn;
        string status = mode switch
        {
            ActionBarMode.WaitingForDm => "The Dungeon Master is weighing it…",
            ActionBarMode.OtherTurn => actorName.Length > 0 ? $"{actorName} is acting…" : "",
            _ => "",
        };

        var slots = new List<ActionSlotVm>();
        if (playerTurn || waitingForDm)
        {
            int hot = 0;
            for (int i = 0; i < legal.Count; i++)
            {
                if (!IsSlot(legal[i]) || legal[i].Type == CommandType.Surrender) continue;
                hot++;
                slots.Add(Slot(session, me, legal[i], i, hot <= 9 ? hot : 0, selectedSlotId));
            }
            // Giving up is last in the row and has no number key: it must never be one slip away.
            int yield = legal.ToList().FindIndex(a => a.Type == CommandType.Surrender);
            if (yield >= 0) slots.Add(Slot(session, me, legal[yield], yield, 0, selectedSlotId));
        }

        List<CombatSpellSlotsVm>? spellSlots = null;
        string concentrating = "";
        int moveMax = 30, attacksLeft = 0;
        bool reaction = true;
        if (me is not null)
        {
            for (int l = 1; l <= 9; l++)
                if (me.Resources.TryGetValue(Creature.SlotKey(l), out var pool) && pool.Max > 0)
                    (spellSlots ??= new()).Add(new CombatSpellSlotsVm(l, pool.Current, pool.Max));
            if (me.Concentration is { } c)
                concentrating = rules.Spells.TryGetValue(c.Key, out var sp) ? sp.Name : Sentence(c.Key);
            moveMax = member!.Speed;
        }
        int moveLeft = cv?.MovementLeftFt ?? 0;
        if (enc is { Over: false })
        {
            if (enc.Turn.ActorId == actorId || enc.ActiveId == actorId)
            {
                attacksLeft = enc.Turn.AttacksLeft;
                moveMax = Math.Max(moveMax + enc.Turn.ExtraMovementFt, moveLeft);
            }
            reaction = !(enc.Find(actorId)?.ReactionUsed ?? false);
        }
        bool actionAvail = cv is not null && (!cv.ActionUsed || (enc?.Turn.ExtraActions ?? 0) > 0);
        return new ActionBarVm(actorId, actorName, PortraitKey(actorId), mode, status,
            actionAvail, cv is not null && !cv.BonusUsed, reaction, moveLeft, Math.Max(moveMax, moveLeft), attacksLeft,
            slots, spellSlots, playerTurn && !waitingForDm, concentrating, selectedSlotId ?? "");
    }

    // ── targeting ──────────────────────────────────────────────────────────────────────────────────────────

    public static TargetPromptVm TargetPrompt(GamePacks packs, LegalAction a, string slotId, int picks = 1)
    {
        string area = a.Area is { } ar ? AreaText(ar) : "";
        string name = a.Label.StartsWith("Attack with ", StringComparison.Ordinal) ? a.Label["Attack with ".Length..]
            : a.Label.StartsWith("Cast ", StringComparison.Ordinal) ? a.Label["Cast ".Length..] : a.Label;
        name = Sentence(LocalRules.Name(packs, name));
        return new TargetPromptVm(slotId, name, ActionIcon(a), a.TargetIds.Count, a.RangeFt, picks, 0, a.NeedsPoint, area);
    }

    static string AreaText(object area)
    {
        // AreaSpec is rules data; read its public shape reflectively so this adapter does not pin its field names.
        try
        {
            var t = area.GetType();
            string shape = t.GetProperty("Shape")?.GetValue(area)?.ToString()?.ToLowerInvariant() ?? "";
            object? size = t.GetProperty("SizeFt")?.GetValue(area) ?? t.GetProperty("RadiusFt")?.GetValue(area) ?? t.GetProperty("LengthFt")?.GetValue(area);
            return size is int n && n > 0 ? (Loc.Language == "es" ? $"{LocalRules.Word(shape) ?? shape} de {n} pies" : $"{n} ft {shape}").Trim() : Sentence(shape);
        }
        catch { return ""; }
    }

    static string BandOfSheet(Creature c) =>
        c.Dead ? "dead" : c.Hp <= 0 ? "down" : c.Hp >= c.MaxHp ? "unhurt" : c.Hp * 4 <= c.MaxHp ? "near_death" : c.Hp * 2 <= c.MaxHp ? "bloodied" : "hurt";

    public static TargetPreviewVm? TargetPreview(GameSession session, SceneView v, LegalAction a, string actorId, string targetId)
    {
        // What the acting character knows before the roll: their own bonus or DC and the dice. Never the target's AC or a chance.
        string name, attitude, band;
        var member = v.Party.FirstOrDefault(p => p.Sheet.Id == targetId);
        if (member is not null) { name = member.Sheet.Name; attitude = "party"; band = BandOfSheet(member.Sheet); }
        else if (v.Creatures.FirstOrDefault(c => c.Id == targetId) is { } c) { name = c.Name; attitude = c.Attitude; band = c.HpBand; }
        else return null;
        bool legal = a.TargetIds.Contains(targetId);
        string dice = "", type = "";
        if (a.WeaponId is not null && LocalRules.Display(session.Packs).Rules.Weapons.TryGetValue(a.WeaponId, out var w)) { dice = w.Damage; type = w.DamageType; }
        if (a.Type == CommandType.Attack && session.PreviewAttack(actorId, a, targetId) is { } pre)
            return new TargetPreviewVm(name, attitude, "bonus", ToHitBonus: pre.ToHitBonus, DamageDice: pre.Damage, DamageType: pre.DamageType, AverageDamage: (float)pre.AverageDamage,
                HpBand: band is "dead" or "down" ? "" : band, Reasons: pre.Modifiers.Where(m => m.Value != 0).Select(m => $"{Sentence(m.Label)} {(m.Value >= 0 ? "+" : "")}{m.Value}").ToList(),
                Warning: legal ? "" : a.RangeFt > 0 ? L($"Out of range ({a.RangeFt} ft) or out of sight.", $"Fuera de alcance ({a.RangeFt} pies) o de la vista.") : L("Not a valid target.", "No es un objetivo válido."), OutOfRange: !legal);
        string warning = legal ? "" : a.RangeFt > 0 ? L($"Out of range ({a.RangeFt} ft) or out of sight.", $"Fuera de alcance ({a.RangeFt} pies) o de la vista.") : L("Not a valid target.", "No es un objetivo válido.");
        string shownBand = band is "dead" or "down" ? "" : band;
        if (a.SpellId is { } spellId && LocalRules.Display(session.Packs).Rules.Spells.TryGetValue(spellId, out var spell) && session.State.Creatures.TryGetValue(actorId, out var caster))
        {
            // The caster's own numbers from rules data: spell attack bonus or save DC, and the base dice (no upcast or cantrip scaling shown).
            var hurt = spell.Effects.FirstOrDefault(x => x.Dice is { Length: > 0 } && x.DamageType is { Length: > 0 });
            if (hurt is not null)
            {
                dice = spell.Targeting?.AllowRepeat == true && a.MaxTargets > 1 ? $"{a.MaxTargets} × {hurt.Dice}" : hurt.Dice!;
                type = hurt.DamageType!;
            }
            if (spell.Effects.Any(x => x.Attack is not null))
            {
                int bonus = Stats.SpellAttackBonus(LocalRules.Display(session.Packs).Rules, caster);
                return new TargetPreviewVm(name, attitude, "bonus", ToHitBonus: bonus, DamageDice: dice, DamageType: type, HpBand: shownBand,
                    Reasons: new[] { Loc.Language == "es" ? "Ataque de conjuro" : "Spell attack" }, Warning: warning, OutOfRange: !legal);
            }
            if (spell.Effects.FirstOrDefault(x => x.Save is not null)?.Save is { } save)
                return new TargetPreviewVm(name, attitude, "dc", SaveAbility: save.Ability.ToString(), SaveDc: Stats.SpellSaveDc(LocalRules.Display(session.Packs).Rules, caster),
                    DamageDice: dice, DamageType: type, HpBand: shownBand, Warning: warning, OutOfRange: !legal);
        }
        return new TargetPreviewVm(name, attitude, "auto", DamageDice: dice, DamageType: type, HpBand: band is "dead" or "down" ? "" : band,
            Warning: legal ? "" : a.RangeFt > 0 ? L($"Out of range ({a.RangeFt} ft) or out of sight.", $"Fuera de alcance ({a.RangeFt} pies) o de la vista.") : L("Not a valid target.", "No es un objetivo válido."), OutOfRange: !legal);
    }

    // ── reaction prompt ────────────────────────────────────────────────────────────────────────────────────

    public static ReactionPromptVm? Reaction(GameSession session, SceneView v)
    {
        if (v.Combat?.Reaction is not { } r || r.Options.Count == 0) return null;
        var rules = LocalRules.Display(session.Packs).Rules;
        string option = r.Options[0];
        rules.Spells.TryGetValue(option, out var sp);
        rules.Features.TryGetValue(option == "deflect_and_return" ? "deflect_attacks" : option, out var f);
        string Named(string id) => id == "deflect_and_return" ? L("Deflect and return", "Desviar y devolver")
            : rules.Spells.TryGetValue(id, out var s) ? s.Name : rules.Features.TryGetValue(id, out var x) ? x.Name : Sentence(id);
        string title = Named(option);
        string icon = sp is not null ? SpellIcon(sp) : Icons.Has("reaction") ? "reaction" : "action";
        string decider = CName(session, r.DeciderId), attacker = CName(session, r.AttackerId);
        string victim = session.State.Encounter?.Pending is { } p0 ? CName(session, p0.Attack.TargetId) : decider;   // Cutting Words: a friend may be the one attacked
        string trigger = attacker.Length > 0 ? L($"{attacker} attacks {victim}.", $"{attacker} ataca a {victim}.") : L($"{decider} can react.", $"{decider} puede reaccionar.");
        if (session.State.Encounter?.Pending is { Landed: true }) trigger = L($"{attacker} has hurt {decider}.", $"{attacker} ha herido a {decider}.");
        string rollText = "", effect = sp?.Description ?? f?.Description ?? "", cost = "Your reaction";
        var pending = session.State.Encounter?.Pending;
        if (pending is not null && pending.DeciderId == r.DeciderId && pending.Attack.Rolled is { } rolled)
        {
            string attackName = "";
            if (pending.Attack.WeaponId is { } wid && rules.Weapons.TryGetValue(wid, out var w)) attackName = w.Name;
            else if (pending.Attack.ActionId is { } aid && r.AttackerId is not null && session.State.Creatures.TryGetValue(r.AttackerId, out var atk))
                attackName = atk.Actions.Concat(atk.BonusActions).Concat(atk.Reactions).FirstOrDefault(x => x.Id == aid)?.Name ?? "";
            string head = attackName.Length > 0 ? UiKit.Esc(attackName) + ": " : "";
            rollText = $"{head}[b]{rolled.Total}[/b] {L("to hit", "al ataque")}" + (rolled.Target is int ac ? (victim == decider ? L($" vs your AC {ac}", $" contra tu CA {ac}") : L($" vs AC {ac}", $" contra CA {ac}")) : "") + (pending.Attack.Crit ? " — critical hit" : " — hits");
        }
        if (sp is { Level: > 0 } && v.Party.FirstOrDefault(p => p.Sheet.Id == r.DeciderId)?.Sheet is { } me)
        {
            int lvl = Spellcasting.LowestSlot(me, sp.Level);
            cost = $"Your reaction · one level {lvl} slot ({me.SlotsLeft(lvl)} left)";
        }
        if (option == "deflect_and_return") cost = L("Your reaction · 1 Focus Point only if nothing is left of the blow", "Tu reacción · 1 punto de foco solo si no queda nada del golpe");
        var others = r.Options.Skip(1).Select(o => new ReactionChoiceVm(o, Named(o), rules.Spells.TryGetValue(o, out var os) ? os.Description : rules.Features.TryGetValue(o, out var of) ? of.Description : "")).ToList();
        return new ReactionPromptVm(option, title, icon, decider, PortraitKey(r.DeciderId), trigger, rollText, effect, cost,
            Cite(sp?.Source ?? f?.Source), r.AttackerId is null ? "" : PortraitKey(r.AttackerId), others);
    }

    // ── combat log ─────────────────────────────────────────────────────────────────────────────────────────

    static LogRollVm? RollOf(JsonObject d, string label, string targetLabel, int target, bool success, bool crit)
    {
        if (d["roll"] is not JsonObject roll) return null;
        int natural = Int(roll, "natural"), other = Int(roll, "other");
        string mode = Str(roll, "mode", "normal");
        var mods = new List<LogModVm>();
        if (d["modifiers"] is JsonArray ma)
            foreach (var m in ma.OfType<JsonObject>()) mods.Add(new LogModVm(Sentence(Str(m, "label")), Int(m, "value")));
        if (d["bonus_dice"] is JsonArray bd)
            foreach (var m in bd.OfType<JsonObject>()) mods.Add(new LogModVm($"{Sentence(Str(m, "label"))} ({Str(m, "dice")})", Int(m, "total")));
        var reasons = new List<string>();
        foreach (string k in new[] { "advantage", "disadvantage" })
            if (d[k] is JsonArray ra) reasons.AddRange(ra.Select(x => x?.ToString() ?? "").Where(x => x.Length > 0));
        return new LogRollVm(label, natural, other, mode, mods, Int(d, "total"), targetLabel, target, success, crit, string.Join("; ", reasons));
    }

    static List<LogDamageVm> DamageOf(JsonObject d)
    {
        var list = new List<LogDamageVm>();
        if (d["parts"] is JsonArray parts)
            foreach (var p in parts.OfType<JsonObject>())
                list.Add(new LogDamageVm("", Array.Empty<int>(), 0, Int(p, "final"), Str(p, "type"), Str(p, "note")));
        return list;
    }

    public static CombatLogEntryVm? LogEntry(GameSession session, GameEvent e, int round, string turnOwnerName)
    {
        if (!e.Public) return null;
        var rules = LocalRules.Display(session.Packs).Rules;
        var d = e.Data;
        string id = "e" + e.Seq;
        string actor = UiKit.Esc(CName(session, e.ActorId)), target = UiKit.Esc(CName(session, e.TargetId));
        string side = SideOfCreature(session, e.ActorId ?? e.TargetId);
        CombatLogEntryVm Entry(string cat, string summary, string outcome = "", LogRollVm? roll = null, IReadOnlyList<LogDamageVm>? dmg = null, string detail = "") =>
            new(id, round, turnOwnerName, cat, side, Capital(summary), outcome, roll, dmg, "", "", detail);
        // "the hired hand" opens a line like any other sentence, whatever markup stands before it.
        static string Capital(string s)
        {
            int i = 0;
            while (i < s.Length && s[i] == '[') { int end = s.IndexOf(']', i); if (end < 0) break; i = end + 1; }
            return i < s.Length ? s[..i] + char.ToUpperInvariant(s[i]) + s[(i + 1)..] : s;
        }

        switch (e.Type)
        {
            case RuleEvents.AttackRolled:
            {
                bool hit = Flag(d, "hit"), crit = Flag(d, "crit");
                string name = UiKit.Esc(Name(session.Packs, Str(d, "name", L("attack", "ataque"))));
                string opp = Flag(d, "opportunity") ? L(" (opportunity attack)", " (ataque de oportunidad)") : "";
                var roll = RollOf(d, Name(session.Packs, Str(d, "name", L("Attack", "Ataque"))), L("AC", "CA"), Int(d, "ac"), hit, crit);
                return Entry("attack", $"[b]{actor}[/b] → {target} · {name}{opp}: [b]{Int(d, "total")}[/b] {L("vs AC", "contra CA")} {Int(d, "ac")}", crit ? "crit" : hit ? "hit" : "miss", roll,
                    detail: Str(d, "cover", "none") is var cover && cover != "none" ? L("Cover: ", "Cobertura: ") + Sentence(cover) : "");
            }
            case RuleEvents.SaveRolled:
            {
                bool ok = Flag(d, "success");
                string label = LogLabel(session.Packs, Str(d, "label", L("Saving throw", "Tirada de salvación")));
                var roll = RollOf(d, label, L("DC", "CD"), Int(d, "dc"), ok, false);
                return Entry("save", $"[b]{actor}[/b] · {UiKit.Esc(label)}: [b]{Int(d, "total")}[/b] {L("vs DC", "contra CD")} {Int(d, "dc")}", ok ? "saved" : "failed", roll);
            }
            case RuleEvents.CheckRolled:
            {
                bool hasDc = d.ContainsKey("dc");
                bool ok = Flag(d, "success");
                string label = LogLabel(session.Packs, Str(d, "label", L("Check", "Prueba")));
                var roll = RollOf(d, label, L("DC", "CD"), Int(d, "dc"), ok, false);
                return Entry("other", $"[b]{actor}[/b] · {UiKit.Esc(label)}: [b]{Int(d, "total")}[/b]" + (hasDc ? $" {L("vs DC", "contra CD")} {Int(d, "dc")}" : ""), hasDc ? (ok ? "saved" : "failed") : "", roll);
            }
            case RuleEvents.DamageApplied:
            {
                int amount = Int(d, "amount");
                var parts = DamageOf(d);
                string types = string.Join(" + ", parts.Where(p => p.Total > 0).Select(p => $"{p.Total} {Damage(p.Type)}"));
                string tail = Flag(d, "died") ? L(" — slain", " — muere") : Flag(d, "downed") ? L(" — down", " — cae") : "";
                side = SideOfCreature(session, e.ActorId ?? e.TargetId);
                return Entry("damage", amount > 0 ? $"{target} {L("takes", "recibe")} [b]{amount}[/b] {L("damage", "de daño")}{(types.Length > 0 ? $" ({types})" : "")}{tail}" : $"{target} {L("takes no damage", "no recibe daño")}",
                    Flag(d, "crit") ? "crit" : "", null, parts);
            }
            case RuleEvents.HealApplied:
                return Entry("other", $"{target} {L("regains", "recupera")} [b]{Int(d, "amount")}[/b] {L("hit points", "puntos de golpe")}");
            case RuleEvents.TempHpGained:
                return Entry("other", $"{target} {L("gains", "gana")} [b]{Int(d, "amount")}[/b] {L("temporary hit points", "puntos de golpe temporales")}");
            case RuleEvents.ConditionApplied:
                return Entry("condition", $"{target} {L("is", "queda")} [b]{UiKit.Esc(ConditionName(rules, Str(d, "condition")))}[/b]" + (Int(d, "rounds") > 0 ? $" ({Int(d, "rounds")} {L("rounds", "asaltos")})" : ""));
            case RuleEvents.ConditionRemoved:
                return Entry("condition", $"{target} {L("is no longer", "ya no está")} {UiKit.Esc(ConditionName(rules, Str(d, "condition")))}", detail: Sentence(Str(d, "reason")));
            case RuleEvents.EffectResisted:
                return Entry("condition", $"{target} {L("is unaffected", "no se ve afectado")}" + (Str(d, "reason").Length > 0 ? $" ({UiKit.Esc(Sentence(Str(d, "reason")).ToLowerInvariant())})" : ""));
            case RuleEvents.CreatureDied:
                return Entry("damage", $"[b]{target}[/b] {L("dies", "muere")}");
            case RuleEvents.CreatureDowned:
                return Entry("damage", $"[b]{target}[/b] {(Flag(d, "knocked_out") ? L("is knocked out", "queda sin sentido") : L("falls", "cae"))}");
            case RuleEvents.CreatureStabilized:
                return Entry("other", $"{target} {L("is stable", "se estabiliza")}");
            case RuleEvents.CreatureRevived:
                return Entry("other", $"{target} {L("is back on their feet", "vuelve a estar en pie")}");
            case RuleEvents.DeathSaveRolled:
                return Entry("save", $"[b]{actor}[/b] · {L("death saving throw", "salvación contra muerte")}: [b]{Int(d, "total")}[/b] ({Int(d, "successes")} ✓ / {Int(d, "failures")} ✗)", Flag(d, "success") ? "saved" : "failed");
            case RuleEvents.SpellCast:
                return Entry("other", $"[b]{actor}[/b] {L("casts", "lanza")} [b]{UiKit.Esc(Name(session.Packs, Str(d, "name", Sentence(Str(d, "spell")))))}[/b]" + (Int(d, "slot_level") > 0 ? $" ({L("level", "espacio de nivel")} {Int(d, "slot_level")}{L(" slot", "")})" : ""));
            case RuleEvents.FeatureUsed:
                return Entry("other", $"[b]{actor}[/b] {L("uses", "usa")} {UiKit.Esc(Name(session.Packs, Str(d, "name", Sentence(Str(d, "feature")))))}");
            case RuleEvents.ItemUsed:
                return Entry("other", $"[b]{actor}[/b] {L("uses", "usa")} {UiKit.Esc(Name(session.Packs, Str(d, "name", Sentence(Str(d, "item")))))}");
            case RuleEvents.ActionUsed:
            {
                string action = Str(d, "action");
                if (action is "attack" or "") return null;
                return Entry("other", $"[b]{actor}[/b] · {UiKit.Esc(Sentence(action))}" + (target.Length > 0 ? $" → {target}" : ""), detail: Str(d, "detail"));
            }
            case RuleEvents.ReactionTaken:
                return Entry("other", $"[b]{actor}[/b] {L("reacts", "reacciona")}: {UiKit.Esc(Sentence(Str(d, "reaction")))}");
            case RuleEvents.MasteryApplied:
                return Entry("other", $"{actor}: {UiKit.Esc(Sentence(Str(d, "mastery")))} {L("on", "sobre")} {target}", detail: Str(d, "detail"));
            case RuleEvents.RiderApplied:
            {
                string feature = Str(d, "feature");
                if (feature == "divine_sense")
                {
                    var sensed = (d["sensed"] as System.Text.Json.Nodes.JsonArray)?.Select(x => CName(session, (string?)x)).ToList() ?? new();
                    string what = sensed.Count == 0 ? L("no celestial, fiend or undead nearby", "ningún celestial, infernal ni muerto viviente cerca") : string.Join(", ", sensed);
                    return Entry("other", $"[b]{actor}[/b] {L("senses", "percibe")}: {UiKit.Esc(what)}");
                }
                string told = feature switch
                {
                    "frenzy" => L("Frenzy", "Frenesí"), "hunters_prey" => L("Hunter's Prey", "Presa del cazador"), _ => Sentence(feature),
                };
                return Entry("other", $"{actor}: {UiKit.Esc(told)}", detail: Str(d, "detail"));
            }
            case RuleEvents.ConcentrationEnded:
                return Entry("condition", $"{actor} {L("loses concentration", "pierde la concentración")}" + (Str(d, "key").Length > 0 ? $" {L("on", "en")} {UiKit.Esc(rules.Spells.TryGetValue(Str(d, "key"), out var cs) ? cs.Name : Sentence(Str(d, "key")))}" : ""));
            case RuleEvents.HiddenChanged:
                return Entry("other", Flag(d, "hidden") ? $"{actor} {L("slips out of sight", "desaparece de la vista")}" : $"{actor} {L("is revealed", "queda al descubierto")}");
            case RuleEvents.CreatureLeftCombat:
                return Entry("other", $"[b]{actor}[/b] {(Str(d, "how") == "surrendered" ? L("surrenders", "se rinde") : L("flees", "huye"))}");
            case RuleEvents.StoodUp:
                return Entry("other", $"{actor} {L("stands up", "se levanta")}");
            default:
                return null;
        }
    }

    /// <summary>"Dexterity save" and the like, as the engine labels its rolls.</summary>
    static string LogLabel(GamePacks packs, string label)
    {
        if (Loc.Language != "es") return label;
        foreach (var (tail, form) in new[] { (" saving throw", "Salvación de {0}"), (" save", "Salvación de {0}"), (" check", "Prueba de {0}") })
            if (label.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) return string.Format(form, Name(packs, label[..^tail.Length]));
        return Name(packs, label);
    }

    // ── floating text ──────────────────────────────────────────────────────────────────────────────────────

    public static FloatingTextVm? Floating(GameEvent e)
    {
        var d = e.Data;
        switch (e.Type)
        {
            case RuleEvents.DamageApplied:
            {
                int amount = Int(d, "amount");
                string type = "";
                int best = -1;
                if (d["parts"] is JsonArray parts)
                    foreach (var p in parts.OfType<JsonObject>())
                        if (Int(p, "final") > best) { best = Int(p, "final"); type = Str(p, "type"); }
                if (amount <= 0) return new FloatingTextVm(FloatingTextKind.Resisted);
                bool crit = Flag(d, "crit");
                return new FloatingTextVm(crit ? FloatingTextKind.Crit : FloatingTextKind.Damage, amount, type, crit);
            }
            case RuleEvents.HealApplied:
                return Int(d, "amount") > 0 ? new FloatingTextVm(FloatingTextKind.Heal, Int(d, "amount")) : null;
            case RuleEvents.TempHpGained:
                return Int(d, "amount") > 0 ? new FloatingTextVm(FloatingTextKind.Note, Int(d, "amount"), Text: $"+{Int(d, "amount")} {L("temp", "temporales")}") : null;
            case RuleEvents.AttackRolled:
                return Flag(d, "hit") ? null : new FloatingTextVm(FloatingTextKind.Miss);
            case RuleEvents.SaveRolled:
                return Flag(d, "success") ? new FloatingTextVm(FloatingTextKind.Save) : null;
            case RuleEvents.ConditionApplied:
                return Str(d, "condition").Length > 0 ? new FloatingTextVm(FloatingTextKind.ConditionGained, 0, Str(d, "condition"), Text: Sentence(Str(d, "condition"))) : null;
            case RuleEvents.ConditionRemoved:
                return Str(d, "condition").Length > 0 ? new FloatingTextVm(FloatingTextKind.ConditionLost, 0, Str(d, "condition"), Text: Sentence(Str(d, "condition"))) : null;
            case RuleEvents.EffectResisted:
                return new FloatingTextVm(FloatingTextKind.Resisted);
            default:
                return null;
        }
    }

    // ── DM checks (stakes card and roll) ───────────────────────────────────────────────────────────────────

    static string AbilityId(string ability) => ability.Length >= 3 ? ability[..3].ToLowerInvariant() : ability.ToLowerInvariant();

    static string AbilityWord(string ability) => LocalRules.Word(AbilityId(ability)) ?? AbilityId(ability) switch
    {
        "str" => "Strength", "dex" => "Dexterity", "con" => "Constitution", "int" => "Intelligence", "wis" => "Wisdom", "cha" => "Charisma", _ => Sentence(ability),
    };

    static RollMode ModeOf(string? advantage) => (advantage ?? "").ToLowerInvariant() switch
    {
        "advantage" => RollMode.Advantage, "disadvantage" => RollMode.Disadvantage, _ => RollMode.Normal,
    };

    public static CheckVm Check(GamePacks packs, CheckInfo c, SceneView v)
    {
        string what = c.Skill is { Length: > 0 } s ? (packs.Rules.Skills.TryGetValue(s, out var def) ? def.Name : Sentence(s)) : AbilityWord(c.Ability);
        string abil = AbilityId(c.Ability);
        var risk = c.Risk switch { "high" => CheckRisk.High, "low" => CheckRisk.Low, _ => CheckRisk.Moderate };
        string approach = c.Difficulty.Length > 0 ? $"{c.Label} · {c.Difficulty}" : c.Label;
        return new CheckVm("check", c.ActorName, PortraitKey(c.ActorId), L(what + " check", "Prueba de " + what), Icons.Has(abil) ? abil : "d20", approach, c.Stakes,
            c.Dc, c.Dc.HasValue, L("DC", "CD"), ModeOf(c.Advantage), "", risk, Array.Empty<ModifierVm>());
    }

    static readonly Regex ModTail = new(@"^(?<label>.*?)\s*(?<value>[+\-−]\d+)$", RegexOptions.Compiled);
    static readonly Regex ModHead = new(@"^(?<value>[+\-−]\d+)\s*(?<label>.*)$", RegexOptions.Compiled);

    public static RollVm Roll(CheckInfo? c, Dm.Core.Campaign.RollInfo r)
    {
        var mods = new List<ModifierVm>();
        foreach (string raw in r.Modifiers)
        {
            string text = raw.Trim();
            var m = ModTail.Match(text);
            if (!m.Success) m = ModHead.Match(text);
            if (m.Success && int.TryParse(m.Groups["value"].Value.Replace('−', '-'), out int value)) mods.Add(new ModifierVm(Sentence(m.Groups["label"].Value.Trim()), value));
            else if (text.Length > 0) mods.Add(new ModifierVm(text, 0));
        }
        var mode = c is not null ? ModeOf(c.Advantage) : RollMode.Normal;
        if (mode == RollMode.Normal && r.OtherDie is int other)
            mode = r.Natural >= other ? RollMode.Advantage : RollMode.Disadvantage;
        var outcome = r.Success
            ? (r.Natural == 20 ? RollOutcome.CriticalSuccess : RollOutcome.Success)
            : (r.Natural == 1 ? RollOutcome.CriticalFailure : RollOutcome.Failure);
        return new RollVm("check", r.Natural, r.OtherDie, mode, mods, r.Total, r.Dc, outcome, r.Dc.HasValue, "DC", "", r.Label);
    }
}
