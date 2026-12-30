using Dm.Core.Common;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;
using Dm.Core.World;

namespace Dm.Core.Rules;

public enum AttackSource { Weapon, Unarmed, Monster, Effect }

/// <summary>
/// One attack roll to resolve. Serialisable, because an attack that hits a player may wait for a reaction decision
/// (<see cref="PendingReaction"/>) between the roll and the damage.
/// </summary>
public sealed class AttackRequest
{
    public string AttackerId { get; set; } = "";
    public string TargetId { get; set; } = "";
    public AttackSource Source { get; set; }
    public string? WeaponId { get; set; }
    /// <summary>Monster action id.</summary>
    public string? ActionId { get; set; }
    public bool Thrown { get; set; }
    public bool TwoHanded { get; set; }
    /// <summary>The Light property's extra attack or a Cleave attack: no ability modifier to damage unless negative.</summary>
    public bool NoAbilityDamage { get; set; }
    public bool IsCleave { get; set; }
    public bool Opportunity { get; set; }
    public bool Readied { get; set; }
    /// <summary>Knock the target out instead of killing it (melee only).</summary>
    public bool KnockOut { get; set; }
    public bool UseInspiration { get; set; }
    /// <summary>Cunning Strike option: "poison", "trip" or "withdraw".</summary>
    public string? CunningStrike { get; set; }
    /// <summary>A blow of a Flurry of Blows, with the open hand's technique: "topple", "push" or "addle".</summary>
    public string? Flurry { get; set; }
    public Effect? Effect { get; set; }
    public EffectContext? EffectCtx { get; set; }
    /// <summary>Where a melee attack originates when not from the attacker's space (Spiritual Weapon).</summary>
    public GridPos? Origin { get; set; }
    public string? AdvantageReason { get; set; }

    // --- state between the roll and the damage ---
    public D20Result? Rolled { get; set; }
    public bool Crit { get; set; }
    public bool HadAdvantage { get; set; }
    public bool HadDisadvantage { get; set; }
    public int CoverBonus { get; set; }
    public string Cover { get; set; } = "none";
}

/// <summary>Attack rolls, critical hits, damage, weapon masteries, Sneak Attack and hit reactions (SRD 5.2.1 pp.14–16, 89–90).</summary>
public static class Attacks
{
    internal sealed class Profile
    {
        public string Name = "";
        public bool Melee = true, Spell, Weapon, Unarmed;
        public int ReachFt = 5, RangeFt, LongFt;
        public List<ModEntry> Bonus = new();
        public List<(DiceExpr Dice, string Type, bool WeaponDie)> Damage = new();
        public Ability Ability = Ability.Str;
        public int AbilityMod;
        public WeaponDef? WeaponDef;
        public MonsterAction? Action;
        public bool Mastery;
        public bool TwoHanded;
    }

    /// <summary>Longest melee reach the creature threatens with (equipped melee weapon, monster melee attacks, or 5 ft unarmed).</summary>
    public static int MeleeReach(Rulepack rules, Creature c)
    {
        int reach = 5;
        if (c.Equipped.MainHand is not null && rules.Weapons.TryGetValue(c.Equipped.MainHand, out var w) && !w.Ranged && w.Has("reach")) reach = 10;
        foreach (var a in c.Actions)
            if (a.Kind == MonsterActionKind.Attack && a.Attack is { Kind: AttackKind.MeleeWeapon or AttackKind.MeleeSpell } at) reach = Math.Max(reach, at.ReachFt);
        return reach;
    }

    /// <summary>Finesse uses the better of Strength and Dexterity; ranged weapons use Dexterity; other melee (and thrown melee) weapons use Strength.</summary>
    public static Ability WeaponAbility(Creature c, WeaponDef w)
    {
        if (Shillelagh(c, w) && c.Mod(c.SpellcastingAbility ?? Ability.Wis) > c.Mod(Ability.Str)) return c.SpellcastingAbility ?? Ability.Wis;
        if (c.HasFeature("pact_of_the_blade") && !w.Ranged && c.Mod(Ability.Cha) > Math.Max(c.Mod(Ability.Str), w.Has("finesse") ? c.Mod(Ability.Dex) : -5)) return Ability.Cha;
        if (w.Has("finesse") || c.HasFeature(MartialArts.Key) && c.Equipped.Armor is null && c.Equipped.Shield is null && MartialArts.IsMonkWeapon(w)) return c.Mod(Ability.Dex) > c.Mod(Ability.Str) ? Ability.Dex : Ability.Str;
        return w.Ranged ? Ability.Dex : Ability.Str;
    }

    /// <summary>The spell is on the club or staff this creature fights with.</summary>
    public static bool Shillelagh(Creature c, WeaponDef w) => w.Id is "club" or "quarterstaff" && c.Effects.Exists(e => e.Key == "shillelagh");

    public static bool CanTwoHand(Creature c, WeaponDef w) =>
        w.Has("versatile") && c.Equipped.Shield is null && (c.Equipped.OffHand is null || c.Equipped.OffHand == w.Id && c.Equipped.MainHand != w.Id);

