using System.Text.Json.Serialization;
using Dm.Core.Story.Memory;
using Dm.Core.World;

namespace Dm.Core.Story.Bible;

/// <summary>Schema description shown to the model. Also marks intent for human readers.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Class)]
public sealed class DescribeAttribute : Attribute
{
    public string Text { get; }
    public DescribeAttribute(string text) { Text = text; }
}

/// <summary>Filled by the engine, never by the model; left out of the generation schema.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class EngineOwnedAttribute : Attribute { }

/// <summary>Closed set of string values, emitted as a JSON-schema enum.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OneOfAttribute : Attribute
{
    public string[] Values { get; }
    public OneOfAttribute(params string[] values) { Values = values; }
}

/// <summary>
/// The adventure bible: everything the DM needs to improvise one adventure coherently. Mostly DM-only.
/// The model writes it with name tokens ("{npc:reeve}") instead of proper nouns; <see cref="BibleNaming"/> fills names.
/// </summary>
public sealed class AdventureBible
{
    [EngineOwned] public int BibleVersion { get; set; } = 1;
    [EngineOwned] public string CampaignId { get; set; } = "";
    [EngineOwned] public string AdventureId { get; set; } = "";
    [EngineOwned] public string OracleHandId { get; set; } = "";
    /// <summary>The drawn season; "" in adventures forged before seasons existed.</summary>
    [EngineOwned] public string Season { get; set; } = "";

    /// <summary>The kind of game, copied from the hand; null in adventures forged before forms existed.</summary>
    [EngineOwned] public Oracle.AdventureForm? Form { get; set; }

    public BiblePremise Premise { get; set; } = new();
    [Describe("Two tone words taken from the oracle hand.")]
    public List<string> Tone { get; set; } = new();
    public string Theme { get; set; } = "";
    [Describe("Three lines that make this adventure unlike a generic one.")]
    public List<string> Pillars { get; set; } = new();
    [Describe("World facts everything rests on. ids 'tru:<slug>'.")]
    public List<BibleTruth> Truths { get; set; } = new();
    public List<BibleFaction> Factions { get; set; } = new();
    public List<BibleNpc> Npcs { get; set; } = new();
    public List<BibleLocation> Locations { get; set; } = new();
    [Describe("Id of the location where play begins.")]
    public string StartLocationId { get; set; } = "";
    public BibleOpening Opening { get; set; } = new();
    public List<BibleItem> Items { get; set; } = new();
    public List<BibleSecret> Secrets { get; set; } = new();
    public List<BibleClue> Clues { get; set; } = new();
    public List<BibleEnding> Endings { get; set; } = new();
    [Describe("Exactly four, in rising order: what the WORLD does during play that changes what the game is about for a while. The engine plays them one after another; the party's answer is never written.")]
    public List<BibleMove> Moves { get; set; } = new();
    public ContentBounds ContentBounds { get; set; } = new();
    [Describe("NPC ids who could join the party, with the values they judge the party by.")]
    public List<CompanionCandidate> Companions { get; set; } = new();
    [Describe("One entry per oracle element key, saying where the bible uses it.")]
    public List<OracleUse> OracleUsage { get; set; } = new();

    /// <summary>Entity id → minted name, recorded by the naming pass.</summary>
    [EngineOwned] public Dictionary<string, string> NameMap { get; set; } = new();
    /// <summary>Entity id → short form (given name; name without a leading article).</summary>
    [EngineOwned] public Dictionary<string, string> ShortNameMap { get; set; } = new();
    [EngineOwned] public bool Named { get; set; }

    public BibleNpc? Npc(string? id) => Npcs.FirstOrDefault(n => n.Id == id);
    public BibleFaction? Faction(string? id) => Factions.FirstOrDefault(f => f.Id == id);
    public BibleLocation? Location(string? id) => Locations.FirstOrDefault(l => l.Id == id);
    public BibleSecret? Secret(string? id) => Secrets.FirstOrDefault(s => s.Id == id);
    public BibleItem? Item(string? id) => Items.FirstOrDefault(i => i.Id == id);

