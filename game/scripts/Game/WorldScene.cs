using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Spatial;
using DmGame.Actors;
using DmGame.Audio;
using DmGame.Render;
using DmGame.UI;
using DmGame.UI.Models;
using DmGame.World;
using Godot;

namespace DmGame.Game;

/// <summary>
/// The playable scene: one location in 3D with the party and everyone in sight, the HUD over it, and the session
/// presenter that turns session output into what the player sees (this file: level, actors and view sync;
/// the other partial files: input, the DM turn pump, combat and panels).
/// Everything shown comes from <see cref="SceneView"/> snapshots; the session is only reached through
/// <see cref="SessionHost"/>.
/// </summary>
public partial class WorldScene : Node3D
{
    public GameApp App { get; set; } = null!;
    public SessionHost Host { get; private set; } = null!;
    public SceneView View { get; private set; } = new();
    public LevelView? Level { get; private set; }
    public CameraRig Rig { get; private set; } = null!;
    public GridOverlay Grid { get; private set; } = null!;
    public GameHud Hud { get; private set; } = null!;
    public EventPlayer Events { get; private set; } = null!;
    public Dictionary<string, ActorView> Actors { get; } = new();
    public GamePacks Packs => Host.Packs;
    public AudioDirector Audio => App.Audio;

    EnvironmentDirector _env = null!;
    FogOfWar _fog = null!;
    Node3D _actorRoot = null!;
    CanvasLayer _hudLayer = null!;
    LocationMap? _clientMap;
    MapGrid? _grid;
    string _levelLocation = "";
    string _levelTime = "", _levelWeather = "";
    readonly HashSet<string> _builtObjects = new();
    readonly Dictionary<string, string> _objectState = new();
    readonly Dictionary<string, HashSet<string>> _actorConditions = new();
    readonly Dictionary<string, string> _actorKind = new();
    OmniLight3D? _partyLight;
    GridPos _lastLeaderCell = new(-999, -999);
    double _minimapTimer;
    QualityPreset _quality = QualityPreset.High;
    bool _ready;

    public string LeaderId => View.Party.FirstOrDefault(p => p.IsLeader)?.Sheet.Id ?? View.PlayerId;
    public PartyMemberView? Leader => View.Party.FirstOrDefault(p => p.IsLeader) ?? View.Party.FirstOrDefault();
    public PartyMemberView? Player => View.Party.FirstOrDefault(p => p.IsPlayer) ?? View.Party.FirstOrDefault();
    public bool InCombat => View.Combat is not null;
    public bool IsParty(string id) => View.Party.Any(p => p.Sheet.Id == id);

    public async Task Begin(SessionHost host, List<TurnUpdate>? opening)
    {
        Host = host;
        _quality = App.Settings.Quality();
        _env = new EnvironmentDirector(); AddChild(_env);
        Rig = new CameraRig { EdgePan = false }; AddChild(Rig);
        _fog = new FogOfWar(); AddChild(_fog);
        Grid = new GridOverlay(); AddChild(Grid);
        _actorRoot = new Node3D { Name = "Actors" }; AddChild(_actorRoot);
        _hudLayer = new CanvasLayer { Layer = 5 }; AddChild(_hudLayer);
        Hud = new GameHud(); _hudLayer.AddChild(Hud);
        Hud.World.Camera = Rig.Camera; Hud.Floating.Camera = Rig.Camera;
        Events = new EventPlayer(this);
        Actors.Clear();
        DmGame.Actors.Vfx.ActorVfxBridge.CameraShake = amount => Rig.Shake(amount);
        Audio.FocusProvider = () => Rig.Pivot;

        View = Host.ViewNow();
        var state = Host.Session.State;
        ThemeKit.DefaultSeason = state.Meta.Season.Length > 0 ? state.Meta.Season
            : state.Locations.Values.Any(l => l.Ambience.Weather == "snow") ? "winter"   // it snows somewhere: people dress for it everywhere
            : ThemeKit.SeasonFromText(new[] { state.Meta.Title, View.Description, state.Story.Bible.Premise.Hook, state.Story.Bible.Opening.Situation }.Concat(state.Locations.Values.Select(l => l.Description)).ToArray());
        ThemeKit.WarmWater = ThemeKit.WarmWaterFromText(state.Story.Bible.Truths.Where(t => t.Visibility == "public").Select(t => t.Text).Append(state.Story.Bible.Premise.Hook).ToArray());
        WireHud();
        App.PortraitsChanged += OnPortraits;
        ApplySettings();
        RebuildLevel();
        await ApplyView(View, true);
        SnapCamera();
        _ready = true;
        Hud.Narration.SetTranscript(opening is null ? Adapters.Transcript(View) : new List<NarrationLineVm>());
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await App.FadeTo(0f, 0.6f);
        Hud.Caption.ShowCaption(View.LocationName, Adapters.When(View.WorldMinutes));
        if (opening is { Count: > 0 }) await RunTurn(SessionHost.Replay(opening));
        await ResumePending();
        await DrainBeats();
        await CheckEndings();
    }

