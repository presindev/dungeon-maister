using System.Threading.Tasks;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    DiceOverlay DiceSetup(DiceSkin skin = DiceSkin.Bone)
    {
        // a stand-in for the composer, to show the overlay keeps clear of it
        var composer = new Frame(FrameStyle.GlassPlain, 16, 10).MinSize(640, 46);
        composer.AddChild(UiKit.Label("Say or do anything…", TextStyle.Dim, UiTheme.TextFaint));
        composer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom, Control.LayoutPresetMode.Minsize, 24);
        Add(composer);
        return Add(new DiceOverlay { Skin = skin });
    }

    /// <summary>The stakes card waiting for Roll / Think again (high risk, Advantage).</summary>
    [LabState("dice-stakes")]
    async Task DiceStakes()
    {
        var o = DiceSetup();
        await Frames(2);
        o.ShowCheck(Mock.CheckGrag);
        _ = o.AskGoAhead();
    }

    /// <summary>Two dice in the air.</summary>
    [LabState("dice-rolling")]
    async Task DiceRolling()
    {
        var o = DiceSetup();
        await Frames(2);
        o.ShowCheck(Mock.CheckGrag);
        await Wait(0.6f);
        _ = o.PlayRoll(Mock.RollGragSuccess);
        await Wait(0.98f);
        await Shot("ui-dice-rolling");
    }

    [LabState("dice-result-success")]
    async Task DiceSuccess()
    {
        var o = DiceSetup();
        await Frames(2);
        o.ShowCheck(Mock.CheckGrag);
        await Wait(0.5f);
        await o.PlayRoll(Mock.RollGragSuccess);
    }

    [LabState("dice-result-crit")]
    async Task DiceCrit()
    {
        var o = DiceSetup(DiceSkin.Brass);
        await Frames(2);
        o.ShowCheck(Mock.CheckIce);
        await Wait(0.5f);
        await o.PlayRoll(Mock.RollIceCrit);
    }

    /// <summary>Failure with Disadvantage and a hidden DC.</summary>
    [LabState("dice-result-fail")]
    async Task DiceFail()
    {
        var o = DiceSetup();
        await Frames(2);
        o.ShowCheck(Mock.CheckBarta);
        await Wait(0.5f);
        await o.PlayRoll(Mock.RollBartaFail);
    }

    /// <summary>A natural 1 on the gem die.</summary>
    [LabState("dice-result-fumble")]
    async Task DiceFumble()
    {
        var o = DiceSetup(DiceSkin.Gem);
        await Frames(2);
        o.ShowCheck(Mock.CheckWinch);
        await Wait(0.5f);
        await o.PlayRoll(Mock.RollWinchFumble);
    }

    /// <summary>The three die materials, at rest.</summary>
    [LabState("dice-skins")]
    async Task DiceSkins()
    {
        Dim(0.72f);
        var row = UiKit.HBox(UiTheme.S5);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Add(row);
        foreach (var (skin, name, a, b) in new[] { (DiceSkin.Bone, "Bone", 20, 13), (DiceSkin.Brass, "Brass", 17, 9), (DiceSkin.Gem, "Garnet", 6, 1) })
        {
            var tray = new DiceTray(new Vector2(470, 300), 4.7f, dropIn: true) { Skin = skin, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            var col = UiKit.VBox(UiTheme.S2, tray, UiKit.Label(name.ToUpperInvariant(), TextStyle.H3, UiTheme.BrassBright), UiKit.Label($"showing {a} and {b}", TextStyle.Small));
            col.Alignment = BoxContainer.AlignmentMode.Center;
            foreach (var c in col.GetChildren()) if (c is Label l) l.HorizontalAlignment = HorizontalAlignment.Center;
            row.AddChild(col);
            await Frames(1);
            tray.ShowSettled(new[] { a, b }, (ulong)(a + 3));
        }
        await Wait(0.4f);
    }

    /// <summary>Verification sheet: twenty dice, each asked to land on its number.</summary>
    [LabState("dice-numbers")]
    async Task DiceNumbers()
    {
        Dim(0.75f);
        var grid = new GridContainer { Columns = 7 };
        grid.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 30);
        Add(grid);
        for (int n = 1; n <= 20; n++)
        {
            var tray = new DiceTray(new Vector2(200, 180), 4.2f, dropIn: true) { Skin = (DiceSkin)(n % 3) };
            grid.AddChild(UiKit.VBox(0, tray, UiKit.Label("asked " + n, TextStyle.Small)));
            await Frames(1);
            tray.Roll(new[] { n }, (ulong)(n * 7 + 1));
        }
        await Wait(1.6f);
    }

    /// <summary>The compact strip for low-risk and attack rolls.</summary>
    [LabState("dice-compact")]
    async Task DiceCompact()
    {
        var o = DiceSetup();
        var o2 = Add(new DiceOverlay { CompactAnchor = new Vector2(0.5f, 0.58f) });
        await Frames(2);
        _ = o.PlayRollCompact(Mock.RollAttackHit, 30f);
        _ = o2.PlayRollCompact(Mock.RollPerception, 30f);
        await Wait(1.6f);
    }
}
