using System.Text.RegularExpressions;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;
using Dm.Core.Story;
using Dm.Core.Story.Drama;

namespace Dm.Core.Campaign;

/// <summary>Something a party member can do outside a fight with a spell or a class feature.</summary>
public sealed class PartyPower
{
    /// <summary>"spell" or "feature".</summary>
    public string Kind { get; set; } = "spell";
    /// <summary>Spell id, or feature action id.</summary>
    public string Id { get; set; } = "";
    /// <summary>The feature the action belongs to (features only).</summary>
    public string FeatureId { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"each": choose one of <see cref="Targets"/>; "all": all of them at once; "self"; "tell": say to the DM what it is for.</summary>
    public string Mode { get; set; } = "tell";
    public List<PowerTarget> Targets { get; set; } = new();
    /// <summary>Why it cannot be used now, or null.</summary>
    public string? Problem { get; set; }
    /// <summary>Can also be cast as a ritual: ten minutes longer, no slot.</summary>
    public bool Ritual { get; set; }
}

public sealed class PowerTarget
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Why it would do nothing for this one, or null.</summary>
    public string? Problem { get; set; }
}

/// <summary>Magic and class features between fights: the same slots, pools and dice as in combat.</summary>
public sealed partial class GameSession
{
    /// <summary>
    /// Casts a prepared spell on the party outside combat. A spell whose use is a matter for the story (Detect Magic, a
    /// Fire Bolt at a rope, anything aimed at someone else) comes back as <see cref="CommandOutcome.Escalate"/> and costs nothing yet.
    /// </summary>
    public CommandOutcome CastSpell(string casterId, string spellId, IReadOnlyList<string>? targetIds = null, bool ritual = false) => Run(outcome =>
    {
        if (RequireExploration() is { } why) return why;
        if (!IsPartyMember(casterId)) return "Only party members cast spells this way.";
        if (!Packs.Rules.Spells.TryGetValue(spellId, out var spell)) return $"Unknown spell '{spellId}'.";
        var caster = State.Creatures[casterId];
        var power = PowersOf(casterId).FirstOrDefault(p => p.Kind == "spell" && p.Id == spellId);
        if (power is null) return Lang == "es" ? $"{caster.Name} no puede lanzar {spell.Name} ahora." : $"{caster.Name} cannot cast {spell.Name} now.";
        if (power.Problem is not null && !(ritual && power.Ritual)) return power.Problem;
        if (power.Mode == "tell")
        {
            bool own = casterId == State.PlayerId;
            string how = ritual ? Lang == "es" ? " como ritual" : " as a ritual" : "";
            outcome.Escalate = Lang == "es" ? own ? $"Lanzo {spell.Name}{how}." : $"{caster.Name} lanza {spell.Name}{how}."
                : own ? $"I cast {spell.Name}{how}." : $"{caster.Name} casts {spell.Name}{how}.";
            return null;
        }
        var targets = targetIds is { Count: > 0 } ? targetIds.ToList() : power.Targets.Where(t => t.Problem is null).Select(t => t.Id).ToList();
        if (targets.Count == 0) return power.Targets.FirstOrDefault(t => t.Problem is not null)?.Problem ?? "Choose a target.";
        foreach (var id in targets)
            if (power.Targets.Find(t => t.Id == id) is not { } t) return "That target is not here.";
            else if (targets.Count == 1 && t.Problem is not null) return t.Problem;
        return CastCore(caster, spellId, targets, ritual, narrative: false);
    });

    /// <summary>Uses a class feature (Lay On Hands, Second Wind…) outside combat.</summary>
    public CommandOutcome UseFeature(string creatureId, string actionId, string? targetId = null) => Run(outcome =>
    {
        if (RequireExploration() is { } why) return why;
        if (!IsPartyMember(creatureId)) return "Only party members do this.";
        var c = State.Creatures[creatureId];
        if (PowersOf(creatureId).FirstOrDefault(p => p.Kind == "feature" && p.Id == actionId) is not { } power) return $"{c.Name} has no use for that outside a fight.";
        if (power.Problem is not null) return power.Problem;
        if (power.Mode == "tell")
        {
            outcome.Escalate = Lang == "es" ? $"Uso {power.Name}." : $"I use {power.Name}.";
            return null;
        }
        string? target = targetId ?? power.Targets.FirstOrDefault(t => t.Problem is null)?.Id;
        if (target is null) return power.Targets.FirstOrDefault()?.Problem ?? "Choose a target.";
        if (power.Targets.Find(t => t.Id == target) is not { } chosen) return "That target is not here.";
        return chosen.Problem ?? UseFeatureCore(c, actionId, power.Mode == "all" ? null : target);
    });

