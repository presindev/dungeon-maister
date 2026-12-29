using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.Audio;

/// <summary>
/// The one entry point for sound: ambience beds, adaptive music, one-shot effects, positional emitters,
/// ducking and settings. Autoload-style: add it as an autoload, or call <see cref="Ensure"/> from any node.
/// <para>
/// All randomness here (variant choice, pitch jitter, gaps, spot sounds) is presentation only and uses its own
/// generator; nothing in this class reads or advances game state.
/// </para>
/// </summary>
public partial class AudioDirector : Node
{
    public static AudioDirector? Instance { get; private set; }

    /// <summary>Return the running director, creating it under the scene root if needed. Usable at once, even before it enters the tree.</summary>
    public static AudioDirector Ensure(Node context)
    {
        if (Instance != null && IsInstanceValid(Instance)) return Instance;
        var d = new AudioDirector { Name = "AudioDirector" };
        d.Init();
        context.GetTree().Root.CallDeferred(Node.MethodName.AddChild, d);
        return d;
    }

    public SfxTable Sfx { get; private set; } = new();
    readonly Random _rng = new();
    bool _init;
    /// <summary>Calls made before the node entered the tree (see <see cref="Ensure"/>), replayed on the first frame.</summary>
    readonly List<Action> _whenInTree = new();

    // ---- listener -------------------------------------------------------------------------------------
    AudioListener3D _listener = null!;
    /// <summary>When true (default) the listener is placed each frame where the active camera looks at the ground.</summary>
    public bool ListenerFollowsCamera { get; set; } = true;
    /// <summary>Height of the ground plane the camera ray is intersected with.</summary>
    public float ListenerPlaneY { get; set; }
    /// <summary>The listener floats this far above the focus point so sounds at the focus do not flip between ears.</summary>
    public float ListenerHeight { get; set; } = 3f;
    /// <summary>Optional exact focus (for example the camera rig's pivot); beats the ray/plane estimate.</summary>
    public Func<Vector3>? FocusProvider { get; set; }
    /// <summary>The point on the ground the player is looking at; distances are measured from here, not from the camera.</summary>
    public Vector3 ListenerFocus { get; private set; }

