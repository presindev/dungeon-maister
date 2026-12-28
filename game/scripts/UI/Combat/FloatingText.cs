using System;
using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Floating combat text anchored to points in the 3D world.
///
/// Spec
/// - One full-rect, input-transparent layer under the HUD panels. <see cref="Spawn"/> takes a world position
///   (usually just above a creature's head) and a <see cref="FloatingTextVm"/>; the layer re-projects every
///   live text through the viewport's current <see cref="Camera3D"/> each frame, so texts stay with their
///   creature while the camera moves, and are skipped while the point is behind the camera.
/// - Kinds and look (colour is never the only cue: every kind has its own wording, sign or icon):
///   Damage   "9" + the damage-type icon, colour by type (<see cref="UiTheme.DamageColor"/>); 26 px, crits 38 px
///            with a brief scale punch and a "CRIT" caption above.
///   Heal     "+7" with the healing icon, green.
///   Miss     "MISS" small caps, dim parchment, drifts sideways.     Crit   "CRITICAL" gold (no number).
///   Save     "SAVED" verdigris.     Resisted   "RESISTED" steel, smaller.
///   ConditionGained   condition icon + name in caps, violet.   ConditionLost   the same struck through, dim.
///   Xp       "+50 XP" brass.     Note   free text (e.g. "Concentration broken").
/// - Motion: pop in over 0.12 s (overshoot), rise 46 px over the 1.5 s life with ease-out, fade during the last
///   35 %. Reduced motion: no rise or pop, a plain 1.2 s hold then cut.
/// - Stacking: texts spawned within 0.7 s near the same screen point take successive lanes (stacked by their own height,
///   alternating a few px left/right) so a hit that deals two damage types plus a condition reads as a short
///   column instead of a pile. Each lane also starts 0.09 s after the previous one.
/// - Dark outline on everything for legibility over any scene; audio hook <c>combat.float.&lt;kind&gt;</c>.
/// </summary>
public partial class FloatingTextLayer : Control
{
    sealed class Item
    {
        public Vector3 World; public FloatingTextVm Vm = null!;
        public float Age, Life = 1.5f, Delay; public int Lane; public string Text = ""; public string Icon = ""; public Color Color; public int Size; public bool Caps, Strike;
        public Vector2 LastScreen; public float Offset;
    }

    readonly List<Item> _items = new();
    /// <summary>Camera to project through; null = the viewport's current 3D camera.</summary>
    public Camera3D? Camera { get; set; }

