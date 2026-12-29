using System;
using System.Collections.Generic;
using System.Linq;
using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Gen;
using Dm.Core.World.Spatial;
using Godot;
using DmGame.Render;

namespace DmGame.World.Lab;

/// <summary>
/// Level lab: generates a location with the engine's MapGenerator and renders it. Driven by environment variables
/// so it can be scripted (gallery, performance runs) or run by hand:
///   DM_LAB_SHOT     preset name (see <see cref="Shots"/>), or build your own with:
///   DM_LAB_KIND / DM_LAB_THEME / DM_LAB_SIZE / DM_LAB_FEATURES (comma list) / DM_LAB_ZONES (comma list of purposes)
///   DM_LAB_SEED     integer seed
///   DM_LAB_TIME     dawn|day|dusk|night      DM_LAB_WEATHER clear|overcast|rain|storm|fog|snow      DM_LAB_MOOD
///   DM_LAB_QUALITY  high|medium|low
///   DM_LAB_CAM      tactical|cinematic, or "yaw,distance,pitch[,fov]"
///   DM_LAB_FOCUS    "object:&lt;kind&gt;[:n]", "zone:&lt;kind&gt;", "cell:x,y", "water", or "centre"; DM_LAB_OFFSET "dx,dz" metres
///   DM_LAB_TONEMAP  aces|agx
///   DM_LAB_FOG      1 = fog-of-war demo around the focus      DM_LAB_OVERLAY 1 = grid overlay demo
///   DM_LAB_PROPS    1 = prop sheet (every object kind on a floor) ; DM_LAB_PROPS_FROM / _COUNT to page
///   DM_LAB_BENCH    1 = measure frame time for each quality preset and print "BENCH ..." lines
///   DM_LAB_BIBLE    adventure json (e.g. docs/showcase/adventure-wow-001.json) + DM_LAB_LOC location id or index:
///                   renders that location's real spec; DM_LAB_SEASON winter|none overrides the season guessed from the text
///   DM_SCREENSHOT   path: save a PNG after warm-up and quit
/// Keys when run by hand: 1/2/3 quality, T time of day, R weather, F fog of war, G overlay, C cutaway, N new seed.
/// </summary>
public partial class LevelLab : Node3D
{
    public sealed record Shot(string Kind, string Theme, string Size, string Time, string Weather, string Mood, string[] Features, string[] Zones, int Seed,
        string Focus, string Tactical, string Cinematic, string Offset = "0,0", string CineOffset = "0,0");

