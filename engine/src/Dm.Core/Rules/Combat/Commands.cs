using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules.Combat;

public enum CommandType
{
    /// <summary>Move along <see cref="CombatCommand.Path"/>. Option "stand" (empty path) only stands up; "crawl" stays Prone.</summary>
    Move,
    /// <summary>One attack: weapon (<c>WeaponId</c>), unarmed (no ids; Option "damage"|"grapple"|"shove_push"|"shove_prone"), or a monster action (<c>ActionId</c>, incl. Multiattack).</summary>
    Attack,
    Dash, Disengage, Dodge,
    /// <summary>Help: enemy <c>TargetId</c> within 5 ft (attack help) or ally <c>TargetId</c> + <c>Skill</c> (check help).</summary>
    Help,
    Hide,
    /// <summary>Wisdom check with <c>Skill</c> (default perception) against <c>Dc</c>; Perception also finds hidden enemies.</summary>
    Search,
    /// <summary>Intelligence check with <c>Skill</c> against <c>Dc</c>.</summary>
    Study,
    /// <summary>Influence <c>TargetId</c> with <c>Skill</c>; Option = the DM's stance "willing"|"unwilling"|"hesitant".</summary>
    Influence,
    /// <summary>Use <c>ItemId</c> (on <c>TargetId</c>), or interact with the map object <c>TargetId</c> (Option "open"|"close").</summary>
    Utilize,
    /// <summary>Cast <c>SpellId</c> at <c>SlotLevel</c> on <c>TargetIds</c>/<c>Point</c>.</summary>
    Magic,
    /// <summary>Ready an attack (<c>WeaponId</c>/<c>ActionId</c>) against the first enemy (or <c>TargetId</c>) that comes into reach/range.</summary>
    Ready,
    /// <summary>Use the feature action <c>ActionId</c> of <c>FeatureId</c>.</summary>
    UseFeature,
    /// <summary>Use a monster's non-attack action/bonus action <c>ActionId</c> (special ability, spell, options).</summary>
    UseAction,
    /// <summary>Move a summon (Spiritual Weapon) next to <c>TargetId</c> and attack with it.</summary>
    SummonAttack,
    /// <summary>Try to escape a grapple (action; Athletics or Acrobatics against the escape DC).</summary>
    Escape,
    /// <summary>First aid: DC 10 Wisdom (Medicine) to stabilise a dying creature within 5 ft.</summary>
    Stabilize,
    /// <summary>Change equipment: <c>ItemId</c> into Option slot "main_hand"|"off_hand"|"shield"; null ItemId empties the slot.</summary>
    Equip,
    /// <summary>A DM-adjudicated stunt: <c>Cost</c>, optional <c>Check</c>, <c>Effects</c> on <c>TargetIds</c> or <c>Area</c> at <c>Point</c>.</summary>
    Improvised,
    /// <summary>Answer a pending reaction: Option = the chosen option, or null/"decline".</summary>
    Reaction,
    /// <summary>Leave the fight (legal at a map edge/exit or with no enemy in sight within 60 ft).</summary>
    Flee,
    Surrender,
    EndTurn,
}

/// <summary>A check the actor must pass for an improvised action's effects to happen.</summary>
public sealed class ImprovisedCheck
{
    public Ability Ability { get; set; }
    public string? Skill { get; set; }
    public int Dc { get; set; } = 15;
}

/// <summary>One command for the combat engine. A flat record: each <see cref="CommandType"/> documents which fields it reads.</summary>
public sealed class CombatCommand
{
    public CommandType Type { get; set; }
    public string ActorId { get; set; } = "";
    public string? TargetId { get; set; }
    public List<string> TargetIds { get; set; } = new();
    public List<GridPos> Path { get; set; } = new();
    public GridPos? Point { get; set; }
    public string? WeaponId { get; set; }
    public string? ActionId { get; set; }
    public string? SpellId { get; set; }
    public int? SlotLevel { get; set; }
    /// <summary>Magic: the Metamagic option to shape it with; null = the one made ready this turn, if any.</summary>
    public string? Metamagic { get; set; }
    public string? ItemId { get; set; }
    public string? FeatureId { get; set; }
    public string? Option { get; set; }
    public string? Skill { get; set; }
    public int? Dc { get; set; }
    /// <summary>Take a standard action as a Bonus Action (Cunning Action, Nimble Escape, Fast Hands).</summary>
    public bool Bonus { get; set; }
    /// <summary>Improvised: "action", "bonus" or "free".</summary>
    public string Cost { get; set; } = "action";
    public List<Effect> Effects { get; set; } = new();
    public AreaSpec? Area { get; set; }
    public ImprovisedCheck? Check { get; set; }
    public string? Label { get; set; }
    public bool UseInspiration { get; set; }
    /// <summary>Melee attack: knock out instead of killing.</summary>
    public bool KnockOut { get; set; }
    /// <summary>Attack: Cunning Strike option ("poison"|"trip"|"withdraw").</summary>
    public string? CunningStrike { get; set; }