    /// <summary>What this party member can do with spells and features while nobody is fighting.</summary>
    public List<PartyPower> PowersOf(string creatureId) => PowersOf(creatureId, alsoForOthers: false);

    /// <summary>With <paramref name="alsoForOthers"/> (the DM's effects), also what helps only people outside the party: a lone Bard may inspire a friend in the scene.</summary>
    internal List<PartyPower> PowersOf(string creatureId, bool alsoForOthers)
    {
        var list = new List<PartyPower>();
        if (!State.Creatures.TryGetValue(creatureId, out var c) || !IsPartyMember(creatureId) || c.Dead) return list;
        if (State.Ended is not null || Ctx.Encounter is { Over: false }) return list;
        var rules = Packs.Rules;
        var party = State.Party.Where(m => m.LocationId == c.LocationId).ToList();
        bool es = Lang == "es";

        PowerTarget On(Creature m, string? problem) => new() { Id = m.Id, Name = m.Name, Problem = problem };
        string? Unhurt(Creature m) => m.Hp >= Stats.MaxHp(rules, m) ? es ? $"{m.Name} no tiene heridas." : $"{m.Name} is not hurt." : null;
        string? NotAiling(Creature m, IReadOnlyCollection<string> cures) =>
            cures.Any(k => Stats.Has(rules, m, k)) ? null : es ? $"{m.Name} no padece nada que esto cure." : $"{m.Name} suffers nothing this would cure.";

        foreach (var id in Stats.CastableSpells(c).Distinct())
        {
            if (!rules.Spells.TryGetValue(id, out var s) || s.CastingTime == "reaction" || s.AfterHit is not null) continue;
            var power = new PartyPower { Id = id, Name = s.Name, Ritual = s.Ritual };
            if (!Spellcasting.CanCastNow(Ctx, c, id, out var why)) power.Problem = why;
            var tg = s.Targeting;
            bool onlyHeals = s.Effects.Count > 0 && s.Effects.All(e => e.Type == EffectType.Heal);
            var cures = s.Effects.Count > 0 && s.Effects.All(e => e.Type == EffectType.RemoveCondition) ? s.Effects.Select(e => e.Condition!).ToHashSet() : null;
            if (tg.Kind == "self" && s.Effects.Count > 0 && s.Effects.All(e => e.Type != EffectType.Teleport))
            {
                power.Mode = "self";
                power.Targets.Add(On(c, null));
            }
            else if (tg.Kind == "creature" && tg.Filter is "ally" or "any" or "dead" or "other")
            {
                bool raise = tg.Filter == "dead", steady = s.Handler == "spare_the_dying";
                foreach (var m in party.Where(m => m.Dead == raise && (tg.Filter != "other" || m.Id != c.Id)))
                    power.Targets.Add(On(m, onlyHeals ? Unhurt(m) : cures is not null ? NotAiling(m, cures)
                        : steady && !Health.IsDying(m) ? es ? $"{m.Name} no se está muriendo." : $"{m.Name} is not dying." : null));
                if (power.Targets.Count == 0) continue;
                power.Mode = tg.Count > 1 ? "all" : "each";
                // A spell for three in a party of four goes to those who need it most.
                if (tg.Count > 1 && power.Targets.Count > tg.Count)
                    power.Targets = power.Targets.OrderBy(t => State.Creatures[t.Id] is var m && m.MaxHp > 0 ? (double)m.Hp / Stats.MaxHp(rules, m) : 1).ThenBy(t => t.Id, StringComparer.Ordinal).Take(tg.Count).ToList();
            }
            list.Add(power);
        }
        foreach (var (f, a) in CombatEngine.RestfulFeatures(Ctx, c))
        {
            var power = new PartyPower { Kind = "feature", Id = a.Id, FeatureId = f.Id, Name = a.Name };
            if (!Stats.CanAct(rules, c)) power.Problem = es ? $"{c.Name} no puede actuar." : $"{c.Name} cannot act.";
            else if (a.Resource is not null && c.ResourceLeft(a.Resource) < a.ResourceCost) power.Problem = es ? $"No quedan usos de {a.Name}." : $"No uses of {a.Name} left.";
            switch (a.Id)
            {
                case "divine_sense": break;   // what is sensed is for the DM to tell
                case "bardic_inspiration":
                    power.Mode = "each";
                    power.Targets.AddRange(party.Where(m => !m.Dead && m.Id != c.Id).Select(m => On(m, Inspiration.Held(m) is null ? null : es ? $"{m.Name} ya está inspirado." : $"{m.Name} is already inspired.")));
                    if (power.Targets.Count == 0 && !alsoForOthers) continue;
                    break;
                case "font_of_inspiration":
                    power.Mode = "self"; power.Targets.Add(On(c, null));
                    if (CombatEngine.FeatureProblem(Ctx, c, a) is { } empty) power.Problem = es ? "No hay ninguna inspiración que recuperar, o no quedan espacios de conjuro." : empty;
                    break;
                case "leave_shape":
                    if (c.Form is null) continue;
                    power.Mode = "self"; power.Targets.Add(On(c, null));
                    break;
                case var shape when shape.StartsWith("shape_", StringComparison.Ordinal) && a.Handler == WildShape.Key:
                    if (WildShape.Problem(rules, c, shape[6..]) is not null) continue;
                    power.Mode = "self"; power.Targets.Add(On(c, null));
                    break;
                case "slot_to_shape": case "shape_to_slot":
                case "slot_to_points": case "points_to_slot": case "magical_cunning":
                    power.Mode = "self"; power.Targets.Add(On(c, null));
                    if (CombatEngine.FeatureProblem(Ctx, c, a) is { } not) power.Problem = es ? "No hay nada gastado que recuperar así, o no alcanza para ello." : not;
                    break;
                case "second_wind": power.Mode = "self"; power.Targets.Add(On(c, Unhurt(c))); break;
                case "lay_on_hands_cure": power.Mode = "each"; power.Targets.AddRange(party.Where(m => !m.Dead).Select(m => On(m, NotAiling(m, new[] { "poisoned" })))); break;
                case "preserve_life":
                    power.Mode = "all";
                    power.Targets.AddRange(party.Where(m => !m.Dead).Select(m => On(m, m.Hp * 2 >= Stats.MaxHp(rules, m) ? es ? $"{m.Name} no está tan malherido." : $"{m.Name} is not that badly hurt." : null)));
                    break;
                default: power.Mode = "each"; power.Targets.AddRange(party.Where(m => !m.Dead).Select(m => On(m, Unhurt(m)))); break;
            }
            list.Add(power);
        }
        return list;
    }

