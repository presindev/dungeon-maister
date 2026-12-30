using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules.Combat;

public static partial class CombatEngine
{
    // ------------------------------------------------------------------ Attack

    private static string? TargetProblem(RulesContext ctx, Creature actor, string? targetId, out Creature target)
    {
        target = actor;
        var t = ctx.Find(targetId);
        if (t is null) return "Choose a target.";
        if (t.Id == actor.Id) return "Cannot target yourself.";
        if (t.Dead) return $"{t.Name} is dead.";
        if (!Sides.InFight(ctx, t)) return $"{t.Name} has left the fight.";
        if (Stats.Conditions(ctx.Rules, actor).Any(x => x.Def.Rules.CannotHarmSource && x.Effect?.SourceId == t.Id))
            return $"{actor.Name} is Charmed by {t.Name} and cannot attack them.";
        target = t;
        return null;
    }

    private static string? DoAttack(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var rules = ctx.Rules;
        var turn = enc.Turn;
        if (cmd.ActionId is not null)
        {
            var a = actor.Actions.FirstOrDefault(x => x.Id == cmd.ActionId);
            if (a is null) return $"{actor.Name} has no action '{cmd.ActionId}'.";
            if (a.Kind == MonsterActionKind.Multiattack)
            {
                if (CostProblem(turn, "action") is { } cp) return cp;
                Pay(turn, "action");
                foreach (var s in a.Sequence) turn.Multiattack.Add(new MultiattackStep { Action = s.Action, Count = s.Count, Or = s.Or.ToList() });
                Used(ctx, actor, "multiattack", "action", null, a.Name);
                return null;
            }
            if (a.Kind != MonsterActionKind.Attack || a.Attack is null) return $"{a.Name} is not an attack; use it with UseAction.";
            if (TargetProblem(ctx, actor, cmd.TargetId, out var mt) is { } tp) return tp;
            if (PoolProblem(actor, a) is { } pp) return pp;
            int feet = actor.Pos.DistanceFeet(mt.Pos);
            bool melee = a.Attack.Kind is AttackKind.MeleeWeapon or AttackKind.MeleeSpell;
            if (melee && feet > a.Attack.ReachFt) return $"{mt.Name} is out of reach.";
            if (!melee && feet > Math.Max(a.Attack.RangeFt, a.Attack.LongRangeFt)) return $"{mt.Name} is out of range.";
            if (!ctx.Field.HasLineOfSight(actor.Pos, mt.Pos)) return $"No clear path to {mt.Name}.";
            var step = turn.Multiattack.FirstOrDefault(s => s.Action == a.Id) ?? turn.Multiattack.FirstOrDefault(s => s.Or.Contains(a.Id));
            if (step is not null)
            {
                if (--step.Count <= 0) turn.Multiattack.Remove(step);
            }
            else
            {
                if (CostProblem(turn, "action") is { } cp) return cp;
                Pay(turn, "action");
            }
            SpendPool(ctx, actor, a);
            Attacks.Enqueue(ctx, new AttackRequest
            {
                AttackerId = actor.Id, TargetId = mt.Id, Source = AttackSource.Monster, ActionId = a.Id,
                KnockOut = cmd.KnockOut, UseInspiration = cmd.UseInspiration,
            });
            return null;
        }

        if (TargetProblem(ctx, actor, cmd.TargetId, out var target) is { } problem) return problem;
        int dist = actor.Pos.DistanceFeet(target.Pos);
        WeaponDef? w = null;
        bool thrown = false;
        string option = cmd.Option ?? "damage";
        if (cmd.WeaponId is not null)
        {
            if (!rules.Weapons.TryGetValue(cmd.WeaponId, out w)) return $"Unknown weapon '{cmd.WeaponId}'.";
            if (actor.ItemCount(w.Id) <= 0) return $"{actor.Name} does not carry a {w.Name}.";
            if (w.Has("two_handed") && actor.Equipped.Shield is not null) return $"A {w.Name} needs two hands; the shield is in the way.";
            int reach = w.Has("reach") ? 10 : 5;
            if (w.Ranged)
            {
                if (w.Range is null || dist > w.Range.Long) return $"{target.Name} is out of range.";
                if (w.Ammunition is not null && actor.ItemCount(w.Ammunition) <= 0) return $"No ammunition for the {w.Name}.";
                if (w.Has("loading") && turn.LoadingFired) return $"The {w.Name} can be fired only once per action (Loading).";
            }
            else if (option == "thrown" || dist > reach)
            {
                if (!w.Has("thrown") || w.Range is null) return $"{target.Name} is out of reach.";
                if (dist > w.Range.Long) return $"{target.Name} is out of range.";
                thrown = true;
            }
        }
        else
        {
            if (option is not ("damage" or "grapple" or "shove_push" or "shove_prone")) return $"Unknown Unarmed Strike option '{option}'.";
            if (dist > 5) return $"{target.Name} is out of reach.";
            if (option != "damage" && (int)target.Size - (int)actor.Size > 1) return $"{target.Name} is too large.";
            if (option == "grapple" && actor.Equipped.MainHand is not null && (actor.Equipped.OffHand is not null || actor.Equipped.Shield is not null))
                return "A free hand is needed to grapple.";
        }
        if (!ctx.Field.HasLineOfSight(actor.Pos, target.Pos)) return $"No clear path to {target.Name}.";

        // Which hand, and how the attack is paid for: Attack action, Extra Attack, or the Light property's extra attack (Nick / Bonus Action).
        bool startsAction = turn.AttacksLeft <= 0 && !turn.ActionUsed;
        bool continues = turn.AttacksLeft > 0;
        string hand = "main";
        if (w is not null)
        {
            bool inMain = actor.Equipped.MainHand == w.Id, inOff = actor.Equipped.OffHand == w.Id;
            hand = inMain ? "main" : inOff ? "off" : "main";
            if (inMain && inOff && !startsAction && !continues && turn.LightWeaponsUsed.Contains("main")) hand = "off";
        }
        bool lightExtra = false, nick = false;
        if (!startsAction && !continues)
        {
            if (w is null || !w.Has("light") || !turn.AttackActionTaken || turn.LightExtraAttackUsed || !turn.LightWeaponsUsed.Any(h => h != hand))
                return turn.ActionUsed ? "No attacks left this turn." : "Cannot attack now.";
            lightExtra = true;
            nick = Stats.HasMastery(actor, w) && w.Mastery == "nick" && !turn.NickUsed;
            if (!nick && CostProblem(turn, "bonus") is { } cp) return cp;
        }

        // ---- commit ----
        if (startsAction)
        {
            Pay(turn, "action");
            turn.AttackActionTaken = true;
            turn.AttacksLeft = Stats.AttacksPerAction(rules, actor) - 1;
            Used(ctx, actor, "attack", "action", target.Id);
        }
        else if (continues) turn.AttacksLeft--;
        else
        {
            turn.LightExtraAttackUsed = true;
            if (nick) turn.NickUsed = true; else Pay(turn, "bonus");
        }
        if (w is not null)
        {
            // Equipping a weapon is part of the attack (SRD 5.2.1 p.177).
            if (actor.Equipped.MainHand != w.Id && actor.Equipped.OffHand != w.Id) SetSlot(ctx, actor, "main_hand", w.Id);
            if (w.Has("light") && !lightExtra) turn.LightWeaponsUsed.Add(hand);
            if (w.Has("loading")) turn.LoadingFired = true;
            Attacks.Enqueue(ctx, new AttackRequest
            {
                AttackerId = actor.Id, TargetId = target.Id, Source = AttackSource.Weapon, WeaponId = w.Id, Thrown = thrown,
                NoAbilityDamage = lightExtra && !actor.HasFeature("two_weapon_fighting"),
                KnockOut = cmd.KnockOut, UseInspiration = cmd.UseInspiration, CunningStrike = cmd.CunningStrike,
            });
            return null;
        }
        if (option == "damage")
        {
            Attacks.Enqueue(ctx, new AttackRequest { AttackerId = actor.Id, TargetId = target.Id, Source = AttackSource.Unarmed, KnockOut = cmd.KnockOut, UseInspiration = cmd.UseInspiration });
            return null;
        }
        // Grapple / Shove: the target makes a Strength or Dexterity save (its choice) against 8 + Str modifier + PB (SRD 5.2.1 Unarmed Strike).
        int dc = 8 + actor.Mod(MartialArts.Active(rules, actor) ? MartialArts.Best(actor) : Ability.Str) + actor.ProficiencyBonus;
        var ability = Stats.SaveBonus(rules, target, Ability.Dex).Total > Stats.SaveBonus(rules, target, Ability.Str).Total ? Ability.Dex : Ability.Str;
        Lifecycle.RemoveByKey(ctx, actor, "hidden", "attacked");
        Rage.Extend(ctx, actor);
        var save = Checks.SavingThrow(ctx, target, ability, dc, new RollOptions
        { OtherId = actor.Id, Key = option, VsCondition = option == "grapple" ? "grappled" : option == "shove_prone" ? "prone" : null });
        if (save.Success) return null;
        switch (option)
        {
            case "grapple":
                Lifecycle.ApplyCondition(ctx, target, "grappled", "grapple", actor.Id, null, e => e.EscapeDc = dc);
                break;
            case "shove_prone":
                Lifecycle.ApplyCondition(ctx, target, "prone", "prone", actor.Id);
                break;
            default:
                EffectExecutor.ForcedMove(ctx, target, actor.Pos, 5, toward: false);
                break;
        }
        return null;
    }