    public static CombatCommand EndTurn(string actorId) => new() { Type = CommandType.EndTurn, ActorId = actorId };
    public static CombatCommand Move(string actorId, IEnumerable<GridPos> path) => new() { Type = CommandType.Move, ActorId = actorId, Path = path.ToList() };
    public static CombatCommand AttackWith(string actorId, string targetId, string? weaponId) => new() { Type = CommandType.Attack, ActorId = actorId, TargetId = targetId, WeaponId = weaponId };
    public static CombatCommand MonsterAttack(string actorId, string targetId, string actionId) => new() { Type = CommandType.Attack, ActorId = actorId, TargetId = targetId, ActionId = actionId };
    public static CombatCommand Cast(string actorId, string spellId, IEnumerable<string>? targetIds = null, GridPos? point = null, int? slotLevel = null) =>
        new() { Type = CommandType.Magic, ActorId = actorId, SpellId = spellId, TargetIds = targetIds?.ToList() ?? new(), Point = point, SlotLevel = slotLevel };
    public static CombatCommand Simple(CommandType type, string actorId, string? targetId = null, bool bonus = false) =>
        new() { Type = type, ActorId = actorId, TargetId = targetId, Bonus = bonus };
}

public sealed class CommandResult
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    /// <summary>Events emitted by this command, in order (also appended to <see cref="RulesContext.Events"/>).</summary>
    public List<GameEvent> Events { get; set; } = new();
    /// <summary>True when the engine now waits for a <see cref="CommandType.Reaction"/> answer (see <see cref="Encounter.Pending"/>).</summary>
    public bool AwaitingReaction { get; set; }
    /// <summary>True when this command ended the encounter.</summary>
    public bool EncounterOver { get; set; }

    public static CommandResult Fail(string error) => new() { Ok = false, Error = error };
}

/// <summary>One thing the active creature may legally do now, for UIs and AIs to enumerate. Fill in the open fields (target, path, point) to make a command.</summary>
public sealed class LegalAction
{
    public CommandType Type { get; set; }
    public string Label { get; set; } = "";
    /// <summary>"action", "bonus", "free", "movement", "reaction" or "attack" (one attack of an Attack action/Multiattack already begun).</summary>
    public string Cost { get; set; } = "action";
    public string? WeaponId { get; set; }
    public string? ActionId { get; set; }
    public string? SpellId { get; set; }
    public string? ItemId { get; set; }
    public string? FeatureId { get; set; }
    public string? Option { get; set; }
    public bool Bonus { get; set; }
    /// <summary>Creatures that are valid targets right now (empty when the action needs none or a point).</summary>
    public List<string> TargetIds { get; set; } = new();
    /// <summary>Maximum number of targets to choose (spells).</summary>
    public int MaxTargets { get; set; } = 1;
    public int RangeFt { get; set; }
    public bool NeedsPoint { get; set; }
    public AreaSpec? Area { get; set; }
    /// <summary>Slot levels the spell can be cast with (empty for cantrips / free casts).</summary>
    public List<int> SlotLevels { get; set; } = new();
    /// <summary>For Move: feet of movement left.</summary>
    public int MovementFt { get; set; }

    /// <summary>A command pre-filled from this action; set the target/path/point as needed.</summary>
    public CombatCommand ToCommand(string actorId, string? targetId = null) => new()
    {
        Type = Type, ActorId = actorId, TargetId = targetId, WeaponId = WeaponId, ActionId = ActionId, SpellId = SpellId,
        ItemId = ItemId, FeatureId = FeatureId, Option = Option, Bonus = Bonus,
        TargetIds = targetId is null ? new List<string>() : new List<string> { targetId },
    };
}
