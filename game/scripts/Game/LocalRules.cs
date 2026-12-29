using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Dm.Core.Campaign;
using Dm.Core.Rules.Data;
using DmGame.UI;
using Godot;

namespace DmGame.Game;

/// <summary>
/// Rule names in the play language, for the screen only. The engine keeps its own English rulepack (ids, prompts,
/// saves and events never change); the client shows a display copy whose names come from
/// <c>rulepack/srd-5.2.1/i18n/{lang}.json</c>. Rules text (descriptions) stays in the SRD's English.
/// </summary>
public static class LocalRules
{
    sealed record Table(GamePacks Packs, Dictionary<string, string> ByEnglish);
    static readonly Dictionary<string, Table> Cache = new();
    static readonly object Gate = new();

    static bool Es => Loc.Language == "es";

    /// <summary>English or Spanish, by the interface language.</summary>
    public static string L(string en, string es) => Es ? es : en;

    /// <summary>The packs with names in the interface language (the same object when that is English).</summary>
    public static GamePacks Display(GamePacks packs) => Es ? Get(packs).Packs : packs;

    /// <summary>An English rule name as it arrives in events and action labels ("Longsword") in the interface language.</summary>
    public static string Name(GamePacks packs, string english) =>
        !Es || english.Length == 0 ? english : Get(packs).ByEnglish.TryGetValue(english, out var s) ? s : Word(english.ToLowerInvariant().Replace(' ', '_')) ?? english;

    /// <summary>A rules word by id (damage type, property, mastery, action), or null when there is no translation.</summary>
    public static string? Word(string id) => Es && EsWords.TryGetValue(id.ToLowerInvariant(), out var s) ? s : null;

    /// <summary>A damage type inside a sentence ("1d8 cortante").</summary>
    public static string Damage(string type) => Word(type) ?? type;

