using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.Audio;

public partial class AudioDirector
{
    // ---- voice pool -------------------------------------------------------------------------------------
    /// <summary>Positional voices (world sounds).</summary>
    public const int Voices3D = 20;
    /// <summary>Non-positional voices (UI, dice, sounds played without a position).</summary>
    public const int Voices2D = 10;
    /// <summary>Default audible range of a positional sound, metres from the listener focus.</summary>
    public const float DefaultRangeM = 45f;
    /// <summary>Distance at which a positional sound is still at full level. Large on purpose: with an overhead camera the whole visible room should read as "near".</summary>
    public const float UnitSizeM = 7f;

    sealed class Voice
    {
        public AudioStreamPlayer3D? P3;
        public AudioStreamPlayer? P2;
        public SfxSound? Sound;
        public double Started;
        public bool Playing => P3?.Playing ?? P2!.Playing;
        public void Stop() { P3?.Stop(); P2?.Stop(); }
    }

    readonly List<Voice> _v3 = new(), _v2 = new();
    readonly Dictionary<string, double> _lastPlayed = new();
    readonly List<(double at, string id, Vector3? pos, float db, float jitter)> _pending = new();

    /// <summary>Counters since start: sounds played, dropped (cooldown, instance cap, out of range, no voice) and voices stolen.</summary>
    public int SfxPlayed { get; private set; }
    public int SfxDropped { get; private set; }
    public int SfxStolen { get; private set; }

    void InitSfx()
    {
        for (int i = 0; i < Voices3D; i++)
        {
            var p = new AudioStreamPlayer3D
            {
                Name = "Sfx3D_" + i, Bus = AudioBuses.Sfx,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                UnitSize = UnitSizeM, MaxDistance = DefaultRangeM,
                PanningStrength = 0.55f,               // overhead view: keep left/right gentle
                AttenuationFilterCutoffHz = 9000f, AttenuationFilterDb = -10f,
            };
            AddChild(p);
            _v3.Add(new Voice { P3 = p });
        }
        for (int i = 0; i < Voices2D; i++)
        {
            var p = new AudioStreamPlayer { Name = "Sfx2D_" + i, Bus = AudioBuses.Sfx };
            AddChild(p);
            _v2.Add(new Voice { P2 = p });
        }
    }

    public int VoicesInUse
    {
        get
        {
            int n = 0;
            foreach (var v in _v3) if (v.Playing) n++;
            foreach (var v in _v2) if (v.Playing) n++;
            return n;
        }
    }

    /// <summary>
    /// Play a one-shot by semantic id (see <c>assets/audio/sfx.json</c>). With <paramref name="at"/> it is positional,
    /// attenuated by distance from the listener focus; without, it plays flat. Unknown ids fall back to a parent id
    /// (<c>a.b.c</c> → <c>a.b</c>) and then to a synthesised placeholder. Returns false when the sound was skipped
    /// (cooldown, instance cap, out of range, or every voice busy with something more important).
    /// </summary>
    public bool PlaySfx(string id, Vector3? at = null, float volumeDb = 0, float pitchJitter = 0.06f)
    {
        if (string.IsNullOrEmpty(id)) return false;
        Init();
        if (!IsInsideTree()) { _whenInTree.Add(() => PlaySfx(id, at, volumeDb, pitchJitter)); return true; }
        var s = Sfx.Resolve(id);
        double now = NowS;
        if (_lastPlayed.TryGetValue(s.SourceId, out var last) && (now - last) * 1000.0 < s.CooldownMs) { SfxDropped++; return false; }

        bool positional = at.HasValue && s.Bus != AudioBuses.Ui;
        float range = s.RangeM ?? DefaultRangeM;
        if (positional && at!.Value.DistanceTo(ListenerFocus) > range) { SfxDropped++; return false; }

        var pool = positional ? _v3 : _v2;
        Voice? free = null, oldestSame = null, weakest = null;
        int same = 0;
        foreach (var v in pool)
        {
            if (!v.Playing) { free ??= v; continue; }
            if (v.Sound?.SourceId == s.SourceId)
            {
                same++;
                if (oldestSame == null || v.Started < oldestSame.Started) oldestSame = v;
            }
            if (weakest == null || v.Sound!.Priority < weakest.Sound!.Priority ||
                (v.Sound.Priority == weakest.Sound.Priority && v.Started < weakest.Started)) weakest = v;
        }
        Voice? use;
        if (same >= s.MaxInstances) { use = oldestSame; SfxStolen++; }       // restart the oldest copy instead of stacking
        else if (free != null) use = free;
        else if (weakest != null && weakest.Sound!.Priority <= s.Priority) { use = weakest; SfxStolen++; }
        else { SfxDropped++; return false; }
        if (use == null) { SfxDropped++; return false; }

        int variant = s.Streams.Length == 1 ? 0 : _rng.Next(s.Streams.Length);
        if (variant == s.LastVariant) variant = (variant + 1) % s.Streams.Length;   // never the same take twice in a row
        s.LastVariant = variant;
        float jitter = s.PitchJitter ?? pitchJitter;
        float pitch = Mathf.Clamp(s.Pitch * (1f + Rand(-jitter, jitter)), 0.3f, 3f);
        float db = s.VolumeDb + volumeDb;

        use.Stop();
        use.Sound = s; use.Started = now;
        if (use.P3 != null)
        {
            var p = use.P3;
            p.Stream = s.Streams[variant]; p.VolumeDb = db; p.PitchScale = pitch; p.Bus = s.Bus;
            p.MaxDistance = range * 1.1f;
            p.UnitSize = Mathf.Max(UnitSizeM, range / 6f);
            if (p.IsInsideTree()) p.GlobalPosition = at!.Value; else p.Position = at!.Value;
            p.Play();
        }
        else
        {
            var p = use.P2!;
            p.Stream = s.Streams[variant]; p.VolumeDb = db; p.PitchScale = pitch; p.Bus = s.Bus;
            p.Play();
        }
        _lastPlayed[s.SourceId] = now;
        SfxPlayed++;
        return true;
    }

