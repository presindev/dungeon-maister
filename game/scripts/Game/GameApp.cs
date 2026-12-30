using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Llm;
using Dm.Core.World;
using Dm.Core.World.Gen;
using DmGame.Actors;
using DmGame.Actors.Vfx;
using DmGame.Audio;
using DmGame.Render;
using DmGame.UI;
using DmGame.UI.Models;
using DmGame.World;
using Godot;

namespace DmGame.Game;

/// <summary>
/// The game's root: loads the data packs, the save store and the model router, owns the screen flow
/// (title → shelf / new campaign → forging → world; settings, saves, ending) and the services every screen
/// shares (settings, audio, portraits). One instance, created by the Boot scene.
/// </summary>
public partial class GameApp : Node
{
    public static GameApp Instance { get; private set; } = null!;

    public GamePacks Packs { get; private set; } = null!;
    public CampaignStore Store { get; private set; } = null!;
    public IChatModel Model { get; private set; } = null!;
    public ScriptedDm? Scripted { get; private set; }
    public GameSettings Settings { get; } = new();
    public AudioDirector Audio { get; private set; } = null!;
    public WorldScene? World { get; private set; }
    public string RepoRoot { get; private set; } = "";
    public string SavePath { get; private set; } = "";
    /// <summary>The scripted stand-in answers whole turn plans in one call, so the split (lean talk, lazy outcome) stages are off for it.</summary>
    SessionOptions? SessionOptionsFor()
    {
        if (Scripted is null) return null;
        // The stand-in answers every stage of the split protocol (lean talk, lead-in, lazy ruling, outcome telling).
        // DM_SCRIPT_SPLIT=0 goes back to the single full call.
        bool split = Env("DM_SCRIPT_SPLIT") != "0";
        return new SessionOptions { LeanTalk = split, LazyOutcomes = split, ParallelLeadIn = split, PregenerateOutcomes = split, BackgroundSummaries = false, CombatFlavour = false, MinorNpcFastPath = false };
    }

    public bool Automated { get; private set; }
    /// <summary>Automated runs: seconds the finished forging screen stays up before the world opens.</summary>
    /// <summary>Rehearsal scripts only: the spells the next created hero prepares (null = the class defaults).</summary>
    public List<string>? DevPreparedSpells { get; set; }
    public float AutoBeginDelay { get; set; }
    public Control Screens => _screens;
    /// <summary>The screen on top (null in the world with no overlay).</summary>
    public Control? CurrentScreen { get; private set; }

    readonly Dictionary<string, Texture2D> _portraits = new();
    readonly HashSet<string> _portraitsPending = new();
    public event Action? PortraitsChanged;

    CanvasLayer _ui = null!;
    Control _screens = null!;
    Node3D? _backdrop;
    CameraRig? _backdropRig;
    Label _loading = null!;
    ColorRect _fade = null!;

    public static string Env(string key, string fallback = "") { var v = OS.GetEnvironment(key); return string.IsNullOrEmpty(v) ? fallback : v; }

    public string ReadyMadeBiblePath => ProjectSettings.GlobalizePath("res://data/adventures/frozen-canal.json");
    public const string ReadyMadeTitle = "The Frozen Canal";

