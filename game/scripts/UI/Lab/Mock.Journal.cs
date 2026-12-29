using System.Collections.Generic;
using DmGame.UI.Models;

namespace DmGame.UI.Lab;

public static partial class Mock
{
    /// <summary>
    /// Journal content as the player would know it on the evening of day 2: taken from the showcase adventure's
    /// public truths, people, places and faction clocks. No secrets, no twist; summaries are lab inventions.
    /// </summary>
    public static JournalVm Journal()
    {
        const string table = "The Netherstaple on the Weir Fullers", caravan = "The Tally-Hall of Gor Stope", company = "Gorrarn Hewers", barges = "The Lampwardens of Duleny Landing", lodge = "The Propsetters of Brak Pit";

        var story = new StoryVm(
            "You came to the ice-bound moorings with a letter from Krorgada Stokkun offering a guard's place on the upriver leg. Her sledges have stood loaded for ten days. The canal is frozen, the largest barge is wedged across it, and the only way over is through its hold, past the table of Barta Tallyman, who has never let anyone leave hungry and lately does not let anyone leave at all.\n\n" +
            "A census is being taken. If one hundred heads sleep within the bounds on count-night, the well stays free for twenty years; with fewer, it goes to lease at three coppers a bucket. The caravan's twenty-two heads are the difference, and the caravan must be gone by dawn of day five or lose its bond and forty-one oxen.\n\n" +
            "Both sides are right, both clocks are running, and you have promised Dradra an answer before either runs out.",
            new List<SceneSummaryVm>
            {
                new("sc1", "Day 1 · dawn", "the ice-bound moorings", "The dawn count", "Grag Vorkad came down the row of barges lifting blankets and writing down who slept where. Dradra Gorruld dived under yours and swore she had been there all night. At your family name, heads turned all along the moorings.",
                    new[] { "You talked Grag out of question four; Dradra is in the book as “present, vertical”.", "Loreva Saleny quarrelled loudly with a husband ten years dead to keep the book off one barge.", "Holt is the name of a drowned shareholder on the well roll." }),
                new("sc2", "Day 1 · morning", "the ice-bound moorings", "A guard's place", "Krorgada Stokkun counted her oxen twice and gave you the work: keep the sledges whole and find out, politely, why nobody will take up the ramps. She would not walk you to the hold herself.",
                    new[] { "Fourteen sledges of seed barley and lamp oil; twenty-two people; forty-one oxen.", "The bond falls due at dawn of day five." }),
                new("sc3", "Day 1 · noon", "the great hold", "A plate was kept for you", "Barta Tallyman fed you before you had said your name and refused to hear of payment. The ninth adjournment of the crossing dispute was announced over dumplings, and every drover found new wool socks in his boots.",
                    new[] { "Nobody at the table has ever been allowed to thank her.", "She lays plates for the drowned each night.", "Dollock Fullerworth, the umpire, considered the matter very thoroughly until tomorrow." }),
                new("sc4", "Day 1 · dusk", "Mill Wick", "A tape measure at the well", "A neat stranger was measuring the well-kerb and tipping children to hold the other end. Togka Stokkud of the Gorrarn Hewers complimented the custom of the free well and told you what it costs per day.",
                    new[] { "The company already holds two wells of the five.", "Grak Gorrag at the lodge reminded you of six silver in arrears, then gave you soup." }),
                new("sc5", "Day 2 · night", "Ruvwick", "Skates in the reeds", "You followed drag marks into the reed beds and caught Lorem Nerholt hauling a bale by lantern. You did not shame him in front of his grandmother's people. He has agreed to show you the lanes, for paid work he can admit to.",
                    new[] { "Lorem joined the party.", "Something heavier than reeds goes down that lane every night.", "Two reed wolves are following the sledge tracks." }),
            });

        var threads = new List<ThreadVm>
        {
            new("th1", "Take the guard's place", "Krorgada hired you to keep the sledges whole and to find out why the caravan cannot leave. The second part is the real work.", "open", "Krorgada Stokkun", "npc:captain", "the ice-bound moorings", true,
                new ObjectiveVm[] { new("Report to Krorgada at the sledges", "done"), new("Eat at Barta's table and see the crossing for yourself", "done"), new("Learn why the ramps are never laid", "open"), new("Get the caravan across before dawn of day 5", "open"), new("Do it without anyone being hurt", "open", true) }),
            new("th2", "A hundred heads", "The well stays free only if one hundred people sleep within the bounds on count-night. Everyone has a reason to care how you are counted.", "open", "Grag Vorkad", "npc:census_taker", "Mill Wick", false,
                new ObjectiveVm[] { new("Answer the census", "done"), new("Find out what the rehearsal count comes to", "open"), new("Decide where you will sleep on the night of day 6", "open") }),
            new("th3", "Six silver or a night on the ramps", "You are in arrears at the guards' lodge. Rule nine says it is a stain; rule ten says you may have soup first.", "open", "Grak Gorrag", "npc:lodge_steward", "Mill Wick", false,
                new ObjectiveVm[] { new("Pay six silver, or stand a night's duty on the disputed ramps", "open") }),
            new("th4", "The name on the roll", "A Holt is listed among the drowned shareholders of the well. Cobbabel Underward is certain you are family and has said so to sixty geese.", "open", "Cobbabel Underward", "npc:goosewife", "Mill Wick", false,
                new ObjectiveVm[] { new("Ask to see the well roll", "open"), new("Find out what a dormant share is worth", "open", true) }),
            new("th5", "What goes down the lane", "Drag marks in the reeds, every night, too heavy for reed bales.", "open", "Your own eyes", "pc.maren", "Ruvwick", false,
                new ObjectiveVm[] { new("Follow the marks", "done"), new("Find out what is being hauled, and for whom", "open") }),
            new("th6", "Question four", "Grag wanted to know whose leg that was.", "resolved", "Grag Vorkad", "npc:census_taker", "the ice-bound moorings", false,
                new ObjectiveVm[] { new("Keep Dradra's name out of the wrong column", "done") }, "The book says “present, vertical”. Dradra has not looked you in the eye since, and has mended your harness twice."),
        };

        var people = new List<PersonVm>
        {
            P("npc:warden", true, "friendly", "smothering", table, "the great hold, at the stove",
                new FactVm("Keeps the free well and feeds everyone who crosses. Refuses all repayment.", "Seen at her table, day 1"),
                new FactVm("Lays a plate each night for each of the drowned.", "Seen at her table, day 1"),
                new FactVm("Her kindness costs her eleven silver a day.", "Togka Stokkud said so; unverified"),
                new FactVm("Grieves, visibly, when a guest finds his coat.", "Dradra Gorruld")),
            P("npc:captain", true, "friendly", "fair", caravan, "the sledges, counting oxen",
                new FactVm("Gave you two honest seasons' work, years ago.", "Your own history"),
                new FactVm("Will not set foot in the hold. Blames the scarf on a different ailment each time.", "Seen, day 1"),
                new FactVm("Loses her bond and forty-one oxen if the caravan is not gone by dawn of day 5.", "She told you")),
            P("npc:census_taker", true, "indifferent", "official", "The district", "the moorings, sharpening a pencil",
                new FactVm("Cannot be bribed, shocked or hurried. Asks questions in numbered order.", "The dawn count"),
                new FactVm("His count on the night of day 6 decides the well.", "Common knowledge")),
            P("npc:umpire", true, "friendly", "unhurried", table, "the great hold",
                new FactVm("Sworn umpire of the crossing dispute; both sides trust him.", "Common knowledge"),
                new FactVm("Has adjourned the matter nine times.", "Seen, day 1")),
            P("npc:goosewife", true, "friendly", "delighted", table, "Mill Wick, among geese",
                new FactVm("Widow of a drowned lock-hand and a shareholder of the well.", "She told everyone"),
                new FactVm("Believes you are her late husband's kin, on the evidence of your backside.", "She told everyone")),
            P("npc:barge_mother", true, "indifferent", "watchful", barges, "her barge, third from the weir",
                new FactVm("Head of the barge families. Kept the census away from one particular barge.", "The dawn count"),
                new FactVm("Lorem's grandmother.", "Lorem Nerholt")),
            P("npc:lodge_steward", true, "friendly", "pompous", lodge, "the lodge, in his socks",
                new FactVm("Steward of the guards' lodge; mends boots. You owe him six silver.", "Lodge rules, nine and ten")),
            P("npc:agent", true, "indifferent", "pleasant", company, "the well-kerb, measuring",
                new FactVm("Represents the water company that holds two wells of the five.", "She said so"),
                new FactVm("Never says the word “free”.", "Noticed, day 1")),
            new PersonVm("npc:pilot", "The drowned pilot", "A name on the well roll", "", false, "indifferent", "", "", "Spoken of at Barta's table, never by name.",
                new[] { new FactVm("One of five who drowned when the lock gate failed, nineteen winters ago.", "Table talk, day 1") }),
            new PersonVm("npc:bondsman", "The bond men", "Creditors of the caravan", "", false, "hostile", "", "", "Krorgada's oxen answer to them if she is late.",
                new[] { new FactVm("They come for forty-one oxen at dawn of day 5.", "Krorgada Stokkun") }),
        };

        var places = new List<PlaceVm>
        {
            new("loc:moorings", "the ice-bound moorings", "Camp", "Nine barges frozen in a row on the west side, with the stalled caravan camped along the towpath beside them. Everyone knows who snores, and now it is being written down.", true, false,
                new PlaceLinkVm[] { new("loc:hamlet", "Mill Wick", "the swept towpath, four hundred paces"), new("loc:barge_hold", "the great hold", "gangplank from the towpath") },
                new[] { "The caravan's fourteen sledges stand loaded here.", "You have a borrowed bunk on the second barge." }),
            new("loc:hamlet", "Mill Wick", "Village", "Fifty-eight people in stone cottages round the free well. Every door has a pot behind it paid for by the well warden, and a neat stranger is measuring the kerb.", true, false,
                new PlaceLinkVm[] { new("loc:moorings", "the ice-bound moorings", "the swept towpath"), new("loc:barge_hold", "the great hold", "the west ramp, when it is laid") },
                new[] { "The guards' lodge is the house with boots in the window." }),
            new("loc:barge_hold", "the great hold", "Interior", "The hold of the largest barge, wedged bank to bank: the only crossing, and also the kitchen, court, nursery and gossip-pit of the watering place. Nobody passes without being offered a plate.", true, false,
                new PlaceLinkVm[] { new("loc:moorings", "the ice-bound moorings", "gangplank"), new("loc:hamlet", "Mill Wick", "the west ramp"), new("loc:reed_beds", "Ruvwick", "the east ramp, taken up “for scrubbing”") },
                new[] { "The ramps are timber and can be laid in an hour by six people.", "There is one more warm berth made up than there are sleepers." }),
            new("loc:reed_beds", "Ruvwick", "Marsh", "A mile of frozen reeds on the east side, rattling head-high, cut with skating lanes only the barge families know. Something heavy has been hauled through here every night.", true, true,
                new PlaceLinkVm[] { new("loc:barge_hold", "the great hold", "the east ramp"), new("loc:pump_house", "Hay Bridge", "a skating lane Lorem knows") },
                new[] { "Black ice on the north lane. Lorem taps before every step.", "Wolf tracks follow the sledge marks." }),
            new("loc:pump_house", "Hay Bridge", "Ruin", "The lock where the gate failed nineteen winters ago, with a roofless pump house beside it. The hamlet avoids it out of grief.", false, false,
                new PlaceLinkVm[] { new("loc:reed_beds", "Ruvwick", "a skating lane") },
                new[] { "Count-night is sealed here by custom.", "The well roll is said to be kept here." }),
        };

        var clocks = new List<ClockVm>
        {
            new("clk:kept", "The caravan is kept", table, 6, 2, "The census-taker's first rehearsal count reaches 111, and the hamlet cheers from its doorways.", true,
                "The caravan misses its bond and loses forty-one oxen.",
                new[] { "The ninth adjournment is announced over dumplings, and every drover finds new wool socks in his boots.", "The census-taker's first rehearsal count reaches 111, and the hamlet cheers from its doorways." }),
            new("clk:breakout", "The drovers break out", caravan, 4, 1, "A drover returns a gift of boots by throwing them, one at a time, at the barge.", true,
                "Dradra says somebody will get hurt on the ramps. She does not say who.",
                new[] { "A drover returns a gift of boots by throwing them, one at a time, at the barge." }),
            new("clk:leased", "The company takes the well", company, 6, 1, "A polite woman is seen measuring the well-kerb with a tape and tipping the children to hold the other end.", true,
                "Three coppers a bucket, Togka says, and kindness that lasts longer.",
                new[] { "A polite woman is seen measuring the well-kerb with a tape and tipping the children to hold the other end." }),
            new("clk:trust", "The barge families trust you", barges, 4, 1, "Lorem tells his grandmother you kept your mouth shut in the reeds.", false,
                "Loreva Saleny might tell you what she would sink for."),
        };

        var promises = new List<PromiseVm>
        {
            new("pr1", "I'll have an answer for you before the crowbars come out.", "Dradra Gorruld", "npc:drover", "made", "Day 1, at the sledges", "Before dawn of day 4", "If you are late, she goes with the crowbar plan, and goes first."),
            new("pr2", "Nobody hears about the bales from me.", "Lorem Nerholt", "npc:reedcutter", "made", "Day 2, in the reeds", "Standing", "It is why he came with you. His grandmother would hear of it within the hour."),
            new("pr3", "Six silver by the end of the week, or I stand the night.", "Grak Gorrag", "npc:lodge_steward", "made", "Day 1, at the lodge", "Night of day 5", "Arrears are a stain upon the member."),
            new("pr4", "I'll finish the plate.", "Barta Tallyman", "npc:warden", "kept", "Day 1, at her table", "", "She called you dumpling and stopped watching your coat."),
            new("pr5", "I'll be at the sledges by first light.", "Krorgada Stokkun", "npc:captain", "broken", "Day 1", "Dawn of day 2", "You were in the reeds. She counted the oxen aloud, twice, and docked nothing."),
        };

        var rulings = new List<RulingVm>
        {
            new("ru1", "Talking a census-taker out of a question", "Grag cannot be bribed or shocked, but he can be given a truthful answer to a different question. A plain Persuasion check, no Advantage for charm; Advantage if the answer is literally true.", "Day 1 · dawn", "house", "Charisma (Persuasion)", 15, "Success: 17. “Present, vertical.”", "Anyone tries to steer what Grag writes down without lying to him. Lying to him is Deception against his passive Insight instead.", "influence"),
            new("ru2", "Skating on canal ice", "On skates the ice is not Difficult Terrain and Dash covers the usual distance; turning more than once in a move calls for a DC 10 Acrobatics check or you fall Prone. Without skates the ice is Difficult Terrain.", "Day 2 · night", "house", "Dexterity (Acrobatics)", 10, "Lorem passed; you sat down hard, once.", "Anyone moves on bare canal ice. Black ice raises the DC to 15.", "difficult_terrain"),
            new("ru3", "Refusing Barta's plate", "Refusing food at the well table is an insult by local custom: the next Charisma check against anyone of the Netherstaple that day has Disadvantage. Finishing the plate removes it.", "Day 1 · noon", "house", "", 0, "You finished the plate.", "A guest turns down a gift at the table in front of shareholders."),
            new("ru4", "Hiding in the reeds", "Head-high frozen reeds are Heavily Obscured from outside and Lightly Obscured within five feet. They rattle: Stealth checks to move through them have Disadvantage unless you follow a cut lane.", "Day 2 · night", "srd", "Dexterity (Stealth)", 13, "You found Lorem first because he was whistling.", "Anyone hides or sneaks in the reed beds.", "hide"),
            new("ru5", "Helping with a crowbar", "Two people on one lever is the Help action as written: the helper must be able to attempt the task, and grants Advantage on the Strength (Athletics) check.", "Day 1 · morning", "srd", "Strength (Athletics)", 12, "The sledge runner came free.", "Someone assists a check they could attempt alone.", "help"),
        };

        return new JournalVm(AdventureTitle, "Day 2 · night · Ruvwick", story, threads, people, places, clocks, promises, rulings, new RulesInspectorVm("", RuleCards(), "hide"), new List<ClueVm>
        {
            new("c1", "Knotted into the twine is a crushed lead seal stamped with a balance, the same shape as the great iron one over at the weigh-house.", "Day 1 · noon", "Mill Wick", false),
            new("c2", "This gift hay grinds like mortar. It has never seen a barn.", "Day 1 · morning", "the ice-bound moorings", false),
            new("c3", "I was still in it at daybreak when Barta came with the first loaf she ever brought me, wet to the armpits, before anyone had told me he was dead.", "Day 1 · morning", "Mill Wick", true),
        });
    }

