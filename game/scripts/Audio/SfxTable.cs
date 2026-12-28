using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace DmGame.Audio;

/// <summary>One row of <c>assets/audio/sfx.json</c>.</summary>
public sealed class SfxEntry
{
    public string Id = "";
    public string[] Files = Array.Empty<string>();
    public string? Like;
    public float? VolumeDb, Pitch, PitchJitter, RangeM;
    public int? Priority, MaxInstances, CooldownMs;
    public string? Bus, Note;
}

/// <summary>An id resolved to something playable.</summary>
public sealed class SfxSound
{
    /// <summary>The id that was asked for.</summary>
    public string Id = "";
    /// <summary>The table row that supplied the files (differs from <see cref="Id"/> for aliases and parent fallbacks). Instance limits and cooldowns count per source.</summary>
    public string SourceId = "";
    public AudioStream[] Streams = Array.Empty<AudioStream>();
    public string[] Files = Array.Empty<string>();
    public float VolumeDb, Pitch = 1f;
    public float? PitchJitter, RangeM;
    public int Priority = 50, MaxInstances = 3, CooldownMs = 40;
    public string Bus = AudioBuses.Sfx;
    public SfxOrigin Origin;
    internal int LastVariant = -1;
}

public enum SfxOrigin { Table, ParentFallback, Synthesised }

/// <summary>
/// Semantic sound ids → randomised variant lists. Lookup order: the id itself (following <c>like</c> aliases),
/// then its parents (<c>a.b.c</c> → <c>a.b</c> → <c>a</c>), then <see cref="ProcSynth"/>. Nothing resolves to silence.
/// </summary>
public sealed class SfxTable
{
    public const string Root = "res://assets/audio/";
    readonly Dictionary<string, SfxEntry> _entries = new();
    readonly Dictionary<string, SfxSound> _resolved = new();
    static readonly Dictionary<string, AudioStream?> _streams = new();

    /// <summary>Ids that had no table row and no parent, and are played by the synth.</summary>
    public readonly SortedSet<string> SynthesisedIds = new();
    /// <summary>Ids answered by a parent row: requested id → row used.</summary>
    public readonly SortedDictionary<string, string> ParentFallbacks = new();
    /// <summary>Files named by the table that could not be loaded.</summary>
    public readonly SortedSet<string> MissingFiles = new();

    public IEnumerable<string> Ids => _entries.Keys;
    public int Count => _entries.Count;
    public bool Has(string id) => _entries.ContainsKey(id);
    public SfxEntry? Entry(string id) => _entries.TryGetValue(id, out var e) ? e : null;