    private static string? PoolProblem(Creature actor, MonsterAction a)
    {
        if (a.Recharge is null && a.UsesPerDay is null) return null;
        return actor.ResourceLeft("action:" + a.Id) > 0 ? null : $"{a.Name} is not available (recharging or used up).";
    }

    private static void SpendPool(RulesContext ctx, Creature actor, MonsterAction a)
    {
        if (a.Recharge is not null || a.UsesPerDay is not null) Resources.Spend(ctx, actor, "action:" + a.Id, 1);
    }

    // ------------------------------------------------------------------ Dash, Disengage, Dodge, Hide

    /// <summary>The Dodge action's effect, however it was paid for.</summary>
    private static void TakeDodge(RulesContext ctx, Creature actor)
    {
        var e = new ActiveEffect { Key = "dodge", Label = "Dodge", SourceId = actor.Id };
        e.Modifiers.Add(new Modifier { Stat = ModStat.Attacked, Adv = AdvantageState.Disadvantage, Label = "Dodge" });
        e.Modifiers.Add(new Modifier { Stat = ModStat.Save, Adv = AdvantageState.Advantage, Abilities = new() { Ability.Dex }, Label = "Dodge" });
        Lifecycle.SetDuration(ctx, e, new DurationSpec(DurationUnit.TargetTurnStart), actor.Id, actor.Id);
        Lifecycle.Add(ctx, actor, e);
    }

    private static string? DoStandard(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        string name = cmd.Type.ToString().ToLowerInvariant();
        if (StandardCost(ctx, actor, cmd, name, out string cost) is { } sp) return sp;
        if (CostProblem(turn, cost) is { } cp) return cp;
        switch (cmd.Type)
        {
            case CommandType.Dash:
                Pay(turn, cost);
                turn.ExtraMovementFt += Stats.Speed(ctx.Rules, actor);
                Used(ctx, actor, "dash", cost);
                break;
            case CommandType.Disengage:
                Pay(turn, cost);
                turn.Disengaged = true;
                Used(ctx, actor, "disengage", cost);
                break;
            case CommandType.Dodge:
            {
                Pay(turn, cost);
                Used(ctx, actor, "dodge", cost);
                TakeDodge(ctx, actor);
                break;
            }
            case CommandType.Hide:
            {
                // Hide (SRD 5.2.1 Rules Glossary): heavily obscured or behind three-quarters/total cover, out of enemies' sight; DC 15 Stealth.
                if (!CanStayHidden(ctx, actor, out var seenBy)) return $"Cannot hide here: {seenBy} can see {actor.Name}.";
                Pay(turn, cost);
                Used(ctx, actor, "hide", cost);
                var check = Checks.SkillCheck(ctx, actor, "stealth", 15, new RollOptions { UseInspiration = cmd.UseInspiration });
                if (check.Success)
                    Lifecycle.ApplyCondition(ctx, actor, "invisible", "hidden", actor.Id, null, e => { e.StealthTotal = check.Total; e.Label = "Hidden"; });
                ctx.Emit(new GameEvent(RuleEvents.HiddenChanged, check.Success ? $"{actor.Name} hides." : $"{actor.Name} fails to hide.", actor.Id)
                    .With("hidden", check.Success).With("stealth_total", check.Total));
                break;
            }
        }
        return null;
    }

    // ------------------------------------------------------------------ Help, Search, Study, Influence

    private static string? DoHelp(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        var target = ctx.Find(cmd.TargetId);
        if (target is null || target.Dead) return "Choose a creature to help or distract.";
        if (CostProblem(turn, "action") is { } cp) return cp;
        if (Sides.AreEnemies(ctx, actor, target))
        {
            if (actor.Pos.DistanceFeet(target.Pos) > 5) return $"{target.Name} must be within 5 feet.";
            Pay(turn, "action");
            Used(ctx, actor, "help", "action", target.Id, "attack");
            var e = new ActiveEffect { Key = "help", Label = $"Distracted by {actor.Name}", SourceId = actor.Id };
            e.Modifiers.Add(new Modifier { Stat = ModStat.Attacked, Adv = AdvantageState.Advantage, Uses = 1, Label = "Help" });
            Lifecycle.SetDuration(ctx, e, new DurationSpec(DurationUnit.SourceTurnStart), actor.Id, target.Id);
            Lifecycle.Add(ctx, target, e);
            return null;
        }
        if (cmd.Skill is null || !ctx.Rules.Skills.ContainsKey(cmd.Skill)) return "Choose a skill to assist with.";
        if (!actor.SkillProficiencies.Contains(cmd.Skill)) return $"{actor.Name} is not proficient in {cmd.Skill} and cannot assist with it.";
        Pay(turn, "action");
        Used(ctx, actor, "help", "action", target.Id, cmd.Skill);
        var h = new ActiveEffect { Key = "help_check", Label = $"Helped by {actor.Name}", SourceId = actor.Id };
        h.Modifiers.Add(new Modifier { Stat = ModStat.Check, Adv = AdvantageState.Advantage, Uses = 1, Skills = new() { cmd.Skill }, Label = "Help" });
        Lifecycle.SetDuration(ctx, h, new DurationSpec(DurationUnit.SourceTurnStart), actor.Id, target.Id);
        Lifecycle.Add(ctx, target, h);
        return null;
    }

