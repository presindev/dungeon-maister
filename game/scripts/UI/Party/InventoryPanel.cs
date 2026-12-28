using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Inventory window (900×760, sibling of the sheet): paper-doll equip slots, coins and load on the left;
/// category filter, item grid and the selected item's detail with its actions on the right.
/// The panel only raises requests; the session decides and sends a new <see cref="InventoryVm"/>.
/// Keyboard: arrows move in the grid, Enter uses/equips, Delete asks to drop, Esc closes, C opens the sheet.
/// </summary>
public partial class InventoryPanel : CharacterWindow
{
    public event Action? Closed;
    /// <summary>Double click / Enter / "Use" on an item that is usable (drink, read, light…).</summary>
    public event Action<string>? ItemActivated;
    public event Action<string, string>? EquipRequested;
    public event Action<string>? UnequipRequested;
    public event Action<string>? DropRequested;
    /// <summary>"Inspect": open the full rule card of the item.</summary>
    public event Action<string>? ItemInspected;
    public event Action<string>? SheetRequested;

    public static readonly string[] Categories = { "all", "weapon", "armor", "potion", "scroll", "gear", "treasure", "quest_item" };
    public static readonly string[] SlotOrder = { "head", "cloak", "armor", "hands", "amulet", "ring1", "ring2", "feet", "main_hand", "off_hand", "ammo" };

    InventoryVm? _vm;
    string _filter = "all";
    string? _selected;
    TabStrip _tabs = null!;
    GridContainer _grid = null!;
    VBoxContainer _detail = null!;
    Label _filterLabel = null!;
    readonly Dictionary<string, ItemCell> _slotCells = new();
    readonly Dictionary<string, ItemCell> _itemCells = new();

    public InventoryPanel()
    {
        AddHeaderButton("sheet", new Tip(Loc.T("party.sheet"), "", "C"), () => { if (_vm != null) SheetRequested?.Invoke(_vm.OwnerId); });
    }

    protected override void OnClosed() => Closed?.Invoke();

    /// <summary>The grid cell of an item (tooltip anchor for the lab and for tutorials).</summary>
    public Control? CellOf(string itemId) => _itemCells.GetValueOrDefault(itemId);

    public void Select(string? itemId) { _selected = itemId; RefreshSelection(); FillDetail(); }

    public void SetFilter(string category) { _filter = category; _tabs?.Select(category, false); FillGrid(); }

    public void SetModel(InventoryVm vm)
    {
        _vm = vm;
        if (_selected != null && vm.Items.All(i => i.Id != _selected)) _selected = null;
        _selected ??= vm.Items.FirstOrDefault()?.Id;
        Portrait.Texture = UiServices.Portrait(vm.PortraitKey);
        Portrait.FallbackName = vm.OwnerName;
        Portrait.QueueRedraw();
        NameLabel.Text = vm.OwnerName;
        LineLabel.Text = $"{Loc.T("party.inventory")} · {vm.OwnerLine}".ToUpperInvariant();

        PartyUi.Clear(Body);
        var cols = UiKit.HBox(18).Expand(true, true);
        Body.AddChild(cols);
        cols.AddChild(BuildLeft(vm));
        cols.AddChild(new VSeparator());
        cols.AddChild(BuildRight(vm));
        FillGrid();
    }

