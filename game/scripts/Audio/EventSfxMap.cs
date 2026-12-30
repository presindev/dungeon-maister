using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Dm.Core.Common;
using Dm.Core.Rules;

namespace DmGame.Audio;

/// <summary>Where a cue is heard.</summary>
public enum CueAt { None, Actor, Target, Point }

/// <summary>One sound to play for an event. <see cref="DelayS"/> is a default offset; the game may instead fire the cue from an animation moment.</summary>
public readonly record struct SfxCue(string Id, CueAt At = CueAt.None, float DelayS = 0f, float VolumeDb = 0f);

/// <summary>Everything audible about one engine event.</summary>
public sealed class SfxPlan
{
    public readonly List<SfxCue> Cues = new();
    /// <summary>Stinger id for <see cref="AudioDirector.PlayStinger"/>, or null.</summary>
    public string? Stinger;
    /// <summary>Suggested music mood change, or null to leave the music alone.</summary>
    public string? MusicMood;
    public float? MusicIntensity;
    public bool IsEmpty => Cues.Count == 0 && Stinger == null && MusicMood == null;
    internal SfxPlan Add(string id, CueAt at = CueAt.None, float delay = 0f, float db = 0f) { Cues.Add(new SfxCue(id, at, delay, db)); return this; }
}

/// <summary>
/// What the game layer knows about the creatures in an event and the engine event does not say. Every field is
/// optional; the defaults give generic but sensible sounds.
/// </summary>
public sealed class SfxContext
{
    /// <summary>Voice set of the acting creature: see <see cref="EventSfxMap.VoiceOf"/>. Null = no vocal sounds for the actor.</summary>
    public string? ActorVoice;
    public string? TargetVoice;
    /// <summary>"flesh", "leather", "metal" or "bone": see <see cref="EventSfxMap.ArmourOf"/>.</summary>
    public string TargetArmour = "flesh";
    public bool TargetHasShield;
    /// <summary>The actor / target is a player character: enables dice sounds, turn chime and the death stinger.</summary>
    public bool ActorIsPlayer, TargetIsPlayer;
    /// <summary>False when the dice tray is not shown for this roll (hidden or enemy rolls).</summary>
    public bool DiceVisible = true;
    /// <summary>
    /// Set for a <c>damage.applied</c> that resolves an attack roll or an area spell already mapped: that earlier event
    /// made the impact sound, so the damage event adds only the target's reaction.
    /// </summary>
    public bool ImpactHandled;
    /// <summary>Weapon class override ("blade", "blunt", "pierce", "unarmed", "bow", "crossbow", "thrown"); otherwise derived from the event.</summary>
    public string? WeaponClass;
}

/// <summary>
/// Translates rules-engine events (<see cref="RuleEvents"/>) into sound ids. Pure function of the event and the
/// supplied context: it reads nothing else and never touches game state, so it is safe to call for replays and
/// for events loaded from a save.
/// </summary>
public static class EventSfxMap
{
    static readonly SfxContext Default = new();

    public static SfxPlan Map(GameEvent e, SfxContext? ctx = null) => Map(e.Type, e.Data, ctx);