    internal static Profile BuildProfile(RulesContext ctx, AttackRequest req, Creature attacker)
    {
        var rules = ctx.Rules;
        var p = new Profile();
        switch (req.Source)
        {
            case AttackSource.Weapon:
            {
                var w = rules.Weapon(req.WeaponId!);
                p.WeaponDef = w; p.Weapon = true; p.Name = w.Name;
                p.Melee = !w.Ranged && !req.Thrown;
                p.Ability = WeaponAbility(attacker, w);
                p.AbilityMod = attacker.Mod(p.Ability);
                p.Bonus.Add(new ModEntry(p.Ability.ToString(), p.AbilityMod));
                if (Stats.TrainedWith(attacker, w)) p.Bonus.Add(new ModEntry("proficiency", attacker.ProficiencyBonus));
                p.ReachFt = w.Has("reach") ? 10 : 5;
                if (!p.Melee && w.Range is not null) { p.RangeFt = w.Range.Normal; p.LongFt = w.Range.Long; }
                p.TwoHanded = w.Has("two_handed") || (p.Melee && (req.TwoHanded || CanTwoHand(attacker, w)));
                string dice = p.Melee && p.TwoHanded && w.VersatileDamage is not null ? w.VersatileDamage : w.Damage;
                var d = DiceExpr.Parse(dice);
                if (MartialArts.IsMonkWeapon(w) && MartialArts.Active(rules, attacker) && MartialArts.Die(rules, attacker) is var fist && fist.Average > d.Average) d = fist;
                if (p.Melee && Shillelagh(attacker, w)) d = attacker.Level >= 17 ? new DiceExpr(2, 6, 0) : new DiceExpr(1, attacker.Level >= 11 ? 12 : attacker.Level >= 5 ? 10 : 8, 0);
                int mod = req.NoAbilityDamage && p.AbilityMod > 0 ? 0 : p.AbilityMod;
                p.Damage.Add((d.AddModifier(mod), w.DamageType, true));
                p.Mastery = Stats.HasMastery(attacker, w);
                break;
            }
            case AttackSource.Unarmed:
                p.Unarmed = true; p.Name = "Unarmed Strike";
                bool trained = MartialArts.Active(rules, attacker);
                p.Ability = trained ? MartialArts.Best(attacker) : Ability.Str; p.AbilityMod = attacker.Mod(p.Ability);
                p.Bonus.Add(new ModEntry(p.Ability.ToString(), p.AbilityMod));
                p.Bonus.Add(new ModEntry("proficiency", attacker.ProficiencyBonus));
                p.Damage.Add((trained ? MartialArts.Die(rules, attacker).AddModifier(p.AbilityMod) : new DiceExpr(0, 0, Math.Max(0, 1 + p.AbilityMod)), "bludgeoning", false));
                break;
            case AttackSource.Monster:
            {
                var a = attacker.Actions.Concat(attacker.BonusActions).Concat(attacker.Reactions).First(x => x.Id == req.ActionId);
                var at = a.Attack ?? new AttackSpec();
                p.Action = a; p.Name = a.Name;
                p.Melee = at.Kind is AttackKind.MeleeWeapon or AttackKind.MeleeSpell;
                p.Spell = at.Kind is AttackKind.MeleeSpell or AttackKind.RangedSpell;
                p.Weapon = !p.Spell;
                p.ReachFt = at.ReachFt; p.RangeFt = at.RangeFt; p.LongFt = Math.Max(at.LongRangeFt, at.RangeFt);
                p.Ability = p.Melee ? Ability.Str : Ability.Dex;
                p.Bonus.Add(new ModEntry(a.Name, at.Bonus ?? 0));
                foreach (var d in a.Damage)
                {
                    var dice = DiceExpr.Parse(d.Dice);
                    // Swarms deal half dice while Bloodied (stat block text; handler "*_bites").
                    if (a.Handler is not null && a.Handler.EndsWith("_bites", StringComparison.Ordinal) && attacker.Bloodied && dice.Count > 1)
                        dice = dice with { Count = dice.Count / 2 };
                    p.Damage.Add((dice, d.Type, true));
                }
                break;
            }
            case AttackSource.Effect:
            {
                var e = req.Effect!; var ectx = req.EffectCtx!;
                var at = e.Attack!;
                p.Name = string.IsNullOrEmpty(ectx.Label) ? ectx.Key : ectx.Label;
                p.Melee = at.Kind is AttackKind.MeleeWeapon or AttackKind.MeleeSpell;
                p.Spell = at.Kind is AttackKind.MeleeSpell or AttackKind.RangedSpell;
                p.Weapon = !p.Spell;
                p.ReachFt = at.ReachFt;
                p.RangeFt = at.RangeFt > 0 ? at.RangeFt : ectx.RangeFt;
                p.LongFt = Math.Max(at.LongRangeFt, p.RangeFt);
                p.Ability = Stats.SpellAbility(rules, attacker);
                p.Bonus.Add(new ModEntry(p.Spell ? "spell attack" : "attack", at.Bonus ?? ectx.AttackBonus ?? Stats.SpellAttackBonus(rules, attacker)));
                break;
            }
        }
        return p;
    }

    /// <summary>Queues an attack. With no encounter it resolves immediately (reactions auto-resolve); in an encounter the engine runs the queue.</summary>
    public static void Enqueue(RulesContext ctx, AttackRequest req, bool front = false)
    {
        if (ctx.Encounter is not { Over: false } enc) { Begin(ctx, req); return; }
        if (front) enc.AttackQueue.Insert(0, req); else enc.AttackQueue.Add(req);
    }

    /// <summary>Resolves queued attacks in order until the queue is empty or a reaction decision is pending.</summary>
    public static void RunQueue(RulesContext ctx)
    {
        var enc = ctx.Encounter;
        if (enc is null) return;
        int guard = 0;
        while (enc.AttackQueue.Count > 0 && enc.Pending is null && guard++ < 64)
        {
            var req = enc.AttackQueue[0];
            enc.AttackQueue.RemoveAt(0);
            Begin(ctx, req);
        }
        if (enc.Pending is null) enc.AttackQueue.Clear();
    }

    /// <summary>Resolves one attack immediately, outside the queue (opportunity attacks, readied attacks).</summary>
    public static void ResolveNow(RulesContext ctx, AttackRequest req) => Begin(ctx, req);

