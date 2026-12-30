using System.Text.Json.Nodes;
using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

/// <summary>Optional circumstances of a D20 Test supplied by the caller (the DM layer, a command, another rule).</summary>
public sealed class RollOptions
{
    /// <summary>Extra Advantage / Disadvantage granted by the situation, with <see cref="Reason"/> as its label.</summary>
    public bool Advantage { get; set; }
    public bool Disadvantage { get; set; }
    public string? Reason { get; set; }
    /// <summary>Situational flat bonus (cover on a Dexterity save, a DM's circumstance bonus).</summary>
    public int Bonus { get; set; }
    public string? BonusLabel { get; set; }
    /// <summary>The check relies on sight / hearing (Blinded or Deafened creatures fail; dim light gives Disadvantage on Perception).</summary>
    public bool Sight { get; set; }
    public bool Hearing { get; set; }
    /// <summary>Where the thing being perceived is (for the light penalty on sight-based Perception).</summary>
    public GridPos? TargetPos { get; set; }
    /// <summary>Tool item id used for the check: adds proficiency if proficient; Advantage if a proficient skill also applies (SRD 5.2.1 p.9).</summary>
    public string? ToolId { get; set; }
    /// <summary>The save is made to avoid or end this condition (Dwarven Resilience, Fey Ancestry, Brave…).</summary>
    public string? VsCondition { get; set; }
    /// <summary>Spend Heroic Inspiration to reroll if the test fails (SRD 5.2.1 p.8).</summary>
    public bool UseInspiration { get; set; }
    /// <summary>Fighter's Tactical Mind: on a failed check, spend Second Wind to add 1d10 (not spent if it still fails).</summary>
    public bool UseTacticalMind { get; set; }
    /// <summary>Hidden roll: the event is marked non-public.</summary>
    public bool Secret { get; set; }
    public string? Label { get; set; }
    /// <summary>The other creature involved (who forced the save; who is being influenced).</summary>
    public string? OtherId { get; set; }
    /// <summary>What forced the roll (spell/feature id) for the event.</summary>
    public string? Key { get; set; }
    public bool AutoSucceed { get; set; }
    public string? AutoSucceedReason { get; set; }
}

public sealed record BonusDie(string Label, string Dice, int Total);

/// <summary>The full record of one D20 Test: dice, every modifier with its label, the target number and the outcome.</summary>
public sealed class D20Result
{
    /// <summary>"check", "save", "attack", "initiative" or "death_save".</summary>
    public string Kind { get; set; } = "check";
    public string ActorId { get; set; } = "";
    public string Label { get; set; } = "";
    public Ability? Ability { get; set; }
    public string? Skill { get; set; }
    public D20Roll Roll { get; set; } = new(10, null, AdvantageState.Normal);
    public List<ModEntry> Modifiers { get; set; } = new();
    public List<BonusDie> BonusDice { get; set; } = new();
    public int Total { get; set; }
    /// <summary>DC or AC; null when the roll has no target (initiative).</summary>
    public int? Target { get; set; }
    public bool Success { get; set; }
    public bool AutoFail { get; set; }
    public bool AutoSuccess { get; set; }
    public string? AutoReason { get; set; }
    public List<string> AdvantageReasons { get; set; } = new();
    public List<string> DisadvantageReasons { get; set; } = new();
    /// <summary>Why the d20 was rerolled ("luck", "heroic_inspiration"), if it was.</summary>
    public string? Rerolled { get; set; }
    public int Natural => Roll.Natural;

    /// <summary>The standard Data payload for roll events.</summary>
    public JsonObject ToJson()
    {
        var o = new JsonObject
        {
            ["kind"] = Kind,
            ["label"] = Label,
            ["roll"] = new JsonObject { ["natural"] = Roll.Natural, ["other"] = Roll.Other, ["mode"] = Json.Serialize(Roll.Mode).Trim('"') },
            ["modifiers"] = new JsonArray(Modifiers.Select(m => (JsonNode)new JsonObject { ["label"] = m.Label, ["value"] = m.Value }).ToArray()),
            ["bonus_dice"] = new JsonArray(BonusDice.Select(b => (JsonNode)new JsonObject { ["label"] = b.Label, ["dice"] = b.Dice, ["total"] = b.Total }).ToArray()),
            ["total"] = Total,
            ["success"] = Success,
            ["advantage"] = new JsonArray(AdvantageReasons.Select(r => (JsonNode)r!).ToArray()),
            ["disadvantage"] = new JsonArray(DisadvantageReasons.Select(r => (JsonNode)r!).ToArray()),
        };
        if (Ability is { } a) o["ability"] = a.ToString().ToLowerInvariant();
        if (Skill is not null) o["skill"] = Skill;
        if (Target is int t) o["dc"] = t;
        if (AutoFail) o["auto_fail"] = true;
        if (AutoSuccess) o["auto_success"] = true;
        if (AutoReason is not null) o["auto_reason"] = AutoReason;
        if (Rerolled is not null) o["rerolled"] = Rerolled;
        return o;
    }
}

