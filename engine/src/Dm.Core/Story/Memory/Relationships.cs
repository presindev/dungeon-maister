using System.Text.Json.Serialization;

namespace Dm.Core.Story.Memory;

/// <summary>The three attitudes the SRD 5.2.1 Influence rules use.</summary>
public enum Attitude { Hostile, Indifferent, Friendly }

public enum RelationAxis { Trust, Affection, Respect, Fear }

public sealed class RelationshipChange
{
    public string EventId { get; set; } = "";
    public int Scene { get; set; }
    public long WorldMinutes { get; set; }
    /// <summary>"attitude" or an axis name.</summary>
    public string What { get; set; } = "";
    public int Delta { get; set; }
    public string Why { get; set; } = "";
}

/// <summary>How one NPC or companion stands toward the party (or one PC). Axes are bounded and every change cites an event.</summary>
public sealed class Relationship
{
    public string NpcId { get; set; } = "";
    public string Toward { get; set; } = Ids.Party;
    public Attitude Attitude { get; set; } = Attitude.Indifferent;
    public int Trust { get; set; }
    public int Affection { get; set; }
    public int Respect { get; set; }
    public int Fear { get; set; }
    public List<RelationshipChange> History { get; set; } = new();

    public int Get(RelationAxis axis) => axis switch
    {
        RelationAxis.Trust => Trust, RelationAxis.Affection => Affection, RelationAxis.Respect => Respect, _ => Fear,
    };

    internal void Set(RelationAxis axis, int value)
    {
        switch (axis)
        {
            case RelationAxis.Trust: Trust = value; break;
            case RelationAxis.Affection: Affection = value; break;
            case RelationAxis.Respect: Respect = value; break;
            default: Fear = value; break;
        }
    }
}

public sealed class RelationshipLimits
{
    /// <summary>Axes run from -Bound to +Bound (fear from 0 to +Bound).</summary>
    public int Bound { get; set; } = 10;
    /// <summary>Largest change one event may cause on one axis.</summary>
    public int MaxDeltaPerEvent { get; set; } = 2;
    /// <summary>Largest net movement on one axis within one scene, in either direction: stops approval farming.</summary>
    public int MaxPerScene { get; set; } = 3;
    /// <summary>Attitude moves at most this many steps per scene.</summary>
    public int MaxAttitudeStepsPerScene { get; set; } = 1;
}

public sealed class DeltaResult
{
    public bool Ok { get; set; }
    public int Applied { get; set; }
    public string? Code { get; set; }
    public string? Message { get; set; }
}

/// <summary>A value or belief a companion judges acts against.</summary>
public sealed class CompanionValue
{
    public string Id { get; set; } = "";
    /// <summary>In the companion's words: "A debt is a debt, even to a liar."</summary>
    public string Statement { get; set; } = "";
    /// <summary>1 preference, 2 conviction, 3 line they will leave over.</summary>
    public int Weight { get; set; } = 2;
    public List<string> Approves { get; set; } = new();
    public List<string> Objects { get; set; } = new();
}

/// <summary>Something done in play that companions and NPCs may judge. Tags come from <see cref="ActTags"/>.</summary>
public sealed class ActRecord
{
    public string EventId { get; set; } = "";
    public string ActorId { get; set; } = "";
    public List<string> Tags { get; set; } = new();
    /// <summary>What actually happened (DM truth).</summary>
    public string Summary { get; set; } = "";
    public List<string> Witnesses { get; set; } = new();
    public int Scene { get; set; }
    public long WorldMinutes { get; set; }
}

public static class ActTags
{
    public static readonly string[] All =
    {
        "honesty","deception","mercy","cruelty","generosity","greed","courage","cowardice","loyalty","betrayal","law_kept","law_broken",
        "piety","sacrilege","violence","diplomacy","theft","promise_kept","promise_broken","protect_weak","exploit_weak","curiosity",
        "caution","recklessness","respect_dead","desecration","debt_paid","debt_dodged","secret_kept","secret_exposed",
    };
    public static bool IsKnown(string tag) => Array.IndexOf(All, tag) >= 0;
}