    private static void Begin(RulesContext ctx, AttackRequest req)
    {
        var rules = ctx.Rules;
        var attacker = ctx.Find(req.AttackerId);
        var target = ctx.Find(req.TargetId);
        if (attacker is not null && target is not null) { MartialArts.Redirect(ctx, req, attacker, target); target = ctx.Find(req.TargetId); }
        if (attacker is null || target is null || attacker.Dead || target.Dead) return;
        if (attacker.Hp <= 0 || Stats.Incapacitated(rules, attacker)) return;
        if (!Sides.InFight(ctx, target)) return;
        var p = BuildProfile(ctx, req, attacker);
        var origin = req.Origin ?? attacker.Pos;
        int feet = origin.DistanceFeet(target.Pos);

        // Ammunition is spent by the attack whether or not it hits (SRD 5.2.1 p.89).
        if (p.WeaponDef is { Ammunition: { } ammo } && p.WeaponDef.Ranged) attacker.RemoveItem(ammo, 1);
        // A thrown weapon leaves the hand: equip another of the same kind if carried, else the hand is empty.
        if (req.Thrown && p.WeaponDef is { } tw)
        {
            attacker.RemoveItem(tw.Id, 1);
            int held = (attacker.Equipped.MainHand == tw.Id ? 1 : 0) + (attacker.Equipped.OffHand == tw.Id ? 1 : 0);
            if (attacker.ItemCount(tw.Id) < held)
            {
                if (attacker.Equipped.OffHand == tw.Id && held == 2) attacker.Equipped.OffHand = null;
                else if (attacker.Equipped.MainHand == tw.Id) attacker.Equipped.MainHand = null;
                else attacker.Equipped.OffHand = null;
            }
        }

        var t = new D20Test { Kind = "attack", Label = p.Name, Ability = p.Ability, NaturalExtremes = true, UseInspiration = req.UseInspiration };
        foreach (var b in p.Bonus) t.AddMod(b.Label, b.Value);
        var info = new RollInfo { Ability = p.Ability, Melee = p.Melee, Ranged = !p.Melee, Weapon = p.Weapon, Spell = p.Spell, Unarmed = p.Unarmed, OtherId = target.Id };
        t.Collect(rules, attacker, ModStat.Attack, info);

        bool attackerSees = Sight.WhyCannotSee(ctx, attacker, target) is null;
        string? unseenWhy = Sight.WhyCannotSee(ctx, target, attacker);
        var targetInfo = new RollInfo { Melee = p.Melee, Ranged = !p.Melee, Weapon = p.Weapon, Spell = p.Spell, Unarmed = p.Unarmed, OtherId = attacker.Id, Other = attacker };
        t.Collect(rules, target, ModStat.Attacked, targetInfo, sm =>
        {
            // Dodge only works against attackers the dodger can see.
            if (sm.Effect?.Key == "dodge" && unseenWhy is not null) return false;
            // Help: only allies of the helper (not the helper) benefit.
            if (sm.Effect?.Key == "help")
            {
                var helper = ctx.Find(sm.Effect.SourceId);
                if (helper is null || helper.Id == attacker.Id || !Sides.AreAllies(ctx, helper, attacker)) return false;
            }
            return true;
        });
        if (req.AdvantageReason is not null) t.Adv.Add(req.AdvantageReason);

        foreach (var (def, effect) in Stats.Conditions(rules, attacker))
        {
            var r = def.Rules;
            if (r.AttackDisadvantage)
            {
                if (r.OnlyWhileSourceVisible)
                {
                    var src = ctx.Find(effect?.SourceId);
                    if (src is not null && (src.Dead || !ctx.Field.HasLineOfSight(attacker.Pos, src.Pos))) continue;
                }
                t.Dis.Add(def.Name);
            }
            if (r.AttackDisadvantageExceptSource && effect?.SourceId != target.Id) t.Dis.Add(def.Name);
        }
        foreach (var (def, _) in Stats.Conditions(rules, target))
        {
            var r = def.Rules;
            if (r.AttackedAdvantage) t.Adv.Add($"target {def.Name}");
            if (r.AttackedAdvantageWithin5ElseDisadvantage)
            {
                if (feet <= 5) t.Adv.Add($"target {def.Name}"); else t.Dis.Add($"target {def.Name}");
            }
        }
        if (!attackerSees) t.Dis.Add("cannot see target");
        if (unseenWhy is not null) t.Adv.Add("unseen attacker");
        if (!p.Melee)
        {
            if (p.RangeFt > 0 && feet > p.RangeFt) t.Dis.Add("long range");
            foreach (var foe in Sides.EnemiesOf(ctx, attacker))
                if (foe.Hp > 0 && foe.Pos.DistanceFeet(attacker.Pos) <= 5 && !Stats.Incapacitated(rules, foe) && Sight.CanSee(ctx, foe, attacker))
                { t.Dis.Add("enemy within 5 feet"); break; }
        }
        if (p.WeaponDef is { } hw && hw.Has("heavy"))
        {
            if (!hw.Ranged && attacker.Abilities.Str < 13) t.Dis.Add("heavy weapon (Str below 13)");
            if (hw.Ranged && attacker.Abilities.Dex < 13) t.Dis.Add("heavy weapon (Dex below 13)");
        }
        if (p.Ability is Ability.Str or Ability.Dex && !p.Spell && Stats.ArmorWithoutTraining(rules, attacker)) t.Dis.Add("armor without training");
        if (attacker.HasFeature("pack_tactics") && Sides.AlliesOf(ctx, attacker).Any(a => a.Hp > 0 && a.Pos.DistanceFeet(target.Pos) <= 5 && !Stats.Incapacitated(rules, a)))
            t.Adv.Add("Pack Tactics");
        if (attacker.Bloodied && (attacker.HasFeature("bloodied_fury") || attacker.HasFeature("bloodied_frenzy"))) t.Adv.Add("Bloodied");
        if (p.Action?.Handler == "bugbear_warrior_light_hammer" && target.Effects.Any(e => e.Condition == "grappled" && e.SourceId == attacker.Id))
            t.Adv.Add("target grappled by attacker");

        var cover = feet > 5 || !p.Melee ? Sight.Cover(ctx, origin, target, attacker.Id) : CoverLevel.None;
        if (cover == CoverLevel.Total) { t.AutoFail = true; t.AutoReason = "total cover"; }
        req.CoverBonus = Sight.CoverBonus(cover);
        req.Cover = cover switch { CoverLevel.Half => "half", CoverLevel.ThreeQuarters => "three_quarters", CoverLevel.Total => "total", _ => "none" };
        int ac = Stats.ArmorClass(rules, target) + req.CoverBonus;
        t.Target = ac;

        var result = Checks.Resolve(ctx, attacker, t);
        req.Rolled = result;
        req.HadAdvantage = result.Roll.Mode == AdvantageState.Advantage;
        req.HadDisadvantage = result.Roll.Mode == AdvantageState.Disadvantage;
        int critRange = p.Weapon || p.Unarmed ? Stats.CritRange(rules, attacker, info) : 20;
        req.Crit = result.Success && (result.Natural >= critRange
            || (feet <= 5 && Stats.HasFlag(rules, target, r => r.CritWhenHitWithin5)));

        if (ctx.Encounter is { Over: false } fight && fight.ActiveId == attacker.Id)
        {
            fight.Turn.AttackRolled = true;
            if (Sides.AreEnemies(ctx, attacker, target)) Rage.Extend(ctx, attacker);
        }

        // Attacking reveals a hidden attacker (SRD 5.2.1 Rules Glossary, Hide).
        Lifecycle.RemoveByKey(ctx, attacker, "hidden", "attacked");
        Lifecycle.RemoveByKey(ctx, attacker, "invisibility", "attacked");

        if (result.Success)
        {
            var options = ReactionOptions(ctx, req, p, attacker, target, result.Total, ac);
            var decider = target;
            if (options.Count == 0 && Mocker(ctx, req, attacker, target, result.Total - ac) is { } bard) { decider = bard; options.Add("cutting_words"); }
            if (options.Count > 0)
            {
                bool ask = decider.PlayerControlled && ctx.Encounter is { Over: false } enc && !enc.Settings.AutoReactions;
                if (ask)
                {
                    ctx.Encounter!.Pending = new PendingReaction { DeciderId = decider.Id, Options = options, Attack = req };
                    ctx.Emit(new GameEvent(RuleEvents.ReactionOffered, $"{decider.Name} may react to {attacker.Name}'s {p.Name}.", decider.Id, attacker.Id)
                        .With("options", options).With("attacker", attacker.Id).With("attack_total", result.Total).With("name", p.Name));
                    return;
                }
                Finish(ctx, req, options[0], auto: true, decider);
                return;
            }
        }
        Finish(ctx, req, null, auto: true);
    }