    /// <summary>Every id defined by the bible, with what defines it.</summary>
    public IEnumerable<(string Id, string Path)> DefinedIds()
    {
        for (int i = 0; i < Truths.Count; i++) yield return (Truths[i].Id, $"truths[{i}]");
        for (int i = 0; i < Factions.Count; i++)
        {
            yield return (Factions[i].Id, $"factions[{i}]");
            if (Factions[i].Clock is { } c) yield return (c.Id, $"factions[{i}].clock");
        }
        for (int i = 0; i < Npcs.Count; i++) yield return (Npcs[i].Id, $"npcs[{i}]");
        for (int i = 0; i < Locations.Count; i++) yield return (Locations[i].Id, $"locations[{i}]");
        for (int i = 0; i < Items.Count; i++) yield return (Items[i].Id, $"items[{i}]");
        for (int i = 0; i < Secrets.Count; i++) yield return (Secrets[i].Id, $"secrets[{i}]");
        for (int i = 0; i < Clues.Count; i++) yield return (Clues[i].Id, $"clues[{i}]");
        for (int i = 0; i < Endings.Count; i++) yield return (Endings[i].Id, $"endings[{i}]");
    }
}

/// <summary>Something the world does in the course of play, prepared by the forge and set off by the engine (<c>TurnDirector.Moves.cs</c>).</summary>
public sealed class BibleMove
{
    [OneOf("attack", "loss", "chase", "arrival", "discovery", "offer", "disaster", "betrayal", "reversal")]
    [Describe("All four different; at least one attack, chase or disaster; exactly one reversal, which brings the hand's twist into the open.")]
    public string Kind { get; set; } = "";
    [Describe("What somebody or something does, seen as it happens, up to 45 words. A deed that cannot be taken back, in the open; never talk about one, never what the party does.")]
    public string Happens { get; set; } = "";
    [Describe("What the party can do from now on that it could not before, and what it has lost: up to 30 words.")]
    public string Opens { get; set; } = "";
    [Describe("Id of the location it is tied to, when it needs something that stands there (a machine, a door, a cellar, a tower); empty when it can come to the party wherever they are. At least two of the four are empty.")]
    public string At { get; set; } = "";
    [Describe("Id of the location it draws the party towards. At least three different ones over the four moves.")]
    public string LeadsTo { get; set; } = "";
    [Describe("Ids of the npcs who do it or bear it; may be empty when it is a beast, weather or a crowd.")]
    public List<string> Who { get; set; } = new();
    [Describe("Stat block ids from content_bounds that would fight in it; empty when nobody would.")]
    public List<string> StatBlocks { get; set; } = new();
}

public sealed class BiblePremise
{
    [Describe("The situation as play begins, two or three sentences, using name tokens.")]
    public string Hook { get; set; } = "";
    [Describe("The question the adventure answers; it must be answerable more than one way.")]
    public string CentralQuestion { get; set; } = "";
    public string Stakes { get; set; } = "";
}

public sealed class BibleTruth
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    [OneOf("dm", "public")] public string Visibility { get; set; } = "dm";
}

public sealed class BibleFaction
{
    [Describe("'fac:<slug>'")] public string Id { get; set; } = "";
    [EngineOwned] public string Name { get; set; } = "";
    [Describe("Culture id from the oracle hand.")] public string Culture { get; set; } = "";
    [Describe("What kind of group: guild, order, militia, family, crew, congregation…")] public string Kind { get; set; } = "";
    public string OneLine { get; set; } = "";
    public string Goal { get; set; } = "";
    public string Method { get; set; } = "";
    public List<string> Resources { get; set; } = new();
    public Attitude AttitudeToParty { get; set; } = Attitude.Indifferent;
    public string? LeaderNpcId { get; set; }
    [Describe("Ids of truths and secrets the faction as a whole knows.")]
    public List<string> Knows { get; set; } = new();
    public BibleClock? Clock { get; set; }
}

public sealed class BibleClock
{
    [Describe("'clk:<slug>'")] public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    [Describe("4, 6 or 8.")] public int Segments { get; set; } = 6;
    public int Filled { get; set; }
    [Describe("Exactly one perceivable portent per segment, in order; the last is the doom.")]
    public List<string> Portents { get; set; } = new();
    [Describe("Triggers from the closed list: day_passes, long_rest, travel, faction_turn, party_fails_vs_faction, party_ignores_portent, neglect, party_helps_faction. At least one must be party-influenceable.")]
    public List<string> TickOn { get; set; } = new();
    [Describe("Triggers that push the clock back: party_succeeds_vs_faction, party_exposes_faction, party_brokers_deal.")]
    public List<string> ReduceOn { get; set; } = new();
    public string ConsequenceAtFull { get; set; } = "";
    [Describe("Ending this clock's doom satisfies, if any.")]
    public string? EndingId { get; set; }
}