/// <summary>Collects everything that feeds a D20 Test before it is rolled.</summary>
public sealed class D20Test
{
    public string Kind = "check";
    public string Label = "";
    public Ability? Ability;
    public string? Skill;
    public int? Target;
    public readonly List<string> Adv = new();
    public readonly List<string> Dis = new();
    public readonly List<ModEntry> Mods = new();
    public readonly List<(string Label, string Dice)> Dice = new();
    public bool AutoFail;
    public bool AutoSuccess;
    public string? AutoReason;
    public bool UseInspiration;
    /// <summary>Natural 20 always succeeds / natural 1 always fails (attack rolls only).</summary>
    public bool NaturalExtremes;
    internal readonly List<(Creature Bearer, ActiveEffect Effect, Modifier Mod)> Consumables = new();

    public void AddMod(string label, int value) { if (value != 0) Mods.Add(new ModEntry(label, value)); }

    /// <summary>Applies every matching modifier of <paramref name="stat"/> borne by <paramref name="bearer"/>.</summary>
    public void Collect(Rulepack rules, Creature bearer, ModStat stat, RollInfo info, Func<SourcedModifier, bool>? filter = null)
    {
        foreach (var sm in Stats.Modifiers(rules, bearer))
        {
            var m = sm.Mod;
            if (m.Stat != stat || !Stats.Matches(bearer, m, info)) continue;
            if (filter is not null && !filter(sm)) continue;
            int v = Stats.ValueOf(bearer, m);
            if (v != 0) Mods.Add(new ModEntry(sm.Label, v));
            if (m.Dice is not null) Dice.Add((sm.Label, m.Penalty ? "-" + m.Dice : m.Dice));
            if (m.Adv == AdvantageState.Advantage) Adv.Add(sm.Label);
            else if (m.Adv == AdvantageState.Disadvantage) Dis.Add(sm.Label);
            if (m.Uses is not null && sm.Effect is not null) Consumables.Add((bearer, sm.Effect, m));
        }
    }
}

