using System.Text.RegularExpressions;
using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

/// <summary>What a shape-shifter was before taking a beast's body, kept so that it can be given back.</summary>
public sealed class ShapedForm
{
    /// <summary>The beast's stat block.</summary>
    public string TemplateId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Str { get; set; }
    public int Dex { get; set; }
    public int Con { get; set; }
    public int Speed { get; set; }
    public Dictionary<string, int> Speeds { get; set; } = new();
    public Dictionary<string, int> Senses { get; set; } = new();
    public Size Size { get; set; } = Size.Medium;
    public EquippedItems Equipped { get; set; } = new();
    /// <summary>Traits that came with the beast's body and leave with it.</summary>
    public List<string> Traits { get; set; } = new();
}

/// <summary>
/// The Druid's Wild Shape (SRD 5.2.1 pp.42–43): the beast's body — Strength, Dexterity, Constitution, Armor Class, speed,
/// senses, attacks — with the druid's own hit points, mind, proficiencies and concentration. Equipment melds into the form.
/// </summary>
public static class WildShape
{
    public const string Key = "wild_shape", Resurgence = "wild_resurgence";

    public static bool Active(Creature c) => c.Form is not null;

    /// <summary>Why this druid cannot take that shape; null when they can.</summary>
    public static string? Problem(Rulepack rules, Creature c, string beast)
    {
        if (!rules.Monsters.TryGetValue(beast, out var m) || m.Type != "beast") return "There is no such beast.";
        if (c.Form?.TemplateId == beast) return $"{c.Name} already has that shape.";
        double limit = c.Level >= 8 ? 1 : c.Level >= 4 ? 0.5 : 0.25;
        if (MonsterDef.CrValue(m.Cr) > limit) return $"{m.Name} is beyond a level {c.Level} druid.";
        return m.Speeds.ContainsKey("fly") && c.Level < 8 ? "Flying shapes come at level 8." : null;
    }

    public static void Take(RulesContext ctx, Creature c, string beast)
    {
        if (c.Form is not null) Leave(ctx, c, "new_shape");
        var m = ctx.Rules.Monster(beast);
        var own = ctx.Rules.Skills.Values.ToDictionary(s => s.Id, s => Stats.CheckBonus(ctx.Rules, c, s.Ability, s.Id).Total);
        c.Form = new ShapedForm
        {
            TemplateId = m.Id, Name = m.Name, Str = c.Abilities.Str, Dex = c.Abilities.Dex, Con = c.Abilities.Con, Speed = c.Speed,
            Speeds = c.Speeds, Senses = c.Senses, Size = c.Size, Equipped = c.Equipped,
            Traits = m.Traits.Select(t => t.Id).Where(t => !c.Features.Contains(t)).ToList(),
        };
        c.Abilities.Str = m.Abilities.Str; c.Abilities.Dex = m.Abilities.Dex; c.Abilities.Con = m.Abilities.Con;
        c.Speed = m.Speed; c.Speeds = new Dictionary<string, int>(m.Speeds); c.Senses = new Dictionary<string, int>(m.Senses);
        c.Size = m.Size; c.Equipped = new EquippedItems(); c.FixedAc = m.Ac;
        c.Features.AddRange(c.Form.Traits);
        c.Actions = Json.Clone(m.Actions); c.BonusActions = Json.Clone(m.BonusActions); c.Reactions = Json.Clone(m.Reactions);
        // The better of the druid's own training in this body and what is printed for the beast.
        foreach (var (skill, bonus) in m.Skills)
            if (ctx.Rules.Skills.TryGetValue(skill, out var sd) && bonus > Stats.CheckBonus(ctx.Rules, c, sd.Ability, skill).Total) c.SkillBonusOverrides[skill] = bonus;
        foreach (var (save, bonus) in m.Saves)
            if (Enum.TryParse<Ability>(save, true, out var a) && bonus > Stats.SaveBonus(ctx.Rules, c, a).Total) c.SaveBonusOverrides[save] = bonus;
        var e = new ActiveEffect { Key = Key, Label = $"Wild Shape: {m.Name}", SourceId = c.Id };
        Lifecycle.SetDuration(ctx, e, DurationSpec.Hours(Math.Max(1, c.Level / 2)), c.Id, c.Id);
        Lifecycle.Add(ctx, c, e);
        ctx.Emit(new GameEvent(RuleEvents.ShapeChanged, $"{c.Name} takes the shape of a {m.Name.ToLowerInvariant()}.", c.Id).With("form", m.Id).With("name", m.Name).With("state", "taken"));
        Health.GrantTempHp(ctx, c, c.Level, Key);
        Lifecycle.CheckGrapples(ctx);
    }

