using System.Collections.Generic;
using DmGame.UI.Models;

namespace DmGame.UI.Lab;

/// <summary>
/// Mock party data. Maren, Lorem and Dradra come from the showcase adventure; "Odalie Fenn", the lock chaplain,
/// is a lab invention so the bar has four members and the sheet has a spellcaster. Numbers follow SRD 5.2.1
/// builds (fighter 3 Champion, cleric 3 Life Domain) but were worked out by hand, not by the engine.
/// </summary>
public static partial class Mock
{
    public const string ChaplainId = "lab:chaplain";

    static SheetConditionVm Cond(string id, string name, string text, string duration, int page) => new(id, name, text, duration, $"SRD 5.2.1 p. {page}");
    static readonly SheetConditionVm Poisoned = Cond("poisoned", "Poisoned", "Disadvantage on attack rolls and ability checks.", "Until the end of her next turn", 187);
    static readonly SheetConditionVm Frightened = Cond("frightened", "Frightened", "Disadvantage on ability checks and attack rolls while the source of fear is in sight. Can't willingly move closer to it.", "Save ends (Wisdom DC 12)", 182);
    static readonly SheetConditionVm Blessed = Cond("blessed", "Bless", "Add 1d4 to attack rolls and saving throws.", "8 rounds", 113);
    static readonly SheetConditionVm ProneC = Cond("prone", "Prone", "Can only crawl. Disadvantage on attack rolls. Attacks from within 5 feet have Advantage against her; others have Disadvantage.", "Until she stands", 187);

    public static PartyBarVm PartyBar() => new(new List<PartyMemberVm>
    {
        new("pc.maren", "Maren", "pc.maren", "Fighter 3", 23, 28, 5, new[] { Blessed }, Inspiration: true, Selected: true, ActiveTurn: true),
        new("npc:reedcutter", "Lorem", "npc:reedcutter", "Rogue 3", 21, 21, CanLevelUp: true),
        new("npc:drover", "Dradra", "npc:drover", "Fighter 2", 0, 22, State: MemberState.Downed, DeathSuccesses: 1, DeathFailures: 2),
        new(ChaplainId, "Odalie", ChaplainId, "Cleric 3", 9, 27, 0, new[] { Poisoned, Frightened, Blessed, ProneC }, ConcentratingOn: "Bless"),
    });

    static SkillVm Sk(string id, string name, string ability, int bonus, int prof = 0) => new(id, name, ability, bonus, prof);