    public static SfxPlan Map(string type, JsonObject? data, SfxContext? ctx = null)
    {
        var c = ctx ?? Default;
        var d = data ?? new JsonObject();
        var p = new SfxPlan();
        switch (type)
        {
            case RuleEvents.CheckRolled:
            case RuleEvents.SaveRolled:
                if (c.DiceVisible && (c.ActorIsPlayer || ctx == null)) Dice(p, B(d, "success"));
                break;

            case RuleEvents.InitiativeRolled:
                if (c.DiceVisible && c.ActorIsPlayer) p.Add("dice.roll").Add("dice.settle", CueAt.None, 0.9f);
                break;

            case RuleEvents.DeathSaveRolled:
                if (c.DiceVisible) Dice(p, B(d, "success"));
                if (S(d, "outcome") == "dead") p.Stinger = "death";
                break;

            case RuleEvents.AttackRolled:
                Attack(p, d, c);
                break;

            case RuleEvents.DamageApplied:
            {
                int amount = I(d, "amount");
                string fam = DamageFamily(FirstPartType(d));
                // damage with a key comes from a spell, hazard or effect rather than a weapon swing: give it its own impact
                if (!c.ImpactHandled && S(d, "key") is { Length: > 0 } && fam.Length > 0) p.Add($"spell.{fam}.impact", CueAt.Target);
                if (amount > 0 && !B(d, "died") && !B(d, "downed") && c.TargetVoice != null)
                    p.Add($"creature.{c.TargetVoice}.hurt", CueAt.Target, 0.06f);
                break;
            }

            case RuleEvents.HealApplied:
                p.Add("spell.healing.impact", CueAt.Target);
                break;
            case RuleEvents.TempHpGained:
                p.Add("spell.buff.impact", CueAt.Target, 0f, -4f);
                break;

            case RuleEvents.ConditionApplied:
                p.Add(IsBoon(S(d, "condition")) ? "spell.buff.impact" : "spell.debuff.impact", CueAt.Target, 0f, -3f);
                break;
            case RuleEvents.EffectApplied:
                p.Add("spell.buff.impact", CueAt.Target, 0f, -5f);
                break;
            case RuleEvents.EffectResisted:
                p.Add("spell.fizzle", CueAt.Target);
                break;

            case RuleEvents.CreatureDowned:
                if (c.TargetVoice != null) p.Add($"creature.{c.TargetVoice}.death", CueAt.Target);
                p.Add("death.thud", CueAt.Target, 0.35f);
                if (c.TargetIsPlayer) p.Stinger = "danger";
                break;
            case RuleEvents.CreatureDied:
                if (c.TargetVoice != null && S(d, "reason") != "death_saves") p.Add($"creature.{c.TargetVoice}.death", CueAt.Target);
                p.Add("death.thud", CueAt.Target, 0.35f);
                if (c.TargetIsPlayer) p.Stinger = "death";
                break;
            case RuleEvents.CreatureRevived:
                p.Add("spell.radiant.impact", CueAt.Target).Add("spell.healing.impact", CueAt.Target, 0.3f);
                break;
            case RuleEvents.CreatureStabilized:
                p.Add("spell.healing.release", CueAt.Target, 0f, -6f);
                break;

            case RuleEvents.ConcentrationEnded:
                if (S(d, "reason") is "damage" or "incapacitated") p.Add("spell.fizzle", CueAt.Actor, 0f, -3f);
                break;

            case RuleEvents.Moved:
                // walking is voiced by footsteps from the animation (see Footstep); only teleports sound here
                if (S(d, "mode") == "teleport") p.Add("spell.teleport.release", CueAt.Actor).Add("spell.teleport.impact", CueAt.Point, 0.25f);
                break;
            case RuleEvents.StoodUp:
                p.Add("item.equip.cloth", CueAt.Actor, 0f, -3f);
                break;
            case RuleEvents.Fell:
                p.Add("body.fall", CueAt.Target);
                break;

            case RuleEvents.CombatStarted:
                p.Add("weapon.draw", CueAt.None, 0.3f);
                p.Stinger = "danger";
                p.MusicMood = "combat";
                break;
            case RuleEvents.CombatEnded:
                switch (S(d, "outcome"))
                {
                    case "victory": p.MusicMood = "victory"; p.Add("weapon.sheathe", CueAt.None, 0.5f); break;
                    case "defeat": p.MusicMood = "defeat"; break;
                    default: p.MusicMood = "explore_calm"; break;
                }
                break;
            case RuleEvents.TurnStarted:
                if (c.ActorIsPlayer) p.Add("ui.turn");
                break;

            case RuleEvents.ActionUsed:
                switch (S(d, "action"))
                {
                    case "hide": p.Add("item.equip.cloth", CueAt.Actor, 0f, -6f); break;
                    case "utilize": p.Add("item.pickup", CueAt.Actor); break;
                    case "dodge": case "disengage": p.Add("melee.swing.unarmed", CueAt.Actor, 0f, -6f); break;
                    case "stabilize": case "help": p.Add("item.equip.cloth", CueAt.Actor, 0f, -4f); break;
                }
                break;

            case RuleEvents.SpellCast:
            {
                string fam = SpellFamily(S(d, "spell"));
                p.Add($"spell.{fam}.cast", CueAt.Actor);
                // spells resolved by an attack roll get their release from attack.rolled; area and save spells get it here
                if (d["point"] != null || d["cells"] != null)
                    p.Add($"spell.{fam}.release", CueAt.Actor, 0.45f).Add($"spell.{fam}.impact", CueAt.Point, 0.8f);
                break;
            }

            case RuleEvents.FeatureUsed:
            {
                string f = (S(d, "feature") + " " + S(d, "action") + " " + S(d, "name")).ToLowerInvariant();
                if (f.Contains("breath")) p.Add("spell.fire.release", CueAt.Actor);
                else if (f.Contains("second_wind") || f.Contains("lay_on_hands") || f.Contains("heal")) p.Add("spell.healing.release", CueAt.Actor);
                else if (f.Contains("rage") || f.Contains("frenzy")) { if (c.ActorVoice != null) p.Add($"creature.{c.ActorVoice}.attack", CueAt.Actor); }
                else if (f.Contains("channel") || f.Contains("divine") || f.Contains("turn_undead")) p.Add("spell.radiant.cast", CueAt.Actor);
                else if (f.Contains("web")) p.Add("creature.spider.attack", CueAt.Actor);
                else p.Add("spell.buff.release", CueAt.Actor, 0f, -8f);
                break;
            }

            case RuleEvents.ItemUsed:
            {
                string item = (S(d, "item") + " " + S(d, "name")).ToLowerInvariant();
                p.Add(item.Contains("potion") || item.Contains("elixir") || item.Contains("flask") ? "potion.drink"
                    : item.Contains("scroll") ? "scroll.read"
                    : item.Contains("torch") || item.Contains("lantern") || item.Contains("tinder") ? "torch.ignite"
                    : item.Contains("book") || item.Contains("tome") ? "book.open"
                    : item.Contains("key") || item.Contains("thieves") ? "lock.pick"
                    : "item.pickup", CueAt.Actor);
                break;
            }

            case RuleEvents.ReactionOffered:
                if (c.ActorIsPlayer || ctx == null) p.Add("ui.message");
                break;
            case RuleEvents.ReactionTaken:
                switch (S(d, "reaction"))
                {
                    case "shield": p.Add("spell.force.impact", CueAt.Actor, 0f, -4f); break;
                    case "parry": p.Add("melee.parry", CueAt.Actor); break;
                    case "uncanny_dodge" or "deflect_attacks" or "deflect_and_return" or "stones_endurance": p.Add("melee.miss", CueAt.Actor); break;
                }
                break;

            case RuleEvents.RiderApplied:
                p.Add("melee.crit", CueAt.Target, 0.05f, -4f);
                break;
            case RuleEvents.MasteryApplied:
                if (S(d, "mastery") is "topple" or "push") p.Add("body.fall", CueAt.Target, 0.15f, -4f);
                break;

            case RuleEvents.HiddenChanged:
                if (B(d, "hidden")) p.Add("item.equip.cloth", CueAt.Actor, 0f, -8f);
                break;

            case RuleEvents.SummonChanged:
                switch (S(d, "state"))
                {
                    case "created": p.Add("spell.force.cast", CueAt.Point).Add("spell.radiant.release", CueAt.Point, 0.4f); break;
                    case "ended": p.Add("spell.fizzle", CueAt.Point); break;
                    case "strikes": p.Add("spell.force.impact", CueAt.Point); break;
                }
                break;
            case RuleEvents.ShapeChanged:
                p.Add("item.equip.cloth", CueAt.Actor).Add("spell.healing.release", CueAt.Actor, 0.3f);
                break;

            case RuleEvents.HitDiceSpent:
                p.Add("dice.roll").Add("spell.healing.impact", CueAt.Actor, 0.9f, -6f);
                break;
            case RuleEvents.RestFinished:
                p.MusicMood = "explore_calm";
                break;

            case RuleEvents.XpAwarded:
                if (I(d, "amount") > 0) p.Add("xp.gain");
                break;
            case RuleEvents.LevelUp:
                p.Add("level_up");
                p.Stinger = "level_up";
                break;
            case RuleEvents.InspirationChanged:
                if (B(d, "has")) p.Add("spell.buff.impact", CueAt.Actor, 0f, -6f);
                break;
            case RuleEvents.ExhaustionChanged:
                if (I(d, "delta") > 0) p.Add("spell.debuff.impact", CueAt.Actor, 0f, -6f);
                break;

            case RuleEvents.EquipmentChanged:
            {
                string item = S(d, "item"); string slot = S(d, "slot");
                if (item.Length == 0) p.Add("item.drop", CueAt.Actor, 0f, -3f);
                else if (slot.Contains("hand") || slot.Contains("weapon")) p.Add(item.Contains("shield") ? "item.equip.leather" : "weapon.draw", CueAt.Actor);
                else p.Add("item.equip." + EquipMaterial(item), CueAt.Actor);
                break;
            }

            // Deliberately silent: resource.changed, recharge.rolled, concentration.started, condition.removed,
            // effect.removed, round/turn bookkeeping, creature.left_combat, improvised/influence results (narration
            // carries those), and any event type this table does not know.
        }
        return p;
    }