    public override void _ExitTree()
    {
        App.PortraitsChanged -= OnPortraits;
        ActorView.CellToWorld = c => new Vector3((c.X + 0.5f) * ActorView.CellSize, 0, (c.Y + 0.5f) * ActorView.CellSize);
        if (Audio != null) Audio.FocusProvider = null;
    }

    public void ApplySettings()
    {
        var s = App.Settings;
        _quality = s.Quality();
        if (Hud?.Narration != null) Hud.Narration.CharsPerSecond = s.NarrationCharsPerSecond;
        if (Hud?.Dice != null) Hud.Dice.Skin = s.Vm.DiceSkin switch { "brass" => DiceSkin.Brass, "gem" => DiceSkin.Gem, _ => DiceSkin.Bone };
        if (Level != null) { Level.ApplyQuality(_quality); _env.Apply(Level.Map.Ambience, _quality, Level.Theme); }
        if (_ready)
        {
            bool showDc = s.Vm.ShowDcs, autoReact = s.Vm.AutoReactions;
            if (View.Settings.ShowDcs != showDc || View.Settings.AutoAcceptReactions != autoReact)
                _ = Host.Run(x => x.UpdateSettings(o => { o.ShowDcs = showDc; o.AutoAcceptReactions = autoReact; }));
        }
    }

    void OnPortraits()
    {
        if (!_ready) return;
        RefreshPartyBar();
        RefreshComposer(true);
        if (InCombat) RefreshCombatUi();
        (Hud.Panel as JournalPanel)?.PortraitsReady();
    }

    // ── level ──────────────────────────────────────────────────────────────────────────────────────────────

    void RebuildLevel()
    {
        ulong t0 = Time.GetTicksMsec();
        foreach (var (id, a) in Actors) { Hud.World.RemoveNameplate(id); a.QueueFree(); }
        ClearSummons();
        Actors.Clear(); _actorConditions.Clear(); _actorKind.Clear();
        Hud.World.ClearNameplates(); Hud.World.ClearSpeech(); Hud.World.HidePrompt(); Hud.World.HideCreatureTip(); Hud.World.CloseRadial();
        Grid.ClearAll();
        Level?.QueueFree();
        _partyLight?.QueueFree(); _partyLight = null;
        Audio.ClearEmitters();

        var map = ClientMap.Project(Host.Session.State.Map, View);
        _clientMap = map;
        _grid = MapGrid.Build(map);
        _builtObjects.Clear(); _objectState.Clear();
        foreach (var o in map.Objects) { _builtObjects.Add(o.Id); _objectState[o.Id] = StateKey(o); }
        var theme = ThemeKit.ForMap(map);
        Level = LevelBuilder.Build(map, theme, _quality);
        ResetOccluders();
        AddChild(Level);
        MoveChild(Level, 0);
        var level = Level;
        ActorView.CellToWorld = c => level.CellToWorld(c);
        _env.Apply(map.Ambience, _quality, theme);
        Level.SyncReflectionEnvironment(_env.Env);
        Rig.Bounds = Level.MapRect.Grow(6f);
        Rig.HeightAt = p => level.HeightAt(p);
        _fog.Setup(Level, View.Explored);
        _fog.SnapNow();
        Grid.Setup(Level);
        _levelLocation = map.Id; _levelTime = map.Ambience.TimeOfDay; _levelWeather = map.Ambience.Weather;
        _lastLeaderCell = new GridPos(-999, -999);
        if (!map.Ambience.Outdoors && map.Ambience.BaseLight != "bright")
        {
            bool dark = map.Ambience.BaseLight == "dark";
            _partyLight = new OmniLight3D
            {
                Name = "PartyLight", LightColor = new Color(1f, 0.8f, 0.58f), LightEnergy = dark ? 1.9f : 1.3f, OmniRange = 14f, OmniAttenuation = 1.1f,
                ShadowEnabled = true, ShadowBlur = 2f, LightSize = 0.15f, LightSpecular = 0f, LightVolumetricFogEnergy = 0.25f,
            };
            AddChild(_partyLight);
        }
        Audio.SetAmbience(map.Ambience.SoundBed, map.Ambience.Weather, map.Ambience.TimeOfDay, map.Ambience.Outdoors);
        foreach (var o in map.Objects)
        {
            if (o.Kind == "waterfall" && level.Theme?.Water.Frozen != true) Audio.AddEmitter(level.CellToWorld(o.Pos) + Vector3.Up, "stream");
            if (o.LightRadius <= 0 || !View.Objects.Any(x => x.Id == o.Id)) continue;
            string kind = o.Kind.Contains("torch") || o.Kind.Contains("lantern") || o.Kind.Contains("candle") ? "torch" : o.Kind.Contains("fire") || o.Kind.Contains("brazier") || o.Kind.Contains("hearth") ? "fire" : "";
            if (kind != "") Audio.AddEmitter(level.CellToWorld(o.Pos) + Vector3.Up, kind);
        }
        GD.Print($"[game] level {map.Id} '{map.Name}' {map.Kind}/{map.Theme} -> theme '{theme.Id}' season '{theme.Season}', {map.Objects.Count} objects, built in {Time.GetTicksMsec() - t0} ms");
    }

    static string StateKey(MapObject o) => (o.Flag("open") ? "o" : "") + (o.State.TryGetValue("lit", out var lit) ? "l" + lit : "") + (o.Flag("broken") ? "b" : "");