/// <summary>D20 Tests: ability checks and saving throws (attack rolls live in <see cref="Attacks"/> and share <see cref="Resolve"/>).</summary>
public static class Checks
{
    /// <summary>Rolls a prepared test: advantage/disadvantage cancel, Halfling Luck, Exhaustion, bonus dice, Heroic Inspiration; consumes single-use modifiers.</summary>
    public static D20Result Resolve(RulesContext ctx, Creature actor, D20Test t)
    {
        if (actor.Exhaustion > 0) t.AddMod("exhaustion", -2 * actor.Exhaustion);
        var mode = D20Roll.Combine(t.Adv.Count > 0, t.Dis.Count > 0);
        var result = new D20Result
        {
            Kind = t.Kind, ActorId = actor.Id, Label = t.Label, Ability = t.Ability, Skill = t.Skill, Target = t.Target,
            AdvantageReasons = t.Adv.Distinct().ToList(), DisadvantageReasons = t.Dis.Distinct().ToList(),
            Modifiers = t.Mods.ToList(), AutoFail = t.AutoFail, AutoSuccess = t.AutoSuccess && !t.AutoFail, AutoReason = t.AutoReason,
        };
        var roll = D20Roll.Roll(ctx.Rng, mode);
        // Halfling Luck: reroll a natural 1 and use the new roll (SRD 5.2.1 p.86).
        if (roll.Natural == 1 && actor.HasFeature("luck"))
        {
            roll = new D20Roll(ctx.Rng.Die(20), roll.Other, mode);
            result.Rerolled = "luck";
        }
        int flat = t.Mods.Sum(m => m.Value);
        foreach (var (label, dice) in t.Dice)
        {
            bool minus = dice.StartsWith('-');
            int rolled = DiceExpr.Parse(minus ? dice[1..] : dice).Roll(ctx.Rng).Total * (minus ? -1 : 1);
            result.BonusDice.Add(new BonusDie(label, dice, rolled));
            flat += rolled;
        }
        bool Passes(D20Roll r)
        {
            if (result.AutoFail) return false;
            if (result.AutoSuccess) return true;
            if (t.NaturalExtremes && r.Natural == 20) return true;
            if (t.NaturalExtremes && r.Natural == 1) return false;
            return t.Target is null || r.Natural + flat >= t.Target;
        }
        if (!Passes(roll) && t.UseInspiration && actor.HeroicInspiration && !result.AutoFail && t.Target is not null)
        {
            actor.HeroicInspiration = false;
            roll = new D20Roll(ctx.Rng.Die(20), roll.Natural, mode);
            result.Rerolled = "heroic_inspiration";
            ctx.Emit(new GameEvent(RuleEvents.InspirationChanged, $"{actor.Name} spends Heroic Inspiration to reroll.", actor.Id)
                .With("has", false).With("reason", "reroll"));
        }
        // Bardic Inspiration: the die is rolled when it can still turn the failure into a success (SRD 5.2.1 p.32).
        if (!Passes(roll) && !result.AutoFail && t.Target is int need && !(t.NaturalExtremes && roll.Natural == 1)
            && Inspiration.Held(actor) is { } held && need - roll.Natural - flat <= held.Sides)
        {
            int d = ctx.Rng.Die(held.Sides);
            result.BonusDice.Add(new BonusDie(Inspiration.Label, $"1d{held.Sides}", d));
            flat += d;
            Lifecycle.Remove(ctx, actor, held.Effect, "used");
        }
        result.Roll = roll;
        result.Total = roll.Natural + flat;
        result.Success = Passes(roll);
        foreach (var (bearer, effect, mod) in t.Consumables) Lifecycle.ConsumeUse(ctx, bearer, effect, mod);
        return result;
    }

    private static void ArmorPenalty(RulesContext ctx, Creature c, Ability ability, D20Test t)
    {
        if (ability is Ability.Str or Ability.Dex && Stats.ArmorWithoutTraining(ctx.Rules, c))
            t.Dis.Add("armor without training");
    }

