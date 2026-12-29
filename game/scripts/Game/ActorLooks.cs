using System;
using System.Linq;
using Dm.Core.Campaign;
using DmGame.Actors;

namespace DmGame.Game;

/// <summary>
/// Which model stands for a creature. Purely cosmetic: the kind comes from the public view (class, stat block,
/// creature type, role words) and the seed from the id, so the same person always looks the same.
/// </summary>
public static class ActorLooks
{
    public static ulong Seed(string id)
    {
        ulong h = 1469598103934665603UL;
        foreach (char ch in id) { h ^= ch; h *= 1099511628211UL; }
        return h;
    }

    public static string ForClass(string? classId) => (classId ?? "").ToLowerInvariant() switch
    {
        "fighter" or "barbarian" or "paladin" => "fighter",
        "rogue" or "ranger" or "bard" or "monk" => "rogue",
        "wizard" or "sorcerer" or "warlock" => "wizard",
        "cleric" or "druid" => "cleric",
        _ => "fighter",
    };

    public static string ForParty(PartyMemberView m)
    {
        if (!string.IsNullOrEmpty(m.Sheet.ClassId)) return ForClass(m.Sheet.ClassId);
        return ForText(m.Sheet.TemplateId, m.Sheet.CreatureType, m.Sheet.Name, "", false);
    }

    public static string For(CreatureView c) => ForText(c.TemplateId, c.CreatureType, c.Name + " " + c.Id, c.Look, c.Attitude == "hostile");

    static readonly (string Word, string Kind)[] Roles =
    {
        ("captain", "guard"), ("guard", "guard"), ("watch", "guard"), ("soldier", "guard"), ("warden", "guard"), ("bailiff", "guard"), ("knight", "guard"), ("veteran", "guard"),
        ("priest", "priest"), ("acolyte", "priest"), ("chaplain", "priest"), ("monk", "priest"), ("cultist", "cultist"),
        ("merchant", "merchant"), ("trader", "merchant"), ("factor", "merchant"), ("clerk", "merchant"), ("census", "merchant"), ("scribe", "merchant"),
        ("innkeep", "innkeeper"), ("cook", "innkeeper"), ("mother", "villager"), ("drover", "villager"), ("farmer", "villager"),
        ("noble", "noble"), ("lord", "noble"), ("lady", "noble"), ("mage", "wizard"), ("wizard", "wizard"),
        ("bandit", "bandit"), ("thug", "bandit"), ("tough", "bandit"), ("spy", "rogue"), ("scout", "rogue"), ("assassin", "rogue"),
        ("goblin", "goblin"), ("kobold", "kobold"), ("hobgoblin", "hobgoblin"), ("bugbear", "bugbear"), ("orc", "orc"), ("ogre", "ogre"),
        ("zombie", "zombie"), ("ghoul", "ghoul"), ("shadow", "shadow"), ("specter", "shadow"), ("ghost", "shadow"), ("wight", "ghoul"),
        ("skeleton", "skeleton"), ("animated_armor", "animated_armor"), ("armor", "animated_armor"),
        ("dire_wolf", "dire_wolf"), ("worg", "dire_wolf"), ("wolf", "wolf"), ("dog", "wolf"), ("mastiff", "wolf"), ("jackal", "wolf"), ("hyena", "wolf"),
        ("rat", "giant_rat"), ("spider", "giant_spider"), ("constrictor", "giant_snake"), ("snake", "snake"), ("wasp", "giant_wasp"), ("stirge", "giant_wasp"),
        ("swarm_of_bats", "swarm_of_bats"), ("bat", "bat"), ("owlbear", "owlbear"), ("bear", "bear"), ("boar", "bear"), ("ox", "bear"),
    };

    static string ForText(string? template, string creatureType, string name, string look, bool hostile)
    {
        string t = (template ?? "").ToLowerInvariant();
        if (t.Length > 0)
        {
            if (CreatureFactory.Has(t) || Archetypes.All.Contains(t)) return t;
            foreach (var (word, kind) in Roles) if (t.Contains(word)) return kind;
        }
        string type = (creatureType ?? "").ToLowerInvariant();
        string text = (name + " " + look).ToLowerInvariant().Replace(' ', '_');
        if (type is "" or "humanoid")
        {
            foreach (var (word, kind) in Roles) if (text.Contains(word) && Archetypes.All.Contains(kind)) return kind;
            return hostile ? "bandit" : t == "commoner" ? "commoner" : "villager";
        }
        foreach (var (word, kind) in Roles) if (text.Contains(word)) return kind;
        return type switch
        {
            "beast" => "wolf", "undead" => "zombie", "monstrosity" => "giant_spider", "giant" => "ogre", "construct" => "animated_armor",
            "fiend" or "aberration" => "shadow", "ooze" or "plant" or "elemental" => "shadow", "dragon" => "giant_snake", "fey" => "cultist",
            _ => hostile ? "bandit" : "villager",
        };
    }

    public static PortraitMood Mood(string attitude) => attitude switch
    {
        "hostile" => PortraitMood.Hostile, "friendly" or "party" => PortraitMood.Friendly, _ => PortraitMood.Neutral,
    };
}
