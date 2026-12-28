using System.Threading.Tasks;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    /// <summary>The composed HUD with every always-on widget fed from the mocks.</summary>
    async Task<GameHud> LabHud(HudMode mode, bool transcript = true)
    {
        await EnsureChaplainPortrait();
        var hud = Add(new GameHud());
        hud.World.Camera = Cam;
        hud.Floating.Camera = Cam;
        hud.Party.SetModel(Mock.PartyBar());
        hud.Minimap.SetModel(Mock.ReedBedsMap());
        hud.Dock.SetWhereWhen("Ruvwick", "Day 2 · night", true);
        hud.Composer.SetModel(Mock.ComposerModel());
        if (transcript) foreach (var l in Mock.Transcript) hud.Narration.AddLine(l, false);
        Plates(hud.World);
        if (mode == HudMode.Combat)
        {
            CombatStageFoes();
            hud.Initiative.SetModel(Mock.CombatInitiative());
            hud.Actions.SetModel(Mock.CombatFighterBar());
            hud.Log.SetModel(Mock.CombatLogMock());
            hud.World.UpsertNameplate(new NameplateVm("m.wolf1", "Reed Wolf", "", "hostile", 2, false, false, new[] { "frightened" }), CombatHead("m.wolf1", 1.3f));
            hud.World.UpsertNameplate(new NameplateVm("m.wolf2", "Grey Wolf", "", "hostile", 4, false, true), CombatHead("m.wolf2", 1.5f));
            hud.World.UpsertNameplate(new NameplateVm("m.tough", "Company Bailiff", "", "hostile", 3), CombatHead("m.tough", 2.15f));
        }
        hud.Mode = mode;
        await Frames(4);
        return hud;
    }

    /// <summary>Exploration: the whole HUD at rest around the world, a companion interjecting, two toasts.</summary>
    [LabState("hud")]
    async Task HudExploration()
    {
        var hud = await LabHud(HudMode.Exploration);
        hud.Dock.SetJournalBadge(true);
        var grag = Mock.Actor("npc:census_taker");
        hud.World.Say(new SpeechBubbleVm(grag.Id, grag.Name, "Question three: whose bunk is this?", BubbleKind.Speech, 30), HeadOf(grag.Id) + new Vector3(0, 0.45f, 0));
        hud.World.ShowPrompt(Mock.CrateVerbs(), new Vector3(-6.5f, 1.0f, -1.5f));
        var toasts = Mock.Toasts();
        hud.Toasts.Push(toasts[0]);
        hud.Toasts.Push(toasts[1]);
        await Wait(3.2f);
    }

    /// <summary>Arriving somewhere: the scene caption over an otherwise quiet HUD.</summary>
    [LabState("hud-caption")]
    async Task HudCaption()
    {
        var hud = await LabHud(HudMode.Exploration, false);
        hud.Narration.AddLine(new NarrationLineVm("n1", NarrationKind.Narration, Mock.Opening), false);
        hud.Caption.ShowCaption("The ice-bound moorings", "Day 1 · dawn", 30);
        await Wait(1.8f);
    }

    /// <summary>Combat: initiative, action bar with the composer riding above it, log, floating numbers.</summary>
    [LabState("hud-combat")]
    async Task HudCombat()
    {
        var hud = await LabHud(HudMode.Combat, false);
        hud.Narration.AddLine(new NarrationLineVm("c1", NarrationKind.Narration, "The grey one comes low across the ice, and the reeds behind it are suddenly full of eyes."), false);
        hud.Narration.AddLine(new NarrationLineVm("c2", NarrationKind.Roll, "Longsword 18 vs AC 13 · 9 slashing", Outcome: "success", Icon: "attack"), false);
        hud.Narration.AddLine(new NarrationLineVm("c3", NarrationKind.Companion, "Left! Your LEFT, you great ox!", "npc:reedcutter", "Lorem", "npc:reedcutter"), false);
        await Frames(3);
        hud.Floating.Spawn(CombatHead("m.wolf2", 0.75f) + new Vector3(0.5f, 0, 0), new FloatingTextVm(FloatingTextKind.Damage, 9, "slashing"));
        hud.Floating.Spawn(CombatHead("m.wolf1", 0.45f), new FloatingTextVm(FloatingTextKind.Miss));
        await Wait(0.55f);
        await Shot("ui-hud-combat");
    }

    /// <summary>The signature moment inside the real HUD: a high-stakes check is offered while the composer stays live.</summary>
    [LabState("hud-check")]
    async Task HudCheck()
    {
        var hud = await LabHud(HudMode.Exploration);
        hud.Dice.ShowCheck(Mock.CheckGrag);
        _ = hud.Dice.AskGoAhead();
        await Wait(1.0f);
        await Shot("ui-hud-check");
        hud.Dice.Dismiss();
        await Wait(0.5f);
        hud.Dice.ShowCheck(Mock.CheckGrag);
        await hud.Dice.PlayRoll(Mock.RollGragSuccess);
        hud.Narration.AddLine(new NarrationLineVm("r1", NarrationKind.Roll, "Persuasion 19 vs DC 15", Outcome: "success"), false);
        await Wait(0.6f);
        await Shot("ui-hud-check-result");
    }

    /// <summary>The journal opened over the HUD; the composer strip stays usable underneath.</summary>
    [LabState("hud-journal")]
    async Task HudJournal()
    {
        var hud = await LabHud(HudMode.Exploration);
        hud.OpenJournal(Mock.Journal(), JournalTab.People, "npc:warden");
        await Wait(0.6f);
    }

    /// <summary>
    /// Hands-on demo (use with DM_UI_HOLD=1): type in the composer and a stand-in DM streams an answer; J/C/I/M open
    /// the panels; click the dock; Tab cycles the addressee. Nothing here talks to a model.
    /// </summary>
    [LabState("hud-demo")]
    async Task HudDemo()
    {
        var hud = await LabHud(HudMode.Exploration);
        hud.Caption.ShowCaption("The ice-bound moorings", "Day 1 · dawn");
        hud.Dock.JournalRequested += () => { if (hud.Panel is JournalPanel) hud.ClosePanel(); else hud.OpenJournal(Mock.Journal()); };
        hud.Dock.CharacterRequested += () => { if (hud.Panel is CharacterSheetPanel) hud.ClosePanel(); else hud.OpenSheet(Mock.MarenSheet()); };
        hud.Dock.InventoryRequested += () => { if (hud.Panel is InventoryPanel) hud.ClosePanel(); else hud.OpenInventory(Mock.MarenInventory()); };
        hud.Dock.MapRequested += () => { if (hud.Panel is MapOverview) hud.ClosePanel(); else hud.OpenMap(Mock.ReedBedsMap()); };
        hud.Minimap.ExpandRequested += () => hud.OpenMap(Mock.ReedBedsMap());
        hud.Party.MemberOpened += _ => hud.OpenSheet(Mock.MarenSheet());
        int turn = 0;
        hud.Composer.TextSubmitted += async (text, to) =>
        {
            int n = ++turn;
            var addressee = Mock.ComposerModel().Addressees;
            string toName = "";
            foreach (var a in addressee) if (a.Id == to && a.Kind != "dm") toName = "to " + a.Name;
            hud.Narration.AddLine(new NarrationLineVm("p" + n, NarrationKind.Player, text, "pc.maren", "Maren", "pc.maren", toName), false);
            hud.Composer.Busy = true;
            hud.Narration.SetActivity(DmActivity.Thinking);
            await Wait(1.6f);
            if (n % 3 == 2)
            {
                hud.Narration.SetActivity(DmActivity.Idle);
                hud.Dice.ShowCheck(Mock.CheckGrag);
                if (await hud.Dice.AskGoAhead())
                {
                    await hud.Dice.PlayRoll(Mock.RollGragSuccess);
                    hud.Narration.AddLine(new NarrationLineVm("r" + n, NarrationKind.Roll, "Persuasion 19 vs DC 15", Outcome: "success"), false);
                }
            }
            string reply = to == "dm"
                ? "The stand-in Dungeon Master nods gravely. In the real game this is where your words are weighed against the scene, and the world answers. For now: the ice creaks, a goose objects, and nobody writes anything down."
                : Mock.Actor(to).Voice;
            hud.Narration.BeginLine(to == "dm" ? new NarrationLineVm("d" + n, NarrationKind.Narration, "") : new NarrationLineVm("d" + n, NarrationKind.NpcSpeech, "", to, Mock.Actor(to).Name, to));
            foreach (var word in reply.Split(' '))
            {
                hud.Narration.AppendDelta(word + " ");
                await Wait(0.04f);
            }
            hud.Narration.EndLine();
            hud.Narration.SetActivity(DmActivity.Idle);
            hud.Composer.Busy = false;
        };
        await Wait(0.5f);
    }
}