public sealed class BibleNpc
{
    [Describe("'npc:<slug>' where the slug is a role, never a name.")] public string Id { get; set; } = "";
    [EngineOwned] public string Name { get; set; } = "";
    [EngineOwned] public string? ShortName { get; set; }
    public string Culture { get; set; } = "";
    [OneOf("f", "m", "any")] public string Gender { get; set; } = "any";
    [Describe("antagonist, patron, ally, rival, witness, victim, authority, bystander, companion…")] public string Role { get; set; } = "";
    [Describe("Job or office in a few words, lower case: 'toll reeve', 'ferry pilot'. Used as an alias.")] public string Occupation { get; set; } = "";
    public string OneLine { get; set; } = "";
    public string? FactionId { get; set; }
    public string Want { get; set; } = "";
    public string Method { get; set; } = "";
    [Describe("A secret id ('sec:…') or a personal secret in one sentence.")] public string Secret { get; set; } = "";
    public string Fear { get; set; } = "";
    public string Appearance { get; set; } = "";
    [Describe("Only for somebody whose identity or being alive is a secret when first met: what a stranger would call them from what is seen, lower case with its article ('the man in the ribbon cloak'). It gives nothing away. Otherwise empty.")]
    public string SeenAs { get; set; } = "";
    public VoiceSheet Voice { get; set; } = new();
    [Describe("Ids of truths and secrets this NPC knows. They can speak from nothing else.")]
    public List<string> Knows { get; set; } = new();
    public string StatBlockRef { get; set; } = "";
    public string HomeLocationId { get; set; } = "";
    public string? HomeZoneId { get; set; }
    [OneOf("alive", "dead", "missing", "unknown")] public string Status { get; set; } = "alive";
    [OneOf("well", "hurt", "badly_hurt")]
    [Describe("Wounds when the story starts: hurt or badly_hurt only for somebody with a real wound a healer could close; otherwise well (illness is not a wound).")]
    public string Health { get; set; } = "well";
    [Describe("hostile: an enemy who fights the party on sight or hunts it. Somebody angry, accusing or opposed who would still talk is indifferent.")]
    public Attitude AttitudeToParty { get; set; } = Attitude.Indifferent;
}

public sealed class BibleEntrance
{
    [Describe("Location id this entrance comes from.")] public string From { get; set; } = "";
    [Describe("How one gets in: causeway at low tide, service stair, boat…")] public string Kind { get; set; } = "";
    public bool Hidden { get; set; }
    public bool Locked { get; set; }
}

public sealed class EncounterSlot
{
    [OneOf("combat", "social", "hazard", "puzzle", "exploration")] public string Kind { get; set; } = "social";
    public string Note { get; set; } = "";
    public bool Optional { get; set; } = true;
    [Describe("Stat block ids from content_bounds.stat_blocks.")] public List<string> StatBlocks { get; set; } = new();
}

public sealed class BibleLocation
{
    [Describe("'loc:<slug>'")] public string Id { get; set; } = "";
    [EngineOwned] public string Name { get; set; } = "";
    public string Culture { get; set; } = "";
    [Describe("What to name it as: village, ruin, swamp, road, mine, tavern, shop… (a hint for the name generator), or 'plain' when the place is known only by its epithet and gets no proper name.")] public string NameHint { get; set; } = "";
    [Describe("Common-noun handle people use: 'the tollhouse', 'the drowned cloister'.")] public string Epithet { get; set; } = "";
    public string Summary { get; set; } = "";
    [Describe("Key nodes hold something the adventure cannot do without; they need at least two entrances.")]
    public bool Key { get; set; }
    [Describe("Index into the oracle hand's location set this node realises, or -1.")]
    public int OracleLocationIndex { get; set; } = -1;
    public LocationSpec Spec { get; set; } = new();
    public List<BibleEntrance> Entrances { get; set; } = new();
    public int ClueSlots { get; set; }
    public List<EncounterSlot> EncounterSlots { get; set; } = new();
}