    /// <summary>Casts outside combat for a command or a DM effect. Range within the party and to the willing does not matter. Returns the problem, or null.</summary>
    internal string? CastCore(Creature caster, string spellId, IReadOnlyList<string> targets, bool ritual, bool narrative)
    {
        var req = CastRequestFor(caster, spellId, targets, ritual, narrative);
        int dayBefore = WorldTime.Day(Ctx.WorldMinutes);
        long before = Ctx.WorldMinutes;
        var problems = Spellcasting.Cast(Ctx, req);
        if (problems.Count > 0) return problems[0];
        var spell = Packs.Rules.Spells[spellId];
        if (spell.CastingTime is "minute" or "ten_minutes") Lifecycle.AdvanceTime(Ctx, spell.CastingTime == "minute" ? 1 : 10);
        // Detect Magic and its kind change no number, but they last: the sheet and the DM can see that they are up.
        if (spell.Effects.Count == 0 && spell.Handler is null && spell.Duration.Unit is DurationUnit.Minutes or DurationUnit.Hours)
        {
            var lasting = new ActiveEffect
            {
                Key = spell.Id, Label = spell.Name, SourceId = caster.Id, ConcentrationGroup = spell.Concentration ? caster.Concentration?.GroupId : null,
                RoundsLeft = spell.Duration.Amount * (spell.Duration.Unit == DurationUnit.Hours ? 600 : 10),
            };
            Lifecycle.Add(Ctx, caster, lasting);
        }
        if (Ctx.WorldMinutes != before)
        {
            Story.Scene.WorldMinutes = Ctx.WorldMinutes;
            DayBoundary(dayBefore);
            CheckDeadlines();
        }
        TouchVisibility();
        return null;
    }

    internal CastRequest CastRequestFor(Creature caster, string spellId, IReadOnlyList<string> targets, bool ritual, bool narrative) =>
        new() { CasterId = caster.Id, SpellId = spellId, TargetIds = targets.ToList(), Ritual = ritual, Gathered = true, Narrative = narrative };

    internal string? UseFeatureCore(Creature actor, string actionId, string? targetId)
    {
        string? problem = CombatEngine.UseOutsideCombat(Ctx, actor, actionId, targetId);
        if (problem is null) TouchVisibility();
        return problem;
    }