    // ── Left: paper doll, coins, load ──────────────────────────────────────────────────────────────────────
    Control BuildLeft(InventoryVm vm)
    {
        var v = UiKit.VBox(UiTheme.S3).MinSize(330, 0);
        v.AddChild(PartyUi.Section(Loc.T("party.equipped")));
        const float S = 60, W = 330;
        var doll = new PaperDoll { CustomMinimumSize = new Vector2(W, 338) };
        _slotCells.Clear();
        var pos = new Dictionary<string, Vector2>
        {
            ["head"] = new(14, 0), ["cloak"] = new(14, 68), ["armor"] = new(14, 136), ["hands"] = new(14, 204),
            ["amulet"] = new(W - 14 - S, 0), ["ring1"] = new(W - 14 - S, 68), ["ring2"] = new(W - 14 - S, 136), ["feet"] = new(W - 14 - S, 204),
            ["main_hand"] = new(W / 2 - S * 1.5f - 10, 276), ["off_hand"] = new(W / 2 - S / 2, 276), ["ammo"] = new(W / 2 + S / 2 + 10, 276),
        };
        var figure = new PortraitFrame(150, UiServices.Portrait(vm.PortraitKey), vm.OwnerName, PortraitShape.Tile) { Position = new Vector2(W / 2 - 75, 6), Size = new Vector2(150, 150), Ring = UiTheme.BrassDim, RingWidth = 1.5f };
        doll.AddChild(figure);
        var mid = UiKit.HBox(6);
        mid.Position = new Vector2(W / 2 - 75, 166); mid.Size = new Vector2(150, 62);
        mid.AddChild(PartyUi.StatTile(Loc.T("party.ac"), vm.Ac.ToString(), "ac", new Tip(Loc.T("party.ac.long"), "", "", "SRD 5.2.1 p. 7", "ac"), null, 60).Expand());
        var att = new Frame(FrameStyle.Inset, 6, 6).Expand();
        var av = UiKit.VBox(7);
        av.Alignment = BoxContainer.AlignmentMode.Center;
        av.AddChild(new Pips(vm.AttunementMax, vm.AttunedCount, PipShape.Diamond, UiTheme.Violet, 12) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter });
        var al = UiKit.Caps(Loc.T("party.attuned.short"), null, true);
        al.AddThemeFontSizeOverride("font_size", 10);
        al.HorizontalAlignment = HorizontalAlignment.Center;
        av.AddChild(al);
        att.AddChild(av);
        UiKit.Tip(att, new Tip(Loc.T("party.attunement"), Loc.T("party.attunement.tip", vm.AttunedCount, vm.AttunementMax), "", "SRD 5.2.1 p. 102"));
        mid.AddChild(att);
        doll.AddChild(mid);
        foreach (var slot in SlotOrder)
        {
            var sv = vm.Slots.FirstOrDefault(s => s.Slot == slot);
            var item = sv?.ItemId == null ? null : vm.Items.FirstOrDefault(i => i.Id == sv.ItemId);
            var cell = new ItemCell(S) { Position = pos[slot], Item = item, GhostIcon = PartyIcons.Slot(slot), ShowEquippedMark = false };
            string slotName = Loc.T("party.slot." + slot);
            UiKit.Tip(cell, item != null ? ItemTip(item, slotName) : new Tip(slotName, "", Loc.T("party.slot.empty")));
            cell.Pressed += () => { if (item != null) Select(item.Id); };
            cell.Activated += () => { if (item != null) UnequipRequested?.Invoke(slot); };
            doll.AddChild(cell);
            _slotCells[slot] = cell;
        }
        v.AddChild(doll);
        v.AddChild(UiKit.Spacer());

        v.AddChild(PartyUi.Section(Loc.T("party.coins")));
        var coins = UiKit.HBox(6);
        foreach (var (id, n, col) in new[] { ("pp", vm.Coins.Pp, new Color("#d5dde8")), ("gp", vm.Coins.Gp, new Color("#e9c45c")), ("ep", vm.Coins.Ep, new Color("#b9c7a0")), ("sp", vm.Coins.Sp, new Color("#b9bcc4")), ("cp", vm.Coins.Cp, new Color("#c98650")) })
        {
            var f = new Frame(FrameStyle.Inset, 4, 5).Expand();
            var h = UiKit.HBox(3);
            h.Alignment = BoxContainer.AlignmentMode.Center;
            h.AddChild(UiKit.Icon("coin", 14, n > 0 ? col : col.Darkened(0.5f)));
            var l = UiKit.Label(n.ToString(), TextStyle.Body, n > 0 ? UiTheme.Text : UiTheme.TextFaint);
            l.AddThemeFontOverride("font", UiTheme.Body(700));
            l.AddThemeFontSizeOverride("font_size", 16);
            h.AddChild(l);
            var unit = UiKit.Caps(id, n > 0 ? col.Darkened(0.15f) : UiTheme.TextFaint);
            unit.AddThemeFontSizeOverride("font_size", 10);
            h.AddChild(unit);
            f.AddChild(h);
            UiKit.Tip(f, new Tip(Loc.T("party.coin." + id), Loc.T("party.coin." + id + ".tip"), "", "SRD 5.2.1 p. 89", "coin"));
            coins.AddChild(f);
        }
        v.AddChild(coins);