    public static readonly Dictionary<string, Shot> Shots = new()
    {
        ["dungeon"] = new("dungeon", "stone_dungeon", "medium", "night", "clear", "oppressive", new[] { "water_channel", "pillars" }, new[] { "entrance", "hall+brazier+brazier+torch_wall+torch_wall+torch_wall+statue", "storage", "guard_post", "shrine" }, 4, "zone:hall", "20,30,56", "35,13,24,42"),
        ["crypt"] = new("crypt", "bone_crypt", "medium", "night", "clear", "eerie", new[] { "bones" }, new[] { "entrance", "crypt+sarcophagus+sarcophagus+glow_crystal+glow_crystal+magic_circle+candles+candelabra", "crypt", "shrine", "boss_chamber" }, 8, "zone:crypt", "15,24,56", "-30,11,22,42"),
        ["cave"] = new("cave", "fungal_cave", "medium", "night", "clear", "eerie", new[] { "pools", "mushrooms", "crystals" }, new[] { "entrance", "cavern+glow_mushrooms+glow_mushrooms+glow_crystal", "pool+glow_mushrooms+glow_mushrooms+glow_crystal+giant_mushroom", "lair" }, 5, "water", "10,30,56", "40,13,22,42"),
        ["forest"] = new("forest", "wild_forest", "medium", "dusk", "clear", "warm", new[] { "river", "bridge", "wildflowers" }, new[] { "clearing", "camp" }, 3, "object:bridge", "25,34,54", "-25,17,20,40"),
        ["swamp"] = new("swamp", "mire", "medium", "dusk", "fog", "eerie", new[] { "pools", "fog_bank", "fallen_trees" }, new[] { "clearing", "pool", "shrine" }, 9, "zone:pool", "20,32,54", "-40,14,17,40"),
        ["village_day"] = new("village", "timber_village", "medium", "day", "clear", "festive", new[] { "well", "market_stalls", "fences" }, new[] { "well_square", "market", "tavern_common_room", "smithy", "house", "house", "shrine" }, 4, "zone:well_square", "20,36,54", "50,16,17,40"),
        ["village_night"] = new("village", "timber_village", "medium", "night", "clear", "neutral", new[] { "well", "market_stalls", "fences" }, new[] { "well_square", "market", "tavern_common_room", "smithy", "house", "house", "shrine" }, 4, "zone:well_square", "20,36,54", "50,16,17,40"),
        ["tavern"] = new("tavern", "rowdy_tavern", "medium", "night", "clear", "warm", Array.Empty<string>(), new[] { "tavern_common_room+long_table+bench+bench+rug+keg+candles+trophy_mount", "kitchen", "storage", "bedroom", "bedroom" }, 2, "zone:tavern_common_room", "25,23,54", "40,12.5,25,42"),
        ["ruins"] = new("ruin", "overgrown_ruin", "medium", "day", "rain", "desolate", new[] { "overgrown", "pillars", "statues", "rubble" }, new[] { "entrance", "ruined_room", "hall", "shrine", "ruined_room" }, 6, "zone:hall", "25,34,54", "135,16,18,40"),
        ["temple"] = new("temple", "marble_temple", "medium", "day", "clear", "sacred", new[] { "pillars", "statues" }, new[] { "entrance", "hall", "shrine", "study", "ritual_chamber" }, 8, "zone:shrine", "15,30,56", "30,13,24,42"),
        ["mine"] = new("mine", "timber_mine", "medium", "night", "clear", "oppressive", new[] { "rubble" }, new[] { "entrance", "mine_face", "storage", "cavern" }, 12, "zone:mine_face", "15,28,56", "30,13,24,42"),
        ["camp"] = new("camp", "bandit_camp", "medium", "night", "clear", "warm", new[] { "campfire", "palisade" }, new[] { "camp", "clearing" }, 13, "object:campfire", "20,30,54", "40,13,18,42"),
        ["manor"] = new("manor", "noble_interior", "medium", "night", "clear", "warm", Array.Empty<string>(), new[] { "hall", "dining_room", "kitchen", "study", "library", "bedroom" }, 14, "zone:library", "15,26,56", "30,12,24,42"),
        ["snow"] = new("road", "mountain_pass", "medium", "day", "snow", "desolate", new[] { "boulders", "cliff" }, new[] { "clearing" }, 15, "centre", "20,34,54", "40,15,18,40"),
    };

    private LevelView? _level;
    private EnvironmentDirector _env = null!;
    private CameraRig _rig = null!;
    private FogOfWar _fog = null!;
    private GridOverlay _overlay = null!;
    private LocationMap _map = null!;
    private QualityPreset _quality = QualityPreset.High;
    private Shot _shot = null!;
    private int _seed;
    private Vector3 _focus;
    private GridPos _focusCell;
    private Label _hud = null!;
    private bool _fogOn, _overlayOn;
    private OmniLight3D? _partyLight;

    private static string Env(string key, string fallback = "") { var v = OS.GetEnvironment(key); return string.IsNullOrEmpty(v) ? fallback : v; }

    public override void _Ready()
    {
        string shotName = Env("DM_LAB_SHOT", "dungeon");
        var s = Shots.TryGetValue(shotName, out var preset) ? preset : Shots["dungeon"];
        string[] List(string key, string[] fallback) { var v = Env(key); return v == "" ? fallback : v == "none" ? Array.Empty<string>() : v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); }
        _shot = s with
        {
            Kind = Env("DM_LAB_KIND", s.Kind), Theme = Env("DM_LAB_THEME", Env("DM_LAB_KIND") != "" ? "" : s.Theme), Size = Env("DM_LAB_SIZE", s.Size),
            Time = Env("DM_LAB_TIME", s.Time), Weather = Env("DM_LAB_WEATHER", s.Weather), Mood = Env("DM_LAB_MOOD", s.Mood),
            Features = List("DM_LAB_FEATURES", Env("DM_LAB_KIND") != "" ? Array.Empty<string>() : s.Features), Zones = List("DM_LAB_ZONES", Env("DM_LAB_KIND") != "" ? Array.Empty<string>() : s.Zones),
            Focus = Env("DM_LAB_FOCUS", s.Focus), Offset = Env("DM_LAB_OFFSET", s.Offset),
        };
        _seed = int.TryParse(Env("DM_LAB_SEED"), out var sd) ? sd : _shot.Seed;
        _quality = QualityPreset.ByName(Env("DM_LAB_QUALITY", "high"));

