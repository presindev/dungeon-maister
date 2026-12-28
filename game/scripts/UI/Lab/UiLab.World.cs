using System.Threading.Tasks;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    WorldUiLayer WorldLayer()
    {
        var layer = new WorldUiLayer { Camera = Cam };
        Add(layer);
        layer.VerbChosen += (t, v) => GD.Print($"VerbChosen {t} {v}");
        layer.DescribeRequested += t => GD.Print($"DescribeRequested {t}");
        layer.RadialDismissed += () => GD.Print("radial dismissed");
        return layer;
    }

    void Plates(WorldUiLayer layer, string selected = "pc.maren")
    {
        void Plate(string id, string attitude, string role = "", int hp = -1)
        {
            var a = Mock.Actor(id);
            layer.UpsertNameplate(new NameplateVm(id, a.Short == "Wolf" ? a.Name : a.Name, role, attitude, hp, id == selected), HeadOf(id));
            if (Actors.TryGetValue(id, out var node)) layer.FollowNameplate(id, node, new Vector3(0, 2.15f, 0));
        }
        Plate("pc.maren", "party");
        Plate("npc:reedcutter", "party");
        Plate("npc:drover", "party");
        Plate("npc:census_taker", "indifferent", "Census-taker");
        Plate("npc:barge_mother", "indifferent", "Barge master");
        Plate("npc:warden", "friendly", "Well warden and cook");
    }

    /// <summary>Nameplates over the backdrop actors, a hostile plate with health band and conditions, three kinds of bubble.</summary>
    [LabState("world-nameplates")]
    async Task WorldNameplates()
    {
        var layer = WorldLayer();
        Plates(layer);
        layer.UpsertNameplate(new NameplateVm("m.wolf1", "Reed Wolf", "", "hostile", 2, false, true, new[] { "frightened", "prone" }), new Vector3(-6.2f, 1.5f, 2.6f));
        layer.UpsertNameplate(new NameplateVm("m.tough", "Company Bailiff", "Hired tough", "hostile", 4), new Vector3(8.4f, 2.1f, -1.5f));
        await Frames(2);
        var grag = Mock.Actor("npc:census_taker");
        layer.Say(new SpeechBubbleVm(grag.Id, grag.Name, grag.Voice, BubbleKind.Speech, 30), HeadOf(grag.Id) + new Vector3(0, 0.45f, 0));
        layer.Say(new SpeechBubbleVm("npc:drover", "Dradra", "I was here all night. Ask the blanket.", BubbleKind.Interjection, 30), HeadOf("npc:drover") + new Vector3(0, 0.3f, 0));
        layer.Say(new SpeechBubbleVm("npc:warden", "Barta", "", BubbleKind.Thinking), HeadOf("npc:warden") + new Vector3(0, 0.45f, 0));
        await Wait(3.6f);
    }

    /// <summary>Context radial on Barta, an interact prompt on a crate, and a creature hover card.</summary>
    [LabState("world-radial")]
    async Task WorldRadial()
    {
        var layer = WorldLayer();
        Plates(layer, "");
        layer.RemoveNameplate("npc:warden");
        layer.UpsertNameplate(new NameplateVm("m.wolf1", "Reed Wolf", "", "hostile", 2, false, true, new[] { "frightened", "prone" }), new Vector3(-5.4f, 1.5f, 3.2f));
        layer.ShowCreatureTip(Mock.WolfTip(), new Vector3(-5.4f, 0.9f, 3.2f));
        layer.OpenRadial(Mock.WardenVerbs(), (Actors.TryGetValue("npc:warden", out var w) ? w.GlobalPosition : new Vector3(6, 0, -2)) + new Vector3(0, 1.25f, 0));
        layer.ShowPrompt(Mock.CrateVerbs(), new Vector3(-6.5f, 1.0f, -1.5f));
        await Wait(0.8f);
    }

    /// <summary>The HUD's top-right corner: minimap with toasts beneath.</summary>
    [LabState("world-minimap")]
    async Task WorldMinimap()
    {
        var layer = WorldLayer();
        Plates(layer);
        var map = new Minimap();
        Add(map);
        map.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize, 20);
        map.SetModel(Mock.ReedBedsMap());
        map.CellClicked += (x, y) => GD.Print($"minimap cell {x},{y}");
        var toasts = new ToastStack();
        Add(toasts);
        toasts.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize, 20);
        toasts.Position += new Vector2(0, 244);
        toasts.ToastActivated += (k, id) => GD.Print($"toast {k} {id}");
        foreach (var t in Mock.Toasts()) toasts.Push(t);
        await Wait(1.6f);
    }

    [LabState("world-map-expanded")]
    async Task WorldMapExpanded()
    {
        Dim(0.4f);
        var map = new MapOverview();
        Add(map);
        map.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center, Control.LayoutPresetMode.Minsize);
        map.Position += new Vector2(0, -40);
        map.SetModel(Mock.ReedBedsMap());
        await Frames(2);
    }
}
