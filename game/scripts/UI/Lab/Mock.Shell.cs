using System.Collections.Generic;
using DmGame.UI.Models;

namespace DmGame.UI.Lab;

public static partial class Mock
{
    public static TitleVm Title(string model = "available") => new("0.1.0", new ModelStatusVm(model),
        new ContinueVm("c1", AdventureTitle, "Hay Bridge", "Day 3, dawn"), true);

    public static ShelfVm Shelf() => new(new List<CampaignCardVm>
    {
        new("c1", AdventureTitle, "Hay Bridge", 3, "4 h 12 m", "Opened the well roll and counted five names where the table lays four plates.", 2, "frost",
            new List<PartyFaceVm> { new("Maren Holt", "pc.maren"), new("Lorem Nerholt", "npc:reedcutter"), new("Dradra Gorruld", "npc:drover") }, "Played today, 21:40", false, "cold"),
        new("c2", "Salt for the Lantern King", "The Cinder Stair", 11, "13 h 05 m", "Let the toll-keeper keep the lantern, and the lie that goes with it.", 4, "ember",
            new List<PartyFaceVm> { new("Krorgada", "npc:captain"), new("Dollock", "npc:umpire"), new("Cobbabel", "npc:goosewife", true), new("Grak", "npc:lodge_steward") }, "Played 3 days ago", false, "fire"),
        new("c3", "A Quiet Year at Mossgate", "Mossgate, the orchard wall", 27, "21 h 48 m", "Stayed for the harvest instead of taking the king's road.", 5, "moss",
            new List<PartyFaceVm> { new("Loreva", "npc:barge_mother"), new("Togka", "npc:agent") }, "Finished last month", true, "tent"),
    }, "c1");

    public static NewCampaignVm NewCampaign(string mode = "guided", string premise = "") => new(
        Tones: new List<OptionVm>
        {
            new("warm", "Warm", "Hearths, meals and nicknames; the threat is to something worth keeping."),
            new("bawdy", "Bawdy", "Earthy humour, appetites in the open, dignity punctured early and often."),
            new("grim", "Grim", "Hard winters, hard choices, and costs that stay paid."),
            new("eerie", "Eerie", "Wrongness at the edge of the lamplight; more dread than gore."),
            new("heroic", "Heroic", "Big stakes, brave stands, a banner worth raising."),
            new("intrigue", "Intrigue", "Favours, ledgers and smiling enemies."),
            new("whimsical", "Whimsical", "Talking geese are not out of the question."),
            new("mystery", "Mystery", "Clues, lies and a truth that fits all of them."),
            new("tragic", "Tragic", "Good people, bad odds."),
        },
        Lengths: new List<OptionVm> { new("short", "One evening", "About three hours: one tight situation."), new("medium", "A few sessions", "Ten hours or so: room for factions to move."), new("long", "A long road", "A campaign arc across several adventures.") },
        Challenges: new List<OptionVm> { new("gentle", "Gentle", "Forgiving fights; failure bends the story more than it ends it."), new("balanced", "Balanced", "The rules as written; death is possible."), new("harsh", "Harsh", "Scarce rest, clever enemies, real funerals.") },
        Species: new List<OptionVm>
        {
            new("human", "Human", "Adaptable and ambitious; found everywhere.", "sheet", "Extra skill and Heroic Inspiration"),
            new("elf", "Elf", "Long-lived folk with keen senses and a touch of the Feywild.", "eye", "Darkvision 60 ft"),
            new("dwarf", "Dwarf", "Stout, resilient folk of stone and forge.", "bludgeoning", "Darkvision 120 ft, poison resilience"),
            new("halfling", "Halfling", "Small, lucky and brave.", "inspiration", "Luck on natural 1s"),
            new("orc", "Orc", "Tireless and tough, blessed with endurance.", "str", "Darkvision 120 ft, Relentless Endurance"),
        },
        Classes: new List<OptionVm>
        {
            new("fighter", "Fighter", "A master of martial combat, skilled with a variety of weapons and armor.", "attack"),
            new("rogue", "Rogue", "A scoundrel who uses stealth and trickery to overcome obstacles and enemies.", "hide"),
            new("cleric", "Cleric", "A miracle worker who draws power from the divine.", "radiant"),
            new("wizard", "Wizard", "A scholarly magic-user who commands arcane spells.", "spell"),
        },
        Backgrounds: new List<OptionVm>
        {
            new("soldier", "Soldier", "You began training for war as soon as you reached adulthood.", "shield", "Athletics, Intimidation"),
            new("criminal", "Criminal", "You eked out a living in dark alleyways, cutting purses or burgling shops.", "mask", "Sleight of Hand, Stealth"),
            new("acolyte", "Acolyte", "You devoted yourself to service in a temple.", "sun", "Insight, Religion"),
            new("sage", "Sage", "You spent your formative years travelling between manors and monasteries, studying.", "int", "Arcana, History"),
        },
        AbilitiesByClass: new Dictionary<string, AbilitySummaryVm>
        {
            ["fighter"] = new(new[] { 15, 14, 13, 8, 10, 12 }, 10, "STR, CON", "STR"),
            ["rogue"] = new(new[] { 8, 15, 14, 13, 10, 12 }, 8, "DEX, INT", "DEX"),
            ["cleric"] = new(new[] { 14, 8, 13, 10, 15, 12 }, 8, "WIS, CHA", "WIS"),
            ["wizard"] = new(new[] { 8, 14, 13, 15, 12, 10 }, 6, "INT, WIS", "INT"),
        },
        PremiseExamples: new List<string>
        {
            "A frozen canal town where the kindest person in it will not let anyone leave…",
            "I want to be the only honest clerk in a city that runs on forged seals.",
            "Something small and strange: a lighthouse whose keeper has stopped answering letters.",
            "A heist, but the vault belongs to my own family.",
        },
        ProtagonistExamples: new List<string>
        {
            "A caravan guard with a limp and a debt, better at talking drunks down than at swordplay…",
            "A runaway novice who can read any lock and no map.",
            "An old soldier who promised never to draw the blade again, and means it this time.",
        },
        NameSuggestions: new List<string> { "Maren Holt", "Ysolde Marrow", "Tam Underwick", "Bren Coldharbour", "Odalys Reed" },
        Defaults: new NewCampaignRequestVm(premise, false, "en", new List<string> { "warm", "bawdy" }, "medium", "balanced", mode,
            "", "human", "fighter", "soldier", "Maren Holt"));