    static void Dice(SfxPlan p, bool success)
    {
        p.Add("dice.roll").Add("dice.settle", CueAt.None, 0.9f);
        p.Stinger = success ? "roll_success" : "roll_failure";
    }

    static void Attack(SfxPlan p, JsonObject d, SfxContext c)
    {
        bool hit = B(d, "hit"), crit = B(d, "crit"), ranged = S(d, "kind") == "ranged";
        string spell = S(d, "spell_id");
        string armour = c.TargetArmour;
        if (spell.Length > 0)
        {
            string fam = SpellFamily(spell);
            p.Add($"spell.{fam}.release", CueAt.Actor);
            p.Add(hit ? $"spell.{fam}.impact" : "spell.fizzle", CueAt.Target, ranged ? 0.35f : 0.15f, hit ? 0f : -4f);
        }
        else
        {
            string wc = c.WeaponClass ?? WeaponClass(S(d, "weapon_id"), S(d, "name"), ranged);
            if (wc is "bow" or "crossbow")
            {
                p.Add(wc + ".release", CueAt.Actor);
                if (hit) p.Add("arrow.impact." + armour, CueAt.Target, 0.28f);
                else p.Add("arrow.fly", CueAt.Target, 0.2f);
            }
            else if (wc == "thrown")
            {
                p.Add("thrown.release", CueAt.Actor);
                if (hit) p.Add("melee.hit.pierce." + armour, CueAt.Target, 0.3f);
                else p.Add("arrow.fly", CueAt.Target, 0.22f);
            }
            else
            {
                if (c.ActorVoice != null && wc == "unarmed" && !c.ActorIsPlayer) p.Add($"creature.{c.ActorVoice}.attack", CueAt.Actor);
                p.Add("melee.swing." + wc, CueAt.Actor);
                if (hit) p.Add($"melee.hit.{wc}.{armour}", CueAt.Target, 0.14f);
                else
                {
                    // a near miss against a shield or armour reads as a block or a parry; a wide one is just air
                    int margin = I(d, "ac") - I(d, "total");
                    if (margin <= 2 && c.TargetHasShield) p.Add("shield.block", CueAt.Target, 0.14f);
                    else if (margin <= 2 && armour == "metal") p.Add("melee.parry", CueAt.Target, 0.14f);
                    else p.Add("melee.miss", CueAt.Target, 0.1f);
                }
            }
        }
        if (hit && crit)
        {
            p.Add("melee.crit", CueAt.Target, spell.Length > 0 ? 0.35f : 0.14f);
            p.Stinger = "crit";
        }
    }

