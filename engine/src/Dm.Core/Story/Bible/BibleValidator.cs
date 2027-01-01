using System.Text.Json.Nodes;
using Dm.Core.Common;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.Story.Oracle;

namespace Dm.Core.Story.Bible;

public enum BibleStage
{
    /// <summary>As written by the model: name fields empty, tokens in text.</summary>
    Draft,
    /// <summary>After <see cref="BibleNaming.Apply"/>: every name minted, no tokens left.</summary>
    Named,
}

public sealed class BibleProblem
{
    /// <summary>Stable machine code, e.g. SECRET_CLUES_FEW.</summary>
    public string Code { get; set; } = "";
    /// <summary>Where: "secrets[1]" or an id.</summary>
    public string Path { get; set; } = "";
    /// <summary>Phrased as a repair instruction for the model.</summary>
    public string Message { get; set; } = "";
    /// <summary>"error" blocks acceptance; "warning" is sent back but does not block.</summary>
    public string Severity { get; set; } = "error";
    public override string ToString() => $"[{Code}] {Path}: {Message}";
}

public sealed class CoverageItem
{
    public string Key { get; set; } = "";
    public string Text { get; set; } = "";
    public bool Used { get; set; }
    /// <summary>"declared" (an oracle_usage entry with resolving refs) or "structural" (verified from the bible itself).</summary>
    public string How { get; set; } = "";
    public List<string> Refs { get; set; } = new();
}

public sealed class OracleCoverage
{
    public List<CoverageItem> Items { get; set; } = new();
    public int Used => Items.Count(i => i.Used);
    public double Ratio => Items.Count == 0 ? 1 : (double)Used / Items.Count;
    public IEnumerable<CoverageItem> Unused => Items.Where(i => !i.Used);
}

public sealed class BibleReport
{
    public List<BibleProblem> Problems { get; set; } = new();
    public OracleCoverage? Coverage { get; set; }
    public bool Ok => !Problems.Any(p => p.Severity == "error");
    public IEnumerable<BibleProblem> Errors => Problems.Where(p => p.Severity == "error");
    public bool Has(string code) => Problems.Any(p => p.Code == code);

    /// <summary>The problem list as a repair prompt block.</summary>
    public string RenderRepairInstructions()
    {
        if (Problems.Count == 0) return "The bible is valid.";
        var sb = new System.Text.StringBuilder("Fix these problems and return the whole bible again. Change nothing else.\n");
        foreach (var p in Problems.OrderBy(p => p.Severity == "error" ? 0 : 1))
            sb.Append("- [").Append(p.Code).Append("] ").Append(p.Path).Append(": ").Append(p.Message).Append('\n');
        return sb.ToString();
    }
}

public sealed class BibleValidationOptions
{
    public BibleStage Stage { get; set; } = BibleStage.Named;
    /// <summary>The hand the bible was generated from; enables the coverage report and the oracle checks.</summary>
    public OracleHand? Hand { get; set; }
    public BanList? BanList { get; set; }
    /// <summary>Challenge rating per stat block id, when the rules layer can supply it; enables the over-level check.</summary>
    public IReadOnlyDictionary<string, double>? StatBlockCr { get; set; }
    public IReadOnlyCollection<string>? KnownItemIds { get; set; }
    /// <summary>A stat block is over level when its CR exceeds level_max + this.</summary>
    public double CrHeadroom { get; set; } = 2;
    /// <summary>The world catalog; enables checks of themes, zone purposes and features in each location spec.</summary>
    public Dm.Core.World.WorldCatalog? Catalog { get; set; }
    /// <summary>The opening must name the zone it happens in (new adventures; older ones may leave it empty).</summary>
    public bool RequireOpeningZone { get; set; }
    public int MinEndings { get; set; } = 2;
    public int MinTruths { get; set; } = 3;
}