    /// <summary>
    /// An ability check, optionally with a skill and/or tool (SRD 5.2.1 pp.6–9). Emits <see cref="RuleEvents.CheckRolled"/>.
    /// Pass <paramref name="dc"/> = null for a roll with no fixed DC (the total is compared by the caller).
    /// </summary>
    public static D20Result AbilityCheck(RulesContext ctx, Creature c, Ability ability, string? skill, int? dc, RollOptions? opts = null)
    {
        opts ??= new RollOptions();
        var rules = ctx.Rules;
        ability = Rage.CheckAbility(c, ability, skill);
        string skillName = skill is not null && rules.Skills.TryGetValue(skill, out var sd) ? sd.Name : "";
        var t = new D20Test
        {
            Kind = "check", Ability = ability, Skill = skill, Target = dc, UseInspiration = opts.UseInspiration,
            Label = opts.Label ?? (skill is null ? $"{ability} check" : $"{ability} ({skillName}) check"),
        };
        bool toolProf = opts.ToolId is not null && c.ToolProficiencies.Contains(opts.ToolId);
        var (_, parts) = Stats.CheckBonus(rules, c, ability, skill, toolProf);
        foreach (var p in parts) t.AddMod(p.Label, p.Value);
        if (toolProf && skill is not null && c.SkillProficiencies.Contains(skill)) t.Adv.Add("skill and tool proficiency");
        if (opts.Bonus != 0) t.AddMod(opts.BonusLabel ?? "circumstance", opts.Bonus);
        if (opts.Advantage) t.Adv.Add(opts.Reason ?? "circumstance");
        if (opts.Disadvantage) t.Dis.Add(opts.Reason ?? "circumstance");

        var info = new RollInfo { Ability = ability, Skill = skill, Sight = opts.Sight, Hearing = opts.Hearing, OtherId = opts.OtherId };
        t.Collect(rules, c, ModStat.Check, info);
        foreach (var (def, effect) in Stats.Conditions(rules, c))
        {
            var r = def.Rules;
            if (r.CheckDisadvantage)
            {
                if (r.OnlyWhileSourceVisible)
                {
                    var src = ctx.Find(effect?.SourceId);
                    if (src is not null && (src.Dead || !ctx.Field.HasLineOfSight(c.Pos, src.Pos))) continue;
                }
                t.Dis.Add(def.Name);
            }
            if (r.CannotSee && opts.Sight) { t.AutoFail = true; t.AutoReason = def.Name; }
            if (r.CannotHear && opts.Hearing) { t.AutoFail = true; t.AutoReason = def.Name; }
        }
        ArmorPenalty(ctx, c, ability, t);
        if (skill == "stealth" && c.Equipped.Armor is not null && rules.Armor.TryGetValue(c.Equipped.Armor, out var armor) && armor.StealthDisadvantage)
            t.Dis.Add(armor.Name);
        // Lightly Obscured (dim light without Darkvision, or darkness seen with Darkvision): Disadvantage on sight Perception (SRD 5.2.1 p.11).
        if (opts.Sight && skill == "perception" && opts.TargetPos is { } tp)
        {
            string light = Sight.LightAt(ctx, tp);
            int dv = Stats.Darkvision(rules, c);
            bool inDv = dv >= c.Pos.DistanceFeet(tp);
            if (light == "dark" && !inDv) { t.AutoFail = true; t.AutoReason = "darkness"; }
            else if ((light == "dim" && !inDv) || (light == "dark" && inDv)) t.Dis.Add("dim light");
            else if ((ctx.Map.TileOrVoid(tp).Flags & World.TileFlags.LightlyObscured) != 0) t.Dis.Add("lightly obscured");
        }
        if (opts.AutoSucceed) { t.AutoSuccess = true; t.AutoReason = opts.AutoSucceedReason; }

        var result = Resolve(ctx, c, t);
        // Tactical Mind (Fighter 2, SRD 5.2.1 p.48): add 1d10 to a failed check; Second Wind is spent only if that makes it succeed.
        if (!result.Success && opts.UseTacticalMind && !result.AutoFail && dc is not null && c.HasFeature("tactical_mind") && c.ResourceLeft("second_wind") > 0)
        {
            int d = ctx.Rng.Die(10);
            result.BonusDice.Add(new BonusDie("Tactical Mind", "1d10", d));
            result.Total += d;
            if (result.Total >= dc)
            {
                result.Success = true;
                Resources.Spend(ctx, c, "second_wind", 1);
            }
        }
        var ev = new GameEvent(RuleEvents.CheckRolled, $"{c.Name} rolls {t.Label}: {result.Total}" + (dc is null ? "." : $" vs DC {dc} — {(result.Success ? "success" : "failure")}."), c.Id)
        { Data = result.ToJson(), Public = !opts.Secret };
        ctx.Emit(ev);
        return result;
    }

    /// <summary>An ability check with a skill, using the skill's default ability.</summary>
    public static D20Result SkillCheck(RulesContext ctx, Creature c, string skill, int? dc, RollOptions? opts = null) =>
        AbilityCheck(ctx, c, ctx.Rules.Skill(skill).Ability, skill, dc, opts);

