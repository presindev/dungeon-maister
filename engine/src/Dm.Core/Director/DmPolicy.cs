using System.Text;
using System.Text.Json;

namespace Dm.Core.Director;

/// <summary>
/// The DM-craft policy pack (<c>dm/policy/*.json</c>): adjudication procedure, DC ladder, stakes, social rules,
/// companions, pacing and voice. It is data: the pack is rendered into the DM's stable system prefix and a few
/// numbers (improvised damage by level) are read by the effect validator. Swap the file to swap the policy.
/// </summary>
public sealed class DmPolicy
{
    public string Id { get; private set; } = "none";
    public string Status { get; private set; } = "";
    /// <summary>The text injected into the DM prompt.</summary>
    public string PromptText { get; private set; } = "";
    public IReadOnlyList<int> DcLadder { get; private set; } = new[] { 5, 10, 15, 20, 25, 30 };
    public IReadOnlyDictionary<int, string> DifficultyWords { get; private set; } = new Dictionary<int, string>
    {
        [5] = "Very easy", [10] = "Easy", [15] = "Medium", [20] = "Hard", [25] = "Very hard", [30] = "Nearly impossible",
    };
    private readonly List<(int From, int To, string Nuisance, string Deadly, int DcNuisance, int DcDeadly)> _damage = new();

    /// <summary>Sections of the pack that are not instructions for play and stay out of the prompt.</summary>
    private static readonly HashSet<string> SkipSections = new()
    {
        "id", "version", "provenance", "status", "review", "death_and_succession", "defeat", "advancement", "encounter_budget", "freedom_evidence_tests", "blockers", "known_source_disagreements",
    };
    private static readonly HashSet<string> SkipKeys = new()
    {
        "source_urls", "interview_q", "confidence", "basis", "why", "worked_example_ref", "step", "optional",
    };

    /// <summary>What losing a fight costs (policy section <c>defeat</c>; research-provisional).</summary>
    public DefeatPolicy Defeat { get; private set; } = new();
    /// <summary>Experience for story milestones (policy section <c>advancement</c>; research-provisional).</summary>
    public AdvancementPolicy Advancement { get; private set; } = new();

    /// <summary>How large a fight a plan may start (policy section <c>encounter_budget</c>; SRD table, research-provisional small-party rule).</summary>
    public EncounterPolicy Encounters { get; private set; } = new();

    public static DmPolicy Empty() => new() { PromptText = "" };

    public static DmPolicy Load(string path) => FromJson(File.ReadAllText(path));