    public static CharacterSheetVm MarenSheet() => new(
        "pc.maren", "Maren Holt", "pc.maren", "Human", "Fighter", "Champion", 3, "Soldier",
        Xp: 1480, XpLevelStart: 900, XpNextLevel: 2700,
        Hp: 23, MaxHp: 28, TempHp: 5,
        Ac: 19, AcSource: "Chain Mail 16 · Shield +2 · Defense +1", Speed: 30, Initiative: 4, ProficiencyBonus: 2, PassivePerception: 13,
        HitDie: "d10", HitDiceLeft: 2, HitDiceMax: 3,
        Abilities: new AbilityVm[]
        {
            new("str", 17, 3, true, 5), new("dex", 14, 2, false, 2), new("con", 14, 2, true, 4),
            new("int", 8, -1, false, -1), new("wis", 12, 1, false, 1), new("cha", 10, 0, false, 0),
        },
        Skills: new[]
        {
            Sk("acrobatics", "Acrobatics", "dex", 2), Sk("animal_handling", "Animal Handling", "wis", 1), Sk("arcana", "Arcana", "int", -1),
            Sk("athletics", "Athletics", "str", 5, 1), Sk("deception", "Deception", "cha", 0), Sk("history", "History", "int", -1),
            Sk("insight", "Insight", "wis", 3, 1), Sk("intimidation", "Intimidation", "cha", 2, 1), Sk("investigation", "Investigation", "int", -1),
            Sk("medicine", "Medicine", "wis", 1), Sk("nature", "Nature", "int", -1), Sk("perception", "Perception", "wis", 3, 1),
            Sk("performance", "Performance", "cha", 0), Sk("persuasion", "Persuasion", "cha", 0), Sk("religion", "Religion", "int", -1),
            Sk("sleight_of_hand", "Sleight of Hand", "dex", 2), Sk("stealth", "Stealth", "dex", 2), Sk("survival", "Survival", "wis", 3, 1),
        },
        Attacks: new AttackVm[]
        {
            new("longsword", "Longsword", "weapon", 5, "1d8 + 3", "slashing", "5 ft", new[] { "Versatile (1d10)" }, "Sap", "On a hit, the target has Disadvantage on its next attack roll before the start of your next turn.", "action",
                "Melee weapon attack. Critical hit on a 19 or 20 (Improved Critical). Reroll the damage dice once per turn (Savage Attacker).", "SRD 5.2.1 p. 91"),
            new("handaxe", "Handaxe", "weapon", 5, "1d6 + 3", "slashing", "5 ft · 20/60", new[] { "Light", "Thrown" }, "Vex", "On a hit, you have Advantage on your next attack roll against that creature before the end of your next turn.", "action",
                "Melee or thrown weapon attack.", "SRD 5.2.1 p. 91"),
            new("light_crossbow", "Light Crossbow", "ranged", 4, "1d8 + 2", "piercing", "80/320 ft", new[] { "Loading", "Two-Handed", "Ammunition" }, "Slow", "On a hit that deals damage, the target's Speed is reduced by 10 feet until the start of your next turn.", "action",
                "Ranged weapon attack. Uses one bolt.", "SRD 5.2.1 p. 92"),
            new("unarmed", "Unarmed Strike", "unarmed", 5, "4", "bludgeoning", "5 ft", new[] { "Damage, Grapple or Shove" }, "", "", "action",
                "Instead of dealing damage you can grapple the target or shove it 5 feet or Prone (Strength or Dexterity save, DC 13).", "SRD 5.2.1 p. 190"),
        },
        Features: new FeatureVm[]
        {
            new("second_wind", "Second Wind", "Fighter", "As a Bonus Action, regain 1d10 + 3 Hit Points. You regain one use on a Short Rest and all uses on a Long Rest.", 2, 1, "Short Rest", "SRD 5.2.1 p. 47", "healing"),
            new("action_surge", "Action Surge", "Fighter", "On your turn, take one additional action, except the Magic action.", 1, 1, "Short Rest", "SRD 5.2.1 p. 48", "action"),
            new("tactical_mind", "Tactical Mind", "Fighter", "When you fail an ability check, expend a use of Second Wind to add 1d10 to the roll. If it still fails, the use is not expended.", 0, 0, "", "SRD 5.2.1 p. 48", "int"),
            new("fighting_style", "Fighting Style: Defense", "Fighter", "While wearing Light, Medium or Heavy armor, you gain +1 to Armor Class.", 0, 0, "", "SRD 5.2.1 p. 47", "shield"),
            new("weapon_mastery", "Weapon Mastery", "Fighter", "You use the mastery properties of three kinds of weapons: Longsword (Sap), Handaxe (Vex), Light Crossbow (Slow). Change one after a Long Rest.", 0, 0, "", "SRD 5.2.1 p. 47", "weapon"),
            new("improved_critical", "Improved Critical", "Champion", "Your attack rolls with weapons and Unarmed Strikes score a Critical Hit on a roll of 19 or 20.", 0, 0, "", "SRD 5.2.1 p. 49", "star"),
            new("remarkable_athlete", "Remarkable Athlete", "Champion", "Advantage on Initiative rolls and Strength (Athletics) checks. After you score a Critical Hit, move up to half your Speed without provoking Opportunity Attacks.", 0, 0, "", "SRD 5.2.1 p. 49", "dash"),
            new("resourceful", "Resourceful", "Human", "You gain Heroic Inspiration whenever you finish a Long Rest.", 0, 0, "", "SRD 5.2.1 p. 86", "inspiration"),
            new("skillful", "Skillful", "Human", "Proficiency in one skill of your choice: Insight.", 0, 0, "", "SRD 5.2.1 p. 86", "wis"),
            new("alert", "Alert", "Human · Origin feat", "Add your Proficiency Bonus to Initiative. After rolling Initiative you can swap with a willing ally.", 0, 0, "", "SRD 5.2.1 p. 87", "initiative"),
            new("savage_attacker", "Savage Attacker", "Soldier · Origin feat", "Once per turn when you hit with a weapon, roll the weapon's damage dice twice and use either roll.", 0, 0, "", "SRD 5.2.1 p. 87", "attack"),
        },
        Resources: new ResourceVm[]
        {
            new("second_wind", "Second Wind", 1, 2, "Short Rest", "healing", "Bonus Action: regain 1d10 + 3 Hit Points."),
            new("action_surge", "Action Surge", 1, 1, "Short Rest", "action", "One additional action on your turn."),
            new("hit_dice", "Hit Dice (d10)", 2, 3, "Long Rest", "d20", "Spend on a Short Rest: each restores 1d10 + 2 Hit Points."),
        },
        Conditions: new[] { Blessed },
        Proficiencies: new ProficiencyLineVm[]
        {
            new("Armor", "Light, Medium and Heavy armor; Shields"),
            new("Weapons", "Simple and Martial weapons"),
            new("Tools", "Dice set (gaming set)"),
            new("Languages", "Common, Pellish, Dwarvish"),
            new("Senses", "Passive Perception 13"),
            new("Background", "Soldier: Athletics, Intimidation; +2 Strength, +1 Constitution. Former caravan guard on Krorgada Stokkun's upriver run."),
        },
        Inspiration: true);

