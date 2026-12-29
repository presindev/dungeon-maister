using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;

namespace Dm.Core.Campaign;

/// <summary>
/// What the attacker knows about their own attack before the roll: the bonus to hit with its parts and the damage
/// dice. Nothing about the target (its Armor Class is not the player's to know) and nothing situational
/// (advantage, cover) — those are decided when the attack is rolled.
/// </summary>
public sealed record AttackPreview(string Name, int ToHitBonus, IReadOnlyList<ModEntry> Modifiers, string Damage, double AverageDamage, string DamageType, bool Melee, int ReachFt, int RangeFt, int LongRangeFt);

public sealed partial class GameSession
{
    /// <summary>
    /// The player's choice after the protagonist has died outside a lost fight (a fall, a trap, the cold): the tale
    /// ends here, as it stands, with the same ending a death in combat records. Refused while the protagonist lives
    /// or when the adventure has already ended.
    /// </summary>
    public CommandOutcome EndTale() => Run(_ =>
    {
        if (State.Ended is not null) return "The adventure has already ended.";
        if (!State.Player.Dead) return "The protagonist is alive: the tale goes on.";
        State.Ended = new EndingInfo { EndingId = "end:fallen", Label = Lang == "es" ? "La protagonista ha caído" : "The protagonist has fallen", Reason = "death", WorldMinutes = Ctx.WorldMinutes };
        Emit(new GameEvent(SessionEvents.AdventureEnded, $"The adventure ends: {State.Ended.Label}.").With("ending_id", State.Ended.EndingId).With("label", State.Ended.Label));
        return null;
    });

    /// <summary>Removes a checkpoint from the timeline. The story being played is not affected; the last remaining checkpoint cannot be removed.</summary>
    public bool DeleteCheckpoint(string checkpointId)
    {
        if (Store.ListCheckpoints(State.Meta.CampaignId).Count <= 1) return false;
        return Store.DeleteCheckpoint(State.Meta.CampaignId, checkpointId);
    }

    /// <summary>World time and place of each checkpoint, for a save browser.</summary>
    public IReadOnlyDictionary<string, (long WorldMinutes, string LocationName)> CheckpointPlaces() => Store.CheckpointPlaces(State.Meta.CampaignId);

    /// <summary>
    /// Read-only: the attack profile a legal Attack action would use against <paramref name="targetId"/> (weapon,
    /// thrown or not by distance, unarmed). Returns null for anything that is not a weapon or unarmed attack by a
    /// party member. Rolls nothing and changes nothing.
    /// </summary>
    public AttackPreview? PreviewAttack(string actorId, LegalAction action, string? targetId = null)
    {
        if (action.Type != CommandType.Attack || !IsPartyMember(actorId)) return null;
        if (!State.Creatures.TryGetValue(actorId, out var actor)) return null;
        try
        {
            var req = new AttackRequest { AttackerId = actorId, TargetId = targetId ?? "" };
            if (action.WeaponId is { } weaponId && Packs.Rules.Weapons.TryGetValue(weaponId, out var w))
            {
                req.Source = AttackSource.Weapon; req.WeaponId = weaponId;
                if (!w.Ranged && w.Has("thrown") && targetId is not null && State.Creatures.TryGetValue(targetId, out var target))
                    req.Thrown = actor.Pos.DistanceFeet(target.Pos) > (w.Has("reach") ? 10 : 5);
            }
            else if (action.WeaponId is null && action.ActionId is null) req.Source = AttackSource.Unarmed;
            else return null;
            var p = Attacks.BuildProfile(Ctx, req, actor);
            if (p.Damage.Count == 0) return null;
            double average = 0;
            var parts = new List<string>();
            foreach (var (dice, _, _) in p.Damage)
            {
                average += dice.Count * (dice.Sides + 1) / 2.0 + dice.Modifier;
                string text = dice.Count > 0 ? $"{dice.Count}d{dice.Sides}" : "";
                if (dice.Modifier != 0 || text.Length == 0) text += text.Length == 0 ? dice.Modifier.ToString() : dice.Modifier > 0 ? $"+{dice.Modifier}" : dice.Modifier.ToString();
                parts.Add(text);
            }
            return new AttackPreview(p.Name, p.Bonus.Sum(b => b.Value), p.Bonus.ToList(), string.Join(" + ", parts), Math.Max(0, average), p.Damage[0].Type, p.Melee, p.ReachFt, p.RangeFt, p.LongFt);
        }
        catch (Exception) { return null; }
    }
}