    public static readonly List<ForgeStageVm> ForgeStages = new()
    {
        new("oracle", "The oracle"), new("bible", "World bible"), new("validation", "Validation"), new("names", "Names"), new("opening", "Opening scene"),
    };

    public static readonly List<ForgeCardVm> ForgeCards = new()
    {
        new("tone", "tone", "Tone", "Bawdy and warm: appetites in the open, and something worth keeping.", false, "tone", "", "d12 · 7"),
        new("theme", "theme", "Theme", "The small tyrannies of people who mean well.", false, "theme", "", "d20 · 13"),
        new("twist", "twist", "The twist", "", true),
        new("loc0", "location", "Where it begins", "Ice-bound barge moorings", false, "", "camp", "d100 · 41"),
        new("motive", "antagonist", "The antagonist", "", true),
        new("opening", "opening", "Opening", "Play opens on the dawn count, with lovers, debtors and runaways dodging the book.", false, "sun", "", "d20 · 4"),
        new("loc2", "location", "A key place", "The hold of the largest barge", false, "", "interior", "d100 · 88"),
        new("conflict", "conflict", "Faction conflict", "Two deadlines, one day apart, that cannot both be kept.", false, "faction", "", "d20 · 17"),
        new("loc1", "location", "A place", "The lock-keepers' hamlet, round a contested well", false, "", "village", "d100 · 23"),
        new("secret", "secret", "A secret", "", true),
        new("loc3", "location", "The wild place", "Frozen reed beds, cut with skating lanes", false, "", "swamp", "d100 · 67"),
        new("hook", "hook", "Your way in", "You owe the local lodge six silver, or a night's duty on the ramps.", false, "coin", "", "d8 · 3"),
    };

    public static readonly List<string> ForgeLines = new()
    {
        "The oracle shakes the cup and draws a hand of twenty-four.",
        "Three of them are sealed. You will meet them in play.",
        "Writing the world: five factions, ten people, five places.",
        "Giving everyone a job that can be watched for an hour.",
        "Checking that every door has a key, and every secret three clues.",
        "One repair: a clue pointed at a room that did not exist.",
    };

    public static ForgeVm Forge(int cards = 8, int lines = 6, string stage = "validation", int elapsed = 252) => new(
        "“A frozen canal town where the kindest person in it will not let anyone leave.”", ForgeStages, stage,
        ForgeCards.GetRange(0, cards), ForgeLines.GetRange(0, lines), elapsed, 12);

    public static PauseVm Pause() => new(AdventureTitle, "Hay Bridge", "Day 3, dawn", true, "4 minutes ago");

    public static SettingsVm Settings(string section = "gameplay", string model = "resting") => new()
    {
        Section = section, Model = new ModelStatusVm(model), ModelName = "Claude", LocalModelName = "llama3.1 via Ollama", DiceSkin = "bone", Quality = "high",
    };