    /// <summary>Reactions the target could usefully take against a hit: Shield (when +5 AC turns it into a miss), Parry, Uncanny Dodge.</summary>
    private static List<string> ReactionOptions(RulesContext ctx, AttackRequest req, Profile p, Creature attacker, Creature target, int total, int ac)
    {
        var options = new List<string>();
        var rules = ctx.Rules;
        var cb = ctx.Encounter?.Find(target.Id);
        if (cb is null || cb.ReactionUsed || !Stats.CanAct(rules, target)) return options;
        bool natural20 = req.Rolled!.Natural == 20;
        if (!natural20 && total < ac + 5 && rules.Spells.ContainsKey("shield") && Spellcasting.CanCastNow(ctx, target, "shield", out _, reaction: true))
            options.Add("shield");
        if (!natural20 && p.Melee && total < ac + 2 && target.Reactions.Any(r => r.Handler == "parry"))
            options.Add("parry");
        if (target.HasFeature("uncanny_dodge") && Sight.CanSee(ctx, target, attacker))
            options.Add("uncanny_dodge");
        if (target.HasFeature("stones_endurance") && target.ResourceLeft(Giant) > 0) options.Add("stones_endurance");
        options.AddRange(MartialArts.Deflections(ctx, req, p, attacker, target));
        return options;
    }

    /// <summary>Cutting Words (College of Lore 3): a Bard within 60 feet who sees the attacker, when the die has a fair chance of turning the hit into a miss.</summary>
    private static Creature? Mocker(RulesContext ctx, AttackRequest req, Creature attacker, Creature target, int margin)
    {
        if (ctx.Encounter is not { Over: false } enc || req.Rolled!.Natural == 20) return null;
        foreach (var b in Sides.EnemiesOf(ctx, attacker).OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            if (!b.HasFeature("cutting_words") || b.ResourceLeft(Inspiration.Key) <= 0 || Sides.AreEnemies(ctx, b, target)) continue;
            if (enc.Find(b.Id) is not { ReactionUsed: false } || !Stats.CanAct(ctx.Rules, b)) continue;
            if (b.Pos.DistanceFeet(attacker.Pos) > 60 || !Sight.CanSee(ctx, b, attacker)) continue;
            // A hit by "margin" is undone by any roll above it; a player may gamble on it, an automatic Bard wants even odds.
            int sides = Inspiration.Sides(ctx, b), winning = sides - margin;
            if (winning > 0 && (b.PlayerControlled && !enc.Settings.AutoReactions || winning * 2 >= sides)) return b;
        }
        return null;
    }

    /// <summary>Answers a pending reaction: <paramref name="choice"/> is one of the offered options or null to decline. Then continues queued attacks.</summary>
    public static bool ResolvePending(RulesContext ctx, string? choice)
    {
        var enc = ctx.Encounter;
        if (enc?.Pending is not { } pending) return false;
        if (choice is not null && !pending.Options.Contains(choice)) return false;
        enc.Pending = null;
        if (pending.Landed) { if (choice is not null) Answer(ctx, ctx.Get(pending.Attack.AttackerId), ctx.Get(pending.DeciderId), choice, auto: false); }
        else Finish(ctx, pending.Attack, choice, auto: false, ctx.Find(pending.DeciderId));
        RunQueue(ctx);
        return true;
    }

    private static void Finish(RulesContext ctx, AttackRequest req, string? reaction, bool auto, Creature? reactor = null)
    {
        var target = ctx.Get(req.TargetId);
        int before = target.Hp + target.TempHp;
        Land(ctx, req, reaction, auto, reactor);
        if (target.Hp > 0 && target.Hp + target.TempHp < before) Rebuke(ctx, req, ctx.Get(req.AttackerId), target);
    }

    /// <summary>Hellish Rebuke and Storm's Thunder: whoever was just hurt by an attack may answer it.</summary>
    private static void Rebuke(RulesContext ctx, AttackRequest req, Creature attacker, Creature target)
    {
        if (ctx.Encounter is not { Over: false } enc || enc.Pending is not null || attacker.Dead || attacker.Hp <= 0) return;
        if (enc.Find(target.Id) is not { ReactionUsed: false } || !Stats.CanAct(ctx.Rules, target) || !Sides.AreEnemies(ctx, attacker, target)) return;
        if (target.Pos.DistanceFeet(attacker.Pos) > 60) return;
        string? answer = target.HasFeature("storms_thunder") && target.ResourceLeft(Giant) > 0 ? "storms_thunder"
            : Stats.CastableSpells(target).Contains("hellish_rebuke") && Sight.CanSee(ctx, target, attacker) && Spellcasting.CanCastNow(ctx, target, "hellish_rebuke", out _, reaction: true) ? "hellish_rebuke" : null;
        if (answer is null) return;
        if (target.PlayerControlled && !enc.Settings.AutoReactions)
        {
            enc.Pending = new PendingReaction { DeciderId = target.Id, Options = new List<string> { answer }, Attack = req, Landed = true };
            ctx.Emit(new GameEvent(RuleEvents.ReactionOffered, $"{target.Name} may answer {attacker.Name}.", target.Id, attacker.Id)
                .With("options", enc.Pending.Options).With("attacker", attacker.Id).With("attack_total", req.Rolled!.Total));
            return;
        }
        Answer(ctx, attacker, target, answer, auto: true);
    }

    private static void Answer(RulesContext ctx, Creature attacker, Creature target, string answer, bool auto)
    {
        if (ctx.Encounter?.Find(target.Id) is { } cb) cb.ReactionUsed = true;
        ctx.Emit(new GameEvent(RuleEvents.ReactionTaken, $"{target.Name} reacts: {answer.Replace('_', ' ')}.", target.Id, attacker.Id).With("reaction", answer).With("auto", auto));
        if (answer != "storms_thunder") { Spellcasting.CastReaction(ctx, target, answer, attacker); return; }
        Resources.Spend(ctx, target, Giant, 1);
        Health.ApplyDamage(ctx, attacker, new[] { new DamagePacket(ctx.Rng.Die(8), "thunder") }, new DamageOptions { SourceId = target.Id, Key = answer });
    }