    // ------------------------------------------------------------------------------------------ classification helpers

    /// <summary>Sound id for one footfall. Surface: stone, wood, grass, dirt, mud, water, snow, sand, gravel, leaves, carpet. Gait: walk, run, sneak.</summary>
    public static string Footstep(string surface, string gait = "walk") => $"footstep.{surface}.{gait}";

    /// <summary>Guess a footstep surface from a tile or material name ("cobblestone_floor", "Planks037A", "mossy grass"…).</summary>
    public static string SurfaceOf(string? material)
    {
        string m = (material ?? "").ToLowerInvariant();
        if (Any(m, "water", "shallow", "river", "pond", "puddle")) return "water";
        if (Any(m, "mud", "swamp", "bog", "marsh")) return "mud";
        if (Any(m, "snow", "ice", "frost")) return "snow";
        if (Any(m, "sand", "beach", "desert")) return "sand";
        if (Any(m, "gravel", "rubble", "scree", "pebble")) return "gravel";
        if (Any(m, "leaf", "leaves", "forest", "moss", "undergrowth")) return "leaves";
        if (Any(m, "grass", "meadow", "field")) return "grass";
        if (Any(m, "wood", "plank", "board", "bridge", "deck")) return "wood";
        if (Any(m, "carpet", "rug", "cloth")) return "carpet";
        if (Any(m, "dirt", "earth", "soil", "path", "road", "ground", "cave")) return "dirt";
        return "stone";
    }