/// <summary>
/// Deterministic validation of an adventure bible. Every rule has a stable code and a message written so it
/// can be sent back to the model as a repair instruction.
/// </summary>
public static class BibleValidator
{
    private static readonly System.Text.RegularExpressions.Regex Afloat = new(@"\b(mid-?stream|mid-?river|adrift|aboard|on board|on deck|under way|out at sea|a bordo|a la deriva|en mitad del r[ií]o|en alta mar)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Thread id the bootstrap creates from the bible's opening; ending predicates may refer to it.</summary>
    public const string OpeningThreadId = "thr:opening";

    public static BibleReport Validate(AdventureBible bible, IReadOnlyCollection<string> knownStatBlockIds,
        IReadOnlyCollection<string> knownLocationKinds, BibleValidationOptions? options = null)
    {
        options ??= new BibleValidationOptions();
        var report = new BibleReport();
        void Err(string code, string path, string message) => report.Problems.Add(new BibleProblem { Code = code, Path = path, Message = message });
        void Warn(string code, string path, string message) => report.Problems.Add(new BibleProblem { Code = code, Path = path, Message = message, Severity = "warning" });

        // ---- ids -------------------------------------------------------------------------------------
        var ids = new Dictionary<string, string>();
        foreach (var (id, path) in bible.DefinedIds())
        {
            if (string.IsNullOrWhiteSpace(id)) { Err("ID_MISSING", path, "Give this element an id."); continue; }
            if (!ids.TryAdd(id, path)) Err("ID_DUPLICATE", path, $"Id '{id}' is already used by {ids[id]}; ids must be unique.");
            string expected = path.Split('[')[0] switch
            {
                "truths" => Ids.Truth, "factions" => path.EndsWith(".clock") ? Ids.Clock : Ids.Faction, "npcs" => Ids.Npc, "locations" => Ids.Location,
                "items" => Ids.Item, "secrets" => Ids.Secret, "clues" => Ids.Clue, "endings" => Ids.Ending, _ => "",
            };
            if (Ids.Prefix(id) != expected) Err("ID_PREFIX", path, $"Id '{id}' must start with '{expected}:'.");
        }
        bool Known(string? id) => id is not null && ids.ContainsKey(id);
        void Ref(string? id, string path, string what, params string[] prefixes)
        {
            if (string.IsNullOrWhiteSpace(id)) { Err("REF_MISSING", path, $"Set {what}."); return; }
            if (!Known(id)) Err("REF_UNKNOWN", path, $"{what} '{id}' does not exist in the bible. Use an existing id or add the element.");
            else if (prefixes.Length > 0 && !prefixes.Contains(Ids.Prefix(id))) Err("REF_WRONG_KIND", path, $"{what} '{id}' must be one of: {string.Join(", ", prefixes.Select(p => p + ":…"))}.");
        }

        // ---- premise, truths, endings ---------------------------------------------------------------
        if (string.IsNullOrWhiteSpace(bible.Premise.Hook) || string.IsNullOrWhiteSpace(bible.Premise.CentralQuestion) || string.IsNullOrWhiteSpace(bible.Premise.Stakes))
            Err("PREMISE_INCOMPLETE", "premise", "Write the hook, the central question and the stakes.");
        if (options.Hand?.Form is not null && bible.Moves.Count != 4) Err("MOVES_COUNT", "moves", $"Write exactly four moves; there are {bible.Moves.Count}.");
        for (int i = 0; i < bible.Moves.Count; i++)
        {
            var m = bible.Moves[i];
            string mp = $"moves[{i}]";
            if (string.IsNullOrWhiteSpace(m.Happens) || string.IsNullOrWhiteSpace(m.Opens)) Err("MOVE_EMPTY", mp, "A move says what happens and what it opens.");
            Ref(m.LeadsTo, mp + ".leads_to", "leads_to", Ids.Location);
            if (!string.IsNullOrEmpty(m.At)) Ref(m.At, mp + ".at", "at", Ids.Location);
            foreach (string id in m.Who) Ref(id, mp + ".who", "who", Ids.Npc);
            foreach (string id in m.StatBlocks)
                if (!bible.ContentBounds.StatBlocks.Contains(id)) Err("MOVE_STAT_BLOCK", mp, $"Stat block '{id}' is not in content_bounds.stat_blocks. Add it there or use one that is.");
        }
        if (options.Hand?.Form is not null && bible.Moves.Count == 4)
        {
            if (bible.Moves.Select(m => m.Kind).Distinct().Count() < 4) Err("MOVES_ALIKE", "moves", "The four moves are of four different kinds.");
            if (bible.Moves.Count(m => m.Kind == "reversal") != 1) Err("MOVES_REVERSAL", "moves", "Exactly one move is the reversal.");
            if (!bible.Moves.Any(m => m.Kind is "attack" or "chase" or "disaster")) Err("MOVES_TAME", "moves", "At least one move is an attack, a chase or a disaster.");
            if (bible.Moves.Select(m => m.LeadsTo).Distinct().Count() < Math.Min(3, bible.Locations.Count)) Err("MOVES_ONE_PLACE", "moves", "The moves draw the party towards at least three different locations.");
        }
        if (bible.Truths.Count < options.MinTruths) Err("TRUTHS_FEW", "truths", $"Write at least {options.MinTruths} truths; there are {bible.Truths.Count}.");
        for (int i = 0; i < bible.Truths.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(bible.Truths[i].Text)) Err("TRUTH_EMPTY", $"truths[{i}]", "A truth needs text.");
            if (bible.Truths[i].Visibility is not ("dm" or "public")) Err("TRUTH_VISIBILITY", $"truths[{i}]", "Truth visibility is 'dm' or 'public'.");
        }

        // ---- factions and clocks --------------------------------------------------------------------
        for (int i = 0; i < bible.Factions.Count; i++)
        {
            var f = bible.Factions[i];
            string path = $"factions[{i}]";
            if (string.IsNullOrWhiteSpace(f.Goal) || string.IsNullOrWhiteSpace(f.Method)) Err("FACTION_INCOMPLETE", path, $"Faction '{f.Id}' needs a goal and a method.");
            if (f.LeaderNpcId is not null) Ref(f.LeaderNpcId, path + ".leader_npc_id", "Leader", Ids.Npc);
            foreach (var k in f.Knows) Ref(k, path + ".knows", "Known fact", Ids.Truth, Ids.Secret);
            if (f.Clock is null) continue;
            var c = f.Clock;
            string cp = path + ".clock";
            if (c.Segments is not (4 or 6 or 8)) Err("CLOCK_SEGMENTS", cp, $"Clock '{c.Id}' has {c.Segments} segments; use 4, 6 or 8.");
            if (c.Portents.Count != c.Segments || c.Portents.Any(string.IsNullOrWhiteSpace))
                Err("CLOCK_PORTENTS", cp, $"Clock '{c.Id}' needs exactly one non-empty portent per segment ({c.Segments}); it has {c.Portents.Count(p => !string.IsNullOrWhiteSpace(p))}. The last portent is the doom.");
            if (c.Filled < 0 || c.Filled >= Math.Max(1, c.Segments)) Err("CLOCK_FILLED", cp, $"Clock '{c.Id}' starts with {c.Filled} of {c.Segments} filled; start between 0 and {c.Segments - 1}.");
            foreach (var t in c.TickOn.Concat(c.ReduceOn))
                if (!ClockTriggers.IsKnown(t)) Err("CLOCK_TRIGGER_UNKNOWN", cp, $"'{t}' is not a clock trigger. Use: {string.Join(", ", ClockTriggers.PartyInfluenceable.Keys)}.");
            if (!c.TickOn.Concat(c.ReduceOn).Any(ClockTriggers.CanPartyInfluence))
                Err("CLOCK_NO_PARTY_TRIGGER", cp, $"Clock '{c.Id}' ticks only on things the party cannot affect. Add a trigger such as party_fails_vs_faction, party_ignores_portent or neglect.");
            if (string.IsNullOrWhiteSpace(c.ConsequenceAtFull)) Err("CLOCK_NO_CONSEQUENCE", cp, $"Say what happens when clock '{c.Id}' fills.");
            if (c.EndingId is not null) Ref(c.EndingId, cp + ".ending_id", "Ending", Ids.Ending);
        }

        // ---- NPCs -----------------------------------------------------------------------------------
        var secretOwners = new Dictionary<string, string>();
        for (int i = 0; i < bible.Npcs.Count; i++)
        {
            var n = bible.Npcs[i];
            string path = $"npcs[{i}]";
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(n.Want)) missing.Add("want");
            if (string.IsNullOrWhiteSpace(n.Method)) missing.Add("method");
            if (string.IsNullOrWhiteSpace(n.Secret)) missing.Add("secret");
            if (missing.Count > 0) Err("NPC_INCOMPLETE", path, $"NPC '{n.Id}' is missing {string.Join(", ", missing)}. Every NPC needs a want, a method and a secret.");
            if (n.Secret.StartsWith("sec:", StringComparison.Ordinal))
            {
                Ref(n.Secret, path + ".secret", "Secret", Ids.Secret);
                if (secretOwners.TryGetValue(n.Secret, out var other) && bible.Secret(n.Secret) is { Shared: false })
                    Err("NPC_SECRET_SHARED", path, $"NPCs '{other}' and '{n.Id}' both have secret '{n.Secret}'. Give one a different secret or mark the secret shared.");
                secretOwners.TryAdd(n.Secret, n.Id);
                if (Known(n.Secret) && !n.Knows.Contains(n.Secret)) Err("NPC_SECRET_NOT_KNOWN", path, $"NPC '{n.Id}' has secret '{n.Secret}' but it is not in their knows list. Add it.");
            }
            if (n.FactionId is not null) Ref(n.FactionId, path + ".faction_id", "Faction", Ids.Faction);
            Ref(n.HomeLocationId, path + ".home_location_id", "Home location", Ids.Location);
            if (n.HomeZoneId is not null && bible.Location(n.HomeLocationId) is { } home && home.Spec.Zones.All(z => z.Id != n.HomeZoneId))
                Err("NPC_ZONE_UNKNOWN", path, $"Zone '{n.HomeZoneId}' does not exist in '{n.HomeLocationId}'.");
            foreach (var k in n.Knows) Ref(k, path + ".knows", "Known fact", Ids.Truth, Ids.Secret);
            if (n.Status is not ("alive" or "dead" or "missing" or "unknown")) Err("NPC_STATUS", path, "Status is alive, dead, missing or unknown.");
            if (string.IsNullOrWhiteSpace(n.StatBlockRef)) Err("NPC_NO_STATBLOCK", path, $"NPC '{n.Id}' needs a stat block id from content_bounds.stat_blocks.");
            else
            {
                if (!knownStatBlockIds.Contains(n.StatBlockRef)) Err("STATBLOCK_UNKNOWN", path, $"Stat block '{n.StatBlockRef}' does not exist in the rules. Pick one from the supplied list.");
                else if (!bible.ContentBounds.StatBlocks.Contains(n.StatBlockRef)) Err("STATBLOCK_NOT_ALLOWED", path, $"Stat block '{n.StatBlockRef}' is not listed in content_bounds.stat_blocks. Add it there or pick a listed one.");
            }
            if (string.IsNullOrWhiteSpace(n.Voice.Register) || string.IsNullOrWhiteSpace(n.Voice.Sample) || n.Voice.Tics.Count == 0)
                Err("NPC_VOICE_INCOMPLETE", path, $"NPC '{n.Id}' needs a voice sheet: register, at least one tic and one sample line.");
        }
        // Voice sheets must differ: identical sample lines or identical tics are the model repeating itself.
        for (int i = 0; i < bible.Npcs.Count; i++)
            for (int j = i + 1; j < bible.Npcs.Count; j++)
            {
                var va = Text.TextNorm.ContentSet(bible.Npcs[i].Voice.Sample);
                var vb = Text.TextNorm.ContentSet(bible.Npcs[j].Voice.Sample);
                if (va.Count >= 4 && vb.Count >= 4 && (double)va.Intersect(vb).Count() / Math.Min(va.Count, vb.Count) >= 0.7)
                    Warn("NPC_VOICE_OVERLAP", $"npcs[{j}].voice", $"'{bible.Npcs[i].Id}' and '{bible.Npcs[j].Id}' have near-identical sample lines. Make their voices distinct.");
            }

