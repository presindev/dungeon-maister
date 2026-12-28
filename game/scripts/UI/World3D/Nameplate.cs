using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Name over a creature's head: an attitude lozenge, the name in small capitals, an optional role line, a banded
/// health bar for creatures whose state the party can judge (never numbers), and condition icons. Drawn directly,
/// with a dark outline instead of a box so it sits lightly on the world.
/// </summary>
public partial class Nameplate : Control, IWorldAnchored
{
    NameplateVm _vm = new("", "");
    float _nameW, _roleW;
    const int NameSize = 13, RoleSize = 12;
    static readonly Color[] BandColors = { new("#6b6b6b"), new("#c9453b"), new("#dd7a3a"), new("#d9b54a"), new("#7cc29a") };

    public NameplateVm Model => _vm;

    public Nameplate() { MouseFilter = MouseFilterEnum.Ignore; }

    public void SetModel(NameplateVm vm)
    {
        _vm = vm;
        var nf = UiTheme.Display(700, 1);
        _nameW = nf.GetStringSize(vm.Name.ToUpperInvariant(), HorizontalAlignment.Left, -1, NameSize).X;
        _roleW = vm.Role == "" ? 0 : UiTheme.BodyItalic().GetStringSize(vm.Role, HorizontalAlignment.Left, -1, RoleSize).X;
        float w = Mathf.Max(Mathf.Max(_nameW + 22, _roleW), 84) + 28;
        float h = 20 + (vm.Role != "" ? 15 : 0) + (vm.HpBand >= 0 ? 10 : 0) + (vm.ConditionIds is { Count: > 0 } ? 20 : 0);
        Size = new Vector2(w, h);
        QueueRedraw();
    }

    public void PlaceAt(Vector2 point, Vector2 screen)
    {
        var p = new Vector2(point.X - Size.X / 2f, point.Y - Size.Y);
        p.X = Mathf.Clamp(p.X, 4, Mathf.Max(4, screen.X - Size.X - 4));
        p.Y = Mathf.Clamp(p.Y, 4, Mathf.Max(4, screen.Y - Size.Y - 4));
        Position = p.Round();
    }

    public override void _Draw()
    {
        var att = UiTheme.AttitudeColor(_vm.Attitude);
        bool strong = _vm.Selected || _vm.Hovered;
        var nameCol = _vm.Selected ? UiTheme.BrassBright : _vm.Attitude == "hostile" ? new Color("#f3c9c2") : UiTheme.Text;
        if (!strong) nameCol = nameCol.A(0.92f);
        var nf = UiTheme.Display(700, 1);
        string name = _vm.Name.ToUpperInvariant();
        float cx = Size.X / 2f, y = 0;
        float total = _nameW + 16;
        float x = cx - total / 2f;
        // attitude lozenge
        var d = new Vector2(x + 5, y + 10);
        var loz = new[] { d + new Vector2(-5, 0), d + new Vector2(0, -5), d + new Vector2(5, 0), d + new Vector2(0, 5) };
        DrawColoredPolygon(new[] { d + new Vector2(-7, 0), d + new Vector2(0, -7), d + new Vector2(7, 0), d + new Vector2(0, 7) }, Colors.Black.A(0.75f));
        DrawColoredPolygon(loz, att);
        var np = new Vector2(x + 16, y + 10 - nf.GetHeight(NameSize) / 2f + nf.GetAscent(NameSize));
        DrawStringOutline(nf, np, name, HorizontalAlignment.Left, -1, NameSize, 5, Colors.Black.A(0.8f));
        DrawString(nf, np, name, HorizontalAlignment.Left, -1, NameSize, nameCol);
        if (_vm.Selected)
        {
            // brass brackets either side
            float l = x - 8, r = x + total + 8, t = y + 3, b = y + 17;
            var c = UiTheme.BrassBright;
            DrawPolyline(new[] { new Vector2(l + 4, t), new Vector2(l, t), new Vector2(l, b), new Vector2(l + 4, b) }, c, 1.5f, true);
            DrawPolyline(new[] { new Vector2(r - 4, t), new Vector2(r, t), new Vector2(r, b), new Vector2(r - 4, b) }, c, 1.5f, true);
        }
        y += 20;
        if (_vm.Role != "")
        {
            var rf = UiTheme.BodyItalic();
            var rp = new Vector2(cx - _roleW / 2f, y - 2 + rf.GetAscent(RoleSize));
            DrawStringOutline(rf, rp, _vm.Role, HorizontalAlignment.Left, -1, RoleSize, 4, Colors.Black.A(0.75f));
            DrawString(rf, rp, _vm.Role, HorizontalAlignment.Left, -1, RoleSize, UiTheme.TextDim);
            y += 15;
        }
        if (_vm.HpBand >= 0)
        {
            const float seg = 15, gap = 2, hgt = 5;
            float w = seg * 4 + gap * 3, bx = cx - w / 2f;
            DrawRect(new Rect2(bx - 2, y + 1, w + 4, hgt + 4), Colors.Black.A(0.7f));
            var col = BandColors[Mathf.Clamp(_vm.HpBand, 0, 4)];
            for (int i = 0; i < 4; i++)
                DrawRect(new Rect2(bx + i * (seg + gap), y + 3, seg, hgt), i < _vm.HpBand ? col : UiTheme.Night3);
            y += 10;
        }
        if (_vm.ConditionIds is { Count: > 0 } conds)
        {
            const float s = 16, g = 3;
            float w = conds.Count * (s + g) - g, ix = cx - w / 2f;
            foreach (var id in conds)
            {
                DrawCircle(new Vector2(ix + s / 2, y + 2 + s / 2), s / 2 + 1.5f, Colors.Black.A(0.7f), true, -1, true);
                DrawTextureRect(Icons.Get(id), new Rect2(ix + 1.5f, y + 3.5f, s - 3, s - 3), false, UiTheme.BrassBright);
                ix += s + g;
            }
        }
    }

    public override void _Ready() { TextureFilter = TextureFilterEnum.LinearWithMipmaps; }
}