    private static readonly string[] SearchSkills = { "insight", "medicine", "perception", "survival" };
    private static readonly string[] StudySkills = { "arcana", "history", "investigation", "nature", "religion" };

    private static string? DoSearchStudy(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        bool search = cmd.Type == CommandType.Search;
        string skill = cmd.Skill ?? (search ? "perception" : "investigation");
        if (!(search ? SearchSkills : StudySkills).Contains(skill)) return $"{skill} is not a {(search ? "Search (Wisdom)" : "Study (Intelligence)")} skill.";
        if (CostProblem(turn, "action") is { } cp) return cp;
        Pay(turn, "action");
        Used(ctx, actor, search ? "search" : "study", "action", null, skill);
        var check = Checks.AbilityCheck(ctx, actor, search ? Ability.Wis : Ability.Int, skill, cmd.Dc, new RollOptions { UseInspiration = cmd.UseInspiration, Sight = skill == "perception" });
        if (search && skill == "perception")
        {
            // A Perception total that meets a hidden creature's Stealth total finds it.
            foreach (var foe in Sides.EnemiesOf(ctx, actor).ToList())
            {
                var hidden = foe.Effects.FirstOrDefault(e => e.Key == "hidden");
                if (hidden is null || check.AutoFail) continue;
                if (check.Total >= (hidden.StealthTotal ?? 15) && ctx.Field.HasLineOfSight(actor.Pos, foe.Pos))
                    Lifecycle.Remove(ctx, foe, hidden, "found");
            }
        }
        return null;
    }

    private static string? DoInfluence(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        var target = ctx.Find(cmd.TargetId);
        if (target is null || target.Dead) return "Choose a creature to influence.";
        string skill = cmd.Skill ?? "persuasion";
        if (!Social.InfluenceSkills.Contains(skill)) return $"{skill} cannot be used to influence.";
        if (CostProblem(turn, "action") is { } cp) return cp;
        Pay(turn, "action");
        Used(ctx, actor, "influence", "action", target.Id, skill);
        Social.Influence(ctx, actor, target, skill, cmd.Option ?? "hesitant", new RollOptions { UseInspiration = cmd.UseInspiration });
        return null;
    }

    // ------------------------------------------------------------------ Utilize, Equip

    private static string? DoUtilize(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        if (cmd.ItemId is null)
        {
            // Interact with a map object (door, lever, chest): free once per turn, otherwise the Utilize action.
            var obj = ctx.Map.FindObject(cmd.TargetId ?? "");
            if (obj is null) return "Choose an item or an object to use.";
            if (!obj.Cells().Any(c => c.DistanceTo(actor.Pos) <= 1)) return $"{obj.Name} is out of reach.";
            string op = cmd.Option ?? (obj.Flag("open") ? "close" : "open");
            if (op is "open" or "close")
            {
                if (!obj.State.ContainsKey("open") && !obj.Tags.Contains("openable") && !obj.Kind.Contains("door") && !obj.Kind.Contains("chest"))
                    return $"{obj.Name} cannot be opened or closed.";
                if (op == "open" && obj.Flag("locked")) return $"{obj.Name} is locked.";
            }
            string ocost = turn.ObjectInteractionUsed ? "action" : "free";
            if (CostProblem(turn, ocost) is { } ocp) return ocp;
            if (ocost == "free") turn.ObjectInteractionUsed = true; else Pay(turn, ocost);
            if (op == "open") obj.SetFlag("open", true);
            else if (op == "close") obj.SetFlag("open", false);
            else obj.State[op] = "true";
            Used(ctx, actor, "utilize", ocost, null, $"{op}:{obj.Id}");
            return null;
        }
        if (!ctx.Rules.Gear.TryGetValue(cmd.ItemId, out var item)) return $"'{cmd.ItemId}' is not a usable item.";
        if (actor.ItemCount(item.Id) <= 0) return $"{actor.Name} has no {item.Name}.";
        if (item.Use is not { } use) return $"{item.Name} has no defined use; ask the DM to adjudicate it.";
        string cost = use.Cost;
        // Fast Hands (Thief 3): take the Utilize action as a Bonus Action.
        if (cmd.Bonus && cost == "action")
        {
            if (!actor.HasFeature("fast_hands")) return $"{actor.Name} cannot use items as a Bonus Action.";
            cost = "bonus";
        }
        if (CostProblem(turn, cost) is { } cp) return cp;
        var target = actor;
        if (use.Target == "creature" && cmd.TargetId is not null && cmd.TargetId != actor.Id)
        {
            var t = ctx.Find(cmd.TargetId);
            if (t is null) return "Unknown target.";
            int reach = use.Effects.Any(e => e.Save is not null || e.Attack is not null) ? 20 : 5;
            if (actor.Pos.DistanceFeet(t.Pos) > reach) return $"{t.Name} is out of reach.";
            target = t;
        }
        if (use.Effects.Count == 0)
        {
            if (use.Handler != "healers_kit") return $"{item.Name} needs the DM to adjudicate its use.";
            if (!Health.IsDying(target)) return $"{target.Name} is not dying.";
        }
        Pay(turn, cost);
        UseItem(ctx, actor, item, target);
        return null;
    }

    /// <summary>Applies an item's use to a target and consumes it. Shared by combat and out-of-combat item use.</summary>
    public static void UseItem(RulesContext ctx, Creature actor, GearDef item, Creature target)
    {
        var use = item.Use!;
        if (use.Consumed) actor.RemoveItem(item.Id, 1);
        ctx.Emit(new GameEvent(RuleEvents.ItemUsed, $"{actor.Name} uses {item.Name}" + (target.Id != actor.Id ? $" on {target.Name}." : "."), actor.Id, target.Id)
            .With("item", item.Id).With("name", item.Name).With("consumed", use.Consumed).With("left", actor.ItemCount(item.Id)));
        if (use.Handler == "healers_kit" && use.Effects.Count == 0) { Health.Stabilize(ctx, target, actor.Id); return; }
        var ectx = new EffectContext
        {
            SourceId = actor.Id, Key = item.Id, Label = item.Name, OriginPos = actor.Pos,
            SaveDc = 8 + actor.Mod(Ability.Dex) + actor.ProficiencyBonus, AttackBonus = actor.Mod(Ability.Dex) + actor.ProficiencyBonus,
        };
        EffectExecutor.Apply(ctx, ectx, use.Effects, new[] { target });
    }

    private static void SetSlot(RulesContext ctx, Creature actor, string slot, string? itemId)
    {
        string? prev;
        switch (slot)
        {
            case "main_hand": prev = actor.Equipped.MainHand; actor.Equipped.MainHand = itemId; break;
            case "off_hand": prev = actor.Equipped.OffHand; actor.Equipped.OffHand = itemId; break;
            case "shield": prev = actor.Equipped.Shield; actor.Equipped.Shield = itemId; break;
            default: prev = actor.Equipped.Armor; actor.Equipped.Armor = itemId; break;
        }
        ctx.Emit(new GameEvent(RuleEvents.EquipmentChanged, $"{actor.Name} {(itemId is null ? $"puts away {prev}" : $"readies {itemId}")}.", actor.Id)
            .With("slot", slot).With("item", itemId).With("previous", prev));
    }