        if (int.TryParse(Env("DM_LAB_SCAN"), out var scanN)) { Scan(scanN); GetTree().Quit(); return; }
        _env = new EnvironmentDirector();
        if (Env("DM_LAB_TONEMAP") == "agx") _env.ToneMapper = Godot.Environment.ToneMapper.Agx;
        AddChild(_env);
        _rig = new CameraRig { EdgePan = false };
        AddChild(_rig);
        _fog = new FogOfWar { Visible = false };
        AddChild(_fog);
        _overlay = new GridOverlay();
        AddChild(_overlay);
        var layer = new CanvasLayer(); AddChild(layer);
        _hud = new Label { Position = new Vector2(12, 8), Modulate = new Color(1, 1, 1, 0.8f) };
        _hud.AddThemeFontSizeOverride("font_size", 13);
        layer.AddChild(_hud);

        Rebuild();

        string shot = Env("DM_SCREENSHOT");
        bool bench = Env("DM_LAB_BENCH") == "1";
        if (shot != "" || bench) { _hud.Visible = false; _rig.InputEnabled = false; RunScripted(shot, bench); }
    }

    /// <summary>
    /// DM_LAB_BIBLE=&lt;adventure json&gt; + DM_LAB_LOC=&lt;location id or index&gt;: the location spec exactly as the story wrote it,
    /// generated with the real MapGenerator. The season comes from DM_LAB_SEASON, else from the bible's text.
    /// </summary>
    private LocationSpec? BibleSpec()
    {
        string path = Env("DM_LAB_BIBLE");
        if (path == "") return null;
        if (!System.IO.Path.IsPathRooted(path)) path = System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", path);
        var bible = Dm.Core.Common.Json.Deserialize<Dm.Core.Story.Bible.AdventureBible>(System.IO.File.ReadAllText(path));
        string loc = Env("DM_LAB_LOC", "0");
        var entry = int.TryParse(loc, out var li) ? bible.Locations[Math.Clamp(li, 0, bible.Locations.Count - 1)]
            : bible.Locations.FirstOrDefault(l => l.Spec.Id == loc || l.Spec.Id == "loc:" + loc) ?? bible.Locations[0];
        if (Env("DM_LAB_SEASON") == "")
            _season = bible.Season.Length > 0 ? bible.Season : ThemeKit.SeasonFromText(new[] { Dm.Core.Common.Json.Serialize(bible.Premise) }.Concat(bible.Locations.Select(l => l.Spec.Description)).ToArray());
        return entry.Spec;
    }

    private string _season = "";

    private LocationMap MakeMap()
    {
        if (Env("DM_LAB_PROPS") == "1") return PropSheet();
        _season = Env("DM_LAB_SEASON") is "none" ? "" : Env("DM_LAB_SEASON");
        if (Env("DM_LAB_MAP") != "")
        {
            // A map dumped by a running game (DM_VIEW_DUMP=<dir> writes one JSON per level built): the exact level the player saw.
            var loaded = Dm.Core.Common.Json.Deserialize<LocationMap>(System.IO.File.ReadAllText(Env("DM_LAB_MAP")))!;
            Array.Fill(loaded.Explored, false);
            if (Env("DM_LAB_ASCII") == "1") GD.Print(MapAscii.Render(loaded, null, true, false, true));
            return loaded;
        }
        if (BibleSpec() is { } bs)
        {
            var bmap = MapGenerator.Generate(bs, new Rng((ulong)_seed), WorldCatalog.LoadDefault(), out var brep);
            foreach (var w in brep.Warnings.Take(8)) GD.Print("gen: " + w);
            if (Env("DM_LAB_ASCII") == "1")
            {
                GD.Print(MapAscii.Render(bmap, null, true, false, true));
                foreach (var z in bmap.Zones) GD.Print($"zone {z.Kind} {z.X},{z.Y} {z.W}x{z.H}");
                foreach (var sp in bmap.Spawns) GD.Print($"spawn {sp.Tag} at {sp.Pos.X},{sp.Pos.Y}");
                foreach (var e in bmap.Exits) GD.Print($"exit {e.Kind} {e.Id} at {string.Join(" ", e.Cells.Select(c => c.X + "," + c.Y))}");
                foreach (var o in bmap.Objects) GD.Print($"object {o.Kind} at {o.Pos.X},{o.Pos.Y} {o.W}x{o.H} rot {o.Rot}");
            }
            return bmap;
        }
        var spec = new LocationSpec
        {
            Id = "lab", Name = "Lab " + _shot.Kind, Kind = _shot.Kind, Theme = _shot.Theme == "" ? null : _shot.Theme, Size = _shot.Size,
            TimeOfDay = _shot.Time, Weather = _shot.Weather, Mood = _shot.Mood, Features = _shot.Features.ToList(),
        };
        int i = 0;
        foreach (var zs in _shot.Zones)
        {
            // "purpose" or "purpose+prop+prop" (extra props for that zone)
            var bits = zs.Split('+'); string z = bits[0];
            spec.Zones.Add(new ZoneSpec { Id = $"z{i++}_{z}", Kind = z, Size = z is "hall" or "well_square" or "cavern" or "pool" ? "large" : "medium", Props = bits.Skip(1).ToList() });
        }
        var map = MapGenerator.Generate(spec, new Rng((ulong)_seed), WorldCatalog.LoadDefault(), out var report);
        foreach (var w in report.Warnings.Take(8)) GD.Print("gen: " + w);
        if (Env("DM_LAB_ASCII") == "1")
        {
            GD.Print(MapAscii.Render(map, null, true, false, true));
            foreach (var o in map.Objects)
            {
                var t = map.Tiles[map.Index(o.Pos)];
                if (t.Kind != TileKind.Floor || Env("DM_LAB_OBJECTS") == "1") GD.Print($"object {o.Kind} at {o.Pos.X},{o.Pos.Y} {o.W}x{o.H} rot {o.Rot} on {t.Kind}/{t.Surface} tags [{string.Join(",", o.Tags)}]");
            }
        }
        return map;
    }

    /// <summary>DM_LAB_SCAN=n: prints, for seeds 1..n, what each zone of the generated map contains (to pick gallery seeds).</summary>
    private void Scan(int n)
    {
        for (int seed = 1; seed <= n; seed++)
        {
            _seed = seed;
            var map = MakeMap();
            var parts = new List<string>();
            foreach (var z in map.Zones)
            {
                int water = 0; var kinds = new Dictionary<string, int>();
                for (int y = z.Y; y < z.Y + z.H; y++)
                    for (int x = z.X; x < z.X + z.W; x++)
                        if (map.InBounds(new GridPos(x, y)) && map.Tiles[y * map.Width + x].Kind is TileKind.ShallowWater or TileKind.DeepWater) water++;
                foreach (var o in map.Objects)
                    if (o.Pos.X >= z.X && o.Pos.X < z.X + z.W && o.Pos.Y >= z.Y && o.Pos.Y < z.Y + z.H) kinds[o.Kind] = kinds.GetValueOrDefault(o.Kind) + 1;
                parts.Add($"{z.Kind}[{z.W}x{z.H} water={water} {string.Join(" ", kinds.OrderBy(k => k.Key).Select(k => k.Key + (k.Value > 1 ? "x" + k.Value : "")))}]");
            }
            GD.Print($"SCAN seed={seed} {map.Width}x{map.Height} :: {string.Join(" | ", parts)}");
        }
    }

    /// <summary>A flat room showing object kinds side by side, to check every mapping.</summary>
    private LocationMap PropSheet()
    {
        var cat = WorldCatalog.LoadDefault();
        var kinds = ThemeKit.Load("stone_dungeon").Objects.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        int from = int.TryParse(Env("DM_LAB_PROPS_FROM"), out var f) ? f : 0, count = int.TryParse(Env("DM_LAB_PROPS_COUNT"), out var c) ? c : 40;
        kinds = kinds.Skip(from).Take(count).ToList();
        int cols = 10, pitch = 4, rows = (kinds.Count + cols - 1) / cols;
        bool outdoor = Env("DM_LAB_THEME") is "wild_forest" or "timber_village" or "swamp" or "ruin";
        var map = new LocationMap("props", cols * pitch + 3, rows * pitch + 3) { Kind = outdoor ? "forest" : "dungeon", Theme = Env("DM_LAB_THEME", "stone_dungeon"), CosmeticSeed = 99 };
        map.Ambience = new Ambience { Outdoors = outdoor, TimeOfDay = _shot.Time == "night" ? "day" : _shot.Time, BaseLight = "bright", Mood = "neutral" };
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                bool edge = x == 0 || y == 0 || x == map.Width - 1 || y == map.Height - 1;
                // a wall stub north of every prop so wall-mounted kinds have something to hang on
                bool stub = !edge && (y - 1) % pitch == 0 && (x - 1) % pitch == 1 && !outdoor;
                map.Tiles[y * map.Width + x] = new Tile { Kind = edge && !outdoor || stub ? TileKind.Wall : TileKind.Floor, Surface = outdoor ? Surface.Grass : Surface.Flagstone, Zone = -1, Variant = (byte)((x * 7 + y * 13) & 255) };
            }
        for (int i = 0; i < kinds.Count; i++)
        {
            int gx = 2 + (i % cols) * pitch, gy = 2 + (i / cols) * pitch;
            var def = cat.ObjectKinds.TryGetValue(kinds[i], out var d) ? d : null;
            int w = def?.W ?? 1, h = def?.H ?? 1;
            var o = new MapObject { Id = "p" + i, Kind = kinds[i], Name = kinds[i], Pos = new GridPos(gx, gy), W = w, H = h, Rot = 0, LightRadius = def?.LightRadius ?? 0, LightColor = def?.LightColor };
            if (def != null) o.Tags.AddRange(def.Tags);
            map.Objects.Add(o);
            GD.Print($"prop {i % cols},{i / cols}: {kinds[i]}");
        }
        return map;
    }

    private void Rebuild()
    {
        _level?.QueueFree();
        _map = MakeMap();
        GD.Print($"LevelLab: generated ambience time={_map.Ambience.TimeOfDay} weather={_map.Ambience.Weather} mood={_map.Ambience.Mood} light={_map.Ambience.BaseLight} outdoors={_map.Ambience.Outdoors} fog={_map.Ambience.Fog}");
        if (Env("DM_LAB_TIME") != "") _map.Ambience.TimeOfDay = _shot.Time;
        var theme = ThemeKit.ForMap(_map, _season);
        ulong t0 = Time.GetTicksMsec();
        _level = LevelBuilder.Build(_map, theme, _quality);
        AddChild(_level);
        GD.Print($"LevelLab: {_map.Kind}/{_map.Theme} {_map.Width}x{_map.Height} seed {_seed} -> theme '{theme.Id}', {_map.Objects.Count} objects, built in {Time.GetTicksMsec() - t0} ms");
        _env.Apply(_map.Ambience, _quality, theme);
        _level.SyncReflectionEnvironment(_env.Env);
        ApplyDebug();

        if (Env("DM_LAB_ADDTEST") == "1")
        {
            // Incremental object test: take every object out, put each back with AddObject, and time it.
            var ids = _map.Objects.Where(o => _level.HasObject(o.Id)).ToList();
            foreach (var o in ids) _level.RemoveObject(o.Id);
            double worst = 0, total = 0; string worstKind = "";
            foreach (var o in ids)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                _level.AddObject(o);
                double ms = sw.Elapsed.TotalMilliseconds; total += ms;
                if (ms > worst) { worst = ms; worstKind = o.Kind; }
            }
            int back = ids.Count(o => _level.HasObject(o.Id));
            GD.Print($"LevelLab: addtest re-added {back}/{ids.Count} objects, mean {total / Math.Max(1, ids.Count):0.00} ms, worst {worst:0.00} ms ({worstKind}), lights {_level.LightCount}");
        }

        _focus = ResolveFocus(_shot.Focus);
        var off = ParseFloats(_shot.Offset);
        if (off.Length >= 2) _focus += new Vector3(off[0], 0, off[1]);
        _focusCell = _level.WorldToCell(_focus);
        _level.Focus = _focus;
        _rig.Bounds = _level.MapRect.Grow(6f);
        _rig.HeightAt = p => _level.HeightAt(p);
        ApplyCamera(Env("DM_LAB_CAM", "tactical"));
        _level.SetAllBuildingsOpen(Env("DM_LAB_ROOFS") == "off");
        if (Env("DM_LAB_REVEAL") == "1") _level.RevealInteriorAt(_focusCell);
        // A carried torch at the focus, as the party would have in a dark place (DM_LAB_PARTYLIGHT=0 to disable).
        _partyLight?.QueueFree(); _partyLight = null;
        if (!_map.Ambience.Outdoors && _map.Ambience.BaseLight == "dark" && Env("DM_LAB_PARTYLIGHT", "1") != "0")
        {
            _partyLight = new OmniLight3D
            {
                Name = "PartyLight", LightColor = new Color(1f, 0.8f, 0.58f), LightEnergy = 1.3f, OmniRange = 13f, OmniAttenuation = 1.2f,
                ShadowEnabled = true, ShadowBlur = 2f, LightSize = 0.15f, LightSpecular = 0f, LightVolumetricFogEnergy = 0.25f,
                Position = _level.CellToWorld(NearestWalkable(_level.WorldToCell(_focus))) + new Vector3(0, 2.1f, 0),
            };
            AddChild(_partyLight);
        }
        _fog.Setup(_level);
        _overlay.Setup(_level);
        _fogOn = Env("DM_LAB_FOG") == "1"; _overlayOn = Env("DM_LAB_OVERLAY") == "1";
        ApplyFog(); ApplyOverlay();
        UpdateHud();
    }

    /// <summary>DM_LAB_DEBUG: comma list of switches used while diagnosing rendering problems.</summary>
    private void ApplyDebug()
    {
        var flags = Env("DM_LAB_DEBUG").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var e = _env.Env;
        foreach (var f in flags)
            switch (f)
            {
                case "noadjust": e.AdjustmentEnabled = false; break;
                case "novol": e.VolumetricFogEnabled = false; break;
                case "nofog": e.FogEnabled = false; e.VolumetricFogEnabled = false; break;
                case "noglow": e.GlowEnabled = false; break;
                case "noao": e.SsaoEnabled = false; e.SsilEnabled = false; break;
                case "nossr": e.SsrEnabled = false; break;
                case "bright": e.AmbientLightSource = Godot.Environment.AmbientSource.Color; e.AmbientLightColor = Colors.White; e.AmbientLightEnergy = 1.5f; break;
                case "linear": e.TonemapMode = Godot.Environment.ToneMapper.Linear; break;
                case "noshadow": _env.Sun.ShadowEnabled = false; break;
                case "sun3": _env.Sun.LightEnergy = 3f; break;
                case "nocut": _level!.Cutaway = false; break;
                case "overdraw": GetViewport().DebugDraw = Viewport.DebugDrawEnum.Overdraw; break;
                case "unshaded": GetViewport().DebugDraw = Viewport.DebugDrawEnum.Unshaded; break;
                case "normals": GetViewport().DebugDraw = Viewport.DebugDrawEnum.NormalBuffer; break;
                case "wire": GetViewport().DebugDraw = Viewport.DebugDrawEnum.Wireframe; break;
            }
    }

    private void ApplyCamera(string cam)
    {
        string spec = cam switch { "tactical" => _shot.Tactical, "cinematic" => _shot.Cinematic, _ => cam };
        var v = ParseFloats(spec);
        if (v.Length >= 3)
        {
            _rig.OverrideDistance = v[1]; _rig.OverridePitch = v[2]; _rig.OverrideFov = v.Length > 3 ? v[3] : 36f;
            var focus = _focus;
            if (cam == "cinematic") { var o = ParseFloats(_shot.CineOffset); if (o.Length >= 2) focus += new Vector3(o[0], 0, o[1]); }
            _rig.Snap(focus, v[0]);
        }
        else _rig.Snap(_focus, 20f, 0.6f);
    }

    private static float[] ParseFloats(string s)
        => s.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => float.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : float.NaN).Where(f => !float.IsNaN(f)).ToArray();

    private Vector3 ResolveFocus(string focus)
    {
        var lv = _level!;
        Vector3 Centre() => new(_map.Width * LevelView.Cell * 0.5f, 0, _map.Height * LevelView.Cell * 0.5f);
        var parts = focus.Split(':');
        switch (parts[0])
        {
            case "object":
            {
                var list = _map.Objects.Where(o => o.Kind == parts[1]).ToList();
                if (list.Count == 0) { GD.Print($"LevelLab: focus object '{parts[1]}' not found"); break; }
                int n = parts.Length > 2 && int.TryParse(parts[2], out var k) ? k : 0;
                var o = list[Math.Clamp(n, 0, list.Count - 1)];
                bool swap = (o.Rot & 1) == 1;
                return new Vector3((o.Pos.X + (swap ? o.H : o.W) * 0.5f) * LevelView.Cell, 0, (o.Pos.Y + (swap ? o.W : o.H) * 0.5f) * LevelView.Cell);
            }
            case "zone":
            {
                var z = _map.Zones.Where(zz => zz.Kind == parts[1]).OrderByDescending(zz => zz.W * zz.H).FirstOrDefault();
                if (z == null) { GD.Print($"LevelLab: focus zone '{parts[1]}' not found; zones: {string.Join(",", _map.Zones.Select(q => q.Kind))}"); break; }
                return new Vector3((z.X + z.W * 0.5f) * LevelView.Cell, 0, (z.Y + z.H * 0.5f) * LevelView.Cell);
            }
            case "cell":
            {
                var v = ParseFloats(parts[1]);
                if (v.Length >= 2) return new Vector3((v[0] + 0.5f) * LevelView.Cell, 0, (v[1] + 0.5f) * LevelView.Cell);
                break;
            }
            case "water":
            {
                // centroid of the largest connected water body
                var seen = new HashSet<GridPos>(); List<GridPos> best = new();
                for (int y = 0; y < _map.Height; y++)
                    for (int x = 0; x < _map.Width; x++)
                    {
                        var p = new GridPos(x, y);
                        if (!lv.IsWaterCell(p) || !seen.Add(p)) continue;
                        var comp = new List<GridPos>(); var q = new Queue<GridPos>(); q.Enqueue(p);
                        while (q.Count > 0)
                        {
                            var c = q.Dequeue(); comp.Add(c);
                            foreach (var d in GridPos.Orthogonal) { var nb = new GridPos(c.X + d.X, c.Y + d.Y); if (lv.IsWaterCell(nb) && seen.Add(nb)) q.Enqueue(nb); }
                        }
                        if (comp.Count > best.Count) best = comp;
                    }
                if (best.Count > 0) return new Vector3(((float)best.Average(c => c.X) + 0.5f) * LevelView.Cell, 0, ((float)best.Average(c => c.Y) + 0.5f) * LevelView.Cell);
                break;
            }
        }
        return Centre();
    }

    private GridPos NearestWalkable(GridPos from)
    {
        GridPos best = from; int bestD = int.MaxValue;
        for (int y = 0; y < _map.Height; y++)
            for (int x = 0; x < _map.Width; x++)
            {
                var t = _map.Tiles[y * _map.Width + x];
                if (t.Kind != TileKind.Floor) continue;
                var p = new GridPos(x, y);
                if (_map.Objects.Any(o => o.BlocksMove && o.Cells().Contains(p))) continue;
                int d = (x - from.X) * (x - from.X) + (y - from.Y) * (y - from.Y);
                if (d < bestD) { bestD = d; best = p; }
            }
        return best;
    }

    private void ApplyFog()
    {
        _fog.Visible = _fogOn;
        if (!_fogOn) return;
        var origin = NearestWalkable(_focusCell);
        var vis = Sight.FieldOfView(_map, origin, 45);
        _fog.Update(null, vis);
        if (Env("DM_SCREENSHOT") != "") _fog.SnapNow();
    }

    private void ApplyOverlay()
    {
        _overlay.ClearAll();
        if (!_overlayOn) return;
        var origin = NearestWalkable(_focusCell);
        var reach = Pathfinder.ReachableCells(_map, origin, 30);
        _overlay.ShowReachable(reach.Keys);
        var far = reach.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key.X * 31 + kv.Key.Y).Select(kv => kv.Key).FirstOrDefault();
        var path = Pathfinder.FindPath(_map, origin, far);
        if (path.Found) _overlay.ShowPath(path.Cells.ToList());
        _overlay.SetRing("sel", null, _level!.CellToWorld(origin), 0.85f, GridOverlay.AllyColor);
        var target = reach.Keys.OrderBy(k => Math.Abs(k.X - origin.X - 3) + Math.Abs(k.Y - origin.Y + 2)).First();
        _overlay.ShowTargetArea(AreaTemplates.Sphere(_map, target, 10));
        _overlay.SetHoverCell(far);
        var obj = _map.Objects.Where(o => o.BlocksMove).OrderBy(o => Math.Abs(o.Pos.X - origin.X) + Math.Abs(o.Pos.Y - origin.Y)).FirstOrDefault();
        if (obj != null) _overlay.SetHighlight(_level.ObjectNode(obj.Id), true);
    }

    private void UpdateHud()
    {
        _hud.Text = $"{_map.Kind} / {_map.Theme}  seed {_seed}  {_map.Ambience.TimeOfDay} {_map.Ambience.Weather} {_map.Ambience.Mood}  quality {_quality.Name}  " +
                    $"{Engine.GetFramesPerSecond():0} fps\n1/2/3 quality  T time  R weather  F fog of war  G overlay  C cutaway  N new seed  WASD pan  Q/E rotate  wheel zoom";
    }

    private double _hudTimer;
    public override void _Process(double delta)
    {
        _hudTimer += delta;
        if (_hudTimer > 0.5) { _hudTimer = 0; if (_hud.Visible) UpdateHud(); }
        if (_level != null && _rig.InputEnabled) _level.Focus = _rig.Pivot;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k || !_rig.InputEnabled) return;
        string[] times = { "dawn", "day", "dusk", "night" }, weathers = { "clear", "overcast", "rain", "storm", "fog", "snow" };
        switch (k.PhysicalKeycode)
        {
            case Key.Key1: SetQuality(QualityPreset.High); break;
            case Key.Key2: SetQuality(QualityPreset.Medium); break;
            case Key.Key3: SetQuality(QualityPreset.Low); break;
            case Key.T: _map.Ambience.TimeOfDay = times[(Array.IndexOf(times, _map.Ambience.TimeOfDay) + 1) % times.Length]; _env.Apply(_map.Ambience, _quality, _level!.Theme); _level.SyncReflectionEnvironment(_env.Env); break;
            case Key.R: _map.Ambience.Weather = weathers[(Array.IndexOf(weathers, _map.Ambience.Weather) + 1) % weathers.Length]; _env.Apply(_map.Ambience, _quality, _level!.Theme); _level.SyncReflectionEnvironment(_env.Env); break;
            case Key.F: _fogOn = !_fogOn; _focusCell = _level!.WorldToCell(_rig.Pivot); ApplyFog(); break;
            case Key.G: _overlayOn = !_overlayOn; _focusCell = _level!.WorldToCell(_rig.Pivot); ApplyOverlay(); break;
            case Key.C: _level!.Cutaway = !_level.Cutaway; break;
            case Key.N: _seed++; _rig.OverrideDistance = null; _rig.OverridePitch = null; _rig.OverrideFov = null; Rebuild(); break;
        }
        UpdateHud();
    }

    private void SetQuality(QualityPreset q)
    {
        _quality = q;
        _level!.ApplyQuality(q);
        _env.Apply(_map.Ambience, q, _level.Theme);
        _level.SyncReflectionEnvironment(_env.Env);
    }

    private static QualityPreset WithKnobs(string group)
    {
        var q = QualityPreset.High;
        foreach (var pair in group.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=');
            var f = typeof(QualityPreset).GetField(kv[0].Trim());
            if (f == null || kv.Length != 2) { GD.PrintErr($"no quality setting '{pair}'"); continue; }
            f.SetValue(q, f.FieldType.IsEnum ? Enum.Parse(f.FieldType, kv[1], true) : Convert.ChangeType(kv[1], f.FieldType, System.Globalization.CultureInfo.InvariantCulture));
        }
        q.Name = "High," + group;
        return q;
    }

    private async void RunScripted(string shot, bool bench)
    {
        int warm = int.TryParse(Env("DM_LAB_WARMUP"), out var w) ? w : 70;
        for (int i = 0; i < warm; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (bench)
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            Engine.MaxFps = 0;
            // DM_LAB_KNOBS="Ssil=false;SunAngularSize=0,ShadowBlur=1.5": High alone, then High with each group of overrides.
            var runs = new List<QualityPreset>();
            if (Env("DM_LAB_KNOBS") is { Length: > 0 } knobs)
            {
                runs.Add(QualityPreset.High);
                foreach (var group in knobs.Split(';', StringSplitOptions.RemoveEmptyEntries)) runs.Add(WithKnobs(group));
            }
            else runs.AddRange(new[] { QualityPreset.High, QualityPreset.Medium, QualityPreset.Low });
            foreach (var q in runs)
            {
                SetQuality(q);
                for (int i = 0; i < 50; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                const int frames = 240;
                ulong t0 = Time.GetTicksUsec();
                for (int i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                double ms = (Time.GetTicksUsec() - t0) / 1000.0 / frames;
                var size = GetViewport().GetVisibleRect().Size;
                GD.Print($"BENCH shot={Env("DM_LAB_SHOT", "dungeon")} cam={Env("DM_LAB_CAM", "tactical")} quality={q.Name} frame_ms={ms:0.00} fps={1000.0 / ms:0} window={DisplayServer.WindowGetSize().X}x{DisplayServer.WindowGetSize().Y} " +
                         $"draw_calls={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0} prims={Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):0}");
            }
            SetQuality(QualityPreset.ByName(Env("DM_LAB_QUALITY", "high")));
            for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (shot != "")
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var img = GetViewport().GetTexture().GetImage();
            if (img.GetWidth() > 1600) img.Resize(1600, img.GetHeight() * 1600 / img.GetWidth(), Image.Interpolation.Lanczos);
            img.SavePng(shot);
            GD.Print($"screenshot saved: {shot} ({img.GetWidth()}x{img.GetHeight()})");
        }
        GetTree().Quit();
    }
}