        // ---- locations and the node graph -----------------------------------------------------------
        var adjacency = bible.Locations.ToDictionary(l => l.Id, _ => new HashSet<string>());
        for (int i = 0; i < bible.Locations.Count; i++)
        {
            var l = bible.Locations[i];
            string path = $"locations[{i}]";
            if (!knownLocationKinds.Contains(l.Spec.Kind))
                Err("LOCATION_KIND_UNKNOWN", path + ".spec.kind", $"'{l.Spec.Kind}' is not a location kind the game can build. Use one of: {string.Join(", ", knownLocationKinds.OrderBy(k => k))}.");
            if (l.Spec.Size is not ("small" or "medium" or "large")) Err("LOCATION_SIZE", path + ".spec.size", "Size is small, medium or large.");
            if (l.Spec.Zones.GroupBy(z => z.Id).Any(g => g.Count() > 1 || g.Key.Length == 0)) Err("ZONE_ID", path + ".spec.zones", "Zone ids must be non-empty and unique within the location.");
            if (options.Catalog is { } catalog && catalog.FindLocationKind(l.Spec.Kind) is { } kindDef)
            {
                if (!string.IsNullOrEmpty(l.Spec.Theme) && !kindDef.Themes.Contains(l.Spec.Theme) && kindDef.Theme != l.Spec.Theme)
                    Err("LOCATION_THEME_UNKNOWN", path + ".spec.theme", $"Theme '{l.Spec.Theme}' does not exist for kind '{l.Spec.Kind}'. Use one of: {string.Join(", ", kindDef.Themes)}; or null for the default.");
                foreach (var z in l.Spec.Zones)
                    if (catalog.FindZonePurpose(z.Kind) is null)
                        Err("ZONE_KIND_UNKNOWN", path + ".spec.zones", $"Zone '{z.Id}' has kind '{z.Kind}', which the game cannot build. Purposes that suit a {l.Spec.Kind}: {string.Join(", ", kindDef.ZonePurposes)}.");
                    else if (options.RequireOpeningZone && !kindDef.Outdoors && catalog.FindZonePurpose(z.Kind)!.Setting == "outdoor" && !kindDef.ZonePurposes.Contains(z.Kind))
                        Err("ZONE_OUTDOORS", path + ".spec.zones", $"Zone '{z.Id}' is a {z.Kind}, open ground, but a {l.Spec.Kind} is built indoors, walled and roofed. Move it to an outdoor location (a village or road with the feature lake_shore, river or bridge), or give it a purpose that suits a {l.Spec.Kind}: {string.Join(", ", kindDef.ZonePurposes)}.");
                foreach (var feature in l.Spec.Features)
                    if (catalog.FindFeature(feature) is null)
                        Err("FEATURE_UNKNOWN", path + ".spec.features", $"Feature '{feature}' does not exist. Features that suit a {l.Spec.Kind}: {string.Join(", ", kindDef.Features)}.");
            }
            foreach (var (z, f) in l.Spec.Zones.SelectMany(z => z.Folk.Select(f => (z, f))))
                if (string.IsNullOrWhiteSpace(f.Who) || f.Count is < 1 or > 10 || !Dm.Core.World.FolkSpec.Poses.Contains(f.Doing))
                    Err("FOLK_INVALID", path + ".spec.zones", $"Zone '{z.Id}': each folk entry says who (plain words), a count from 1 to 10 and doing, one of {string.Join(", ", Dm.Core.World.FolkSpec.Poses)}.");
            if (l.Spec.Zones.Sum(z => z.Folk.Sum(f => f.Count)) is > 16 and var crowd)
                Err("FOLK_TOO_MANY", path + ".spec.zones", $"{crowd} nameless people in '{l.Id}'; a location shows at most 16. Lower the counts and do not describe more.");
            if (string.IsNullOrWhiteSpace(l.Summary)) Err("LOCATION_NO_SUMMARY", path, $"Describe location '{l.Id}' in a sentence or two.");
            foreach (var e in l.Entrances)
            {
                if (e.From == l.Id) { Err("ENTRANCE_SELF", path + ".entrances", $"Location '{l.Id}' lists itself as an entrance."); continue; }
                if (!adjacency.ContainsKey(e.From)) { Err("REF_UNKNOWN", path + ".entrances", $"Entrance source '{e.From}' does not exist in the bible."); continue; }
                adjacency[l.Id].Add(e.From);
                adjacency[e.From].Add(l.Id);
            }
            foreach (var slot in l.EncounterSlots)
            {
                if (slot.Kind is not ("combat" or "social" or "hazard" or "puzzle" or "exploration")) Err("ENCOUNTER_KIND", path + ".encounter_slots", $"Encounter kind '{slot.Kind}' is not one of combat, social, hazard, puzzle, exploration.");
                foreach (var sb in slot.StatBlocks)
                {
                    if (!knownStatBlockIds.Contains(sb)) Err("STATBLOCK_UNKNOWN", path + ".encounter_slots", $"Stat block '{sb}' does not exist in the rules.");
                    else if (!bible.ContentBounds.StatBlocks.Contains(sb)) Err("STATBLOCK_NOT_ALLOWED", path + ".encounter_slots", $"Stat block '{sb}' is not listed in content_bounds.stat_blocks.");
                }
            }
        }
        if (!adjacency.ContainsKey(bible.StartLocationId))
            Err("GRAPH_START_UNKNOWN", "start_location_id", $"Start location '{bible.StartLocationId}' is not one of the bible's locations.");
        else
        {
            var reached = new HashSet<string> { bible.StartLocationId };
            var queue = new Queue<string>(reached);
            while (queue.Count > 0)
                foreach (var next in adjacency[queue.Dequeue()])
                    if (reached.Add(next)) queue.Enqueue(next);
            foreach (var l in bible.Locations)
                if (!reached.Contains(l.Id)) Err("GRAPH_DISCONNECTED", l.Id, $"Location '{l.Id}' cannot be reached from the start '{bible.StartLocationId}'. Add an entrance from a reachable location.");
        }
        for (int i = 0; i < bible.Locations.Count; i++)
        {
            var l = bible.Locations[i];
            int ways = adjacency.TryGetValue(l.Id, out var adj) ? Math.Max(adj.Count, l.Entrances.Count(e => e.From != l.Id)) : 0;
            if (l.Key && l.Id != bible.StartLocationId && ways < 2)
                Err("NODE_FEW_ENTRANCES", $"locations[{i}]", $"Key location '{l.Id}' has {ways} way(s) in; a key node needs at least 2 so one blocked route cannot stall the adventure.");
        }
        if (bible.Locations.Count > 0 && !bible.Locations.Any(l => l.Key)) Err("GRAPH_NO_KEY_NODE", "locations", "Mark at least one location as key.");
        foreach (var id in bible.Opening.PresentNpcIds) Ref(id, "opening.present_npc_ids", "Opening NPC", Ids.Npc);
        if (string.IsNullOrWhiteSpace(bible.Opening.Situation) || string.IsNullOrWhiteSpace(bible.Opening.FirstBeat))
            Err("OPENING_INCOMPLETE", "opening", "Write the opening situation and the first beat that demands a response.");
        if (bible.Location(bible.StartLocationId) is { } startsAt)
        {
            string zones = string.Join(", ", startsAt.Spec.Zones.Select(z => $"{z.Id} ({z.Name})"));
            if (bible.Opening.ZoneId.Length > 0 ? !startsAt.Spec.Zones.Exists(z => z.Id == bible.Opening.ZoneId) : options.RequireOpeningZone && startsAt.Spec.Zones.Count > 0)
                Err("OPENING_ZONE", "opening.zone_id", $"Say in which zone of the start location '{startsAt.Id}' the party stands as the scene opens: {zones}. The situation must take place there. If it happens elsewhere, change start_location_id or rewrite the situation.");
            for (int i = 0; i < bible.Opening.Elsewhere.Count; i++)
            {
                var e = bible.Opening.Elsewhere[i];
                if (!bible.Opening.PresentNpcIds.Contains(e.NpcId) || !startsAt.Spec.Zones.Exists(z => z.Id == e.ZoneId))
                    Err("OPENING_ELSEWHERE", $"opening.elsewhere[{i}]", $"Name one of present_npc_ids and a zone of the start location: {zones}.");
            }
            if (options.RequireOpeningZone && Afloat.Match(bible.Opening.Situation + " " + bible.Opening.FirstBeat) is { Success: true } adrift)
                Err("OPENING_MOVING", "opening.situation", $"The opening happens \"{adrift.Value}\", but the party stands on the map of '{startsAt.Id}', which cannot float or move. Open the moment after: the ferry has just grounded, the cart has just stopped, and what was urgent on board is urgent on this ground. Rewrite situation and first_beat so.");
        }

