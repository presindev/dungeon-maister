using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Story;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.World;
using Dm.Core.World.Gen;
using Dm.Core.World.Spatial;
using RulesAttitude = Dm.Core.Rules.Attitude;

namespace Dm.Core.Campaign;

public sealed partial class GameSession
{
    public const int DefaultTravelMinutes = 15;

    // ------------------------------------------------------------------ maps

    /// <summary>
    /// Returns the map of a bible location, generating it on first use from the bible's spec with the "world"
    /// random stream. The map is stored in the campaign state and never generated again.
    /// </summary>
    internal LocationMap Materialise(string locationId)
    {
        if (State.Locations.TryGetValue(locationId, out var existing)) return existing;
        var loc = Story.Bible.Location(locationId) ?? throw new KeyNotFoundException($"No location '{locationId}' in this adventure.");
        var spec = Json.Clone(loc.Spec);
        if (spec.Id.Length == 0) spec.Id = locationId;
        if (spec.Name.Length == 0) spec.Name = loc.Name;
        FurnishForFolk(spec);
        var map = MapGenerator.Generate(spec, State.Rng.Get(RngStreams.World), Packs.Catalog, out _);
        map.Id = locationId;
        if (map.Name.Length == 0) map.Name = loc.Name;
        State.Locations[locationId] = map;
        State.SeenObjects[locationId] = new List<string>();
        FillContainers(map);
        PlaceOccupants(map, loc);
        PlaceFolk(map, loc);
        return map;
    }

    /// <summary>Small deterministic loot for containers, drawn from the "loot" stream when the map is first made.</summary>
    private void FillContainers(LocationMap map)
    {
        var rng = State.Rng.Get(RngStreams.Loot);
        var rules = Packs.Rules;
        string[] mundane = { "rations", "torch", "rope", "candle", "oil", "flask", "sack", "string", "bedroll", "blanket" };
        foreach (var o in map.Objects.OrderBy(o => o.Id, StringComparer.Ordinal))
        {
            var def = Packs.Catalog.FindObjectKind(o.Kind);
            if (def is null || !def.Container || o.Contents.Count > 0) continue;
            string table = def.LootTable ?? "";
            int roll = rng.Next(100);
            bool rich = table is "chest_treasure" or "strongbox" or "display_case" or "offerings";
            if (roll < (rich ? 90 : 35))
            {
                int coins = rich ? rng.Range(40, 400) : rng.Range(1, 30);
                o.Contents["coins_cp"] = coins;
            }
            if (rng.Next(100) < (rich ? 60 : 30))
            {
                string pick = table == "potions" || (rich && rng.Next(4) == 0) ? "potion_of_healing" : rng.Pick(mundane);
                if (rules.Items.ContainsKey(pick)) o.Contents[pick] = 1;
            }
        }
    }

    /// <summary>Saves made before people were kept off the fires: whoever was put in one steps out.</summary>
    private void StepOutOfFires()
    {
        if (State.Encounter is { Over: false }) return;
        foreach (var c in State.Creatures.Values.Where(c => !c.Dead && c.LocationId == State.CurrentLocationId && State.Map.ObjectsAt(c.Pos).Any(Burns)).ToList())
            c.Pos = FreeCellNear(State.Map, c.Pos) ?? c.Pos;
    }

    private GridPos? FreeCellNear(LocationMap map, GridPos origin, int maxRadius = 6, Func<GridPos, bool>? extra = null)
    {
        for (int r = 0; r <= maxRadius; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    var p = new GridPos(origin.X + dx, origin.Y + dy);
                    if (!map.IsWalkable(p) || map.TileOrVoid(p).Kind == TileKind.DeepWater || map.ObjectsAt(p).Any(Burns)) continue;
                    if (State.Creatures.Values.Any(c => c.LocationId == map.Id && !c.Dead && c.Pos == p)) continue;
                    if (extra is not null && !extra(p)) continue;
                    return p;
                }
        return null;
    }

    private void PlaceOccupants(LocationMap map, BibleLocation loc)
    {
        var used = new HashSet<string>();
        // Reserved spawn points: named NPCs go to theirs; stat-block occupants become unnamed creatures there.
        foreach (var sp in map.Spawns.Where(s => s.ReservedFor is { Length: > 0 }).OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            string who = sp.ReservedFor!;
            if (who.StartsWith("npc:", StringComparison.Ordinal))
            {
                if (!State.Creatures.TryGetValue(who, out var npc) || npc.Dead || used.Contains(who)) continue;
                if (IsPartyMember(who) || (npc.LocationId.Length > 0 && npc.LocationId != map.Id)) continue;   // travelling with the party, or moved elsewhere
                npc.LocationId = map.Id;
                npc.Pos = FreeCellNear(map, sp.Pos) ?? sp.Pos;
                used.Add(who);
            }
            else if (Packs.Rules.Monsters.ContainsKey(who))
            {
                var pos = FreeCellNear(map, sp.Pos) ?? sp.Pos;
                var zone = sp.ZoneId is null ? null : map.Zones.FirstOrDefault(z => z.Id == sp.ZoneId);
                bool hiddenZone = zone is not null && (zone.Tags.Contains("secret") || zone.Tags.Contains("hidden") || zone.Tags.Contains("behind_locked_door"));
                // A beast kept where a named person lives and works is theirs: a shepherd's dog, a carter's mule. It is no enemy until something makes it one.
                bool kept = Packs.Rules.Monsters[who].Type.Equals("beast", StringComparison.OrdinalIgnoreCase)
                    && map.Spawns.Any(o => o.ZoneId == sp.ZoneId && o.ZoneId is not null && o.ReservedFor?.StartsWith("npc:", StringComparison.Ordinal) == true);
                SpawnFromStatBlock(who, map.Id, pos, name: null, role: null, attitude: kept ? RulesAttitude.Indifferent : null, announce: false, hiddenFromRegister: hiddenZone);
            }
        }
        // Bible NPCs whose home is here but who got no reserved point.
        foreach (var n in Story.Bible.Npcs.Where(n => n.HomeLocationId == map.Id))
        {
            if (used.Contains(n.Id) || !State.Creatures.TryGetValue(n.Id, out var npc) || npc.Dead || IsPartyMember(n.Id)) continue;
            if (npc.LocationId.Length > 0 && npc.LocationId != map.Id) continue;
            var zone = map.Zones.FirstOrDefault(z => z.Id == n.HomeZoneId);
            var anchor = zone?.Center ?? map.Spawns.FirstOrDefault(s => s.Tag == "npc")?.Pos ?? new GridPos(map.Width / 2, map.Height / 2);
            npc.LocationId = map.Id;
            npc.Pos = FreeCellNear(map, anchor, 12) ?? anchor;
        }
    }