    public FloatingTextLayer()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        SetProcess(false);
    }

    public int LiveCount => _items.Count;

    public void Spawn(Vector3 worldPos, FloatingTextVm vm)
    {
        var it = new Item { World = worldPos, Vm = vm };
        switch (vm.Kind)
        {
            case FloatingTextKind.Damage:
                it.Text = vm.Text != "" ? vm.Text : vm.Amount.ToString();
                it.Color = UiTheme.DamageColor(vm.DamageType); it.Icon = Icons.Has(vm.DamageType) ? vm.DamageType : ""; it.Size = vm.Crit ? 38 : 26;
                break;
            case FloatingTextKind.Heal:
                it.Text = vm.Text != "" ? vm.Text : "+" + vm.Amount; it.Color = UiTheme.Success; it.Icon = "healing"; it.Size = 26; break;
            case FloatingTextKind.Miss:
                it.Text = vm.Text != "" ? vm.Text : Loc.T("combat.float.miss"); it.Color = UiTheme.TextDim; it.Size = 19; it.Caps = true; break;
            case FloatingTextKind.Crit:
                it.Text = vm.Text != "" ? vm.Text : Loc.T("combat.float.crit"); it.Color = UiTheme.Crit; it.Size = 22; it.Caps = true; break;
            case FloatingTextKind.Save:
                it.Text = vm.Text != "" ? vm.Text : Loc.T("combat.float.saved"); it.Color = UiTheme.Verdigris.Lightened(0.15f); it.Size = 18; it.Caps = true; break;
            case FloatingTextKind.Resisted:
                it.Text = vm.Text != "" ? vm.Text : Loc.T("combat.float.resisted"); it.Color = UiTheme.Steel; it.Size = 15; it.Caps = true; break;
            case FloatingTextKind.ConditionGained:
                it.Text = vm.Text; it.Color = UiTheme.Violet.Lightened(0.25f); it.Icon = Icons.Has(vm.DamageType) ? vm.DamageType : ""; it.Size = 17; it.Caps = true; break;
            case FloatingTextKind.ConditionLost:
                it.Text = vm.Text; it.Color = UiTheme.TextDim; it.Icon = Icons.Has(vm.DamageType) ? vm.DamageType : ""; it.Size = 15; it.Caps = true; it.Strike = true; break;
            case FloatingTextKind.Xp:
                it.Text = vm.Text != "" ? vm.Text : $"+{vm.Amount} XP"; it.Color = UiTheme.BrassBright; it.Size = 20; it.Caps = true; break;
            default:
                it.Text = vm.Text; it.Color = UiTheme.Text; it.Size = 17; break;
        }
        if (Motion.Reduced) it.Life = 1.2f;
        // lane: count recent texts near the same screen point
        var cam = Camera ?? GetViewport()?.GetCamera3D();
        var sp = cam != null ? cam.UnprojectPosition(worldPos) : Vector2.Zero;
        int lane = 0; float offset = 0;
        foreach (var o in _items)
            if (o.Age - o.Delay < 0.7f && o.LastScreen.DistanceTo(sp) < 70)
            {
                lane = Math.Max(lane, o.Lane + 1);
                offset = Math.Max(offset, o.Offset + o.Size * 0.5f + it.Size * 0.5f + 5 + (o.Vm.Kind == FloatingTextKind.Damage && o.Vm.Crit ? 16 : 0));
            }
        it.Lane = lane; it.Offset = offset; it.Delay = lane * 0.09f; it.LastScreen = sp;
        _items.Add(it);
        UiServices.PlaySound("combat.float." + vm.Kind.ToString().ToLowerInvariant());
        SetProcess(true);
    }

    public void Clear() { _items.Clear(); QueueRedraw(); }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            _items[i].Age += d;
            if (_items[i].Age - _items[i].Delay >= _items[i].Life) _items.RemoveAt(i);
        }
        if (_items.Count == 0) SetProcess(false);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var cam = Camera ?? GetViewport()?.GetCamera3D();
        if (cam == null) return;
        var origin = GetGlobalTransformWithCanvas().Origin;
        foreach (var it in _items)
        {
            float t = (it.Age - it.Delay) / it.Life;
            if (t < 0 || cam.IsPositionBehind(it.World)) continue;
            var sp = cam.UnprojectPosition(it.World) - origin;
            it.LastScreen = sp + origin;
            bool reduced = Motion.Reduced;
            float rise = reduced ? 0 : 46f * (1 - Mathf.Pow(1 - t, 3));
            float alpha = reduced ? 1 : t > 0.65f ? 1 - (t - 0.65f) / 0.35f : 1;
            float age = it.Age - it.Delay;
            float scale = reduced ? 1 : age < 0.12f ? Mathf.Lerp(0.5f, it.Vm.Crit ? 1.35f : 1.15f, age / 0.12f) : Mathf.Lerp(it.Vm.Crit ? 1.35f : 1.15f, 1f, Mathf.Clamp((age - 0.12f) / 0.18f, 0, 1));
            float side = it.Lane == 0 ? 0 : (it.Lane % 2 == 1 ? 14 : -14);
            if (it.Vm.Kind == FloatingTextKind.Miss && !reduced) side += 22 * t;
            var p = sp + new Vector2(side, -rise - it.Offset);
            int fs = Mathf.RoundToInt(it.Size * scale);
            bool number = it.Vm.Kind is FloatingTextKind.Damage or FloatingTextKind.Heal;
            var font = number ? UiTheme.Display(700) : it.Caps ? UiTheme.Display(700, 2) : UiTheme.Body(700);
            string text = it.Caps ? it.Text.ToUpperInvariant() : it.Text;
            var ts = font.GetStringSize(text, HorizontalAlignment.Left, -1, fs);
            float iconSize = it.Icon != "" ? fs * 0.82f : 0;
            float total = ts.X + (iconSize > 0 ? iconSize + 4 : 0);
            float x = p.X - total / 2f;
            var col = it.Color.A(alpha);
            var shade = UiTheme.Night0.A(0.9f * alpha);
            if (iconSize > 0)
            {
                var ir = new Rect2(x, p.Y - iconSize / 2f, iconSize, iconSize);
                var tex = Icons.Get(it.Icon);
                foreach (var o in new[] { new Vector2(-1.5f, 0), new Vector2(1.5f, 0), new Vector2(0, -1.5f), new Vector2(0, 1.5f) })
                    DrawTextureRect(tex, new Rect2(ir.Position + o, ir.Size), false, shade);
                DrawTextureRect(tex, ir, false, col);
                x += iconSize + 4;
            }
            var pos = new Vector2(x, p.Y - ts.Y / 2f + font.GetAscent(fs));
            DrawStringOutline(font, pos, text, HorizontalAlignment.Left, -1, fs, Mathf.Max(4, fs / 4), shade);
            DrawString(font, pos, text, HorizontalAlignment.Left, -1, fs, col);
            if (it.Strike) DrawLine(new Vector2(x - 2, p.Y + 1), new Vector2(x + ts.X + 2, p.Y + 1), col, 1.5f, true);
            if (it.Vm.Kind == FloatingTextKind.Damage && it.Vm.Crit)
            {
                var cf = UiTheme.Display(700, 3);
                string crit = Loc.T("combat.float.crit").ToUpperInvariant();
                var cs = cf.GetStringSize(crit, HorizontalAlignment.Left, -1, 12);
                var cp = new Vector2(p.X - cs.X / 2f, p.Y - ts.Y / 2f - 4);
                DrawStringOutline(cf, cp, crit, HorizontalAlignment.Left, -1, 12, 4, shade);
                DrawString(cf, cp, crit, HorizontalAlignment.Left, -1, 12, UiTheme.Crit.A(alpha));
            }
        }
    }
}