    /// <summary>Back to their own body. The effect that kept the shape goes with it.</summary>
    public static void Leave(RulesContext ctx, Creature c, string reason)
    {
        if (c.Effects.Find(e => e.Key == Key) is { } held) { Lifecycle.Remove(ctx, c, held, reason); return; }   // comes back here through Restored
        Restored(ctx, c, reason);
    }

    /// <summary>The effect is gone, whatever ended it: the body follows.</summary>
    internal static void Restored(RulesContext ctx, Creature c, string reason)
    {
        if (c.Form is not { } was) return;
        GiveBack(c);
        ctx.Emit(new GameEvent(RuleEvents.ShapeChanged, $"{c.Name} is themself again.", c.Id).With("form", was.TemplateId).With("name", was.Name).With("state", "left").With("reason", reason));
        if (ctx.Encounter is { Over: false } enc && enc.Turn.ActorId == c.Id) enc.Turn.Multiattack.Clear();   // those were the beast's
    }

    public static void GiveBack(Creature c)
    {
        if (c.Form is not { } was) return;
        c.Form = null;
        c.Abilities.Str = was.Str; c.Abilities.Dex = was.Dex; c.Abilities.Con = was.Con;
        c.Speed = was.Speed; c.Speeds = was.Speeds; c.Senses = was.Senses; c.Size = was.Size; c.Equipped = was.Equipped; c.FixedAc = null;
        c.Features.RemoveAll(was.Traits.Contains);
        c.Actions.Clear(); c.BonusActions.Clear(); c.Reactions.Clear();
        c.SkillBonusOverrides.Clear(); c.SaveBonusOverrides.Clear();
        c.Effects.RemoveAll(e => e.Key == Key);
        // What was given away meanwhile is no longer worn.
        string? Still(string? item) => item is not null && c.ItemCount(item) > 0 ? item : null;
        c.Equipped.Armor = Still(was.Equipped.Armor); c.Equipped.Shield = Still(was.Equipped.Shield);
        c.Equipped.MainHand = Still(was.Equipped.MainHand); c.Equipped.OffHand = Still(was.Equipped.OffHand);
    }

    /// <summary>What a beast's body cannot do in a fight.</summary>
    internal static string? Barred(Creature c, Combat.CombatCommand cmd) => c.Form is not { } f ? null : cmd.Type switch
    {
        Combat.CommandType.Equip or Combat.CommandType.Utilize => $"{c.Name} has no hands in the shape of a {f.Name.ToLowerInvariant()}.",
        Combat.CommandType.Attack when cmd.ActionId is null => $"{c.Name} fights with the {f.Name.ToLowerInvariant()}'s own weapons.",
        _ => null,
    };

    /// <summary>The shape a companion takes in a fight: the strongest, or the wolf when it hunts in company.</summary>
    internal static FeatureAction? Fighting(RulesContext ctx, Creature c, bool company)
    {
        if (!ctx.Rules.Features.TryGetValue(Key, out var f)) return null;
        var open = f.Actions.Where(a => a.Handler == Key && Problem(ctx.Rules, c, a.Id[6..]) is null).ToList();
        return open.Find(a => a.Id == "shape_black_bear") ?? open.Find(a => a.Id == (company ? "shape_wolf" : "shape_giant_wolf_spider")) ?? open.FirstOrDefault();
    }

    private static readonly Regex Turning = new(@"\b(turn|turns|turning|becom\w*|shift\w*|chang\w*|transform\w*|shape|form|take|convierto|transformo|vuelvo|forma|cambio|adopto)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex Back = new(@"\b(own (shape|form|body)|human again|myself again|turn back|chang\w* back|shift back|mi (propia )?forma|vuelvo a ser)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly (string Beast, string Words)[] Names =
    {
        ("wolf", "wolf|lob[oa]"), ("giant_wolf_spider", "spider|araña"), ("boar", "boar|jabal[ií]"), ("rat", "rat|mouse|rata|ratón"), ("black_bear", "bear|os[oa]"), ("crocodile", "crocodile|cocodrilo"),
    };

    /// <summary>The change of shape a player's words ask for ("I turn into a wolf"): the id of the feature action, or null.</summary>
    public static string? Named(string text, Creature c)
    {
        if (!c.HasFeature(Key)) return null;
        if (c.Form is not null && Back.IsMatch(text)) return "leave_shape";
        if (!Turning.IsMatch(text)) return null;
        // "wolf spider" is the spider
        foreach (var (beast, words) in Names.OrderBy(n => n.Beast == "giant_wolf_spider" ? 0 : 1))
            if (Regex.IsMatch(text, $@"\b({words})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return "shape_" + beast;
        return null;
    }
}