    static SpellVm Sp(string id, string name, int level, string school, string time, string range, string comp, string duration, string text, int page, bool conc = false, bool ritual = false, bool always = false) =>
        new(id, name, level, school, time, range, comp, duration, text, $"SRD 5.2.1 p. {page}", conc, ritual, always);

    public static IReadOnlyList<SpellVm> ChaplainSpells() => new[]
    {
        Sp("guidance", "Guidance", 0, "divination", "Action", "Touch", "V, S", "1 minute", "Choose a skill. Until the spell ends, the creature adds [b]1d4[/b] to any ability check using that skill.", 138, conc: true),
        Sp("light", "Light", 0, "evocation", "Action", "Touch", "V, M", "1 hour", "An object sheds Bright Light in a 20-foot radius and Dim Light for 20 feet more.", 144),
        Sp("sacred_flame", "Sacred Flame", 0, "evocation", "Action", "60 ft", "V, S", "Instantaneous", "The target makes a Dexterity save (DC 13) or takes [color=#ffe9a3]1d8 radiant[/color] damage. It gains no benefit from cover.", 159),
        Sp("bless", "Bless", 1, "enchantment", "Action", "30 ft", "V, S, M", "1 minute", "Up to three creatures add [b]1d4[/b] to attack rolls and saving throws.", 113, conc: true, always: true),
        Sp("cure_wounds", "Cure Wounds", 1, "abjuration", "Action", "Touch", "V, S", "Instantaneous", "A creature you touch regains [color=#7cc29a]2d8 + 3[/color] Hit Points (+5 more from Disciple of Life).", 121, always: true),
        Sp("guiding_bolt", "Guiding Bolt", 1, "evocation", "Action", "120 ft", "V, S", "1 round", "Ranged spell attack (+5). On a hit: [color=#ffe9a3]4d6 radiant[/color] damage, and the next attack roll against the target has Advantage.", 138),
        Sp("healing_word", "Healing Word", 1, "abjuration", "Bonus", "60 ft", "V", "Instantaneous", "A creature you can see regains [color=#7cc29a]2d4 + 3[/color] Hit Points.", 139),
        Sp("shield_of_faith", "Shield of Faith", 1, "abjuration", "Bonus", "60 ft", "V, S, M", "10 minutes", "A shimmering field grants a creature +2 to Armor Class.", 162, conc: true),
        Sp("aid", "Aid", 2, "abjuration", "Action", "30 ft", "V, S, M", "8 hours", "Up to three creatures gain 5 maximum and current Hit Points.", 107, always: true),
        Sp("hold_person", "Hold Person", 2, "enchantment", "Action", "60 ft", "V, S, M", "1 minute", "A Humanoid makes a Wisdom save (DC 13) or is Paralyzed. It repeats the save at the end of each of its turns.", 141, conc: true),
        Sp("lesser_restoration", "Lesser Restoration", 2, "abjuration", "Bonus", "Touch", "V, S", "Instantaneous", "End one condition on a creature: Blinded, Deafened, Paralyzed or Poisoned.", 144, always: true),
        Sp("spiritual_weapon", "Spiritual Weapon", 2, "evocation", "Bonus", "60 ft", "V, S", "1 minute", "A floating weapon makes a melee spell attack: [color=#c7a3f5]1d8 + 3 force[/color]. Move it 20 feet and attack again as a Bonus Action on later turns.", 165, conc: true),
    };