    public override async void _Ready()
    {
        Instance = this;
        Automated = Env("DM_AUTOPLAY") != "";
        _ui = new CanvasLayer { Layer = 20 };
        AddChild(_ui);
        _screens = new Control { Theme = UiTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        _screens.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _ui.AddChild(_screens);
        var bg = new ColorRect { Color = UiTheme.Night0, Name = "BootVeil" };
        bg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _screens.AddChild(bg);
        _loading = UiKit.Label("Dungeon mAIster", TextStyle.H2, UiTheme.TextDim);
        _loading.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _loading.GrowHorizontal = Control.GrowDirection.Both;
        _screens.AddChild(_loading);
        var fadeLayer = new CanvasLayer { Layer = 30 };
        AddChild(fadeLayer);
        _fade = new ColorRect { Color = new Color(0, 0, 0, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        _fade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        fadeLayer.AddChild(_fade);

        try
        {
            Settings.Persist = !Automated;
            Settings.Load();
            string resRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), ".."));
            RepoRoot = File.Exists(Path.Combine(resRoot, "worldpack", "catalog.json")) ? resRoot : GamePacks.FindRoot();
            Packs = await Task.Run(() => GamePacks.Load(RepoRoot));
            SavePath = Env("DM_SAVE_DB", Packs.DefaultSavePath);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(SavePath))!);
            Store = new CampaignStore(SavePath);
            if (Env("DM_MODEL") == "scripted")
            {
                Scripted = new ScriptedDm(double.TryParse(Env("DM_SCRIPT_DELAY"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 1.2);
                Scripted.View = () => World?.View;
                Model = Scripted.Model;
                Settings.SetModel(new ModelStatusVm("local", "Scripted stand-in (DM_MODEL=scripted)"), "scripted stand-in", "");
            }
            else
            {
                var routing = ModelRoutingConfig.Load(Packs.ModelsConfigPath);
                Model = ModelRouter.CreateDefault(routing);
                Settings.SetModel(new ModelStatusVm("available", "Claude through the logged-in claude CLI; local Ollama as fallback"), "Claude (subscription, via CLI)", "Ollama");
            }
            // Owner rule (AGENTS.md, Quiet and cool): a tool-driven run is never audible. Muted before any player exists.
            if (AudioDirector.Silenced || Automated) AudioServer.SetBusMute(0, true);
            Audio = AudioDirector.Ensure(this);
            UiServices.Sound += PlayUiSound;
            UiServices.Portrait = key => _portraits.GetValueOrDefault(key);
            ActorVfxBridge.Install();
            Settings.ApplyGlobal(this);
            if (OS.GetEnvironment("DM_FIXED_RES") != "1") AddChild(new Render.AdaptiveResolution { Name = "AdaptiveResolution" });
            Settings.Changed += () => { Settings.ApplyGlobal(this); World?.ApplySettings(); };
            GD.Print($"[game] root {RepoRoot}; saves {SavePath}; model {(Scripted != null ? "scripted" : "router")}");
        }
        catch (Exception e)
        {
            GD.PushError("[game] start-up failed: " + e);
            _loading.Text = "Could not start: " + e.Message;
            return;
        }
        bg.QueueFree();
        _loading.Visible = false;
        if (Automated)
        {
            var auto = new Autoplay(this, Env("DM_AUTOPLAY"));
            AddChild(auto);
            return;
        }
        ShowTitle();
    }