        // ---- items ----------------------------------------------------------------------------------
        for (int i = 0; i < bible.Items.Count; i++)
        {
            var it = bible.Items[i];
            Ref(it.HeldBy, $"items[{i}].held_by", "Holder", Ids.Npc, Ids.Location);
            if (string.IsNullOrWhiteSpace(it.Name)) Err("ITEM_NO_NAME", $"items[{i}]", "Give the item a common-noun name such as 'the tally book'.");
            if (it.ItemRef is not null && options.KnownItemIds is not null && !options.KnownItemIds.Contains(it.ItemRef))
                Err("ITEM_UNKNOWN", $"items[{i}].item_ref", $"Rules item '{it.ItemRef}' does not exist.");
        }
        if (options.KnownItemIds is not null)
            foreach (var item in bible.ContentBounds.Items)
                if (!options.KnownItemIds.Contains(item)) Err("ITEM_UNKNOWN", "content_bounds.items", $"Rules item '{item}' does not exist.");

        // ---- secrets and the three-clue rule --------------------------------------------------------
        for (int i = 0; i < bible.Clues.Count; i++)
        {
            var c = bible.Clues[i];
            string path = $"clues[{i}]";
            Ref(c.Reveals, path + ".reveals", "Revealed secret", Ids.Secret);
            foreach (var a in c.Anchors) Ref(a, path + ".anchors", "Anchor", Ids.Location, Ids.Npc, Ids.Item);
            if (c.Floating && c.Anchors.Count > 0) Err("CLUE_FLOATING_ANCHORED", path, $"Clue '{c.Id}' is floating but has anchors. A floating clue has none; an anchored clue is not floating.");
            if (!c.Floating && c.Anchors.Count == 0) Err("CLUE_NO_ANCHOR", path, $"Clue '{c.Id}' is neither floating nor anchored. Anchor it to a location or NPC, or mark it floating.");
            if (string.IsNullOrWhiteSpace(c.Form)) Err("CLUE_NO_FORM", path, $"Say what form clue '{c.Id}' takes.");
        }
        for (int i = 0; i < bible.Secrets.Count; i++)
        {
            var s = bible.Secrets[i];
            string path = $"secrets[{i}]";
            if (string.IsNullOrWhiteSpace(s.Text)) Err("SECRET_EMPTY", path, "A secret needs text.");
            if (s.Importance is < 1 or > 3) Err("SECRET_IMPORTANCE", path, "Importance is 1, 2 or 3.");
            foreach (var p in s.PointsTo) Ref(p, path + ".points_to", "Secret subject", Ids.Npc, Ids.Faction, Ids.Location, Ids.Item);
            if (s.KeyTerms.Count < 2) Err("SECRET_KEY_TERMS", path, $"Secret '{s.Id}' needs at least 2 key terms (distinctive words that would give it away), so leaks can be detected.");
            if (s.Importance < 3) continue;
            var clues = bible.Clues.Where(c => c.Reveals == s.Id).ToList();
            int anchors = clues.SelectMany(c => c.Anchors).Distinct().Count();
            if (clues.Count < 3) Err("SECRET_CLUES_FEW", path, $"Secret '{s.Id}' is importance 3 but has {clues.Count} clue(s). Three-clue rule: write at least 3 clues that point to it.");
            if (anchors < 2) Err("SECRET_ANCHORS_FEW", path, $"The clues for secret '{s.Id}' sit at {anchors} distinct anchor(s). Anchor them at 2 or more different locations or NPCs.");
            if (!clues.Any(c => c.Floating)) Err("SECRET_NO_FLOATING_CLUE", path, $"Secret '{s.Id}' has no floating clue. Add one clue with floating=true and no anchors, so the DM can place it wherever the party goes.");
        }
        if (bible.Secrets.Count > 0 && !bible.Secrets.Any(s => s.Importance == 3)) Err("SECRET_NO_KEY", "secrets", "At least one secret must be importance 3: the thing the adventure turns on.");
        foreach (var l in bible.Locations)
        {
            int anchored = bible.Clues.Count(c => c.Anchors.Contains(l.Id));
            if (anchored > l.ClueSlots) Warn("CLUE_SLOTS_EXCEEDED", l.Id, $"{anchored} clues are anchored at '{l.Id}' but it has {l.ClueSlots} clue slot(s). Raise clue_slots or move a clue.");
        }

