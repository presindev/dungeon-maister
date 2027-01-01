using System.Text.Json.Serialization;
using Dm.Core.Common;
using Dm.Core.Rules.Data;

namespace Dm.Core.Rules.Combat;

/// <summary>A simple readied response (SRD 5.2.1 Ready action, simplified to attacks): attack the first enemy that enters reach/range.</summary>
public sealed class ReadiedAction
{
    /// <summary>"attack".</summary>
    public string Kind { get; set; } = "attack";
    public string? WeaponId { get; set; }
    public string? ActionId { get; set; }
    /// <summary>Only this creature triggers it (null = any enemy).</summary>
    public string? TargetId { get; set; }
}

/// <summary>One creature's seat in the initiative order.</summary>
public sealed class Combatant
{
    public string CreatureId { get; set; } = "";
    public int Initiative { get; set; }
    /// <summary>Tie-breaker: Dexterity score.</summary>
    public int Dex { get; set; }
    /// <summary>Side key. Creatures on different sides are enemies; "neutral" is nobody's enemy.</summary>
    public string Side { get; set; } = "enemies";
    public bool Surprised { get; set; }
    public bool Fled { get; set; }
    public bool Surrendered { get; set; }
    /// <summary>A bystander the party fell upon: there is nothing to learn from beating them, and no experience in it.</summary>
    public bool Bystander { get; set; }
    /// <summary>Has attacked in this fight: whoever strikes or shoots gives away where they are (SRD 5.2.1, Hide), seen or not.</summary>
    public bool GaveItselfAway { get; set; }
    /// <summary>The reaction has been used since the start of this creature's last turn.</summary>
    public bool ReactionUsed { get; set; }
    /// <summary>Turn counter value when Sneak Attack was last used (once per turn, on anyone's turn).</summary>
    public long SneakAttackTurn { get; set; } = -1;
    /// <summary>Turn counter value when Colossus Slayer was last used (once per turn).</summary>
    public long ColossusTurn { get; set; } = -1;
    public ReadiedAction? Readied { get; set; }
    /// <summary>Per-encounter AI hint set by the DM; overrides the creature's own <see cref="Creature.Tactics"/> mode when not empty.</summary>
    public string Tactics { get; set; } = "";
}

/// <summary>What the active creature has spent this turn.</summary>
public sealed class TurnState
{
    public string ActorId { get; set; } = "";
    public bool ActionUsed { get; set; }
    public bool BonusUsed { get; set; }
    public int MovementUsedFt { get; set; }
    /// <summary>Extra movement gained this turn (Dash).</summary>
    public int ExtraMovementFt { get; set; }
    /// <summary>Attacks still available from an Attack action already begun (Extra Attack).</summary>
    public int AttacksLeft { get; set; }
    public bool AttackActionTaken { get; set; }
    /// <summary>Light weapon ids used with the Attack action this turn (enables the Light extra attack with a different one).</summary>
    public List<string> LightWeaponsUsed { get; set; } = new();
    /// <summary>The Light property's extra attack has been made this turn (as a Bonus Action or via Nick).</summary>
    public bool LightExtraAttackUsed { get; set; }
    /// <summary>A Nick extra attack is available as part of the Attack action.</summary>
    public bool NickUsed { get; set; }
    public bool Disengaged { get; set; }
    public bool ObjectInteractionUsed { get; set; }
    /// <summary>A spell slot has been expended this turn (only one per turn, SRD 5.2.1 p.105).</summary>
    public bool SpellSlotSpent { get; set; }
    /// <summary>A Goliath's boon on a hit has been spent this turn.</summary>
    public bool GiantUsed { get; set; }
    /// <summary>The Metamagic option made ready for the next spell (see <see cref="Metamagic"/>).</summary>
    public string? Metamagic { get; set; }
    public bool CleaveUsed { get; set; }
    public bool SavageAttackerUsed { get; set; }
    public bool ActionSurgeUsed { get; set; }
    /// <summary>Additional actions banked by Action Surge when it is used before the normal action.</summary>
    public int ExtraActions { get; set; }
    /// <summary>A Magic action has been taken this turn (Action Surge cannot grant a second one).</summary>
    public bool MagicActionTaken { get; set; }
    /// <summary>A Loading weapon has been fired with the current action.</summary>
    public bool LoadingFired { get; set; }
    /// <summary>Speed is 0 until the end of the turn (Steady Aim).</summary>
    public bool SpeedLocked { get; set; }
    /// <summary>Remaining steps of a Multiattack in progress.</summary>
    public List<MultiattackStep> Multiattack { get; set; } = new();
    /// <summary>An attack roll has been made this turn (Reckless Attack must be declared before the first).</summary>
    public bool AttackRolled { get; set; }
    /// <summary>The creature last hit with a weapon or Unarmed Strike this turn, for spells cast right after a hit.</summary>
    public string? LastHitId { get; set; }
    /// <summary>The creature last hit this turn with an Unarmed Strike or a Monk weapon (Stunning Strike).</summary>
    public string? LastHitMonkId { get; set; }
    /// <summary>Stunning Strike has been tried this turn.</summary>
    public bool StunTried { get; set; }
    public bool LastHitMelee { get; set; }
    public bool LastHitWeapon { get; set; }
    public bool LastHitCrit { get; set; }
    /// <summary>Frenzy (Berserker 3) has been dealt this turn.</summary>
    public bool FrenzyUsed { get; set; }
    /// <summary>Commands executed this turn (guards against runaway AI loops).</summary>
    public int Commands { get; set; }
}

