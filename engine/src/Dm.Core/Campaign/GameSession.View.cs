using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Story;
using Dm.Core.Story.Memory;
using Dm.Core.World;
using Dm.Core.World.Spatial;

namespace Dm.Core.Campaign;

public sealed partial class GameSession
{
    /// <summary>The current view for the client. Safe to call at any time; never includes hidden information.</summary>
    public SceneView View() => BuildView();

    private static readonly HashSet<string> PublicObjectState = new() { "open", "locked", "lit", "broken", "looted", "text" };

    internal SceneView BuildView()
    {
        var s = State;
        var view = new SceneView
        {
            Revision = s.Revision, Mode = s.Mode, CampaignId = s.Meta.CampaignId, BranchId = s.Meta.BranchId, Title = s.Meta.Title, Language = s.Meta.Language,
            WorldMinutes = s.WorldMinutes, TimeText = WorldTime.Format(s.WorldMinutes), PlayerId = s.PlayerId, HasPendingBeats = s.PendingBeats.Count > 0,
            Ended = s.Ended, ConversationWith = s.ConversationWith, Settings = s.Settings,
            RecentJournal = s.Journal.Skip(Math.Max(0, s.Journal.Count - 30)).ToList(),
        };
        foreach (var m in s.Party) view.Party.Add(MemberView(m));
        if (s.Pending.Check is { } pc)
            view.Pending = new PendingView { Kind = "stakes", Check = Director.CheckInfoFor(pc) };
        else if (s.Pending.Question is { } pq)
            view.Pending = new PendingView { Kind = "question", Question = pq.Question };
        if (s.CurrentLocationId.Length == 0 || !s.Locations.TryGetValue(s.CurrentLocationId, out var map)) return view;

        view.LocationId = map.Id; view.LocationName = map.Name; view.LocationKind = map.Kind; view.Theme = map.Theme; view.Description = map.Description;
        view.Ambience = map.Ambience; view.CosmeticSeed = map.CosmeticSeed; view.Width = map.Width; view.Height = map.Height;
        var visible = VisibleCells();
        int n = map.Width * map.Height;
        view.Tiles = new Tile[n];
        view.Explored = new bool[n];
        view.Visible = new bool[n];
        view.Light = new byte[n];
        var light = LightModel.ComputeAll(map, Grid, CarriedLights());
        for (int i = 0; i < n; i++)
        {
            bool explored = i < map.Explored.Length && map.Explored[i];
            view.Explored[i] = explored;
            if (explored) view.Tiles[i] = map.Tiles[i];
            else view.Tiles[i].Zone = -1;
        }
        foreach (var cell in visible)
        {
            if (!map.InBounds(cell)) continue;
            int i = map.Index(cell);
            view.Visible[i] = true;
            view.Light[i] = (byte)light[i];
        }
        for (int z = 0; z < map.Zones.Count; z++)
        {
            var zone = map.Zones[z];
            bool known = false;
            for (int y = zone.Y; y < zone.Y + zone.H && !known; y++)
                for (int x = zone.X; x < zone.X + zone.W && !known; x++)
                {
                    var p = new GridPos(x, y);
                    if (map.InBounds(p) && map.Explored[map.Index(p)] && map.Tiles[map.Index(p)].Zone == z) known = true;
                }
            if (known) view.Zones.Add(new ZoneView { Id = zone.Id, Name = zone.Name, Kind = zone.Kind, Description = zone.Description, X = zone.X, Y = zone.Y, W = zone.W, H = zone.H });
        }
        var seen = s.SeenObjects.TryGetValue(map.Id, out var list) ? new HashSet<string>(list) : new HashSet<string>();
        foreach (var o in map.Objects)
        {
            if (o.Flag("hidden") || !seen.Contains(o.Id)) continue;
            view.Objects.Add(PublicObject(o));
        }
        foreach (var e in map.Exits)
        {
            if (e.Hidden) continue;
            if (!e.Cells.Any(c => map.InBounds(c) && map.Explored[map.Index(c)])) continue;
            view.Exits.Add(new ExitView { Id = e.Id, Label = e.Label, Kind = e.Kind, Cells = e.Cells.ToList(), ToLocationId = e.ToLocationId, Locked = e.Locked });
        }
        foreach (var c in PresentOthers())
            if (PartySees(c) || FeltInTheFight(c)) view.Creatures.Add(PublicCreature(c));
        view.Folk.AddRange(FolkHere().Select(PublicFolk));
        foreach (var owner in view.Party.Select(p => p.Sheet.Id).Concat(view.Creatures.Select(c => c.Id)))
            foreach (var called in Summons.Of(State.Creatures[owner]))
                view.Summons.Add(new SummonView { OwnerId = owner, Kind = called.Summon!.Spec.Id, Name = called.Summon.Spec.Name, Pos = called.Summon.Pos });
        if (Ctx.Encounter is { Over: false } enc) view.Combat = BuildCombatView(enc);
        return view;
    }

    private static MapObject PublicObject(MapObject o)
    {
        var copy = new MapObject
        {
            Id = o.Id, Kind = o.Kind, Name = o.Name, Description = o.Description, Pos = o.Pos, W = o.W, H = o.H, Rot = o.Rot, BlocksMove = o.BlocksMove,
            BlocksSight = o.BlocksSight, Cover = o.Cover, LightRadius = o.LightRadius, LightColor = o.LightColor, Tags = o.Tags.Where(t => t != "trap" || !o.Flag("undetected")).ToList(),
        };
        foreach (var (k, v) in o.State)
            if (PublicObjectState.Contains(k)) copy.State[k] = v;
        return copy;
    }