    private static void Land(RulesContext ctx, AttackRequest req, string? reaction, bool auto, Creature? reactor)
    {
        var rules = ctx.Rules;
        var attacker = ctx.Get(req.AttackerId);
        var target = ctx.Get(req.TargetId);
        var p = BuildProfile(ctx, req, attacker);
        var result = req.Rolled!;
        bool hit = result.Success;
        bool halve = false;
        int reduce = 0;
        reactor ??= target;
        var cb = ctx.Encounter?.Find(reactor.Id);
        if (hit && reaction is not null)
        {
            if (cb is not null) cb.ReactionUsed = true;
            ctx.Emit(new GameEvent(RuleEvents.ReactionTaken, $"{reactor.Name} reacts: {reaction.Replace('_', ' ')}.", reactor.Id, attacker.Id)
                .With("reaction", reaction).With("auto", auto));
            switch (reaction)
            {
                case "shield":
                    Spellcasting.CastReaction(ctx, target, "shield");
                    break;
                case "parry":
                    if (result.Total < (result.Target ?? 0) + 2) hit = false;
                    break;
                case "uncanny_dodge":
                    halve = true;
                    break;
                case "stones_endurance":
                    Resources.Spend(ctx, reactor, Giant, 1);
                    reduce = Math.Max(0, ctx.Rng.Die(12) + reactor.Mod(Ability.Con));
                    break;
                case "deflect_attacks" or "deflect_and_return":
                    reduce = Math.Max(0, MartialArts.Deflected(ctx, reactor));
                    break;
                case "cutting_words":
                {
                    int sides = Inspiration.Sides(ctx, reactor), d = ctx.Rng.Die(sides);
                    Resources.Spend(ctx, reactor, Inspiration.Key, 1);
                    result.BonusDice.Add(new BonusDie("Cutting Words", $"-1d{sides}", -d));
                    result.Total -= d;
                    if (result.Total < (result.Target ?? 0)) hit = false;
                    break;
                }
            }
            if (reaction == "shield")
            {
                int newAc = Stats.ArmorClass(rules, target) + req.CoverBonus;
                result.Target = newAc;
                if (result.Natural != 20 && result.Total < newAc) hit = false;
            }
            result.Success = hit;
            if (!hit) req.Crit = false;
        }

        var origin = req.Origin ?? attacker.Pos;
        var ev = new GameEvent(RuleEvents.AttackRolled,
            $"{attacker.Name} attacks {target.Name} with {p.Name}: {result.Total} vs AC {result.Target} — {(hit ? (req.Crit ? "critical hit" : "hit") : "miss")}.",
            attacker.Id, target.Id) { Data = result.ToJson() };
        ev.With("name", p.Name).With("kind", p.Melee ? "melee" : "ranged").With("ac", result.Target ?? 0).With("hit", hit).With("crit", req.Crit)
          .With("natural", result.Natural).With("cover", req.Cover).With("from", origin).With("to", target.Pos);
        if (req.WeaponId is not null) ev.With("weapon_id", req.WeaponId);
        if (p.Unarmed) ev.With("unarmed", true);
        if (req.ActionId is not null) ev.With("action_id", req.ActionId);
        if (req.Source == AttackSource.Effect) ev.With("spell_id", req.EffectCtx!.Key);
        if (req.Opportunity) ev.With("opportunity", true);
        if (req.NoAbilityDamage && !req.IsCleave) ev.With("off_hand", true);
        ctx.Emit(ev);

        if (!hit)
        {
            // Graze: ability-modifier damage on a miss (SRD 5.2.1 p.90).
            if (p.Mastery && p.WeaponDef!.Mastery == "graze" && p.AbilityMod > 0 && !result.AutoFail)
            {
                Mastery(ctx, attacker, target, p, "graze", $"{p.AbilityMod} damage on a miss");
                Health.ApplyDamage(ctx, target, new[] { new DamagePacket(p.AbilityMod, p.WeaponDef.DamageType) }, new DamageOptions { SourceId = attacker.Id, Key = req.WeaponId });
            }
            // Potent Cantrip (Evoker 3): half the cantrip's damage on a miss.
            if (req.Source == AttackSource.Effect && req.EffectCtx!.IsCantrip && attacker.HasFeature("potent_cantrip") && req.Effect!.Type == EffectType.Damage && !result.AutoFail)
                EffectExecutor.ApplyBody(ctx, req.EffectCtx, StripGate(req.Effect), target, saved: false, crit: false, half: true);
            Burst(ctx, req, target);
            return;
        }

        int hpBefore = target.Hp;
        bool dealt;
        if (req.Source == AttackSource.Effect)
        {
            var dopts = new DamageOptions { Halve = halve, Reduce = reduce };
            // Hex and Hunter's Mark count for every hit with an attack roll, spells included.
            foreach (var sm in Stats.Modifiers(rules, attacker))
                if (sm.Mod.Stat == ModStat.Damage && sm.Mod.OtherId == target.Id && sm.Mod.Dice is not null && string.IsNullOrEmpty(sm.Mod.When) && sm.Mod.DamageType is { } markType)
                {
                    var d = DiceExpr.Parse(sm.Mod.Dice);
                    (dopts.Extra ??= new()).Add(new DamagePacket((req.Crit ? d.Critical() : d).Roll(ctx.Rng).Total, markType));
                }
            var res = EffectExecutor.ApplyBody(ctx, req.EffectCtx!, StripGate(req.Effect!), target, saved: false, crit: req.Crit, dopts);
            dealt = res is { Total: > 0 };
            foreach (var r in req.Effect!.OnHit ?? new()) EffectExecutor.ApplyOne(ctx, req.EffectCtx!, r, target);
            if (dealt) GiantBoon(ctx, attacker, target, req.Crit);
            if (req.EffectCtx!.Key == "eldritch_blast" && attacker.HasFeature("repelling_blast") && !target.Dead && target.Size <= Size.Large)
                EffectExecutor.ForcedMove(ctx, target, attacker.Pos, 10, toward: false);
            if (req.Effect!.LeapFt is not null) EffectExecutor.Leap(ctx, req.EffectCtx!, req.Effect, target);
            Burst(ctx, req, target);
            return;
        }

        var packets = new List<DamagePacket>();
        var info = new RollInfo { Ability = p.Ability, Melee = p.Melee, Ranged = !p.Melee, Weapon = p.Weapon, Unarmed = p.Unarmed, OtherId = target.Id };
        var turn = ctx.Encounter?.Turn;
        bool savage = attacker.HasFeature("savage_attacker") && p.WeaponDef is not null && turn is not null && turn.ActorId == attacker.Id && !turn.SavageAttackerUsed;
        bool gwf = attacker.HasFeature("great_weapon_fighting") && p.WeaponDef is not null && p.Melee && p.TwoHanded;
        foreach (var (dice, type, weaponDie) in p.Damage)
        {
            var d = req.Crit ? dice.Critical() : dice;
            int Roll()
            {
                int sum = d.Modifier;
                for (int i = 0; i < d.Count; i++)
                {
                    int r = ctx.Rng.Die(d.Sides);
                    if (gwf && weaponDie && r < 3) r = 3; // Great Weapon Fighting: treat 1s and 2s as 3s.
                    sum += r;
                }
                return sum;
            }
            int amount = Roll();
            if (savage && weaponDie && d.Count > 0)
            {
                // Savage Attacker: once per turn, roll the weapon's damage dice twice and use either roll.
                amount = Math.Max(amount, Roll());
                turn!.SavageAttackerUsed = true;
                savage = false;
            }
            packets.Add(new DamagePacket(Math.Max(0, amount), type));
        }
        string mainType = packets.Count > 0 ? packets[0].Type : "bludgeoning";
        // Two-Weapon Fighting style is handled by the command (NoAbilityDamage is not set). Flat/dice damage modifiers:
        foreach (var sm in Stats.Modifiers(rules, attacker))
        {
            if (sm.Mod.Stat != ModStat.Damage || !Stats.Matches(attacker, sm.Mod, info)) continue;
            int v = Stats.ValueOf(attacker, sm.Mod);
            if (sm.Mod.Dice is not null) { var d = DiceExpr.Parse(sm.Mod.Dice); v += (req.Crit ? d.Critical() : d).Roll(ctx.Rng).Total; }
            if (sm.Mod.Penalty)
            {
                // Ray of Enfeeblement: the loss eats into the damage rolled so far.
                for (int i = 0; i < packets.Count && v > 0; i++) { int cut = Math.Min(v, packets[i].Amount); packets[i] = packets[i] with { Amount = packets[i].Amount - cut }; v -= cut; }
                continue;
            }
            if (v != 0) packets.Add(new DamagePacket(Math.Max(0, v), sm.Mod.DamageType ?? mainType));
        }
        if (p.Action?.BonusDamageIfAdvantage is { } bonus && req.HadAdvantage)
        {
            var d = DiceExpr.Parse(bonus.Dice);
            packets.Add(new DamagePacket((req.Crit ? d.Critical() : d).Roll(ctx.Rng).Total, bonus.Type));
        }

        // Frenzy (Berserker 3, SRD 5.2.1 p.30): reckless and raging, the first Strength hit of the turn deals d6s equal to the Rage Damage bonus.
        if (p.Ability == Ability.Str && turn is { FrenzyUsed: false } && turn.ActorId == attacker.Id && attacker.HasFeature("frenzy")
            && Rage.Active(attacker) && attacker.Effects.Exists(e => e.Key == "reckless_attack"))
        {
            turn.FrenzyUsed = true;
            int dice = rules.Features.TryGetValue(Rage.Key, out var rf) ? rf.ScaleAt("damage", attacker.Level, 2) : 2;
            var d = new DiceExpr(dice, 6, 0);
            packets.Add(new DamagePacket((req.Crit ? d.Critical() : d).Roll(ctx.Rng).Total, mainType));
            ctx.Emit(new GameEvent(RuleEvents.RiderApplied, $"{attacker.Name} strikes in a frenzy.", attacker.Id, target.Id).With("feature", "frenzy").With("dice", $"{dice}d6"));
        }

        // Colossus Slayer (Hunter 3, SRD 5.2.1 p.60): once per turn, 1d8 more against a creature that is already hurt.
        if (p.Weapon && attacker.HasFeature("hunters_prey") && target.Hp < Stats.MaxHp(rules, target)
            && (ctx.Encounter?.Find(attacker.Id) is not { } hcb || hcb.ColossusTurn != ctx.Encounter!.TurnCounter))
        {
            if (ctx.Encounter?.Find(attacker.Id) is { } used) used.ColossusTurn = ctx.Encounter!.TurnCounter;
            var d = new DiceExpr(1, 8, 0);
            packets.Add(new DamagePacket((req.Crit ? d.Critical() : d).Roll(ctx.Rng).Total, mainType));
            ctx.Emit(new GameEvent(RuleEvents.RiderApplied, $"{attacker.Name} presses a wounded quarry.", attacker.Id, target.Id).With("feature", "hunters_prey").With("dice", "1d8"));
        }

        // Sneak Attack (SRD 5.2.1 p.61): once per turn; Finesse or Ranged weapon; Advantage, or an ally within 5 ft of the target and no Disadvantage.
        string? cunning = null;
        if (attacker.HasFeature("sneak_attack") && p.WeaponDef is { } sw && (sw.Has("finesse") || sw.Ranged))
        {
            var acb = ctx.Encounter?.Find(attacker.Id);
            long turnNo = ctx.Encounter?.TurnCounter ?? -2;
            bool unused = acb is null || acb.SneakAttackTurn != turnNo;
            bool allyNear = Sides.AlliesOf(ctx, attacker).Any(a => a.Hp > 0 && a.Pos.DistanceFeet(target.Pos) <= 5 && !Stats.Incapacitated(rules, a));
            if (unused && (req.HadAdvantage || (allyNear && !req.HadDisadvantage)))
            {
                int dice = rules.Features.TryGetValue("sneak_attack", out var sf) ? sf.ScaleAt("dice", attacker.Level, 1) : (attacker.Level + 1) / 2;
                if (req.CunningStrike is not null && attacker.HasFeature("cunning_strike") && dice > 1
                    && (req.CunningStrike != "poison" || attacker.ItemCount("poisoners_kit") > 0))
                { cunning = req.CunningStrike; dice -= 1; }
                var d = new DiceExpr(dice, 6, 0);
                packets.Add(new DamagePacket((req.Crit ? d.Critical() : d).Roll(ctx.Rng).Total, mainType));
                if (acb is not null) acb.SneakAttackTurn = turnNo;
                ctx.Emit(new GameEvent(RuleEvents.RiderApplied, $"{attacker.Name} deals Sneak Attack damage.", attacker.Id, target.Id)
                    .With("feature", "sneak_attack").With("dice", $"{dice}d6").With("detail", cunning));
            }
        }

        var result2 = Health.ApplyDamage(ctx, target, packets, new DamageOptions
        {
            SourceId = attacker.Id, Key = req.WeaponId ?? req.ActionId ?? "unarmed_strike", Crit = req.Crit, Halve = halve, Reduce = reduce,
            KnockOut = req.KnockOut && p.Melee,
        });
        dealt = result2.Total > 0;
        if (reaction == "deflect_and_return" && !dealt && packets.Sum(x => x.Amount) > 0 && !attacker.Dead) MartialArts.Return(ctx, target, attacker, mainType);
        if (req.Flurry is not null) MartialArts.OpenHand(ctx, attacker, target, req.Flurry);
        if (turn is not null && turn.ActorId == attacker.Id)
        {
            turn.LastHitId = target.Id; turn.LastHitCrit = req.Crit;
            turn.LastHitMonkId = p.Unarmed || p.WeaponDef is { } mw && MartialArts.IsMonkWeapon(mw) ? target.Id : null;
            turn.LastHitWeapon = p.WeaponDef is not null; turn.LastHitMelee = p.Melee && (p.WeaponDef is { Ranged: false } || p.Unarmed);
        }

        if (p.Action is not null && p.Action.OnHit.Count > 0 && !target.Dead)
        {
            var ectx = new EffectContext { SourceId = attacker.Id, Key = p.Action.Id, Label = p.Action.Name, OriginPos = attacker.Pos };
            foreach (var r in p.Action.OnHit) EffectExecutor.ApplyOne(ctx, ectx, r, target);
        }

        if (dealt) GiantBoon(ctx, attacker, target, req.Crit);
        if (cunning is not null && !target.Dead) CunningStrike(ctx, attacker, target, cunning);
        if (p.Mastery && !target.Dead) ApplyMastery(ctx, req, p, attacker, target, dealt);
        else if (p.Mastery && p.WeaponDef!.Mastery == "cleave") ApplyMastery(ctx, req, p, attacker, target, dealt);
    }