    private static readonly Regex CastVerb = new(@"\b(cast|casts|casting|lanz\w*|conjur\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>"If he is hurt I cast…", "could I cast…?": the DM judges whether it comes to that.</summary>
    private static readonly Regex OnlyIf = new(@"\b(if|unless|could|would|should|si|a menos que|podr[ií]a)\b|\?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>A spell the text names. A one-word name (light, aid, sleep) counts only next to a verb of casting.</summary>
    internal IEnumerable<SpellDef> SpellsNamedIn(string text)
    {
        bool casting = CastVerb.IsMatch(text);
        var named = Packs.Rules.Spells.Values.Where(s => Named(s.Name) || Named(s.Id.Replace('_', ' '))).OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
        // "Mass Healing Word" also contains "Healing Word": the longer name is the one meant.
        return named.Where(s => !named.Any(o => o.Id != s.Id && o.Name.Contains(s.Name, StringComparison.OrdinalIgnoreCase)));

        bool Named(string name) => name.Length > 0 && (casting || name.Contains(' '))
            && Regex.IsMatch(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>The spell the player says the protagonist casts, when the protagonist can cast it now.</summary>
    internal SpellDef? CastDeclared(string text) =>
        CastVerb.IsMatch(text) && !OnlyIf.IsMatch(text) ? SpellsNamedIn(text).FirstOrDefault(s => Spellcasting.CanCastNow(Ctx, State.Creatures[State.PlayerId], s.Id, out _)) : null;

    /// <summary>For the DM's prompt: which of the spells and features the player names are really there, and what is left to pay for them.</summary>
    public string PowerNotesFor(string text)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var s in SpellsNamedIn(text))
        {
            var able = State.Party.Where(m => !m.IsDown && Spellcasting.CanCastNow(Ctx, m, s.Id, out _)).ToList();
            var ritual = s.Ritual ? State.Party.Where(m => !m.IsDown && Spellcasting.Validate(Ctx, CastRequestFor(m, s.Id, Array.Empty<string>(), true, true), out _).Count == 0).ToList() : new List<Creature>();
            if (able.Count > 0) sb.Append($"(engine: {string.Join(", ", able.Select(m => $"{m.Name} [{m.Id}]"))} can cast {s.Name} [{s.Id}] now; if it is cast this turn, use the cast_spell effect{(ritual.Count > 0 ? " (ritual true: ten minutes, no slot)" : "")})\n");
            else if (ritual.Count > 0) sb.Append($"(engine: {ritual[0].Name} [{ritual[0].Id}] can cast {s.Name} [{s.Id}] only as a ritual: cast_spell with ritual true, ten minutes)\n");
            else
            {
                var knower = State.Party.FirstOrDefault(m => Stats.CastableSpells(m).Contains(s.Id));
                string why = "";
                if (knower is not null) { Spellcasting.CanCastNow(Ctx, knower, s.Id, out var w); why = w ?? ""; }
                sb.Append(knower is null ? $"(engine: nobody in the party can cast {s.Name}; the attempt does nothing magical)\n" : $"(engine: {s.Name} cannot be cast now: {why})\n");
            }
        }
        foreach (var m in State.Party)
            if (WildShape.Named(text, m) is { } shape && CombatEngine.RestfulFeatures(Ctx, m).FirstOrDefault(x => x.Action.Id == shape).Action is { } change)
            {
                string? not = CombatEngine.FeatureProblem(Ctx, m, change) ?? (change.Resource is { } pool && m.ResourceLeft(pool) < 1 ? "no use of Wild Shape is left" : null);
                sb.Append(not is null ? $"(engine: {m.Name} [{m.Id}] can do this now: {change.Name}; if they do, use the use_feature effect with feature_id {change.Id})\n" : $"(engine: {m.Name} cannot change that way now: {not})\n");
            }
        foreach (var m in State.Party)
            foreach (var (_, a) in CombatEngine.RestfulFeatures(Ctx, m))
                if (text.Contains(a.Name, StringComparison.OrdinalIgnoreCase))
                    sb.Append(a.Resource is null || m.ResourceLeft(a.Resource) >= a.ResourceCost
                        ? $"(engine: {m.Name} [{m.Id}] can use {a.Name} [{a.Id}] now; if it is used this turn, use the use_feature effect)\n"
                        : $"(engine: {m.Name} has no use of {a.Name} left)\n");
        return sb.ToString();
    }
}