    // ── trees between the lens and the party fade out ──────────────────────────────────────────────────────

    sealed class Occluder { public List<GeometryInstance3D> Parts = new(); public Vector2 At; public float Now, Want; }
    readonly Dictionary<string, Occluder> _occluders = new();
    double _occludeTimer;

    void ResetOccluders() => _occluders.Clear();

    static void CollectGeometry(Node n, List<GeometryInstance3D> into)
    {
        if (n is GeometryInstance3D g) into.Add(g);
        foreach (var c in n.GetChildren()) CollectGeometry(c, into);
    }

    void FadeOccluders(float dt)
    {
        if (Level == null) return;
        _occludeTimer -= dt;
        if (_occludeTimer <= 0)
        {
            _occludeTimer = 0.15;
            if (_occluders.Count == 0)
                foreach (var o in Level.Map.Objects)
                {
                    if (!(o.Kind.Contains("tree") || o.Kind.Contains("tent"))) continue;
                    if (Level.ObjectNode(o.Id) is not { } node) continue;
                    var oc = new Occluder();
                    CollectGeometry(node, oc.Parts);
                    var w = Level.CellToWorld(o.Pos);
                    oc.At = new Vector2(w.X, w.Z);
                    if (oc.Parts.Count > 0) _occluders[o.Id] = oc;
                }
            var cam = Rig.Camera.GlobalPosition;
            var c2 = new Vector2(cam.X, cam.Z);
            var targets = new List<Vector2> { new(Rig.Pivot.X, Rig.Pivot.Z) };
            if (Leader is { } lead && Actors.TryGetValue(lead.Sheet.Id, out var la)) targets.Add(new Vector2(la.GlobalPosition.X, la.GlobalPosition.Z));
            foreach (var oc in _occluders.Values)
            {
                float want = 0f;
                foreach (var t in targets)
                {
                    var seg = t - c2;
                    float len2 = seg.LengthSquared();
                    if (len2 < 0.01f) continue;
                    float k = (oc.At - c2).Dot(seg) / len2;
                    if (k < 0.05f || k > 1.12f) continue;
                    float d = oc.At.DistanceTo(c2 + seg * Mathf.Clamp(k, 0f, 1f));
                    // wider near the lens, where a crown covers more of the screen
                    float reach = Mathf.Lerp(4.2f, 2.4f, Mathf.Clamp(k, 0f, 1f));
                    if (d < reach) want = Mathf.Max(want, 0.9f * Mathf.Clamp((reach - d) / 1.2f, 0f, 1f));
                }
                oc.Want = want;
            }
        }
        foreach (var oc in _occluders.Values)
        {
            if (Mathf.IsEqualApprox(oc.Now, oc.Want)) continue;
            oc.Now = Mathf.MoveToward(oc.Now, oc.Want, dt * 2.5f);
            foreach (var g in oc.Parts) if (IsInstanceValid(g)) g.Transparency = oc.Now;
        }
    }

