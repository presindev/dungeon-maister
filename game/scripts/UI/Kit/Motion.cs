using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Motion helpers: short, eased transitions. Every helper respects <see cref="Reduced"/> (the reduced-motion
/// setting): the end state is applied at once. Slides animate <c>Position</c>, so use them on controls that are
/// not managed by a Container (or on a wrapper), after layout has run.
/// </summary>
public static class Motion
{
    /// <summary>Reduced-motion setting: transitions jump to their end state.</summary>
    public static bool Reduced { get; set; }
    public const float Fast = 0.14f, Normal = 0.24f, Slow = 0.45f;

    public static Tween? FadeIn(CanvasItem c, float duration = Normal, float delay = 0)
    {
        c.Visible = true;
        if (Reduced || !c.IsInsideTree()) { c.Modulate = c.Modulate with { A = 1 }; return null; }
        c.Modulate = c.Modulate with { A = 0 };
        var tw = c.CreateTween();
        if (delay > 0) tw.TweenInterval(delay);
        tw.TweenProperty(c, "modulate:a", 1f, duration).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        return tw;
    }

    public static Tween? FadeOut(CanvasItem c, float duration = Normal, bool thenHide = true, bool thenFree = false, float delay = 0)
    {
        void End() { if (thenFree) c.QueueFree(); else if (thenHide) c.Visible = false; }
        if (Reduced || !c.IsInsideTree()) { c.Modulate = c.Modulate with { A = 0 }; End(); return null; }
        var tw = c.CreateTween();
        if (delay > 0) tw.TweenInterval(delay);
        tw.TweenProperty(c, "modulate:a", 0f, duration).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Cubic);
        tw.TweenCallback(Callable.From(End));
        return tw;
    }

    /// <summary>Fade in while sliding from <paramref name="offset"/> to the control's current position.</summary>
    public static Tween? SlideIn(Control c, Vector2 offset, float duration = Slow, float delay = 0)
    {
        c.Visible = true;
        if (Reduced || !c.IsInsideTree()) { c.Modulate = c.Modulate with { A = 1 }; return null; }
        var target = c.Position;
        c.Position = target + offset;
        c.Modulate = c.Modulate with { A = 0 };
        var tw = c.CreateTween().SetParallel();
        tw.TweenProperty(c, "position", target, duration).SetDelay(delay).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint);
        tw.TweenProperty(c, "modulate:a", 1f, duration * 0.7f).SetDelay(delay).SetEase(Tween.EaseType.Out);
        return tw;
    }

    public static Tween? SlideOut(Control c, Vector2 offset, float duration = Normal, bool thenFree = false)
    {
        void End() { if (thenFree) c.QueueFree(); else c.Visible = false; }
        if (Reduced || !c.IsInsideTree()) { End(); return null; }
        var tw = c.CreateTween().SetParallel();
        tw.TweenProperty(c, "position", c.Position + offset, duration).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Cubic);
        tw.TweenProperty(c, "modulate:a", 0f, duration).SetEase(Tween.EaseType.In);
        tw.Chain().TweenCallback(Callable.From(End));
        return tw;
    }

    /// <summary>Scale punch around the centre (a value changed, a badge appeared).</summary>
    public static Tween? Pop(Control c, float from = 1.25f, float duration = Slow)
    {
        if (Reduced || !c.IsInsideTree()) return null;
        c.PivotOffset = c.Size / 2f;
        c.Scale = new Vector2(from, from);
        var tw = c.CreateTween();
        tw.TweenProperty(c, "scale", Vector2.One, duration).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
        return tw;
    }

    /// <summary>Slow breathing of alpha between two values, forever (ambient indicators). Returns the tween to kill.</summary>
    public static Tween? Breathe(CanvasItem c, float low = 0.45f, float high = 1f, float period = 1.8f)
    {
        if (Reduced || !c.IsInsideTree()) { c.Modulate = c.Modulate with { A = high }; return null; }
        var tw = c.CreateTween().SetLoops();
        tw.TweenProperty(c, "modulate:a", low, period / 2).SetTrans(Tween.TransitionType.Sine);
        tw.TweenProperty(c, "modulate:a", high, period / 2).SetTrans(Tween.TransitionType.Sine);
        return tw;
    }

    /// <summary>Reveal a RichTextLabel's text character by character.</summary>
    public static Tween? Typewriter(RichTextLabel label, float charsPerSecond = 60f)
    {
        int total = label.GetTotalCharacterCount();
        if (Reduced || !label.IsInsideTree() || total == 0) { label.VisibleCharacters = -1; return null; }
        label.VisibleCharacters = 0;
        var tw = label.CreateTween();
        tw.TweenProperty(label, "visible_characters", total, total / charsPerSecond);
        tw.TweenCallback(Callable.From(() => label.VisibleCharacters = -1));
        return tw;
    }

    /// <summary>Tween a number shown in a label (tallies, XP).</summary>
    public static Tween? CountTo(Label label, int from, int to, float duration = 0.6f, string format = "{0}")
    {
        if (Reduced || !label.IsInsideTree()) { label.Text = string.Format(format, to); return null; }
        var tw = label.CreateTween();
        tw.TweenMethod(Callable.From<float>(v => label.Text = string.Format(format, Mathf.RoundToInt(v))), (float)from, (float)to, duration).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        return tw;
    }

    /// <summary>Await a delay on a node's tree (returns at once if the node left the tree).</summary>
    public static async Task Wait(Node n, float seconds)
    {
        if (seconds <= 0 || !n.IsInsideTree()) return;
        await n.ToSignal(n.GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
    }

    public static async Task NextFrame(Node n)
    {
        if (!n.IsInsideTree()) return;
        await n.ToSignal(n.GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}

/// <summary>
/// The tiny localisation table: flat key → string JSON files at <c>res://ui/strings.{lang}.json</c> (plus any
/// <c>res://ui/strings.*.{lang}.json</c> fragments). <c>Loc.T("combat.end_turn")</c>; missing keys fall back to
/// English, then to the key itself so gaps are visible. Game content (narration, names) arrives already in the
/// play language and never passes through here.
/// </summary>
public static class Loc
{
    static readonly Dictionary<string, Dictionary<string, string>> Tables = new();
    static string _lang = "en";
    public static event Action? Changed;
    public static readonly string[] Languages = { "en", "es" };

    public static string Language
    {
        get => _lang;
        set { if (_lang == value) return; _lang = value; Changed?.Invoke(); }
    }

    static Dictionary<string, string> Table(string lang)
    {
        if (Tables.TryGetValue(lang, out var t)) return t;
        t = new Dictionary<string, string>();
        var files = new List<string> { $"res://ui/strings.{lang}.json" };
        using (var dir = DirAccess.Open("res://ui"))
            if (dir != null)
                foreach (var f in dir.GetFiles())
                    if (f.StartsWith("strings.") && f.EndsWith($".{lang}.json") && f != $"strings.{lang}.json") files.Add("res://ui/" + f);
        foreach (var path in files)
        {
            if (!FileAccess.FileExists(path)) continue;
            try
            {
                var doc = JsonSerializer.Deserialize<Dictionary<string, string>>(FileAccess.GetFileAsString(path));
                if (doc != null) foreach (var kv in doc) t[kv.Key] = kv.Value;
            }
            catch (Exception e) { GD.PushWarning($"Loc: {path}: {e.Message}"); }
        }
        return Tables[lang] = t;
    }

    public static string T(string key)
    {
        if (Table(_lang).TryGetValue(key, out var s)) return s;
        if (_lang != "en" && Table("en").TryGetValue(key, out s)) return s;
        return key;
    }

    public static string T(string key, params object[] args)
    {
        try { return string.Format(T(key), args); } catch (FormatException) { return T(key); }
    }

    public static bool Has(string key) => Table(_lang).ContainsKey(key) || Table("en").ContainsKey(key);

    /// <summary>Drop cached tables (after editing the files in a running game).</summary>
    public static void Reload() { Tables.Clear(); Changed?.Invoke(); }
}