public enum Stance { Approve, Object, Warn, Joke, OfferHelp, Silent }

/// <summary>What a companion remembers of an act: what they believe happened may differ from what did.</summary>
public sealed class WitnessMemory
{
    public string EventId { get; set; } = "";
    public bool Witnessed { get; set; }
    /// <summary>The companion's version. Equals the true summary when they saw it; may be a lie they were told.</summary>
    public string Believed { get; set; } = "";
    /// <summary>DM-only: the true summary, kept so a later discovery of the lie can be judged.</summary>
    public string Actual { get; set; } = "";
    public string? ToldBy { get; set; }
    public List<string> Tags { get; set; } = new();
    public Stance Stance { get; set; } = Stance.Silent;
    public List<string> ValueIds { get; set; } = new();
    public int Scene { get; set; }
    [JsonIgnore] public bool BelievesAFalsehood => !Witnessed && Believed != Actual;
}

public sealed record DeltaRange(int Min, int Max);

public sealed class Judgement
{
    public string CompanionId { get; set; } = "";
    public Stance Stance { get; set; } = Stance.Silent;
    /// <summary>Signed strength: positive approves, negative objects. Sum of matching value weights.</summary>
    public int Score { get; set; }
    public List<string> ValueIds { get; set; } = new();
    /// <summary>Engine-defined range the DM may pick a delta from, per axis.</summary>
    public Dictionary<string, DeltaRange> AllowedDeltas { get; set; } = new();
    public bool LineCrossed { get; set; }
}

/// <summary>Richer than approval points: values, beliefs and a memory of what was witnessed versus what was told.</summary>
public sealed class CompanionModel
{
    public string NpcId { get; set; } = "";
    public List<CompanionValue> Values { get; set; } = new();
    public List<string> Fears { get; set; } = new();
    public List<string> Expertise { get; set; } = new();
    public List<string> Bonds { get; set; } = new();
    public string Hook { get; set; } = "";
    public List<WitnessMemory> Memories { get; set; } = new();
    public bool InParty { get; set; }

    /// <summary>Judges an act against this companion's values. Pure: does not store anything.</summary>
    public Judgement Judge(IEnumerable<string> tags)
    {
        var j = new Judgement { CompanionId = NpcId };
        var tagSet = new HashSet<string>(tags);
        int maxWeightAgainst = 0;
        foreach (var v in Values)
        {
            bool approves = v.Approves.Any(tagSet.Contains);
            bool objects = v.Objects.Any(tagSet.Contains);
            if (approves == objects) continue;   // untouched, or torn: no net judgement from this value
            j.Score += approves ? v.Weight : -v.Weight;
            j.ValueIds.Add(v.Id);
            if (objects) maxWeightAgainst = Math.Max(maxWeightAgainst, v.Weight);
        }
        j.Stance = j.Score > 0 ? Stance.Approve : j.Score < 0 ? (maxWeightAgainst >= 3 ? Stance.Object : Stance.Warn) : Stance.Silent;
        j.LineCrossed = maxWeightAgainst >= 3 && j.Score < 0;
        int mag = Math.Min(2, Math.Abs(j.Score));
        if (j.Score > 0)
        {
            j.AllowedDeltas[Relationships.AxisName(RelationAxis.Trust)] = new DeltaRange(0, mag);
            j.AllowedDeltas[Relationships.AxisName(RelationAxis.Affection)] = new DeltaRange(0, mag);
            j.AllowedDeltas[Relationships.AxisName(RelationAxis.Respect)] = new DeltaRange(0, mag);
        }
        else if (j.Score < 0)
        {
            j.AllowedDeltas[Relationships.AxisName(RelationAxis.Trust)] = new DeltaRange(-mag, 0);
            j.AllowedDeltas[Relationships.AxisName(RelationAxis.Affection)] = new DeltaRange(-mag, 0);
            j.AllowedDeltas[Relationships.AxisName(RelationAxis.Respect)] = new DeltaRange(-mag, 0);
            if (tagSet.Contains("cruelty") || tagSet.Contains("violence")) j.AllowedDeltas[Relationships.AxisName(RelationAxis.Fear)] = new DeltaRange(0, mag);
        }
        return j;
    }