    public override void _ExitTree()
    {
        UiServices.Sound -= PlayUiSound;
        Store?.Dispose();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) _ = QuitGame();
    }

    public async Task QuitGame()
    {
        if (World != null) { try { await World.Host.CloseAsync(); } catch { } }
        GetTree().Quit();
    }

    // ── sound and portraits ────────────────────────────────────────────────────────────────────────────────

    void PlayUiSound(string id)
    {
        if (Audio == null) return;
        switch (id)
        {
            case "ui.open": Audio.PlaySfx("ui.panel_open"); break;
            case "ui.close": Audio.PlaySfx("ui.panel_close"); break;
            case "dice.land": Audio.PlaySfx("dice.settle"); break;
            case "dice.throw": Audio.PlaySfx("dice.roll"); break;
            case "check.success": Audio.PlayStinger("roll_success"); break;
            case "check.failure": Audio.PlayStinger("roll_failure"); break;
            case "check.crit": Audio.PlayStinger("crit"); break;
            case "combat.turn": Audio.PlaySfx("ui.turn"); break;
            default:
                if (id.StartsWith("ui.") || id.StartsWith("dice.")) Audio.PlaySfx(id);
                else Audio.PlaySfx("ui.click");
                break;
        }
    }

    public Texture2D? Portrait(string key) => _portraits.GetValueOrDefault(key);

    /// <summary>Renders a portrait once per key; <see cref="PortraitsChanged"/> fires when it is ready.</summary>
    readonly Dictionary<string, string> _portraitKind = new();

    /// <summary>Paints a face once; again when the same person has another body or another look.</summary>
    public async void RequestPortrait(string key, string kind, ulong seed, PortraitMood mood = PortraitMood.Neutral)
    {
        if (_portraitKind.GetValueOrDefault(key) == kind && (_portraits.ContainsKey(key) || _portraitsPending.Contains(key))) return;
        _portraitKind[key] = kind;
        _portraitsPending.Add(key);
        try
        {
            var tex = await PortraitStudio.Get(this).RenderKind(kind, seed, 256, mood);
            if (_portraitKind.GetValueOrDefault(key) != kind) return;   // changed again meanwhile
            _portraits[key] = tex;
            PortraitsChanged?.Invoke();
        }
        catch (Exception e) { GD.Print($"[game] portrait {key} ({kind}) failed: {e.Message}"); }
        finally { if (_portraitKind.GetValueOrDefault(key) == kind) _portraitsPending.Remove(key); }
    }

    public bool PortraitsBusy => _portraitsPending.Count > 0;

    // ── fades and screens ──────────────────────────────────────────────────────────────────────────────────

    public async Task FadeTo(float alpha, float seconds = 0.35f)
    {
        _fade.MouseFilter = alpha > 0.5f ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
        var tw = CreateTween();
        tw.TweenProperty(_fade, "color:a", alpha, seconds);
        await ToSignal(tw, Tween.SignalName.Finished);
    }

    T Show<T>(T screen, bool keepCurrent = false) where T : Control
    {
        if (!keepCurrent) ClearScreens();
        _screens.AddChild(screen);
        screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        CurrentScreen = screen;
        screen.TreeExited += () => { if (CurrentScreen == screen) CurrentScreen = _screens.GetChildren().OfType<Control>().LastOrDefault(c => c != screen && !c.IsQueuedForDeletion() && c != _loading); };
        return screen;
    }

    void ClearScreens()
    {
        foreach (var c in _screens.GetChildren()) if (c != _loading) c.QueueFree();
        CurrentScreen = null;
    }

    public void CloseScreen(Control screen)
    {
        if (IsInstanceValid(screen)) screen.QueueFree();
    }

    // ── title backdrop ─────────────────────────────────────────────────────────────────────────────────────

    void EnsureBackdrop()
    {
        if (_backdrop != null || World != null) return;
        try
        {
            var spec = new LocationSpec
            {
                Id = "title", Name = "Title", Kind = "village", Theme = "timber_village", Size = "medium", TimeOfDay = "dusk", Weather = "snow", Mood = "calm",
                Features = { "well", "market_stalls", "fences" },
            };
            int i = 0;
            foreach (var z in new[] { "well_square", "market", "tavern_common_room", "house", "house", "shrine" })
                spec.Zones.Add(new ZoneSpec { Id = $"z{i++}_{z}", Kind = z, Size = z == "well_square" ? "large" : "medium" });
            var map = MapGenerator.Generate(spec, new Rng(4), Packs.Catalog);
            var quality = Settings.Quality();
            var theme = ThemeKit.ForMap(map, "winter");
            var root = new Node3D { Name = "TitleBackdrop" };
            AddChild(root);
            var level = LevelBuilder.Build(map, theme, quality);
            root.AddChild(level);
            var env = new EnvironmentDirector();
            root.AddChild(env);
            env.Apply(map.Ambience, quality, theme);
            level.SyncReflectionEnvironment(env.Env);
            var rig = new CameraRig { EdgePan = false, InputEnabled = false };
            root.AddChild(rig);
            rig.Bounds = level.MapRect.Grow(6f);
            rig.HeightAt = p => level.HeightAt(p);
            var zone = map.Zones.FirstOrDefault(z => z.Kind == "well_square") ?? map.Zones.FirstOrDefault();
            var focus = zone is null ? level.CellToWorld(new GridPos(map.Width / 2, map.Height / 2)) : level.CellToWorld(new GridPos(zone.X + zone.W / 2, zone.Y + zone.H / 2));
            rig.OverrideDistance = 26f; rig.OverridePitch = 24f; rig.OverrideFov = 38f;
            rig.Snap(focus, 30f);
            level.Focus = focus;
            _backdrop = root; _backdropRig = rig;
        }
        catch (Exception e) { GD.Print("[game] title backdrop skipped: " + e.Message); }
    }

    void DropBackdrop()
    {
        _backdrop?.QueueFree();
        _backdrop = null; _backdropRig = null;
    }

    public override void _Process(double delta)
    {
        if (_backdropRig != null) _backdropRig.Yaw += (float)delta * 1.6f;
    }

    // ── screens ────────────────────────────────────────────────────────────────────────────────────────────

    public void ShowTitle()
    {
        EnsureBackdrop();
        Audio.SetMusicMood("title", 0.4f);
        Audio.SetAmbience("wind", "snow", "night", true);
        var title = Show(new TitleScreen());
        var vm = Adapters.Title(Packs, Store, Settings.Vm.Model);
        title.SetModel(vm with { Version = "0.1.0" });
        title.ContinueRequested += () => { if (vm.Continue is { } c) _ = LoadCampaign(c.CampaignId); };
        title.NewRequested += ShowAdventureChoice;
        title.LoadRequested += ShowShelf;
        title.SettingsRequested += () => ShowSettings();
        title.QuitRequested += () => _ = QuitGame();
    }

    public void ShowShelf()
    {
        EnsureBackdrop();
        var shelf = Show(new CampaignShelf());
        shelf.SetModel(Adapters.Shelf(Packs, Store));
        shelf.PlayRequested += id => _ = LoadCampaign(id);
        shelf.DeleteConfirmed += id =>
        {
            var (campaign, _) = Adapters.SplitCardId(id);
            try { Store.DeleteCampaign(campaign); } catch (Exception e) { GD.PushError(e.Message); }
            shelf.SetModel(Adapters.Shelf(Packs, Store));
        };
        shelf.NewRequested += ShowAdventureChoice;
        shelf.Back += ShowTitle;
    }

    /// <summary>Forge a new adventure, or start the ready-made one.</summary>
    public void ShowAdventureChoice()
    {
        EnsureBackdrop();
        var root = Show(new Control());
        root.AddChild(new ShellShade(ShadeMode.Vignette, 1f));
        var box = UiKit.VBox(UiTheme.S5);
        box.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        box.GrowHorizontal = Control.GrowDirection.Both; box.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(box);
        var head = UiKit.Label(Loc.Language == "es" ? "Una nueva aventura" : "A new adventure", TextStyle.H1, UiTheme.BrassBright);
        head.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(head);
        var sub = UiKit.Label(Loc.Language == "es" ? "Forja una historia que no ha existido nunca, o empieza ya con una lista para jugar." : "Forge a story that has never existed, or start at once with one that is ready to play.", TextStyle.Body, UiTheme.TextDim);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(sub);
        var row = UiKit.HBox(UiTheme.S5);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        box.AddChild(row);
        bool es = Loc.Language == "es";
        var ready = new ChoiceCard("snow", ReadyMadeTitle,
            es ? "Aventura lista para jugar. Un canal helado, una caravana que no puede partir y un censo que nadie quiere contestar. Empieza al instante."
               : "Ready-made adventure. An ice-bound canal, a caravan that cannot leave and a census nobody wants to answer. Starts at once.", UiTheme.Azure, false, "", 360);
        var forge = new ChoiceCard("ember", es ? "Forjar una aventura nueva" : "Forge a new adventure",
            es ? "El oráculo reparte la mano y el Dungeon Master escribe un mundo solo para este grupo. Tarda unos diez minutos."
               : "The oracle deals a hand and the Dungeon Master writes a world for this party alone. Takes about ten minutes.", UiTheme.Ember, false, "", 360);
        row.AddChild(ready); row.AddChild(forge);
        ready.Chosen += () => ShowNewCampaign(true);
        forge.Chosen += () => ShowNewCampaign(false);
        var back = UiKit.Button(Loc.T("shell.common.back"), ButtonStyle.Ghost, "chevron_left", ShowTitle);
        back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        box.AddChild(back);
        Motion.FadeIn(root, Motion.Normal);
    }

    public NewCampaignFlow ShowNewCampaign(bool readyMade)
    {
        EnsureBackdrop();
        var flow = Show(new NewCampaignFlow());
        var vm = Adapters.NewCampaign(LocalRules.Display(Packs), Settings.Vm.Language);
        if (readyMade) vm = vm with { Defaults = vm.Defaults with { Premise = ReadyMadeTitle + (Loc.Language == "es" ? " — aventura lista para jugar" : " — ready-made adventure"), SurpriseMe = false } };
        // the preview handler first: the flow asks for a portrait as soon as it has a model
        flow.PortraitPreviewRequested += async spec =>
        {
            try
            {
                var tex = await PortraitStudio.Get(this).RenderKind(ActorLooks.ForHero(spec.Class, spec.Species, spec.Lineage), ActorLooks.Seed("pc:" + spec.Name.ToLowerInvariant()), 256, PortraitMood.Friendly);
                if (IsInstanceValid(flow)) flow.SetPortraitPreview(tex);
            }
            catch (Exception e) { GD.Print("[game] hero preview: " + e.Message); }
        };
        flow.SetModel(vm);
        if (readyMade) flow.GoToStep(1, false);
        flow.Cancelled += ShowAdventureChoice;
        flow.Submitted += req => _ = CreateCampaign(req, readyMade, null);
        return flow;
    }

    static string EsOr(string en, string es) => Loc.Language == "es" ? es : en;
    static List<ForgeStageVm> ForgeStages => new()
    {
        new("oracle", EsOr("The oracle", "El oráculo")), new("bible", EsOr("World bible", "El mundo")), new("validation", EsOr("Validation", "Revisión")),
        new("hero", EsOr("Protagonist", "Protagonista")), new("opening", EsOr("Opening scene", "Primera escena")),
    };

    /// <summary>The forge reports in English; the quill writes in the player's language.</summary>
    static string ForgeLine(string line)
    {
        if (Loc.Language != "es") return line;
        foreach (var (en, es) in new[]
        {
            ("Forging the adventure", "Forjando la aventura (tarda unos minutos)…"), ("The dice chose", "Los dados han elegido los huesos de esta aventura."),
            ("The Dungeon Master is writing", "El Dungeon Master está escribiendo la aventura…"), ("The draft holds together", "El borrador se sostiene."),
            ("The draft has", "El borrador tiene cabos sueltos; se corrige."), ("Repaired with", "Corregido."), ("After ", "Quedan cosas por corregir."),
            ("Naming the people", "Poniendo nombre a la gente y a los lugares."), ("The adventure is ready", "La aventura está lista."),
            ("Building the protagonist", "Dando forma al protagonista…"), ("Building the first location", "Levantando el primer lugar…"),
            ("The Dungeon Master sets the scene", "El Dungeon Master prepara la escena…"), ("Loading the adventure", "Abriendo la aventura…"),
        })
            if (line.StartsWith(en, StringComparison.Ordinal)) return es;
        return line;
    }

    static string StageOf(string line)
    {
        string l = line.ToLowerInvariant();
        if (l.Contains("protagonist")) return "hero";
        if (l.Contains("first location") || l.Contains("sets the scene")) return "opening";
        if (l.Contains("valid") || l.Contains("repair") || l.Contains("check")) return "validation";
        if (l.Contains("dice") || l.Contains("oracle")) return "oracle";
        return "bible";
    }

    List<ForgeCardVm> HandCards(string seed)
    {
        var cards = new List<ForgeCardVm>();
        try
        {
            var hand = Packs.Tables.Draw(Rng.FromSeed(seed, RngStreams.Oracle), Dm.Core.Story.Oracle.OracleHistoryStore.Load(CampaignFactory.HistoryPathBeside(Store.DatabasePath)));   // the same record the forge reads: these are the cards it will play
            int n = 0;
            foreach (var t in hand.Tones.Take(2)) cards.Add(new ForgeCardVm("tone" + n++, "tone", EsOr("Tone", "Tono"), t.Text, false, "tone"));
            cards.Add(new ForgeCardVm("theme", "theme", EsOr("Theme", "Tema"), hand.Theme.Text, false, "theme"));
            cards.Add(new ForgeCardVm("antagonist", "antagonist", EsOr("The antagonist", "El antagonista"), "", true));
            cards.Add(new ForgeCardVm("opening", "opening", EsOr("Opening", "Comienzo"), hand.OpeningSituation.Text, false, "sun"));
            cards.Add(new ForgeCardVm("twist", "twist", EsOr("The twist", "El giro"), "", true));
            cards.Add(new ForgeCardVm("conflict", "conflict", EsOr("Conflict", "Conflicto"), hand.FactionConflict.Text, false));
            n = 0;
            foreach (var s in hand.SparkWords.Take(2)) cards.Add(new ForgeCardVm("spark" + n++, "spark", EsOr("Spark", "Chispa"), s.ToString() ?? "", false));
            foreach (var h in hand.PartyHooks.Take(1)) cards.Add(new ForgeCardVm("hook", "hook", EsOr("Hook", "Gancho"), h.Text, false));
            cards.Add(new ForgeCardVm("secret", "secret", EsOr("A secret", "Un secreto"), "", true));
            if (hand.LocationSet.Text.Length > 0) cards.Add(new ForgeCardVm("loc", "location", EsOr("Where it happens", "Dónde ocurre"), hand.LocationSet.Text, false, "", "village"));
        }
        catch (Exception e) { GD.Print("[game] oracle preview skipped: " + e.Message); }
        return cards;
    }

    /// <summary>Creates a campaign behind the forging screen and enters the world. <paramref name="fixedSeed"/> is for automated runs.</summary>
    public async Task<bool> CreateCampaign(NewCampaignRequestVm req, bool readyMade, string? fixedSeed, bool autoBegin = false, string? campaignId = null)
    {
        string seed = fixedSeed ?? Guid.NewGuid().ToString("N")[..8];
        var screen = Show(new ForgingScreen());
        var cards = readyMade ? new List<ForgeCardVm>() : HandCards(seed);
        screen.SetModel(new ForgeVm(readyMade ? ReadyMadeTitle : req.Premise, ForgeStages, readyMade ? "bible" : "oracle", new List<ForgeCardVm>(), new List<string>(), 0, Math.Max(cards.Count, 1)));
        Audio.SetMusicMood("mystery", 0.3f);
        var started = Time.GetTicksMsec();
        bool alive = true, cancelled = false;
        var cts = new System.Threading.CancellationTokenSource();
        screen.Cancelled += () => { cancelled = true; cts.Cancel(); ShowTitle(); };
        _ = DealCards(screen, cards, () => alive && !cancelled);
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var progress = new QueueProgress(lines);
        var request = new NewCampaignRequest
        {
            Seed = seed, Language = string.IsNullOrEmpty(req.Language) ? Settings.Vm.Language : req.Language, Premise = readyMade ? "" : req.Premise, Forge = !readyMade,
            BiblePath = readyMade ? ReadyMadeBiblePath : null, CampaignId = campaignId, NarrateOpening = true,
            Hero = req.ProtagonistMode == "describe"
                ? new HeroSpec { Name = req.Name, FreeText = req.Description }
                : new HeroSpec { Name = req.Name, Species = req.Species, Lineage = req.Lineage is { Length: > 0 } kin ? kin : null, Class = req.Class, Background = req.Background, PreparedSpells = DevPreparedSpells },
        };
        if (!readyMade && Scripted != null)
        {
            // The stand-in cannot write an adventure: show the forge honestly as a rehearsal on the ready-made one.
            request.Forge = false; request.BiblePath = ReadyMadeBiblePath;
            lines.Enqueue("Scripted stand-in: rehearsing the forge with the ready-made adventure (no model call).");
        }
        var task = Task.Run(() => CampaignFactory.CreateAsync(Packs, Store, Model, request, progress, SessionOptionsFor(), cts.Token));
        while (!task.IsCompleted)
        {
            while (lines.TryDequeue(out var line)) { if (IsInstanceValid(screen)) { screen.AddProgressLine(ForgeLine(line)); screen.SetStage(StageOf(line)); } }
            if (IsInstanceValid(screen)) screen.SetElapsed((int)((Time.GetTicksMsec() - started) / 1000));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        alive = false;
        if (cancelled) { if (task.IsCompletedSuccessfully) task.Result.Session.Dispose(); return false; }
        while (lines.TryDequeue(out var line)) screen.AddProgressLine(ForgeLine(line));
        if (task.IsFaulted)
        {
            string msg = task.Exception?.GetBaseException().Message ?? "unknown error";
            GD.PushError("[game] campaign creation failed: " + task.Exception);
            screen.AddProgressLine("✗ " + msg);
            var dlg = new ModalDialog(Loc.Language == "es" ? "No se pudo crear la aventura" : "The adventure could not be created", msg, "warning");
            dlg.AddButton("ok", Loc.T("shell.common.back"), ButtonStyle.Primary, true);
            dlg.Closed += _ => ShowTitle();
            _screens.AddChild(dlg);
            return false;
        }
        var created = task.Result;
        foreach (var note in created.Notes) GD.Print("[game] note: " + note);
        var tcs = new TaskCompletionSource();
        screen.SetStage("opening");
        screen.Complete(created.Session.State.Meta.Title, "");
        screen.BeginRequested += () => tcs.TrySetResult();
        if (autoBegin || Automated)
        {
            if (AutoBeginDelay > 0) await ToSignal(GetTree().CreateTimer(AutoBeginDelay), SceneTreeTimer.SignalName.Timeout);
            tcs.TrySetResult();
        }
        await tcs.Task;
        await EnterWorld(created.Session, created.OpeningUpdates);
        return true;
    }

    async Task DealCards(ForgingScreen screen, List<ForgeCardVm> cards, Func<bool> alive)
    {
        if (Loc.Language == "es" && Scripted == null && cards.Count > 0)
        {
            var open = cards.Where(c => c.Text.Length > 0).ToList();
            var es = await Task.Run(() => Dm.Core.Director.CardTranslator.ToSpanishAsync(Model, open.Select(c => c.Text).ToList()));
            cards = cards.Select(c => open.IndexOf(c) is >= 0 and var i ? c with { Text = es[i] } : c).ToList();
        }
        foreach (var card in cards)
        {
            await ToSignal(GetTree().CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout);
            if (!alive() || !IsInstanceValid(screen)) return;
            screen.RevealCard(card);
        }
    }

    sealed class QueueProgress(System.Collections.Concurrent.ConcurrentQueue<string> q) : IProgress<string>
    {
        public void Report(string value) => q.Enqueue(value);
    }

    public async Task LoadCampaign(string cardId)
    {
        var (campaign, branch) = Adapters.SplitCardId(cardId);
        await FadeTo(1f, 0.25f);
        try
        {
            var session = await Task.Run(() => GameSession.Open(Packs, Store, Model, campaign, branch, SessionOptionsFor()));
            await EnterWorld(session, null, alreadyBlack: true);
        }
        catch (Exception e)
        {
            GD.PushError("[game] load failed: " + e);
            await FadeTo(0f);
            var dlg = new ModalDialog(Loc.Language == "es" ? "No se pudo cargar" : "Could not load", e.Message, "warning");
            dlg.AddButton("ok", Loc.T("shell.common.back"), ButtonStyle.Primary, true);
            _screens.AddChild(dlg);
        }
    }

    public async Task EnterWorld(GameSession session, List<TurnUpdate>? opening, bool alreadyBlack = false)
    {
        if (!alreadyBlack) await FadeTo(1f, 0.3f);
        ClearScreens();
        DropBackdrop();
        if (World != null) { var old = World; World = null; await old.Host.CloseAsync(); old.QueueFree(); }
        World = new WorldScene { App = this };
        AddChild(World);
        MoveChild(World, 0);
        await World.Begin(new SessionHost(session), opening);
    }

    public async Task QuitToTitle()
    {
        await FadeTo(1f, 0.3f);
        if (World != null) { var old = World; World = null; await old.Host.CloseAsync(); old.QueueFree(); }
        ShowTitle();
        await FadeTo(0f, 0.4f);
    }

    public SettingsScreen ShowSettings(string section = "gameplay")
    {
        var s = Show(new SettingsScreen(), keepCurrent: true);
        s.SetModel(Settings.Vm with { Section = section });
        s.Changed += (key, value) => Settings.Set(key, value);
        s.Closed += () => CloseScreen(s);
        return s;
    }

    public T Overlay<T>(T screen) where T : Control => Show(screen, keepCurrent: true);
}
