using System.Collections.Generic;
using DmGame.UI.Models;

namespace DmGame.UI.Lab;

public static partial class Mock
{
    static CombatConditionVm Cond(string id, string name, string desc, int rounds = 0) => new(id, name, desc, rounds);

    /// <summary>The reed-lane fight: Maren, Lorem and Dradra against two wolves and the Company Bailiff, round 2.</summary>
    public static InitiativeVm CombatInitiative(string activeId = "pc.maren", int round = 2) => new(round, activeId, new List<CombatantVm>
    {
        new("npc:reedcutter", "Lorem Nerholt", "npc:reedcutter", "party", 19, 17, 21, 0, "", true, Conditions: new[] { Cond("hasted", "Hidden", "Unseen in the reeds: Advantage on his next attack.") }),
        new("m.wolf2", "Grey Wolf", "m.wolf2", "hostile", 17, HpBand: "hurt", Conditions: new[] { Cond("prone", "Prone", "Attacks within 5 ft have Advantage against it.") }),
        new("pc.maren", "Maren Holt", "pc.maren", "party", 14, 23, 31, 5, "", true, PlayerControlled: true),
        new("m.tough", "Company Bailiff", "m.tough", "hostile", 12, HpBand: "unhurt", Surprised: false),
        new("npc:drover", "Dradra Gorruld", "npc:drover", "party", 9, 9, 28, 0, "", true, Conditions: new[] { Cond("poisoned", "Poisoned", "Disadvantage on attack rolls and ability checks.", 2) }),
        new("m.wolf1", "Reed Wolf", "m.wolf1", "hostile", 8, HpBand: "near_death", Conditions: new[] { Cond("frightened", "Frightened", "Disadvantage while Dradra is in sight.", 1) }),
        new("npc:census_taker", "Grag Vorkad", "npc:census_taker", "neutral", 4, HpBand: "unhurt", Surprised: true),
        new("m.wolf3", "Lame Wolf", "m.wolf1", "hostile", 3, Dead: true),
    });


    public static ActionBarVm CombatFighterBar(string selected = "") => new(
        "pc.maren", "Maren Holt", "pc.maren", ActionBarMode.PlayerTurn, "", true, true, true, 20, 30, 0,
        new List<ActionSlotVm>
        {
            new("attack:longsword", "Longsword", "attack", "attack", "action", true, "", 1, Subtitle: "Melee weapon · Action · 5 ft",
                Preview: "[b]+5[/b] to hit  ·  [b]1d8 + 3[/b] slashing (1d10 + 3 two-handed)", RulesText: "Versatile. Mastery — Sap: on a hit, the target has Disadvantage on its next attack roll before your next turn.", Citation: "SRD 5.2.1 p. 91", TargetCount: 2),
            new("attack:handaxe", "Handaxe (thrown)", "ranged", "attack", "action", true, "", 2, Subtitle: "Thrown weapon · Action · 20/60 ft",
                Preview: "[b]+5[/b] to hit  ·  [b]1d6 + 3[/b] slashing", RulesText: "Light, Thrown. Mastery — Vex: on a hit you have Advantage on your next attack against that target.", Citation: "SRD 5.2.1 p. 90", TargetCount: 3),
            new("attack:shove", "Shove", "shove", "attack", "action", true, "", 0, Subtitle: "Unarmed strike · Action · 5 ft",
                Preview: "Target makes a [b]Strength or Dexterity save vs DC 13[/b].", RulesText: "On a failure, push it 5 ft away or knock it Prone. Target can be at most one size larger than you.", Citation: "SRD 5.2.1 p. 15", TargetCount: 2),
            new("attack:grapple", "Grapple", "grapple", "attack", "action", false, "You need a free hand: you are holding a longsword and a shield.", 0, Subtitle: "Unarmed strike · Action · 5 ft",
                Preview: "Target makes a [b]Strength or Dexterity save vs DC 13[/b] or is Grappled.", Citation: "SRD 5.2.1 p. 15"),
            new("feature:second_wind", "Second Wind", "healing", "feature", "bonus", true, "", 3, 2, 3, "Fighter feature · Bonus action",
                "Regain [b]1d10 + 3[/b] hit points.", "", "SRD 5.2.1 p. 46", Tint: "healing"),
            new("feature:action_surge", "Action Surge", "feature", "feature", "free", true, "", 4, 1, 1, "Fighter feature · Free, once per rest",
                "Take one additional action this turn (not the Magic action).", "", "SRD 5.2.1 p. 46", Tint: "radiant"),
            new("dash", "Dash", "dash", "common", "action", true, "", 5, Subtitle: "Action", Preview: "Gain extra movement equal to your Speed ([b]+30 ft[/b]) this turn.", Citation: "SRD 5.2.1 p. 9"),
            new("disengage", "Disengage", "disengage", "common", "action", true, "", 6, Subtitle: "Action", Preview: "Your movement doesn't provoke Opportunity Attacks for the rest of the turn.", Citation: "SRD 5.2.1 p. 9"),
            new("dodge", "Dodge", "dodge", "common", "action", true, "", 7, Subtitle: "Action", Preview: "Until your next turn, attack rolls against you have Disadvantage and you make Dexterity saves with Advantage.", Citation: "SRD 5.2.1 p. 9"),
            new("help", "Help", "help", "common", "action", true, "", 8, Subtitle: "Action · 5 ft", Preview: "Give an ally Advantage on the next attack against an enemy within 5 ft of you, or assist an ability check.", Citation: "SRD 5.2.1 p. 9"),
            new("hide", "Hide", "hide", "common", "action", false, "The Grey Wolf can see you clearly: you need cover or heavy obscurement first.", 0, Subtitle: "Action", Preview: "Dexterity (Stealth) check, DC 15.", Citation: "SRD 5.2.1 p. 9"),
            new("search", "Search", "search", "common", "action", true, "", 0, Subtitle: "Action", Preview: "Wisdom check to notice something that isn't obvious.", Citation: "SRD 5.2.1 p. 9"),
            new("study", "Study", "study", "common", "action", true, "", 0, Subtitle: "Action", Preview: "Intelligence check to recall or deduce.", Citation: "SRD 5.2.1 p. 9"),
            new("influence", "Influence", "influence", "common", "action", true, "", 0, Subtitle: "Action", Preview: "Charisma or Wisdom check to sway a creature. Or just say it in the bar above.", Citation: "SRD 5.2.1 p. 9"),
            new("ready", "Ready", "ready", "common", "action", true, "", 0, Subtitle: "Action", Preview: "Prepare an action and a trigger; it uses your Reaction when it fires.", Citation: "SRD 5.2.1 p. 9"),
            new("item:potion_healing", "Potion of Healing", "potion", "item", "bonus", true, "", 9, 2, 2, "Potion · Bonus action", "Regain [b]2d4 + 2[/b] hit points.", "", "SRD 5.2.1 p. 240", Tint: "healing"),
            new("item:torch", "Torch", "burning", "item", "action", false, "No free hand to light it.", 0, 1, 1, "Gear · Utilize", "Sheds bright light for 20 ft.", "", "", Tint: "fire"),
        }, null, true, "", selected);