    /// <summary>True when sound is forbidden for this process (agent or scripted run).</summary>
    public static readonly bool Silenced = OS.GetEnvironment("DM_SOUND") != "1" &&
        (OS.GetEnvironment("DM_SILENT") == "1" || OS.GetEnvironment("CLAUDECODE") != "" ||
         OS.GetEnvironment("DM_AUTOPLAY") != "" || OS.GetEnvironment("DM_SCREENSHOT") != "" ||
         OS.GetEnvironment("DM_LAB") != "" || OS.GetEnvironment("DM_UI") != "");

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;   // UI sounds and music keep running while the game is paused
        Init();
    }

    public override void _ExitTree()
    {
        if (Instance != this) return;
        Instance = null;
        // drop cached streams so the engine does not report them as still in use at shutdown
        SfxTable.ClearStreamCache();
        ProcSynth.ClearCache();
    }

    void Init()
    {
        if (_init) return;
        _init = true;
        Instance = this;
        AudioBuses.Ensure();
        AudioSettings.Load();
        Sfx = SfxTable.Load();
        _listener = new AudioListener3D { Name = "Listener" };
        AddChild(_listener);
        InitSfx();
        InitAmbience();
        InitMusic();
    }

    /// <summary>Place the listener by hand (turns camera following off).</summary>
    public void SetListener(Vector3 focus, float yawRadians = 0f)
    {
        ListenerFollowsCamera = false;
        PlaceListener(focus, yawRadians);
    }

    void PlaceListener(Vector3 focus, float yaw)
    {
        ListenerFocus = focus;
        if (!_listener.IsInsideTree()) return;
        _listener.GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw), focus + Vector3.Up * ListenerHeight);
        if (!_listener.IsCurrent()) _listener.MakeCurrent();
    }

    void UpdateListener()
    {
        if (!ListenerFollowsCamera) { PlaceListener(ListenerFocus, _listener.IsInsideTree() ? _listener.GlobalRotation.Y : 0f); return; }
        var cam = GetViewport()?.GetCamera3D();
        if (cam == null) return;
        var t = cam.GlobalTransform;
        Vector3 fwd = -t.Basis.Z, focus;
        if (FocusProvider != null) focus = FocusProvider();
        else
        {
            // where the view axis meets the ground; fall back to a point ahead when looking at the horizon
            float d = Mathf.Abs(fwd.Y) > 0.05f ? (ListenerPlaneY - t.Origin.Y) / fwd.Y : -1f;
            focus = d > 0f && d < 120f ? t.Origin + fwd * d : t.Origin + fwd * 12f;
        }
        var flat = new Vector3(fwd.X, 0, fwd.Z);
        if (flat.LengthSquared() < 1e-4f) flat = -t.Basis.Y with { Y = 0 };   // looking straight down: use the screen-up axis
        float yaw = flat.LengthSquared() < 1e-6f ? 0f : Mathf.Atan2(-flat.X, -flat.Z);
        PlaceListener(focus, yaw);
    }

    public override void _Process(double delta)
    {
        float dt = (float)Math.Min(delta, 0.25);
        if (_whenInTree.Count > 0)
        {
            var run = _whenInTree.ToArray();
            _whenInTree.Clear();
            foreach (var a in run) a();
        }
        UpdateListener();
        AudioBuses.Update(dt);
        // Hard guard: automated runs (agents, labs, tests) must never be audible. Only DM_SOUND=1 (tools/play.sh) or a
        // launch outside any tool environment may make sound.
        if (Silenced && !AudioServer.IsBusMute(0)) AudioServer.SetBusMute(0, true);
        UpdateDuck(dt);
        UpdateMusic(dt);
        UpdateAmbience(dt);
        UpdateSfx(dt);
    }

    // ---- environment ------------------------------------------------------------------------------------
    /// <summary>Reverb preset for SFX and ambience: "outdoors", "interior", "hall", "cave", "dungeon". <see cref="SetAmbience"/> picks one automatically.</summary>
    public void SetEnvironment(string preset) => AudioBuses.SetEnvironment(preset);

    /// <summary>Low-pass world sound and music (UI and voice stay clear): underwater, deafened, a menu over the game.</summary>
    public void SetMuffled(bool on, float cutoffHz = 900f) => AudioBuses.SetMuffled(on, cutoffHz);

    // ---- ducking ----------------------------------------------------------------------------------------
    int _narrationDucks;
    float _narrationDuckDb = -9f, _stingerDuckDb, _duckDb;
    double _stingerDuckUntil;

    /// <summary>Lower music (and ambience a little) while narration or a dialogue beat plays. Calls nest; pair each with <see cref="EndNarrationDuck"/>.</summary>
    public void BeginNarrationDuck(float duckDb = -9f)
    {
        _narrationDucks++;
        _narrationDuckDb = duckDb;
    }

    public void EndNarrationDuck()
    {
        if (_narrationDucks > 0) _narrationDucks--;
    }

    public bool NarrationDucked => _narrationDucks > 0;
    /// <summary>Current duck applied to music, in dB (0 = none).</summary>
    public float DuckDb => _duckDb;

    void UpdateDuck(float dt)
    {
        float target = _narrationDucks > 0 ? _narrationDuckDb : 0f;
        if (NowS < _stingerDuckUntil) target = Mathf.Min(target, _stingerDuckDb);
        // fast down (0.25 s), slow back up (about 1 s)
        float rate = target < _duckDb ? 40f : 10f;
        _duckDb = Mathf.MoveToward(_duckDb, target, rate * dt);
    }

    static double NowS => Time.GetTicksMsec() / 1000.0;
    float Rand(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

    /// <summary>Equal-power fade curve: 0..1 → dB.</summary>
    static float FadeDb(float g) => g <= 0.001f ? -80f : Mathf.LinearToDb(Mathf.Sin(g * Mathf.Pi * 0.5f));

    /// <summary>A looping or long stream whose level is ridden every frame.</summary>
    sealed class Fader
    {
        public AudioStreamPlayer P = null!;
        public string Key = "";
        public float Gain, Target = 1f, FadeS = 2f, BaseDb, BaseDbTarget, From;
        public bool Started;
        public bool Done => Gain <= 0f && Target <= 0f;
        /// <summary>True once playback began and the stream has run out (never true for loops).</summary>
        public bool Ended => Started && !P.Playing;

        public void Step(float dt, float extraDb)
        {
            if (!Started)
            {
                if (!P.IsInsideTree()) return;   // players can only start inside the scene tree
                P.Play(From);
                Started = true;
            }
            Gain = Mathf.MoveToward(Gain, Target, dt / Mathf.Max(0.01f, FadeS));
            BaseDb = Mathf.MoveToward(BaseDb, BaseDbTarget, 10f * dt);
            P.VolumeDb = Mathf.Max(-80f, BaseDb + FadeDb(Gain) + extraDb);
        }
    }

    Fader NewFader(string key, AudioStream stream, string bus, float baseDb, float fadeS, float from = 0f)
    {
        var p = new AudioStreamPlayer { Stream = stream, Bus = bus, VolumeDb = -80f };
        AddChild(p);
        return new Fader { P = p, Key = key, BaseDb = baseDb, BaseDbTarget = baseDb, FadeS = fadeS, From = from };
    }

    static void SetLoop(AudioStream? s, bool loop)
    {
        switch (s)
        {
            case AudioStreamOggVorbis o: o.Loop = loop; break;
            case AudioStreamMP3 m: m.Loop = loop; break;
            case AudioStreamWav w: w.LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled; break;
        }
    }
}