    /// <summary>
    /// Creates a creature from a rulepack stat block, registers it in the story and places it. Beasts and monsters
    /// default to Hostile, people to Indifferent. Returns the new creature.
    /// </summary>
    internal Creature SpawnFromStatBlock(string statBlock, string locationId, GridPos pos, string? name, string? role, RulesAttitude? attitude,
        bool announce = true, bool hiddenFromRegister = false, string? id = null, string? oneLine = null)
    {
        var def = Packs.Rules.Monster(statBlock);
        if (id is null)
        {
            do { id = $"npc:{statBlock}_{State.NextSpawn++}"; } while (State.Creatures.ContainsKey(id));
        }
        if (name is null && def.Type.Equals("humanoid", StringComparison.OrdinalIgnoreCase))
        {
            bool Taken(string n) => State.Creatures.Values.Any(o => o.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
            name = PlainNames.FromDescription(oneLine, Taken) ?? PlainNames.For(statBlock, Packs.MonsterName(statBlock, Lang), Lang, State.Meta.Seed, id, Taken);
        }
        var c = Packs.Rules.SpawnMonster(statBlock, id, name ?? Packs.MonsterName(statBlock, Lang));
        bool person = c.CreatureType.Equals("humanoid", StringComparison.OrdinalIgnoreCase);
        c.Kind = person ? CreatureKind.Npc : CreatureKind.Monster;
        c.Attitude = attitude ?? (person ? RulesAttitude.Indifferent : RulesAttitude.Hostile);
        c.LocationId = locationId;
        c.Pos = pos;
        State.Creatures[id] = c;
        if (!Story.Register.Contains(id))
        {
            Story.Register.Add(new Entity
            {
                Id = id, Kind = EntityKinds.Npc, Name = c.Name, OneLine = oneLine ?? (role is { Length: > 0 } ? role : Packs.MonsterName(statBlock, Lang).ToLowerInvariant()),
                IntroducedEvent = NewEventIdSafe(), KnownToParty = !hiddenFromRegister && announce,
                Sheet = new NpcSheet { Role = role ?? "", StatBlockRef = statBlock },
            });
            Story.Facts.Assert(new FactDraft
            {
                Subject = id, Predicate = Predicates.Status, Value = "alive", Visibility = FactVisibility.DmOnly, Knowers = { id },
                ValidFrom = State.WorldMinutes, Source = FactSources.Engine, EventId = NewEventIdSafe(),
            });
            Story.Relationships.Ensure(id, Ids.Party, ToStoryAttitude(c.Attitude));
        }
        if (announce && Ctx is not null)
            Emit(new GameEvent(SessionEvents.CreatureSpawned, $"{c.Name} appears.", id).With("pos", pos).With("stat_block", statBlock).With("location_id", locationId));
        return c;
    }

    internal string NewEventIdSafe() => $"ev:{(Ctx?.NextSeq ?? State.NextSeq):000000}";

    internal static Dm.Core.Story.Memory.Attitude ToStoryAttitude(RulesAttitude a) => a switch
    {
        RulesAttitude.Friendly => Dm.Core.Story.Memory.Attitude.Friendly,
        RulesAttitude.Hostile => Dm.Core.Story.Memory.Attitude.Hostile,
        _ => Dm.Core.Story.Memory.Attitude.Indifferent,
    };

    internal static RulesAttitude ToRulesAttitude(Dm.Core.Story.Memory.Attitude a) => a switch
    {
        Dm.Core.Story.Memory.Attitude.Friendly => RulesAttitude.Friendly,
        Dm.Core.Story.Memory.Attitude.Hostile => RulesAttitude.Hostile,
        _ => RulesAttitude.Indifferent,
    };

    /// <summary>Sets a creature's rules attitude and keeps the story relationship in step.</summary>
    internal void SetAttitude(Creature c, RulesAttitude attitude, string why)
    {
        if (c.Attitude == attitude) return;
        var before = c.Attitude;
        c.Attitude = attitude;
        var rel = Story.Relationships.Ensure(c.Id);
        rel.Attitude = ToStoryAttitude(attitude);
        Emit(new GameEvent(SessionEvents.AttitudeChanged, $"{c.Name} is now {attitude.ToString().ToLowerInvariant()}.", c.Id)
            .With("from", before.ToString().ToLowerInvariant()).With("to", attitude.ToString().ToLowerInvariant()).With("why", why));
    }

    /// <summary>After story proposals moved an attitude, copy it onto the rules creature.</summary>
    internal void SyncAttitudesFromStory()
    {
        foreach (var rel in Story.Relationships.Items)
        {
            if (rel.Toward != Ids.Party || !State.Creatures.TryGetValue(rel.NpcId, out var c) || IsPartyMember(c.Id)) continue;
            var wanted = ToRulesAttitude(rel.Attitude);
            if (c.Attitude != wanted && !(Ctx.Encounter?.Find(c.Id) is { } cb && cb.Side == Sides.Enemies))
            {
                var before = c.Attitude;
                c.Attitude = wanted;
                Emit(new GameEvent(SessionEvents.AttitudeChanged, $"{c.Name} is now {wanted.ToString().ToLowerInvariant()}.", c.Id)
                    .With("from", before.ToString().ToLowerInvariant()).With("to", wanted.ToString().ToLowerInvariant()).With("why", "story"));
            }
        }
    }

    // ------------------------------------------------------------------ travel and scenes

    /// <summary>Puts the party at an arrival point: beside the exit that leads back to where they came from, else the party spawns.</summary>
    private void PlaceParty(LocationMap map, string? fromLocationId, string? arrivalExitId = null)
    {
        var anchors = new List<GridPos>();
        var exit = arrivalExitId is not null ? map.Exits.FirstOrDefault(e => e.Id == arrivalExitId) : null;
        exit ??= fromLocationId is not null ? map.Exits.FirstOrDefault(e => e.ToLocationId == fromLocationId) : null;
        if (exit is not null && ThresholdInside(map, exit) is { } inside) anchors.AddRange(inside);
        if (exit is not null && anchors.Count == 0) anchors.AddRange(exit.Cells);
        if (anchors.Count == 0) anchors.AddRange(map.Spawns.Where(s => s.Tag == "party").Select(s => s.Pos));
        if (anchors.Count == 0) anchors.Add(new GridPos(map.Width / 2, map.Height / 2));
        foreach (var m in State.Party)
        {
            m.LocationId = "";   // do not block our own search
        }
        int i = 0;
        foreach (var m in State.Party)
        {
            var anchor = anchors[Math.Min(i, anchors.Count - 1)];
            m.Pos = FreeCellNear(map, anchor, 10) ?? anchor;
            m.LocationId = map.Id;
            i++;
        }
    }

    /// <summary>
    /// An adventure opens where its people are, not at the edge of the map with the townsfolk dragged out to it: the
    /// party is moved beside somebody the opening names, by preference one who stands in the open, or failing that to
    /// the square. Only over ground that can be walked from the way in, and never next to an enemy.
    /// </summary>
    private void StepIntoOpening(LocationMap map)
    {
        var leader = State.Leader;
        var cameFrom = new Dictionary<GridPos, GridPos> { [leader.Pos] = leader.Pos };
        var queue = new Queue<GridPos>(cameFrom.Keys);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var d in GridPos.Orthogonal)
                if (map.IsWalkable(c + d) && map.TileOrVoid(c + d).Kind != TileKind.DeepWater && cameFrom.TryAdd(c + d, c)) queue.Enqueue(c + d);
        }
        bool Roofed(GridPos p) => (map.TileOrVoid(p).Flags & TileFlags.Roofed) != 0;
        bool Reachable(GridPos p) => cameFrom.ContainsKey(p) || GridPos.Orthogonal.Any(d => cameFrom.ContainsKey(p + d));
        // The scene may lie over deep water, on the bank where the bridge is down: the party came across before it fell.
        var opensAt = map.Zones.FirstOrDefault(z => z.Id == Story.Bible.Opening.ZoneId);
        if (opensAt is not null && !cameFrom.Keys.Any(p => map.TileOrVoid(p).Zone == map.Zones.IndexOf(opensAt)))
        {
            var wet = new Queue<GridPos>(cameFrom.Keys);
            while (wet.Count > 0)
            {
                var c = wet.Dequeue();
                foreach (var d in GridPos.Orthogonal)
                    if (map.IsWalkable(c + d) && cameFrom.TryAdd(c + d, c)) wet.Enqueue(c + d);
            }
        }
        bool Quiet(GridPos p) => !State.Creatures.Values.Any(c => c.LocationId == map.Id && !c.Dead && c.Attitude == RulesAttitude.Hostile && c.Pos.DistanceFeet(p) <= 60);