    public static SfxTable Load(string path = Root + "sfx.json")
    {
        var t = new SfxTable();
        if (!FileAccess.FileExists(path)) { GD.PushWarning($"[audio] {path} not found; every sound will be synthesised"); return t; }
        try
        {
            using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(path));
            foreach (var p in doc.RootElement.GetProperty("sounds").EnumerateObject())
            {
                var o = p.Value;
                var e = new SfxEntry { Id = p.Name };
                if (o.TryGetProperty("files", out var f)) e.Files = f.EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
                if (o.TryGetProperty("like", out var l)) e.Like = l.GetString();
                if (o.TryGetProperty("volumeDb", out var v)) e.VolumeDb = v.GetSingle();
                if (o.TryGetProperty("pitch", out v)) e.Pitch = v.GetSingle();
                if (o.TryGetProperty("pitchJitter", out v)) e.PitchJitter = v.GetSingle();
                if (o.TryGetProperty("rangeM", out v)) e.RangeM = v.GetSingle();
                if (o.TryGetProperty("priority", out v)) e.Priority = v.GetInt32();
                if (o.TryGetProperty("maxInstances", out v)) e.MaxInstances = v.GetInt32();
                if (o.TryGetProperty("cooldownMs", out v)) e.CooldownMs = v.GetInt32();
                if (o.TryGetProperty("bus", out v)) e.Bus = v.GetString();
                if (o.TryGetProperty("note", out v)) e.Note = v.GetString();
                t._entries[e.Id] = e;
            }
        }
        catch (Exception ex) { GD.PushError($"[audio] cannot parse {path}: {ex.Message}"); }
        return t;
    }

    /// <summary>Load a stream under <see cref="Root"/>; null (and remembered) if it does not exist.</summary>
    public static AudioStream? LoadStream(string relative)
    {
        if (_streams.TryGetValue(relative, out var s)) return s;
        string path = Root + relative;
        s = ResourceLoader.Exists(path) ? ResourceLoader.Load<AudioStream>(path) : null;
        _streams[relative] = s;
        return s;
    }

    /// <summary>Forget loaded streams (they reload on demand). Called when the director leaves the tree.</summary>
    public static void ClearStreamCache() => _streams.Clear();

    public SfxSound Resolve(string id)
    {
        if (_resolved.TryGetValue(id, out var r)) return r;
        r = Build(id);
        _resolved[id] = r;
        return r;
    }

    SfxSound Build(string id)
    {
        string probe = id;
        while (true)
        {
            if (_entries.ContainsKey(probe))
            {
                var s = FromEntry(id, probe);
                if (s != null)
                {
                    if (probe != id)
                    {
                        s.Origin = SfxOrigin.ParentFallback;
                        ParentFallbacks[id] = probe;
                        GD.Print($"[audio] '{id}' is not in the table; using '{probe}'");
                    }
                    return s;
                }
            }
            int dot = probe.LastIndexOf('.');
            if (dot <= 0) break;
            probe = probe[..dot];
        }
        SynthesisedIds.Add(id);
        GD.Print($"[audio] '{id}' has no sample; synthesised placeholder");
        bool ui = id.StartsWith("ui.") || id.StartsWith("dice.");
        return new SfxSound
        {
            Id = id, SourceId = id, Streams = new AudioStream[] { ProcSynth.For(id) }, Files = new[] { "(synth)" },
            Origin = SfxOrigin.Synthesised, Bus = ui ? AudioBuses.Ui : AudioBuses.Sfx, VolumeDb = ui ? -10f : -6f,
        };
    }

    SfxSound? FromEntry(string id, string entryId)
    {
        // walk the alias chain; nearer rows override farther ones
        var chain = new List<SfxEntry>();
        string? cur = entryId;
        for (int guard = 0; cur != null && guard < 6; guard++)
        {
            if (!_entries.TryGetValue(cur, out var e)) { GD.PushWarning($"[audio] '{entryId}' aliases unknown id '{cur}'"); break; }
            chain.Add(e);
            if (e.Files.Length > 0) break;
            cur = e.Like;
        }
        var src = chain.LastOrDefault(e => e.Files.Length > 0);
        if (src == null) return null;
        var streams = new List<AudioStream>(); var files = new List<string>();
        foreach (var f in src.Files)
        {
            var st = LoadStream(f);
            if (st != null) { streams.Add(st); files.Add(f); }
            else if (MissingFiles.Add(f)) GD.PushWarning($"[audio] missing file {f} (id '{src.Id}')");
        }
        if (streams.Count == 0) return null;
        var s = new SfxSound { Id = id, SourceId = src.Id, Streams = streams.ToArray(), Files = files.ToArray(), Origin = SfxOrigin.Table };
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            var e = chain[i];
            if (e.VolumeDb.HasValue) s.VolumeDb = e.VolumeDb.Value;
            if (e.Pitch.HasValue) s.Pitch = e.Pitch.Value;
            if (e.PitchJitter.HasValue) s.PitchJitter = e.PitchJitter;
            if (e.RangeM.HasValue) s.RangeM = e.RangeM;
            if (e.Priority.HasValue) s.Priority = e.Priority.Value;
            if (e.MaxInstances.HasValue) s.MaxInstances = e.MaxInstances.Value;
            if (e.CooldownMs.HasValue) s.CooldownMs = e.CooldownMs.Value;
            if (e.Bus != null) s.Bus = e.Bus;
        }
        return s;
    }
}