    /// <summary>Queue a sound to start after <paramref name="delayS"/> seconds (for example an impact that follows a swing).</summary>
    public void PlaySfxDelayed(string id, float delayS, Vector3? at = null, float volumeDb = 0, float pitchJitter = 0.06f)
    {
        if (delayS <= 0f) { PlaySfx(id, at, volumeDb, pitchJitter); return; }
        _pending.Add((NowS + delayS, id, at, volumeDb, pitchJitter));
    }

    /// <summary>Play what <see cref="EventSfxMap"/> returned for an engine event. Positions are world space; pass null where unknown.</summary>
    public void PlayPlan(SfxPlan plan, Vector3? actorPos = null, Vector3? targetPos = null, Vector3? pointPos = null)
    {
        foreach (var c in plan.Cues)
        {
            Vector3? at = c.At switch { CueAt.Actor => actorPos, CueAt.Target => targetPos ?? actorPos, CueAt.Point => pointPos ?? targetPos ?? actorPos, _ => null };
            PlaySfxDelayed(c.Id, c.DelayS, at, c.VolumeDb);
        }
        if (plan.Stinger != null) PlayStinger(plan.Stinger);
        if (plan.MusicMood != null) SetMusicMood(plan.MusicMood, plan.MusicIntensity ?? _intensity);
    }

    /// <summary>Stop every one-shot (scene change). Music and ambience are untouched.</summary>
    public void StopAllSfx()
    {
        foreach (var v in _v3) v.Stop();
        foreach (var v in _v2) v.Stop();
        _pending.Clear();
    }

    // ---- low-health heartbeat ----------------------------------------------------------------------------
    float _lowHealth;
    double _nextBeat;

    /// <summary>0 = off; up to 1 = near death. Plays the <c>heartbeat</c> sound faster and louder as it rises.</summary>
    public void SetLowHealth(float severity)
    {
        severity = Mathf.Clamp(severity, 0f, 1f);
        if (_lowHealth <= 0f && severity > 0f) _nextBeat = NowS;
        _lowHealth = severity;
    }

    void UpdateSfx(float dt)
    {
        double now = NowS;
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            if (_pending[i].at > now) continue;
            var q = _pending[i];
            _pending.RemoveAt(i);
            PlaySfx(q.id, q.pos, q.db, q.jitter);
        }
        if (_lowHealth > 0f && now >= _nextBeat)
        {
            PlaySfx("heartbeat", null, Mathf.Lerp(-12f, 0f, _lowHealth), 0f);
            _nextBeat = now + Mathf.Lerp(1.15f, 0.62f, _lowHealth);
        }
    }
}
