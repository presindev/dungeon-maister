using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.World;
using Dm.Core.World.Spatial;
using WorldPathfinder = Dm.Core.World.Spatial.Pathfinder;

namespace Dm.Core.Campaign;

/// <summary>
/// A cable ferry: a raft that lies at one of two landings. The first crossing is a matter for the DM (whose ferry is it,
/// and what does it cost?); once somebody has been taken over, going across again is a walk like any other.
/// </summary>
public sealed partial class GameSession
{
    public const int FerryMinutes = 3;

    /// <summary>The raft's two berths (top-left corners) and the way from the one it lies at to the other.</summary>
    private readonly record struct Crossing(MapObject Raft, GridPos Other, GridPos Way, List<GridPos> Here, List<GridPos> There);

    private Crossing? Ferry()
    {
        var raft = State.Map.Objects.FirstOrDefault(o => o.Kind == "ferry" && !o.Flag("broken") && !o.Flag("hidden") && o.State.ContainsKey("to_x"));
        if (raft is null) return null;
        var other = new GridPos(raft.Number("to_x"), raft.Number("to_y"));
        var way = new GridPos(Math.Sign(other.X - raft.Pos.X), Math.Sign(other.Y - raft.Pos.Y));
        var cells = raft.Cells().ToHashSet();
        var here = cells.Select(c => c - way).Where(c => !cells.Contains(c)).ToList();
        var shift = other - raft.Pos;
        var there = cells.Select(c => c + way).Where(c => !cells.Contains(c)).Select(c => c + shift).ToList();
        return new Crossing(raft, other, way, here, there);
    }

    /// <summary>What the DM must know to rule on a crossing; null when there is no ferry here.</summary>
    public string? FerryNote()
    {
        if (Ferry() is not { } f) return null;
        var dry = new PathOptions { ThroughClosedDoors = true, AllowDeepWater = false };
        bool here = f.Here.Any(l => l == State.Leader.Pos || WorldPathfinder.FindPath(Grid, l, State.Leader.Pos, dry).Found);
        return $"{f.Raft.Id}, a raft on a cable between two landings, lies at the {(here ? "party's" : "other")} bank{(f.Raft.Flag("locked") ? ", chained and locked" : "")}. "
            + (f.Raft.Flag("settled") ? "The party has leave to use it. " : "Nobody has let the party use it yet: whoever keeps it may want paying, or refuse; if nobody keeps it, it is free. ")
            + "When you let them over, `walk_to` a zone or person on the other bank: the engine moves the raft and takes three minutes. Do not tell the crossing as swimming.";
    }

    /// <summary>
    /// Goes over by the raft when it can be used: to its landing, across, and on to the goal. Returns false when this
    /// water has no ferry to take, so the caller goes on by its own rules.
    /// </summary>
    private bool TakeFerry(GridPos goal, CommandOutcome outcome, bool told, out string? error)
    {
        error = null;
        if (Ferry() is not { } f || Swims()) return false;
        var dry = new PathOptions { ThroughClosedDoors = true, AllowDeepWater = false };
        bool Leads(List<GridPos> landing, GridPos to) => landing.Any(l => l == to || WorldPathfinder.FindPath(Grid, l, to, dry).Found || WorldPathfinder.FindPathAdjacent(Grid, l, to, dry).Found);
        bool here = Leads(f.Here, State.Leader.Pos), over = here ? Leads(f.There, goal) : Leads(f.There, State.Leader.Pos) && Leads(f.Here, goal);
        if (!over) return false;
        if (f.Raft.Flag("locked") || !told && !f.Raft.Flag("settled"))
        {
            if (told) return false;   // chained or held: whatever the DM ruled, it was not a ride
            int z = State.Map.TileOrVoid(goal).Zone;
            string name = z >= 0 && z < State.Map.Zones.Count ? State.Map.Zones[z].Name : "";
            outcome.Escalate = Lang == "es" ? $"Quiero cruzar en la balsa{(name.Length > 0 ? $" hacia {name}" : "")}." : $"I want to cross on the ferry{(name.Length > 0 ? $" to {name}" : "")}.";
            return true;
        }
        var landing = here ? f.Here : f.There;
        var foot = landing.OrderBy(l => l.DistanceTo(State.Leader.Pos)).ThenBy(l => l.X).ThenBy(l => l.Y).First();
        if (State.Leader.Pos != foot)
        {
            error = ExploreMove(foot, outcome, told);
            if (error is not null || outcome.StopReason is not null || outcome.Escalate is not null) return true;
        }
        if (!here) { Pull(f, new()); f = Ferry()!.Value; }   // it lies on the other side and is hauled over first
        var aboard = State.Party.Where(m => !m.Dead && m.LocationId == State.CurrentLocationId).ToList();
        Pull(f, aboard);
        UpdatePerception();
        outcome.StopReason = CheckSurroundings(State.Leader);
        if (outcome.StopReason is null && State.Leader.Pos != goal) error = ExploreMove(goal, outcome, told);
        return true;
    }

    /// <summary>The raft goes to its other berth, with whoever is aboard, and everybody steps off at the landing there.</summary>
    private void Pull(Crossing f, List<Creature> aboard)
    {
        var from = f.Raft.Pos;
        var riders = new Dictionary<string, List<GridPos>>();
        foreach (var m in aboard)
        {
            var was = m.Pos;
            m.Pos = f.There.Append(f.There[0] + f.Way).Append(f.There[^1] + f.Way).Where(p => State.Map.IsWalkable(p) && !Occupied(p, m.Id)).Cast<GridPos?>().FirstOrDefault()
                ?? FreeCellNear(State.Map, f.There[0], 6, p => State.Map.TileOrVoid(p).Kind != TileKind.DeepWater && f.There.Any(l => l == p || WorldPathfinder.FindPath(Grid, l, p, new PathOptions { AllowDeepWater = false }).Found)) ?? f.There[0];
            riders[m.Id] = new() { was, m.Pos };
        }
        f.Raft.Pos = f.Other;
        f.Raft.State["to_x"] = from.X.ToString(System.Globalization.CultureInfo.InvariantCulture);
        f.Raft.State["to_y"] = from.Y.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (aboard.Count > 0) f.Raft.SetFlag("settled", true);
        InvalidateGrid();
        TouchVisibility();
        Emit(new GameEvent(SessionEvents.FerryCrossed, aboard.Count > 0 ? "The ferry crosses the water." : "The ferry is hauled over.", State.Leader.Id, f.Raft.Id)
            .With("object_id", f.Raft.Id).With("from", from).With("to", f.Other).With("riders", riders));
        int day = Dm.Core.Story.WorldTime.Day(Ctx.WorldMinutes);
        Lifecycle.AdvanceTime(Ctx, FerryMinutes);
        DayBoundary(day);
    }

    /// <summary>The player has just said that they go in the water.</summary>
    private bool Swims() => Story.Transcript.Items.LastOrDefault(u => u.Kind == "player") is { } said && Swimming.IsMatch(said.Text);
    private static readonly System.Text.RegularExpressions.Regex Swimming = new(@"\b(swim|swimming|wade|dive|jump in|nado|nadar|nadando|vadeo|vadear|me lanzo al agua|me tiro al agua)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
}