    /// <summary>Stores the memory of an act. A companion who was not there remembers nothing unless told (<see cref="Tell"/>).</summary>
    public WitnessMemory? Observe(ActRecord act)
    {
        if (!act.Witnesses.Contains(NpcId)) return null;
        var existing = Memories.FirstOrDefault(m => m.EventId == act.EventId);
        if (existing is not null) return existing;
        var j = Judge(act.Tags);
        var m = new WitnessMemory
        {
            EventId = act.EventId, Witnessed = true, Believed = act.Summary, Actual = act.Summary, Tags = new List<string>(act.Tags),
            Stance = j.Stance, ValueIds = j.ValueIds, Scene = act.Scene,
        };
        Memories.Add(m);
        return m;
    }

    /// <summary>The companion is told a version of an act they did not see. Their judgement follows what they believe, not what happened.</summary>
    public WitnessMemory Tell(ActRecord act, string believedSummary, IEnumerable<string> believedTags, string toldBy)
    {
        var existing = Memories.FirstOrDefault(m => m.EventId == act.EventId);
        if (existing is not null && existing.Witnessed) return existing;   // they saw it; words do not replace eyes
        var tags = believedTags.ToList();
        var j = Judge(tags);
        var m = existing ?? new WitnessMemory { EventId = act.EventId };
        m.Witnessed = false;
        m.Believed = believedSummary;
        m.Actual = act.Summary;
        m.ToldBy = toldBy;
        m.Tags = tags;
        m.Stance = j.Stance;
        m.ValueIds = j.ValueIds;
        m.Scene = act.Scene;
        if (existing is null) Memories.Add(m);
        return m;
    }

    /// <summary>The companion learns the truth of something they were lied to about. Returns the memory if a falsehood was corrected.</summary>
    public WitnessMemory? LearnTruth(string eventId, IEnumerable<string> actualTags)
    {
        var m = Memories.FirstOrDefault(x => x.EventId == eventId);
        if (m is null || !m.BelievesAFalsehood) return null;
        m.Believed = m.Actual;
        m.Tags = actualTags.Append("deception").Distinct().ToList();
        var j = Judge(m.Tags);
        m.Stance = j.Stance;
        m.ValueIds = j.ValueIds;
        return m;
    }
}

public sealed class Relationships
{
    public List<Relationship> Items { get; set; } = new();
    public List<CompanionModel> Companions { get; set; } = new();
    public RelationshipLimits Limits { get; set; } = new();

    public Relationship? Find(string npcId, string toward = Ids.Party) => Items.FirstOrDefault(r => r.NpcId == npcId && r.Toward == toward);

    public Relationship Ensure(string npcId, string toward = Ids.Party, Attitude initial = Attitude.Indifferent)
    {
        var r = Find(npcId, toward);
        if (r is null)
        {
            r = new Relationship { NpcId = npcId, Toward = toward, Attitude = initial };
            Items.Add(r);
        }
        return r;
    }

    public CompanionModel? Companion(string npcId) => Companions.FirstOrDefault(c => c.NpcId == npcId);

