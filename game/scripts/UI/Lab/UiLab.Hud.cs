using System.Collections.Generic;
using System.Threading.Tasks;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    NarrationPanel LabNarration(bool streamTail)
    {
        var n = Add(new NarrationPanel());
        n.Place(24, 24);
        foreach (var l in Mock.Transcript) n.AddLine(l, false);
        if (streamTail)
        {
            n.BeginLine(new NarrationLineVm("s1", NarrationKind.Narration, ""));
            n.AppendDelta("The pencil stops. All along the frozen barges, heads turn at the name ");
            n.AppendDelta("*Holt*, and somewhere a goose-wife begins, with terrible delight, to count on her fingers.");
            n.SkipReveal();
            n.VisibleCharsForLab(118);
        }
        return n;
    }

    Composer LabComposer(string addressee = "dm")
    {
        var c = Add(new Composer());
        c.SetModel(Mock.ComposerModel(addressee));
        c.Place(24);
        return c;
    }

    /// <summary>The narration column mid-stream, the DM's quill idle, composer at rest.</summary>
    [LabState("hud-narration")]
    async Task HudNarration()
    {
        LabNarration(true);
        LabComposer();
        await Frames(4);
    }

    /// <summary>The DM is thinking (quill), a local stand-in is answering, a message is queued.</summary>
    [LabState("hud-thinking")]
    async Task HudThinking()
    {
        var n = LabNarration(false);
        n.AddLine(new NarrationLineVm("p9", NarrationKind.Player, "I tell him the bunk is mine, and I do not blink.", "pc.maren", "Maren", "pc.maren", "to Grag"), false);
        n.SetActivity(DmActivity.Thinking);
        n.SetBackend(DmBackend.Resting);
        var c = LabComposer("npc:census_taker");
        c.Busy = true;
        await Frames(3);
        c.FocusInput();
        c.Draft = "And if he asks about the leg, I say it's a family resemblance.";
        await Frames(2);
        c.SubmitForLab();
        c.Draft = "Lorem, stop laughing";
        await Wait(1.2f);
    }

    /// <summary>The transcript opened into a scrollable journal of everything said.</summary>
    [LabState("hud-narration-expanded")]
    async Task HudNarrationExpanded()
    {
        var n = LabNarration(false);
        n.Expanded = true;
        LabComposer();
        await Frames(4);
    }

    /// <summary>The composer focused with a multi-line draft addressed to an NPC.</summary>
    [LabState("hud-composer")]
    async Task HudComposer()
    {
        LabNarration(false);
        var c = LabComposer("npc:census_taker");
        await Frames(3);
        c.FocusInput();
        c.Draft = "I put a hand on the blanket before he can lift it. \"Question three has an answer, sir, and it is that a gentleman never asks.\"\nThen I offer him my last warm chestnut.";
        await Frames(3);
        await Shot("ui-hud-composer");
        // the empty, focused state with a rotating hint and the DM as addressee
        c.Draft = "";
        c.SetAddressee("dm");
        await Frames(3);
        await Shot("ui-hud-composer-hint");
    }
}

public static partial class Mock
{
    public static readonly List<NarrationLineVm> Transcript = new()
    {
        new("n1", NarrationKind.Narration, Opening),
        new("n2", NarrationKind.System, "Day 1 · dawn · the ice-bound moorings", Icon: "sun"),
        new("n3", NarrationKind.NpcSpeech, "I was here all night.", "npc:drover", "Dradra Gorruld", "npc:drover"),
        new("n4", NarrationKind.Narration, "She says it from under your blanket, in a whisper that carries to the far bank. A sharpened pencil arrives at the hatch, followed by the man holding it."),
        new("n5", NarrationKind.NpcSpeech, "Question one: name. Question three: whose bunk is this? Take your time, I have a sharpener.", "npc:census_taker", "Grag Vorkad", "npc:census_taker"),
        new("n6", NarrationKind.Player, "Maren Holt. And I only borrowed the bunk — ask anyone who isn't hiding in it.", "pc.maren", "Maren", "pc.maren", "to Grag"),
        new("n7", NarrationKind.Roll, "Deception 17 vs DC 13", Outcome: "success"),
        new("n8", NarrationKind.Companion, "Don't look at me. I'm not in anyone's book and I mean to die that way.", "npc:reedcutter", "Lorem", "npc:reedcutter"),
    };

    public static ComposerVm ComposerModel(string addressee = "dm") => new(
        new SpeakerVm("pc.maren", "Maren", "pc.maren"),
        new List<AddresseeVm>
        {
            new("dm", "DM", "dm"),
            new("npc:census_taker", "Grag", "npc", "npc:census_taker"),
            new("npc:barge_mother", "Loreva", "npc", "npc:barge_mother"),
            new("npc:reedcutter", "Lorem", "party", "npc:reedcutter"),
            new("npc:drover", "Dradra", "party", "npc:drover"),
        },
        addressee,
        new List<string>
        {
            "“I start digging under the ramp.”", "“Could I skate the reed lane before the wolves hear me?”",
            "“I tell Grag the bunk is mine, and I don't blink.”", "“What do I know about the well roll?”",
            "“Lorem, what aren't you telling me?”", "“I thank Barta properly. Out loud. In front of everyone.”",
        });
}