        // ---- endings --------------------------------------------------------------------------------
        if (bible.Endings.Count < options.MinEndings) Err("ENDINGS_FEW", "endings", $"Write at least {options.MinEndings} different endings; there are {bible.Endings.Count}.");
        for (int i = 0; i < bible.Endings.Count; i++)
        {
            var e = bible.Endings[i];
            string path = $"endings[{i}].predicate";
            if (!EndingPredicate.TryParse(e.Predicate, out var pred, out var error))
            {
                Err("ENDING_PREDICATE_INVALID", path, $"Ending '{e.Id}': {error}. Use atoms like clock(clk:x).full, secret(sec:x).revealed, status(npc:x)=dead, fact(item:x, held_by, npc:y), flag(name), joined by ' and ' / ' or '.");
                continue;
            }
            foreach (var a in pred.Atoms())
            {
                switch (a.Kind)
                {
                    case "clock_full": Ref(a.Arg1, path, "Clock", Ids.Clock); break;
                    case "secret_revealed": Ref(a.Arg1, path, "Secret", Ids.Secret); break;
                    case "thread_resolved" or "thread_failed":
                        if (a.Arg1 != OpeningThreadId) Err("REF_UNKNOWN", path, $"Thread '{a.Arg1}' does not exist at the start; only '{OpeningThreadId}' does.");
                        break;
                    case "status": Ref(a.Arg1, path, "Entity", Ids.Npc, Ids.Item, Ids.Location, Ids.Faction); break;
                    case "fact":
                        Ref(a.Arg1, path, "Fact subject");
                        if (a.Arg3 is not null && a.Arg3.Contains(':') && Ids.Prefix(a.Arg3) is Ids.Npc or Ids.Location or Ids.Item or Ids.Faction) Ref(a.Arg3, path, "Fact object");
                        break;
                }
            }
        }