        var spots = Story.Bible.Opening.PresentNpcIds.Select(id => State.Creatures.GetValueOrDefault(id))
            .Where(c => c is { Dead: false } && c.LocationId == map.Id && !IsPartyMember(c.Id)).Select(c => c!.Pos).ToList();
        // The adventure says where its first scene stands; its people are brought there too (see Begin).
        if (opensAt is { } named
            && (FreeCellNear(map, named.Center, 8, p => cameFrom.ContainsKey(p) && map.TileOrVoid(p).Zone == map.Zones.IndexOf(named)) ?? FreeCellNear(map, named.Center, 8, cameFrom.ContainsKey)) is { } chosen)
            spots = new List<GridPos> { chosen };
        else if (map.Ambience.Outdoors)
        {
            spots = spots.Where(p => !Roofed(p)).ToList();
            spots.AddRange(map.Zones.Where(z => z.Kind is "well_square" or "market").Select(z => z.Center));
        }
        foreach (var spot in spots.Where(p => Reachable(p) && Quiet(p)))
        {
            if (leader.Pos.DistanceTo(spot) <= 4) return;   // already there
            foreach (var m in State.Party) m.LocationId = "";
            foreach (var m in State.Party)
            {
                m.Pos = FreeCellNear(map, spot, 8, p => cameFrom.ContainsKey(p) && map.TileOrVoid(p).Kind != TileKind.DeepWater && p.DistanceTo(spot) >= 2 && Roofed(p) == Roofed(spot)) ?? m.Pos;
                m.LocationId = map.Id;
            }
            // They walked in: what lies along the way is known to them, the way out included.
            var arrived = leader.Pos;
            for (var step = arrived; ; step = cameFrom[step])
            {
                leader.Pos = step;
                TouchVisibility();
                Dm.Core.World.Spatial.Sight.MarkExplored(map, VisibleCells());
                if (cameFrom[step] == step) break;
            }
            leader.Pos = arrived;
            TouchVisibility();
            return;
        }
    }

    /// <summary>
    /// Under a roof the way in is a doorstep behind a shut door. Arriving means coming in: an unlocked, untrapped door
    /// beside the exit is opened and the party stands just inside, where there is something to see. Null when the exit
    /// has no such door (outdoors, open passages, a door that is locked): the party then stands at the exit itself.
    /// </summary>
    private List<GridPos>? ThresholdInside(LocationMap map, MapExit exit)
    {
        if (map.Ambience.Outdoors) return null;
        foreach (var cell in exit.Cells)
            foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (-1, 0), (1, 0) })
            {
                var at = new GridPos(cell.X + dx, cell.Y + dy);
                var door = map.Objects.FirstOrDefault(o => o.Pos == at && o.Kind.Contains("door", StringComparison.Ordinal));
                if (door is null || door.Flag("locked") || door.Flag("trapped") || door.Flag("hidden")) continue;
                GridPos Step(int into, int aside) => new(at.X + dx * into + dy * aside, at.Y + dy * into + dx * aside);
                bool Free(GridPos c) => map.IsWalkable(c);
                if (!Free(Step(1, 0))) continue;
                if (!door.Flag("open")) SetObjectFlag(door, "open", true, State.PlayerId);
                // The leader two steps in when there is room, the others beside and behind.
                var spots = new[] { Step(2, 0), Step(1, 0), Step(2, 1), Step(2, -1), Step(1, 1), Step(1, -1) }.Where(Free).ToList();
                return spots;
            }
        return null;
    }

    /// <summary>
    /// Moves the party to another location: materialise it, place everyone, advance the clock, close the old scene
    /// and open the new one, run the day-boundary faction turn, and queue the DM's arrival beat.
    /// </summary>
    internal void TravelTo(string locationId, string? viaExitId, int minutes, bool firstScene = false)
    {
        string from = State.CurrentLocationId;
        var story = Story;
        if (!firstScene && story.Scene.LocationId.Length > 0)
        {
            string closeEv = NewEventIdSafe();
            bool inControl = !State.Party.Any(p => p.IsDown) && story.Drama.Phase != TensionPhase.Peak;
            var closingScene = story.Scene;
            Drama.EndScene(story, inControl, closeEv);
            QueueSceneSummary(closingScene.SceneId, closingScene.StartedSeq, State.NextSeqPeek(Ctx));
        }
        var map = Materialise(locationId);
        State.CurrentLocationId = locationId;
        RebuildContext();
        string? arrivalExit = null;
        if (viaExitId is not null && from.Length > 0 && State.Locations.TryGetValue(from, out var fromMap))
        {
            // A road is as long coming back as it was going out: the first journey settles it.
            var way = fromMap.Exits.FirstOrDefault(e => e.Id == viaExitId);
            var back = map.Exits.FirstOrDefault(e => e.Id == way?.ToExitId) ?? map.Exits.FirstOrDefault(e => e.ToLocationId == from);
            if (way?.TravelMinutes is > 0) minutes = way.TravelMinutes;
            else if (back?.TravelMinutes is > 0) minutes = back.TravelMinutes;
            if (way is not null) way.TravelMinutes = minutes;
            if (back is not null) back.TravelMinutes = minutes;
            arrivalExit = way?.ToExitId;
        }
        PlaceParty(map, from.Length > 0 ? from : null, arrivalExit);
        if (firstScene) StepIntoOpening(map);
        int dayBefore = WorldTime.Day(Ctx.WorldMinutes);
        if (minutes > 0)
        {
            Lifecycle.AdvanceTime(Ctx, minutes);
            Drama.Observe(story, DramaSignal.Of(SignalKind.TimePassed, minutes: minutes));
        }
        State.WorldMinutes = Ctx.WorldMinutes;
        SyncDaylight();   // after the journey: they arrive in the light of the hour
        State.NoticedHostiles.Clear();
        State.MetThisScene.Clear();
        State.ConversationWith = null;
        string ev = NewEventIdSafe();
        var entity = story.Register.Get(locationId);
        if (entity is not null) entity.KnownToParty = true;
        story.BeginScene(locationId, State.PartyIds.ToList(), Ctx.WorldMinutes, Ctx.NextSeq, ev);
        foreach (var id in State.PartyIds)
            if (Ids.Is(id, Ids.Npc)) CanonWriter.SetState(story, id, Predicates.LocatedAt, locationId, null, ev);
        var check = Drama.StartScene(story, State.Rng.Get(RngStreams.Oracle));
        Emit(new GameEvent(SessionEvents.LocationEntered, $"The party arrives at {map.Name}.")
            .With("location_id", locationId).With("from_location_id", from).With("exit_id", viaExitId).With("minutes", minutes).With("scene_check", check.Result));
        Emit(new GameEvent(SessionEvents.SceneStarted, $"Scene {story.Scene.Number} begins.").With("scene_id", story.Scene.SceneId).With("location_id", locationId));
        TouchVisibility();
        UpdatePerception();
        if (!firstScene)
        {
            if (minutes > 0) Drama.OnTrigger(story, ClockTriggers.Travel, null, ev, "the party travelled");
            DayBoundary(dayBefore);
            State.PendingBeats.RemoveAll(b => b.Kind is "arrival" or "hostile_noticed" or InterruptTriggers.NpcGoal or InterruptTriggers.Perception);
            State.PendingBeats.Add(new BeatTrigger { Kind = "arrival", Detail = check.Result, EntityIds = { locationId }, Revision = State.Revision });
        }
    }

    /// <summary>Someone who is not of the party came along on the journey just made (led, dragged, escorting): they are here now, beside the party.</summary>
    internal void BringAlong(Creature c)
    {
        if (c.Dead || IsPartyMember(c.Id)) return;
        c.LocationId = State.CurrentLocationId;
        c.Pos = FreeCellNear(State.Map, State.Leader.Pos, 8) ?? State.Leader.Pos;
        string ev = NewEventIdSafe();
        if (Story.Register.Contains(c.Id))
        {
            CanonWriter.SetState(Story, c.Id, Predicates.LocatedAt, State.CurrentLocationId, null, ev);
            Story.EnterScene(c.Id, ev);
        }
        Emit(new GameEvent(SessionEvents.CreatureSighted, $"{c.Name} comes along.", c.Id).With("pos", c.Pos).With("reason", "came_along"));
        TouchVisibility();
    }

    /// <summary>Runs the off-screen faction turn once for each day that began since <paramref name="dayBefore"/>.</summary>
    internal void DayBoundary(int dayBefore)
    {
        int today = WorldTime.Day(Ctx.WorldMinutes);
        for (int day = dayBefore + 1; day <= today; day++)
        {
            if (Story.Drama.LastFactionTurnDay >= day) continue;
            string ev = NewEventIdSafe();
            var results = Drama.FactionTurn(Story, State.Rng.Get(RngStreams.Oracle), day, ev);
            foreach (var r in results)
                Emit(new GameEvent(SessionEvents.FactionTurn, r.Text) { Public = false }
                    .With("faction_id", r.FactionId).With("outcome", r.Outcome).With("clock_id", r.ClockId).With("delta", r.Delta).With("day", day));
            CheckDeadlines();
        }
    }

    /// <summary>The place the party stands in takes the light of the hour, whatever time its author had in mind.</summary>
    internal void SyncDaylight()
    {
        if (State.CurrentLocationId.Length == 0 || !State.Locations.TryGetValue(State.CurrentLocationId, out var map)) return;
        string time = Daylight.TimeOfDay(Ctx.WorldMinutes);
        var air = map.Ambience;
        if (State.Sky is not null && Ctx.WorldMinutes >= State.SkyUntil) State.Sky = null;
        string weather = State.Sky ?? air.OwnWeather ?? air.Weather;
        if (air.Outdoors && air.LampsFor != time)
        {
            // Somebody goes round the street lamps: out in the morning, lit when the light goes. In between they are as people leave them.
            bool wanted = time != "day";
            if (air.LampsFor is null || wanted != (air.LampsFor != "day"))
                foreach (var lamp in map.Objects.Where(o => o.Kind == "lamp_post" && !o.Flag("broken"))) lamp.SetFlag("lit", wanted);
            air.LampsFor = time;
            TouchVisibility();
        }
        if (air.TimeOfDay == time && air.Weather == weather) return;
        air.TimeOfDay = time;
        if (air.Weather != weather)
        {
            if (air.Outdoors) air.Fog = Math.Round(Math.Clamp(air.Fog + (weather == "fog" ? 0.4 : 0) - (air.Weather == "fog" ? 0.4 : 0), 0, 1), 2);
            air.OwnWeather ??= air.Weather;
            air.Weather = weather;
            if (air.OwnWeather == weather) air.OwnWeather = null;
        }
        if (Packs.Catalog.FindLocationKind(map.Kind) is { } kind)
            map.Ambience.BaseLight = Daylight.BaseLight(map.Ambience.Outdoors, kind.BaseLight, time, map.Ambience.Weather);
        TouchVisibility();
    }

    public static readonly string[] Weathers = { "clear", "overcast", "rain", "storm", "fog", "snow" };

    /// <summary>The weather turns, here and everywhere the party goes, until it passes.</summary>
    internal void SetWeather(string weather, int minutes)
    {
        State.Sky = weather;
        State.SkyUntil = Ctx.WorldMinutes + minutes;
        SyncDaylight();
        Emit(new GameEvent(SessionEvents.WeatherChanged, "") { Public = false }.With("weather", weather).With("minutes", minutes));
    }

    /// <summary>Advances the clock inside a scene (a search, a long talk), expiring effects and crossing day boundaries.</summary>
    internal void AdvanceTime(int minutes, string why)
    {
        if (minutes <= 0) return;
        int dayBefore = WorldTime.Day(Ctx.WorldMinutes);
        Lifecycle.AdvanceTime(Ctx, minutes);
        Story.Scene.WorldMinutes = Ctx.WorldMinutes;
        Drama.Observe(Story, DramaSignal.Of(SignalKind.TimePassed, minutes: minutes));
        Emit(new GameEvent(SessionEvents.TimeAdvanced, $"{minutes} minutes pass.").With("minutes", minutes).With("why", why));
        DayBoundary(dayBefore);
    }

    /// <summary>An ending whose condition holds is offered to the DM as its next beat (once at a time).</summary>
    internal void CheckEndings()
    {
        if (State.Ended is not null) return;
        var endings = Story.SatisfiedEndings();
        if (endings.Count > 0 && !State.PendingBeats.Any(b => b.Kind == "ending"))
            State.PendingBeats.Add(new BeatTrigger { Kind = "ending", Detail = string.Join(", ", endings.Select(e => e.Id)), EntityIds = endings.Select(e => e.Id).ToList(), Revision = State.Revision });
    }

    /// <summary>Queues DM beats for portents and promises that have come due.</summary>
    internal void CheckDeadlines()
    {
        var note = Drama.BuildNote(Story);
        var triggers = new List<string>();
        if (note.PendingPortents.Count > 0) triggers.Add(InterruptTriggers.Portent);
        if (note.DuePromises.Count > 0) triggers.Add(InterruptTriggers.PromiseDue);
        if (triggers.Count == 0) return;
        var decision = Drama.ChooseInterrupt(Story, triggers);
        if (decision is null || State.PendingBeats.Any(b => b.Kind == decision.Trigger)) return;
        State.PendingBeats.Add(new BeatTrigger { Kind = decision.Trigger, Detail = decision.Reason, Revision = State.Revision });
    }

    // ------------------------------------------------------------------ encounters

    /// <summary>Starts a fight between the party and the given creatures. Returns an error or null.</summary>
    internal string? StartEncounter(IEnumerable<string> hostileIds, IEnumerable<string>? surprisedIds, string? tactics)
    {
        if (Ctx.Encounter is { Over: false })
        {
            foreach (var id in hostileIds)
            {
                if (Ctx.Find(id) is not { } late || late.Dead || Ctx.Encounter.Find(id) is not null) continue;
                late.Attitude = RulesAttitude.Hostile;
                CombatEngine.Join(Ctx, id);
            }
            return null;
        }
        var hostiles = new List<Creature>();
        foreach (var id in hostileIds.Distinct())
        {
            var c = Ctx.Find(id);
            if (c is null || c.LocationId != State.CurrentLocationId) return $"'{id}' is not here.";
            if (c.Dead || IsPartyMember(id)) continue;
            hostiles.Add(c);
        }
        if (hostiles.Count == 0) return "Nobody to fight.";
        bool provoked = hostiles.Any(h => h.Attitude != RulesAttitude.Hostile && !Story.DrewBlood.Contains(h.Id));
        foreach (var h in hostiles) SetAttitude(h, RulesAttitude.Hostile, "combat");
        ApplyCompanionControl();
        var ids = State.Party.Where(p => !p.Dead && p.LocationId == State.CurrentLocationId).Select(p => p.Id)
            .Concat(FriendsWhoFight(hostiles, provoked).Select(f => f.Id)).Concat(hostiles.Select(h => h.Id)).ToList();
        var enc = CombatEngine.StartEncounter(Ctx, ids, surprisedIds?.Where(ids.Contains).ToList(), new EncounterSettings
        {
            AutoOpportunityAttacks = State.Settings.AutoOpportunityAttacks, AutoReactions = State.Settings.AutoAcceptReactions,
        });
        enc.Id = $"enc:{Story.Scene.SceneId}:{Ctx.NextSeq}";
        if (!string.IsNullOrWhiteSpace(tactics))
            foreach (var h in hostiles)
                if (enc.Find(h.Id) is { } cb) cb.Tactics = tactics!.Trim();
        State.Encounter = enc;
        State.ConversationWith = null;
        foreach (var h in hostiles)
            if (!Story.Scene.Present.Contains(h.Id) && Story.Register.Contains(h.Id)) Story.EnterScene(h.Id, NewEventIdSafe());
        State.FlavourGiven.Clear();
        return null;
    }

    /// <summary>How near a friend must be to throw themselves into a fight.</summary>
    private const int FriendsReachFt = 60;

    /// <summary>
    /// Friends at hand who take the party's side without being in it: a beast that is fond of them, and an ally of the story who can
    /// fight. People who cannot (a commoner, a noble) stay out of it, and so do allies when the party itself turned on somebody.
    /// </summary>
    private List<Creature> FriendsWhoFight(List<Creature> hostiles, bool provoked) => PresentOthers()
        .Where(c => !c.IsDown && !hostiles.Contains(c) && c.Attitude == RulesAttitude.Friendly && c.Actions.Any(a => a.Attack is not null) && PartySees(c)
            && c.Pos.DistanceFeet(State.Player.Pos) <= FriendsReachFt
            && (c.CreatureType.Equals("beast", StringComparison.OrdinalIgnoreCase)
                || !provoked && c.TemplateId is not ("commoner" or "noble") && Story.Register.Get(c.Id)?.Sheet?.Role == "ally"))
        .OrderBy(c => c.Id, StringComparer.Ordinal).ToList();

    private static readonly System.Text.RegularExpressions.Regex Shoots = new(@"\b(?:\w*bow|sling|blowgun|pistol|musket|arco|ballesta|honda)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// Puts the weapon the story names in the hand of somebody from a stat block: the dice stay those of the block, the name is the
    /// story's. A weapon held in the hand also means no bow appears from nowhere, and the other way round for one that shoots.
    /// </summary>
    /// <summary>
    /// The one weapon a newcomer is described with, when the DM did not fill in armed_with: "with a bare curved blade". Seen: the bladesman
    /// fought with the stat block's crossbow and the story had his steel go in. Nothing when none or several are named.
    /// </summary>
    public static string? WeaponTold(Dm.Core.Rules.Data.Rulepack rules, Creature c, string described)
    {
        if (!c.Actions.Any(a => a.Attack is not null && rules.Weapons.ContainsKey(a.Id))) return null;   // a beast has its own
        var named = ToldWeapon.Matches(described).Select(m => m.Value.ToLowerInvariant()).Distinct().ToList();
        return named.Count == 1 ? named[0] : null;
    }

    private static readonly System.Text.RegularExpressions.Regex ToldWeapon = new(
        @"(?<!\bno )(?<!\bwithout a )\b(?:crossbow|longbow|shortbow|bow|sling|(?:curved |short |long |broad)?(?:blade|sword)|sabre|scimitar|cutlass|[a-z]*knife|dagger|[a-z]*axe|hatchet|club|cudgel|(?:boar |fish )?spear|pike|mace|hammer|staff|(?:pruning |boat |fleshing |bill)hook)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static void ArmWith(Dm.Core.Rules.Data.Rulepack rules, Creature c, string? weapon)
    {
        string name = (weapon ?? "").Trim();
        if (name.Length is 0 or > 40) return;
        var kind = Shoots.IsMatch(name) ? Dm.Core.Rules.Effects.AttackKind.RangedWeapon : Dm.Core.Rules.Effects.AttackKind.MeleeWeapon;
        if (c.Actions.FirstOrDefault(a => a.Attack?.Kind == kind) is not { } used) return;
        foreach (var other in c.Actions.Where(a => a != used && a.Attack?.Kind is Dm.Core.Rules.Effects.AttackKind.RangedWeapon or Dm.Core.Rules.Effects.AttackKind.MeleeWeapon && rules.Weapons.ContainsKey(a.Id)).ToList())
        {
            if (c.Actions.Any(a => a.Sequence.Count > 0)) continue;   // a multiattack names its parts
            c.Actions.Remove(other);
            c.Inventory.RemoveAll(i => i.ItemId == other.Id);
        }
        if (used.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return;
        used.Name = char.ToUpperInvariant(name[0]) + name[1..];
        c.Inventory.RemoveAll(i => i.ItemId == used.Id && rules.Weapons.ContainsKey(i.ItemId));
    }

    /// <summary>Called when the rules engine reports the end of a fight.</summary>
    private void OnEncounterEnded(GameEvent ended)
    {
        var enc = Ctx.Encounter;
        string outcome = ended.Get<string>("outcome") ?? "ended";
        string ev = $"ev:{ended.Seq:000000}";
        if (enc is not null)
            foreach (var cb in enc.Combatants)
            {
                var c = Ctx.Find(cb.CreatureId);
                if (c is null || IsPartyMember(c.Id)) continue;
                if (cb.Fled && !c.Dead)
                {
                    c.LocationId = "";
                    Story.LeaveScene(c.Id);
                    Emit(new GameEvent(SessionEvents.CreatureLeft, $"{c.Name} is gone.", c.Id).With("reason", "fled"));
                }
                else if (!c.Dead && c.Attitude == RulesAttitude.Hostile && (cb.Surrendered || outcome is "parley" or "surrender" or "ended" or "stalemate" || (outcome == "defeat" && !State.Player.Dead)))
                {
                    // Whoever is still standing after a fight that ended is no longer attacking. After a defeat the
                    // victors have what they wanted: the protagonist lives at their mercy and the DM says what it cost.
                    SetAttitude(c, RulesAttitude.Indifferent, outcome);
                }
            }
        if (outcome == "victory") Drama.Observe(Story, DramaSignal.Of(SignalKind.ThreatRemoved, eventId: ev));
        string beatKind = "combat_end", beatDetail = outcome;
        var beatIds = new List<string>();
        if (outcome == "defeat")
        {
            // The party is down. The protagonist's death ends the adventure. Otherwise who beat them decides what follows
            // (policy pack, section "defeat"): victors with a use for the living take a price; victors without one
            // leave the fallen to their death saving throws.
            if (!State.Player.Dead) (beatKind, beatDetail, beatIds) = ResolveDefeat(enc);
            if (State.Player.Dead)
            {
                State.Ended = new EndingInfo { EndingId = "end:fallen", Label = Lang == "es" ? "La protagonista ha caído" : "The protagonist has fallen", Reason = "defeat", WorldMinutes = Ctx.WorldMinutes };
                beatKind = "combat_end"; beatDetail = outcome; beatIds.Clear();
            }
        }
        State.PendingBeats.RemoveAll(b => b.Kind is "combat_flavour" or "hostile_noticed");
        State.PendingBeats.Add(new BeatTrigger { Kind = beatKind, Detail = beatDetail, EntityIds = beatIds, Facts = beatKind == "combat_end" ? CombatFacts() : new(), Revision = State.Revision });
        TouchVisibility();
    }

    /// <summary>
    /// A lost fight the protagonist has so far survived. Returns the beat the DM must now tell: <c>at_mercy</c> (the
    /// victors spare the fallen and the DM must name a real price) or <c>left_for_dead</c> (the dice were rolled to
    /// the end and whoever stabilised wakes alone, hours later).
    /// </summary>
    /// <summary>
    /// The protagonist dropped to 0 hit points with no fight running (a fall, a bite in passing, a trap). Left as it was, she lay dying for
    /// five turns while the player's words "never left her mouth". It is settled at once, as a lost fight without victors is.
    /// </summary>
    internal bool SettleFallOutsideFight()
    {
        if (Ctx.Encounter is { Over: false } || State.Ended is not null || State.Player.Dead || !Health.IsDying(State.Player)) return false;
        if (State.PendingBeats.Any(b => b.Kind == "defeat")) return false;
        var (kind, detail, ids) = ResolveDefeat(null);
        if (State.Player.Dead)
            State.Ended = new EndingInfo { EndingId = "end:fallen", Label = Lang == "es" ? "La protagonista ha caído" : "The protagonist has fallen", Reason = "defeat", WorldMinutes = Ctx.WorldMinutes };
        State.PendingBeats.Add(new BeatTrigger { Kind = kind, Detail = detail, EntityIds = ids, Revision = State.Revision });
        TouchVisibility();
        return true;
    }

    private (string Kind, string Detail, List<string> Ids) ResolveDefeat(Encounter? enc)
    {
        var policy = Packs.Policy.Defeat;
        var victors = new List<Creature>();
        if (enc is not null)
            foreach (var cb in enc.Combatants)
            {
                if (cb.Fled || cb.Surrendered) continue;
                var c = Ctx.Find(cb.CreatureId);
                if (c is null || IsPartyMember(c.Id) || c.IsDown || cb.Side == Sides.Party || cb.Side == Sides.Neutral) continue;
                victors.Add(c);
            }
        bool mercy = victors.Any(v => !policy.MercilessTypes.Contains(v.CreatureType.ToLowerInvariant()) && v.Abilities.Int >= policy.MercyMinIntelligence);
        // Friends who stand by do not watch: a schoolmistress, a priest with a mace and a boy were in the room while the hero bled out.
        var helpers = mercy ? new List<Creature>() : State.Creatures.Values.Where(c => !c.Dead && !c.IsDown && !IsPartyMember(c.Id) && c.LocationId == State.CurrentLocationId
            && (c.Attitude == RulesAttitude.Friendly || enc is null && c.Attitude != RulesAttitude.Hostile) && !policy.MercilessTypes.Contains(c.CreatureType.ToLowerInvariant()) && c.Abilities.Int >= policy.MercyMinIntelligence
            && State.Party.Any(p => p.Pos.DistanceFeet(c.Pos) <= 60)).OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        string mode = mercy ? "at_mercy" : helpers.Count > 0 ? "tended" : "left_for_dead";
        if (mode == "tended")
        {
            foreach (var v in victors)
            {
                v.LocationId = "";
                Story.LeaveScene(v.Id);
                Emit(new GameEvent(SessionEvents.CreatureLeft, $"{v.Name} is gone.", v.Id).With("reason", "left_the_fallen"));
            }
            victors = helpers;
        }
        else if (!mercy)
        {
            // Nobody will bind their wounds: every fallen member rolls death saving throws until stable, revived or dead.
            foreach (var p in State.Party.Where(p => !p.Dead && p.Hp <= 0).ToList())
                for (int n = 0; n < 12 && Health.IsDying(p); n++) Health.DeathSave(Ctx, p);
            if (State.Player.Dead) return ("combat_end", "defeat", new List<string>());
            // The victors have no further business here.
            foreach (var v in victors)
            {
                v.LocationId = "";
                Story.LeaveScene(v.Id);
                Emit(new GameEvent(SessionEvents.CreatureLeft, $"{v.Name} is gone.", v.Id).With("reason", "left_the_fallen"));
            }
        }
        foreach (var p in State.Party.Where(p => !p.Dead && p.IsDown))
        {
            p.Stable = true;
            Health.Heal(Ctx, p, 1, null, "recovery");
        }
        if (policy.HoursLost > 0) AdvanceTime(policy.HoursLost * 60, "defeat");
        return ("defeat", mode, victors.Select(v => v.Id).ToList());
    }

    // ------------------------------------------------------------------ companions

    internal string? CompanionJoin(string npcId)
    {
        if (!State.Creatures.TryGetValue(npcId, out var c)) return $"'{npcId}' does not exist.";
        if (IsPartyMember(npcId)) return null;
        if (c.Dead) return $"{c.Name} is dead.";
        if (c.LocationId != State.CurrentLocationId) return $"{c.Name} is not here.";
        if (State.PartyIds.Count >= 4) return "The party is full (four at most).";
        c.Kind = CreatureKind.Companion;
        c.Attitude = RulesAttitude.Friendly;
        State.PartyIds.Add(npcId);
        ApplyCompanionControl();
        var model = Story.Relationships.Companion(npcId);
        if (model is not null) model.InParty = true;
        if (!Story.Party.Any(p => p.Id == npcId))
            Story.Party.Add(new PartyMember { Id = npcId, Name = c.Name, OneLine = Story.Register.Get(npcId)?.OneLine ?? "" });
        if (Story.Register.Get(npcId)?.Sheet is { } sheet) sheet.Companion = true;
        Emit(new GameEvent(SessionEvents.CompanionJoined, $"{c.Name} joins the party.", npcId));
        TouchVisibility();
        return null;
    }

    internal string? CompanionLeave(string npcId, string reason)
    {
        if (!IsPartyMember(npcId) || npcId == State.PlayerId) return $"'{npcId}' is not a companion in the party.";
        var c = State.Creatures[npcId];
        State.PartyIds.Remove(npcId);
        c.Kind = CreatureKind.Npc;
        c.PlayerControlled = false;
        var model = Story.Relationships.Companion(npcId);
        if (model is not null) model.InParty = false;
        Story.Party.RemoveAll(p => p.Id == npcId);
        Emit(new GameEvent(SessionEvents.CompanionLeft, $"{c.Name} leaves the party.", npcId).With("reason", reason));
        TouchVisibility();
        return null;
    }

    // ------------------------------------------------------------------ naming

    /// <summary>Mints a name with the campaign's "names" stream and registry. The model never invents proper nouns.</summary>
    internal MintedName MintName(NameKind kind, string? culture, string? gender = null, string? hint = null)
    {
        string c = culture is { Length: > 0 } ? culture : Story.Bible.Location(State.CurrentLocationId)?.Culture ?? "";
        return Packs.NameGenerator.Mint(new NameRequest(kind, c, gender, hint), State.Rng.Get("names"), Story.Names);
    }

    // ------------------------------------------------------------------ background summaries

    private readonly List<Task<(string SceneId, long From, long To, string Text)>> _summaries = new();

    private void QueueSceneSummary(string sceneId, long fromSeq, long toSeq)
    {
        QueueFiling();
        if (!Options.BackgroundSummaries) return;
        var lines = Story.Transcript.Items.Where(u => u.SceneId == sceneId).ToList();
        if (lines.Count < 2) return;
        string text = Dm.Core.Story.Context.Transcript.Render(lines);
        if (lines.Count > 24) text += "\n\n(This scene is long: use up to eight sentences, and keep every discovery, promise, refusal and unanswered offer.)";
        var task = Director.SummariseAsync(sceneId, fromSeq, toSeq, text);
        lock (_summaries) _summaries.Add(task);
    }

    private readonly List<Task<Dm.Core.Director.TurnDirector.Filing>> _filings = new();

    /// <summary>The lines told since the last filing go to the keeper of the character files. One filing at a time, so that none is written twice.</summary>
    internal void QueueFiling()
    {
        if (!Options.CharacterFiles) return;
        lock (_filings) if (_filings.Count > 0) return;
        if (Director.FilingFor(Story.FiledUpTo) is not { } task) return;
        lock (_filings) _filings.Add(task);
    }

    /// <summary>
    /// A scene can outlast the exchanges the DM is shown. Every few player turns what has happened in it so far is summed
    /// up again, so its beginning is not forgotten and the journal has something to tell.
    /// </summary>
    internal void QueueRunningSummary()
    {
        var scene = Story.Scene;
        int said = Story.Transcript.Items.Count(u => u.SceneId == scene.SceneId && u.SpeakerId == State.PlayerId);
        if (said < RunningSummaryEvery || said % RunningSummaryEvery != 0) return;
        QueueSceneSummary(scene.SceneId, scene.StartedSeq, State.NextSeqPeek(Ctx));
    }
    internal const int RunningSummaryEvery = 5;

    /// <summary>Applies finished background work (scene summaries) on the session's own thread. Failures are dropped.</summary>
    public void DrainBackground()
    {
        Director.TakeInBriefs();
        Director.TakeInNotebook();
        Director.TakeInHandoff();
        Director.TakeInPreparation();
        lock (_filings)
        {
            foreach (var f in _filings.Where(t => t.IsCompleted).ToList())
            {
                _filings.Remove(f);
                if (f.IsCompletedSuccessfully) Director.TakeInFiling(f.Result);
            }
        }
        List<Task<(string SceneId, long From, long To, string Text)>> done;
        lock (_summaries)
        {
            done = _summaries.Where(t => t.IsCompleted).ToList();
            foreach (var t in done) _summaries.Remove(t);
        }
        foreach (var t in done)
        {
            if (!t.IsCompletedSuccessfully) continue;
            var (sceneId, from, to, text) = t.Result;
            if (string.IsNullOrWhiteSpace(text)) continue;
            // A later telling of the same scene replaces the earlier one; a late early one is dropped.
            if (Story.Summaries.ForScene(sceneId) is { } old) { if (old.ToSeq >= to) continue; Story.Summaries.Items.Remove(old); }
            Story.Summaries.Put(Dm.Core.Story.Context.SummaryLevel.Scene, from, to, text.Trim(), sceneId);
            if (Director.SummaryOpenPoints.TryRemove(sceneId, out var open) && sceneId != Story.Scene.SceneId) RecordOpenPoints(open);
        }
    }

    /// <summary>
    /// The safety net of the set-up ledger: what a scene's summary names as left hanging and nothing tracks yet (no
    /// open thread or promise speaks of it) becomes a loose end, at most two a scene and never past the cap.
    /// </summary>
    public void RecordOpenPoints(IEnumerable<string> points)
    {
        if (!Options.LedgerFromSummaries) return;
        int added = 0;
        foreach (string raw in points)
        {
            if (added >= 2 || Story.Trackers.OpenLooseEnds().Count >= ThreadTypes.MaxOpenLooseEnds) break;
            string title = raw.Trim().TrimEnd('.');
            if (title.Length is < 6 or > 160) continue;
            if (Story.Trackers.Threads.Any(t => t.IsOpen && Trackers.SameMatter(t.Title + " " + t.Stakes, title)) || Story.Trackers.Promises.Any(p => p.Status == PromiseStatus.Open && Trackers.SameMatter(p.Terms, title))) continue;
            string ev = NewEventIdSafe();
            var t = Story.Trackers.OpenThread(title, ThreadTypes.LooseEnd, ev, Story.Scene.Number, State.WorldMinutes);
            t.OpenedTurn = t.LastTouchedTurn = Story.Drama.Turn;
            t.KnownToParty = false;
            Story.Register.Add(new Entity { Id = t.Id, Kind = EntityKinds.Thread, Name = t.Title, OneLine = "", IntroducedEvent = ev });
            added++;
        }
    }

    /// <summary>
    /// A clock's portent has just been shown to the party. It joins the DM's ledger of loose ends (even past the
    /// usual cap, up to two more) so the director's note keeps it in front of the DM until its sequel is told.
    /// </summary>
    internal void RecordPortentShown(string portent)
    {
        if (!Options.LedgerFromSummaries) return;
        string title = portent.Trim().TrimEnd('.');
        if (title.Length > 150) title = title[..150].TrimEnd() + "…";
        if (title.Length < 6 || Story.Trackers.OpenLooseEnds().Count >= ThreadTypes.MaxOpenLooseEnds + 2) return;
        if (Story.Trackers.Threads.Any(t => t.IsOpen && t.IsLooseEnd && Trackers.SameMatter(t.Title, title))) return;
        string ev = NewEventIdSafe();
        var thread = Story.Trackers.OpenThread(title, ThreadTypes.LooseEnd, ev, Story.Scene.Number, State.WorldMinutes);
        thread.OpenedTurn = thread.LastTouchedTurn = Story.Drama.Turn;
        thread.KnownToParty = false;
        thread.Stakes = "a portent already shown to the party: say what came of it";
        Story.Register.Add(new Entity { Id = thread.Id, Kind = EntityKinds.Thread, Name = thread.Title, OneLine = "", IntroducedEvent = ev });
    }

    /// <summary>Waits for background summaries (tests, and before closing the game).</summary>
    /// <summary>For a simulated player, who reads and types in no time: waits, as a person reading would make the game wait, for what the DM is getting ready.</summary>
    public Task ReadingPauseAsync(TimeSpan most) => Director.PreparedAsync(most);

    public async Task FlushBackgroundAsync()
    {
        Task[] pending;
        lock (_summaries) pending = _summaries.Cast<Task>().ToArray();
        lock (_filings) pending = pending.Concat(_filings).ToArray();
        try { await Task.WhenAll(pending).ConfigureAwait(false); } catch { /* tolerated */ }
        await Director.BriefsWrittenAsync().ConfigureAwait(false);
        DrainBackground();
    }
}