    /// <summary>The Goliath's pool for whichever boon their ancestry gave them.</summary>
    private const string Giant = "giant_ancestry";

    /// <summary>Giant Ancestry (Goliath, SRD 5.2.1 p.85): the boons that ride on a hit are used by themselves, once per turn, on enemies still standing.</summary>
    private static void GiantBoon(RulesContext ctx, Creature attacker, Creature target, bool crit)
    {
        if (ctx.Encounter is not { Over: false } enc || enc.Turn.GiantUsed || target.Dead || target.Hp <= 0 || attacker.ResourceLeft(Giant) <= 0 || !Sides.AreEnemies(ctx, attacker, target)) return;
        string? boon = new[] { "fires_burn", "frosts_chill", "hills_tumble" }.FirstOrDefault(attacker.HasFeature);
        if (boon is null || boon == "hills_tumble" && (target.Size > Size.Large || Stats.Has(ctx.Rules, target, "prone") || Stats.ImmuneToCondition(ctx.Rules, target, "prone"))) return;
        enc.Turn.GiantUsed = true;
        Resources.Spend(ctx, attacker, Giant, 1);
        ctx.Emit(new GameEvent(RuleEvents.RiderApplied, $"{attacker.Name}: {ctx.Rules.Features[boon].Name}.", attacker.Id, target.Id).With("feature", boon));
        void Hurt(string dice, string type) => Health.ApplyDamage(ctx, target, new[] { new DamagePacket((crit ? DiceExpr.Parse(dice).Critical() : DiceExpr.Parse(dice)).Roll(ctx.Rng).Total, type) }, new DamageOptions { SourceId = attacker.Id, Key = boon });
        if (boon == "fires_burn") Hurt("1d10", "fire");
        else if (boon == "hills_tumble") Lifecycle.ApplyCondition(ctx, target, "prone", "prone", attacker.Id);
        else
        {
            Hurt("1d6", "cold");
            if (target.Dead || target.Hp <= 0) return;
            var e = new ActiveEffect { Key = boon, Label = "Frost's Chill", SourceId = attacker.Id };
            e.Modifiers.Add(new Modifier { Stat = ModStat.Speed, Value = -10, Label = "Frost's Chill" });
            Lifecycle.SetDuration(ctx, e, new DurationSpec(DurationUnit.SourceTurnStart), attacker.Id, target.Id);
            Lifecycle.Add(ctx, target, e);
        }
    }