    public static ActionBarVm CombatCasterBar(string selected = "") => new(
        "npc:umpire", "Dollock Fullerworth", "npc:umpire", ActionBarMode.PlayerTurn, "", true, false, true, 30, 30, 0,
        new List<ActionSlotVm>
        {
            new("attack:mace", "Mace", "bludgeoning", "attack", "action", true, "", 1, Subtitle: "Melee weapon · Action · 5 ft", Preview: "[b]+4[/b] to hit  ·  [b]1d6 + 2[/b] bludgeoning", Citation: "SRD 5.2.1 p. 90"),
            new("attack:unarmed", "Unarmed strike", "unarmed", "attack", "action", true, "", 0, Subtitle: "Action · 5 ft", Preview: "[b]+4[/b] to hit  ·  [b]3[/b] bludgeoning, or Grapple, or Shove"),
            new("magic:sacred_flame", "Sacred Flame", "evocation", "spell", "action", true, "", 2, Subtitle: "Evocation cantrip · Action · 60 ft", Preview: "Dexterity save vs [b]DC 13[/b] or [b]1d8[/b] radiant. No benefit from cover.", Citation: "SRD 5.2.1 p. 158", SpellLevel: 0, Tint: "radiant"),
            new("magic:guidance", "Guidance", "divination", "spell", "action", true, "", 3, Subtitle: "Divination cantrip · Action · Touch", Preview: "+1d4 to one ability check of a chosen skill.", SpellLevel: 0, Concentration: true, Tint: "cold"),
            new("magic:light", "Light", "sun", "spell", "action", true, "", 0, Subtitle: "Evocation cantrip · Action · Touch", Preview: "An object sheds bright light for 20 ft for 1 hour.", SpellLevel: 0, Tint: "radiant"),
            new("magic:thaumaturgy", "Thaumaturgy", "transmutation", "spell", "action", true, "", 0, Subtitle: "Transmutation cantrip · Action · 30 ft", Preview: "A minor wonder: a booming voice, a tremor, flickering flames.", SpellLevel: 0, Tint: "thunder"),
            new("magic:guiding_bolt", "Guiding Bolt", "evocation", "spell", "action", true, "", 4, Subtitle: "Level 1 evocation · Action · 120 ft",
                Preview: "Ranged spell attack [b]+5[/b]. On a hit: [color=#ffe9a3][b]4d6 radiant[/b][/color] and the next attack roll against the target has Advantage.", RulesText: "Using a higher-level slot adds 1d6 per level above 1.", Citation: "SRD 5.2.1 p. 131", SpellLevel: 1, Tint: "radiant", TargetCount: 3),
            new("magic:bless", "Bless", "enchantment", "spell", "action", true, "", 0, Subtitle: "Level 1 enchantment · Action · 30 ft", Preview: "Up to three creatures add [b]1d4[/b] to attack rolls and saving throws.", Citation: "SRD 5.2.1 p. 113", SpellLevel: 1, Concentration: true, Tint: "radiant"),
            new("magic:cure_wounds", "Cure Wounds", "abjuration", "spell", "action", true, "", 0, Subtitle: "Level 1 abjuration · Action · Touch", Preview: "A creature you touch regains [b]2d8 + 3[/b] hit points.", Citation: "SRD 5.2.1 p. 121", SpellLevel: 1, Tint: "healing"),
            new("magic:healing_word", "Healing Word", "abjuration", "spell", "bonus", false, "You have already used your Bonus Action this turn.", 0, Subtitle: "Level 1 abjuration · Bonus action · 60 ft", Preview: "A creature you can see regains [b]2d4 + 3[/b] hit points.", Citation: "SRD 5.2.1 p. 133", SpellLevel: 1, Tint: "healing"),
            new("magic:shield_of_faith", "Shield of Faith", "abjuration", "spell", "bonus", false, "You have already used your Bonus Action this turn.", 0, Subtitle: "Level 1 abjuration · Bonus action · 60 ft", Preview: "+2 AC for up to 10 minutes.", SpellLevel: 1, Concentration: true),
            new("magic:detect_magic", "Detect Magic", "divination", "spell", "action", true, "", 0, Subtitle: "Level 1 divination · Action · Self", Preview: "Sense magic within 30 ft for 10 minutes.", SpellLevel: 1, Concentration: true, Ritual: true, Tint: "cold"),
            new("magic:hold_person", "Hold Person", "enchantment", "spell", "action", true, "", 0, Subtitle: "Level 2 enchantment · Action · 60 ft", Preview: "Wisdom save vs [b]DC 13[/b] or Paralyzed; repeats the save each turn.", Citation: "SRD 5.2.1 p. 135", SpellLevel: 2, Concentration: true, Tint: "psychic"),
            new("magic:spiritual_weapon", "Spiritual Weapon", "evocation", "spell", "bonus", false, "You have already used your Bonus Action this turn.", 0, Subtitle: "Level 2 evocation · Bonus action · 60 ft", Preview: "Melee spell attack [b]+5[/b]: [b]1d8 + 3[/b] force.", SpellLevel: 2, Concentration: true, Tint: "force"),
            new("magic:lesser_restoration", "Lesser Restoration", "abjuration", "spell", "bonus", false, "You have already used your Bonus Action this turn.", 0, Subtitle: "Level 2 abjuration · Bonus action · Touch", Preview: "End one condition: Blinded, Deafened, Paralyzed or Poisoned.", SpellLevel: 2),
            new("magic:aid", "Aid", "abjuration", "spell", "action", false, "No level 2 slots left.", 0, Subtitle: "Level 2 abjuration · Action · 30 ft", Preview: "Three creatures gain 5 maximum and current hit points for 8 hours.", SpellLevel: 2, Tint: "healing"),
            new("feature:channel_divinity", "Channel Divinity", "blessed", "feature", "action", true, "", 5, 1, 2, "Cleric feature · Magic action", "Divine Spark: heal or harm [b]1d8 + 3[/b] within 30 ft. Or Turn Undead.", "", "SRD 5.2.1 p. 37", Tint: "radiant"),
            new("dash", "Dash", "dash", "common", "action", true, "", 6), new("disengage", "Disengage", "disengage", "common", "action", true, "", 7),
            new("dodge", "Dodge", "dodge", "common", "action", true, "", 8), new("help", "Help", "help", "common", "action", true, "", 9),
            new("hide", "Hide", "hide", "common", "action", true), new("search", "Search", "search", "common", "action", true),
            new("study", "Study", "study", "common", "action", true), new("ready", "Ready", "ready", "common", "action", true),
        },
        new List<CombatSpellSlotsVm> { new(1, 3, 4), new(2, 0, 2) }, true, "Bless", selected);

