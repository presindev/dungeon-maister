using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    /// <summary>Theme and kit specimen sheet: frames, type, buttons, bars, clocks, portraits, pips, chips.</summary>
    [LabState("kit")]
    async Task Kit()
    {
        Dim(0.55f);
        var row = UiKit.HBox(UiTheme.S5);
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 40);
        Add(row);

        // Glass column
        var glass = new Frame(FrameStyle.Glass, 22, 18).MinSize(470, 0);
        var g = UiKit.VBox(UiTheme.S3);
        glass.AddChild(g);
        g.AddChild(UiKit.Header("The great hold", "place", UiKit.IconButton("close", 28)));
        g.AddChild(new Divider());
        g.AddChild(UiKit.Label("Dungeon mAIster", TextStyle.H1));
        g.AddChild(UiKit.Label("A heading in Cinzel", TextStyle.H2));
        g.AddChild(UiKit.Caps("Small caps label · brass"));
        g.AddChild(UiKit.Label(Mock.Opening, TextStyle.Narration, null, true));
        g.AddChild(UiKit.Label("Body text in Alegreya 17. The well stays free with 100 heads; with fewer it goes to lease at three coppers a bucket.", TextStyle.Body, null, true));
        g.AddChild(UiKit.Label("Dim secondary text, then small print for citations (SRD 5.2.1 p. 14).", TextStyle.Small, null, true));
        var buttons = UiKit.HBox(UiTheme.S2, UiKit.Button("Roll", ButtonStyle.Primary, "d20"), UiKit.Button("Think again"), UiKit.Button("Ghost", ButtonStyle.Ghost), UiKit.Button("Delete", ButtonStyle.Danger, "trash"));
        g.AddChild(buttons);
        var disabled = UiKit.Button("Disabled"); disabled.Disabled = true;
        var le = new LineEdit { PlaceholderText = "Type anything…" }.Expand();
        g.AddChild(UiKit.HBox(UiTheme.S2, disabled, le));
        var hp = new Bar { Caption = "23 / 31", CustomMinimumSize = new Vector2(0, 18), Fill = UiTheme.Blood, TickEvery = 0 }; hp.Set(23, 31, 5, false);
        var mv = new Bar { CustomMinimumSize = new Vector2(0, 8), Fill = UiTheme.Verdigris, TickEvery = 5 }; mv.Set(20, 30, 0, false);
        g.AddChild(hp); g.AddChild(mv);
        g.AddChild(UiKit.HBox(UiTheme.S3,
            new ClockDial(6, 2, 52), new ClockDial(4, 3, 52, UiTheme.Blood), new ClockDial(8, 5, 52, UiTheme.Azure),
            UiKit.VBox(6, new Pips(4, 3), new Pips(3, 1, PipShape.Circle, UiTheme.Azure), new Pips(5, 2, PipShape.Bar, UiTheme.Verdigris))));
        g.AddChild(UiKit.HBox(UiTheme.S2, UiKit.Chip("Poisoned", "poisoned", UiTheme.DamageColor("poison")), UiKit.Chip("Concentrating", "concentration", UiTheme.Azure, true), UiKit.Chip("Friendly", "", UiTheme.Verdigris), UiKit.Key("Esc"), UiKit.Key("Tab")));
        var ports = UiKit.HBox(UiTheme.S3);
        foreach (var id in new[] { "pc.maren", "npc:reedcutter", "npc:warden" }) ports.AddChild(new PortraitFrame(72, PortraitOf(id), Mock.Actor(id).Name));
        ports.AddChild(new PortraitFrame(72, null, "Grag") { Ring = UiTheme.Steel });
        ports.AddChild(new PortraitFrame(72, PortraitOf("m.wolf1"), "Wolf", PortraitShape.Tile) { Ring = UiTheme.Blood, Glow = UiTheme.Blood });
        g.AddChild(ports);
        var opts = UiKit.HBox(UiTheme.S4, new CheckBox { Text = "Show DCs", ButtonPressed = true }, new CheckButton { Text = "Auto-roll", ButtonPressed = true }, new HSlider { Value = 60, CustomMinimumSize = new Vector2(120, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        g.AddChild(opts);
        row.AddChild(glass);

        // Parchment column
        var parch = new Frame(FrameStyle.Parchment, 26, 22).MinSize(420, 0);
        var p = UiKit.VBox(UiTheme.S3);
        parch.AddChild(p);
        p.AddChild(UiKit.Label("PERSUASION CHECK", TextStyle.InkCaps));
        p.AddChild(UiKit.Label("Talk Grag out of question four", TextStyle.InkH2, null, true));
        p.AddChild(new Divider(UiTheme.InkFaint));
        p.AddChild(UiKit.Label("If it goes badly, your name goes in the book beside Dradra's, in ink, and the whole moorings will know by breakfast.", TextStyle.InkNarration, null, true));
        p.AddChild(UiKit.Label("Ink body text on parchment for rule cards and documents. Numbers 0123456789.", TextStyle.Ink, null, true));
        p.AddChild(UiKit.HBox(UiTheme.S2, UiKit.Chip("DC 15", "", null, false, true), UiKit.Chip("Advantage", "chevron_up", new Color("#2f6b52"), true, true)));
        p.AddChild(UiKit.HBox(UiTheme.S2, UiKit.Button("Roll", ButtonStyle.InkPrimary, "d20"), UiKit.Button("Think again", ButtonStyle.Ink)));
        var inset = new Frame(FrameStyle.Inset, 12, 10);
        inset.AddChild(UiKit.Rich($"Inset well with [b]rich[/b] [i]text[/i]: {UiKit.Col("7 fire", UiTheme.DamageColor("fire"))}, {UiKit.Col("4 cold", UiTheme.DamageColor("cold"))}, {UiKit.Col("MISS", UiTheme.TextDim)}"));
        var col2 = UiKit.VBox(UiTheme.S4, parch, inset);
        var tabs = UiKit.HBox(0);
        foreach (var (t, on) in new[] { ("Story", true), ("Threads", false), ("People", false), ("Rulings", false) })
        {
            var b = UiKit.Button(t, ButtonStyle.Tab); b.ToggleMode = true; b.ButtonPressed = on; tabs.AddChild(b);
        }
        col2.AddChild(tabs);
        var tipped = UiKit.Button("Hover for a tooltip", ButtonStyle.Normal, "spell");
        UiKit.Tip(tipped, new Tip("Guiding Bolt", $"Ranged spell attack. On a hit the target takes {UiKit.Col("4d6 radiant", UiTheme.DamageColor("radiant"))} damage and the next attack roll against it has Advantage.", "Level 1 evocation · Action · 120 ft", "SRD 5.2.1 p. 131", "evocation"));
        col2.AddChild(tipped);
        row.AddChild(col2);

        // Icon sheet
        var sheet = new Frame(FrameStyle.GlassPlain, 18, 14).Expand();
        var sv = UiKit.VBox(UiTheme.S2);
        sheet.AddChild(sv);
        sv.AddChild(UiKit.Caps($"Icon set · {Icons.Ids.Count()} glyphs"));
        var grid = new GridContainer { Columns = 11 };
        grid.AddThemeConstantOverride("h_separation", 14); grid.AddThemeConstantOverride("v_separation", 10);
        foreach (var id in Icons.Ids) grid.AddChild(UiKit.Icon(id, 30, UiTheme.Text));
        sv.AddChild(grid);
        row.AddChild(sheet);

        await Frames(3);
        Tooltips.ShowFor(tipped);
    }
}
