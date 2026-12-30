using System;
using System.Collections.Generic;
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
        "bard" or "ranger" or "paladin" or "barbarian" or "sorcerer" or "warlock" or "monk" or "druid" => classId!.ToLowerInvariant(),
        "rogue" => "rogue",
        "wizard" => "wizard",
        "cleric" => "cleric",
        _ => "fighter",
    };

    /// <summary>"fighter+dwarf": the class sets the outfit, the species the build (see <see cref="Archetypes.SpeciesKinds"/>).</summary>
    public static string ForHero(string? classId, string? speciesId, string? lineageId = null) =>
        ForClass(classId) + (Archetypes.SpeciesKinds.Contains((speciesId ?? "").ToLowerInvariant()) ? "+" + speciesId!.ToLowerInvariant() : "") + Scales(speciesId, lineageId);

    /// <summary>"#claymore,": what the sheet says is in each hand, after the kind (see <see cref="Archetypes.InHand"/>).</summary>
    static string Held(Dm.Core.Rules.EquippedItems e) => "#" + Model(e.MainHand) + "," + (e.Shield is not null ? "shield" : Model(e.OffHand));

    static string Model(string? weapon) => weapon switch
    {
        null => "",
        "club" => "club", "greatclub" => "club_big", "dagger" or "dart" => "dagger", "sickle" => "dagger2", "handaxe" or "war_pick" => "axe_small", "battleaxe" => "axe",
        "greataxe" or "halberd" => "axe_double", "mace" or "light_hammer" or "warhammer" => "mace", "maul" => "warhammer", "morningstar" or "flail" => "morningstar",
        "javelin" => "spear_short", "spear" or "trident" or "pike" or "lance" or "glaive" => "spear", "quarterstaff" => "staff",
        "longsword" => "sword", "greatsword" => "claymore", "shortsword" or "scimitar" or "rapier" => "sword2",
        "shortbow" or "longbow" => "bow", "light_crossbow" or "heavy_crossbow" or "hand_crossbow" => "skel_crossbow",
        _ => "",
    };

    static string Scales(string? speciesId, string? lineageId) => speciesId == "dragonborn" && !string.IsNullOrEmpty(lineageId) ? "+scale_" + lineageId : "";

    /// <summary>A person whose description says what they are ("an old dwarf with…") gets that build.</summary>
    static string WithSpecies(string kind, string look)
    {
        if (!Archetypes.Townsfolk.Contains(kind) && !Archetypes.PlayerClasses.Contains(kind) && kind is not ("bandit" or "cultist")) return kind;
        foreach (string s in Archetypes.SpeciesKinds)
            if (System.Text.RegularExpressions.Regex.IsMatch(look, $@"\b{(s == "orc" ? "(half-)?orc" : s)}(ish|en|ven)?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return kind + "+" + s;
        foreach (var (word, s) in new[] { ("enan[oa]", "dwarf"), ("elf[oa]", "elf"), ("median[oa]", "halfling"), ("orc[oa]", "orc"), ("gnom[oa]", "gnome"), ("goliat", "goliath"), ("dracónid[oa]", "dragonborn") })
            if (System.Text.RegularExpressions.Regex.IsMatch(look, $@"\b(una?|el|la) {word}\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return kind + "+" + s;
        return kind;
    }

    /// <summary>What a party member looks like when no spell has changed their body.</summary>
    public static string ForOwnBody(PartyMemberView m) => ForHero(m.Sheet.ClassId, m.Sheet.SpeciesId, m.Sheet.LineageId) + Traits(m.Body);

    public static string ForBeast(string template) => ForText(template, "beast", "", "", false);

    public static string ForParty(PartyMemberView m)
    {
        if (m.Sheet.Form is { } beast) return ForText(beast.TemplateId, "beast", "", "", false);
        if (!string.IsNullOrEmpty(m.Sheet.ClassId)) return ForHero(m.Sheet.ClassId, m.Sheet.SpeciesId, m.Sheet.LineageId) + Traits(m.Body) + Held(m.Sheet.Equipped);
        return ForText(m.Sheet.TemplateId, m.Sheet.CreatureType, m.Sheet.Name, "", false);
    }

    /// <summary>One of the nameless: dressed by what they are ("net menders"), aged and built as they look.</summary>
    public static string ForFolk(FolkView f) => WithSpecies(ForText(null, "humanoid", f.Who, f.Look, false), f.Who) + (f.Traits.Length > 0 ? "+" + f.Traits.Replace(',', '+') : "") + (f.Pose == "lying" ? "+abed" : "");

    public static string For(CreatureView c)
    {
        if (c.Appearance.GetValueOrDefault("as") is { } who && c.Attitude != "hostile") return WithSpecies(ForText(null, "humanoid", who, "", false), who) + Traits(c.Appearance) + (c.Appearance.GetValueOrDefault("pose") == "lying" ? "+abed" : "");
        // somebody who may join: in their own clothes until they do, with the species they will have then
        if (c.Appearance.GetValueOrDefault("species") is { Length: > 0 } species)
            return ForText(c.TemplateId, c.CreatureType, c.Name + " " + c.Id, c.Look, false) + (Archetypes.SpeciesKinds.Contains(species) ? "+" + species : "") + Scales(species, c.Appearance.GetValueOrDefault("lineage")) + Traits(c.Appearance);
        string kind = WithSpecies(ForText(c.TemplateId, c.CreatureType, c.Name + " " + c.Id, c.Look, c.Attitude == "hostile"), c.Look);
        return IsPerson(kind.Split('+')[0]) ? kind + Traits(c.Appearance) : kind;
    }

    static bool IsPerson(string kind) => Archetypes.Townsfolk.Contains(kind) || Archetypes.PlayerClasses.Contains(kind) || kind is "bandit" or "cultist";

    /// <summary>"+f+old+lean": what the person's description says about their body, read by the engine.</summary>
    static string Traits(System.Collections.Generic.Dictionary<string, string> body) =>
        body.GetValueOrDefault("traits") is { Length: > 0 } t ? "+" + t.Replace(',', '+') : "";

    /// <summary>Rulepack stat blocks whose id is not itself a model name. Exact, so no word inside an id can mislead.</summary>
    static readonly System.Collections.Generic.Dictionary<string, string> Templates = new()
    {
        ["goblin_minion"] = "goblin", ["goblin_warrior"] = "goblin", ["goblin_boss"] = "goblin", ["kobold_warrior"] = "kobold",
        ["hobgoblin_warrior"] = "hobgoblin", ["hobgoblin_captain"] = "hobgoblin", ["bugbear_warrior"] = "bugbear", ["gnoll_warrior"] = "gnoll",
        ["bandit_captain"] = "bandit", ["cultist_fanatic"] = "cultist", ["guard_captain"] = "guard", ["tough"] = "bandit", ["berserker"] = "bandit",
        ["warrior_infantry"] = "guard", ["warrior_veteran"] = "guard", ["knight"] = "guard", ["scout"] = "rogue", ["spy"] = "rogue",
        ["priest_acolyte"] = "priest", ["wight"] = "ghoul", ["worg"] = "dire_wolf", ["mastiff"] = "dog", ["stirge"] = "giant_wasp",
        ["constrictor_snake"] = "giant_snake", ["venomous_snake"] = "snake", ["giant_venomous_snake"] = "giant_snake",
    };

    static readonly (string Word, string Kind)[] Roles =
    {
        ("captain", "guard"), ("guard", "guard"), ("watch", "guard"), ("soldier", "guard"), ("warden", "guard"), ("bailiff", "guard"), ("knight", "guard"), ("veteran", "guard"),
        ("priest", "priest"), ("acolyte", "priest"), ("chaplain", "priest"), ("monk", "priest"), ("cultist", "cultist"),
        ("merchant", "merchant"), ("trader", "merchant"), ("factor", "merchant"), ("clerk", "merchant"), ("census", "merchant"), ("scribe", "merchant"),
        ("innkeep", "innkeeper"), ("cook", "innkeeper"), ("mother", "villager"), ("drover", "villager"), ("farmer", "villager"),
        ("noble", "noble"), ("lord", "noble"), ("lady", "noble"), ("mage", "wizard"), ("wizard", "wizard"),
        ("bandit", "bandit"), ("thug", "bandit"), ("tough", "bandit"), ("spy", "rogue"), ("scout", "rogue"), ("assassin", "rogue"),
        ("hobgoblin", "hobgoblin"), ("goblin", "goblin"), ("kobold", "kobold"), ("gnoll", "gnoll"), ("bugbear", "bugbear"), ("orc", "orc"), ("ogre", "ogre"),
        ("zombie", "zombie"), ("ghoul", "ghoul"), ("shadow", "shadow"), ("specter", "shadow"), ("ghost", "shadow"), ("wight", "ghoul"),
        ("skeleton", "skeleton"), ("animated_armor", "animated_armor"), ("armor", "animated_armor"),
        ("dire_wolf", "dire_wolf"), ("worg", "dire_wolf"), ("wolf", "wolf"), ("dog", "dog"), ("mastiff", "dog"), ("hound", "dog"), ("jackal", "wolf"), ("hyena", "wolf"),
        ("rat", "giant_rat"), ("spider", "giant_spider"), ("constrictor", "giant_snake"), ("snake", "snake"), ("wasp", "giant_wasp"), ("stirge", "giant_wasp"),
        ("swarm_of_bats", "swarm_of_bats"), ("bat", "bat"), ("owlbear", "owlbear"), ("black_bear", "black_bear"), ("bear", "brown_bear"), ("boar", "boar"), ("crocodile", "crocodile"), ("centipede", "giant_centipede"),
    };

    static string ForText(string? template, string creatureType, string name, string look, bool hostile)
    {
        string t = (template ?? "").ToLowerInvariant();
        if (t.Length > 0)
        {
            if (CreatureFactory.Has(t) || Archetypes.All.Contains(t)) return t;
            if (Templates.TryGetValue(t, out var exact)) return exact;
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