        // ---- content bounds -------------------------------------------------------------------------
        var b = bible.ContentBounds;
        if (b.LevelMin < 1 || b.LevelMax > 20 || b.LevelMin > b.LevelMax)
            Err("BOUNDS_LEVEL_RANGE", "content_bounds", $"Level range {b.LevelMin}–{b.LevelMax} is invalid; use 1 ≤ level_min ≤ level_max ≤ 20.");
        foreach (var sb in b.StatBlocks)
        {
            if (!knownStatBlockIds.Contains(sb)) Err("STATBLOCK_UNKNOWN", "content_bounds.stat_blocks", $"Stat block '{sb}' does not exist in the rules. Remove it or pick one from the supplied list.");
            else if (options.StatBlockCr is not null && options.StatBlockCr.TryGetValue(sb, out double cr) && cr > b.LevelMax + options.CrHeadroom)
                Err("STATBLOCK_OVER_LEVEL", "content_bounds.stat_blocks", $"Stat block '{sb}' is CR {cr:0.##}, too strong for a party of level {b.LevelMin}–{b.LevelMax} (limit CR {b.LevelMax + options.CrHeadroom:0.##}).");
        }

        // ---- companions -----------------------------------------------------------------------------
        for (int i = 0; i < bible.Companions.Count; i++)
        {
            var c = bible.Companions[i];
            string path = $"companions[{i}]";
            Ref(c.NpcId, path + ".npc_id", "Companion NPC", Ids.Npc);
            if (c.Values.Count < 2) Err("COMPANION_VALUES_FEW", path, $"Companion '{c.NpcId}' needs at least 2 values to judge the party by.");
            foreach (var v in c.Values)
            {
                if (string.IsNullOrWhiteSpace(v.Statement) || v.Approves.Count + v.Objects.Count == 0)
                    Err("COMPANION_VALUE_EMPTY", path, $"Each value of '{c.NpcId}' needs a statement and at least one act tag it approves of or objects to.");
                foreach (var tag in v.Approves.Concat(v.Objects))
                    if (!ActTags.IsKnown(tag)) Err("COMPANION_TAG_UNKNOWN", path, $"'{tag}' is not an act tag. Use: {string.Join(", ", ActTags.All)}.");
            }
        }