        var loadHead = UiKit.HBox(UiTheme.S2);
        loadHead.AddChild(UiKit.Caps(Loc.T("party.carried")));
        loadHead.AddChild(UiKit.Spacer());
        loadHead.AddChild(UiKit.Label($"{vm.WeightLb:0.#} / {vm.CapacityLb:0} lb", TextStyle.Small, vm.WeightLb > vm.CapacityLb ? UiTheme.Failure : UiTheme.TextDim));
        v.AddChild(loadHead);
        var load = new Bar { Fill = vm.WeightLb > vm.CapacityLb ? UiTheme.Failure : UiTheme.BrassDim, CustomMinimumSize = new Vector2(0, 8), MouseFilter = MouseFilterEnum.Pass };
        load.Set(vm.WeightLb, vm.CapacityLb, 0, false);
        UiKit.Tip(load, new Tip(Loc.T("party.carried"), Loc.T("party.carried.tip"), "", "SRD 5.2.1 p. 178"));
        v.AddChild(load);
        return v;
    }

    // ── Right: filter, grid, detail ────────────────────────────────────────────────────────────────────────
    Control BuildRight(InventoryVm vm)
    {
        var v = UiKit.VBox(UiTheme.S2).Expand(true, true);
        var top = UiKit.HBox(UiTheme.S2);
        _tabs = new TabStrip();
        foreach (var c in Categories)
        {
            int count = c == "all" ? vm.Items.Count : vm.Items.Count(i => i.Category == c);
            var b = _tabs.AddTab(c, "", c, new Tip(Loc.T("party.cat." + c), "", Loc.T("party.items.count", count)));
            b.CustomMinimumSize = new Vector2(40, 34);
            b.IconAlignment = HorizontalAlignment.Center;
            b.AddThemeConstantOverride("icon_max_width", 20);
            foreach (var s in new[] { "normal", "hover", "pressed" })
            {
                var sb = (StyleBoxFlat)UiTheme.Theme.GetStylebox(s, "ButtonTab").Duplicate();
                sb.ContentMarginLeft = sb.ContentMarginRight = 6; sb.ContentMarginTop = sb.ContentMarginBottom = 5;
                b.AddThemeStyleboxOverride(s, sb);
            }
            if (count == 0 && c != "all") b.Modulate = new Color(1, 1, 1, 0.45f);
        }
        _tabs.Select(_filter, false);
        _tabs.Selected += id => { _filter = id; UiServices.PlaySound("ui.tab"); FillGrid(); };
        top.AddChild(_tabs);
        top.AddChild(UiKit.Spacer());
        _filterLabel = UiKit.Caps("", null, true);
        _filterLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        top.AddChild(_filterLabel);
        v.AddChild(top);

        _grid = new GridContainer { Columns = 6 };
        _grid.AddThemeConstantOverride("h_separation", 8); _grid.AddThemeConstantOverride("v_separation", 8);
        var scroll = UiKit.Scroll(UiKit.Margin(_grid, 2, 4, 10, 4));
        v.AddChild(scroll);

        var det = new Frame(FrameStyle.Inset, 14, 12) { CustomMinimumSize = new Vector2(0, 178) };
        _detail = UiKit.VBox(6);
        det.AddChild(_detail);
        v.AddChild(det);
        return v;
    }

    void FillGrid()
    {
        if (_vm == null || _grid == null) return;
        PartyUi.Clear(_grid);
        _itemCells.Clear();
        var items = _vm.Items.Where(i => _filter == "all" || i.Category == _filter).ToList();
        _filterLabel.Text = $"{Loc.T("party.cat." + _filter)} · {items.Count}".ToUpperInvariant();
        foreach (var item in items)
        {
            var cell = new ItemCell(70) { Item = item, IsSelected = item.Id == _selected };
            UiKit.Tip(cell, ItemTip(item));
            cell.Pressed += () => Select(item.Id);
            cell.Activated += () => Primary(item);
            cell.DeletePressed += () => DropRequested?.Invoke(item.Id);
            _grid.AddChild(cell);
            _itemCells[item.Id] = cell;
        }
        int min = Math.Max(24, (items.Count + 5) / 6 * 6);
        for (int i = items.Count; i < min; i++) _grid.AddChild(new ItemCell(70) { FocusMode = FocusModeEnum.None });
        if (_selected == null || items.All(i => i.Id != _selected)) _selected = items.FirstOrDefault()?.Id ?? _selected;
        RefreshSelection();
        FillDetail();
    }

    void RefreshSelection()
    {
        foreach (var (id, cell) in _itemCells) { cell.IsSelected = id == _selected; cell.QueueRedraw(); }
        foreach (var cell in _slotCells.Values) { cell.IsSelected = cell.Item != null && cell.Item.Id == _selected; cell.QueueRedraw(); }
    }

    void Primary(ItemVm item)
    {
        if (item.EquippedSlot != "") UnequipRequested?.Invoke(item.EquippedSlot);
        else if (item.FitsSlots is { Count: > 0 }) EquipRequested?.Invoke(item.Id, FreeSlot(item));
        else if (item.Usable) ItemActivated?.Invoke(item.Id);
        else ItemInspected?.Invoke(item.Id);
    }

    string FreeSlot(ItemVm item)
    {
        foreach (var s in item.FitsSlots!)
            if (_vm!.Slots.All(x => x.Slot != s || x.ItemId == null)) return s;
        return item.FitsSlots[0];
    }

    void FillDetail()
    {
        if (_detail == null || _vm == null) return;
        PartyUi.Clear(_detail);
        var item = _vm.Items.FirstOrDefault(i => i.Id == _selected);
        if (item == null)
        {
            _detail.AddChild(UiKit.Label(Loc.T("party.items.none"), TextStyle.Small, UiTheme.TextFaint));
            return;
        }
        var rar = PartyUi.RarityColor(item.Rarity);
        var head = UiKit.HBox(UiTheme.S3);
        head.AddChild(UiKit.Icon(item.Icon != "" ? item.Icon : item.Category, 26, rar.Lerp(UiTheme.Text, 0.3f)));
        var title = UiKit.VBox(0).Expand();
        var name = UiKit.Label(item.Quantity > 1 ? $"{item.Name} ×{item.Quantity}" : item.Name, TextStyle.H3, item.Rarity == "common" ? UiTheme.Text : rar);
        title.AddChild(name);
        string sub = item.TypeLine + (item.Rarity != "common" ? " · " + Loc.T("party.rarity." + item.Rarity) : "") + (item.RequiresAttunement ? " · " + (item.Attuned ? Loc.T("party.attuned") : Loc.T("party.needs_attunement")) : "");
        title.AddChild(UiKit.Caps(sub, null, true));
        head.AddChild(title);
        var wv = UiKit.Label($"{item.WeightLb * item.Quantity:0.##} lb · {item.Value}", TextStyle.Small);
        wv.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        head.AddChild(wv);
        _detail.AddChild(head);

        var text = UiKit.Rich(item.RulesText, 15, UiTheme.TextDim);
        text.FitContent = false;
        text.CustomMinimumSize = new Vector2(0, 44);
        text.SizeFlagsVertical = SizeFlags.ExpandFill;
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detail.AddChild(text);

        var foot = UiKit.HBox(UiTheme.S2);
        var chips = UiKit.HBox(5);
        chips.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        foreach (var p in item.Properties.Take(3)) chips.AddChild(UiKit.Chip(p, "", UiTheme.TextDim));
        foot.AddChild(chips);
        foot.AddChild(UiKit.Spacer());
        if (item.EquippedSlot != "") foot.AddChild(Small(UiKit.Button(Loc.T("party.unequip"), ButtonStyle.Normal, "", () => UnequipRequested?.Invoke(item.EquippedSlot))));
        else if (item.FitsSlots is { Count: > 0 }) foot.AddChild(Small(UiKit.Button(Loc.T("party.equip"), ButtonStyle.Primary, "", () => EquipRequested?.Invoke(item.Id, FreeSlot(item)))));
        if (item.Usable) foot.AddChild(Small(UiKit.Button(Loc.T("party.use"), item.FitsSlots is { Count: > 0 } ? ButtonStyle.Normal : ButtonStyle.Primary, "", () => ItemActivated?.Invoke(item.Id))));
        foot.AddChild(Small(UiKit.Button(Loc.T("party.inspect"), ButtonStyle.Ghost, "rule", () => ItemInspected?.Invoke(item.Id))));
        var drop = Small(UiKit.Button(Loc.T("party.drop"), ButtonStyle.Ghost, "", () => DropRequested?.Invoke(item.Id)));
        if (item.Category == "quest_item") { drop.Disabled = true; UiKit.Tip(drop, new Tip(Loc.T("party.drop"), "", "", Loc.T("party.drop.quest"), "", true)); }
        foot.AddChild(drop);
        _detail.AddChild(foot);
    }

    static Button Small(Button b)
    {
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeConstantOverride("icon_max_width", 14);
        return b;
    }

    /// <summary>The rich tooltip of an item (also usable by loot pop-ups and the action bar).</summary>
    public static Tip ItemTip(ItemVm item, string slotName = "")
    {
        var rar = PartyUi.RarityColor(item.Rarity);
        string sub = item.TypeLine + (item.Rarity != "common" ? " · " + Loc.T("party.rarity." + item.Rarity) : "");
        var body = new System.Text.StringBuilder();
        if (item.EquippedSlot != "") body.Append(UiKit.Col("◆ " + Loc.T("party.equipped") + (slotName != "" ? " · " + slotName : ""), UiTheme.BrassBright)).Append('\n');
        if (item.RequiresAttunement) body.Append(UiKit.Col(item.Attuned ? Loc.T("party.attuned") : Loc.T("party.needs_attunement"), UiTheme.Violet)).Append('\n');
        body.Append(item.RulesText);
        if (item.Properties.Count > 0) body.Append("\n\n").Append(UiKit.Col(string.Join(" · ", item.Properties.Select(UiKit.Esc)), UiTheme.Text));
        body.Append("\n\n").Append(UiKit.Col($"{Loc.T("party.weight")} {item.WeightLb:0.##} lb   {Loc.T("party.value")} {UiKit.Esc(item.Value)}", UiTheme.TextDim));
        _ = rar;
        return new Tip(item.Quantity > 1 ? $"{item.Name} ×{item.Quantity}" : item.Name, body.ToString(), sub, item.Citation, item.Icon != "" ? item.Icon : item.Category);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        base._UnhandledKeyInput(e);
        if (!IsVisibleInTree() || _vm == null || e is not InputEventKey { Pressed: true } k) return;
        if (k.Keycode == Key.C) { GetViewport().SetInputAsHandled(); SheetRequested?.Invoke(_vm.OwnerId); }
    }
}