    public static CharacterSheetVm ChaplainSheet() => new(
        ChaplainId, "Odalie Fenn", ChaplainId, "Dwarf", "Cleric", "Life Domain", 3, "Acolyte",
        Xp: 1480, XpLevelStart: 900, XpNextLevel: 2700,
        Hp: 9, MaxHp: 27, TempHp: 0,
        Ac: 18, AcSource: "Chain Mail 16 · Shield +2", Speed: 30, Initiative: -1, ProficiencyBonus: 2, PassivePerception: 13,
        HitDie: "d8", HitDiceLeft: 3, HitDiceMax: 3,
        Abilities: new AbilityVm[]
        {
            new("str", 14, 2, false, 2), new("dex", 8, -1, false, -1), new("con", 14, 2, false, 2),
            new("int", 10, 0, false, 0), new("wis", 16, 3, true, 5), new("cha", 12, 1, true, 3),
        },
        Skills: new[]
        {
            Sk("acrobatics", "Acrobatics", "dex", -1), Sk("animal_handling", "Animal Handling", "wis", 3), Sk("arcana", "Arcana", "int", 0),
            Sk("athletics", "Athletics", "str", 2), Sk("deception", "Deception", "cha", 1), Sk("history", "History", "int", 2, 1),
            Sk("insight", "Insight", "wis", 5, 1), Sk("intimidation", "Intimidation", "cha", 1), Sk("investigation", "Investigation", "int", 0),
            Sk("medicine", "Medicine", "wis", 5, 1), Sk("nature", "Nature", "int", 0), Sk("perception", "Perception", "wis", 3),
            Sk("performance", "Performance", "cha", 1), Sk("persuasion", "Persuasion", "cha", 1), Sk("religion", "Religion", "int", 5, 2),
            Sk("sleight_of_hand", "Sleight of Hand", "dex", -1), Sk("stealth", "Stealth", "dex", -1), Sk("survival", "Survival", "wis", 3),
        },
        Attacks: new AttackVm[]
        {
            new("mace", "Mace", "weapon", 4, "1d6 + 2", "bludgeoning", "5 ft", new string[0], "", "", "action", "Melee weapon attack.", "SRD 5.2.1 p. 91"),
        },
        Features: new FeatureVm[]
        {
            new("channel_divinity", "Channel Divinity", "Cleric", "Divine Spark: heal or harm one creature within 30 feet for 1d8 + 3. Turn Undead: each Undead within 30 feet makes a Wisdom save or is Frightened and Incapacitated for 1 minute.", 2, 1, "Short Rest", "SRD 5.2.1 p. 37", "radiant"),
            new("divine_order", "Divine Order: Protector", "Cleric", "Trained for battle: proficiency with Martial weapons and Heavy armor.", 0, 0, "", "SRD 5.2.1 p. 37", "shield"),
            new("disciple_of_life", "Disciple of Life", "Life Domain", "When a spell you cast with a spell slot restores Hit Points, the creature regains additional Hit Points equal to 2 + the slot's level.", 0, 0, "", "SRD 5.2.1 p. 40", "healing"),
            new("preserve_life", "Preserve Life", "Life Domain", "Channel Divinity: restore 15 Hit Points divided among Bloodied creatures within 30 feet, to no more than half their maximum.", 0, 0, "", "SRD 5.2.1 p. 40", "healing"),
        },
        Resources: new ResourceVm[]
        {
            new("channel_divinity", "Channel Divinity", 1, 2, "Short Rest", "radiant", "Divine Spark, Turn Undead or Preserve Life."),
            new("hit_dice", "Hit Dice (d8)", 3, 3, "Long Rest", "d20", "Spend on a Short Rest: each restores 1d8 + 2 Hit Points."),
        },
        Conditions: new[] { Poisoned, Frightened, ProneC },
        Proficiencies: new ProficiencyLineVm[]
        {
            new("Armor", "Light, Medium and Heavy armor; Shields"),
            new("Weapons", "Simple and Martial weapons"),
            new("Tools", "Calligrapher's supplies"),
            new("Languages", "Common, Dwarvish, Celestial"),
            new("Senses", "Darkvision 120 ft · Passive Perception 13"),
        },
        Spellcasting: new SpellcastingVm("wis", 13, 5, 5, 6,
            new[] { new SpellSlotsVm(1, 4, 2), new SpellSlotsVm(2, 2, 1) }, ChaplainSpells()),
        ConcentratingOn: "Bless", Exhaustion: 1);