    private static string? DoEquip(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        string slot = cmd.Option ?? "main_hand";
        if (slot is not ("main_hand" or "off_hand" or "shield")) return "Only weapons and shields can be changed in combat.";
        if (cmd.ItemId is not null)
        {
            if (actor.ItemCount(cmd.ItemId) <= 0) return $"{actor.Name} does not carry '{cmd.ItemId}'.";
            bool isShield = ctx.Rules.Armor.TryGetValue(cmd.ItemId, out var ar) && ar.Category == "shield";
            if (slot == "shield" != isShield) return "That item does not go in that slot.";
            if (slot != "shield" && !ctx.Rules.Weapons.ContainsKey(cmd.ItemId)) return "Only a weapon can be held in a hand slot.";
            if (slot == "off_hand" && actor.Equipped.Shield is not null) return "The off hand holds the shield.";
            if (slot == "shield" && actor.Equipped.OffHand is not null) return "The off hand is holding a weapon.";
            int needed = 1 + (slot == "main_hand" && actor.Equipped.OffHand == cmd.ItemId ? 1 : 0) + (slot == "off_hand" && actor.Equipped.MainHand == cmd.ItemId ? 1 : 0);
            if (actor.ItemCount(cmd.ItemId) < needed) return $"{actor.Name} has only one {cmd.ItemId}.";
        }
        // Donning or doffing a Shield takes the Utilize action; weapons use the free object interaction (simplification, see README).
        string cost = slot == "shield" ? "action" : turn.ObjectInteractionUsed ? "action" : "free";
        if (CostProblem(turn, cost) is { } cp) return cp;
        if (cost == "free") turn.ObjectInteractionUsed = true; else Pay(turn, cost);
        SetSlot(ctx, actor, slot, cmd.ItemId);
        return null;
    }

    // ------------------------------------------------------------------ Magic, Ready, Summon

    private static string? DoMagic(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        if (cmd.SpellId is null || !ctx.Rules.Spells.TryGetValue(cmd.SpellId, out var spell)) return $"Unknown spell '{cmd.SpellId}'.";
        if (spell.CastingTime == "reaction") return $"{spell.Name} is cast as a reaction to its trigger.";
        string? meta = cmd.Metamagic ?? Metamagic.Ready(ctx, actor, spell);
        if (cmd.Metamagic is not null && Metamagic.Problem(ctx, actor, spell, cmd.Metamagic) is { } unfit) return unfit;
        string cost = spell.CastingTime == "bonus" || meta == Metamagic.Quickened ? "bonus" : "magic";
        if (CostProblem(turn, cost) is { } cp) return cp;
        var ids = cmd.TargetIds.Count > 0 ? cmd.TargetIds : cmd.TargetId is not null ? new List<string> { cmd.TargetId } : new List<string>();
        var req = new CastRequest { CasterId = actor.Id, SpellId = spell.Id, SlotLevel = cmd.SlotLevel, TargetIds = ids, Point = cmd.Point, Skill = cmd.Skill, Metamagic = meta };
        var problems = Spellcasting.Validate(ctx, req, out _);
        if (problems.Count > 0) return problems[0];
        Pay(turn, cost);
        if (meta is not null) { Metamagic.Pay(ctx, actor, meta); turn.Metamagic = null; }
        Spellcasting.Cast(ctx, req);
        if (meta == Metamagic.Quickened) turn.SpellSlotSpent = true;   // after a quickened spell, only cantrips
        return null;
    }

    private static string? DoReady(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        if (CostProblem(turn, "action") is { } cp) return cp;
        if (cmd.ActionId is not null && !actor.Actions.Any(a => a.Id == cmd.ActionId && a.Kind == MonsterActionKind.Attack)) return $"No attack '{cmd.ActionId}' to ready.";
        if (cmd.WeaponId is not null && actor.ItemCount(cmd.WeaponId) <= 0) return $"{actor.Name} does not carry '{cmd.WeaponId}'.";
        Pay(turn, "action");
        enc.Find(actor.Id)!.Readied = new ReadiedAction { WeaponId = cmd.WeaponId, ActionId = cmd.ActionId, TargetId = cmd.TargetId };
        Used(ctx, actor, "ready", "action", cmd.TargetId, cmd.WeaponId ?? cmd.ActionId ?? "unarmed_strike");
        return null;
    }

    private static string? DoSummonAttack(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        var summon = Summons.Of(actor).FirstOrDefault(s => cmd.ActionId is null || s.Summon!.Spec.Id == cmd.ActionId);
        if (summon is null) return $"{actor.Name} controls no such effect.";
        if (TargetProblem(ctx, actor, cmd.TargetId, out var target) is { } tp) return tp;
        string cost = summon.Summon!.Spec.Cost;
        if (CostProblem(turn, cost) is { } cp) return cp;
        var spot = Summons.SpotNear(ctx, summon, target);
        if (spot is null) return $"{summon.Summon.Spec.Name} cannot reach {target.Name} this turn.";
        Pay(turn, cost);
        Summons.Move(ctx, actor, summon, spot.Value);
        Summons.Attack(ctx, actor, summon, target);
        return null;
    }

    // ------------------------------------------------------------------ Escape, Stabilize

    private static string? DoEscape(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        var grapple = actor.Effects.FirstOrDefault(e => e.EscapeDc is not null);
        if (grapple is null) return $"{actor.Name} is not held by anything.";
        if (CostProblem(turn, "action") is { } cp) return cp;
        Pay(turn, "action");
        Used(ctx, actor, "escape", "action", grapple.SourceId);
        bool acro = !grapple.Rooted && Stats.CheckBonus(ctx.Rules, actor, Ability.Dex, "acrobatics").Total > Stats.CheckBonus(ctx.Rules, actor, Ability.Str, "athletics").Total;
        var check = Checks.SkillCheck(ctx, actor, acro ? "acrobatics" : "athletics", grapple.EscapeDc, new RollOptions { UseInspiration = cmd.UseInspiration, Advantage = actor.HasFeature("powerful_build"), Reason = actor.HasFeature("powerful_build") ? "Powerful Build" : null });
        if (check.Success)
            foreach (var linked in actor.Effects.Where(x => x.Key == grapple.Key && x.SourceId == grapple.SourceId).ToList())
                Lifecycle.Remove(ctx, actor, linked, "escaped");
        return null;
    }

    private static string? DoStabilize(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        var target = ctx.Find(cmd.TargetId);
        if (target is null || !Health.IsDying(target)) return "Choose a dying creature.";
        // rules_patches.json "stabilize-within-5-feet": the creature must be within 5 feet.
        if (actor.Pos.DistanceFeet(target.Pos) > 5) return $"{target.Name} must be within 5 feet.";
        if (CostProblem(turn, "action") is { } cp) return cp;
        Pay(turn, "action");
        Used(ctx, actor, "stabilize", "action", target.Id);
        if (Checks.SkillCheck(ctx, actor, "medicine", 10, new RollOptions { UseInspiration = cmd.UseInspiration }).Success)
            Health.Stabilize(ctx, target, actor.Id);
        return null;
    }

    // ------------------------------------------------------------------ Features