    /// <summary>Somebody the story brings in already wounded: "hurt" is half of what they have, "badly_hurt" next to nothing. The model says which; the number is ours.</summary>
    public static readonly string[] Wounds = { "hurt", "badly_hurt" };

    internal static void ArriveWounded(Creature c, string? state)
    {
        if (state == "hurt") c.Hp = Math.Max(1, c.MaxHp / 2);
        else if (state == "badly_hurt") c.Hp = Math.Max(1, c.MaxHp / 5);
    }

    internal static string HpBand(Creature c)
    {
        if (c.Dead) return "dead";
        if (c.IsDown) return "down";
        if (c.Hp >= c.MaxHp) return "unhurt";
        if (c.Hp * 4 <= c.MaxHp) return "near_death";
        if (c.Hp * 2 <= c.MaxHp) return "bloodied";
        return "hurt";
    }

    public CreatureView PublicCreature(Creature c)
    {
        string publicLook = Dm.Core.Story.Memory.PlayerJournal.Look(Story, c.Id);
        return new CreatureView
        {
            Id = c.Id, Name = c.Name, Look = publicLook,
            Kind = c.Kind.ToString().ToLowerInvariant(), CreatureType = c.CreatureType, TemplateId = c.TemplateId, Size = c.Size, Pos = c.Pos,
            HpBand = HpBand(c), Conditions = Stats.ConditionIds(Packs.Rules, c), Attitude = c.Attitude.ToString().ToLowerInvariant(),
            InCombat = Ctx.Encounter?.Find(c.Id) is { Fled: false }, Appearance = BodyOf(c, publicLook),
        };
    }

    /// <summary>What a client needs to draw this person: the build their description gives them and, for a possible companion, their class and species.</summary>
    private Dictionary<string, string> BodyOf(Creature c, string publicLook)
    {
        var body = new Dictionary<string, string>(c.Appearance);
        if (c.CreatureType is not ("" or "humanoid") || body.ContainsKey("traits")) return body;
        var npc = Story.Bible.Npc(c.Id);
        var traits = Dm.Core.Story.Text.PersonTraits.Of(npc?.Gender, npc?.Occupation, publicLook.Length > 0 ? publicLook : c.Appearance.GetValueOrDefault("look"), npc?.OneLine);
        if (traits.Count > 0) body["traits"] = string.Join(",", traits);
        if (!string.IsNullOrEmpty(c.ClassId)) { body["class"] = c.ClassId; body["species"] = c.SpeciesId ?? ""; body["lineage"] = c.LineageId ?? ""; }
        return body;
    }

    private PartyMemberView MemberView(Creature m) => new()
    {
        Powers = PowersOf(m.Id),
        Sheet = m, ArmorClass = Stats.ArmorClass(Packs.Rules, m), Speed = Stats.Speed(Packs.Rules, m), PassivePerception = Stats.PassivePerception(Packs.Rules, m),
        CanLevelUp = Progression.CanLevelUp(Packs.Rules, m), IsLeader = State.Leader.Id == m.Id, IsPlayer = m.Id == State.PlayerId,
        Conditions = Stats.ConditionIds(Packs.Rules, m), StoryItems = StoryItemsOf(m.Id), Body = m.Id == State.PlayerId ? new() : BodyOf(m, Dm.Core.Story.Memory.PlayerJournal.Look(Story, m.Id)),
    };

    /// <summary>Story items (bible or introduced) whose live <c>held_by</c> fact names this holder.</summary>
    internal List<NarrativeItemView> StoryItemsOf(string holderId)
    {
        var list = new List<NarrativeItemView>();
        foreach (var e in Story.Register.OfKind(EntityKinds.Item))
            if (Story.Facts.LiveValue(e.Id, Predicates.HeldBy) == holderId)
                list.Add(new NarrativeItemView { Id = e.Id, Name = e.Name, OneLine = e.OneLine });
        return list;
    }

    private CombatView BuildCombatView(Encounter enc)
    {
        string activeId = enc.ActiveId ?? "";
        var active = Ctx.Find(activeId);
        var cv = new CombatView
        {
            Round = enc.Round, ActiveId = activeId, ActionUsed = enc.Turn.ActionUsed, BonusUsed = enc.Turn.BonusUsed,
            MovementLeftFt = active is null ? 0 : CombatEngine.MovementLeft(Ctx, active),
        };
        string decider = enc.Pending?.DeciderId ?? activeId;
        cv.PlayerToAct = Ctx.Find(decider)?.PlayerControlled ?? false;
        if (enc.Pending is { } p && (Ctx.Find(p.DeciderId)?.PlayerControlled ?? false))
            cv.Reaction = new ReactionPrompt { DeciderId = p.DeciderId, Options = p.Options.ToList(), AttackerId = p.Attack.AttackerId };
        foreach (var cb in enc.Combatants)
        {
            var c = Ctx.Find(cb.CreatureId);
            if (c is null || (!IsPartyMember(c.Id) && !PartySees(c) && !FeltInTheFight(c))) continue;
            cv.Order.Add(new InitiativeEntry
            {
                CreatureId = c.Id, Name = c.Name, Initiative = cb.Initiative, Side = cb.Side, Surprised = cb.Surprised,
                Out = c.IsDown || cb.Fled || cb.Surrendered,
            });
        }
        return cv;
    }
}