    public static DmPolicy FromJson(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        var p = new DmPolicy
        {
            Id = root.TryGetProperty("id", out var id) ? id.GetString() ?? "policy" : "policy",
            Status = root.TryGetProperty("status", out var st) ? st.GetString() ?? "" : "",
        };
        var sb = new StringBuilder();
        foreach (var section in root.EnumerateObject())
        {
            if (SkipSections.Contains(section.Name)) continue;
            sb.Append("## ").Append(Title(section.Name)).Append('\n');
            Render(sb, section.Value, 0);
            sb.Append('\n');
        }
        p.PromptText = sb.ToString().TrimEnd();

        if (root.TryGetProperty("advancement", out var adv) && adv.ValueKind == JsonValueKind.Object)
        {
            var a = new AdvancementPolicy();
            if (adv.TryGetProperty("milestone_xp_per_level", out var mx0) && mx0.TryGetInt32(out int mxp)) a.MilestoneXpPerLevel = Math.Clamp(mxp, 0, 1000);
            if (adv.TryGetProperty("clue_xp_per_level", out var cx) && cx.TryGetInt32(out int cxp)) a.ClueXpPerLevel = Math.Clamp(cxp, 0, 1000);
            if (adv.TryGetProperty("max_milestones_per_turn", out var mm) && mm.TryGetInt32(out int mmv)) a.MaxMilestonesPerTurn = Math.Clamp(mmv, 0, 5);
            p.Advancement = a;
        }
        if (root.TryGetProperty("defeat", out var defeat) && defeat.ValueKind == JsonValueKind.Object)
        {
            var d = new DefeatPolicy();
            if (defeat.TryGetProperty("principles", out var pr) && pr.ValueKind == JsonValueKind.Array) d.Principles = pr.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList();
            if (defeat.TryGetProperty("merciless_types", out var mt) && mt.ValueKind == JsonValueKind.Array) d.MercilessTypes = mt.EnumerateArray().Select(x => (x.GetString() ?? "").ToLowerInvariant()).ToHashSet();
            if (defeat.TryGetProperty("mercy_min_intelligence", out var mi) && mi.TryGetInt32(out int miv)) d.MercyMinIntelligence = miv;
            if (defeat.TryGetProperty("hours_lost", out var hl) && hl.TryGetInt32(out int hlv)) d.HoursLost = Math.Clamp(hlv, 0, 24);
            if (defeat.TryGetProperty("min_costs", out var mn) && mn.TryGetInt32(out int mnv)) d.MinCosts = Math.Max(0, mnv);
            if (defeat.TryGetProperty("max_costs", out var mx) && mx.TryGetInt32(out int mxv)) d.MaxCosts = Math.Max(d.MinCosts, mxv);
            if (defeat.TryGetProperty("costs", out var costs) && costs.ValueKind == JsonValueKind.Array)
                foreach (var c in costs.EnumerateArray())
                    d.Costs.Add(new DefeatCost
                    {
                        Id = c.TryGetProperty("id", out var ci) ? ci.GetString() ?? "" : "",
                        When = c.TryGetProperty("when", out var cw) ? cw.GetString() ?? "" : "",
                        How = c.TryGetProperty("how", out var ch) ? ch.GetString() ?? "" : "",
                    });
            p.Defeat = d;
        }

        if (root.TryGetProperty("encounter_budget", out var eb) && eb.ValueKind == JsonValueKind.Object)
        {
            var enc = new EncounterPolicy();
            enc.Enabled = true;
            if (eb.TryGetProperty("ceiling", out var ceil)) enc.Ceiling = ceil.GetString() ?? "high";
            if (eb.TryGetProperty("small_party", out var small) && small.ValueKind == JsonValueKind.Object)
            {
                if (small.TryGetProperty("max_characters", out var mc) && mc.TryGetInt32(out int mcv)) enc.SmallPartyMaxCharacters = mcv;
                if (small.TryGetProperty("max_level", out var ml) && ml.TryGetInt32(out int mlv)) enc.SmallPartyMaxLevel = mlv;
                if (small.TryGetProperty("ceiling", out var sc)) enc.SmallPartyCeiling = sc.GetString() ?? "low";
                if (small.TryGetProperty("max_hostiles_per_character", out var mh) && mh.TryGetInt32(out int mhv)) enc.SmallPartyMaxHostilesPerCharacter = mhv;
            }
            p.Encounters = enc;
        }

        if (root.TryGetProperty("adjudication", out var adj) && adj.TryGetProperty("dc_ladder", out var ladder) && ladder.ValueKind == JsonValueKind.Array)
        {
            var dcs = new List<int>();
            var words = new Dictionary<int, string>();
            foreach (var e in ladder.EnumerateArray())
            {
                if (!e.TryGetProperty("dc", out var dc) || !dc.TryGetInt32(out int n)) continue;
                dcs.Add(n);
                if (e.TryGetProperty("difficulty", out var w)) words[n] = w.GetString() ?? "";
            }
            if (dcs.Count > 0) { p.DcLadder = dcs; p.DifficultyWords = words; }
        }
        if (root.TryGetProperty("improvised_damage_and_effects", out var imp) && imp.TryGetProperty("damage_by_level", out var rows) && rows.ValueKind == JsonValueKind.Array)
            foreach (var r in rows.EnumerateArray())
            {
                string levels = r.TryGetProperty("levels", out var lv) ? lv.GetString() ?? "" : "";
                var parts = levels.Split('-');
                if (parts.Length != 2 || !int.TryParse(parts[0], out int from) || !int.TryParse(parts[1], out int to)) continue;
                p._damage.Add((from, to, DiceOf(r, "nuisance"), DiceOf(r, "deadly"),
                    r.TryGetProperty("save_dc_nuisance", out var a) && a.TryGetInt32(out int x) ? x : 11,
                    r.TryGetProperty("save_dc_deadly", out var b) && b.TryGetInt32(out int y) ? y : 13));
            }
        return p;
    }

    private static string DiceOf(JsonElement row, string key)
    {
        string s = row.TryGetProperty(key, out var v) ? v.GetString() ?? "" : "";
        int sp = s.IndexOf(' ');
        return sp > 0 ? s[..sp] : s;
    }

    public string DifficultyWord(int dc) => DifficultyWords.TryGetValue(dc, out var w) ? w : $"DC {dc}";

    /// <summary>Dice the policy allows for improvised damage at this party level: (nuisance, deadly, save DCs).</summary>
    public (string Nuisance, string Deadly, int DcNuisance, int DcDeadly) ImprovisedDamage(int partyLevel)
    {
        foreach (var r in _damage)
            if (partyLevel >= r.From && partyLevel <= r.To) return (r.Nuisance, r.Deadly, r.DcNuisance, r.DcDeadly);
        return ("1d10", "2d10", 11, 13);
    }

    private static string Title(string key) => char.ToUpperInvariant(key[0]) + key[1..].Replace('_', ' ');