/// <summary>Background of the paper doll: faint threads from each slot to the figure.</summary>
public partial class PaperDoll : Control
{
    public Dictionary<string, Vector2> Anchors { get; } = new();
    public PaperDoll() { MouseFilter = MouseFilterEnum.Ignore; }

}

/// <summary>One square of the item grid or an equip slot: glyph, rarity edge, quantity, marks. Focusable.</summary>
public partial class ItemCell : Control
{
    public event Action? Pressed, Activated, DeletePressed;
    public ItemVm? Item { get; set; }
    /// <summary>Faint icon drawn when the cell is empty (equip slots).</summary>
    public Texture2D? GhostIcon { get; set; }
    public bool IsSelected { get; set; }
    public bool ShowEquippedMark { get; set; } = true;
    bool _hover;

    public ItemCell(float size)
    {
        CustomMinimumSize = Size = new Vector2(size, size);
        FocusMode = FocusModeEnum.All;
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        MouseEntered += () => { _hover = true; QueueRedraw(); if (Item != null) UiServices.PlaySound("ui.hover"); };
        MouseExited += () => { _hover = false; QueueRedraw(); };
        FocusEntered += () => { QueueRedraw(); if (Item != null) Pressed?.Invoke(); };
        FocusExited += QueueRedraw;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
        {
            AcceptEvent();
            if (FocusMode != FocusModeEnum.None) GrabFocus();
            if (Item == null) return;
            UiServices.PlaySound("ui.click");
            if (mb.DoubleClick) Activated?.Invoke(); else Pressed?.Invoke();
        }
        else if (e is InputEventKey { Pressed: true } k && Item != null)
        {
            if (k.Keycode is Key.Enter or Key.KpEnter) { AcceptEvent(); Activated?.Invoke(); }
            else if (k.Keycode is Key.Delete or Key.Backspace) { AcceptEvent(); DeletePressed?.Invoke(); }
        }
    }

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        var rar = Item != null ? PartyUi.RarityColor(Item.Rarity) : UiTheme.BrassDeep;
        DrawRect(r, UiTheme.Night0.A(Item != null ? 0.82f : 0.5f));
        if (Item != null)
        {
            // rarity glow rising from the bottom edge
            float gh = Size.Y * 0.55f;
            var g0 = rar.A(Item.Rarity == "common" ? 0.06f : 0.26f); var g1 = rar.A(0f);
            DrawPolygon(new[] { new Vector2(1, Size.Y - gh), new Vector2(Size.X - 1, Size.Y - gh), new Vector2(Size.X - 1, Size.Y - 1), new Vector2(1, Size.Y - 1) }, new[] { g1, g1, g0, g0 });
            if (_hover) DrawRect(r.Grow(-1), Colors.White.A(0.05f));
            float s = Size.X * 0.56f;
            var tint = Item.Rarity == "common" ? UiTheme.Text : rar.Lerp(UiTheme.Text, 0.45f);
            DrawTextureRect(Icons.Get(Item.Icon != "" ? Item.Icon : Item.Category), new Rect2((Size - new Vector2(s, s)) / 2f - new Vector2(0, 2), new Vector2(s, s)), false, tint);
            var font = UiTheme.Body(700);
            if (Item.Quantity > 1)
            {
                string q = Item.Quantity.ToString();
                var ts = font.GetStringSize(q, HorizontalAlignment.Left, -1, 13);
                var p = new Vector2(Size.X - ts.X - 5, Size.Y - 5);
                DrawStringOutline(font, p, q, HorizontalAlignment.Left, -1, 13, 4, Colors.Black.A(0.8f));
                DrawString(font, p, q, HorizontalAlignment.Left, -1, 13, UiTheme.Text);
            }
            if (ShowEquippedMark && Item.EquippedSlot != "")
            {
                var c = new Vector2(10, 10);
                DrawColoredPolygon(new[] { c + new Vector2(-5.5f, 0), c + new Vector2(0, -5.5f), c + new Vector2(5.5f, 0), c + new Vector2(0, 5.5f) }, UiTheme.BrassBright);
                DrawPolyline(new[] { c + new Vector2(-5.5f, 0), c + new Vector2(0, -5.5f), c + new Vector2(5.5f, 0), c + new Vector2(0, 5.5f), c + new Vector2(-5.5f, 0) }, UiTheme.Night0, 1f, true);
            }
            if (Item.Attuned) DrawCircle(new Vector2(10, Size.Y - 10), 3.5f, UiTheme.Violet, true, -1, true);
            if (Item.IsNew) DrawCircle(new Vector2(Size.X - 9, 9), 3.5f, UiTheme.Ember, true, -1, true);
        }
        else if (GhostIcon != null)
        {
            float s = Size.X * 0.5f;
            DrawTextureRect(GhostIcon, new Rect2((Size - new Vector2(s, s)) / 2f, new Vector2(s, s)), false, UiTheme.Night4);
        }
        var border = IsSelected ? UiTheme.BrassBright : Item != null ? (Item.Rarity == "common" ? UiTheme.BrassDim.A(0.7f) : rar.A(0.85f)) : UiTheme.BrassDeep.A(0.8f);
        DrawRect(r.Grow(-0.5f), border, false, IsSelected ? 2f : 1f);
        if (IsSelected) DrawRect(r.Grow(-3.5f), UiTheme.BrassBright.A(0.25f), false, 1f);
        if (HasFocus()) DrawRect(r.Grow(2f), UiTheme.BrassBright.A(0.9f), false, 1.5f);
    }
}