    private static (FeatureDef Feature, FeatureAction Action)? FindFeatureAction(RulesContext ctx, Creature actor, string? featureId, string? actionId)
    {
        foreach (var fid in actor.Features)
        {
            if (featureId is not null && fid != featureId) continue;
            if (!ctx.Rules.Features.TryGetValue(fid, out var f)) continue;
            foreach (var a in f.Actions)
                if (actionId is null || a.Id == actionId) return (f, a);
        }
        return null;
    }

    /// <summary>Why a feature cannot be used in the creature's present state (null = it can). Shared by legality, combat and use outside combat.</summary>
    internal static string? FeatureProblem(RulesContext ctx, Creature actor, FeatureAction fa)
    {
        if (fa.Handler == "rage" && actor.Equipped.Armor is { } worn && ctx.Rules.Armor.TryGetValue(worn, out var a) && a.Category == "heavy") return "Nobody can rage in Heavy armor.";
        if (fa.Handler == "font_of_inspiration")
        {
            if (!actor.Resources.TryGetValue(Inspiration.Key, out var dice) || dice.Current >= dice.Max) return "No use of Bardic Inspiration has been spent.";
            if (Spellcasting.LowestSlot(actor, 1) == 0) return "No spell slot is left.";
        }
        if (fa.Handler == "metamagic" && actor.ResourceLeft(Metamagic.Points) < Metamagic.Cost(fa.Id)) return "Not enough Sorcery Points.";
        if (fa.Handler == "slot_to_points")
        {
            if (!actor.Resources.TryGetValue(Metamagic.Points, out var pool) || pool.Current >= pool.Max) return "No Sorcery Points have been spent.";
            if (Spellcasting.LowestSlot(actor, 1) == 0) return "No spell slot is left.";
        }
        if (MartialArts.Problem(ctx, actor, fa) is { } mp) return mp;
        if (fa.Handler == "magical_cunning" && ctx.Encounter is { Over: false }) return "The rite takes a minute.";
        if (fa.Handler == "magical_cunning" && PactPool(actor) is not { } pact) return "No Pact Magic slot has been spent.";
        if (fa.Handler == WildShape.Key && WildShape.Problem(ctx.Rules, actor, fa.Id[6..]) is { } unfit) return unfit;
        if (fa.Handler == "leave_shape" && actor.Form is null) return $"{actor.Name} is in their own shape.";
        if (fa.Handler == "slot_to_shape" && (actor.ResourceLeft(WildShape.Key) > 0 || Spellcasting.LowestSlot(actor, 1) == 0)) return "It takes a spell slot, and no use of Wild Shape left.";
        if (fa.Handler == "shape_to_slot" && (actor.ResourceLeft(WildShape.Key) <= 0 || !actor.Resources.TryGetValue(Creature.SlotKey(1), out var first) || first.Current >= first.Max)) return "It takes a use of Wild Shape and a spent level 1 slot.";
        if (fa.Handler == "points_to_slot" && SlotToMake(actor) is null) return "No spent spell slot can be made anew with the Sorcery Points left.";
        return null;
    }

    /// <summary>The Warlock's one pool of slots, when some are spent.</summary>
    private static string? PactPool(Creature c)
    {
        for (int l = 5; l >= 1; l--) if (c.Resources.TryGetValue(Creature.SlotKey(l), out var p) && p.Max > 0 && p.Current < p.Max) return Creature.SlotKey(l);
        return null;
    }

    /// <summary>The best spent slot the points at hand can make anew.</summary>
    private static int? SlotToMake(Creature c)
    {
        for (int l = 5; l >= 1; l--)
            if (Metamagic.SlotCost(l, c.Level) is int cost && c.ResourceLeft(Metamagic.Points) >= cost && c.Resources.TryGetValue(Creature.SlotKey(l), out var pool) && pool.Current < pool.Max) return l;
        return null;
    }

    /// <summary>What a creature's features can do when nobody is fighting: heal, cure, sense.</summary>
    public static IEnumerable<(FeatureDef Feature, FeatureAction Action)> RestfulFeatures(RulesContext ctx, Creature actor) =>
        actor.Features.Where(ctx.Rules.Features.ContainsKey).Select(f => ctx.Rules.Features[f]).SelectMany(f => f.Actions.Select(a => (f, a)))
            .Where(x => x.a.Handler is "lay_on_hands" or "wild_shape" or "leave_shape" or "slot_to_shape" or "shape_to_slot" or "magical_cunning" or "second_wind" or "divine_spark" or "preserve_life" or "divine_sense" or "bardic_inspiration" or "font_of_inspiration" or "slot_to_points" or "points_to_slot" || x.a.Id == "lay_on_hands_cure");

    /// <summary>Uses a feature outside combat. The party is taken to gather round, so reach does not matter. Returns the reason if it cannot be used.</summary>
    public static string? UseOutsideCombat(RulesContext ctx, Creature actor, string actionId, string? targetId = null, string? option = null)
    {
        if (ctx.Encounter is { Over: false }) return "Not during combat.";
        if (!Stats.CanAct(ctx.Rules, actor)) return $"{actor.Name} cannot act.";
        if (RestfulFeatures(ctx, actor).FirstOrDefault(x => x.Action.Id == actionId) is not { Feature: { } feature }) return $"{actor.Name} has no use for that outside a fight.";
        if (actionId == "divine_spark") option = "heal";
        return DoFeature(ctx, new Encounter(), actor, new CombatCommand { Type = CommandType.UseFeature, ActorId = actor.Id, FeatureId = feature.Id, ActionId = actionId, TargetId = targetId, Option = option }, gathered: true);
    }