    public static CombatLogVm CombatLogMock() => new(new List<CombatLogEntryVm>
    {
        new("l1", 1, "Lorem Nerholt", "attack", "party", "[b]Lorem[/b] slings a stone at the [b]Lame Wolf[/b] from the reeds — 11 bludgeoning", "crit",
            new LogRollVm("Attack roll · sling", 20, 12, "advantage", new[] { new LogModVm("DEX", 3), new LogModVm("Proficiency", 2) }, 25, "AC", 12, true, true, "hidden from the target"),
            new[] { new LogDamageVm("2d4", new[] { 3, 4 }, 3, 10, "bludgeoning", "dice doubled on a critical hit"), new LogDamageVm("1d6", new[] { 1 }, 0, 1, "piercing", "Sneak Attack") }, "attack_rolls", "Attack rolls · SRD p. 12"),
        new("l2", 1, "Lorem Nerholt", "condition", "party", "The [b]Lame Wolf[/b] drops and does not get up", ""),
        new("l3", 1, "Grey Wolf", "attack", "hostile", "The [b]Grey Wolf[/b] bites [b]Dradra[/b] — 7 piercing", "hit",
            new LogRollVm("Attack roll · bite", 13, 0, "normal", new[] { new LogModVm("STR", 3), new LogModVm("Proficiency", 2) }, 18, "AC", 14, true),
            new[] { new LogDamageVm("1d10", new[] { 4 }, 3, 7, "piercing") }, "attack_rolls", "Attack rolls · SRD p. 12"),
        new("l4", 1, "Grey Wolf", "save", "party", "[b]Dradra[/b] keeps her feet against the pull", "saved",
            new LogRollVm("Strength save · Dradra", 15, 0, "normal", new[] { new LogModVm("STR", 3) }, 18, "DC", 13, true), null, "prone", "Prone · SRD p. 186"),
        new("l5", 1, "Company Bailiff", "attack", "hostile", "The [b]Company Bailiff[/b] swings a cudgel at [b]Maren[/b]", "miss",
            new LogRollVm("Attack roll · cudgel", 6, 0, "normal", new[] { new LogModVm("STR", 2), new LogModVm("Proficiency", 2) }, 10, "AC", 18, false)),
        new("l6", 1, "Dradra Gorruld", "save", "party", "[b]Dradra[/b] is bitten by something that was in the wolf's mouth first", "failed",
            new LogRollVm("Constitution save · Dradra", 4, 0, "normal", new[] { new LogModVm("CON", 2) }, 6, "DC", 11, false), null, "poisoned", "Poisoned · SRD p. 186"),
        new("l7", 1, "Dradra Gorruld", "condition", "party", "[b]Dradra[/b] is [b]Poisoned[/b] for 3 rounds", ""),
        new("l8", 2, "Lorem Nerholt", "other", "party", "[b]Lorem[/b] skates wide and [b]hides[/b] in the reed wall (Stealth 19)", ""),
        new("l9", 2, "Grey Wolf", "attack", "hostile", "The [b]Grey Wolf[/b] lunges at [b]Maren[/b] — turned on her shield", "miss",
            new LogRollVm("Attack roll · bite", 11, 0, "normal", new[] { new LogModVm("STR", 3), new LogModVm("Proficiency", 2) }, 16, "AC", 18, false)),
        new("l10", 2, "Maren Holt", "attack", "party", "[b]Maren[/b] hits the [b]Grey Wolf[/b] with her longsword — 9 slashing", "hit",
            new LogRollVm("Attack roll · longsword", 14, 6, "advantage", new[] { new LogModVm("STR", 3), new LogModVm("Proficiency", 2) }, 19, "AC", 13, true, false, "target is Prone, within 5 ft"),
            new[] { new LogDamageVm("1d8", new[] { 6 }, 3, 9, "slashing") }, "attack_rolls", "Attack rolls · SRD p. 12", "Sap: the Grey Wolf has Disadvantage on its next attack roll."),
        new("l11", 2, "Maren Holt", "condition", "party", "The [b]Grey Wolf[/b] is [b]Sapped[/b] until Maren's next turn", ""),
    });

    public static TargetPreviewVm CombatPreview() => new("Grey Wolf", "hostile", "attack", 5, 13, 88, 10, "advantage", "", 0, "1d8 + 3", "slashing", 7.5f, "hurt",
        new[] { "Target is Prone and within 5 ft", "No cover" }, new[] { "Sap: Disadvantage on its next attack" });

    public static ReactionPromptVm CombatReaction() => new("uncanny_dodge", "Uncanny Dodge", "dodge", "Lorem Nerholt", "npc:reedcutter",
        "The Company Bailiff's cudgel comes round low and fast as Lorem skates past him.",
        "Cudgel: d20 [b]13[/b] + 4 = [b]17[/b] vs your AC [b]14[/b] — it [color=#d0584c][b]hits[/b][/color] for [b]8[/b] bludgeoning.",
        "Halve the damage of this attack: you take [color=#7cc29a][b]4[/b][/color] instead of 8, and stay on your feet (17 → 13 hit points).",
        "Costs your reaction: no opportunity attack until your next turn.", "SRD 5.2.1 p. 62", "m.tough");
}