    static Table Get(GamePacks p)
    {
        lock (Gate)
        {
            string key = p.Root + "|" + Loc.Language;
            if (Cache.TryGetValue(key, out var t)) return t;
            var by = new Dictionary<string, string>();
            string dir = Path.Combine(p.Root, "rulepack", "srd-5.2.1"), file = Path.Combine(dir, "i18n", Loc.Language + ".json");
            var rules = p.Rules;
            try
            {
                var names = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(file))!;
                rules = Rulepack.LoadFrom(dir);   // a fresh copy: the engine's own is never touched
                void Apply<T>(string kind, IEnumerable<T> defs) where T : Record
                {
                    if (!names.TryGetValue(kind, out var map)) return;
                    foreach (var d in defs)
                        if (map.TryGetValue(d.Id, out var es)) { by.TryAdd(d.Name, es); d.Name = es; }
                }
                Apply("weapons", rules.Weapons.Values); Apply("armor", rules.Armor.Values); Apply("gear", rules.Gear.Values);
                Apply("spells", rules.Spells.Values); Apply("features", rules.Features.Values); Apply("monsters", rules.Monsters.Values);
                Apply("skills", rules.Skills.Values); Apply("conditions", rules.Conditions.Values); Apply("classes", rules.Classes.Values);
                Apply("species", rules.Species.Values); Apply("backgrounds", rules.Backgrounds.Values);
            }
            catch (Exception e) { GD.PushWarning($"LocalRules: {file}: {e.Message}"); }
            return Cache[key] = new Table(new GamePacks
            {
                Root = p.Root, Rules = rules, Catalog = p.Catalog, Tables = p.Tables, Names = p.Names, NameGenerator = p.NameGenerator, Predicates = p.Predicates,
                Knowledge = p.Knowledge, Policy = p.Policy, Charter = p.Charter, Vocabulary = p.Vocabulary, Tasks = p.Tasks, Drama = p.Drama,
            }, by);
        }
    }

    static readonly Dictionary<string, string> EsWords = new()
    {
        // damage
        ["acid"] = "ácido", ["bludgeoning"] = "contundente", ["cold"] = "frío", ["fire"] = "fuego", ["force"] = "fuerza", ["lightning"] = "relámpago", ["necrotic"] = "necrótico",
        ["piercing"] = "perforante", ["poison"] = "veneno", ["psychic"] = "psíquico", ["radiant"] = "radiante", ["slashing"] = "cortante", ["thunder"] = "trueno",
        // weapon properties and masteries
        ["ammunition"] = "munición", ["finesse"] = "sutil", ["heavy"] = "pesada", ["light"] = "ligera", ["loading"] = "recarga", ["reach"] = "alcance", ["thrown"] = "arrojadiza",
        ["two_handed"] = "a dos manos", ["versatile"] = "versátil", ["cleave"] = "hendir", ["graze"] = "rozar", ["nick"] = "mellar", ["push"] = "empujar", ["sap"] = "debilitar",
        ["slow"] = "ralentizar", ["topple"] = "derribar", ["vex"] = "molestar",
        // abilities
        ["strength"] = "Fuerza", ["dexterity"] = "Destreza", ["constitution"] = "Constitución", ["intelligence"] = "Inteligencia", ["wisdom"] = "Sabiduría", ["charisma"] = "Carisma",
        ["str"] = "Fuerza", ["dex"] = "Destreza", ["con"] = "Constitución", ["int"] = "Inteligencia", ["wis"] = "Sabiduría", ["cha"] = "Carisma",
        // skills and conditions (ids)
        ["acrobatics"] = "acrobacias", ["animal_handling"] = "trato con animales", ["arcana"] = "conocimiento arcano", ["athletics"] = "atletismo", ["deception"] = "engaño",
        ["history"] = "historia", ["insight"] = "perspicacia", ["intimidation"] = "intimidación", ["investigation"] = "investigación", ["medicine"] = "medicina", ["nature"] = "naturaleza",
        ["perception"] = "percepción", ["performance"] = "interpretación", ["persuasion"] = "persuasión", ["religion"] = "religión", ["sleight_of_hand"] = "juego de manos",
        ["stealth"] = "sigilo", ["survival"] = "supervivencia",
        ["blinded"] = "cegado", ["charmed"] = "hechizado", ["deafened"] = "ensordecido", ["exhaustion"] = "cansancio", ["frightened"] = "asustado", ["grappled"] = "agarrado",
        ["incapacitated"] = "incapacitado", ["invisible"] = "invisible", ["paralyzed"] = "paralizado", ["petrified"] = "petrificado", ["poisoned"] = "envenenado", ["prone"] = "derribado",
        ["restrained"] = "apresado", ["stunned"] = "aturdido", ["unconscious"] = "inconsciente",
        // actions
        ["attack"] = "atacar", ["dash"] = "correr", ["disengage"] = "destrabarse", ["dodge"] = "esquivar", ["help"] = "ayudar", ["hide"] = "esconderse", ["influence"] = "influir",
        ["magic"] = "magia", ["ready"] = "preparar", ["search"] = "buscar", ["study"] = "estudiar", ["utilize"] = "utilizar", ["grapple"] = "agarrar", ["shove"] = "empujar",
        ["unarmed_strike"] = "ataque sin armas", ["stand_up"] = "levantarse", ["drop_prone"] = "tirarse al suelo", ["escape_grapple"] = "zafarse", ["end_turn"] = "terminar turno",
        ["stabilize"] = "estabilizar", ["opportunity_attack"] = "ataque de oportunidad", ["move"] = "moverse", ["shield"] = "escudo",
        // parts of a roll
        ["proficiency"] = "competencia", ["advantage"] = "ventaja", ["disadvantage"] = "desventaja", ["cover"] = "cobertura", ["bless"] = "bendición", ["magic_bonus"] = "bono mágico",
        // areas
        ["sphere"] = "esfera", ["cone"] = "cono", ["cube"] = "cubo", ["line"] = "línea", ["cylinder"] = "cilindro", ["emanation"] = "emanación",
        // schools
        ["abjuration"] = "abjuración", ["conjuration"] = "conjuración", ["divination"] = "adivinación", ["enchantment"] = "encantamiento", ["evocation"] = "evocación",
        ["illusion"] = "ilusión", ["necromancy"] = "nigromancia", ["transmutation"] = "transmutación",
        // item kinds, cover, rests, sizes, types
        ["gear"] = "equipo", ["potion"] = "poción", ["scroll"] = "pergamino", ["tool"] = "herramienta", ["focus"] = "canalizador", ["pack"] = "paquete", ["treasure"] = "tesoro",
        ["half"] = "media", ["three_quarters"] = "tres cuartos", ["total"] = "total", ["short_rest"] = "descanso corto", ["long_rest"] = "descanso largo",
        ["simple"] = "sencillas", ["martial"] = "marciales", ["medium"] = "mediano", ["small"] = "pequeño", ["large"] = "grande", ["tiny"] = "diminuto", ["huge"] = "enorme",
        ["humanoid"] = "humanoide", ["beast"] = "bestia", ["undead"] = "muerto viviente", ["fey"] = "feérico", ["dragon"] = "dragón", ["giant"] = "gigante", ["construct"] = "autómata",
        ["monstrosity"] = "monstruosidad", ["fiend"] = "infernal", ["action"] = "acción", ["bonus"] = "acción adicional", ["bonus_action"] = "acción adicional", ["reaction"] = "reacción",
        ["common"] = "común", ["dwarvish"] = "enano", ["elvish"] = "élfico", ["halfling"] = "mediano", ["orc"] = "orco", ["goblin"] = "goblin", ["draconic"] = "dracónico",
    };
}