public sealed class EncounterSettings
{
    /// <summary>Player-controlled creatures take Opportunity Attacks automatically (per-encounter toggle).</summary>
    public bool AutoOpportunityAttacks { get; set; } = true;
    /// <summary>Player-controlled creatures use Shield / Uncanny Dodge automatically when useful instead of being asked.</summary>
    public bool AutoReactions { get; set; }
    /// <summary>Hard stop: the encounter ends as a stalemate after this many rounds.</summary>
    public int MaxRounds { get; set; } = 200;
    /// <summary>A fight in which nobody moves, strikes or casts for this many whole rounds is over: nobody can or will reach anybody.</summary>
    public const int StillRounds = 3;
    /// <summary>Award XP for defeated enemies to the surviving party when the encounter ends.</summary>
    public bool AwardXp { get; set; } = true;
}

/// <summary>A reaction decision waiting for a player (Shield, Uncanny Dodge). Answer with a <c>reaction</c> command.</summary>
public sealed class PendingReaction
{
    public string DeciderId { get; set; } = "";
    /// <summary>"shield", "uncanny_dodge".</summary>
    public List<string> Options { get; set; } = new();
    /// <summary>The attack has already landed: the reaction answers it (Hellish Rebuke).</summary>
    public bool Landed { get; set; }
    /// <summary>The attack that hit, already rolled, waiting to be finished.</summary>
    public AttackRequest Attack { get; set; } = new();
}

/// <summary>Movement interrupted by a pending reaction; resumed after the decision.</summary>
public sealed class PendingMove
{
    public string ActorId { get; set; } = "";
    public List<GridPos> Remaining { get; set; } = new();
    public bool Free { get; set; }
}

/// <summary>The serialisable state of one combat.</summary>
public sealed class Encounter
{
    public string Id { get; set; } = "encounter";
    /// <summary>In initiative order.</summary>
    public List<Combatant> Combatants { get; set; } = new();
    public int Round { get; set; } = 1;
    /// <summary>The last round in which anybody moved, struck or cast.</summary>
    public int LastStirRound { get; set; }
    public int ActiveIndex { get; set; }
    public TurnState Turn { get; set; } = new();
    /// <summary>Increments every turn; used for once-per-turn trackers.</summary>
    public long TurnCounter { get; set; }
    public EncounterSettings Settings { get; set; } = new();
    public PendingReaction? Pending { get; set; }
    public PendingMove? PendingMove { get; set; }
    /// <summary>Attack rolls queued by the current command, resolved in order.</summary>
    public List<AttackRequest> AttackQueue { get; set; } = new();
    public bool Over { get; set; }
    /// <summary>"victory" (party side won), "defeat", "stalemate", "ended".</summary>
    public string? Outcome { get; set; }
    public string? WinningSide { get; set; }
    /// <summary>Total XP of defeated enemies awarded at the end.</summary>
    public int XpAwarded { get; set; }