    static ItemVm It(string id, string name, string cat, string icon, string rarity, int qty, string type, string text, string[] props, float lb, string value, int page = 0,
        string slot = "", string[]? fits = null, bool usable = false, bool attune = false, bool attuned = false, bool isNew = false) =>
        new(id, name, cat, icon, rarity, qty, type, text, props, lb, value, page > 0 ? $"SRD 5.2.1 p. {page}" : "", slot, fits, usable, attune, attuned, isNew);

    public static InventoryVm MarenInventory()
    {
        var items = new List<ItemVm>
        {
            It("longsword", "Longsword", "weapon", "weapon", "common", 1, "Martial melee weapon", "1d8 slashing. Held in two hands it deals 1d10.", new[] { "Versatile (1d10)", "Mastery: Sap" }, 3, "15 gp", 91, "main_hand", new[] { "main_hand" }),
            It("shield", "Shield", "armor", "shield", "common", 1, "Shield", "+2 to Armor Class while held. Takes the Utilize action to don or doff.", new[] { "+2 AC" }, 6, "10 gp", 92, "off_hand", new[] { "off_hand" }),
            It("chain_mail", "Chain Mail", "armor", "armor", "common", 1, "Heavy armor", "Armor Class 16. Disadvantage on Dexterity (Stealth) checks.", new[] { "AC 16", "Str 13", "Stealth Disadvantage" }, 55, "75 gp", 92, "armor", new[] { "armor" }),
            It("boots_winterlands", "Boots of the Winterlands", "armor", "speed", "uncommon", 1, "Wondrous item", "Resistance to Cold damage. You ignore Difficult Terrain created by ice or snow, and tolerate temperatures of 0 degrees Fahrenheit or lower without protection.", new[] { "Cold resistance", "Ice-sure" }, 1, "400 gp", 212, "feet", new[] { "feet" }, attune: true, attuned: true),
            It("wool_cloak", "Borrowed Wool Cloak", "gear", "", "common", 1, "Clothing", "Thick, grey, and smelling faintly of goose. Somebody will want it back.", new string[0], 4, "1 gp", 0, "cloak", new[] { "cloak" }),
            It("lodge_signet", "Lodge Signet", "treasure", "ring", "common", 1, "Ring", "Pewter ring of the caravan guards' lodge. Arrears: six silver, or a night's duty on the ramps.", new string[0], 0, "2 sp", 0, "ring1", new[] { "ring1", "ring2" }),
            It("bolts", "Crossbow Bolts", "weapon", "ammo", "common", 20, "Ammunition", "Ammunition for a crossbow. After a fight you can recover half of what you shot.", new[] { "Ammunition" }, 0.075f, "1 gp per 20", 92, "ammo", new[] { "ammo" }),
            It("handaxe", "Handaxe", "weapon", "bludgeoning", "common", 2, "Simple melee weapon", "1d6 slashing. Can be thrown (20/60 ft).", new[] { "Light", "Thrown", "Mastery: Vex" }, 2, "5 gp", 91, "", new[] { "main_hand", "off_hand" }),
            It("light_crossbow", "Light Crossbow", "weapon", "ranged", "common", 1, "Simple ranged weapon", "1d8 piercing, range 80/320 ft.", new[] { "Loading", "Two-Handed", "Mastery: Slow" }, 5, "25 gp", 92, "", new[] { "main_hand" }),
            It("potion_healing", "Potion of Healing", "potion", "potion", "common", 2, "Potion", "Drink as a Bonus Action to regain [color=#7cc29a]2d4 + 2[/color] Hit Points.", new[] { "Bonus Action" }, 0.5f, "50 gp", 236, usable: true),
            It("potion_climbing", "Potion of Climbing", "potion", "potion", "common", 1, "Potion", "For 1 hour you gain a Climb Speed equal to your Speed and Advantage on Strength (Athletics) checks to climb.", new[] { "Bonus Action", "1 hour" }, 0.5f, "75 gp", 236, usable: true, isNew: true),
            It("letter", "Krorgada's Letter", "quest_item", "scroll", "quest", 1, "Letter", "\"A guard's place on the upriver leg, if you still want honest work. Come to the moorings. Bring your own boots.\" Her sledges have stood loaded for nine days.", new string[0], 0, "—", 0, usable: true),
            It("arrears", "Notice of Arrears", "quest_item", "scroll", "quest", 1, "Lodge paper", "Rule nine: arrears are a stain upon the member. Six silver, or a night's duty on the disputed ramps.", new string[0], 0, "—"),
            It("dumplings", "Barta's Dumplings", "gear", "food", "common", 3, "Food, wrapped in a cloth", "Still warm. You did not ask for them and were not allowed to pay.", new string[0], 0.5f, "priceless"),
            It("socks", "New Wool Socks", "gear", "speed", "common", 1, "Gift", "Found in your boots this morning. Every drover got a pair.", new string[0], 0.2f, "3 cp", 0, isNew: true),
            It("rope", "Hempen Rope", "gear", "link", "common", 1, "Adventuring gear, 50 ft", "As a Utilize action, tie a knot (DC 10 Sleight of Hand). Bursts with a DC 20 Strength (Athletics) check.", new[] { "50 ft" }, 5, "1 gp", 95, usable: true),
            It("torch", "Torch", "gear", "burning", "common", 5, "Adventuring gear", "Burns for 1 hour: Bright Light 20 ft, Dim Light 20 ft more. As a weapon it deals 1 fire damage.", new[] { "1 hour" }, 1, "1 cp", 97, usable: true),
            It("rations", "Rations", "gear", "food", "common", 4, "Adventuring gear, 1 day", "Dry travel food: jerky, dried fruit, hardtack and nuts.", new string[0], 2, "5 sp", 96, usable: true),
            It("ice_nails", "Ice-Nails", "gear", "tool", "common", 8, "Ox shoeing nails", "Spiked nails for shoeing oxen on ice. Somebody has been shoeing by lamplight.", new string[0], 0.1f, "2 cp", 0, isNew: true),
            It("quartz", "Smoky Quartz", "treasure", "treasure", "common", 1, "Gemstone", "A thumbnail of clouded grey stone, cut square.", new string[0], 0, "50 gp"),
            It("crowbar", "Crowbar", "gear", "tool", "common", 1, "Adventuring gear", "Advantage on Strength checks where leverage can be applied.", new[] { "Leverage" }, 5, "2 gp", 94, usable: true),
        };
        var slots = new List<EquipSlotVm>
        {
            new("head", null), new("cloak", "wool_cloak"), new("armor", "chain_mail"), new("hands", null),
            new("amulet", null), new("ring1", "lodge_signet"), new("ring2", null), new("feet", "boots_winterlands"),
            new("main_hand", "longsword"), new("off_hand", "shield"), new("ammo", "bolts"),
        };
        return new InventoryVm("pc.maren", "Maren Holt", "pc.maren", "Fighter 3", items, slots, new CoinsVm(0, 14, 0, 23, 41), 102.5f, 255, 1, 3, 19);
    }