    private static string? DoFeature(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd, bool gathered = false)
    {
        var rules = ctx.Rules;
        var turn = enc.Turn;
        if (FindFeatureAction(ctx, actor, cmd.FeatureId, cmd.ActionId) is not var (feature, fa)) return $"{actor.Name} has no such feature action.";
        string cost = fa.Cost;
        if (cost == "reaction") return $"{fa.Name} is a reaction.";
        if (CostProblem(turn, cost) is { } cp) return cp;
        // Keeping a rage up with a Bonus Action costs no use of it.
        bool keepRaging = fa.Handler == "rage" && Rage.Active(actor);
        if (!keepRaging && fa.Resource is not null && actor.ResourceLeft(fa.Resource) < fa.ResourceCost) return $"No uses of {fa.Name} left.";
        if (FeatureProblem(ctx, actor, fa) is { } fp) return fp;

        var ability = fa.Ability ?? Stats.SpellAbility(rules, actor);
        var ectx = new EffectContext
        {
            SourceId = actor.Id, Key = fa.Id, Label = fa.Name, OriginPos = actor.Pos, AbilityMod = actor.Mod(ability),
            SaveDc = fa.Ability is null && actor.ClassId is not null && rules.Classes.TryGetValue(actor.ClassId, out var cls) && cls.Spellcasting is not null
                ? Stats.SpellSaveDc(rules, actor) : 8 + actor.ProficiencyBonus + actor.Mod(ability),
            AttackBonus = actor.ProficiencyBonus + actor.Mod(ability),
        };

        // Resolve targets.
        var targets = new List<Creature>();
        var typeFilter = fa.Effects.Count > 0 && fa.Effects.All(e => e.CreatureTypes is { Count: > 0 }) ? fa.Effects.SelectMany(e => e.CreatureTypes!).Distinct().ToList() : null;
        switch (fa.Target)
        {
            case "self":
                targets.Add(actor);
                break;
            case "creature" or "ally" or "enemy":
            {
                var t = ctx.Find(cmd.TargetId ?? (fa.Target == "ally" ? actor.Id : null));
                if (t is null || t.Dead) return "Choose a target.";
                if (!gathered && actor.Pos.DistanceFeet(t.Pos) > Math.Max(5, fa.RangeFt)) return $"{t.Name} is out of range.";
                if (!gathered && t.Id != actor.Id && !ctx.Field.HasLineOfSight(actor.Pos, t.Pos)) return $"No clear path to {t.Name}.";
                if (fa.Target == "enemy" && !Sides.AreEnemies(ctx, actor, t)) return $"{t.Name} is not an enemy.";
                if (fa.Target == "ally" && Sides.AreEnemies(ctx, actor, t)) return $"{t.Name} is not an ally.";
                targets.Add(t);
                break;
            }
            case "creatures":
            {
                var pool = Sides.Participants(ctx).Where(c => !c.Dead && Sides.InFight(ctx, c) && actor.Pos.DistanceFeet(c.Pos) <= fa.RangeFt
                    && (c.Id == actor.Id || ctx.Field.HasLineOfSight(actor.Pos, c.Pos)));
                if (cmd.TargetIds.Count > 0) pool = pool.Where(c => cmd.TargetIds.Contains(c.Id));
                else if (fa.Handler != "preserve_life") pool = pool.Where(c => Sides.AreEnemies(ctx, actor, c));
                else pool = pool.Where(c => !Sides.AreEnemies(ctx, actor, c));
                if (typeFilter is not null) pool = pool.Where(c => typeFilter.Any(c.IsType));
                targets = pool.ToList();
                break;
            }
            default:
                return $"Feature action {fa.Id} has an unknown target kind '{fa.Target}'.";
        }

        if (fa.Handler == "breath")
        {
            // A cone toward the creature chosen: whoever stands in it breathes it in, friend or foe.
            var cone = Areas.Cells(ctx, new AreaSpec { Shape = AreaShape.Cone, SizeFt = fa.RangeFt, Origin = "self" }, actor.Pos, targets[0].Pos);
            targets = Areas.CreaturesIn(ctx, cone).Where(t => t.Id != actor.Id).ToList();
            if (targets.Count == 0) return "Nobody stands in the cone.";
        }

        // Handler-specific preconditions (before anything is paid).
        switch (fa.Handler)
        {
            case "steady_aim":
                if (turn.MovementUsedFt > 0) return "Steady Aim requires not having moved this turn.";
                break;
            case "stunning_strike":
                if (turn.LastHitMonkId != targets[0].Id) return $"{targets[0].Name} is not the creature you just hit.";
                break;
            case "action_surge":
                if (turn.ActionSurgeUsed) return "Action Surge can be used only once per turn.";
                break;
            case "reckless_attack":
                if (turn.AttackRolled) return "Reckless Attack is declared before the first attack of the turn.";
                break;
            case "lay_on_hands":
                if (targets[0].Hp >= Stats.MaxHp(rules, targets[0])) return $"{targets[0].Name} is not hurt.";
                break;
            case "bardic_inspiration":
                if (targets[0].Id == actor.Id) return "Inspire somebody else.";
                if (Inspiration.Held(targets[0]) is not null) return $"{targets[0].Name} already has a Bardic Inspiration die.";
                break;
            case "divine_spark":
                if (cmd.Option is not (null or "heal" or "radiant" or "necrotic")) return "Divine Spark option must be heal, radiant or necrotic.";
                break;
            case "preserve_life":
                targets = targets.Where(t => t.Hp > 0 ? t.Hp <= Stats.MaxHp(rules, t) / 2 : !t.Dead).ToList();
                if (targets.Count == 0) return "No Bloodied creature within 30 feet.";
                break;
        }

        Pay(turn, cost, magic: cost == "magic");
        if (fa.Resource is not null && !keepRaging) Resources.Spend(ctx, actor, fa.Resource, fa.ResourceCost);
        var ev = new GameEvent(RuleEvents.FeatureUsed, $"{actor.Name} uses {fa.Name}.", actor.Id, targets.Count == 1 && targets[0].Id != actor.Id ? targets[0].Id : null)
            .With("feature", feature.Id).With("action", fa.Id).With("name", fa.Name).With("cost", cost);
        if (fa.Resource is not null) ev.With("resource", fa.Resource).With("resource_left", actor.ResourceLeft(fa.Resource));
        ctx.Emit(ev);

        switch (fa.Handler)
        {
            case "action_surge":
                // One additional action, except the Magic action (SRD 5.2.1 p.48).
                turn.ActionSurgeUsed = true;
                if (turn.ActionUsed) turn.ActionUsed = false; else turn.ExtraActions++;
                return null;
            case "bonus_strike" or "flurry":
                for (int i = 0; i < (fa.Handler == "flurry" ? 2 : 1); i++)
                    Attacks.Enqueue(ctx, new AttackRequest
                    {
                        AttackerId = actor.Id, TargetId = targets[0].Id, Source = AttackSource.Unarmed, KnockOut = cmd.KnockOut,
                        Flurry = fa.Handler != "flurry" ? null : fa.Id switch { "flurry_push" => "push", "flurry_addle" => "addle", _ => "topple" },
                    });
                return null;
            case "stunning_strike":
                turn.StunTried = true;
                MartialArts.Stun(ctx, actor, targets[0]);
                return null;
            case "patient_defense":
                turn.Disengaged = true;
                TakeDodge(ctx, actor);
                return null;
            case "step_of_the_wind":
                turn.Disengaged = true;
                turn.ExtraMovementFt += Stats.Speed(rules, actor);
                return null;
            case "rage":
                if (keepRaging) Rage.Extend(ctx, actor); else Rage.Begin(ctx, actor);
                return null;
            case "lay_on_hands":
                LayOnHands(ctx, actor, targets[0], fa, int.TryParse(cmd.Option, out int asked) ? asked : null);
                return null;
            case "bardic_inspiration":
                Inspiration.Give(ctx, actor, targets[0]);
                return null;
            case "metamagic":
                turn.Metamagic = turn.Metamagic == fa.Id ? null : fa.Id;
                return null;
            case "slot_to_points":
            {
                int slot = Spellcasting.LowestSlot(actor, 1);
                Resources.Spend(ctx, actor, Creature.SlotKey(slot), 1);
                Resources.Restore(ctx, actor, Metamagic.Points, slot);
                return null;
            }
            case "points_to_slot":
            {
                int slot = SlotToMake(actor)!.Value;
                Resources.Spend(ctx, actor, Metamagic.Points, Metamagic.SlotCost(slot, actor.Level)!.Value);
                Resources.Restore(ctx, actor, Creature.SlotKey(slot), 1);
                return null;
            }
            case WildShape.Key:
                WildShape.Take(ctx, actor, fa.Id[6..]);
                return null;
            case "leave_shape":
                WildShape.Leave(ctx, actor, "own_will");
                return null;
            case "slot_to_shape":
                Resources.Spend(ctx, actor, Creature.SlotKey(Spellcasting.LowestSlot(actor, 1)), 1);
                Resources.Restore(ctx, actor, WildShape.Key, 1);
                return null;
            case "shape_to_slot":
                Resources.Spend(ctx, actor, WildShape.Key, 1);
                Resources.Restore(ctx, actor, Creature.SlotKey(1), 1);
                return null;
            case "lands_aid":
            {
                // Flowers and thorns in a 10-foot-radius Sphere: enemies save, and whoever of ours needs it most is healed (SRD 5.2.1 p.44).
                string dice = $"{(actor.Level >= 14 ? 4 : actor.Level >= 10 ? 3 : 2)}d6";
                var inside = Sides.Participants(ctx).Where(c => !c.Dead && Sides.InFight(ctx, c) && c.Pos.DistanceFeet(targets[0].Pos) <= 10).OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
                var friend = inside.Where(c => !Sides.AreEnemies(ctx, actor, c) && c.Hp < Stats.MaxHp(rules, c)).OrderBy(c => (double)c.Hp / Stats.MaxHp(rules, c)).FirstOrDefault();
                var thorns = new Effect { Type = EffectType.Damage, Dice = dice, DamageType = "necrotic", Save = new SaveSpec { Ability = Ability.Con, OnSuccess = SaveSuccess.Half } };
                foreach (var foe in inside.Where(c => c.Hp > 0 && Sides.AreEnemies(ctx, actor, c))) EffectExecutor.ApplyOne(ctx, ectx, thorns, foe);
                if (friend is not null) EffectExecutor.ApplyOne(ctx, ectx, new Effect { Type = EffectType.Heal, Dice = dice }, friend);
                return null;
            }
            case "magical_cunning":
            {
                string pool = PactPool(actor)!;
                Resources.Restore(ctx, actor, pool, (actor.Resources[pool].Max + 1) / 2);
                Lifecycle.AdvanceTime(ctx, 1);
                return null;
            }
            case "font_of_inspiration":
                Resources.Spend(ctx, actor, Creature.SlotKey(Spellcasting.LowestSlot(actor, 1)), 1);
                Resources.Restore(ctx, actor, Inspiration.Key, 1);
                return null;
            case "divine_sense":
            {
                // Divine Sense (Paladin 3): Celestials, Fiends and Undead within 60 feet are located, hidden or not.
                var sensed = Sides.Participants(ctx).Where(c => c.Id != actor.Id && !c.Dead && actor.Pos.DistanceFeet(c.Pos) <= 60
                    && (c.IsType("celestial") || c.IsType("fiend") || c.IsType("undead"))).ToList();
                foreach (var c in sensed) Lifecycle.RemoveByKey(ctx, c, "hidden", "found");
                ctx.Emit(new GameEvent(RuleEvents.RiderApplied, sensed.Count == 0 ? $"{actor.Name} senses no celestial, fiend or undead nearby." : $"{actor.Name} senses {string.Join(", ", sensed.Select(c => $"{c.Name} ({c.CreatureType})"))}.", actor.Id)
                    .With("feature", "divine_sense").With("sensed", sensed.Select(c => c.Id).ToList()));
                return null;
            }
            case "steady_aim":
            {
                turn.SpeedLocked = true;
                var e = new ActiveEffect { Key = "steady_aim", Label = "Steady Aim", SourceId = actor.Id, UntilEndOfTurn = true };
                e.Modifiers.Add(new Modifier { Stat = ModStat.Attack, Adv = AdvantageState.Advantage, Uses = 1, Label = "Steady Aim" });
                Lifecycle.Add(ctx, actor, e);
                return null;
            }
            case "divine_spark":
            {
                // 1d8 + Wisdom modifier: heal, or Constitution save for Necrotic/Radiant damage, half on a success (SRD 5.2.1 p.37).
                var t = targets[0];
                int dice = actor.Level >= 18 ? 4 : actor.Level >= 13 ? 3 : actor.Level >= 7 ? 2 : 1;
                string mode = cmd.Option ?? (Sides.AreEnemies(ctx, actor, t) ? "radiant" : "heal");
                var e = mode == "heal"
                    ? new Effect { Type = EffectType.Heal, Dice = $"{dice}d8", AmountFrom = "wis_mod" }
                    : new Effect { Type = EffectType.Damage, Dice = $"{dice}d8", AmountFrom = "wis_mod", DamageType = mode, Save = new SaveSpec { Ability = Ability.Con, OnSuccess = SaveSuccess.Half } };
                EffectExecutor.ApplyOne(ctx, ectx, e, t);
                return null;
            }
            case "preserve_life":
            {
                // Distribute 5 × Cleric level HP among Bloodied creatures, none above half its HP maximum (SRD 5.2.1 p.40).
                int pool = 5 * actor.Level;
                foreach (var t in targets.OrderBy(t => t.Hp).ThenBy(t => t.Id, StringComparer.Ordinal))
                {
                    int room = Stats.MaxHp(rules, t) / 2 - t.Hp;
                    int give = Math.Min(pool, room);
                    if (give <= 0) continue;
                    pool -= Health.Heal(ctx, t, give, actor.Id, fa.Id);
                    if (pool <= 0) break;
                }
                return null;
            }
        }

        EffectExecutor.Apply(ctx, ectx, fa.Effects, targets);
        if (fa.Handler == "adrenaline_rush") turn.ExtraMovementFt += Stats.Speed(rules, actor);
        if (fa.Handler == "second_wind" && actor.HasFeature("tactical_shift"))
        {
            // Tactical Shift (Fighter 5): move up to half Speed without provoking Opportunity Attacks.
            // Simplification: the bonus movement is added to the turn's pool and the rest of the turn's movement provokes none.
            turn.ExtraMovementFt += Stats.Speed(rules, actor) / 2;
            turn.Disengaged = true;
        }
        if (fa.Handler == "turn_undead" && actor.HasFeature("sear_undead"))
        {
            // Sear Undead (Cleric 5): Wisdom-modifier d8s of Radiant damage to each Undead that failed; this damage does not end the turning.
            int n = Math.Max(1, actor.Mod(Ability.Wis));
            int dmg = new DiceExpr(n, 8, 0).Roll(ctx.Rng).Total;
            foreach (var t in targets.Where(t => !t.Dead && t.Effects.Any(e => e.Key == fa.Id && e.SourceId == actor.Id)))
            {
                var kept = t.Effects.Where(e => e.Key == fa.Id).ToList();
                foreach (var k in kept) k.EndsOnDamage = false;
                Health.ApplyDamage(ctx, t, new[] { new DamagePacket(dmg, "radiant") }, new DamageOptions { SourceId = actor.Id, Key = "sear_undead" });
                foreach (var k in kept) k.EndsOnDamage = true;
            }
        }
        return null;
    }