    /// <summary>Gait name from an actor movement kind ("Jog", "Sneak", "Walk"…).</summary>
    public static string GaitOf(string? moveKind)
    {
        string m = (moveKind ?? "").ToLowerInvariant();
        return Any(m, "jog", "run", "dash", "sprint") ? "run" : Any(m, "sneak", "stealth", "crouch") ? "sneak" : "walk";
    }

    /// <summary>blade, blunt, pierce, unarmed, bow, crossbow or thrown, from a weapon id or attack name.</summary>
    public static string WeaponClass(string? weaponId, string? attackName = null, bool ranged = false)
    {
        string w = ((weaponId ?? "") + " " + (attackName ?? "")).ToLowerInvariant();
        if (w.Contains("crossbow")) return "crossbow";
        if (Any(w, "bow", "musket", "pistol", "blowgun")) return "bow";
        if (Any(w, "sling", "dart", "net")) return "thrown";
        if (ranged && Any(w, "javelin", "spear", "dagger", "handaxe", "hammer", "trident", "rock")) return "thrown";
        if (Any(w, "club", "mace", "hammer", "maul", "staff", "flail", "slam", "fist", "tail", "hoof", "ram", "constrict", "crush")) return Any(w, "fist", "slam", "tail", "hoof", "ram", "constrict") ? "unarmed" : "blunt";
        if (Any(w, "dagger", "spear", "javelin", "rapier", "shortsword", "pike", "lance", "trident", "pick", "morningstar", "sting", "beak", "tusk", "gore", "horn", "proboscis")) return "pierce";
        if (Any(w, "sword", "axe", "scimitar", "sickle", "glaive", "halberd", "whip", "blade")) return "blade";
        if (Any(w, "bite", "claw", "talon", "unarmed", "punch", "kick", "touch", "rend")) return "unarmed";
        return ranged ? "thrown" : "blade";
    }

    /// <summary>flesh, leather, metal or bone, from a creature kind and (optionally) its armour item id.</summary>
    public static string ArmourOf(string? creatureKind, string? armorId = null)
    {
        string a = (armorId ?? "").ToLowerInvariant(), k = (creatureKind ?? "").ToLowerInvariant();
        if (Any(a, "chain", "plate", "scale", "splint", "ring", "breastplate")) return "metal";
        if (Any(a, "leather", "hide", "padded")) return "leather";
        if (Any(k, "skeleton", "bone")) return "bone";
        if (Any(k, "animated_armor", "knight", "veteran", "guard_captain", "hobgoblin", "construct", "golem")) return "metal";
        if (Any(k, "guard", "bandit", "scout", "warrior", "spy", "goblin", "kobold", "bugbear", "tough", "berserker", "gnoll", "cultist")) return "leather";
        return "flesh";
    }