    static PersonVm P(string id, bool met, string attitude, string word, string faction, string lastSeen, params FactVm[] facts)
    {
        var a = Actor(id);
        return new PersonVm(id, a.Name, a.Role, id, met, attitude, word, faction, a.OneLine, facts, a.Voice, lastSeen);
    }

    /// <summary>A handful of rule cards (paraphrased for the lab; page numbers are placeholders for the layout, not verified citations).</summary>
    public static List<RuleCardVm> RuleCards() => new()
    {
        new("hide", "Hide", "Actions", "With the Hide action, you try to conceal yourself. To do so, you must succeed on a [b]DC 15 Dexterity (Stealth)[/b] check while you are Heavily Obscured or behind Three-Quarters Cover or Total Cover, and you must be out of any enemy's line of sight.\n\nOn a successful check, you have the [b]Invisible[/b] condition. Make note of your check's total, which is the DC for a creature to find you with a Wisdom (Perception) check.\n\nThe condition ends on you immediately after any of the following occurs: you make a sound louder than a whisper, an enemy finds you, you make an attack roll, or you cast a spell with a Verbal component.", "SRD 5.2.1", 181,
            new RuleLinkVm[] { new("invisible", "Invisible"), new("obscured", "Obscured areas"), new("search", "Search"), new("cover", "Cover") }),
        new("help", "Help", "Actions", "When you take the Help action, you do one of the following.\n\n[b]Assist an Ability Check.[/b] Choose one of your skill or tool proficiencies and one ally who is near enough for you to assist. That ally has Advantage on the next ability check they make with the chosen skill or tool.\n\n[b]Assist an Attack Roll.[/b] You momentarily distract an enemy within 5 feet of you, giving Advantage to the next attack roll by one of your allies against that enemy.", "SRD 5.2.1", 181,
            new RuleLinkVm[] { new("advantage", "Advantage and Disadvantage") }),
        new("influence", "Influence", "Actions", "With the Influence action, you urge a monster to do something. Describe or roleplay how you're communicating with the monster. The DM then determines whether the monster feels willing, unwilling, or hesitant.\n\n[b]Hesitant.[/b] You must make an ability check: Charisma (Deception, Intimidation, Performance or Persuasion) or Wisdom (Animal Handling). The default DC equals 15 or the monster's Intelligence score, whichever is higher.", "SRD 5.2.1", 182,
            new RuleLinkVm[] { new("advantage", "Advantage and Disadvantage"), new("attitude", "Attitude") }),
        new("advantage", "Advantage and Disadvantage", "D20 Tests", "Sometimes a D20 Test is modified by Advantage or Disadvantage. Roll two d20s: use the higher roll if you have Advantage, the lower if you have Disadvantage.\n\nIf circumstances cause a roll to have both, you are considered to have neither, and you roll one d20.", "SRD 5.2.1", 8,
            new RuleLinkVm[] { new("inspiration", "Heroic Inspiration") }),
        new("invisible", "Invisible", "Conditions", "While you have the Invisible condition, you experience the following effects.\n\n[b]Surprise.[/b] If you're Invisible when you roll Initiative, you have Advantage on the roll.\n\n[b]Concealed.[/b] You aren't affected by any effect that requires its target to be seen unless the effect's creator can somehow see you.\n\n[b]Attacks Affected.[/b] Attack rolls against you have Disadvantage, and your attack rolls have Advantage.", "SRD 5.2.1", 184, new RuleLinkVm[] { new("hide", "Hide") }),
        new("prone", "Prone", "Conditions", "While you have the Prone condition: your only movement options are to crawl or to spend half your Speed to stand up. You have Disadvantage on attack rolls. An attack roll against you has Advantage if the attacker is within 5 feet of you; otherwise it has Disadvantage.", "SRD 5.2.1", 187, new RuleLinkVm[] { new("difficult_terrain", "Difficult Terrain") }),
        new("difficult_terrain", "Difficult Terrain", "Exploration", "Every foot of movement in Difficult Terrain costs 1 extra foot. A space is Difficult Terrain if it contains heavy snow, ice, rubble, undergrowth, or a creature that isn't Tiny or your ally.", "SRD 5.2.1", 180, new RuleLinkVm[] { new("prone", "Prone") }),
        new("obscured", "Obscured areas", "Exploration", "An area might be Lightly or Heavily Obscured. In a Lightly Obscured area you have Disadvantage on Wisdom (Perception) checks that rely on sight. You have the Blinded condition while trying to see something in a Heavily Obscured space.", "SRD 5.2.1", 11, new RuleLinkVm[] { new("hide", "Hide") }),
        new("search", "Search", "Actions", "When you take the Search action, you make a Wisdom check to discern something that isn't obvious: Insight for a creature's state of mind, Medicine for an ailment, Perception for a concealed creature or object, Survival for tracks or food.", "SRD 5.2.1", 189, new RuleLinkVm[] { new("hide", "Hide") }),
        new("cover", "Cover", "Combat", "Walls, trees, creatures and other obstacles can provide cover. Half Cover gives +2 to AC and Dexterity saving throws; Three-Quarters Cover gives +5; Total Cover means you can't be targeted directly.", "SRD 5.2.1", 15, new RuleLinkVm[] { new("hide", "Hide") }),
        new("opportunity", "Opportunity Attacks", "Combat", "You can make an Opportunity Attack when a creature that you can see leaves your reach. Take a Reaction to make one melee attack with a weapon or an Unarmed Strike against that creature. The attack occurs right before it leaves your reach.", "SRD 5.2.1", 16, new RuleLinkVm[] { new("cover", "Cover") }),
        new("inspiration", "Heroic Inspiration", "D20 Tests", "If you have Heroic Inspiration, you can expend it to reroll any die immediately after rolling it, and you must use the new roll. You can never have more than one instance of it.", "SRD 5.2.1", 9, new RuleLinkVm[] { new("advantage", "Advantage and Disadvantage") }),
    };
}