        // ---- names, tokens, banned text -------------------------------------------------------------
        var strings = new List<(string Path, string Text)>();
        CollectStrings(JsonNode.Parse(Json.Serialize(bible))!, "", strings);
        foreach (var (path, text) in strings)
        {
            foreach (var token in BibleNaming.TokensIn(text))
            {
                if (!Known(token)) Err("NAME_TOKEN_UNKNOWN", path, $"Token '{{{token}}}' names nothing in the bible. Use the id of an existing NPC, location, faction or item.");
                else if (options.Stage == BibleStage.Named) Err("NAME_TOKEN_UNRESOLVED", path, $"Token '{{{token}}}' was not replaced by the naming pass.");
            }
            // `oracle_usage[n].element` echoes the engine's own key for a hand element ("constraint:no_mysterious_stranger"):
            // it is not prose and the model cannot reword it.
            bool handKey = path.StartsWith("oracle_usage[", StringComparison.Ordinal) && path.EndsWith("].element", StringComparison.Ordinal);
            if (options.BanList is not null && !handKey && !path.StartsWith("name_map", StringComparison.Ordinal) && !path.StartsWith("short_name_map", StringComparison.Ordinal))
                foreach (var v in options.BanList.FindViolations(text))
                    Err("BANNED_TOKEN", path, $"'{v.Token}' is on the ban-list ({v.Category}). Rewrite without it; refer to people and places only by their {{id}} tokens.");
        }
        void NameCheck(string id, string name, string path)
        {
            if (options.Stage == BibleStage.Draft && name.Length > 0)
                Err("NAME_TYPED_BY_MODEL", path, $"'{id}' has the name '{name}'. Leave name empty: the engine mints names. Refer to it as {{{id}}} in text.");
            if (options.Stage == BibleStage.Named && name.Length == 0)
                Err("NAME_MISSING", path, $"'{id}' has no name; run the naming pass.");
        }
        for (int i = 0; i < bible.Npcs.Count; i++) NameCheck(bible.Npcs[i].Id, bible.Npcs[i].Name, $"npcs[{i}].name");
        for (int i = 0; i < bible.Factions.Count; i++) NameCheck(bible.Factions[i].Id, bible.Factions[i].Name, $"factions[{i}].name");
        for (int i = 0; i < bible.Locations.Count; i++) NameCheck(bible.Locations[i].Id, bible.Locations[i].Name, $"locations[{i}].name");
        if (options.Stage == BibleStage.Named)
        {
            foreach (var g in bible.Npcs.Where(n => !string.IsNullOrEmpty(n.ShortName)).GroupBy(n => Text.TextNorm.Fold(n.ShortName)))
                if (g.Count() > 1) Warn("NAME_GIVEN_DUPLICATE", "npcs", $"NPCs {string.Join(", ", g.Select(n => n.Id))} share the given name '{g.First().ShortName}'. Distinct first names keep references unambiguous.");
        }