/// <summary>Equip-slot glyphs the shared icon set lacks (helmet, cloak, amulet, ring), drawn in the same 24-grid stroke style.</summary>
public static class PartyIcons
{
    static readonly Dictionary<string, Texture2D> Cache = new();
    static readonly Dictionary<string, string> Paths = new()
    {
        ["head"] = "M5 14v-3a7 7 0 0 1 14 0v3|M5 14h5.500v5h-3.500a2 2 0 0 1-2-2z|M19 14h-5.500v5h3.500a2 2 0 0 0 2-2z|M12 4v-2|M12 9v10",
        ["cloak"] = "M9 4c1 2 5 2 6 0|M9 4c-1 6-3 11-5 16h16c-2-5-4-10-5-16|M12 7.500v12.500",
        ["amulet"] = "M6 3c0 5 3 8 6 9c3-1 6-4 6-9|M12 12l3 4l-3 4.500l-3-4.500z",
        ["ring"] = "M12 9.500a5.500 5.500 0 1 0 0 11a5.500 5.500 0 0 0 0-11z|M9.500 6l2.500-3l2.500 3l-2.500 3.500z",
    };

    public static Texture2D Slot(string slot)
    {
        string key = slot switch { "ring1" or "ring2" => "ring", _ => slot };
        if (Cache.TryGetValue(key, out var hit)) return hit;
        Texture2D tex;
        if (Paths.TryGetValue(key, out var spec))
        {
            var sb = new System.Text.StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24'>");
            foreach (var part in spec.Split('|')) sb.Append($"<path d='{part}' fill='none' stroke='#fff' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'/>");
            tex = Icons.FromSvg(sb.Append("</svg>").ToString(), 3f, 1f);
        }
        else tex = Icons.Get(key switch { "armor" => "armor", "hands" => "hand", "feet" => "speed", "main_hand" => "weapon", "off_hand" => "shield", "ammo" => "ammo", _ => "dot" });
        return Cache[key] = tex;
    }
}