public sealed class BibleOpening
{
    [Describe("What is happening as the first scene opens. Never a tavern meeting unless the hand says so.")]
    public string Situation { get; set; } = "";
    public List<string> PresentNpcIds { get; set; } = new();
    [Describe("Id of the zone of the START location's spec where the party stands as the scene opens. The scene takes place there and nowhere else: solid ground the map has, not a boat under way, a moving cart or another place.")]
    public string ZoneId { get; set; } = "";
    [Describe("Usually empty. Present NPCs who do NOT stand beside the party but in another zone of the same location, within sight and call: over the water on the far bank, up on the quarry rim.")]
    public List<OpeningPlace> Elsewhere { get; set; } = new();
    [Describe("The first thing that demands a response from the players.")]
    public string FirstBeat { get; set; } = "";
    [Describe("Thread opened at the start: its title, as the party would put it.")]
    public string OpeningThread { get; set; } = "";
}

public sealed class OpeningPlace
{
    [Describe("One of present_npc_ids.")] public string NpcId { get; set; } = "";
    [Describe("Id of a zone of the start location's spec.")] public string ZoneId { get; set; } = "";
}

public sealed class BibleItem
{
    [Describe("'item:<slug>'")] public string Id { get; set; } = "";
    [Describe("A common-noun name: 'the tally book'. No invented proper nouns.")] public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    [Describe("Rules item id if it is also a mechanical item, else null.")] public string? ItemRef { get; set; }
    [Describe("NPC or location id that has it at the start.")] public string HeldBy { get; set; } = "";
    public bool Macguffin { get; set; }
}

public sealed class BibleSecret
{
    [Describe("'sec:<slug>'")] public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    [Describe("Entity ids the secret is about.")] public List<string> PointsTo { get; set; } = new();
    [Describe("1 colour, 2 useful, 3 the adventure turns on it (needs three clues).")] public int Importance { get; set; } = 2;
    [Describe("True when several NPCs legitimately share it.")] public bool Shared { get; set; }
    public string RevealConditions { get; set; } = "";
    [Describe("Three to six distinctive words or short phrases that would give the secret away in narration.")]
    public List<string> KeyTerms { get; set; } = new();
}

public sealed class BibleClue
{
    [Describe("'clue:<slug>'")] public string Id { get; set; } = "";
    [Describe("Secret id this clue points to.")] public string Reveals { get; set; } = "";
    [Describe("The physical or social form: tool marks on the dike stones, a drunk mason's boast.")] public string Form { get; set; } = "";
    [Describe("Location or NPC ids where it is found. Empty for a floating clue.")] public List<string> Anchors { get; set; } = new();
    [Describe("A floating clue can be attached to any scene by the DM.")] public bool Floating { get; set; }
}

public sealed class BibleEnding
{
    [Describe("'end:<slug>'")] public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    [Describe("Predicate over state, atoms joined by ' and ' / ' or ': clock(clk:x).full, secret(sec:x).revealed, thread(thr:x).resolved, status(npc:x)=dead, fact(item:x, held_by, npc:y), flag(name).")]
    public string Predicate { get; set; } = "";
    public List<string> AftermathSeeds { get; set; } = new();
}

public sealed class ContentBounds
{
    public int LevelMin { get; set; } = 1;
    public int LevelMax { get; set; } = 3;
    public List<string> StatBlocks { get; set; } = new();
    public List<string> Items { get; set; } = new();
}

public sealed class CompanionCandidate
{
    public string NpcId { get; set; } = "";
    public string ClassHint { get; set; } = "";
    public string Hook { get; set; } = "";
    public string JoinCondition { get; set; } = "";
    public List<CompanionValue> Values { get; set; } = new();
    public List<string> Fears { get; set; } = new();
    public List<string> Expertise { get; set; } = new();
    public List<string> Bonds { get; set; } = new();
}

public sealed class OracleUse
{
    [Describe("Oracle element key, e.g. 'twist', 'antagonist.motive', 'constraint:no_prophecy', 'spark:0'.")] public string Element { get; set; } = "";
    [Describe("Bible ids that embody it.")] public List<string> Refs { get; set; } = new();
    public string Note { get; set; } = "";
}
