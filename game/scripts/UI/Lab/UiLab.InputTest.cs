using System.Collections.Generic;
using System.Threading.Tasks;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI.Lab;

public partial class UiLab
{
    async Task Key(Key key, bool shift = false, long unicode = 0)
    {
        foreach (bool down in new[] { true, false })
        {
            var ev = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down, ShiftPressed = shift, Unicode = down ? unicode : 0 };
            GetViewport().PushInput(ev);
            await Frames(1);
        }
    }

    async Task TypeText(string text)
    {
        foreach (char c in text)
        {
            var key = c == ' ' ? Godot.Key.Space : c == '/' ? Godot.Key.Slash : (Key)char.ToUpperInvariant(c);
            await Key(key, false, c);
        }
    }

    /// <summary>
    /// Functional check of the keyboard contract, driven with synthetic key events (no screenshot needed): composer
    /// focus/submit/queue/history, addressee cycling, and that hotkeys of other widgets never fire while typing.
    /// Prints one PASS/FAIL line per rule and a summary.
    /// </summary>
    [LabState("test-input")]
    async Task TestInput()
    {
        var results = new List<(string name, bool ok)>();
        void Check(string name, bool ok) { results.Add((name, ok)); GD.Print((ok ? "PASS  " : "FAIL  ") + name); }

        var hud = await LabHud(HudMode.Combat);
        var c = hud.Composer;
        var sent = new List<(string text, string to)>();
        var queued = new List<string>();
        int journal = 0, endTurn = 0, actions = 0;
        c.TextSubmitted += (t, to) => sent.Add((t, to));
        c.TextQueued += (t, _) => queued.Add(t);
        hud.Dock.JournalRequested += () => journal++;
        hud.Actions.EndTurnRequested += () => endTurn++;
        hud.Actions.ActionChosen += _ => actions++;

        Check("composer does not take focus by itself", !c.HasInputFocus);
        await Key(Godot.Key.J);
        Check("J opens the journal when not typing", journal == 1);
        await Key(Godot.Key.Space);
        Check("Space ends the turn when not typing", endTurn == 1);
        await Key(Godot.Key.Key1, false, '1');
        Check("1 chooses the first action when not typing", actions == 1);

        await Key(Godot.Key.Enter);
        Check("Enter focuses the composer", c.HasInputFocus);
        await TypeText("j 1 hi");
        Check("typed text lands in the draft", c.Draft == "j 1 hi");
        Check("typing does not trigger J / Space / 1 hotkeys", journal == 1 && endTurn == 1 && actions == 1);
        await Key(Godot.Key.Tab);
        Check("Tab cycles the addressee", c.AddresseeId == "npc:census_taker");
        Check("Tab does not insert a tab", c.Draft == "j 1 hi");
        await Key(Godot.Key.Enter, true);
        Check("Shift+Enter inserts a new line", c.Draft == "j 1 hi\n" && sent.Count == 0);
        await Key(Godot.Key.Escape);
        Check("Esc leaves the field and keeps the draft", !c.HasInputFocus && c.Draft == "j 1 hi\n");
        await Key(Godot.Key.Slash, false, '/');
        Check("/ focuses without typing a slash", c.HasInputFocus && c.Draft == "j 1 hi\n");
        await Key(Godot.Key.Enter);
        Check("Enter sends text and addressee", sent.Count == 1 && sent[0] == ("j 1 hi", "npc:census_taker"));
        Check("draft is empty after sending", c.Draft == "");

        c.Busy = true;
        await TypeText("wait");
        await Key(Godot.Key.Enter);
        Check("while busy, Enter queues instead of sending", sent.Count == 1 && queued.Count == 1 && queued[0] == "wait");
        await TypeText("more");
        Check("still typable while busy", c.Draft == "more");
        c.Draft = "";
        await Key(Godot.Key.Up);
        Check("Up pulls the queued message back", c.Draft == "wait");
        await Key(Godot.Key.Enter);
        c.Busy = false;
        await Frames(2);
        Check("queued message is sent when the turn ends", sent.Count == 2 && sent[1].text == "wait");
        await Key(Godot.Key.Up);
        Check("Up recalls history", c.Draft == "wait");
        await Key(Godot.Key.Up);
        Check("Up again goes further back", c.Draft == "j 1 hi");
        c.Draft = "";
        await Key(Godot.Key.Escape);

        // a pending check owns Enter; the composer must not steal it, and "/" still reaches the composer
        hud.Dice.ShowCheck(Mock.CheckGrag);
        var go = hud.Dice.AskGoAhead();
        await Wait(0.8f);
        await Key(Godot.Key.Enter);
        await Frames(3);
        Check("Enter rolls a pending check", go.IsCompleted && go.Result);
        Check("...and does not focus the composer", !c.HasInputFocus);
        hud.Dice.Dismiss();
        await Wait(0.4f);

        hud.Dice.ShowCheck(Mock.CheckGrag);
        var go2 = hud.Dice.AskGoAhead();
        await Wait(0.6f);
        await Key(Godot.Key.Slash, false, '/');
        await TypeText("no");
        Check("the composer stays usable under a pending check", c.HasInputFocus && c.Draft == "no" && !go2.IsCompleted);
        await Key(Godot.Key.Escape);
        await Key(Godot.Key.Escape);
        await Frames(3);
        Check("Esc (unfocused) thinks again", go2.IsCompleted && !go2.Result);
        Check("draft survives the interruption", c.Draft == "no");

        int fail = results.FindAll(r => !r.ok).Count;
        GD.Print($"INPUT TEST: {results.Count - fail}/{results.Count} passed");
        _shotTaken = true; // no screenshot for this state
    }
}
