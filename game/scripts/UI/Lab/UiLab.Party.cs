using System;
using System.Linq;
using System.Threading.Tasks;
using DmGame.Actors;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    async Task EnsureChaplainPortrait()
    {
        if (_portraits.ContainsKey(Mock.ChaplainId)) return;
        try { _portraits[Mock.ChaplainId] = await PortraitStudio.Get(this).RenderKind("cleric", 77, 256, PortraitMood.Party); }
        catch (Exception e) { GD.PushWarning("chaplain portrait: " + e.Message); }
    }

    async Task<PartyBar> AddPartyBar()
    {
        await EnsureChaplainPortrait();
        var bar = Add(new PartyBar { Position = new Vector2(16, 16) });
        bar.SetModel(Mock.PartyBar());
        bar.MemberSelected += id => GD.Print("MemberSelected " + id);
        bar.MemberOpened += id => GD.Print("MemberOpened " + id);
        bar.LevelUpRequested += id => GD.Print("LevelUpRequested " + id);
        return bar;
    }

    /// <summary>Party bar: four members in varied states, with one condition tooltip pinned.</summary>
    [LabState("party-bar")]
    async Task PartyBarState()
    {
        var bar = await AddPartyBar();
        await Frames(3);
        var card = bar.CardOf(Mock.ChaplainId)!;
        Tooltips.ShowFor(card.PortraitControl, card.GlobalPosition + new Vector2(124, 6));
    }

    /// <summary>Party bar after a hit: HP glides and the portrait flashes (motion check, shot mid-way).</summary>
    [LabState("party-bar-hit")]
    async Task PartyBarHit()
    {
        var bar = await AddPartyBar();
        await Wait(0.5f);
        var vm = Mock.PartyBar().Members[0];
        bar.UpdateMember(vm with { Hp = 11, TempHp = 0 });
        await Wait(0.25f);
        await Shot("ui-party-bar-hit");
    }

    /// <summary>Maren's sheet (fighter 3): attacks tab, then the features tab with one feature expanded.</summary>
    [LabState("party-sheet")]
    async Task PartySheet()
    {
        Dim(0.35f);
        await AddPartyBar();
        var sheet = Add(new CharacterSheetPanel { Position = new Vector2(144, 16) });
        sheet.SetModel(Mock.MarenSheet());
        sheet.SpellInspected += id => GD.Print("SpellInspected " + id);
        sheet.RuleRequested += r => GD.Print("RuleRequested " + r);
        sheet.Closed += () => GD.Print("Closed");
        await Wait(0.6f);
        await Shot("ui-party-sheet");
        sheet.ShowTab("features");
        sheet.ExpandFeature("second_wind");
        sheet.ExpandFeature("improved_critical");
        await Wait(0.3f);
        await Shot("ui-party-sheet-features");
    }

    /// <summary>A caster's sheet (lab-invented cleric 3) on the spells tab with a spell tooltip pinned.</summary>
    [LabState("party-sheet-spells")]
    async Task PartySheetSpells()
    {
        Dim(0.35f);
        await AddPartyBar();
        var sheet = Add(new CharacterSheetPanel { Position = new Vector2(144, 16) });
        sheet.SetModel(Mock.ChaplainSheet());
        sheet.ShowTab("spells");
        await Frames(4);
        var row = FindButton(sheet, "Guiding Bolt");
        if (row != null) Tooltips.ShowFor(row, new Vector2(sheet.Position.X + sheet.Size.X + 14, row.GlobalPosition.Y - 30));
    }

    /// <summary>Maren's inventory with an item tooltip pinned.</summary>
    [LabState("party-inventory")]
    async Task PartyInventory()
    {
        Dim(0.35f);
        await AddPartyBar();
        var inv = Add(new InventoryPanel { Position = new Vector2(144, 16) });
        inv.SetModel(Mock.MarenInventory());
        inv.EquipRequested += (i, s) => GD.Print($"EquipRequested {i} -> {s}");
        inv.UnequipRequested += s => GD.Print("UnequipRequested " + s);
        inv.DropRequested += i => GD.Print("DropRequested " + i);
        inv.ItemActivated += i => GD.Print("ItemActivated " + i);
        inv.ItemInspected += i => GD.Print("ItemInspected " + i);
        inv.Select("potion_healing");
        await Frames(4);
        var cell = inv.CellOf("boots_winterlands");
        if (cell != null) Tooltips.ShowFor(cell, new Vector2(inv.Position.X + inv.Size.X + 14, cell.GlobalPosition.Y - 10));
    }

    /// <summary>Level-up screen for Maren (fighter 3 → 4) with some choices made.</summary>
    [LabState("party-levelup")]
    async Task PartyLevelUp()
    {
        var screen = Add(new LevelUpScreen());
        screen.SetModel(Mock.MarenLevelUp());
        screen.Confirmed += c => GD.Print("Confirmed " + string.Join("; ", c.Picks.Select(kv => kv.Key + "=" + string.Join(",", kv.Value))));
        screen.Cancelled += () => GD.Print("Cancelled");
        await Wait(1.6f);
        screen.Toggle("asi", "str");
        screen.Toggle("asi", "con");
        screen.Toggle("mastery", "battleaxe");
        await Wait(0.6f);
    }

    static Button? FindButton(Node root, string text)
    {
        foreach (var c in root.GetChildren())
        {
            if (c is Button b && b.Text == text) return b;
            var hit = FindButton(c, text);
            if (hit != null) return hit;
        }
        return null;
    }
}