    /// <summary>Ice Knife: the shard flies apart where it struck, or where it would have.</summary>
    private static void Burst(RulesContext ctx, AttackRequest req, Creature target)
    {
        if (req.Effect?.Burst is not { Count: > 0 } burst) return;
        var near = Sides.Participants(ctx).Append(target).DistinctBy(c => c.Id).Where(c => !c.Dead && (c.Id == target.Id || Sides.InFight(ctx, c) && c.Pos.DistanceFeet(target.Pos) <= 5));
        EffectExecutor.Apply(ctx, req.EffectCtx!, burst, near.OrderBy(c => c.Id, StringComparer.Ordinal).ToList());
    }

    private static Effect StripGate(Effect e)
    {
        var copy = e.Clone();
        copy.Attack = null;
        copy.OnHit = null;
        copy.Burst = null;
        return copy;
    }

    private static void Mastery(RulesContext ctx, Creature attacker, Creature target, Profile p, string mastery, string detail) =>
        ctx.Emit(new GameEvent(RuleEvents.MasteryApplied, $"{attacker.Name}'s {p.Name}: {mastery} ({detail}).", attacker.Id, target.Id)
            .With("mastery", mastery).With("weapon_id", p.WeaponDef!.Id).With("detail", detail));

    private static void ApplyMastery(RulesContext ctx, AttackRequest req, Profile p, Creature attacker, Creature target, bool dealt)
    {
        var rules = ctx.Rules;
        var w = p.WeaponDef!;
        int dc = 8 + p.AbilityMod + attacker.ProficiencyBonus;
        switch (w.Mastery)
        {
            case "cleave":
            {
                var turn = ctx.Encounter?.Turn;
                if (!p.Melee || req.IsCleave || turn is null || turn.ActorId != attacker.Id || turn.CleaveUsed) break;
                var second = Sides.EnemiesOf(ctx, attacker)
                    .Where(c => c.Id != target.Id && c.Pos.DistanceFeet(target.Pos) <= 5 && c.Pos.DistanceFeet(attacker.Pos) <= p.ReachFt)
                    .OrderBy(c => c.Hp).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
                if (second is null) break;
                turn.CleaveUsed = true;
                Mastery(ctx, attacker, second, p, "cleave", "extra attack against a second creature");
                Enqueue(ctx, new AttackRequest
                {
                    AttackerId = attacker.Id, TargetId = second.Id, Source = AttackSource.Weapon, WeaponId = w.Id,
                    TwoHanded = req.TwoHanded, NoAbilityDamage = true, IsCleave = true,
                }, front: true);
                break;
            }
            case "push":
                if (target.Size <= Size.Large)
                {
                    Mastery(ctx, attacker, target, p, "push", "pushed up to 10 feet");
                    EffectExecutor.ForcedMove(ctx, target, attacker.Pos, 10, toward: false);
                }
                break;
            case "sap":
            {
                Mastery(ctx, attacker, target, p, "sap", "Disadvantage on its next attack roll");
                var e = new ActiveEffect { Key = "sap", Label = "Sap", SourceId = attacker.Id };
                e.Modifiers.Add(new Modifier { Stat = ModStat.Attack, Adv = AdvantageState.Disadvantage, Uses = 1, Label = "Sap" });
                Lifecycle.SetDuration(ctx, e, new DurationSpec(DurationUnit.SourceTurnStart), attacker.Id, target.Id);
                Lifecycle.Add(ctx, target, e);
                break;
            }
            case "slow":
                if (dealt)
                {
                    Mastery(ctx, attacker, target, p, "slow", "Speed reduced by 10 feet");
                    var e = new ActiveEffect { Key = "slow", Label = "Slow", SourceId = attacker.Id };
                    e.Modifiers.Add(new Modifier { Stat = ModStat.Speed, Value = -10, Label = "Slow" });
                    Lifecycle.SetDuration(ctx, e, new DurationSpec(DurationUnit.SourceTurnStart), attacker.Id, target.Id);
                    Lifecycle.Add(ctx, target, e);
                }
                break;
            case "topple":
            {
                Mastery(ctx, attacker, target, p, "topple", $"Constitution save DC {dc} or Prone");
                var save = Checks.SavingThrow(ctx, target, Ability.Con, dc, new RollOptions { VsCondition = "prone", OtherId = attacker.Id, Key = "topple" });
                if (!save.Success) Lifecycle.ApplyCondition(ctx, target, "prone", "prone", attacker.Id);
                break;
            }
            case "vex":
                if (dealt)
                {
                    Mastery(ctx, attacker, target, p, "vex", "Advantage on the next attack against it");
                    var e = new ActiveEffect { Key = "vex:" + target.Id, Label = "Vex", SourceId = attacker.Id };
                    e.Modifiers.Add(new Modifier { Stat = ModStat.Attack, Adv = AdvantageState.Advantage, Uses = 1, OtherId = target.Id, Label = "Vex" });
                    Lifecycle.SetDuration(ctx, e, new DurationSpec(DurationUnit.SourceTurnEnd), attacker.Id, attacker.Id);
                    Lifecycle.Add(ctx, attacker, e);
                }
                break;
        }
    }