    /// <summary>Voice set (the middle part of <c>creature.&lt;voice&gt;.attack</c>) for a creature kind or monster id.</summary>
    public static string VoiceOf(string? creatureKind)
    {
        string k = (creatureKind ?? "").ToLowerInvariant();
        if (Any(k, "spider", "centipede", "scorpion", "beetle")) return "spider";   // before "wolf": giant_wolf_spider
        if (Any(k, "wolf", "worg", "mastiff", "dog", "jackal", "hyena", "gnoll")) return "wolf";
        if (k.Contains("bat") && !k.Contains("combat")) return "bat";
        if (k.Contains("rat")) return "rat";
        if (Any(k, "wasp", "stirge", "insect", "swarm_of_insects")) return "insect";
        if (Any(k, "snake", "serpent", "crocodile", "lizard")) return "snake";
        if (Any(k, "zombie", "ghoul", "wight")) return "zombie";
        if (k.Contains("skeleton")) return "skeleton";
        if (Any(k, "shadow", "ghost", "specter", "wraith", "spirit")) return "ghost";
        if (Any(k, "goblin", "kobold")) return "goblin";
        if (Any(k, "ogre", "orc", "bugbear", "hobgoblin", "troll")) return "ogre";
        if (k.Contains("giant") && !k.Contains("giant_")) return "giant";
        if (Any(k, "bear", "boar")) return "bear";
        if (Any(k, "slime", "ooze", "jelly", "pudding")) return "slime";
        if (Any(k, "animated_armor", "construct")) return "skeleton";   // clatter, no voice
        if (Any(k, "bandit", "cultist", "guard", "commoner", "priest", "scout", "tough", "warrior", "knight", "berserker", "spy", "noble", "fighter", "rogue", "wizard", "cleric", "villager", "merchant", "innkeeper", "human", "elf", "dwarf", "halfling")) return "humanoid";
        return "beast";
    }

    static readonly Dictionary<string, string> SpellFamilies = new()
    {
        ["acid_splash"] = "acid", ["chill_touch"] = "necrotic", ["fire_bolt"] = "fire", ["guidance"] = "buff", ["light"] = "radiant",
        ["mage_hand"] = "force", ["mending"] = "buff", ["poison_spray"] = "acid", ["prestidigitation"] = "generic", ["ray_of_frost"] = "frost",
        ["sacred_flame"] = "radiant", ["shocking_grasp"] = "thunder", ["spare_the_dying"] = "healing", ["thaumaturgy"] = "thunder",
        ["bless"] = "buff", ["burning_hands"] = "fire", ["cure_wounds"] = "healing", ["detect_magic"] = "generic", ["faerie_fire"] = "radiant",
        ["false_life"] = "necrotic", ["guiding_bolt"] = "radiant", ["healing_word"] = "healing", ["inflict_wounds"] = "necrotic",
        ["mage_armor"] = "buff", ["magic_missile"] = "force", ["shield"] = "force", ["shield_of_faith"] = "buff", ["sleep"] = "debuff",
        ["thunderwave"] = "thunder", ["aid"] = "buff", ["hold_person"] = "debuff", ["lesser_restoration"] = "healing", ["misty_step"] = "teleport",
        ["scorching_ray"] = "fire", ["shatter"] = "thunder", ["spiritual_weapon"] = "force", ["fireball"] = "fire", ["lightning_bolt"] = "thunder",
        ["mass_healing_word"] = "healing", ["revivify"] = "healing",
        ["eldritch_blast"] = "force", ["hellish_rebuke"] = "fire", ["hex"] = "necrotic", ["mind_spike"] = "debuff", ["ray_of_enfeeblement"] = "necrotic", ["vampiric_touch"] = "necrotic",
        ["sorcerous_burst"] = "fire", ["chromatic_orb"] = "fire", ["web"] = "debuff", ["fear"] = "necrotic", ["blur"] = "buff", ["fly"] = "buff", ["stinking_cloud"] = "acid", ["grease"] = "acid",
        ["vicious_mockery"] = "debuff", ["dissonant_whispers"] = "debuff", ["charm_person"] = "debuff", ["hideous_laughter"] = "debuff", ["bane"] = "debuff", ["command"] = "debuff",
        ["suggestion"] = "debuff", ["hypnotic_pattern"] = "debuff", ["color_spray"] = "radiant", ["starry_wisp"] = "radiant", ["dancing_lights"] = "radiant", ["heroism"] = "buff", ["invisibility"] = "teleport", ["knock"] = "thunder",
    };