    [JsonIgnore] public string? ActiveId => Combatants.Count == 0 || Over ? null : Combatants[Math.Clamp(ActiveIndex, 0, Combatants.Count - 1)].CreatureId;

    public Combatant? Find(string? creatureId) => creatureId is null ? null : Combatants.Find(c => c.CreatureId == creatureId);

    public bool AreEnemies(string a, string b)
    {
        var ca = Find(a); var cb = Find(b);
        if (ca is null || cb is null) return false;
        return ca.Side != cb.Side && ca.Side != "neutral" && cb.Side != "neutral";
    }

    public bool AreAllies(string a, string b)
    {
        var ca = Find(a); var cb = Find(b);
        return ca is not null && cb is not null && ca.Side == cb.Side;
    }
}

/// <summary>Who is on whose side, inside or outside an encounter.</summary>
public static class Sides
{
    public const string Party = "party";
    public const string Enemies = "enemies";
    public const string Neutral = "neutral";

    /// <summary>Default side of a creature: PCs, companions and Friendly creatures → "party"; a faction id if set; Hostile → "enemies"; otherwise "neutral".</summary>
    public static string Of(Creature c)
    {
        if (c.Kind is CreatureKind.Pc or CreatureKind.Companion) return Party;
        if (!string.IsNullOrEmpty(c.FactionId)) return c.FactionId!;
        return c.Attitude switch { Attitude.Hostile => Enemies, Attitude.Friendly => Party, _ => Neutral };
    }

    public static string SideOf(RulesContext ctx, Creature c) => ctx.Encounter?.Find(c.Id)?.Side ?? Of(c);

    public static bool AreEnemies(RulesContext ctx, Creature a, Creature b)
    {
        if (a.Id == b.Id) return false;
        string sa = SideOf(ctx, a), sb = SideOf(ctx, b);
        return sa != sb && sa != Neutral && sb != Neutral;
    }

    public static bool AreAllies(RulesContext ctx, Creature a, Creature b) => a.Id == b.Id || SideOf(ctx, a) == SideOf(ctx, b);

    /// <summary>Is the creature still an active participant (alive, not fled, not surrendered)?</summary>
    public static bool InFight(RulesContext ctx, Creature c)
    {
        if (c.Dead) return false;
        var cb = ctx.Encounter?.Find(c.Id);
        return cb is null || (!cb.Fled && !cb.Surrendered);
    }

    public static IEnumerable<Creature> EnemiesOf(RulesContext ctx, Creature c) =>
        Participants(ctx).Where(o => InFight(ctx, o) && AreEnemies(ctx, c, o));

    public static IEnumerable<Creature> AlliesOf(RulesContext ctx, Creature c, bool includeSelf = false) =>
        Participants(ctx).Where(o => !o.Dead && (includeSelf || o.Id != c.Id) && AreAllies(ctx, c, o) && !(ctx.Encounter?.Find(o.Id)?.Fled ?? false));

    /// <summary>Creatures in the encounter (or everyone present when there is none), in stable id order.</summary>
    public static IEnumerable<Creature> Participants(RulesContext ctx)
    {
        if (ctx.Encounter is { } enc)
            return enc.Combatants.Select(cb => ctx.Find(cb.CreatureId)).Where(c => c is not null).Select(c => c!).OrderBy(c => c.Id, StringComparer.Ordinal);
        return ctx.Present();
    }
}
