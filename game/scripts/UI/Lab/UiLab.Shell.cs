using System.Threading.Tasks;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    void ShellCamera() => SetCamera(new Vector3(-7.5f, 2.6f, 9.5f), new Vector3(-2.6f, 1.25f, 0f));

    [LabState("shell-title")]
    async Task ShellTitle()
    {
        ShellCamera();
        var s = Add(new TitleScreen());
        s.SetModel(Mock.Title("available"));
        await Frames(2);
    }

    [LabState("shell-shelf")]
    async Task ShellShelf()
    {
        ShellCamera();
        var s = Add(new CampaignShelf());
        s.SetModel(Mock.Shelf());
        await Frames(2);
    }

    [LabState("shell-shelf-delete")]
    async Task ShellShelfDelete()
    {
        ShellCamera();
        var s = Add(new CampaignShelf());
        s.SetModel(Mock.Shelf());
        await Frames(3);
        s.RequestDelete("c1");
    }

    [LabState("shell-new-premise")]
    async Task ShellNewPremise()
    {
        ShellCamera();
        var s = Add(new NewCampaignFlow());
        s.SetModel(Mock.NewCampaign("guided"));
        await Frames(2);
    }

    NewCampaignFlow NewFlowAt(int step, string mode)
    {
        ShellCamera();
        var s = Add(new NewCampaignFlow());
        s.PortraitPreviewRequested += spec => s.SetPortraitPreview(PortraitOf(spec.Class == "rogue" ? "npc:reedcutter" : "pc.maren"));
        s.SetModel(Mock.NewCampaign(mode, "A frozen canal town where the kindest person in it will not let anyone leave. I want something funny and warm, with a real problem underneath."));
        s.GoToStep(step, false);
        return s;
    }

    [LabState("shell-new-protagonist")]
    async Task ShellNewProtagonist() { NewFlowAt(1, "guided"); await Frames(2); }

    [LabState("shell-new-describe")]
    async Task ShellNewDescribe() { NewFlowAt(1, "describe"); await Frames(2); }

    [LabState("shell-new-review")]
    async Task ShellNewReview() { NewFlowAt(2, "guided"); await Frames(2); }

    [LabState("shell-forging")]
    async Task ShellForging()
    {
        var s = Add(new ForgingScreen());
        s.SetModel(Mock.Forge(6, 4, "bible", 187));
        await Wait(0.5f);
        s.SetStage("validation");
        s.RevealCard(Mock.ForgeCards[6]);
        s.AddProgressLine(Mock.ForgeLines[4]);
        await Wait(0.9f);
        s.RevealCard(Mock.ForgeCards[7]);
        s.AddProgressLine(Mock.ForgeLines[5]);
        await Wait(1.1f);
    }

    [LabState("shell-forging-done")]
    async Task ShellForgingDone()
    {
        var s = Add(new ForgingScreen());
        s.SetModel(Mock.Forge(12, 6, "opening", 451));
        s.AddProgressLine("Naming the factions in the speech of the canal.");
        s.AddProgressLine("Setting the opening scene: dawn, a pencil, a borrowed bunk.");
        await Wait(0.3f);
        s.Complete(Mock.AdventureTitle, Mock.Hook);
        await Wait(0.6f);
    }

    [LabState("shell-pause")]
    async Task ShellPause()
    {
        var s = Add(new PauseMenu());
        s.SetModel(Mock.Pause());
        await Frames(2);
    }

    [LabState("shell-settings")]
    async Task ShellSettings()
    {
        ShellCamera();
        var s = Add(new SettingsScreen());
        s.SetModel(Mock.Settings("gameplay"));
        await Wait(0.5f);
        await Shot("ui-shell-settings");
        s.SetModel(Mock.Settings("dm", "resting"));
        await Wait(0.5f);
        await Shot("ui-shell-settings-dm");
        s.SetModel(Mock.Settings("audio"));
        await Wait(0.5f);
        await Shot("ui-shell-settings-audio");
    }

    [LabState("shell-saves")]
    async Task ShellSaves()
    {
        var s = Add(new SaveBrowser());
        s.SetModel(Mock.Saves());
        await Frames(2);
    }

    [LabState("shell-death")]
    async Task ShellDeath()
    {
        var s = Add(new DeathDialog());
        s.SetModel(Mock.Death());
        await Wait(0.6f);
    }

    [LabState("shell-death-alone")]
    async Task ShellDeathAlone()
    {
        var s = Add(new DeathDialog());
        s.SetModel(Mock.Death(false));
        await Wait(0.6f);
    }

    [LabState("shell-ending")]
    async Task ShellEnding()
    {
        ShellCamera();
        var s = Add(new EndingScreen());
        s.SetModel(Mock.Ending());
        await Wait(1.2f);
        await Shot("ui-shell-ending-typing");
        await Wait(14f);
        await Shot("ui-shell-ending");
    }
}