    /// <summary>Lay On Hands (Paladin 1, SRD 5.2.1 p.53): up to <paramref name="asked"/> Hit Points from the pool (default: all the target needs). One point has been paid already.</summary>
    internal static void LayOnHands(RulesContext ctx, Creature actor, Creature target, FeatureAction fa, int? asked)
    {
        int left = actor.ResourceLeft(fa.Resource!) + fa.ResourceCost;
        int give = Math.Clamp(Math.Min(asked ?? int.MaxValue, Stats.MaxHp(ctx.Rules, target) - target.Hp), 1, left);
        if (give > fa.ResourceCost) Resources.Spend(ctx, actor, fa.Resource!, give - fa.ResourceCost);
        Health.Heal(ctx, target, give, actor.Id, fa.Id);
    }

    // ------------------------------------------------------------------ Monster non-attack actions

    private static string? DoMonsterAction(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        var a = actor.Actions.FirstOrDefault(x => x.Id == cmd.ActionId);
        string cost = "action";
        if (a is null) { a = actor.BonusActions.FirstOrDefault(x => x.Id == cmd.ActionId); cost = "bonus"; }
        if (a is null) return $"{actor.Name} has no action '{cmd.ActionId}'.";
        if (a.Kind is MonsterActionKind.Attack or MonsterActionKind.Multiattack) return $"{a.Name} is an attack; use the Attack command.";
        if (a.Kind == MonsterActionKind.Options) return $"Take {string.Join(" or ", a.Options)} with the matching command and Bonus = true.";
        var step = cost == "action" ? turn.Multiattack.FirstOrDefault(s => s.Action == a.Id) ?? turn.Multiattack.FirstOrDefault(s => s.Or.Contains(a.Id)) : null;
        if (step is null && CostProblem(turn, cost, magic: a.Kind == MonsterActionKind.Spell) is { } cp) return cp;
        if (PoolProblem(actor, a) is { } pp) return pp;

        if (a.Kind == MonsterActionKind.Spell)
        {
            var ids = cmd.TargetIds.Count > 0 ? cmd.TargetIds : cmd.TargetId is not null ? new List<string> { cmd.TargetId } : new List<string>();
            var req = new CastRequest { CasterId = actor.Id, SpellId = a.Spell ?? "", SlotLevel = a.SpellLevel, TargetIds = ids, Point = cmd.Point, Free = true };
            var problems = Spellcasting.Validate(ctx, req, out _);
            if (problems.Count > 0) return problems[0];
            Pay(turn, cost, magic: true);
            SpendPool(ctx, actor, a);
            Spellcasting.Cast(ctx, req);
            return null;
        }

        if (a.Effects.Count == 0) return $"{a.Name} has no executable effects; the DM must adjudicate it.";
        var targets = new List<Creature>();
        List<GridPos>? cells = null;
        if (a.Area is { } area)
        {
            GridPos origin = area.Origin == "self" ? actor.Pos : cmd.Point ?? ctx.Find(cmd.TargetId)?.Pos ?? actor.Pos;
            GridPos? toward = cmd.Point ?? ctx.Find(cmd.TargetId)?.Pos;
            if (area.Origin != "self" && actor.Pos.DistanceFeet(origin) > a.RangeFt) return "That point is out of range.";
            cells = Areas.Cells(ctx, area, origin, toward);
            targets = Areas.CreaturesIn(ctx, cells).Where(c => c.Id != actor.Id).ToList();
        }
        else
        {
            if (TargetProblem(ctx, actor, cmd.TargetId, out var t) is { } tp) return tp;
            if (actor.Pos.DistanceFeet(t.Pos) > Math.Max(5, a.RangeFt)) return $"{t.Name} is out of range.";
            if (!ctx.Field.HasLineOfSight(actor.Pos, t.Pos)) return $"No clear path to {t.Name}.";
            targets.Add(t);
        }
        if (step is not null) { if (--step.Count <= 0) turn.Multiattack.Remove(step); }
        else Pay(turn, cost);
        SpendPool(ctx, actor, a);
        var ev = new GameEvent(RuleEvents.FeatureUsed, $"{actor.Name} uses {a.Name}.", actor.Id, targets.Count == 1 ? targets[0].Id : null)
            .With("feature", a.Id).With("name", a.Name).With("cost", cost);
        if (cells is not null) ev.With("cells", cells);
        ctx.Emit(ev);
        var ectx = new EffectContext { SourceId = actor.Id, Key = a.Id, Label = a.Name, OriginPos = actor.Pos, SaveDc = actor.SpellSaveDcOverride, AttackBonus = actor.SpellAttackOverride, RangeFt = a.RangeFt };
        EffectExecutor.Apply(ctx, ectx, a.Effects, targets);
        return null;
    }