    /// <summary>fire, frost, radiant, necrotic, thunder, force, healing, buff, debuff, teleport, acid or generic.</summary>
    public static string SpellFamily(string? spellId)
    {
        string s = (spellId ?? "").ToLowerInvariant();
        if (SpellFamilies.TryGetValue(s, out var f)) return f;
        if (Any(s, "fire", "flame", "burn", "scorch", "heat")) return "fire";
        if (Any(s, "frost", "ice", "cold", "chill", "snow")) return "frost";
        if (Any(s, "heal", "cure", "restor", "reviv", "raise")) return "healing";
        if (Any(s, "thunder", "lightning", "shock", "storm", "shatter")) return "thunder";
        if (Any(s, "holy", "sacred", "divine", "radian", "light", "sun", "dawn")) return "radiant";
        if (Any(s, "necro", "death", "wither", "blight", "vampir", "inflict", "shadow")) return "necrotic";
        if (Any(s, "acid", "poison", "venom")) return "acid";
        if (Any(s, "teleport", "step", "door", "blink")) return "teleport";
        if (Any(s, "bless", "aid", "armor", "haste", "protect", "ward", "heroism", "guidance")) return "buff";
        if (Any(s, "hold", "sleep", "curse", "bane", "slow", "charm", "fear", "blind", "hex")) return "debuff";
        if (Any(s, "missile", "force", "blast", "hand", "weapon")) return "force";
        return "generic";
    }

    /// <summary>Spell family for a damage type, or "" for weapon damage types (bludgeoning, piercing, slashing).</summary>
    public static string DamageFamily(string? damageType) => (damageType ?? "").ToLowerInvariant() switch
    {
        "fire" => "fire", "cold" => "frost", "radiant" => "radiant", "necrotic" => "necrotic",
        "thunder" => "thunder", "lightning" => "thunder", "force" => "force", "acid" => "acid", "poison" => "acid", "psychic" => "debuff",
        _ => "",
    };

    static bool IsBoon(string condition) => condition is "invisible" or "blessed" or "hasted" or "hidden" or "concentrating";

    static string EquipMaterial(string item)
    {
        string i = item.ToLowerInvariant();
        return Any(i, "chain", "plate", "scale", "splint", "ring_mail", "breastplate", "helm", "shield") ? "metal" : Any(i, "robe", "cloak", "cloth", "padded", "hat") ? "cloth" : "leather";
    }

    static bool Any(string s, params string[] words)
    {
        foreach (var w in words) if (s.Contains(w, StringComparison.Ordinal)) return true;
        return false;
    }

    static string S(JsonObject d, string key)
    {
        try { return d.TryGetPropertyValue(key, out var n) && n is JsonValue v && v.TryGetValue<string>(out var s) ? s : ""; }
        catch { return ""; }
    }

    static bool B(JsonObject d, string key)
    {
        try { return d.TryGetPropertyValue(key, out var n) && n is JsonValue v && v.TryGetValue<bool>(out var b) && b; }
        catch { return false; }
    }

    static int I(JsonObject d, string key)
    {
        try
        {
            if (!d.TryGetPropertyValue(key, out var n) || n is not JsonValue v) return 0;
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<long>(out var l)) return (int)l;
            if (v.TryGetValue<double>(out var f)) return (int)f;
            return double.TryParse(n.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? (int)parsed : 0;
        }
        catch { return 0; }
    }

    static string FirstPartType(JsonObject d)
    {
        try { return d["parts"] is JsonArray a && a.Count > 0 && a[0] is JsonObject o ? S(o, "type") : ""; }
        catch { return ""; }
    }
}