    /// <summary>A saving throw (SRD 5.2.1 p.7). Emits <see cref="RuleEvents.SaveRolled"/>.</summary>
    public static D20Result SavingThrow(RulesContext ctx, Creature c, Ability ability, int dc, RollOptions? opts = null)
    {
        opts ??= new RollOptions();
        var rules = ctx.Rules;
        var t = new D20Test { Kind = "save", Ability = ability, Target = dc, UseInspiration = opts.UseInspiration, Label = opts.Label ?? $"{ability} saving throw" };
        foreach (var p in Stats.SaveBonus(rules, c, ability).Parts) t.AddMod(p.Label, p.Value);
        if (opts.Bonus != 0) t.AddMod(opts.BonusLabel ?? "circumstance", opts.Bonus);
        if (opts.Advantage) t.Adv.Add(opts.Reason ?? "circumstance");
        if (opts.Disadvantage) t.Dis.Add(opts.Reason ?? "circumstance");
        t.Collect(rules, c, ModStat.Save, new RollInfo { Ability = ability, VsCondition = opts.VsCondition, OtherId = opts.OtherId });
        foreach (var (def, _) in Stats.Conditions(rules, c))
        {
            if (def.Rules.AutoFailSaves.Contains(ability)) { t.AutoFail = true; t.AutoReason = def.Name; }
            if (def.Rules.SaveDisadvantage.Contains(ability)) t.Dis.Add(def.Name);
        }
        if (c.Bloodied && c.HasFeature("bloodied_frenzy")) t.Adv.Add("Bloodied Frenzy");
        ArmorPenalty(ctx, c, ability, t);
        if (opts.AutoSucceed) { t.AutoSuccess = true; t.AutoReason = opts.AutoSucceedReason; }
        var result = Resolve(ctx, c, t);
        var ev = new GameEvent(RuleEvents.SaveRolled, $"{c.Name} rolls a {ability} save: {result.Total} vs DC {dc} — {(result.Success ? "success" : "failure")}.", c.Id)
        { Data = result.ToJson(), Public = !opts.Secret };
        if (opts.OtherId is not null) ev.Data["source_id"] = opts.OtherId;
        if (opts.Key is not null) ev.Data["key"] = opts.Key;
        ctx.Emit(ev);
        return result;
    }

    /// <summary>The DC for an improvised task from the rulepack's Typical DCs ladder ("very_easy".."nearly_impossible"); SRD 5.2.1 p.6.</summary>
    public static int ImprovisedDc(Rulepack rules, string difficulty)
    {
        var e = rules.Tables.DcLadder.Find(d => d.Id == difficulty);
        return e?.Dc ?? difficulty switch { "very_easy" => 5, "easy" => 10, "medium" => 15, "hard" => 20, "very_hard" => 25, "nearly_impossible" => 30, _ => 15 };
    }
}

/// <summary>Spending and restoring resource pools with events.</summary>
public static class Resources
{
    public static bool Spend(RulesContext ctx, Creature c, string id, int amount = 1)
    {
        if (!c.SpendResource(id, amount)) return false;
        Changed(ctx, c, id, -amount);
        return true;
    }

    public static void Restore(RulesContext ctx, Creature c, string id, int? amount = null)
    {
        if (!c.Resources.TryGetValue(id, out var r)) return;
        int before = r.Current;
        r.Current = amount is int a ? Math.Min(r.Max, r.Current + a) : r.Max;
        if (r.Current != before) Changed(ctx, c, id, r.Current - before);
    }

    private static void Changed(RulesContext ctx, Creature c, string id, int delta)
    {
        var r = c.Resources[id];
        ctx.Emit(new GameEvent(RuleEvents.ResourceChanged, $"{c.Name}: {id} {r.Current}/{r.Max}.", c.Id)
            .With("resource", id).With("current", r.Current).With("max", r.Max).With("delta", delta));
    }
}

/// <summary>The Bard's Bardic Inspiration (SRD 5.2.1 pp.31–32): a die given to somebody else, kept up to an hour for the test that needs it.</summary>
public static class Inspiration
{
    public const string Key = "bardic_inspiration";
    public const string Label = "Bardic Inspiration";

    /// <summary>The size of a Bard's die: d6, d8 from level 5, d10 from 10, d12 from 15.</summary>
    public static int Sides(RulesContext ctx, Creature bard) =>
        ctx.Rules.Features.TryGetValue(Key, out var f) ? f.ScaleAt("die", bard.Level, 6) : 6;

    public static (ActiveEffect Effect, int Sides)? Held(Creature c)
    {
        foreach (var e in c.Effects)
            foreach (var m in e.Modifiers)
                if (m.Stat == ModStat.Inspiration && DiceExpr.TryParse(m.Dice, out var d)) return (e, d.Sides);
        return null;
    }

    public static void Give(RulesContext ctx, Creature bard, Creature to)
    {
        var e = new ActiveEffect { Key = Key, Label = Label, SourceId = bard.Id };
        e.Modifiers.Add(new Modifier { Stat = ModStat.Inspiration, Dice = $"1d{Sides(ctx, bard)}", Label = Label });
        Lifecycle.SetDuration(ctx, e, DurationSpec.Hours(1), bard.Id, to.Id);
        Lifecycle.Add(ctx, to, e);
    }
}
