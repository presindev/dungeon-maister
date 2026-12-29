using System.Threading.Tasks;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    async Task<JournalPanel> JournalAt(JournalTab tab, string select = "")
    {
        Dim(0.35f);
        var j = new JournalPanel();
        Add(j);
        j.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop, Control.LayoutPresetMode.Minsize, 22);
        j.SetModel(Mock.Journal());
        j.Open(tab, select);
        j.AskDmAbout += t => GD.Print("AskDmAbout: " + t);
        j.ThreadPinned += id => GD.Print("ThreadPinned: " + id);
        j.Closed += () => GD.Print("journal closed");
        await Frames(2);
        return j;
    }

    [LabState("journal-story")] async Task JournalStory() => await JournalAt(JournalTab.Story);
    [LabState("journal-story-scene")] async Task JournalStoryScene() => await JournalAt(JournalTab.Story, "sc3");
    [LabState("journal-threads")] async Task JournalThreads() => await JournalAt(JournalTab.Threads);
    [LabState("journal-clues")] async Task JournalClues() => await JournalAt(JournalTab.Clues);
    [LabState("journal-people")] async Task JournalPeople() => await JournalAt(JournalTab.People);
    [LabState("journal-places")] async Task JournalPlaces() => await JournalAt(JournalTab.Places);
    [LabState("journal-clocks")] async Task JournalClocks() => await JournalAt(JournalTab.Clocks);
    [LabState("journal-promises")] async Task JournalPromises() => await JournalAt(JournalTab.Promises);
    [LabState("journal-rulings")] async Task JournalRulings() => await JournalAt(JournalTab.Rulings);
    [LabState("journal-rules")] async Task JournalRules() => await JournalAt(JournalTab.Rules);
}