        // ---- oracle hand ----------------------------------------------------------------------------
        if (options.Hand is not null) report.Coverage = CheckOracle(bible, options.Hand, Known, Err, Warn);
        return report;
    }

    private static OracleCoverage CheckOracle(AdventureBible bible, OracleHand hand, Func<string?, bool> known,
        Action<string, string, string> err, Action<string, string, string> warn)
    {
        var coverage = new OracleCoverage();
        if (bible.OracleHandId.Length > 0 && bible.OracleHandId != hand.Id)
            err("ORACLE_HAND_MISMATCH", "oracle_hand_id", $"The bible cites hand '{bible.OracleHandId}' but was validated against '{hand.Id}'.");

        var cultures = new HashSet<string>(hand.Cultures);
        var usedCultures = new HashSet<string>(bible.Npcs.Select(n => n.Culture).Concat(bible.Factions.Select(f => f.Culture)).Concat(bible.Locations.Select(l => l.Culture)).Where(c => c.Length > 0));
        foreach (var c in usedCultures)
            if (!cultures.Contains(c)) err("ORACLE_CULTURE_UNKNOWN", "culture", $"Culture '{c}' was not drawn for this campaign. Use only: {string.Join(", ", hand.Cultures)}.");
        var handTones = hand.Tones.Select(t => Text.TextNorm.Fold(t.Text)).ToHashSet();
        var bibleTones = bible.Tone.Select(Text.TextNorm.Fold).ToHashSet();

        var declared = new Dictionary<string, OracleUse>();
        for (int i = 0; i < bible.OracleUsage.Count; i++)
        {
            var u = bible.OracleUsage[i];
            declared[u.Element] = u;
            foreach (var r in u.Refs)
                if (!known(r)) err("ORACLE_USE_REF_UNKNOWN", $"oracle_usage[{i}]", $"Usage of '{u.Element}' points to '{r}', which does not exist in the bible.");
        }
        var elements = hand.Elements();
        var keys = elements.Select(e => e.Key).ToHashSet();
        foreach (var u in bible.OracleUsage)
            if (!keys.Contains(u.Element)) warn("ORACLE_USE_UNKNOWN_ELEMENT", "oracle_usage", $"'{u.Element}' is not an element of the oracle hand. Valid keys: {string.Join(", ", keys)}.");

        foreach (var (key, text) in elements)
        {
            var item = new CoverageItem { Key = key, Text = text };
            if (key.StartsWith("tone:", StringComparison.Ordinal))
            {
                item.Used = bibleTones.Contains(Text.TextNorm.Fold(text));
                item.How = "structural";
                if (!item.Used) err("ORACLE_TONE_MISMATCH", "tone", $"The hand's tone '{text}' is missing from the bible's tone list. Tone must be exactly: {string.Join(", ", hand.Tones.Select(t => t.Text))}.");
            }
            else if (key.StartsWith("culture:", StringComparison.Ordinal))
            {
                string id = key["culture:".Length..];
                item.Used = usedCultures.Contains(id);
                item.How = "structural";
                if (!item.Used) err("ORACLE_ELEMENT_UNUSED", "culture", $"No NPC, faction or location belongs to the drawn culture '{id}'. Give at least one of them that culture.");
            }
            else if (key.StartsWith("location:", StringComparison.Ordinal))
            {
                int index = int.Parse(key["location:".Length..]);
                var entry = hand.LocationSet.Entries[index];
                var match = bible.Locations.Where(l => l.OracleLocationIndex == index).ToList();
                item.How = "structural";
                item.Refs = match.Select(l => l.Id).ToList();
                if (match.Count == 0)
                    err("ORACLE_LOCATION_MISSING", "locations", $"No location realises the drawn location #{index} ({entry.Kind}: {entry.Flavour}). Add a location with oracle_location_index={index} and spec.kind='{entry.Kind}'.");
                else if (match.Any(l => l.Spec.Kind != entry.Kind))
                    err("ORACLE_LOCATION_KIND", match[0].Id, $"Location '{match[0].Id}' realises drawn location #{index}, which is kind '{entry.Kind}', but its spec.kind is '{match[0].Spec.Kind}'.");
                else item.Used = true;
            }
            else
            {
                item.How = "declared";
                if (declared.TryGetValue(key, out var use) && use.Refs.Count > 0 && use.Refs.All(known))
                {
                    item.Used = true;
                    item.Refs = new List<string>(use.Refs);
                }
                else
                    err("ORACLE_ELEMENT_UNUSED", "oracle_usage", $"The drawn element {key} (\"{text}\") is not used. Build it into the bible and add an oracle_usage entry for '{key}' with the ids that embody it.");
            }
            coverage.Items.Add(item);
        }
        return coverage;
    }

    private static void CollectStrings(JsonNode node, string path, List<(string, string)> into)
    {
        if (node is JsonObject obj)
            foreach (var (key, child) in obj)
            {
                if (child is null) continue;
                CollectStrings(child, path.Length == 0 ? key : path + "." + key, into);
            }
        else if (node is JsonArray arr)
            for (int i = 0; i < arr.Count; i++)
            {
                if (arr[i] is { } child) CollectStrings(child, $"{path}[{i}]", into);
            }
        else if (node is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0)
            into.Add((path, s));
    }
}