    private static void Render(StringBuilder sb, JsonElement e, int depth)
    {
        string pad = new string(' ', depth * 2);
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                // A leaf record (id/title/rule or do/…) collapses to one line.
                if (e.TryGetProperty("rule", out var rule) && e.TryGetProperty("title", out var title))
                {
                    sb.Append(pad).Append("- ").Append(title.GetString()).Append(": ").Append(rule.GetString()).Append('\n');
                    return;
                }
                bool flat = e.EnumerateObject().All(p => p.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array));
                if (flat && depth > 0)
                {
                    var parts = e.EnumerateObject().Where(p => !SkipKeys.Contains(p.Name)).Select(p => $"{p.Name.Replace('_', ' ')}: {Scalar(p.Value)}");
                    sb.Append(pad).Append("- ").Append(string.Join("; ", parts)).Append('\n');
                    return;
                }
                foreach (var p in e.EnumerateObject())
                {
                    if (SkipKeys.Contains(p.Name)) continue;
                    if (p.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        sb.Append(pad).Append(Title(p.Name)).Append(":\n");
                        Render(sb, p.Value, depth + 1);
                    }
                    else sb.Append(pad).Append(Title(p.Name)).Append(": ").Append(Scalar(p.Value)).Append('\n');
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in e.EnumerateArray())
                {
                    if (item.ValueKind is JsonValueKind.Object or JsonValueKind.Array) Render(sb, item, depth);
                    else sb.Append(pad).Append("- ").Append(Scalar(item)).Append('\n');
                }
                break;
            default:
                sb.Append(pad).Append(Scalar(e)).Append('\n');
                break;
        }
    }

    private static string Scalar(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString() ?? "",
        JsonValueKind.True => "yes",
        JsonValueKind.False => "no",
        _ => e.GetRawText(),
    };
}

public sealed class DefeatCost
{
    public string Id { get; set; } = "";
    public string When { get; set; } = "";
    public string How { get; set; } = "";
}

/// <summary>
/// Experience outside combat. The engine, not the model, awards it when the story itself moves: a secret of the
/// adventure comes out, or a thread the party knew of is resolved. Research-provisional.
/// </summary>
public sealed class AdvancementPolicy
{
    /// <summary>XP to each party member per milestone, times the party's level. 0 switches milestones off.</summary>
    public int MilestoneXpPerLevel { get; set; } = 100;
    /// <summary>XP to each party member for finding one of the adventure's own clues, times the party's level. 0 switches it off.</summary>
    public int ClueXpPerLevel { get; set; } = 50;
    public int MaxMilestonesPerTurn { get; set; } = 2;
}

/// <summary>
/// What losing a fight costs. Whether the fallen live is decided by who beat them: victors with a use for the
/// living take a price; victors without one leave the fallen to their death saving throws.
/// </summary>
public sealed class DefeatPolicy
{
    public List<string> Principles { get; set; } = new();
    public HashSet<string> MercilessTypes { get; set; } = new() { "beast", "undead", "ooze", "construct", "plant" };
    public int MercyMinIntelligence { get; set; } = 6;
    public int HoursLost { get; set; } = 3;
    public int MinCosts { get; set; } = 1;
    public int MaxCosts { get; set; } = 2;
    public List<DefeatCost> Costs { get; set; } = new();
}

/// <summary>
/// The encounter budget of the policy pack: the rulepack's SRD 5.2.1 p.202 XP per character (tables.json,
/// <c>encounter_xp_budgets</c>), with the pack's ceiling and its research-provisional lower ceiling for one or two
/// low-level characters. A pack without the section sets no limit.
/// </summary>
public sealed class EncounterPolicy
{
    public bool Enabled { get; set; }
    public string Ceiling { get; set; } = "high";
    public int SmallPartyMaxCharacters { get; set; }
    public int SmallPartyMaxLevel { get; set; }
    public string SmallPartyCeiling { get; set; } = "low";
    public int SmallPartyMaxHostilesPerCharacter { get; set; }

    /// <summary>The most XP of hostile creatures a plan may bring against this party, the difficulty word that is, and the most hostiles (0 = no cap). Null when there is no limit.</summary>
    public (int Xp, string Difficulty, int MaxHostiles)? BudgetFor(IReadOnlyList<Dm.Core.Rules.Data.EncounterBudget> table, int partyLevel, int characters)
    {
        if (!Enabled || table.Count == 0 || characters <= 0) return null;
        int level = Math.Clamp(partyLevel, table.Min(r => r.Level), table.Max(r => r.Level));
        var row = table.FirstOrDefault(r => r.Level == level);
        if (row is null) return null;
        bool small = SmallPartyMaxCharacters > 0 && characters <= SmallPartyMaxCharacters && partyLevel <= SmallPartyMaxLevel;
        string ceiling = small ? SmallPartyCeiling : Ceiling;
        int per = ceiling switch { "low" => row.Low, "moderate" => row.Moderate, _ => row.High };
        return (per * characters, ceiling, small && SmallPartyMaxHostilesPerCharacter > 0 ? SmallPartyMaxHostilesPerCharacter * characters : 0);
    }
}
