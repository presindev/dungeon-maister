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