    /// <summary>Opening camera side: outdoors, the one with the fewest trees and the least map edge between lens and leader.</summary>
    float BestYaw(GridPos at)
    {
        if (Level == null || !View.Ambience.Outdoors) return 35f;
        float best = 35f; float bestScore = float.MaxValue;
        var trees = View.Objects.Where(o => o.Kind.Contains("tree") || o.Kind.Contains("tent") || o.BlocksSight).Select(o => new Vector2(o.Pos.X + 0.5f, o.Pos.Y + 0.5f)).ToList();
        var from = new Vector2(at.X + 0.5f, at.Y + 0.5f);
        foreach (float yaw in new[] { 35f, -35f, 0f, 90f, -90f, 145f, -145f, 180f })
        {
            float r = Mathf.DegToRad(yaw);
            var dir = new Vector2(Mathf.Sin(r), Mathf.Cos(r));
            float score = Mathf.Abs(Mathf.AngleDifference(Mathf.DegToRad(35f), r)) * 0.3f;
            for (float d = 1f; d <= 8f; d += 0.5f)
            {
                var p = from + dir * d;
                var c = new GridPos(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y));
                var perp = new Vector2(-dir.Y, dir.X) * 2.5f;
                foreach (var q in new[] { p + perp, p - perp })
                    if (q.X < 0 || q.Y < 0 || q.X >= View.Width || q.Y >= View.Height) score += 1.5f;
                if (c.X < 0 || c.Y < 0 || c.X >= View.Width || c.Y >= View.Height) { score += 3f; continue; }
                if (View.Tiles[c.Y * View.Width + c.X].Kind == Dm.Core.World.TileKind.Wall) score += 1.5f;
                foreach (var t in trees) if (t.DistanceTo(p) < 2.4f) score += 0.35f;
            }
            // People standing between the lens and the leader end up under the composer: keep them beyond the leader.
            foreach (var c in View.Creatures) { var to = new Vector2(c.Pos.X - at.X, c.Pos.Y - at.Y); if (to.Length() <= 8f && to.Dot(dir) > 0.5f) score += 1.5f; }
            if (score < bestScore) { bestScore = score; best = yaw; }
        }
        return best;
    }

    /// <summary>
    /// Under a roof the camera looks the way the seen floor extends, so a corridor runs up the screen instead of out of
    /// it, and stands nearer the less there is to see: a sewer mouth is not a hall.
    /// </summary>
    (float Yaw, float Zoom) IndoorView(GridPos at)
    {
        var sum = Vector2.Zero; int seen = 0;
        for (int i = 0; i < View.Visible.Length && i < View.Tiles.Length; i++)
        {
            if (!View.Visible[i] || View.Tiles[i].Kind is not (Dm.Core.World.TileKind.Floor or Dm.Core.World.TileKind.ShallowWater or Dm.Core.World.TileKind.DeepWater)) continue;
            var d = new Vector2(i % View.Width - at.X, i / View.Width - at.Y);
            if (d.Length() > 14f) continue;
            seen++; sum += d;
        }
        float zoom = Mathf.Lerp(0.2f, 0.45f, Mathf.Clamp((seen - 12) / 70f, 0f, 1f));
        if (seen < 3 || sum.Length() < 0.8f * seen) return (35f, zoom);   // seen on all sides: the usual three-quarter view
        float yaw = Mathf.RadToDeg(Mathf.Atan2(-sum.X, -sum.Y));
        return (Mathf.Round(yaw / 5f) * 5f + 20f, zoom);   // a little off the axis, so walls show their depth
    }

    void SnapCamera()
    {
        if (Level == null || Leader is not { } lead) return;
        // Outdoors, face the place (zones, objects) rather than the map edge, and start wide enough to see it.
        bool outdoors = View.Ambience.Outdoors;
        float yaw = outdoors ? Level.SuggestCameraYaw(lead.Sheet.Pos, BestYaw(lead.Sheet.Pos), View.Creatures.Select(c => c.Pos)) : BestYaw(lead.Sheet.Pos);
        float zoom = 0.62f;
        if (!outdoors) (yaw, zoom) = IndoorView(lead.Sheet.Pos);
        Rig.Snap(Level.CellToWorld(lead.Sheet.Pos), yaw, zoom);
        if (Actors.TryGetValue(lead.Sheet.Id, out var a)) Rig.FollowTarget = a;
        Rig.Recenter();
        Level.Focus = Level.CellToWorld(lead.Sheet.Pos);
    }

    /// <summary>Makes the scene match a view snapshot. Changing location fades, rebuilds and fades back.</summary>
    public async Task ApplyView(SceneView v, bool snap = false)
    {
        bool travelled = v.LocationId != _levelLocation && _levelLocation != "";
        bool relit = !travelled && _levelLocation != "" && (v.Ambience.TimeOfDay != _levelTime || v.Ambience.Weather != _levelWeather) && v.Combat is null;
        bool newObjects = !travelled && v.Objects.Any(o => !_builtObjects.Contains(o.Id));
        View = v;
        if (travelled)
        {
            await App.FadeTo(1f, 0.35f);
            RebuildLevel();
        }
        else if (relit)
        {
            // Evening fell (or the sun came up) while they stayed: lit windows, sky and lamps change together, under a fade.
            await App.FadeTo(1f, 0.5f);
            RebuildLevel();
        }
        else if (newObjects && Level != null)
        {
            // A revealed object is added in place; a full rebuild cost a visible hitch.
            var map = ClientMap.Project(Host.Session.State.Map, View);
            Level.SyncObjects(map.Objects);
            foreach (var o in map.Objects) { _builtObjects.Add(o.Id); _objectState[o.Id] = StateKey(o); }
        }
        if (Level == null) return;

        foreach (var x in v.Exits) Level.SetExitLocked(x.Id, x.Locked);
        foreach (var o in v.Objects)
        {
            string key = StateKey(o);
            if (_objectState.TryGetValue(o.Id, out var old) && old == key) continue;
            _objectState[o.Id] = key;
            if (MapGrid.IsDoor(o) || o.State.ContainsKey("open")) Level.SetDoorOpen(o.Id, o.Flag("open"));
            if (o.State.TryGetValue("lit", out var lit)) Level.SetObjectLit(o.Id, lit == "true");
            var mine = _clientMap?.FindObject(o.Id);
            if (mine != null) { mine.State.Clear(); foreach (var (k, val) in o.State) mine.State[k] = val; _grid = MapGrid.Build(_clientMap!); }
        }
        UpdateFog(v);
        SyncActors(v, snap || travelled || relit);
        SyncSummons(v);
        RefreshHud();
        if (relit)
        {
            SnapCamera();
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await App.FadeTo(0f, 0.8f);
            Hud.Caption.ShowCaption(v.LocationName, Adapters.When(v.WorldMinutes));
        }
        if (travelled)
        {
            SnapCamera();
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await App.FadeTo(0f, 0.5f);
            Hud.Caption.ShowCaption(v.LocationName, Adapters.When(v.WorldMinutes));
            Audio.PlayStinger("discovery");
        }
    }

    public void UpdateFog(SceneView v)
    {
        var visible = new List<GridPos>();
        for (int i = 0; i < v.Visible.Length; i++) if (v.Visible[i]) visible.Add(new GridPos(i % v.Width, i / v.Width));
        // Under the open sky the lie of the land is no secret: ground out of sight is dimmed, never blacked out.
        // (Creatures and hidden objects out of sight are not in the scene at all.)
        var explored = v.Explored;
        if (v.Ambience.Outdoors) { explored = new bool[v.Explored.Length]; Array.Fill(explored, true); }
        _fog.Update(explored, visible);
    }

    public bool CellVisible(GridPos c) => c.X >= 0 && c.Y >= 0 && c.X < View.Width && c.Y < View.Height && View.Visible[c.Y * View.Width + c.X];
    public bool CellExplored(GridPos c) => c.X >= 0 && c.Y >= 0 && c.X < View.Width && c.Y < View.Height && View.Explored[c.Y * View.Width + c.X];

    // ── actors ─────────────────────────────────────────────────────────────────────────────────────────────

    sealed record Wanted(string Id, string Name, string Kind, GridPos Pos, bool Down, bool Dead, string Band, string Attitude, List<string> Conditions, bool InCombat, PartyMemberView? Member, PoseAt? Pose = null, FolkView? Folk = null);
    sealed record PoseAt(string Pose, string? On, GridPos Facing);

    IEnumerable<Wanted> WantedActors(SceneView v)
    {
        foreach (var p in v.Party)
        {
            var s = p.Sheet;
            string band = s.Dead ? "dead" : s.IsDown ? "down" : s.Hp * 4 <= s.MaxHp ? "near_death" : s.Hp * 2 <= s.MaxHp ? "bloodied" : s.Hp < s.MaxHp ? "hurt" : "unhurt";
            yield return new Wanted(s.Id, s.Name, ActorLooks.ForParty(p), s.Pos, s.IsDown, s.Dead, band, "party", p.Conditions, v.Combat is not null, p);
        }
        foreach (var c in v.Creatures)
            yield return new Wanted(c.Id, c.Name, ActorLooks.For(c), c.Pos, c.HpBand is "down" or "dead", c.HpBand == "dead", c.HpBand, c.Attitude, c.Conditions, c.InCombat, null, PoseOf(c));
        foreach (var f in v.Folk)
            yield return new Wanted(f.Id, f.Look + ", " + f.Who, ActorLooks.ForFolk(f), f.Pos, false, false, "unhurt", "indifferent", new(), false, null, new PoseAt(f.Pose, f.ObjectId, f.Facing), f);
    }

    /// <summary>One of the nameless who became somebody stays as they were found until they move.</summary>
    static PoseAt? PoseOf(CreatureView c)
    {
        var a = c.Appearance;
        if (c.InCombat || a.GetValueOrDefault("pose") is not { } pose || a.GetValueOrDefault("pose_at") != $"{c.Pos.X},{c.Pos.Y}") return null;
        var to = (a.GetValueOrDefault("pose_facing") ?? "0,0").Split(',');
        return new PoseAt(pose, a.GetValueOrDefault("pose_on"), new GridPos(int.Parse(to[0]), int.Parse(to[1])));
    }

    /// <summary>The face is the seed: a figure that became a creature keeps it.</summary>
    ulong SeedOf(string id) => ActorLooks.Seed(View?.Creatures.FirstOrDefault(c => c.Id == id)?.Appearance.GetValueOrDefault("face") ?? id);

    void ApplyPose(ActorView a, Wanted w)
    {
        if (Level is null || w.Pose is not { } p) { if (a.IsPosed) { a.SetPose(null, default, default); a.SetCell(w.Pos); } return; }
        var at = Level.CellToWorld(w.Pos);
        var facing = Level.CellToWorld(p.Facing) - at;
        var node = p.On is null ? null : Level.ObjectNode(p.On);
        uint h = (uint)SeedOf(w.Id);
        BaseState state = p.Pose switch
        {
            "lying" => BaseState.Prone, "sitting" => BaseState.Sit,
            "working" => Level.Map.Ambience.Outdoors && p.On is null && h % 2 == 0 ? BaseState.Harvest : BaseState.Kneel,
            "talking" => h % 3 == 0 ? BaseState.IdleFoldArms : BaseState.Talk,
            _ => h % 2 == 0 ? BaseState.IdleFoldArms : BaseState.Idle,
        };
        Material? blanket = null;
        if (node is not null)
        {
            var box = BoxOf(node);
            var centre = box.GetCenter();
            if (p.Pose == "lying")
            {
                // on the mattress, head to the headboard (furniture is modelled with its head towards -Z)
                string? kind = Level.Map.FindObject(p.On!)?.Kind;
                var z = -node.GlobalBasis.Z;
                var head = box.Size.X > box.Size.Z ? new Vector3(Mathf.Sign(z.X), 0, 0) : new Vector3(0, 0, Mathf.Sign(z.Z));
                at = new Vector3(centre.X, box.Position.Y + MattressHeight(kind), centre.Z) - head * 0.16f;   // clear of the headboard
                facing = -head;   // the clip lies on its back, feet the way it faced
                blanket = Wool(h);
            }
            else at = new Vector3(centre.X, box.Position.Y, centre.Z) + facing.Normalized() * 0.12f;
        }
        a.SetPose(state, at, facing);
        a.SetBlanket(blanket);
    }

    static readonly Color[] Wools = { new(0.45f, 0.68f, 0.68f), new(0.62f, 0.42f, 0.34f), new(0.55f, 0.58f, 0.42f), new(0.72f, 0.66f, 0.54f), new(0.42f, 0.48f, 0.60f) };
    static readonly Dictionary<int, Material> WoolCloth = new();
    static Material Wool(uint seed)
    {
        int i = (int)((seed >> 9) % (uint)Wools.Length);
        if (WoolCloth.TryGetValue(i, out var m)) return m;
        if (MaterialLibrary.Prop("canvas").Duplicate() is BaseMaterial3D cloth) { cloth.AlbedoColor = Wools[i]; cloth.CullMode = BaseMaterial3D.CullModeEnum.Disabled; m = cloth; }
        else m = new StandardMaterial3D { AlbedoColor = Wools[i], Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        return WoolCloth[i] = m;
    }

    static float MattressHeight(string? kind) => kind switch { "bedroll" => 0.1f, "cot" => 0.42f, _ => 0.55f };

    static Aabb BoxOf(Node3D root)
    {
        Aabb? all = null;
        foreach (var n in root.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Concat(root is MeshInstance3D self ? new[] { self } : Array.Empty<MeshInstance3D>()))
        {
            if (n.Mesh is null) continue;
            var b = n.GlobalTransform * n.GetAabb();
            all = all is { } sum ? sum.Merge(b) : b;
        }
        return all ?? new Aabb(root.GlobalPosition, Vector3.Zero);
    }

    public ActorView EnsureActor(string id, string name, string kind, GridPos pos, string attitude)
    {
        if (Actors.TryGetValue(id, out var existing)) return existing;
        var a = new ActorView { Name = "Actor_" + id.Replace(':', '_') };
        _actorRoot.AddChild(a);
        ulong seed = SeedOf(id);
        try { a.ConfigureKind(kind, seed, name); }
        catch (Exception e) { GD.Print($"[game] actor {id} kind '{kind}' failed ({e.Message}); using villager"); a.ConfigureKind("villager", seed, name); kind = "villager"; }
        a.SetCell(pos);
        a.Footstep += (p, move) =>
        {
            if (Level == null) return;
            var cell = Level.WorldToCell(p);
            string surface = Level.Map.InBounds(cell) ? Level.Map.Tiles[Level.Map.Index(cell)].Surface.ToString() : "stone";
            Audio.PlaySfx(EventSfxMap.Footstep(EventSfxMap.SurfaceOf(surface), EventSfxMap.GaitOf(move.ToString())), p, -6f);
        };
        Actors[id] = a;
        _actorKind[id] = kind;
        if (!id.StartsWith("folk:")) App.RequestPortrait(Adapters.PortraitKey(id), kind, seed, ActorLooks.Mood(attitude));
        return a;
    }

    public string KindOf(string id) => _actorKind.GetValueOrDefault(id, "");

    readonly Dictionary<string, PoseAt?> _posed = new();

    void SyncActors(SceneView v, bool snap)
    {
        var wanted = WantedActors(v).ToList();
        var ids = wanted.Select(w => w.Id).ToHashSet();
        foreach (var id in Actors.Keys.Where(k => !ids.Contains(k)).ToList())
        {
            Hud.World.RemoveNameplate(id);
            Grid.ClearRing(id);
            var gone = Actors[id];
            Actors.Remove(id); _actorConditions.Remove(id); _actorKind.Remove(id);
            if (_hoverActor == id) _hoverActor = null;
            if (Rig.FollowTarget == gone) Rig.FollowTarget = null;
            gone.QueueFree();
        }
        var leadPos = Leader?.Sheet.Pos ?? default;
        foreach (var w in wanted)
        {
            bool isNew = !Actors.ContainsKey(w.Id);
            var a = EnsureActor(w.Id, w.Name, w.Kind, w.Pos, w.Attitude);
            a.AtEase = !w.InCombat && w.Attitude != "hostile";
            if (!isNew && w.Member is not null && _actorKind[w.Id] != w.Kind && !a.IsMoving && !a.IsDead && (!w.InCombat || CreatureFactory.Has(w.Kind) || CreatureFactory.Has(_actorKind[w.Id]) || _actorKind[w.Id].Split('#')[0] == w.Kind.Split('#')[0]))
            {
                // somebody just joined: the same person, now dressed and armed for the road
                bool person = _actorKind[w.Id].Split('#')[0] != w.Kind.Split('#')[0];   // else only what they hold has changed
                _actorKind[w.Id] = w.Kind;
                _actorConditions.Remove(w.Id);
                try { a.ConfigureKind(w.Kind, SeedOf(w.Id), w.Name); }
                catch (Exception e) { GD.Print($"[game] actor {w.Id} could not change into '{w.Kind}': {e.Message}"); }
                if (person) App.RequestPortrait(Adapters.PortraitKey(w.Id), w.Kind, SeedOf(w.Id), ActorLooks.Mood(w.Attitude));
            }
            if (!a.IsMoving && a.Cell != w.Pos) a.SetCell(w.Pos);
            if (!a.IsMoving && (isNew || a.IsPosed != w.Pose is not null || _posed.GetValueOrDefault(w.Id) != w.Pose)) { ApplyPose(a, w); _posed[w.Id] = w.Pose; }
            if (w.Down && !a.IsDead) { if (snap || isNew) a.SetDeadImmediate(); else _ = a.Die(); }
            else if (!w.Down && a.IsDead) a.Revive();
            if (a.InCombat != w.InCombat) a.InCombat = w.InCombat;
            bool wounded = w.Band is "bloodied" or "near_death";
            if (a.Wounded != wounded) a.Wounded = wounded;
            if (isNew && w.Pose is null && w.Member is null && !w.Down && Level != null && w.Pos != leadPos) _ = a.FaceTowards(Level.CellToWorld(leadPos), 0.01f);
            var had = _actorConditions.TryGetValue(w.Id, out var set) ? set : _actorConditions[w.Id] = new HashSet<string>();
            var now = w.Conditions.Select(c => c.ToLowerInvariant()).Where(c => ActorConditions.Known.Contains(c)).ToHashSet();
            foreach (var c in now.Where(c => !had.Contains(c))) a.SetConditionVisual(c, true);
            foreach (var c in had.Where(c => !now.Contains(c)).ToList()) a.SetConditionVisual(c, false);
            _actorConditions[w.Id] = now;
            if (!a.IsDead && a.IsProne != w.Conditions.Contains("prone")) a.SetProne(!a.IsProne);   // somebody knocked out who comes round is still on the ground
            UpdateNameplate(w, a);
        }
        if (Leader is { } lead && Actors.TryGetValue(lead.Sheet.Id, out var la) && !_cameraHeld) Rig.FollowTarget = la;
    }

    static int BandIndex(string band) => band switch { "unhurt" => 4, "hurt" => 3, "bloodied" => 2, "near_death" => 1, "down" or "dead" => 0, _ => -1 };

    void UpdateNameplate(Wanted w, ActorView a)
    {
        if (w.Dead || (w.Down && w.Member is null)) { Hud.World.RemoveNameplate(w.Id); return; }
        if (w.Folk is not null && _hoverActor != w.Id) { Hud.World.RemoveNameplate(w.Id); return; }   // nobody in particular until looked at
        bool combat = View.Combat is not null;
        // In a fight only the combatants carry a plate (bystanders' names would crowd the initiative ribbon); hover still shows one.
        if (combat && !w.InCombat && w.Member is null && _hoverActor != w.Id) { Hud.World.RemoveNameplate(w.Id); return; }
        int band = combat || w.Band != "unhurt" ? BandIndex(w.Band) : -1;
        var conds = w.Conditions.Where(c => Icons.Has(c)).Take(4).ToList();
        bool selected = combat && View.Combat!.ActiveId == w.Id;
        var vm = new NameplateVm(w.Id, w.Name, "", w.Attitude, band, selected, _hoverActor == w.Id, conds);
        Hud.World.UpsertNameplate(vm, a.GlobalPosition + new Vector3(0, a.TopHeight + 0.35f, 0));
        Hud.World.FollowNameplate(w.Id, a, new Vector3(0, a.TopHeight + 0.35f, 0));
    }

    public Vector3 ActorPos(string? id, Vector3 fallback = default) => id != null && Actors.TryGetValue(id, out var a) ? a.GlobalPosition : fallback;

    // ── HUD models ─────────────────────────────────────────────────────────────────────────────────────────

    string _composerKey = "";

    void RefreshPartyBar()
    {
        string? active = View.Combat?.ActiveId;
        Hud.Party.SetModel(Adapters.PartyBar(Packs, View, _selectedMember ?? View.PlayerId, active));
    }

    void RefreshComposer(bool force = false)
    {
        var me = Player;
        if (me is null) return;
        var list = new List<AddresseeVm> { new("dm", Loc.Language == "es" ? "Dungeon Master" : "Dungeon Master", "dm") };
        foreach (var c in View.Creatures.Where(c => c.HpBand is not ("dead" or "down") && c.Attitude != "hostile"))
            list.Add(new AddresseeVm(c.Id, c.Name, "npc", Adapters.PortraitKey(c.Id)));
        foreach (var p in View.Party.Where(p => !p.IsPlayer)) list.Add(new AddresseeVm(p.Sheet.Id, p.Sheet.Name, "party", Adapters.PortraitKey(p.Sheet.Id)));
        string key = string.Join(",", list.Select(a => a.Id));
        if (!force && key == _composerKey) return;
        _composerKey = key;
        string current = Hud.Composer.AddresseeId;
        if (!list.Any(a => a.Id == current)) current = View.ConversationWith is { } cw && list.Any(a => a.Id == cw) ? cw : "dm";
        Hud.Composer.SetModel(new ComposerVm(new SpeakerVm(me.Sheet.Id, me.Sheet.Name, Adapters.PortraitKey(me.Sheet.Id)), list, current));
    }

    void RefreshMinimap()
    {
        if (Level == null || View.Width == 0) return;
        var foot = new List<float>();
        var cam = Rig.Camera;
        var size = GetViewport().GetVisibleRect().Size;
        var plane = new Plane(Vector3.Up, Rig.Pivot.Y);
        foreach (var corner in new[] { new Vector2(0, 0), new Vector2(size.X, 0), new Vector2(size.X, size.Y), new Vector2(0, size.Y) })
        {
            var hit = plane.IntersectsRay(cam.ProjectRayOrigin(corner), cam.ProjectRayNormal(corner));
            if (hit is not { } h) { foot.Clear(); break; }
            foot.Add(h.X / LevelView.Cell); foot.Add(h.Z / LevelView.Cell);
        }
        Hud.Minimap.SetModel(ClientMap.Minimap(View, foot));
    }

    void RefreshHud()
    {
        bool night = View.Ambience.TimeOfDay is "night" or "dusk";
        Hud.Dock.SetWhereWhen(View.LocationName, Adapters.When(View.WorldMinutes), night);
        RefreshPartyBar();
        RefreshComposer();
        RefreshMinimap();
        bool combat = View.Combat is not null;
        if ((Hud.Mode == HudMode.Combat) != combat) Hud.Mode = combat ? HudMode.Combat : HudMode.Exploration;
        RefreshCombatUi();
        UpdateMusic();
        float low = 0f;
        if (Player is { } p && p.Sheet.MaxHp > 0 && p.Sheet.Hp > 0) low = Mathf.Clamp(1f - p.Sheet.Hp / (p.Sheet.MaxHp * 0.4f), 0f, 1f);
        Audio.SetLowHealth(combat ? low : 0f);
    }

    string _musicMood = "";

    void UpdateMusic()
    {
        string mood;
        if (View.Ended is not null) mood = "victory";
        else if (View.Combat is not null) mood = "combat";
        else mood = (View.LocationKind, View.Ambience.Mood) switch
        {
            ("tavern" or "inn", _) => "tavern",
            ("village" or "town" or "camp" or "market", "eerie" or "oppressive") => "mystery",
            ("village" or "town" or "camp" or "market", _) => "town",
            ("temple" or "shrine", _) => "sacred",
            (_, "eerie") => "mystery",
            (_, "oppressive" or "desolate") => "explore_tense",
            ("dungeon" or "crypt" or "cave" or "mine" or "ruin" or "sewer", _) => "explore_tense",
            _ => "explore_calm",
        };
        if (mood == _musicMood) return;
        _musicMood = mood;
        Audio.SetMusicMood(mood, View.Combat is not null ? 0.7f : 0.4f);
    }

    public override void _Process(double delta)
    {
        if (!_ready || Level == null) return;
        if (Leader is { } lead && Actors.TryGetValue(lead.Sheet.Id, out var la))
        {
            Level.Focus = la.GlobalPosition;
            Level.Watched.Clear();
            foreach (var (_, other) in Actors)
                if (other != la && other.GlobalPosition.DistanceSquaredTo(la.GlobalPosition) < 15f * 15f) Level.Watched.Add(other.GlobalPosition);
            if (_partyLight != null) _partyLight.Position = la.GlobalPosition + new Vector3(0, 3.1f, 0);   // well clear of the head, or hood and face burn out
            var cell = Level.WorldToCell(la.GlobalPosition);
            if (cell != _lastLeaderCell) { _lastLeaderCell = cell; Level.RevealInteriorAt(cell); }
        }
        // The stakes card and the die own the right edge while they are up: the minimap steps aside.
        if (Hud.Minimap.Visible == Hud.Dice.IsOpen) Hud.Minimap.Visible = !Hud.Dice.IsOpen;
        if (Level != null) Level.OcclusionRadius = InCombat ? 0.42f : 0.33f;
        FadeOccluders((float)delta);
        // Speech bubbles keep clear of the HUD.
        SpeechBubble.Insets = new Vector4(8, InCombat ? 118 : 56, 8, InCombat ? 220 : 150);
        SpeechBubble.Avoid.Clear();
        if (Hud.Minimap.Visible) SpeechBubble.Avoid.Add(Hud.Minimap.GetGlobalRect().Grow(6));
        if (Hud.Narration.Visible) SpeechBubble.Avoid.Add(Hud.Narration.GetGlobalRect());
        SpeechBubble.Avoid.Add(Hud.Dock.GetGlobalRect().Grow(4));
        // Nameplates and bubbles step back for a full screen (death, ending, level-up) and soften under the scene caption.
        Hud.World.Visible = App.CurrentScreen == null;
        float worldAlpha = 1f - 0.75f * Hud.Caption.Modulate.A;
        if (Mathf.Abs(Hud.World.Modulate.A - worldAlpha) > 0.01f) Hud.World.Modulate = Hud.World.Modulate with { A = worldAlpha };
        // The rig polls WASD/QE/Space directly: typing in the composer (or any field) must not drive the camera.
        Rig.InputEnabled = GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit) && Hud.Panel == null && App.CurrentScreen == null;
        if ((Hud.Panel != null || App.CurrentScreen != null) && (_hoverActor != null || _hoverObject != null || _hoverExit != null || _hoverCell != null)) ClearHover();
        _minimapTimer += delta;
        if (_minimapTimer > 0.3) { _minimapTimer = 0; RefreshMinimap(); }
    }
}