    /// <summary>Checks a proposed axis change without applying it.</summary>
    public DeltaResult CheckDelta(string npcId, RelationAxis axis, int delta, string? eventId, string? why, int scene, string toward = Ids.Party)
    {
        if (delta == 0) return new DeltaResult { Ok = false, Code = "REL_DELTA_ZERO", Message = "A zero delta changes nothing; omit it." };
        if (string.IsNullOrWhiteSpace(eventId)) return new DeltaResult { Ok = false, Code = "REL_NO_EVENT", Message = "A relationship change must cite the event that caused it." };
        if (string.IsNullOrWhiteSpace(why)) return new DeltaResult { Ok = false, Code = "REL_NO_REASON", Message = "A relationship change needs a one-line reason." };
        if (Math.Abs(delta) > Limits.MaxDeltaPerEvent)
            return new DeltaResult { Ok = false, Code = "REL_DELTA_OUT_OF_RANGE", Message = $"One event moves {axis.ToString().ToLowerInvariant()} by at most ±{Limits.MaxDeltaPerEvent}; got {delta:+0;-0}." };
        var r = Find(npcId, toward);
        int sceneNet = r?.History.Where(h => h.Scene == scene && h.What == AxisName(axis)).Sum(h => h.Delta) ?? 0;
        if (Math.Abs(sceneNet + delta) > Limits.MaxPerScene)
            return new DeltaResult { Ok = false, Code = "REL_FARM_LIMIT", Message = $"{axis} with {npcId} already moved {sceneNet:+0;-0} this scene; the per-scene limit is ±{Limits.MaxPerScene}." };
        return new DeltaResult { Ok = true, Applied = delta };
    }

    /// <summary>Applies an axis change after the same checks; the stored value is clamped to the axis bounds.</summary>
    public DeltaResult ApplyDelta(string npcId, RelationAxis axis, int delta, string eventId, string why, int scene, long worldMinutes, string toward = Ids.Party)
    {
        var check = CheckDelta(npcId, axis, delta, eventId, why, scene, toward);
        if (!check.Ok) return check;
        var r = Ensure(npcId, toward);
        int before = r.Get(axis);
        int min = axis == RelationAxis.Fear ? 0 : -Limits.Bound;
        int after = Math.Clamp(before + delta, min, Limits.Bound);
        r.Set(axis, after);
        r.History.Add(new RelationshipChange { EventId = eventId, Scene = scene, WorldMinutes = worldMinutes, What = AxisName(axis), Delta = after - before, Why = why });
        return new DeltaResult { Ok = true, Applied = after - before };
    }

    public DeltaResult CheckAttitudeShift(string npcId, int steps, string? eventId, string? why, int scene, string toward = Ids.Party)
    {
        if (steps is not (1 or -1)) return new DeltaResult { Ok = false, Code = "ATTITUDE_DELTA_OUT_OF_RANGE", Message = $"Attitude moves one step at a time (delta -1 or +1); got {steps}." };
        if (string.IsNullOrWhiteSpace(eventId)) return new DeltaResult { Ok = false, Code = "REL_NO_EVENT", Message = "An attitude change must cite the event that caused it." };
        if (string.IsNullOrWhiteSpace(why)) return new DeltaResult { Ok = false, Code = "REL_NO_REASON", Message = "An attitude change needs a one-line reason." };
        var r = Find(npcId, toward);
        int moved = r?.History.Where(h => h.Scene == scene && h.What == "attitude").Sum(h => Math.Abs(h.Delta)) ?? 0;
        if (moved + 1 > Limits.MaxAttitudeStepsPerScene)
            return new DeltaResult { Ok = false, Code = "ATTITUDE_FARM_LIMIT", Message = $"{npcId}'s attitude already changed this scene; it moves at most {Limits.MaxAttitudeStepsPerScene} step per scene." };
        var current = r?.Attitude ?? Attitude.Indifferent;
        int target = (int)current + steps;
        if (target < 0 || target > 2) return new DeltaResult { Ok = false, Code = "ATTITUDE_AT_LIMIT", Message = $"{npcId} is already {current.ToString().ToLowerInvariant()}." };
        return new DeltaResult { Ok = true, Applied = steps };
    }

    public DeltaResult ShiftAttitude(string npcId, int steps, string eventId, string why, int scene, long worldMinutes, string toward = Ids.Party)
    {
        var check = CheckAttitudeShift(npcId, steps, eventId, why, scene, toward);
        if (!check.Ok) return check;
        var r = Ensure(npcId, toward);
        r.Attitude = (Attitude)((int)r.Attitude + steps);
        r.History.Add(new RelationshipChange { EventId = eventId, Scene = scene, WorldMinutes = worldMinutes, What = "attitude", Delta = steps, Why = why });
        return check;
    }

    public static string AxisName(RelationAxis axis) => axis.ToString().ToLowerInvariant();
}
