using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DmGame.Actors;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    readonly Dictionary<string, Node3D> _combatFoes = new();

    /// <summary>Put the mock enemies on the stage next to the party (cleared with the stage).</summary>
    void CombatStageFoes()
    {
        _combatFoes.Clear();
        try
        {
            foreach (var (id, x, z, face) in new[] { ("m.wolf2", 1.1f, -0.9f, 200f), ("m.wolf1", -2.2f, 0.2f, 100f), ("m.tough", 2.4f, 0.3f, -90f) })
            {
                var m = Mock.Actor(id);
                var a = new ActorView();
                Stage.AddChild(a);
                a.ConfigureKind(m.Kind, m.Seed, m.Name);
                a.Position = new Vector3(x * 2f, 0, z * 2f);
                a.RotationDegrees = new Vector3(0, face, 0);
                _combatFoes[id] = a;
            }
        }
        catch (Exception e) { GD.PushWarning("combat foes unavailable: " + e.Message); }
    }

    Vector3 CombatHead(string id, float h = 1.5f) => _combatFoes.TryGetValue(id, out var a) ? a.GlobalPosition + new Vector3(0, h, 0) : HeadOf(id);

    T CombatPlace<T>(T c, Control.LayoutPreset preset, int margin, bool growBegin = false) where T : Control
    {
        Add(c);
        c.SetAnchorsAndOffsetsPreset(preset, Control.LayoutPresetMode.Minsize, margin);
        c.GrowHorizontal = growBegin ? Control.GrowDirection.Begin : Control.GrowDirection.Both;
        c.GrowVertical = preset is Control.LayoutPreset.CenterTop ? Control.GrowDirection.End : Control.GrowDirection.Begin;
        return c;
    }

    (InitiativeRibbon ribbon, ActionBar bar, CombatLog log) CombatHudBase(ActionBarVm barVm, string active = "pc.maren", bool logExpanded = false)
    {
        CombatStageFoes();
        var ribbon = new InitiativeRibbon();
        ribbon.SetModel(Mock.CombatInitiative(active));
        CombatPlace(ribbon, Control.LayoutPreset.CenterTop, 12);
        var bar = new ActionBar();
        bar.SetModel(barVm);
        CombatPlace(bar, Control.LayoutPreset.CenterBottom, 16);
        var log = new CombatLog();
        log.SetModel(Mock.CombatLogMock());
        log.Expanded = logExpanded;
        CombatPlace(log, Control.LayoutPreset.BottomRight, 16, true);
        return (ribbon, bar, log);
    }

    /// <summary>Ribbon + action bar on Maren's turn + collapsed log.</summary>
    [LabState("combat-hud")]
    async Task CombatHud()
    {
        var (ribbon, bar, _) = CombatHudBase(Mock.CombatFighterBar());
        await Frames(3);
        ribbon.Advance("pc.maren");
        _ = bar;
    }

    /// <summary>A caster's bar with the spell flyout open and a pinned tooltip.</summary>
    [LabState("combat-actionbar-spells")]
    async Task CombatSpells()
    {
        var init = Mock.CombatInitiative("npc:umpire");
        var order = new List<CombatantVm>(init.Order);
        order[2] = new("npc:umpire", "Dollock Fullerworth", "npc:umpire", "party", 14, 18, 24, 0, "", true, Concentrating: true, PlayerControlled: true);
        CombatStageFoes();
        var ribbon = new InitiativeRibbon();
        ribbon.SetModel(init with { Order = order });
        CombatPlace(ribbon, Control.LayoutPreset.CenterTop, 12);
        var bar = new ActionBar();
        bar.SetModel(Mock.CombatCasterBar());
        CombatPlace(bar, Control.LayoutPreset.CenterBottom, 16);
        await Frames(3);
        bar.OpenFlyout();
        await Wait(0.5f);
        var slot = bar.SlotControl("magic:guiding_bolt");
        if (slot != null) { var r = slot.GetGlobalRect(); Tooltips.ShowFor(slot, new Vector2(r.End.X + 250, r.Position.Y - 120)); }
    }

    /// <summary>Targeting: banner, preview tip beside the hovered wolf, floating texts.</summary>
    [LabState("combat-target")]
    async Task CombatTarget()
    {
        var (_, _, _) = CombatHudBase(Mock.CombatFighterBar("attack:longsword"));
        var layer = Add(new FloatingTextLayer());
        Root.MoveChild(layer, 0);
        var banner = new TargetBanner();
        banner.SetModel(new TargetPromptVm("attack:longsword", "Longsword", "attack", 2, 5));
        CombatPlace(banner, Control.LayoutPreset.CenterTop, 112);
        await Frames(4);
        var tip = Add(new TargetPreviewTip());
        tip.SetModel(Mock.CombatPreview());
        await Frames(2);
        tip.PlaceNear(Cam.UnprojectPosition(CombatHead("m.wolf2", 0.8f)), 60);
        // one of each kind, over different heads, plus a stacked column on the bailiff
        layer.Spawn(CombatHead("m.wolf1", 1.5f), new FloatingTextVm(FloatingTextKind.Damage, 14, "slashing", true));
        layer.Spawn(CombatHead("m.wolf1", 1.5f), new FloatingTextVm(FloatingTextKind.Damage, 5, "fire"));
        layer.Spawn(CombatHead("m.wolf1", 1.5f), new FloatingTextVm(FloatingTextKind.ConditionGained, 0, "burning", false, "Burning"));
        layer.Spawn(HeadOf("npc:warden"), new FloatingTextVm(FloatingTextKind.Miss));
        layer.Spawn(HeadOf("npc:drover"), new FloatingTextVm(FloatingTextKind.Heal, 7));
        layer.Spawn(HeadOf("npc:reedcutter"), new FloatingTextVm(FloatingTextKind.Save));
        layer.Spawn(HeadOf("pc.maren") + new Vector3(0, 0.3f, 0), new FloatingTextVm(FloatingTextKind.Xp, 50));
        layer.Spawn(HeadOf("npc:barge_mother"), new FloatingTextVm(FloatingTextKind.ConditionLost, 0, "frightened", false, "Frightened"));
        await Wait(0.7f);
        await Shot("ui-combat-target");
    }

    /// <summary>A reaction window on the enemy's turn.</summary>
    [LabState("combat-reaction")]
    async Task CombatReaction()
    {
        CombatHudBase(new ActionBarVm("m.tough", "Company Bailiff", "m.tough", ActionBarMode.OtherTurn), "m.tough");
        var prompt = new ReactionPrompt();
        prompt.SetModel(Mock.CombatReaction());
        Add(prompt);
        prompt.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center, Control.LayoutPresetMode.Minsize);
        prompt.Position -= new Vector2(0, 150);
        await Frames(2);
    }

    /// <summary>Expanded log with one entry opened to its dice breakdown.</summary>
    [LabState("combat-log")]
    async Task CombatLogState()
    {
        var (_, _, log) = CombatHudBase(Mock.CombatFighterBar(), "pc.maren", true);
        await Frames(3);
        log.ToggleEntry("l10", true);
        await Frames(3);
    }

    /// <summary>Not the player's turn: status plate, ribbon on the wolf, turn banner.</summary>
    [LabState("combat-enemy-turn")]
    async Task CombatEnemyTurn()
    {
        var (ribbon, _, _) = CombatHudBase(new ActionBarVm("m.wolf2", "Grey Wolf", "m.wolf2", ActionBarMode.OtherTurn, ReactionAvailable: true), "m.wolf2");
        await Frames(3);
        ribbon.Advance("m.wolf2");
        var layer = Add(new FloatingTextLayer());
        Root.MoveChild(layer, 0);
        layer.Spawn(HeadOf("pc.maren"), new FloatingTextVm(FloatingTextKind.Miss));
        await Wait(0.6f);
    }

    /// <summary>Turn-start banner and the "waiting for the DM" plate.</summary>
    [LabState("combat-banner")]
    async Task CombatBannerState()
    {
        CombatHudBase(new ActionBarVm("pc.maren", "Maren Holt", "pc.maren", ActionBarMode.WaitingForDm), "pc.maren");
        var banner = new CombatBanner();
        Add(banner);
        banner.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center, Control.LayoutPresetMode.Minsize);
        banner.Position -= new Vector2(0, 170);
        banner.Play(new CombatBannerVm(Loc.T("combat.banner.your_turn"), "Maren Holt — the Grey Wolf is down in the snow at your feet", "turn", "attack"), 3f);
        await Wait(0.8f);
    }
}