    public static SaveTimelineVm Saves() => new(AdventureTitle, new List<SaveNodeVm>
    {
        new("n1", null, 0, "First telling", 1, "dawn", "The ice-bound moorings", "Answered question one with the family name; heads turned all along the barges.", "scene", "Sat 26 Dec, 19:02", "0 h 06 m"),
        new("c1", "n1", 2, "What if I had lied", 1, "morning", "The ice-bound moorings", "Gave the census-taker a false name, and watched him write it down.", "manual", "Sun 27 Dec, 10:15", "0 h 21 m"),
        new("n2", "n1", 0, "First telling", 1, "morning", "The ice-bound moorings", "Hid Dradra under the blanket and said nothing of it.", "auto", "Sat 26 Dec, 19:20", "0 h 24 m"),
        new("n3", "n2", 0, "First telling", 1, "midday", "The great hold", "Sat down at Barta's table and ate the dumplings.", "scene", "Sat 26 Dec, 19:58", "1 h 02 m"),
        new("n4", "n3", 0, "First telling", 1, "dusk", "The great hold", "Refused the second helping and asked who took up the ramps.", "manual", "Sat 26 Dec, 20:31", "1 h 35 m"),
        new("b1", "n4", 1, "The crowbar plan", 2, "dawn", "The ice-bound moorings", "Shook hands on Dradra's crowbar plan.", "manual", "Sun 27 Dec, 16:40", "1 h 52 m"),
        new("n5", "n4", 0, "First telling", 2, "dawn", "Mill Wick", "Paid the lodge six silver rather than stand ramp duty.", "auto", "Sat 26 Dec, 21:10", "2 h 14 m"),
        new("b2", "b1", 1, "The crowbar plan", 2, "night", "The ramps", "Stormed the ramps with the drovers in the dark.", "combat", "Sun 27 Dec, 17:25", "2 h 37 m"),
        new("b3", "b2", 1, "The crowbar plan", 2, "night", "The ramps", "Went through the ice beneath the first sledge.", "death", "Sun 27 Dec, 17:41", "2 h 53 m"),
        new("n6", "n5", 0, "First telling", 2, "night", "Ruvwick", "Followed the sledge tracks into the reeds, and did not shame Lorem before his family.", "combat", "Mon 28 Dec, 20:48", "3 h 20 m"),
        new("n7", "n6", 0, "First telling", 3, "dawn", "Hay Bridge", "Opened the well roll and counted five names where the table lays four plates.", "manual", "Mon 28 Dec, 21:40", "4 h 12 m"),
    }, "n7", "n4");

    public static DeathVm Death(bool anyone = true) => new("Maren Holt", "pc.maren",
        "The ice took her as it took the lock-hands nineteen winters ago: quickly, and with the whole moorings watching. Tonight somebody will lay a plate for her.",
        "Fell through the ice beneath the first sledge", "The ramps, night of day 2",
        anyone
            ? new List<SuccessorVm>
            {
                new("npc:reedcutter", "Lorem Nerholt", "npc:reedcutter", "Reed-cutter · Rogue 2"),
                new("npc:drover", "Dradra Gorruld", "npc:drover", "Ox-drover · Fighter 2", false, "Unconscious under the sledge"),
            }
            : new List<SuccessorVm>());

    public static EndingVm Ending() => new(AdventureTitle, "The warden steps down and the table is run by turns", "bittersweet",
        new List<string>
        {
            "On count-night Grag Vorkad wrote one hundred and three, blew on the ink, and for the first time in six days accepted a dumpling. The caravan had been gone a day and a half by then, its fourteen sledges a line of lamps upriver, and the heads that made up the number were the ones that had chosen to stay.",
            "Barta Tallyman gave up the ladle on a Tuesday, badly. She took it back twice before noon. By spring the table was run by turns, the gravy was worse, and nobody owed anybody a pair of boots. She is still the first up to light the stove, and she still lays four plates, though now she will say whose they are.",
            "The well is free for twenty years. Whether that is long enough depends on people who have not been born yet, and on a polite woman with a tape measure who was seen, at the thaw, pricing the kerb of the next well along.",
        },
        new List<FateVm>
        {
            new("Barta Tallyman", "npc:warden", "Stepped down as warden. Cooks every third day and is learning to be thanked.", "changed"),
            new("Krorgada Stokkun", "npc:captain", "Took her caravan upriver on time. Came back at the thaw without the scarf."),
            new("Lorem Nerholt", "npc:reedcutter", "Bought a third of a barge with silver he can finally explain."),
            new("Dollock Fullerworth", "npc:umpire", "Asked to weigh his own fodder accounts. Left for his cousin's before the answer.", "gone"),
            new("Togka Stokkud", "npc:agent", "Wished everyone well, by name, and moved on to the fourth well."),
        },
        new List<EndingClockVm>
        {
            new("The caravan is kept", 6, 3, "Stopped by the vote"),
            new("The drovers break out", 4, 1, "Never needed"),
            new("The company takes the well", 6, 4, "Paused, not ended"),
        },
        new List<string>
        {
            "The extra blue-rimmed bowl still has no owner, and no one has slept in the warm berth.",
            "Gorrarn Hewers hold two wells of the five, and their agent left smiling.",
            "You hold a dormant share in a well you have promised to come back to.",
        },
        new List<StatVm> { new("Days", "5"), new("Checks rolled", "37"), new("Natural 20s", "3"), new("Promises kept", "4"), new("Promises broken", "1") });
}