    // ------------------------------------------------------------------ Improvised (DM-adjudicated) actions

    private static string? DoImprovised(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var turn = enc.Turn;
        if (cmd.Cost is not ("action" or "bonus" or "free")) return "Improvised cost must be action, bonus or free.";
        if (CostProblem(turn, cmd.Cost) is { } cp) return cp;
        var ids = cmd.TargetIds.Count > 0 ? cmd.TargetIds : cmd.TargetId is not null ? new List<string> { cmd.TargetId } : new List<string>();
        // An improvised action may have no rule effects at all (a shout, a gesture, a stunt the Director resolves itself): it only pays its cost.
        var problems = cmd.Effects.Count == 0
            ? ids.Where(id => ctx.Find(id) is null).Select(id => $"Unknown target creature '{id}'.").ToList()
            : EffectExecutor.Validate(ctx, actor.Id, cmd.Effects, ids, cmd.Point);
        if (cmd.Check is { } chk)
        {
            if (chk.Skill is not null && !ctx.Rules.Skills.ContainsKey(chk.Skill)) problems.Add($"Unknown skill '{chk.Skill}'.");
            if (chk.Dc is < 1 or > 40) problems.Add("Check DC out of range.");
        }
        if (cmd.Area is not null && cmd.Area.Origin != "self" && cmd.Point is null) problems.Add("An area needs a point.");
        if (problems.Count > 0) return "Invalid improvised action: " + string.Join(" ", problems);

        Pay(turn, cmd.Cost);
        string label = cmd.Label ?? "improvised action";
        bool? passed = null;
        if (cmd.Check is { } check)
            passed = Checks.AbilityCheck(ctx, actor, check.Ability, check.Skill, check.Dc, new RollOptions { UseInspiration = cmd.UseInspiration, Label = label }).Success;

        List<GridPos>? cells = null;
        var targets = ids.Select(id => ctx.Get(id)).ToList();
        GridPos origin = actor.Pos;
        if (cmd.Area is { } area)
        {
            origin = area.Origin == "self" ? actor.Pos : cmd.Point!.Value;
            cells = Areas.Cells(ctx, area, origin, cmd.Point);
            var inArea = Areas.CreaturesIn(ctx, cells);
            if (area.Origin == "self") inArea.RemoveAll(c => c.Id == actor.Id);
            if (ids.Count > 0) inArea.RemoveAll(c => !ids.Contains(c.Id));
            targets = inArea;
        }
        var ev = new GameEvent(RuleEvents.ImprovisedResolved, $"{actor.Name}: {label}.", actor.Id)
            .With("label", label).With("cost", cmd.Cost).With("check_success", passed).With("targets", targets.Select(t => t.Id).ToList());
        if (cells is not null) ev.With("cells", cells);
        ctx.Emit(ev);
        if (passed == false || cmd.Effects.Count == 0) return null;
        int best = Math.Max(actor.Mod(Ability.Str), actor.Mod(Ability.Dex));
        var ectx = new EffectContext
        {
            SourceId = actor.Id, Key = "dm", Label = label, OriginPos = origin, Point = cmd.Point,
            SaveDc = cmd.Dc ?? 8 + actor.ProficiencyBonus + best, AttackBonus = actor.ProficiencyBonus + best, AbilityMod = best,
        };
        if (targets.Count == 0 && cmd.Area is null) targets.Add(actor);
        EffectExecutor.Apply(ctx, ectx, cmd.Effects, targets);
        return null;
    }
}
