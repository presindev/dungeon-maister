using System.Text.RegularExpressions;
using Dm.Core.Rules;
using Dm.Core.Story;
using Dm.Core.Story.Memory;

namespace Dm.Core.Director;

/// <summary>Going up to people: whoever is called by name, or looked for, somewhere in this same place but out of earshot is walked to first.</summary>
public sealed partial class TurnDirector
{
    private string _lastText = "";

    private const RegexOptions SeekOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Seeking = @"(?:find|look(?:ing)? for|seek(?: out)?|go(?:ing)? (?:up |over |back )?to|walk(?:ing)? (?:up |over |back )?to|head(?:ing)? (?:over |back )?to|call(?:ing)? (?:out )?to|(?:speak|talk)(?:ing)? (?:to|with)|look(?:ing)? in on|visit|busco a|encuentro a|voy (?:a (?:ver|buscar|hablar con) (?:a )?|con |hacia )|me acerco a|hablo con|llamo a)";

    /// <summary>Does the text call this name out ("Nannard, tell me…") or set out to find its owner ("I look for Nannard")?</summary>
    public static bool CallsOrSeeks(string text, string name)
    {
        string n = Regex.Escape(name);
        return Regex.IsMatch(text, $@"(?:^|[.!?…;:,""“]\s*)(?:(?:hey|oh|ah|well|good morning|good day|excuse me|oye|eh|hola|perdone?|buenos días)[ ,]+)?{n}\s*[,!?:]", SeekOptions)
            || Regex.IsMatch(text, $@"\b{Seeking}\s*{n}\b", SeekOptions);
    }

    private static readonly Regex Invitation = new(@"\b(?:(?:come|walk|travel|ride|go|join|stay)(?: along)?(?: with)? (?:me|us)|come along|join (?:me|us|the party)|(?:side by side|together) (?:with me|then)|ven(?:te|ga)? (?:conmigo|con nosotros)|acomp[aá]ñ(?:ame|anos|eme|enos)|[uú]nete|vente)\b",
        SeekOptions | RegexOptions.Compiled);

    /// <summary>Are these words asking somebody to come along?</summary>
    public static bool Invites(string text) => Invitation.IsMatch(text);

    /// <summary>Who among those present could travel with the party, for the DM's prompt; said louder when the player has just asked.</summary>
    private string CouldComeAlong(string? playerText)
    {
        if (State.PartyIds.Count >= 4) return "";
        var free = Story.Relationships.Companions.Where(c => Story.Scene.Present.Contains(c.NpcId) && !_g.IsPartyMember(c.NpcId) && State.Creatures.TryGetValue(c.NpcId, out var body) && !body.Dead && body.Attitude != Rules.Attitude.Hostile)
            .Select(c => c.NpcId).ToList();
        if (free.Count == 0) return "";
        string who = string.Join(", ", free.Select(id => $"{Story.Register.NameOf(id)} [{id}]"));
        return playerText is not null && Invites(playerText)
            ? $"The player is asking somebody to come along. If one of these says yes, by word or by simply falling in beside them, the plan carries the effect `companion_join` with their id (without it they stay behind): {who}. If they will not, or not yet, their answer says why and what would change it.\n"
            : $"Could travel with the party, should it come to that (`companion_join`): {who}.\n";
    }

    private void WalkUpToWhoeverIsCalled(string text)
    {
        if (State.Leader.IsDown) return;
        var named = Story.Register.Seed(text).Hits.Where(h => h.Match == "alias" && !_g.IsPartyMember(h.EntityId) && Story.Register.Get(h.EntityId) is { Kind: EntityKinds.Npc })
            .Select(h => h.EntityId).Distinct().ToList();
        // Somebody here is being spoken to as well: the talk stays where it is.
        if (named.Any(Story.Scene.Present.Contains)) return;
        foreach (string id in named)
        {
            if (!State.Creatures.TryGetValue(id, out var c) || c.Dead || c.LocationId != State.CurrentLocationId || c.Attitude == Rules.Attitude.Hostile || Stats.ConditionIds(Packs.Rules, c).Contains("hidden")) continue;
            if (!CallsOrSeeks(text, c.Name) && !CallsOrSeeks(text, c.Name.Split(' ')[0])) continue;
            if (EffectOps.ResolveWhere(_g, "near:" + id, x => x ?? "", State.PlayerId) is not { } goal) return;
            _g.WalkWithin(goal);
            if (_g.PartySees(c)) State.ConversationWith = id;
            return;
        }
    }
}