    /// <summary>Cunning Strike (Rogue 5, SRD 5.2.1 p.63): DC 8 + Dex modifier + Proficiency Bonus.</summary>
    private static void CunningStrike(RulesContext ctx, Creature attacker, Creature target, string option)
    {
        int dc = 8 + attacker.Mod(Ability.Dex) + attacker.ProficiencyBonus;
        switch (option)
        {
            case "trip":
                if (target.Size <= Size.Large
                    && !Checks.SavingThrow(ctx, target, Ability.Dex, dc, new RollOptions { VsCondition = "prone", OtherId = attacker.Id, Key = "cunning_strike" }).Success)
                    Lifecycle.ApplyCondition(ctx, target, "prone", "prone", attacker.Id);
                break;
            case "poison":
                if (!Checks.SavingThrow(ctx, target, Ability.Con, dc, new RollOptions { VsCondition = "poisoned", OtherId = attacker.Id, Key = "cunning_strike" }).Success)
                    Lifecycle.ApplyCondition(ctx, target, "poisoned", "cunning_strike", attacker.Id, DurationSpec.Minutes(1), e =>
                    { e.SaveEnds = new SaveEndsSpec { When = TurnPhase.End }; e.SaveAbility = Ability.Con; e.SaveDc = dc; });
                break;
            case "withdraw":
                if (ctx.Encounter?.Turn is { } turn && turn.ActorId == attacker.Id)
                {
                    // Simplification: half Speed of extra movement, and the rest of this turn's movement provokes no Opportunity Attacks.
                    turn.ExtraMovementFt += Stats.Speed(ctx.Rules, attacker) / 2;
                    turn.Disengaged = true;
                }
                break;
        }
    }

    /// <summary>The attack a creature would use for an Opportunity Attack or a readied melee strike against <paramref name="target"/>; null if it has none in reach.</summary>
    public static AttackRequest? BestMeleeAttack(RulesContext ctx, Creature attacker, Creature target)
    {
        var rules = ctx.Rules;
        int feet = attacker.Pos.DistanceFeet(target.Pos);
        var best = attacker.Actions
            .Where(a => a.Kind == MonsterActionKind.Attack && a.Attack is { Kind: AttackKind.MeleeWeapon or AttackKind.MeleeSpell } at && at.ReachFt >= feet)
            .OrderByDescending(a => a.Damage.Sum(d => DiceExpr.Parse(d.Dice).Average)).ThenBy(a => a.Id, StringComparer.Ordinal).FirstOrDefault();
        if (best is not null) return new AttackRequest { AttackerId = attacker.Id, TargetId = target.Id, Source = AttackSource.Monster, ActionId = best.Id };
        if (attacker.Actions.Any(a => a.Kind == MonsterActionKind.Attack)) return null;
        if (attacker.Equipped.MainHand is not null && rules.Weapons.TryGetValue(attacker.Equipped.MainHand, out var w) && !w.Ranged)
            return (w.Has("reach") ? 10 : 5) >= feet ? new AttackRequest { AttackerId = attacker.Id, TargetId = target.Id, Source = AttackSource.Weapon, WeaponId = w.Id } : null;
        return feet <= 5 ? new AttackRequest { AttackerId = attacker.Id, TargetId = target.Id, Source = AttackSource.Unarmed } : null;
    }
}