    static KeyValuePair<string, string> Kv(string k, string v) => new(k, v);

    public static LevelUpVm MarenLevelUp() => new(
        "pc.maren", "Maren Holt", "pc.maren", "Fighter", 3, 4,
        HpGained: 9, HpDetail: "d10 → 7, +2 Constitution", NewMaxHp: 37,
        Changes: new[] { Kv("Hit Dice", "4d10"), Kv("Second Wind", "3 uses"), Kv("Masteries", "4 weapons") },
        NewFeatures: new FeatureVm[]
        {
            new("asi", "Ability Score Improvement", "Fighter 4", "You gain the Ability Score Improvement feat or another feat of your choice for which you qualify.", 0, 0, "", "SRD 5.2.1 p. 48", "level_up"),
            new("second_wind", "Second Wind", "Fighter 4", "You can now use Second Wind three times between Long Rests.", 0, 0, "", "SRD 5.2.1 p. 47", "healing"),
            new("weapon_mastery", "Weapon Mastery", "Fighter 4", "You can use the mastery properties of a fourth kind of weapon.", 0, 0, "", "SRD 5.2.1 p. 47", "weapon"),
        },
        Groups: new LevelUpGroupVm[]
        {
            new("asi", "asi", "Ability Score Improvement", "Raise one ability by 2, or two abilities by 1 each. Click twice for +2.", new LevelUpOptionVm[]
            {
                new("str", "Strength", "17", "str", ""), new("dex", "Dexterity", "14", "dex", ""), new("con", "Constitution", "14", "con", ""),
                new("int", "Intelligence", "8", "int", ""), new("wis", "Wisdom", "12", "wis", ""), new("cha", "Charisma", "10", "cha", ""),
            }, 2, "", true),
            new("feat", "feat", "…or a feat instead", "", new LevelUpOptionVm[]
            {
                new("grappler", "Grappler", "General feat · +1 Str or Dex", "unarmed", "Punch and Grab: when you hit with an Unarmed Strike you can deal damage and grapple. Advantage on attacks against a creature you have Grappled. No extra movement cost to move it.", "SRD 5.2.1 p. 87"),
                new("fs_great_weapon", "Great Weapon Fighting", "Fighting Style feat", "weapon", "When you roll damage with a two-handed melee weapon, treat any 1 or 2 on a damage die as a 3.", "SRD 5.2.1 p. 88"),
                new("fs_archery", "Archery", "Fighting Style feat", "ranged", "You gain a +2 bonus to attack rolls you make with Ranged weapons.", "SRD 5.2.1 p. 88"),
            }, 1, "asi"),
            new("mastery", "mastery", "Fourth weapon mastery", "", new LevelUpOptionVm[]
            {
                new("greatsword", "Greatsword", "Graze", "weapon", "If your attack misses, the target still takes damage equal to your Strength modifier.", "SRD 5.2.1 p. 90"),
                new("battleaxe", "Battleaxe", "Topple", "weapon", "On a hit, the target makes a Constitution save (DC 13) or falls Prone.", "SRD 5.2.1 p. 90"),
                new("pike", "Pike", "Push", "weapon", "On a hit, push a Large or smaller target up to 10 feet straight away from you.", "SRD 5.2.1 p. 90"),
                new("shortsword", "Shortsword", "Vex", "weapon", "On a hit, you have Advantage on your next attack roll against that creature.", "SRD 5.2.1 p. 90"),
            }, 1),
        });
}
